using Interactables;
using InventorySystem.Disarming;
using LabApi.Events.Arguments.PlayerEvents;

namespace Sunrise.Features.InteractionValidation;

internal class HandCuffValidationModule : PluginModule
{
    public override string Name { get; } = "HandCuffValidationModule";

    static readonly AutoBenchmark Benchmark = new("HandCuffValidationModule.OnCuffing");

    static readonly float MaxCuffDistance = Mathf.Sqrt(DisarmingHandlers.ServerDisarmingDistanceSqrt);

    protected override void OnEnabled()
    {
        if (!Config.Instance.HandCuffValidation)
        {
            Debug.Log("HandCuffValidation module disabled according to the config!");
            return;
        }

        Handlers.PlayerEvents.Cuffing += OnCuffing;

        base.OnEnabled();
    }

    protected override void OnDisabled()
    {
        Handlers.PlayerEvents.Cuffing -= OnCuffing;

        base.OnDisabled();
    }

    static void OnCuffing(PlayerCuffingEventArgs ev)
    {
        if (ev.Player == null || !ev.Player.IsPlayer)
            return;

        using var measurement = Benchmark.Start();

        ReferenceHub? target = ev.Target?.ReferenceHub;

        if (target == null)
            return;

        int mask = InteractionCoordinator.RaycastMask | (int)Mask.PlayerObstacles;

        if (!InteractionValidationModule.CanInteract(ev.Player, target, mask, MatchesPlayer, MaxCuffDistance))
            ev.IsAllowed = false;
    }

    static bool MatchesPlayer(RaycastHit hit, ReferenceHub target) => hit.transform.GetComponentInParent<ReferenceHub>() == target;
}
