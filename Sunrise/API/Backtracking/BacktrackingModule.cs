using LabApi.Events.Arguments.PlayerEvents;
using Sunrise.Features.ServersideBacktrack;

namespace Sunrise.API.Backtracking;

/// <summary>
///     Serverside backtrack works by recording a precise history of player positions and rotations.
///     When a player shoots, the server finds the best values from the history instead of blindly trusting the client over their position and rotation values.
///     This prevents any cheats that include shooting in a different direction than the actual one.
/// </summary>
internal class BacktrackingModule : PluginModule
{
    public override string Name { get; } = "ServersideBacktrack";

    protected override void OnEnabled()
    {
        Config config = Config.Instance;

        if (!config.ServersideBacktrack && !config.PickupValidation && !config.AntiNoRecoil && !config.DoorInteractionValidation && !config.HandCuffValidation)
            return;

        SunrisePlugin.Harmony.CreateClassProcessor(typeof(FpcMouseLookPatch)).Patch();

        if (config.ServersideBacktrack)
        {
            SunrisePlugin.Harmony.CreateClassProcessor(typeof(BacktrackOverridePatch)).Patch();
            //SunrisePlugin.Harmony.CreateClassProcessor(typeof(Scp096TrackerPatch)).Patch();
        }

        Handlers.ServerEvents.RoundRestarted += OnReset;
        Handlers.PlayerEvents.ChangedRole += OnChangedRole;

        base.OnEnabled();
    }

    protected override void OnDisabled()
    {
        Handlers.ServerEvents.RoundRestarted -= OnReset;
        Handlers.PlayerEvents.ChangedRole -= OnChangedRole;

        base.OnDisabled();
    }

    protected override void OnReset() => BacktrackHistory.Dictionary.Clear();

    static void OnChangedRole(PlayerChangedRoleEventArgs ev) => BacktrackHistory.Dictionary.Remove(ev.Player.ReferenceHub);
}
