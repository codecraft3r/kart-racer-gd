using Godot;
using BossKind = RaidRules.BossEventKind;
using RivalKind = RivalArchetypeRules.RivalArchetype;

public partial class TaxiMode
{
    private RaidRules.BossEventDef? _bossEvent;
    private Label3D _convoyMarker;
    private int _convoyHealth;
    private int _nextSparkHealth;
    public int BossPeerId { get; private set; }
    public string BossEventId => _bossEvent?.Id ?? "";
    public bool IsBlackoutShift => _bossEvent?.Kind == BossKind.BlackoutSurge;
    public bool IsTurfWar => _bossEvent?.Kind == BossKind.TurfWar;
    private int BossSeed => GameManager.Instance is { IsDailyCity: true } game ? game.DailyCitySeed : TrackBuilder.Instance?.Seed ?? 1337;

    private void ResetBossShift()
    {
        if (IsInstanceValid(_convoyMarker)) _convoyMarker.QueueFree();
        _convoyMarker = null;
        BossPeerId = 0;
        _bossEvent = null;
    }

    private void ConfigureBossShift()
    {
        ResetBossShift();
        if (!_endlessRunActive || !RaidRules.IsBossShift(_shiftNumber) ||
            (Multiplayer.HasMultiplayerPeer() && Multiplayer.MultiplayerPeer is not OfflineMultiplayerPeer))
            return;

        var game = GameManager.Instance;
        if (game == null) return;
        var boss = RaidRules.GetEvent(RaidRules.SelectBossEvent(BossSeed, _shiftNumber));
        _bossEvent = boss;
        _currentCashQuota = Mathf.RoundToInt(_currentCashQuota * boss.QuotaMultiplier);
        if (IsBlackoutShift) return;

        for (int i = 0; i < game.CityRivals.Count; i++)
        {
            var rival = game.CityRivals[i];
            if (!IsInstanceValid(rival)) continue;
            if (!IsTurfWar && i >= 3) break;
            var kind = IsTurfWar && i % 2 == 0 ? RivalKind.Gunner : RivalKind.Enforcer;
            game.ConfigureRivalArchetype(rival, rival.OwnerPeerId, kind);
            if (kind == RivalKind.Gunner) game.EnsureGunnerWeapon(rival.OwnerPeerId);
            if (IsTurfWar || i != 0) continue;

            BossPeerId = rival.OwnerPeerId;
            rival.ArchetypeSpeedScale = 1.05f;
            game.SetBossHealth(BossPeerId, boss.BossHp);
            _convoyHealth = boss.BossHp;
            _nextSparkHealth = boss.BossHp - 75;
            _convoyMarker = new Label3D
            {
                Name = "ConvoyMarker", Text = $"BOSS  •  {_convoyHealth} HP",
                Position = Vector3.Up * 2.4f, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                Modulate = new Color(1f, 0.75f, 0.12f), FontSize = 54, OutlineSize = 12
            };
            rival.AddChild(_convoyMarker);
        }
    }

    private void AnnounceBossShift()
    {
        if (_bossEvent is not { } boss) return;
        if (IsBlackoutShift && GameManager.Instance?.GetKart(1) is { } player)
            GameManager.Instance.SpawnMetroInterceptor(player.GlobalPosition);
        string detail = boss.Kind == BossKind.SyndicateConvoy
            ? "WRECK THE GOLD-MARKED BOSS FOR +$1,000" : boss.BannerText;
        AlertBannerRequested?.Invoke($"{boss.Name}  •  {detail}");
    }

    private void UpdateConvoyHealth()
    {
        var game = GameManager.Instance;
        if (game == null || !IsInstanceValid(_convoyMarker)) return;
        int hp = game.GetPlayerHealth(BossPeerId);
        if (_convoyHealth == hp) return;
        _convoyHealth = hp;
        _convoyMarker.Text = $"BOSS  •  {hp} HP";
        // Each damage milestone pays once, even if a repair or respawn restores HP.
        while (_nextSparkHealth > 0 && hp <= _nextSparkHealth)
        {
            _nextSparkHealth -= 75;
            var spark = new BountyCrate
            {
                CashOverride = 50,
                Position = ToLocal(_convoyMarker.GlobalPosition) with { Y = 0.1f }
            };
            AddChild(spark);
            _activeBounties.Add(spark);
        }
    }

    private void ResolveBossWreck(int rivalPeerId, int attackerPeerId)
    {
        if (BossPeerId == 0 || rivalPeerId != BossPeerId || attackerPeerId != 1) return;
        // Respawn has already run. Return the defeated boss to ordinary rival stats
        // and consume its identity before the cash award can enter intermission.
        BossPeerId = 0;
        if (IsInstanceValid(_convoyMarker)) _convoyMarker.QueueFree();
        _convoyMarker = null;
        var game = GameManager.Instance;
        game.ConfigureRivalArchetype(game.GetKart(rivalPeerId), rivalPeerId, RivalKind.Enforcer);
        _extraBonusXpRun += 400;
        LastGoldenDrop = RunRecordManager.RecordBossWreck(BossSeed + _shiftNumber);
        game.AwardPayout(1, 1000);
        AlertBannerRequested?.Invoke("CONVOY DOWN  •  +$1,000  •  +100 TECH  •  +400 XP");
        AddCashScore(1, 1000);
    }

    private void AwardBossShiftClear()
    {
        if (!_bossEvent.HasValue) return;
        if (IsTurfWar) _extraBonusXpRun += 350;
        var drop = RunRecordManager.RecordBossClear(BossSeed + _shiftNumber, IsTurfWar, IsTurfWar ? 75 : 0);
        if (IsTurfWar) LastGoldenDrop = drop;
    }
}
