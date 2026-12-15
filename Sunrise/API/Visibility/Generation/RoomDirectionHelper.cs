using LabApi.Features.Wrappers;
using System;
using System.Linq;
using MapGeneration;

namespace Sunrise.API.Visibility.Generation;

internal static class RoomDirectionHelper
{
    internal static Vector3Int[] GetSearchDirections(Room room, out bool known)
    {
        Vector3Int[]? directions = RoomVisibilityConfig.GetLocalDirections(room);

        known = directions != null;

        return directions == null ? RoomVisibilityConfig.DefaultDirections : ApplyRoomRotation(directions, room.Rotation);
    }

    static Vector3Int[] ApplyRoomRotation(Vector3Int[] directions, Quaternion rotation)
    {
        return directions.Select(d =>
        {
            Vector3 rotated = rotation * d;

            return new Vector3Int(
                Mathf.RoundToInt(rotated.x),
                Mathf.RoundToInt(rotated.y),
                Mathf.RoundToInt(rotated.z)
            );
        }).ToArray();
    }

    internal static Vector3Int? GetRoomCoords(Vector3Int cell) =>
        RoomIdentifier.RoomsByCoords.TryGetValue(cell, out var room) ? room.GetGridCoords() : null;

    internal static void IncludeDirection(Vector3Int startCoords, Vector3Int direction, bool knownConnected, HashSet<Vector3Int> visibleCoords)
    {
        if (direction.sqrMagnitude != 1)
            throw new ArgumentException("Direction must be normalized");

        Vector3Int currentCoords = startCoords + direction;
        Vector3Int previousCoords = startCoords;

        while (GetRoomCoords(currentCoords) is Vector3Int coords && (knownConnected || RoomConnectionChecker.AreConnected(previousCoords, currentCoords)))
        {
            visibleCoords.Add(coords);
            previousCoords = currentCoords;
            currentCoords += direction;
            knownConnected = false; // Only first room is guaranteed when direction is known
        }
    }
}
