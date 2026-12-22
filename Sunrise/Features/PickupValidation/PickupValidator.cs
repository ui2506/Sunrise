using InventorySystem.Items.Pickups;
using LabApi.Events.Arguments.Interfaces;
using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Features.Wrappers;
using Sunrise.API.Backtracking;
using Sunrise.Features.InteractionValidation;

namespace Sunrise.Features.PickupValidation;

internal static class PickupValidator
{
    static readonly AutoBenchmark SearchBenchmark = new("PickupValidator.OnSearchingPickup");
    static readonly AutoBenchmark PickupTimeBenchmark = new("PickupValidator.OnPickingUp");

    internal static readonly Dictionary<Player, float> TemporaryPlayerBypass = [];
    static readonly Dictionary<Player, (Pickup Pickup, float StartTime, float Duration)> Searches = [];

    internal static void OnSearchingPickup(PlayerSearchingPickupEventArgs ev)
    {
        using var measurement = SearchBenchmark.Start();

        if (!ev.IsAllowed)
            return;

        if (TemporaryPlayerBypass.TryGetValue(ev.Player, out float time) && time > Time.time)
            return;

        Searches.Remove(ev.Player);

        if (ev.Pickup.Transform.localScale == Vector3.one && ev.Pickup is not BodyArmorPickup && !CanPickUp(ev.Player, ev.Pickup))
        {
            ev.IsAllowed = false;
            return;
        }

        float duration = ev.Pickup.Base.SearchTimeForPlayer(ev.Player.ReferenceHub);

        if (duration < 0.1f)
            return;

        Searches[ev.Player] = (ev.Pickup, Time.time, duration);
    }

    internal static void OnPickingUp<T>(T ev) where T : IPlayerEvent, IPickupEvent, ICancellableEvent
    {
        if (ev.Player == null)
            return;

        using var measurement = PickupTimeBenchmark.Start();

        if (!Searches.TryGetValue(ev.Player, out var search) || search.Pickup != ev.Pickup)
            return;

        float elapsed = Time.time - search.StartTime;
        float earlyBy = search.Duration - elapsed;

        double latencyAllowance = InteractionValidationModule.GetLatency(ev.Player);
        double excess = earlyBy - latencyAllowance;

        if (excess > 0.1f)
        {
            string details = $"{ev.Pickup.Type}: finished in {elapsed:F3}s (expected {search.Duration:F3}s, {earlyBy:F3}s early). Latency allowance: {latencyAllowance:F3}s, excess: {excess:F3}s (threshold: 0.100s).";

            Config.Instance.FastPickupDetectConfig.Handle(ev.Player, "FastPickup", details);
            ev.IsAllowed = false;
        }

        Searches.Remove(ev.Player);
    }

    internal static void Clear()
    {
        Searches.Clear();
        TemporaryPlayerBypass.Clear();
    }

    static bool CanPickUp(Player player, Pickup pickup)
    {
        Ray ray = new(player.Camera.position, BacktrackHistory.Get(player).LatestForward);

        const int mask = (int)(Mask.HitregObstacles | Mask.Pickups);
        if (!Physics.Raycast(ray, out RaycastHit hit, 3f, mask) || hit.collider.GetComponentInParent<ItemPickupBase>() != pickup.Base)
        {
            if (!InteractionValidationModule.TryGetNearbyHit(player, ray, 3f, mask, out hit) || hit.collider.GetComponentInParent<ItemPickupBase>() != pickup.Base)
                return false;
        }

        Debug.DrawLine(ray.origin, hit.point, Colors.Blue * 50, 15);
        return true;
    }
}
