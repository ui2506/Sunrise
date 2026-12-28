using LabApi.Features.Wrappers;
using PlayerRoles.FirstPersonControl;
using MathExtensions = Sunrise.Utility.MathExtensions;

namespace Sunrise.API.Backtracking;

/// <summary>
///     Records a history of player's positions and rotations for later use.
/// </summary>
public class BacktrackHistory(ReferenceHub hub)
{
    const float AcceptedDistance = 0.02f;
    const float AcceptedAngle = 0.1f;

    internal static readonly Dictionary<ReferenceHub, BacktrackHistory> Dictionary = [];

    public readonly CircularBuffer<BacktrackEntry> Entries = new(System.Math.Max(2, (int)(Config.Instance.AccountedLatencySeconds * 60)));

    internal long RecordedCount { get; private set; }

    public Vector3 LatestForward => Entries.IsEmpty ? hub.PlayerCameraReference.forward : Entries.Front().Rotation * Vector3.forward;

    public void RecordEntry(Vector3 position, Quaternion rotation)
    {
        Entries.PushFront(new(position, rotation));
        RecordedCount++;
    }

    /// <summary>
    ///     When players move quickly, their position history may not contain the latest data because of latency.
    ///     This method forecasts the player's position to account for this.
    /// </summary>
    public void ForecastEntry()
    {
        if (Entries.IsEmpty)
            return;

        Vector3 velocity;
        Vector3 position;

        if (hub.roleManager.CurrentRole is IFpcRole fpcRole)
        {
            velocity = fpcRole.FpcModule.Motor.Velocity;
            position = fpcRole.FpcModule.Position;
        }
        else
        {
            velocity = Vector3.zero;
            position = hub.transform.position;
        }

        float speed = velocity.magnitude;
        float forecastDistance = speed * Config.Instance.AccountedLatencySeconds;

        if (forecastDistance < AcceptedDistance)
            return;


        Vector3 direction = velocity / speed;

        if (forecastDistance > 0.4f && Physics.Raycast(position, direction, out RaycastHit hit, forecastDistance, (int)Mask.PlayerObstacles))
            forecastDistance = hit.distance - 0.4f;

        forecastDistance = Mathf.Clamp01(forecastDistance);

        Vector3 forecastPosition = position + direction * forecastDistance;

        BacktrackEntry forecastEntry = new(forecastPosition, Entries.Front().Rotation)
        {
            IsForecast = true,
            Timestamp = Time.time + Config.Instance.AccountedLatencySeconds,
        };

        Entries.PushFront(forecastEntry);
        Debug.DrawPoint(forecastPosition, Color.yellow * 50);
    }

    public BacktrackEntry GetClosest(BacktrackEntry claimed)
    {
        BacktrackEntry best = default;
        EntryMatchFlags matchFlags = EntryMatchFlags.None;

        float minSqrDistance = float.MaxValue;
        float minAngle = float.MaxValue;

        if (Entries.Size < 2)
            return default;

        BacktrackEntry newest = Entries.Front();

        for (int i = 1; i < Entries.Size; i++)
        {
            BacktrackEntry oldest = Entries[i];

            Debug.DrawLine(oldest.Position, newest.Position, Colors.Blue * 50);
            Debug.DrawLine(newest.Position, newest.Position + newest.Rotation * Vector3.forward, Colors.Blue * 50);

            if ((matchFlags & EntryMatchFlags.Position) == 0 &&
                TryFindBetterPosition(oldest, newest, claimed, ref best, ref minSqrDistance) && minSqrDistance < AcceptedDistance)
            {
                matchFlags |= EntryMatchFlags.Position;
            }

            if ((matchFlags & EntryMatchFlags.Rotation) == 0 &&
                TryFindBetterRotation(newest, claimed, ref best, ref minAngle) && minAngle < AcceptedAngle)
            {
                matchFlags |= EntryMatchFlags.Rotation;
            }

            if (matchFlags == EntryMatchFlags.All)
                break;

            newest = oldest;
        }

        return best;
    }

    static bool TryFindBetterPosition(BacktrackEntry oldest, BacktrackEntry newest, BacktrackEntry claimed, ref BacktrackEntry best, ref float minSqrDistance)
    {
        float t = MathExtensions.GetClosestT(newest.Position, oldest.Position, claimed.Position);

        Vector3 lerpedPosition = t switch
        {
            0f => newest.Position,
            1f => oldest.Position,
            _ => Vector3.Lerp(newest.Position, oldest.Position, t),
        };

        float sqrDistance = MathExtensions.SqrDistance(claimed.Position, lerpedPosition);

        if (sqrDistance < minSqrDistance)
        {
            minSqrDistance = sqrDistance;

            // Add a little bit of client authority.
            // Increases the accuracy without meaningfully harming the security
            best.Position = Vector3.MoveTowards(lerpedPosition, claimed.Position, 0.1f);
            best.Timestamp = Mathf.Lerp(newest.Timestamp, oldest.Timestamp, t);

            return true;
        }

        return false;
    }

    static bool TryFindBetterRotation(BacktrackEntry newest, BacktrackEntry claimed, ref BacktrackEntry best, ref float minAngle)
    {
        float angle = Quaternion.Angle(newest.Rotation, claimed.Rotation);

        if (angle < minAngle)
        {
            minAngle = angle;
            best.Rotation = Quaternion.RotateTowards(newest.Rotation, claimed.Rotation, 1);
            
            return true;
        }

        return false;
    }

    public static BacktrackHistory Get(Player player) => Get(player.ReferenceHub);

    public static BacktrackHistory Get(ReferenceHub hub)
    {
        if (!Dictionary.TryGetValue(hub, out BacktrackHistory history))
            Dictionary[hub] = history = new(hub);

        return history;
    }
}
