using LabApi.Events.Arguments.ServerEvents;
using LabApi.Features.Wrappers;
using MapGeneration;

namespace Sunrise.Features.AntiBigStep
{
    internal class BannedPositions : PluginModule
    {
        public override string Name { get; } = "AntiBigStepBannedPositions";
        public override bool ShowName { get; } = false;

        static readonly Dictionary<RoomName, Vector3[]> RoomBannedStaticPositions = new()
        {
            { RoomName.Outside, [new(20, -7, -36), new(11, 7, -13)] },
            { RoomName.HczMicroHID, [new(3, 5, 5)] },
            { RoomName.HczTestroom, [new(0, 5, 5), new(3, 5, 5), new(-3, 5, 5)] },
            { RoomName.HczWarhead, [new(35, -71, 0), new(24, -71, 0)] },
        };

        static readonly List<Vector3> Positions = [];

        protected override void OnEnabled()
        {
            Handlers.ServerEvents.MapGenerated += OnMapGenerated;

            base.OnEnabled();
        }

        protected override void OnDisabled()
        {
            Handlers.ServerEvents.MapGenerated -= OnMapGenerated;

            base.OnDisabled();
        }

        static void OnMapGenerated(MapGeneratedEventArgs ev)
        {
            Positions.Clear();

            foreach (Room room in Room.List)
            {
                if (RoomBannedStaticPositions.TryGetValue(room.Name, out Vector3[] banned))
                {
                    foreach (Vector3 bannedPosition in banned)
                        Positions.Add(room.Transform.TransformPoint(bannedPosition));
                }

                if (room.Transform.name.Contains("HCZ_Intersection_Junk"))
                    Positions.Add(room.Transform.TransformPoint(new Vector3(0, 4, 2)));

                // Open an issue on GitHub if I forgot to include other favorite spots used by cheaters. github.com/ui2506/Sunrise/issues
            }
        }

        internal static bool Check(Room? room, Vector3 globalPosition)
        {
            if (room?.Zone == FacilityZone.LightContainment)
            {
                if (room.Shape is RoomShape.XShape or RoomShape.TShape or RoomShape.Straight or RoomShape.Curve)
                {
                    Vector3 localPosition = room.Transform.InverseTransformPoint(globalPosition);

                    if (localPosition.y > 3.2f)
                        return true;
                }
            }

            foreach (Vector3 banned in Positions)
            {
                if ((globalPosition - banned).sqrMagnitude < 5 * 5)
                    return true;
            }

            return false;
        }
    }
}
