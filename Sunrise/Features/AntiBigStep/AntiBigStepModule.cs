using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Features.Wrappers;
using Mirror.LiteNetLib4Mirror;
using PlayerRoles.FirstPersonControl;
using PlayerRoles.FirstPersonControl.NetworkMessages;
using Sunrise.API.Detections;

namespace Sunrise.Features.AntiBigStep;

internal class AntiBigStepModule : PluginModule
{
    public override string Name { get; } = "AntiBigStep";

    protected override List<PluginModule> SubModules { get; } =
    [
        new BannedPositions()
    ];

    static readonly AutoBenchmark MovementBenchmark = new("AntiBigStepModule.OnMovement");

    static readonly Dictionary<ReferenceHub, MovementData> Players = [];

    protected override void OnEnabled()
    {
        if (!Config.Instance.AntiBigStep)
        {
            Debug.Log("AntiBigStep module disabled according to the config!");
            return;
        }

        SunrisePlugin.Harmony.CreateClassProcessor(typeof(FpcFromClientMessagePatch)).Patch();
        SunrisePlugin.Harmony.CreateClassProcessor(typeof(ServerOverridePositionPatch)).Patch();

        Handlers.PlayerEvents.ChangedRole += OnChangedRole;

        base.OnEnabled();
    }

    protected override void OnDisabled()
    {
        Handlers.PlayerEvents.ChangedRole -= OnChangedRole;

        base.OnDisabled();
    }

    protected override void OnReset() => Players.Clear();

    static void OnChangedRole(PlayerChangedRoleEventArgs ev) => Players.Remove(ev.Player.ReferenceHub);

    internal static void OnPositionOverridden(ReferenceHub hub)
    {
        if (!Players.TryGetValue(hub, out MovementData data))
            Players[hub] = data = new();

        data.HasPosition = false;
        data.IgnoreUntil = Time.time + 0.5f;
    }

    internal static bool OnMovement(ReferenceHub hub, FpcSyncData sync)
    {
        using var measurement = MovementBenchmark.Start();

        if (!sync._bitPosition)
            return true;

        if (hub.roleManager.CurrentRole is not IFpcRole role || !role.FpcModule.ModuleReady)
            return true;

        FirstPersonMovementModule module = role.FpcModule;

        if (hub.roleManager.CurrentRole.ActiveTime < 3f || module.Noclip.IsActive || module.Noclip.RecentlyActive)
        {
            Players.Remove(hub);
            return true;
        }

        if (!Players.TryGetValue(hub, out MovementData data))
            Players[hub] = data = new();

        Vector3 newPosition = sync._position.Position;
        Vector3 oldPosition = module.Position;

        float now = Time.time;
        float rise = newPosition.y - data.Position.y;
        float elapsed = now - data.Time;

        bool skipCheck = !data.HasPosition || data.Waypoint != sync._position.WaypointId || now < data.IgnoreUntil;

        data.Position = newPosition;
        data.Time = now;
        data.Waypoint = sync._position.WaypointId;
        data.HasPosition = true;

        if (skipCheck)
            return true;

        float verticalSpeed = module.Motor.MoveDirection.y;
        float upwardSpeed = Mathf.Max(module.JumpSpeed * module.Motor.JumpController.JumpMultiplier, verticalSpeed);
        float serverDifference = newPosition.y - oldPosition.y;
        float maxServerDifference = Mathf.Max(module.JumpSpeed, Mathf.Abs(verticalSpeed));

        if (!IsSuspicious(rise, elapsed, upwardSpeed, serverDifference, maxServerDifference))
            return true;

        foreach (Elevator elevator in Elevator.List)
        {
            Bounds bounds = elevator.WorldSpaceRelativeBounds.Bounds;

            if (bounds.Contains(oldPosition) || bounds.Contains(newPosition))
                return true;
        }

        Player player = Player.Get(hub);

        Room.TryGetRoomAtPosition(oldPosition, out Room? oldPosRoom);
        Room.TryGetRoomAtPosition(newPosition, out Room? newPosRoom);

        string details = string.Empty;

        bool confirmed = BannedPositions.Check(newPosRoom, newPosition);
        bool warn = !confirmed && now >= data.NextWarning;

        if (warn || DetectionHandler.CanReport(player))
        {
            details = $"Old position: {oldPosition} Room: {oldPosRoom?.Name ?? MapGeneration.RoomName.Unnamed} {oldPosRoom?.Transform.InverseTransformPoint(oldPosition) ?? Vector3.zero}\nNew position: {newPosition} Room: {newPosRoom?.Name ?? MapGeneration.RoomName.Unnamed} {newPosRoom?.Transform.InverseTransformPoint(newPosition) ?? Vector3.zero}\nrise: {rise:F2}, interval: {elapsed:F3}s, server difference: {serverDifference:F2}, step offset: {module.CharController.stepOffset:F3}, ping {LiteNetLib4MirrorServer.GetPing(player.Connection.connectionId) * 2}.";

            Config.Instance.AntiBigStepDetectConfig.Handle(player, confirmed ? "BigStep" : "Possible BigStep", details, confirmed ? Config.Instance.AntiBigStepDetectConfig.DetectAction : ActionType.None);
        }

        if (confirmed)
            return true;

        player.Position = oldPosition;

        data.Position = oldPosition;
        data.HasPosition = true;
        data.IgnoreUntil = 0f;

        if (warn)
        {
            data.NextWarning = now + 1f;
            Log.Warn($"[AntiBigStep] Possible BigStep detected: Player {player.Nickname} ({player.UserId})\n{details}");
        }

        return false;
    }

    internal static bool IsSuspicious(float rise, float elapsed, float upwardSpeed, float serverDifference, float maxServerDifference)
        => elapsed >= 0f && rise >= 0.75f && serverDifference >= 0.75f
            && serverDifference < maxServerDifference
            && rise > Mathf.Max(0f, upwardSpeed) * elapsed + 0.35f;

    class MovementData
    {
        public Vector3 Position;
        public float Time;
        public byte Waypoint;
        public bool HasPosition;
        public float IgnoreUntil;
        public float NextWarning;
    }
}
