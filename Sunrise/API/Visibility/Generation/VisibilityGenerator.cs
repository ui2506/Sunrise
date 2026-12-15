using LabApi.Features.Wrappers;
using System;
using MapGeneration;

namespace Sunrise.API.Visibility.Generation;

internal static class VisibilityGenerator
{
    internal static void AddRoomAndNeighbors(HashSet<Vector3Int> visibleCoords, Room room)
    {
        if (room is null)
            throw new ArgumentNullException(nameof(room));

        if (visibleCoords is null)
            throw new ArgumentNullException(nameof(visibleCoords));

        if (room.Base.GetGridCoords() is not Vector3Int roomCoords)
            return;

        visibleCoords.Add(roomCoords);

        Vector3Int[] directions = RoomDirectionHelper.GetSearchDirections(room, out bool known);

        foreach (Vector3Int direction in directions)
            RoomDirectionHelper.IncludeDirection(roomCoords, direction, known, visibleCoords);

        foreach (RoomIdentifier identifier in room.Base.ConnectedRooms)
        {
            if (identifier.GetGridCoords() is not Vector3Int nearestRoomCoords)
                continue;

            visibleCoords.Add(nearestRoomCoords);

            Room nearestRoom = Room.Get(identifier);

            if (RoomVisibilityConfig.HasDiagonalVisibility(nearestRoom))
                AddDiagonalNeighbors(visibleCoords, nearestRoom, nearestRoomCoords);

            Vector3Int direction = roomCoords - nearestRoomCoords;

            if (direction.sqrMagnitude == 1)
                RoomDirectionHelper.IncludeDirection(nearestRoomCoords, direction, true, visibleCoords);
        }
    }

    static void AddDiagonalNeighbors(HashSet<Vector3Int> visibleCoords, Room neighbor, Vector3Int neighborCoords)
    {
        foreach (Vector3Int exit in RoomDirectionHelper.GetSearchDirections(neighbor, out _))
        {
            if (RoomDirectionHelper.GetRoomCoords(neighborCoords + exit) is Vector3Int coords)
                visibleCoords.Add(coords);
        }
    }
}
