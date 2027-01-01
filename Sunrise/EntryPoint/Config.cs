using Sunrise.API.Detections;
using System.ComponentModel;

namespace Sunrise.EntryPoint;

public sealed class Config
{
    public bool Debug { get; set; } = false;

    [Description("Enables some visual debugging features.")]
    public bool DebugPrimitives { get; set; } = false;

    [Description("Enables benchmarks to measure performance impact of various features on your server performance.")]
    public bool Benchmark { get; set; } = false;

    [Description("Enables update checking and notifies when the plugin needs to be updated.")]
    public bool CheckForUpdates { get; set; } = true;

    [Description("Automatically updates the plugin when a new version is available. Requires check_for_updates to be enabled.")]
    public bool AutoUpdate { get; set; } = true;

    [Description("The maximum latency for which the server has to account. Higher values give more authority to clients, lower values may decrease gameplay quality for players with higher latency.")]
    public float AccountedLatencySeconds { get; set; } = 0.3f;

    [Description("Toggle features separately: Significantly reduces wallhack usefulness using per-room visibility maps. Performance impact negligible.")]
    public bool AntiWallhack { get; set; } = true;

    [Description(
        "Completely cuts off wallhack past the sound range using precise line-of-sight checks. " +
        "Performance impact possible: ~1.3% of server time consumed with 30 players in proximity. " +
        "May cause issues with custom maps if transparent objects are using the default layer (0) instead of glass layer (14). " +
        "Works in combination with AntiWallhack."
    )]
    public bool RaycastAntiWallhack { get; set; } = true;

    [Description("Anti-wallhack for spectators. Spectators only see the players that are currently visible to a living player. (Overwatch still see all players) (There is a delay of approximately 0.3 seconds before players appear.)")]
    public bool SpectatorAntiWallhack { get; set; } = true;

    [Description("Checks hidden pickups about every 0.1 seconds and rechecks visible pickups after 1 second. In crowded areas, extra raycasts continue on the next update. " +
        "Pickups within 3 units of the observer or a directly visible pickup are shown within the normal visibility range. " +
        "Radios, active SCP-244 instances and thrown projectiles are excluded."
    )]
    public bool PickupAntiWallhack { get; set; } = true;

    [Description("If true, hide pickups only until the player first sees them. If false, check visible pickups again and hide them when they leave view.")]
    public bool PickupAntiWallhackKeepSeenPickupsVisible { get; set; } = false;

    [Description("Checks line of sight when a player starts picking up an item and detects pickups that finish too quickly.")]
    public bool PickupValidation { get; set; } = true;
    public DetectionConfig FastPickupDetectConfig { get; set; } = new DetectionConfig
    {
        DetectAction = ActionType.None,
        DetectBanDuration = 1577000000,
        DetectReport = false,
        DetectWebhook = "",
        KarmaPoints = 20,
        KarmaDuration = 60,
    };

    [Description("Prevents silent-aim and spinbots. Actually improves performance.")]
    public bool ServersideBacktrack { get; set; } = true;

    [Description("Prevents cheaters from ignoring tesla damage. Performance impact negligible.")]
    public bool ServersideTeslaDamage { get; set; } = true;

    [Description("Checks that players are looking at the door button, locker compartment or elevator panel they use.")]
    public bool DoorInteractionValidation { get; set; } = true;

    [Description("Requires a clear line of sight to the player being handcuffed.")]
    public bool HandCuffValidation { get; set; } = true;

    [Description("Detects suspicious upward movement and returns the player to their last server position, even during the detection cooldown.")]
    public bool AntiBigStep { get; set; } = true;

    [Description("Settings for confirmed BigStep detections in restricted areas. Limited to one detection per player every 10 seconds.")]
    public DetectionConfig AntiBigStepDetectConfig { get; set; } = new DetectionConfig
    {
        DetectAction = ActionType.Ban,
        DetectBanDuration = 1577000000,
        DetectReport = true,
        DetectWebhook = "",
        KarmaPoints = 0,
        KarmaDuration = 0,
    };

    [Description("Settings for possible BigStep detections outside restricted areas. Limited to one detection per player per second.")]
    public DetectionConfig PossibleAntiBigStepDetectConfig { get; set; } = new DetectionConfig
    {
        DetectAction = ActionType.None,
        DetectBanDuration = 1577000000,
        DetectReport = true,
        DetectWebhook = "",
        KarmaPoints = 10,
        KarmaDuration = 60,
    };

    [Description("Detects sustained bursts with unusually little recoil after accounting for aim movement. Detections use the configured NoRecoil action.")]
    public bool AntiNoRecoil { get; set; } = true;
    public DetectionConfig AntiNoRecoilDetectConfig { get; set; } = new DetectionConfig
    {
        DetectAction = ActionType.Ban,
        DetectBanDuration = 1577000000,
        DetectReport = true,
        DetectWebhook = "",
        KarmaPoints = 0,
        KarmaDuration = 0
    };

    [Description("Minimum number of active karma points a player needs to trigger karma_action. Points from all detection types count toward this total. Set to 0 to disable karma.")]
    public int MaxKarmaCount { get; set; } = 100;

    [Description("Applies Kick, Kill or Ban each time a player gains points and the new total is at least max_karma_count. " +
        "Ban uses detect_ban_duration from the triggering detection. Set to None to disable karma.")]
    public ActionType KarmaAction { get; set; } = ActionType.Ban;

    #region Singleton

    public Config() => Instance = this;
    public static Config Instance { get; private set; } = null!;

    #endregion
}
