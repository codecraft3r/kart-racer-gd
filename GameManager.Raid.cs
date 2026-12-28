using Godot;
using System.Collections.Generic;
using Kind = RivalArchetypeRules.RivalArchetype;

public partial class GameManager
{
    // ENet peer IDs are positive. A wave-specific negative ID also prevents a
    // delayed wave-one snapshot from moving a newly spawned wave-two rival.
    private static readonly Kind[][] RaidWaves =
    {
        new[] { Kind.Hustler, Kind.Hustler, Kind.Enforcer, Kind.Enforcer },
        new[] { Kind.Enforcer, Kind.Enforcer, Kind.Gunner, Kind.Gunner, Kind.MetroInterceptor },
        new[] { Kind.Enforcer, Kind.Enforcer, Kind.Gunner, Kind.Gunner, Kind.Enforcer }
    };
    private const int RaidBossId = -304;
    private readonly HashSet<int> _raidRivals = new();

    public bool IsRaidRival(int id)
    {
        if (id > -100 || id < -304) return false;
        return -id % 100 < RaidWaves[-id / 100 - 1].Length;
    }

    public void ConfigureRaidWave(int wave)
    {
        if (!Multiplayer.IsServer() || wave < 0 || wave > RaidWaves.Length) return;
        if (_raidRivals.Count > 0)
        {
            foreach (int id in new List<int>(_raidRivals))
            {
                TaxiMode.Instance?.RemovePlayer(id);
                RemovePlayerForPeer(id);
            }
        }
        if (wave == 0) return;

        var roster = RaidWaves[wave - 1];
        for (int slot = 0; slot < roster.Length; slot++)
        {
            int id = -(wave * 100 + slot);
            int vehicle = RivalArchetypeRules.Get(roster[slot]).VehicleOption;
            Vector3 position = PickSpawnPosition();
            // Deliver the reliable spawn before health and weapon state enter
            // the same channel. Movement uses the normal 20 Hz snapshots.
            SendToDrivers(this, nameof(SpawnPlayerRpc), id, position, vehicle, 0, true, 0, Vector4.Zero, 0);
            SpawnPlayerRpc(id, position, vehicle, 0, true, 0, Vector4.Zero, 0);
        }
    }

    public void SyncRaidRoster(int peerId)
    {
        if (!Multiplayer.IsServer() || !_readyPeers.Contains(peerId)) return;
        foreach (int id in _raidRivals)
            if (GetKart(id) is { } kart) SendExistingKart(peerId, id, kart);
    }

    private void InitializeRaidRival(Kart kart)
    {
        int id = kart.OwnerPeerId;
        _raidRivals.Add(id);
        _aiKarts.Add(kart);
        var kind = RaidWaves[-id / 100 - 1][-id % 100];
        bool boss = id == RaidBossId;
        kart.RivalArchetype = kind;
        if (boss) new RivalLivery("d99921", "fff3ac", "ffdc40").Apply(kart);
        else _rivalLiveries[-id % _rivalLiveries.Length].Apply(kart);
        if (Multiplayer.IsServer())
        {
            ConfigureRivalArchetype(kart, id, kind, applyVisual: false);
            if (kind == Kind.Gunner) EnsureGunnerWeapon(id);
            if (boss)
            {
                SetBossHealth(id, RaidRules.GetEvent(RaidRules.BossEventKind.SyndicateConvoy).BossHp);
                kart.ArchetypeSpeedScale = 1.05f;
            }
            kart.AddChild(new KartAIController { Name = "KartAIController" });
            if (!boss) return; // The controller already displays its archetype.
        }

        kart.AddChild(new Label3D
        {
            Name = "RaidTag",
            Text = boss ? "SYNDICATE BOSS" : RivalArchetypeRules.Get(kind).Label,
            Position = Vector3.Up * (boss ? 2.85f : 2.12f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Modulate = boss ? new Color("ffdc40") : new Color(RivalArchetypeRules.Get(kind).HexColor),
            FontSize = 46, OutlineSize = 12
        });
    }
}
