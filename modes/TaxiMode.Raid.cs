using Godot;
using System;
using System.Linq;

public partial class TaxiMode
{
    public bool IsRaid { get; private set; }
    public bool RaidWaiting { get; private set; }
    public bool RaidPit => IsRaid && _phase == MatchPhase.Intermission;
    public bool RaidWon { get; private set; }
    public int RaidWave { get; private set; }
    public int RaidCash { get; private set; }
    public int RaidQuota { get; private set; }

    private void ResetRaid()
    {
        IsRaid = RaidWaiting = RaidWon = false;
        RaidWave = RaidCash = RaidQuota = 0;
    }

    private bool StartRaidLobby()
    {
        ResetRaid();
        if (_endlessRunActive || MultiplayerManager.Instance?.RaidRequested != true ||
            Multiplayer.MultiplayerPeer is not ENetMultiplayerPeer) return false;
        IsRaid = RaidWaiting = true;
        _matchActive = false;
        _phase = MatchPhase.Countdown;
        _countdownRemaining = 0;
        _timeRemaining = RaidRules.RaidWaveSeconds;
        _winnerPeerId = 0;
        _scores.Clear();
        foreach (int peer in GetConnectedPeerIds()) _scores[peer] = 0;
        GameManager.Instance.SetAllKartControlsEnabled(false);
        if (_scores.Count >= 2) BeginRaidWave();
        else BroadcastFullState();
        return true;
    }

    private void BeginRaidWave()
    {
        RaidWaiting = false;
        RaidWave++;
        RaidCash = 0;
        RaidQuota = RaidRules.RaidQuotaForWave(RaidWave, _scores.Count);
        _timeRemaining = RaidRules.RaidWaveSeconds;
        _countdownRemaining = CountdownSeconds;
        _phase = MatchPhase.Countdown;
        _matchActive = false;
        GameManager.Instance.ConfigureRaidWave(RaidWave);
        SpawnPickupZones();
        SpawnWeaponPickups();
        GameManager.Instance.SetAllKartControlsEnabled(false);
        if (_countdownRemaining <= 0) BeginActiveMatch();
        else BroadcastFullState();
    }

    private void ClearRaidWave()
    {
        foreach (int peer in _scores.Keys.ToArray())
            if (GameManager.Instance.GetKart(peer)?.HasPassenger() == true) ClearActiveFare(peer);
        ClearDropoffAreas();
        ClearPickupZones();
        ClearWeaponPickups();
        ClearBountyCrates();
        GameManager.Instance.SetAllKartControlsEnabled(false);
        GameManager.Instance.ConfigureRaidWave(0);
    }

    private void AddRaidCash(int peerId, int cash)
    {
        if (!_scores.TryGetValue(peerId, out int personal) || peerId <= 0) return;
        _scores[peerId] = (int)Math.Min(int.MaxValue, (long)personal + cash);
        RaidCash = (int)Math.Min(int.MaxValue, (long)RaidCash + cash);
        if (RaidCash < RaidQuota) { BroadcastFullState(); return; }
        if (RaidWave == RaidRules.RaidWaveCount) { FinishRaid(true); return; }
        _matchActive = false;
        _phase = MatchPhase.Intermission;
        _timeRemaining = RaidRules.RaidPitSeconds;
        ClearRaidWave();
        BroadcastFullState();
    }

    private void FinishRaid(bool won)
    {
        if (_phase == MatchPhase.Finished) return;
        _phase = MatchPhase.Finished;
        _matchActive = RaidWaiting = false;
        RaidWon = won;
        ClearRaidWave();
        if (won) RunRecordManager.RecordRaidClear(MultiplayerManager.Instance.SyncedSeed);
        EndMatch(0);
    }

    // Joining a finished match must not grant another victory.
    private int[] RaidSnapshot() => IsRaid
        ? new[] { RaidWave, RaidCash, RaidQuota, RaidWaiting ? 1 : 0, RaidWon ? 1 : 0 }
        : Array.Empty<int>();

    private void ReadRaidSnapshot(int[] state)
    {
        if (state.Length != 5) { ResetRaid(); return; }
        bool earned = IsRaid && !RaidWon && RaidWave == RaidRules.RaidWaveCount && state[4] == 1;
        IsRaid = true;
        RaidWave = state[0];
        RaidCash = state[1];
        RaidQuota = state[2];
        RaidWaiting = state[3] == 1;
        RaidWon = state[4] == 1;
        if (earned) RunRecordManager.RecordRaidClear(MultiplayerManager.Instance.SyncedSeed);
    }
}
