using CustomPlayerEffects;
using LabApi.Events.Arguments.PlayerEvents;
using NorthwoodLib.Pools;
using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Utf8Json;

namespace Sunrise.Features.Versioning;

internal sealed class UpdateCheckModule : PluginModule
{
    public const string LatestReleaseUrl = "https://api.github.com/repos/ui2506/Sunrise/releases/latest";
    static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(10) };

    public static Version CurrentVersion { get; internal set; } = null!;
    public static string Path { get; internal set; } = null!;
    public static Version? LatestVersion { get; private set; }
    public static string? ReleaseUrl { get; private set; }

    public override string Name { get; } = "UpdateCheck";
    public override bool ShowName { get; } = false;

    static Task UpdateCheckTask = null!;

    protected override void OnEnabled()
    {
        if (!Config.Instance.CheckForUpdates)
        {
            Debug.Log("UpdateCheck module disabled according to the config!");
            return;
        }

        UpdateCheckTask = Task.Run(async () => await CheckForUpdate());

        Handlers.PlayerEvents.Joined += OnJoined;
        Handlers.ServerEvents.WaitingForPlayers += OnWaitingForPlayers;

        base.OnEnabled();
    }

    protected override void OnDisabled()
    {
        Handlers.PlayerEvents.Joined -= OnJoined;
        Handlers.ServerEvents.WaitingForPlayers -= OnWaitingForPlayers;

        base.OnDisabled();
    }

    static void OnJoined(PlayerJoinedEventArgs ev)
    {
        StringBuilder builder = StringBuilderPool.Shared.Rent();
        builder.AppendLine($"Sunrise {CurrentVersion}");
        builder.AppendLine($"Active modules:");

        foreach (PluginModule module in Modules)
        {
            if (!module.IsEnabled)
                continue;

            if (module.ShowName)
                builder.AppendLine(module.Name);

            foreach (PluginModule submodule in module.ChildModules)
            {
                if (submodule.ShowName)
                    builder.AppendLine(submodule.Name);
            }
        }

        ev.Player.SendConsoleMessage(builder.ToString());

        StringBuilderPool.Shared.Return(builder);
    }

    static void OnWaitingForPlayers()
    {
        _ = UpdateCheckTask.ContinueWith(async _ =>
        {
            await TryNotify();

            if (Config.Instance.AutoUpdate)
                await TryUpdate();

        }, TaskContinuationOptions.OnlyOnRanToCompletion).Unwrap();
    }

    static async Task TryUpdate()
    {
        if (LatestVersion is not { } version || version <= CurrentVersion)
            return;

        if (ReleaseUrl is not { } releaseUrl || !releaseUrl.StartsWith("https://github.com/ui2506/Sunrise/releases/tag/", StringComparison.Ordinal))
            return;

        try
        {
            Log.Warn($"Sunrise is preparing to update from {CurrentVersion} to {version}.");

            string downloadUrl = releaseUrl.Replace("/releases/tag/", "/releases/download/") + "/Sunrise.dll";

            using HttpRequestMessage request = new(HttpMethod.Get, downloadUrl);
            request.Headers.UserAgent.ParseAdd("Sunrise");
            request.Headers.Accept.ParseAdd("application/octet-stream");

            using HttpResponseMessage response = await Client.SendAsync(request);
            response.EnsureSuccessStatusCode();

            byte[] data = await response.Content.ReadAsByteArrayAsync();

            string temporaryPath = $"{Path}.{Guid.NewGuid():N}.tmp";

            try
            {
                File.WriteAllBytes(temporaryPath, data);

                if (System.Reflection.AssemblyName.GetAssemblyName(temporaryPath).Name != typeof(SunrisePlugin).Assembly.GetName().Name)
                    throw new BadImageFormatException("The release asset is not a Sunrise assembly.");

                File.Replace(temporaryPath, Path, null);
            }
            finally
            {
                File.Delete(temporaryPath);
            }

            ServerStatic.StopNextRound = ServerStatic.NextRoundAction.Restart;

            Log.Warn($"Sunrise {version} has been downloaded to {Path}.\nThe server will be restarted next round.");
        }
        catch (Exception exception)
        {
            Log.Error($"[UpdateCheck] Could not download update ({exception.GetType().Name}).");
        }
    }

    static async Task TryNotify()
    {
        if (LatestVersion is not null && LatestVersion > CurrentVersion)
            Log.Warn($"Sunrise {CurrentVersion} is no longer supported. Download Sunrise {LatestVersion} at {ReleaseUrl}");
    }

    static async Task CheckForUpdate()
    {
        try
        {
            using HttpRequestMessage request = new(HttpMethod.Get, LatestReleaseUrl);
            request.Headers.UserAgent.ParseAdd("Sunrise");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");

            using HttpResponseMessage response = await Client.SendAsync(request);
            response.EnsureSuccessStatusCode();

            string json = await response.Content.ReadAsStringAsync();

            Dictionary<string, object> release = JsonSerializer.Deserialize<Dictionary<string, object>>(json);

            if (!release.TryGetValue("tag_name", out object? tag) || tag is not string tagName || !Version.TryParse(tagName.TrimStart('v', 'V'), out var latestVersion))
                return;

            if (latestVersion.Major != CurrentVersion.Major)
                return;

            LatestVersion = latestVersion;

            if (release.TryGetValue("html_url", out object? url) && url is string { Length: > 0 } releaseUrl)
                ReleaseUrl = releaseUrl;
        }
        catch (Exception exception)
        {
            Log.Error($"[UpdateCheck] Could not check for updates ({exception.GetType().Name}).");
        }
    }
}
