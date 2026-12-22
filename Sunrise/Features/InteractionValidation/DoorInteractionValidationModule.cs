using Interactables;
using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Features.Enums;
using LabApi.Features.Wrappers;
using PlayerRoles.FirstPersonControl;

namespace Sunrise.Features.InteractionValidation;

internal class AntiDoorManipulatorModule : PluginModule
{
    public override string Name { get; } = "AntiDoorManipulator, AntiLockerManipulator, AntiElevatorManipulator";

    static readonly AutoBenchmark DoorBenchmark = new("AntiDoorManipulatorModule.OnInteractingDoor");
    static readonly AutoBenchmark LockerBenchmark = new("AntiDoorManipulatorModule.OnInteractingLocker");
    static readonly AutoBenchmark ElevatorBenchmark = new("AntiDoorManipulatorModule.OnInteractingElevator");

    protected override void OnEnabled()
    {
        if (!Config.Instance.DoorInteractionValidation)
        {
            Debug.Log("DoorInteractionValidation module disabled according to the config!");
            return;
        }

        Handlers.PlayerEvents.InteractingDoor += OnInteractingDoor;
        Handlers.PlayerEvents.InteractingLocker += OnInteractingLocker;
        Handlers.PlayerEvents.InteractingElevator += OnInteractingElevator;

        base.OnEnabled();
    }

    protected override void OnDisabled()
    {
        Handlers.PlayerEvents.InteractingDoor -= OnInteractingDoor;
        Handlers.PlayerEvents.InteractingLocker -= OnInteractingLocker;
        Handlers.PlayerEvents.InteractingElevator -= OnInteractingElevator;

        base.OnDisabled();
    }

    static void OnInteractingDoor(PlayerInteractingDoorEventArgs ev)
    {
        if (!ev.IsAllowed || !ev.CanOpen)
            return;

        if (ev.Door.DoorName == DoorName.Lcz330Chamber || ev.Player.RoleBase is not IFpcRole || ev.Player.IsNoclipEnabled)
            return;

        using var measurement = DoorBenchmark.Start();

        if (CanInteract(ev.Player, ev.Door.Base))
            return;

        if (Config.Instance.Debug)
            ev.CanOpen = false;
        else
            ev.IsAllowed = false;
    }

    static void OnInteractingLocker(PlayerInteractingLockerEventArgs ev)
    {
        if (!ev.IsAllowed || ev.Player.RoleBase is not IFpcRole || ev.Player.IsNoclipEnabled)
            return;

        using var measurement = LockerBenchmark.Start();

        if (!CanInteract(ev.Player, ev.Locker.Base, ev.Chamber.Id))
            ev.IsAllowed = false;
    }

    static void OnInteractingElevator(PlayerInteractingElevatorEventArgs ev)
    {
        if (!ev.IsAllowed || ev.Player.RoleBase is not IFpcRole || ev.Player.IsNoclipEnabled)
            return;

        using var measurement = ElevatorBenchmark.Start();

        if (!CanInteract(ev.Player, ev.Panel.Target, ev.Panel.ColliderId))
            ev.IsAllowed = false;
    }

    static bool CanInteract(Player player, MonoBehaviour target, byte? colliderId = null)
    {
        int mask = InteractionCoordinator.RaycastMask & ~(int)(Mask.PlayerObjects | Mask.PlayerHitbox);

        return InteractionValidationModule.CanInteract(player, (target, colliderId), mask, MatchesButton);
    }

    static bool MatchesButton(RaycastHit hit, (MonoBehaviour Target, byte? ColliderId) expected)
    {
        if (!hit.collider.TryGetComponent(out InteractableCollider button) && hit.collider.transform.parent is Transform parent)
            parent.TryGetComponent(out button);

        return button != null && button.Target == expected.Target &&
            (!expected.ColliderId.HasValue || button.ColliderId == expected.ColliderId);
    }
}
