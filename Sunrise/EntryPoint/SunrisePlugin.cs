using HarmonyLib;
using LabApi.Loader.Features.Plugins;
using Sunrise.Features.Versioning;
using System;

namespace Sunrise.EntryPoint;

public sealed class SunrisePlugin : Plugin<Config>
{
    public override string Name { get; } = "Sunrise";
    public override string Author { get; } = "ui_2506 (The author of the first Exiled versions is BanalnyBanan)";
    public override Version Version { get; } = new(2, 7, 2);
    public override string Description { get; } = "AntiCheat";
    public override Version RequiredApiVersion { get; } = LabApi.Features.LabApiProperties.CurrentVersion;

    public static Harmony Harmony { get; } = new("Sunrise");

    public override void Enable()
    {
        PluginModule.EnableAll();
        Handlers.ServerEvents.RoundRestarted += AutoBenchmark.OnRoundRestarted;

        ServerListVersionPatch.Tag = $" <color=#00000000><size=1>Sunrise {Version}</size></color>";
        Harmony.CreateClassProcessor(typeof(ServerListVersionPatch)).Patch();

        UpdateCheckModule.CurrentVersion = Version;
        UpdateCheckModule.Path = FilePath;
    }

    public override void Disable()
    {
        Handlers.ServerEvents.RoundRestarted -= AutoBenchmark.OnRoundRestarted;
        AutoBenchmark.ResetAll();

        PluginModule.DisableAll();

        Harmony.UnpatchAll(Harmony.Id);
    }
}
