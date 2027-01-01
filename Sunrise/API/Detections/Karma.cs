using LabApi.Features.Wrappers;
using System.Collections.ObjectModel;

namespace Sunrise.API.Detections;

public sealed class Karma
{
    static readonly Dictionary<string, List<Karma>> _cache = [];

    public static ReadOnlyDictionary<string, List<Karma>> Cache { get; } = new(_cache);

    public int Points { get; }
    public float ExpiresAt { get; }

    Karma(int points, int duration)
    {
        Points = points;
        ExpiresAt = Time.time + duration;
    }

    public static int GetKarma(Player player) => GetKarma(player.UserId);

    public static int GetKarma(string userId)
    {
        if (string.IsNullOrEmpty(userId) || !_cache.TryGetValue(userId, out List<Karma> karmas))
            return 0;

        int total = SumActive(karmas);

        if (karmas.Count == 0)
            _cache.Remove(userId);

        return total;
    }

    static int SumActive(List<Karma> karmas)
    {
        float now = Time.time;
        int points = 0;

        for (int i = karmas.Count - 1; i >= 0; i--)
        {
            Karma karma = karmas[i];

            if (karma.ExpiresAt > now)
                points += karma.Points;
            else
                karmas.RemoveAt(i);
        }

        return points;
    }

    internal static int Add(string userId, int points, int duration)
    {
        if (!_cache.TryGetValue(userId, out List<Karma> karmas))
            _cache[userId] = karmas = [];

        karmas.Add(new Karma(points, duration));
        return SumActive(karmas);
    }

    internal static void Clear() => _cache.Clear();
}
