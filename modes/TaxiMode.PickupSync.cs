using Godot;
using System;
using System.Linq;

public partial class TaxiMode
{
    // Network hails are immutable. Keep their server-assigned names so a score
    // update or second join never restarts an existing passenger's animation.
    private const int PickupFields = 8;

    private void SendPickupSnapshot(int peerId)
    {
        if (!Multiplayer.IsServer() || peerId == Multiplayer.GetUniqueId())
            return;

        var zones = _activeZones.Where(z => IsInstanceValid(z) && !z.IsQueuedForDeletion()).ToArray();
        var names = new string[zones.Length];
        var positions = new Vector3[zones.Length];
        var fields = new int[zones.Length * PickupFields];
        for (int i = 0; i < zones.Length; i++)
        {
            var zone = zones[i];
            names[i] = zone.Name.ToString();
            positions[i] = zone.Position;
            int offset = i * PickupFields;
            fields[offset] = (int)zone.Distance;
            fields[offset + 1] = (int)zone.Wealth;
            fields[offset + 2] = (int)zone.Archetype;
            fields[offset + 3] = zone.MaxAcceptableDamage;
            fields[offset + 4] = zone.GroupSize;
            fields[offset + 5] = BitConverter.SingleToInt32Bits(zone.LoadTime);
            fields[offset + 6] = zone.DistrictIndex;
            fields[offset + 7] = (zone.IsGolden ? 1 : 0) | (zone.IsRescuedFare ? 2 : 0)
                | (zone.RequiresPermitBadge ? 4 : 0);
        }
        RpcId(peerId, nameof(SyncPickupSnapshotRpc), names, positions, fields);
    }

    private void BroadcastPickupSnapshot()
    {
        if (!Multiplayer.IsServer() || Multiplayer.MultiplayerPeer is OfflineMultiplayerPeer)
            return;
        foreach (int id in GetConnectedPeerIds())
            SendPickupSnapshot(id);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void SyncPickupSnapshotRpc(string[] names, Vector3[] positions, int[] fields)
    {
        if (Multiplayer.IsServer() || positions.Length != names.Length || fields.Length != names.Length * PickupFields)
            return;

        _activeZones.RemoveAll(zone =>
        {
            if (!IsInstanceValid(zone) || zone.IsQueuedForDeletion()) return true;
            if (Array.IndexOf(names, zone.Name.ToString()) >= 0) return false;
            zone.QueueFree();
            return true;
        });
        for (int i = 0; i < names.Length; i++)
        {
            if (_activeZones.Any(z => z.Name.ToString() == names[i])) continue;
            int offset = i * PickupFields;
            int flags = fields[offset + 7];
            var zone = new PickupZone
            {
                Name = names[i],
                Position = positions[i],
                Distance = (GameManager.CustomerDistance)fields[offset],
                Wealth = (GameManager.CustomerWealth)fields[offset + 1],
                Archetype = (GameManager.CustomerArchetype)fields[offset + 2],
                MaxAcceptableDamage = fields[offset + 3],
                GroupSize = fields[offset + 4],
                LoadTime = BitConverter.Int32BitsToSingle(fields[offset + 5]),
                DistrictIndex = fields[offset + 6],
                IsGolden = (flags & 1) != 0,
                IsRescuedFare = (flags & 2) != 0,
                RequiresPermitBadge = (flags & 4) != 0
            };
            AddChild(zone);
            // _Ready builds the curb visuals and enables collision monitoring.
            // Replicas only draw the hail and supply the local HUD objective.
            zone.Monitoring = false;
            zone.SetPhysicsProcess(false);
            _activeZones.Add(zone);
        }
    }
}
