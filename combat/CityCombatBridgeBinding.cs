using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Connects original city-block stage changes to the generic external break stream
/// in NetworkCombatBridge. Server stage changes become sparse reliable deltas;
/// clients apply the authority-confirmed stage/health bucket without resolving damage.
/// </summary>
public sealed class CityCombatBridgeBinding : IDisposable
{
    public const int ReceiverNamespace = 1;
    private const int MaxSnapshotEntries = 4096;

    private NetworkCombatBridge _bridge;
    private CityBlockDestruction _city;

    public CityBlockDestruction City => _city != null && GodotObject.IsInstanceValid(_city) ? _city : null;

    public bool TryBind(NetworkCombatBridge bridge, CityBlockDestruction city)
    {
        if (bridge == null || !GodotObject.IsInstanceValid(bridge) || city == null || !GodotObject.IsInstanceValid(city))
            return false;
        if (ReferenceEquals(_bridge, bridge) && ReferenceEquals(_city, city))
            return true;
        Dispose();
        _bridge = bridge;
        _city = city;
        _city.StageChanged += OnCityStageChanged;
        _bridge.ExternalStageDeltaApplied += OnExternalStageDelta;
        return true;
    }

    public void Dispose()
    {
        if (_city != null && GodotObject.IsInstanceValid(_city))
            _city.StageChanged -= OnCityStageChanged;
        if (_bridge != null && GodotObject.IsInstanceValid(_bridge))
            _bridge.ExternalStageDeltaApplied -= OnExternalStageDelta;
        _city = null;
        _bridge = null;
    }

    private void OnCityStageChanged(int index, int stage)
    {
        if (_bridge == null || _city == null || !GodotObject.IsInstanceValid(_bridge) || !GodotObject.IsInstanceValid(_city))
            return;
        if (!_bridge.IsNetworkAuthority || MultiplayerPeerIsClient(_bridge))
            return;
        _bridge.RouteExternalStageDelta(ReceiverNamespace, index, stage, _city.GetHealthBucketForIndex(index));
    }

    private void OnExternalStageDelta(int receiverId, int index, int stage, int healthBucket)
    {
        if (receiverId != ReceiverNamespace || _city == null || !GodotObject.IsInstanceValid(_city))
            return;
        _city.ApplyReplicaStage(index, stage, healthBucket);
    }

    private static bool MultiplayerPeerIsClient(Node node)
        => node != null && node.Multiplayer != null && node.Multiplayer.HasMultiplayerPeer() && !node.Multiplayer.IsServer();

    /// <summary>Sends late-join state for every building that has left its intact state.</summary>
    public void SendSnapshotTo(int peerId)
    {
        if (_bridge == null || _city == null || !GodotObject.IsInstanceValid(_bridge) || !GodotObject.IsInstanceValid(_city))
            return;
        if (!_bridge.IsNetworkAuthority || MultiplayerPeerIsClient(_bridge))
            return;
        _bridge.SendExternalBreakSnapshotTo(peerId, BuildSnapshotEntries());
    }

    /// <summary>Collects sparse late-join entries (up to the bridge batch limit).</summary>
    public List<CombatBreakEntry> BuildSnapshotEntries()
    {
        var entries = new List<CombatBreakEntry>(32);
        if (_city == null || !GodotObject.IsInstanceValid(_city))
            return entries;
        int count = _city.BuildingCount;
        for (int i = 0; i < count; i++)
        {
            int stage = _city.GetStageForIndex(i);
            int health = _city.GetHealthForIndex(i);
            int max = _city.GetMaxHealthForIndex(i);
            if (stage <= 0 && health >= max)
                continue;
            entries.Add(new CombatBreakEntry
            {
                ReceiverId = ReceiverNamespace,
                Index = i,
                Stage = stage,
                Broken = stage >= 3,
                HealthBucket = _city.GetHealthBucketForIndex(i),
                Revision = 0 // stamped by NetworkCombatBridge with the live break revision
            });
            if (entries.Count >= MaxSnapshotEntries)
                break;
        }
        return entries;
    }
}
