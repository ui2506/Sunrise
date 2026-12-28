using LabApi.Features.Wrappers;
using MapGeneration;
using MapGeneration.Holidays;
using System;

namespace Sunrise.API.Visibility.Generation;

internal static class RoomVisibilityConfig
{
    static readonly Dictionary<RoomName, Vector3Int[]> KnownDirectionsRooms = new()
    {
        [RoomName.LczCheckpointA] = [Vector3Int.left],
        [RoomName.LczCheckpointB] = [Vector3Int.left],
        [RoomName.LczCheckpointC] = [Vector3Int.left],
        [RoomName.LczGreenhouse] = [Vector3Int.left, Vector3Int.right],
        [RoomName.LczGreenhouse2] = [Vector3Int.left, Vector3Int.right],

        [RoomName.HczCheckpointA] = [Vector3Int.left],
        [RoomName.HczCheckpointB] = [Vector3Int.left],
        [RoomName.HczCheckpointC] = [Vector3Int.left],
        [RoomName.HczWarhead] = [Vector3Int.forward, Vector3Int.back, Vector3Int.left],
        [RoomName.HczAcroamaticAbatement] = [Vector3Int.forward, Vector3Int.back, Vector3Int.left, Vector3Int.right],
        [RoomName.HczArmory] = [Vector3Int.forward, Vector3Int.back, Vector3Int.left],
        [RoomName.Hcz127] = [Vector3Int.forward, Vector3Int.back, Vector3Int.left],
        [RoomName.HczRampTunnel] = [Vector3Int.forward, Vector3Int.back, Vector3Int.left],
        [RoomName.HczWaysideIncinerator] = [Vector3Int.right, Vector3Int.back],
        [RoomName.Hcz079] = [Vector3Int.left],
        [RoomName.HczMicroHID] = [Vector3Int.left, Vector3Int.right],
        [RoomName.Hcz939] = [Vector3Int.right, Vector3Int.back],
        [RoomName.Hcz953] = [Vector3Int.right, Vector3Int.back],

        [RoomName.EzOfficeSmall] = [Vector3Int.forward, Vector3Int.back],
        [RoomName.EzIntercom] = [Vector3Int.left, Vector3Int.back],
    };

    // These variants share RoomName.Unnamed in LabApi.
    static readonly Dictionary<string, Vector3Int[]> KnownVariantDirections = new()
    {
        ["LCZ_Curve_Closet"] = [Vector3Int.back, Vector3Int.right],
        ["LCZ_TCross_Closet"] = [Vector3Int.forward, Vector3Int.back, Vector3Int.left],
        ["HCZ_Corner_Deep"] = [Vector3Int.back, Vector3Int.right],
        ["HCZ_Intersection_Junk"] = [Vector3Int.forward, Vector3Int.back, Vector3Int.left],
        ["HCZ_Intersection"] = [Vector3Int.forward, Vector3Int.back, Vector3Int.left],
    };

    // Surface interiors and the exterior in 15.0 use bounds instead of the facility grid.
    internal static Vector3Int? GetGridCoords(this RoomIdentifier? room) =>
        room is { NotAlignedWithGrid: false } ? room.MainCoords : null;

    internal static Vector3Int[]? GetLocalDirections(Room room)
    {
        if (room.Name == RoomName.Unnamed)
            return KnownVariantDirections.TryGetValue(GetVariant(room), out var variant) ? variant : null;

        return KnownDirectionsRooms.TryGetValue(room.Name, out var directions) ? directions : null;
    }

    internal static bool HasDiagonalVisibility(Room room)
    {
        switch (room.Name)
        {
            case RoomName.HczWarhead:
            case RoomName.HczAcroamaticAbatement:
            case RoomName.HczArmory:
                return true;

            case RoomName.Unnamed:
                string variant = GetVariant(room);

                return variant == "HCZ_Corner_Deep" || variant == "HCZ_Intersection_Junk";

            default:
                return false;
        }
    }

    static string GetVariant(Room room)
    {
        string name = room.GameObject.name.Split('(')[0].TrimEnd();

        if (HolidayUtils.IsAnyHolidayActive())
            name = name.Replace(HolidayUtils.GetActiveHoliday().ToString(), "").TrimEnd();

        if (name == "HCZ_Corner_Deep Variant" || name.StartsWith("HCZ_Corner_Deep Variant ", StringComparison.Ordinal))
            return "HCZ_Corner_Deep";

        return name;
    }

    public static readonly Vector3Int[] DefaultDirections =
    [
        Vector3Int.forward,
        Vector3Int.right,
        Vector3Int.back,
        Vector3Int.left,
    ];
}
