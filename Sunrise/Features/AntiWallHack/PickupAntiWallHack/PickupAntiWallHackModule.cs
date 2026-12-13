using HarmonyLib;
using InventorySystem.Items;
using InventorySystem.Items.Pickups;
using InventorySystem.Items.ThrowableProjectiles;
using InventorySystem.Items.Usables.Scp244;
using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Features.Wrappers;
using MapGeneration;
using Mirror;
using PlayerRoles;
using PlayerRoles.FirstPersonControl;
using PlayerRoles.PlayableScps.Scp079;
using Sunrise.API.Visibility;

namespace Sunrise.Features.AntiWallHack.PickupAntiWallHack;

internal class PickupAntiWallHackModule : PluginModule
{
    public override string Name { get; } = "PickupAntiWallHack";

    static readonly AutoBenchmark DestroyBenchmark = new("PickupAntiWallHackModule.OnPickupDestroyed");
    static readonly AutoBenchmark SpectatorBenchmark = new("PickupAntiWallHackModule.OnChangedSpectator");
    static readonly AutoBenchmark UpdateBenchmark = new("PickupAntiWallHackModule.OnUpdate (total)");
    static readonly AutoBenchmark ObserverBenchmark = new("PickupAntiWallHackModule.AllowObserver");

    const float NearDistanceSquared = 3f * 3f;
    const float HiddenCheckInterval = 0.1f;
    const float VisibleCheckInterval = 1f;
    const int UpdateGroups = 6;
    const int MaxRaysPerPlayer = 96;

    readonly struct PickupEntry(ItemPickupBase item, NetworkIdentity identity, Vector3 position, Room? room, bool excluded)
    {
        public readonly ItemPickupBase Item = item;
        public readonly NetworkIdentity Identity = identity;
        public readonly Vector3 Position = position;
        public readonly Room? Room = room;
        public readonly bool Excluded = excluded;
    }

    sealed class PlayerVisibility
    {
        // Only shown pickups are stored. A neighbour cannot reveal another neighbour.
        public readonly Dictionary<ItemPickupBase, (bool Direct, float NextCheck)> Visible = [];
        public int NextPickup;
        public int Version;
        public bool NeedsFullPrune = true;
        public (Player? Target, int TargetVersion, int OwnVersion, int PickupVersion, bool ShowAll) LastSync = (null, -1, -1, -1, false);
    }

    static readonly Dictionary<Player, PlayerVisibility> Players = [];
    static readonly Dictionary<ItemPickupBase, PickupPoints> Points = [];
    static readonly Dictionary<ItemPickupBase, (Vector3 Position, Room? Room)> PickupRooms = [];
    static readonly List<PickupEntry> Pickups = [];
    static readonly List<ItemPickupBase> StaleVisible = [];
    static readonly List<Vector3> DirectPositions = [];
    static readonly List<(PickupEntry Entry, bool WasKnown, float NextCheck)> Candidates = [];

    static int lastSlot = -1;
    static int group;
    static int snapshotCycle = -1;
    static bool snapshotDirty = true;
    static int pickupSetVersion;
    static int pickupSetHash;

    static bool KeepSeen;

    protected override void OnEnabled()
    {
        if (!Config.Instance.PickupAntiWallhack)
        {
            Debug.Log("PickupAntiWallhack module disabled according to the config!");
            return;
        }

        SunrisePlugin.Harmony.CreateClassProcessor(typeof(PickupObserverPatch)).Patch();

        StaticUnityMethods.OnUpdate += OnUpdate;
        ItemPickupBase.OnPickupDestroyed += OnPickupDestroyed;
        Handlers.PlayerEvents.Left += OnLeft;
        Handlers.PlayerEvents.ChangedRole += OnChangedRole;

        if (Config.Instance.SpectatorAntiWallhack)
            Handlers.PlayerEvents.ChangedSpectator += OnChangedSpectator;

        KeepSeen = Config.Instance.PickupAntiWallhackKeepSeenPickupsVisible;

        base.OnEnabled();
    }

    protected override void OnDisabled()
    {
        StaticUnityMethods.OnUpdate -= OnUpdate;
        ItemPickupBase.OnPickupDestroyed -= OnPickupDestroyed;
        Handlers.PlayerEvents.Left -= OnLeft;
        Handlers.PlayerEvents.ChangedRole -= OnChangedRole;
        Handlers.PlayerEvents.ChangedSpectator -= OnChangedSpectator;

        base.OnDisabled();
    }

    protected override void OnReset()
    {
        Points.Clear();
        PickupRooms.Clear();
        Players.Clear();
        Pickups.Clear();
        StaleVisible.Clear();
        Candidates.Clear();
        DirectPositions.Clear();
        lastSlot = -1;
        group = 0;
        snapshotCycle = -1;
        snapshotDirty = true;
        pickupSetVersion = 0;
        pickupSetHash = 0;
    }

    static void OnPickupDestroyed(ItemPickupBase pickup)
    {
        using var measurement = DestroyBenchmark.Start();

        Points.Remove(pickup);
        PickupRooms.Remove(pickup);
        snapshotDirty = true;

        NetworkIdentity identity = pickup.netIdentity;

        if (identity.destroyCalled && identity.observers.Count > 0)
        {
            NetworkServer.SendToObservers(identity, new ObjectDestroyMessage { netId = identity.netId });
            identity.ClearObservers();
        }

        foreach (PlayerVisibility state in Players.Values)
        {
            if (state.Visible.Remove(pickup))
                state.Version++;
        }
    }

    static void OnLeft(PlayerLeftEventArgs ev) => Players.Remove(ev.Player);

    static void OnChangedRole(PlayerChangedRoleEventArgs ev)
    {
        if (!KeepSeen)
        {
            Players.Remove(ev.Player);
            return;
        }

        if (Players.TryGetValue(ev.Player, out PlayerVisibility state))
        {
            state.NeedsFullPrune = true;
            state.LastSync = (null, -1, -1, -1, false);
        }
    }

    static void OnChangedSpectator(PlayerChangedSpectatorEventArgs ev)
    {
        using var measurement = SpectatorBenchmark.Start();

        if (ev.NewTarget != null)
        {
            EnsurePickupsFresh(snapshotCycle >= 0 ? snapshotCycle : 0);
            SyncObserver(ev.Player, ev.NewTarget, force: true);
        }
    }

    static void OnUpdate()
    {
        using var measurement = UpdateBenchmark.Start();

        float now = Time.time;
        int slot = Mathf.FloorToInt(now * (UpdateGroups / HiddenCheckInterval));

        if (slot == lastSlot)
            return;

        lastSlot = slot;
        group = (group + 1) % UpdateGroups;

        int cycle = slot / UpdateGroups;
        bool ensured = false;

        foreach (Player player in Player.List)
        {
            if (player.PlayerId % UpdateGroups != group || !player.IsPlayer || !player.IsReady)
                continue;

            if (!ensured)
            {
                EnsurePickupsFresh(cycle);
                ensured = true;
            }

            if (player.Role == RoleTypeId.Spectator || (player.RoleBase is not IFpcRole && player.RoleBase is not Scp079Role))
            {
                SyncObserver(player, player.Role == RoleTypeId.Spectator ? player.CurrentlySpectating : null);
                continue;
            }

            UpdatePlayer(player, now);
        }
    }

    static void EnsurePickupsFresh(int cycle)
    {
        if (!snapshotDirty && snapshotCycle == cycle)
            return;

        snapshotDirty = false;
        snapshotCycle = cycle;
        Pickups.Clear();

        int hash = 0;

        foreach (Pickup pickup in Pickup.List)
        {
            if (!pickup.IsSpawned)
                continue;

            ItemPickupBase item = pickup.Base;

            NetworkIdentity identity = pickup.NetworkIdentity;

            Vector3 position = item.Position;

            bool excluded = IsExcluded(item);

            Room? room = excluded ? 
                null 
                : GetPickupRoom(item, position);

            Pickups.Add(new PickupEntry(item, identity, position, room, excluded));

            unchecked
            {
                hash = (hash * 31) ^ (int)identity.netId ^ (excluded ? 0x55555555 : 0);
            }
        }

        unchecked
        {
            hash = (hash * 31) ^ Pickups.Count;
        }

        if (hash != pickupSetHash)
        {
            pickupSetHash = hash;
            pickupSetVersion++;
        }
    }

    static Room? GetPickupRoom(ItemPickupBase item, Vector3 position)
    {
        if (PickupRooms.TryGetValue(item, out var cached) && cached.Position == position)
            return cached.Room;

        Room? room = Room.GetRoomAtPosition(position);
        PickupRooms[item] = (position, room);
        return room;
    }

    static PlayerVisibility GetState(Player player)
    {
        if (!Players.TryGetValue(player, out var state))
            Players[player] = state = new();

        return state;
    }

    static void UpdatePlayer(Player player, float now)
    {
        PlayerVisibility state = GetState(player);
        NetworkConnectionToClient connection = player.ConnectionToClient;

        Vector3 camera = player.RoleBase is Scp079Role scp079 ? scp079.CameraPosition : player.Camera.position;

        Room? observerRoom = VisibilityData.GetRoom(camera);

        VisibilityData? visibleRooms = null;

        float range = observerRoom?.Zone == FacilityZone.Surface ? 50f * 50f : 30f * 30f;

        int raysLeft = MaxRaysPerPlayer;

        bool keepSeen = KeepSeen;
        bool fullPrune = state.NeedsFullPrune;

        state.NeedsFullPrune = false;

        DirectPositions.Clear();
        Candidates.Clear();

        PruneVisible(state, connection, camera, range, keepSeen);

        int count = Pickups.Count;
        int start = count > 0 ? state.NextPickup % count : 0;

        for (int offset = 0; offset < count; offset++)
        {
            int index = (start + offset) % count;
            PickupEntry entry = Pickups[index];

            if (entry.Excluded)
            {
                if (!keepSeen && state.Visible.Remove(entry.Item))
                    state.Version++;

                SetObserver(entry.Identity, connection, CanObserve(entry.Identity, connection));
                continue;
            }

            float distance = (camera - entry.Position).sqrMagnitude;

            if (distance > range)
            {
                if (fullPrune && (!keepSeen || !state.Visible.ContainsKey(entry.Item)))
                    SetObserver(entry.Identity, connection, false);

                continue;
            }

            bool known = state.Visible.TryGetValue(entry.Item, out var sight);

            if (keepSeen && known)
                continue;

            if (!CanObserve(entry.Identity, connection))
            {
                if (known)
                {
                    state.Visible.Remove(entry.Item);
                    state.Version++;
                }

                SetObserver(entry.Identity, connection, false);
                continue;
            }

            if (distance <= NearDistanceSquared)
            {
                sight = (true, now + VisibleCheckInterval);
            }
            else if (now >= sight.NextCheck && raysLeft >= PickupPoints.PointCount)
            {
                sight = (HasLineOfSight(entry.Item, entry.Room), now + VisibleCheckInterval);
                // When the ray budget runs out, resume at the next pickup on the next turn.
                state.NextPickup = index + 1;
            }

            if (sight.Direct)
            {
                if (!known)
                    state.Version++;

                state.Visible[entry.Item] = sight;

                if (sight.NextCheck > now)
                    DirectPositions.Add(entry.Position);

                SetObserver(entry.Identity, connection, true);
            }
            else
            {
                Candidates.Add((entry, known, known ? sight.NextCheck : now + VisibleCheckInterval));
            }
        }

        ShowNeighbours(state, connection, fullPrune);

        bool HasLineOfSight(ItemPickupBase item, Room? pickupRoom)
        {
            if (observerRoom != null)
            {
                visibleRooms ??= VisibilityData.Get(observerRoom);

                if (!visibleRooms.IsVisible(pickupRoom))
                    return false;
            }

            if (!Points.TryGetValue(item, out var points))
                Points[item] = points = new(item);

            return points.IsVisible(camera, VisibilityData.GetVisionMask(observerRoom, pickupRoom), ref raysLeft);
        }
    }

    static void PruneVisible(PlayerVisibility state, NetworkConnectionToClient connection, Vector3 camera, float range, bool keepSeen)
    {
        if (state.Visible.Count == 0)
            return;

        StaleVisible.Clear();

        foreach (ItemPickupBase item in state.Visible.Keys)
        {
            if (!item || !item.netIdentity || !item.netIdentity.isServer)
            {
                StaleVisible.Add(item!);
                continue;
            }

            if (IsExcluded(item))
                continue;

            NetworkIdentity identity = item.netIdentity;

            Vector3 position = item.Position;

            float distance = (camera - position).sqrMagnitude;

            if (keepSeen)
            {
                bool allowed = CanObserve(identity, connection);

                SetObserver(identity, connection, allowed);

                if (allowed && distance <= NearDistanceSquared)
                    DirectPositions.Add(position);

                continue;
            }

            if (distance > range || !CanObserve(identity, connection))
            {
                StaleVisible.Add(item);
                SetObserver(identity, connection, false);
            }
        }

        if (StaleVisible.Count == 0)
            return;

        for (int i = 0; i < StaleVisible.Count; i++)
            state.Visible.Remove(StaleVisible[i]);

        state.Version++;
    }

    static void ShowNeighbours(PlayerVisibility state, NetworkConnectionToClient connection, bool fullPrune)
    {
        for (int i = 0; i < Candidates.Count; i++)
        {
            var (entry, wasKnown, nextCheck) = Candidates[i];

            bool show = HasVisibleNeighbour(entry.Position);

            if (show)
            {
                state.Visible[entry.Item] = (false, nextCheck);

                if (!wasKnown)
                    state.Version++;
            }
            else if (wasKnown)
            {
                state.Visible.Remove(entry.Item);
                state.Version++;
            }

            if (show || wasKnown || fullPrune)
                SetObserver(entry.Identity, connection, show);
        }
    }

    static bool HasVisibleNeighbour(Vector3 position)
    {
        for (int i = 0; i < DirectPositions.Count; i++)
        {
            if ((DirectPositions[i] - position).sqrMagnitude <= NearDistanceSquared)
                return true;
        }

        return false;
    }

    static bool CanObserve(NetworkIdentity identity, NetworkConnectionToClient connection)
        => !identity.serverOnly && identity.gameObject.activeSelf && identity.visible != Visibility.ForceHidden
            && (identity.visible == Visibility.ForceShown || NetworkServer.aoi == null || NetworkServer.aoi.OnCheckObserver(identity, connection));

    static void SetObserver(NetworkIdentity identity, NetworkConnectionToClient connection, bool show)
    {
        if (show == identity.observers.ContainsKey(connection.connectionId))
            return;

        if (show)
        {
            identity.AddObserver(connection);
        }
        else
        {
            identity.RemoveObserver(connection);
            connection.RemoveFromObserving(identity, false);
        }
    }

    static void SyncObserver(Player player, Player? target, bool force = false)
    {
        PlayerVisibility own = GetState(player);
        PlayerVisibility? followed = target != null && Players.TryGetValue(target, out var state) ? state : null;

        bool showAll = player.Role == RoleTypeId.Overwatch || (player.Role == RoleTypeId.Spectator && !Config.Instance.SpectatorAntiWallhack);

        var syncKey = (target, followed?.Version ?? -1, KeepSeen ? own.Version : -1, pickupSetVersion, showAll);

        if (!force && NetworkServer.aoi == null && own.LastSync == syncKey)
            return;

        own.LastSync = syncKey;

        NetworkConnectionToClient connection = player.ConnectionToClient;

        for (int i = 0; i < Pickups.Count; i++)
        {
            PickupEntry entry = Pickups[i];

            bool show = showAll || entry.Excluded || followed?.Visible.ContainsKey(entry.Item) == true || (KeepSeen && own.Visible.ContainsKey(entry.Item));

            SetObserver(entry.Identity, connection, show && CanObserve(entry.Identity, connection));
        }
    }

    internal static bool AllowObserver(NetworkIdentity identity, NetworkConnectionToClient connection)
    {
        using var measurement = ObserverBenchmark.Start();

        if (connection is LocalConnectionToClient || !identity.TryGetComponent(out ItemPickupBase pickup) || IsExcluded(pickup))
            return true;

        if (connection.identity == null || !Player.TryGet(connection.identity.netId, out Player? player))
            return false;

        bool known = Players.TryGetValue(player, out var state) && state.Visible.ContainsKey(pickup);

        if (KeepSeen && known)
            return true;

        bool nearLiving = false;

        if (player.Role == RoleTypeId.Spectator && Config.Instance.SpectatorAntiWallhack)
        {
            if (player.CurrentlySpectating is not Player target || !Players.TryGetValue(target, out var followed) || !followed.Visible.ContainsKey(pickup))
                return false;
        }
        else if (player.Role != RoleTypeId.Spectator && player.Role != RoleTypeId.Overwatch)
        {
            if (player.RoleBase is not IFpcRole && player.RoleBase is not Scp079Role)
                return false;

            Vector3 camera = player.RoleBase is Scp079Role scp079 ? scp079.CameraPosition : player.Camera.position;

            float distance = (camera - pickup.Position).sqrMagnitude;

            if (distance > NearDistanceSquared && !(known && VisibilityData.InRange(camera, distance)))
                return false;

            nearLiving = distance <= NearDistanceSquared;
        }

        if ((KeepSeen || nearLiving) && !known)
        {
            PlayerVisibility playerState = state ?? GetState(player);
            playerState.Visible[pickup] = nearLiving ? (true, Time.time + VisibleCheckInterval) : default;
            playerState.Version++;
        }

        return true;
    }

    static bool IsExcluded(ItemPickupBase pickup)
    {
        switch (pickup.Info.ItemId)
        {
            case ItemType.Radio:
                return true;

            case ItemType.SCP244a:
            case ItemType.SCP244b:
                return pickup is Scp244DeployablePickup scp244 && scp244.State == Scp244State.Active;

            case ItemType.SCP018:
                return pickup.PhysicsModule is Scp018Physics;

            case ItemType.SCP2176:
                return false; //Item has ThrownProjectile module

            default:
                return pickup is ThrownProjectile;
        }
    }
}

[HarmonyPatch(typeof(NetworkIdentity), nameof(NetworkIdentity.AddObserver))]
internal static class PickupObserverPatch
{
    static bool Prefix(NetworkIdentity __instance, NetworkConnectionToClient __0) => PickupAntiWallHackModule.AllowObserver(__instance, __0);
}
