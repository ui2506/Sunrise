using Sunrise.API.Backtracking;
using Sunrise.API.Detections;
using Sunrise.API.Visibility;
using Sunrise.Features.AntiBigStep;
using Sunrise.Features.AntiNoRecoil;
using Sunrise.Features.AntiWallHack;
using Sunrise.Features.DoorInteractionValidation;
using Sunrise.Features.ExploitPatches;
using Sunrise.Features.PickupValidation;
using Sunrise.Features.ServersideTeslaDamage;
using Sunrise.Features.Versioning;
using System;

namespace Sunrise.Utility;

public abstract class PluginModule
{
    public static List<PluginModule> Modules { get; } =
    [
        // API
        new DetectionHandler(),
        new BacktrackingModule(),
        new VisibilityModule(),

        // Features
        new AntiWallHackModule(),
        new AntiBigStepModule(),
        new AntiNoRecoilModule(),
        new PickupValidationModule(),
        new ServersideTeslaDamageModule(),
        new AntiDoorManipulatorModule(),
        new ExploitPatchesLoader(),
        new UpdateCheckModule(),
    ];

    public bool IsEnabled { get; private set; }

    public IReadOnlyList<PluginModule> ChildModules => SubModules;

    protected virtual List<PluginModule> SubModules { get; } = [];

    public abstract string Name { get; }
    public virtual bool ShowName { get; } = true;

    public static void EnableAll()
    {
        foreach (PluginModule module in Modules)
            module.Enable();
    }

    public static void DisableAll()
    {
        foreach (PluginModule module in Modules)
            module.Disable();
    }

    public void Enable()
    {
        if (IsEnabled)
            return;

        OnEnabled();

        Handlers.ServerEvents.WaitingForPlayers += OnReset;

        foreach (PluginModule module in SubModules)
            module.Enable();
    }

    public void Disable()
    {
        if (!IsEnabled)
            return;

        OnDisabled();

        Handlers.ServerEvents.WaitingForPlayers -= OnReset;

        foreach (PluginModule module in SubModules)
            module.Disable();

        OnReset();
    }

    protected virtual void OnEnabled()
    {
        IsEnabled = true;
    }

    protected virtual void OnDisabled()
    {
        IsEnabled = false;
    }

    protected virtual void OnReset() { }
}
