using Interactables.Verification;
using LabApi.Features.Wrappers;
using LiteNetLib;
using Mirror.LiteNetLib4Mirror;
using PlayerRoles;
using PlayerRoles.PlayableScps.Scp953;
using Sunrise.API.Backtracking;
using System;

namespace Sunrise.Features.InteractionValidation;

internal class InteractionValidationModule : PluginModule
{
    public override string Name { get; } = "InteractionValidationModule";
    public override bool ShowName { get; } = false;

    protected override List<PluginModule> SubModules { get; } =
    [
        new AntiDoorManipulatorModule(),
        new HandCuffValidationModule(),
    ];

    const float MaxInteractionDistance = StandardDistanceVerification.DefaultMaxDistance * 1.4f;

    internal static bool CanInteract<T>(Player player, T target, int mask, Func<RaycastHit, T, bool> matches, float distance = MaxInteractionDistance)
    {
        Ray ray = new(GetCameraPosition(player), BacktrackHistory.Get(player).LatestForward);

        bool hasHit = Physics.Raycast(ray, out RaycastHit hit, distance, mask);
        bool allowed = hasHit && matches(hit, target);

        if (!allowed && TryGetNearbyHit(player, ray, distance, mask, out RaycastHit nearby))
        {
            hit = nearby;
            hasHit = true;
            allowed = matches(hit, target);
            Debug.DrawPoint(hit.point, (allowed ? Colors.Green : Colors.Red) * 50, 5f);
        }

        if (Config.Instance.DebugPrimitives)
        {
            Vector3 end = hasHit ? hit.point : ray.GetPoint(distance);
            Debug.DrawLine(ray.origin, end, (allowed ? Colors.Green : Colors.Red) * 50, 5f);
        }

        if (!allowed && Config.Instance.Debug)
        {
            string actual = hasHit ? $"{hit.collider.name} at {hit.distance:F2} m" : $"no hit within {distance:F2} m";
            Debug.Log($"Interaction blocked for {player.Nickname}. Expected {target}. Ray hit: {actual}.");
        }

        return allowed;
    }

    /// <summary>
    ///     Delay relative to the player's ping.
    /// </summary>
    internal static double GetLatency(Player player) =>
        LiteNetLib4MirrorServer.Peers.TryGetValue(player.ConnectionToClient.connectionId, out NetPeer peer)
            ? peer.Ping * 0.001 * player.ReferenceHub.searchCoordinator._serverDelayThreshold
            : 0d;

    /// <summary>
    ///     Creates a sphere that expands based on the player's ping and the server's TPS, in order to compensate for latency.
    /// </summary>
    internal static bool TryGetNearbyHit(Player player, Ray ray, float distance, int mask, out RaycastHit hit, float compensation = 2f)
    {
        hit = default;

        float pingRadius = Mathf.Clamp((float)GetLatency(player), 0f, 0.12f);
        float tpsRadius = 0.12f * Mathf.Clamp01(1f - (float)Server.Tps / 60f);
        float radius = (pingRadius + tpsRadius) * compensation;

        if (radius <= 0f || !Physics.SphereCast(ray, radius, out RaycastHit nearby, distance, mask))
            return false;

        Vector3 direction = nearby.point - ray.origin;

        if (nearby.distance <= 0f || direction.sqrMagnitude > distance * distance)
            return false;

        // A sphere can reach around a corner. Require a clear ray to the same collider.
        return Physics.Raycast(ray.origin, direction, out hit, distance, mask) && hit.collider == nearby.collider;
    }

    /// <summary>
    ///     Returns the camera position.
    /// </summary>
    static Vector3 GetCameraPosition(Player player)
    {
        Vector3 position = player.Camera.position;

        if (player.RoleBase is not Scp953Role scp953)
            return position;

        // The client applies these offsets in Scp953CameraShakeProvider.GetEffect.
        float offset = scp953.CurDisguiseProcess.CameraYOffset;

        if (scp953.SubroutineModule.TryGetSubroutine(out Scp953CameraShakeProvider camera))
        {
            SmoothBoolean hunt = camera._foxHunt.IsHunting;

            if (!hunt.FullyFalse)
                offset += camera._foxHuntCameraOffsetOverTime.Evaluate(hunt.TargetStateNormalized);

            offset *= camera.OtherShakesScale;
        }

        position.y += offset;
        return position;
    }
}
