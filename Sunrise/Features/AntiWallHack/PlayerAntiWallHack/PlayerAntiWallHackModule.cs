using HarmonyLib;
using InventorySystem.Items;
using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Features.Wrappers;
using PlayerRoles;
using PlayerRoles.FirstPersonControl;
using PlayerRoles.FirstPersonControl.NetworkMessages;
using PlayerRoles.PlayableScps.Scp049;
using PlayerRoles.PlayableScps.Scp096;
using PlayerRoles.PlayableScps.Scp939;
using PlayerRoles.PlayableScps.Scp939.Mimicry;
using Sunrise.API.Visibility;
using Sunrise.Features.AntiWallHack.PlayerAntiWallHack.ForcedVisibility;
using System;

namespace Sunrise.Features.AntiWallHack.PlayerAntiWallHack;

internal class PlayerAntiWallHackModule : PluginModule
{
    public override string Name { get; } = "PlayerAntiWallHack";

    sealed class PlayerState
    {
        public IFpcRole? Role;
        public Scp049SenseAbility? Scp049Sense;
        public Scp096Role? Scp096;
        public Scp096TargetsTracker? Scp096Tracker;
        public Scp939FocusAbility? Scp939Focus;
        public EnvironmentalMimicry? Scp939Mimicry;

        public int Frame = -1;
        public Vector3 Position;
        public float BypassUntil;

        public int ForcedRangeFrame = -1;
        public float ForcedRangeSqr;

        public int RoomFrame = -1;
        public Room? Room;
        public VisibilityData? Visibility;
    }

    static PlayerState?[] _statesById = new PlayerState?[128];
    static readonly Dictionary<Player, HashSet<Player>> VisiblePlayers = [];
    static int _cachedFrame;
    static float _cachedTime;

    static readonly AutoBenchmark SpectatorBenchmark = new("PlayerAntiWallHackModule.OnValidatedVisibility (spectator)");
    static readonly AutoBenchmark PlayerBenchmark = new("PlayerAntiWallHackModule.IsPlayerVisible (before raycast)");

    protected override void OnEnabled()
    {
        if (!Config.Instance.AntiWallhack)
        {
            Debug.Log("AntiWallHack module disabled according to the config!");
            return;
        }

        SunrisePlugin.Harmony.CreateClassProcessor(typeof(PlayerLandingPatch)).Patch();

        StaticUnityMethods.OnUpdate += OnUpdate;

        Handlers.PlayerEvents.ValidatedVisibility += OnValidatedVisibility;
        Handlers.PlayerEvents.ShootingWeapon += OnShootingWeapon;
        Handlers.PlayerEvents.ChangedRole += OnChangedRole;

        if (Config.Instance.SpectatorAntiWallhack)
            Handlers.PlayerEvents.ChangedSpectator += OnChangedSpectator;

        base.OnEnabled();
    }

    protected override void OnDisabled()
    {
        StaticUnityMethods.OnUpdate -= OnUpdate;

        Handlers.PlayerEvents.ValidatedVisibility -= OnValidatedVisibility;
        Handlers.PlayerEvents.ShootingWeapon -= OnShootingWeapon;
        Handlers.PlayerEvents.ChangedRole -= OnChangedRole;
        Handlers.PlayerEvents.ChangedSpectator -= OnChangedSpectator;

        base.OnDisabled();
    }

    protected override void OnReset()
    {
        Array.Clear(_statesById, 0, _statesById.Length);
        VisiblePlayers.Clear();
        RaycastVisibilityCache.Clear();
        _cachedFrame = 0;
        _cachedTime = Time.time;
    }

    static void OnUpdate()
    {
        _cachedFrame++;
        _cachedTime = Time.time;
    }

    static PlayerState GetOrCreateState(int playerId)
    {
        if (playerId >= _statesById.Length)
        {
            if (playerId < 0)
                return new();

            int newSize = _statesById.Length;

            while (newSize <= playerId)
                newSize *= 2;

            Array.Resize(ref _statesById, newSize);
        }

        return _statesById[playerId] ??= new();
    }

    // After shooting or landing, keep visibility on briefly so sound/visual cues stay in sync.
    internal static void SetBypass(Player player, float duration)
    {
        PlayerState state = GetOrCreateState(player.PlayerId);
        state.BypassUntil = Mathf.Max(state.BypassUntil, Time.time + duration);
    }

    static void OnShootingWeapon(PlayerShootingWeaponEventArgs ev) => SetBypass(ev.Player, 1f);

    static void OnChangedRole(PlayerChangedRoleEventArgs ev)
    {
        RemoveVisibility(ev.Player);
        RaycastVisibilityCache.Remove(ev.Player.PlayerId);
    }

    static void OnChangedSpectator(PlayerChangedSpectatorEventArgs ev)
    {
        try {
            if (ev.NewTarget != null)
                ev.Player.Connection.Send(new FpcPositionMessage(ev.NewTarget.ReferenceHub));
        }
        catch (Exception ex)
        {
            Log.Error($"NewTarget is null: {ev.NewTarget == null}, OldTarget is null: {ev.OldTarget == null}, Player is null: {ev.Player == null}, Exception: {ex}");
        }
    }

    static void OnValidatedVisibility(PlayerValidatedVisibilityEventArgs ev)
    {
        if (ev.Player == ev.Target)
            return;

        if (Config.Instance.SpectatorAntiWallhack && ev.Player.Role == RoleTypeId.Spectator)
        {
            using var measurement = SpectatorBenchmark.Start();

            if (!ev.IsVisible)
                return;

            if (AntiWallHackModule.TryGetDeathPosition(ev.Player, out Vector3 position))
            {
                if ((position - ev.Target.Position).sqrMagnitude > 30f * 30f)
                    ev.IsVisible = false;

                return;
            }

            Player? observer = ev.Player.CurrentlySpectating;

            if (observer == null || (observer != ev.Target && (!VisiblePlayers.TryGetValue(observer, out HashSet<Player> visiblePlayers) || !visiblePlayers.Contains(ev.Target))))
                ev.IsVisible = false;

            return;
        }

        if (ev.IsVisible && ev.Player.RoleBase is IFpcRole observerRole && ev.Target.RoleBase is IFpcRole targetRole)
            ev.IsVisible = IsPlayerVisible(ev.Player, ev.Target, observerRole, targetRole);

        SaveVisibility(ev.Player, ev.Target, ev.IsVisible);
    }

    static bool IsPlayerVisible(Player observer, Player target, IFpcRole observerRole, IFpcRole targetRole)
    {
        Room? observerRoom;
        Room? targetRoom;
        float now;

        using (PlayerBenchmark.Start())
        {
            int frame = _cachedFrame;
            now = _cachedTime;

            PlayerState observerState = GetFrameState(observer.PlayerId, observerRole, frame);
            PlayerState targetState = GetFrameState(target.PlayerId, targetRole, frame);

            float sqrDistance = (observerState.Position - targetState.Position).sqrMagnitude;

            if (sqrDistance <= 2f * 2f)
                return true;

            if (sqrDistance > 100f * 100f)
                return false;

            if (targetState.BypassUntil > now)
                return true;

            if (IsExceptionalObserver(observerState, target))
                return true;

            if (sqrDistance < GetForcedRangeSqr(target, targetRole, targetState, frame))
                return true;

            observerRoom = GetRoom(observerState, frame);
            targetRoom = GetRoom(targetState, frame);

            if (observerRoom != null && observerRoom != targetRoom)
            {
                VisibilityData visibility = Config.Instance.DebugPrimitives
                    ? VisibilityData.Get(observerRoom)
                    : (observerState.Visibility ??= VisibilityData.Get(observerRoom));

                if (!visibility.IsVisible(targetRoom))
                    return false;
            }
        }

        return !Config.Instance.RaycastAntiWallhack || RaycastVisibilityChecker.IsVisible(observer, target, observerRoom, targetRoom, now);
    }

    static PlayerState GetFrameState(int playerId, IFpcRole role, int frame)
    {
        PlayerState state = GetOrCreateState(playerId);

        if (state.Role != role)
        {
            state.Role = role;
            state.Scp049Sense = null;
            state.Scp096 = null;
            state.Scp096Tracker = null;
            state.Scp939Focus = null;
            state.Scp939Mimicry = null;
            state.ForcedRangeFrame = -1;
            state.RoomFrame = -1;
            state.Room = null;
            state.Visibility = null;

            switch (role)
            {
                case Scp049Role scp049:
                    scp049.SubroutineModule.TryGetSubroutine(out state.Scp049Sense);
                    break;

                case Scp096Role scp096:
                    state.Scp096 = scp096;
                    scp096.SubroutineModule.TryGetSubroutine(out state.Scp096Tracker);
                    break;

                case Scp939Role scp939:
                    scp939.SubroutineModule.TryGetSubroutine(out state.Scp939Focus);
                    scp939.SubroutineModule.TryGetSubroutine(out state.Scp939Mimicry);
                    break;
            }
        }

        if (state.Frame != frame)
        {
            state.Frame = frame;
            state.Position = role.FpcModule.Position;
        }

        return state;
    }

    static Room? GetRoom(PlayerState state, int frame)
    {
        if (state.RoomFrame != frame)
        {
            state.RoomFrame = frame;
            Room? room = VisibilityData.GetRoom(state.Position);

            if (room != state.Room)
            {
                state.Room = room;
                state.Visibility = null;
            }
        }

        return state.Room;
    }

    static void SaveVisibility(Player observer, Player target, bool visible)
    {
        if (!Config.Instance.SpectatorAntiWallhack)
            return;

        if (!VisiblePlayers.TryGetValue(observer, out HashSet<Player> visiblePlayers))
        {
            if (!visible)
                return;

            VisiblePlayers[observer] = visiblePlayers = [];
        }

        if (visible)
            visiblePlayers.Add(target);
        else
            visiblePlayers.Remove(target);
    }

    static void RemoveVisibility(Player player)
    {
        int id = player.PlayerId;

        if (id < _statesById.Length)
            _statesById[id] = null;

        VisiblePlayers.Remove(player);

        foreach (HashSet<Player> visiblePlayers in VisiblePlayers.Values)
            visiblePlayers.Remove(player);
    }

    static float GetForcedRangeSqr(Player target, IFpcRole role, PlayerState state, int frame)
    {
        if (state.ForcedRangeFrame == frame)
            return state.ForcedRangeSqr;

        state.ForcedRangeFrame = frame;

        Item? item = target.CurrentItem;
        // Night vision scopes do not count as emitting light.
        bool emitsLight = item is FirearmItem firearm ? firearm.FlashlightEnabled : item?.Base is ILightEmittingItem { IsEmittingLight: true };
        float range = emitsLight
            ? float.PositiveInfinity
            : ForcedVisibilityHelper.GetForcedVisibility(target, role, item, state.Scp939Focus, state.Scp939Mimicry);
        state.ForcedRangeSqr = range * range;

        return state.ForcedRangeSqr;
    }

    static bool IsExceptionalObserver(PlayerState observerState, Player target)
    {
        if (observerState.Scp049Sense is { HasTarget: true } sense && sense.Target == target.ReferenceHub)
            return true;

        return observerState.Scp096 is { StateController.RageState: Scp096RageState.Enraged }
            && observerState.Scp096Tracker?.Targets.Contains(target.ReferenceHub) == true;
    }
}

// LabApi has no landing event. Record the same grounded transition used by the game.
[HarmonyPatch(typeof(FirstPersonMovementModule), nameof(FirstPersonMovementModule.IsGrounded), MethodType.Setter)]
internal static class PlayerLandingPatch
{
    static void Prefix(FirstPersonMovementModule __instance, bool value)
    {
        if (value && !__instance._syncGrounded && Player.Get(__instance.Hub) is Player player)
            PlayerAntiWallHackModule.SetBypass(player, 0.5f);
    }
}
