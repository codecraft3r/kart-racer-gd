using Godot;
using System;
using System.Collections.Generic;

public partial class TaxiMode
{
    private int _recordsFaresBanked;
    private int _recordsTipsBanked;
    private readonly HashSet<int> _aceRivals = new();

    // The roster is reused between shifts. Roll once after ordinary tuning and boss assignment.
    private void ConfigureShiftAces()
    {
        var manager = GameManager.Instance;
        if (manager == null || !_endlessRunActive || !Multiplayer.IsServer())
            return;

        var random = new Random(unchecked(BossSeed * 397 ^ _shiftNumber));
        foreach (var rival in manager.CityRivals)
        {
            if (!GodotObject.IsInstanceValid(rival)) continue;
            int peer = rival.OwnerPeerId;
            bool previous = _aceRivals.Remove(peer);
            if (peer == BossPeerId) continue;
            bool ace = _shiftNumber >= 3 && random.NextDouble() < LootRollRules.AceRivalChance;
            if (!ace && !previous) continue;
            manager.TuneAce(rival, ace);
            if (!ace) continue;
            _aceRivals.Add(peer);
            rival.ArchetypeSpeedScale *= 1.25f;
        }
    }

    private void ResetRunAchievementTelemetry()
    {
        _whiteGloveVipRun = 0;
        _paidRepairUsedRun = false;
        _speedDemonEarnedRun = false;
    }

    private void ResetShiftAchievementTelemetry()
    {
        _fareSeconds = -1.0;
        _shiftStyleTips = 0;
        _shiftRivalWrecksNoRocket = 0;
        _rocketFiredThisShift = false;
        _shiftSideFlakHits = 0;
    }

    public void RecordPaidRepair(int peerId)
    {
        if (!Multiplayer.IsServer() || peerId != 1 || !_endlessRunActive)
            return;
        _paidRepairUsedRun = true;
    }

    public void RecordRocketFired(int peerId)
    {
        if (!Multiplayer.IsServer() || peerId != 1 || !_endlessRunActive || _phase != MatchPhase.Active)
            return;
        _rocketFiredThisShift = true;
    }

    public void RecordSideFlakHit(int attackerPeerId)
    {
        if (!Multiplayer.IsServer() || attackerPeerId != 1 || !_endlessRunActive || _phase != MatchPhase.Active)
            return;
        _shiftSideFlakHits++;
    }

    private void ResetRunTelemetry()
    {
        _aceRivals.Clear();
        _nearFaresRun = 0;
        _modFaresRun = 0;
        _farFaresRun = 0;
        _cleanVipRun = 0;
        _styleTipsRun = 0;
        _highestSingleFareRun = 0;
        _bountiesCollectedRun = 0;
        _rivalsWreckedRun = 0;
        _cratesBrokenRun = 0;
        _clearedShiftsRun = 0;
        _scannerBonusScrapRun = 0;
        _extraBonusScrapRun = 0;
        _extraBonusXpRun = 0;
        _interceptorsWreckedRun = 0;
        Array.Clear(_districtFaresRun, 0, _districtFaresRun.Length);
        Array.Clear(_bankedDistrictFares, 0, _bankedDistrictFares.Length);
        _bankedNearFares = 0;
        _bankedModFares = 0;
        _bankedFarFares = 0;
        _bankedCleanVips = 0;
        _bankedClearedShifts = 0;
        _bankedBounties = 0;
        _bankedCrates = 0;
        _bankedRivalsWrecked = 0;
        _bankedScannerScrap = 0;
        _bankedExtraScrap = 0;
        _bankedExtraXp = 0;
        _bankedInterceptorsWrecked = 0;
        _recordsFaresBanked = 0;
        _recordsTipsBanked = 0;
        LastProgressionSummary = default;
        ResetRunAchievementTelemetry();
        ResetShiftAchievementTelemetry();
    }

    public void RecordFareDelivered(int peerId, GameManager.CustomerData passenger, GameManager.FarePayoutBreakdown breakdown, float panic)
    {
        if (!Multiplayer.IsServer() || peerId != 1)
            return;

        PrintDispatchReceipt(passenger.Offer, breakdown, panic);
        switch (passenger.Distance)
        {
            case GameManager.CustomerDistance.Far: _farFaresRun++; break;
            case GameManager.CustomerDistance.Moderate: _modFaresRun++; break;
            default: _nearFaresRun++; break;
        }
        if (passenger.Archetype == GameManager.CustomerArchetype.VIP && panic < 25.0f)
            _cleanVipRun++;
        if (_endlessRunActive && passenger.Archetype == GameManager.CustomerArchetype.VIP && panic < 10.0f)
            _whiteGloveVipRun++;
        if (_endlessRunActive && passenger.Distance == GameManager.CustomerDistance.Far
            && _fareSeconds >= 0 && _fareSeconds < (passenger.Offer?.Seconds ?? 22))
            _speedDemonEarnedRun = true;

        int dIdx = Math.Clamp(passenger.DistrictIndex, 0, DistrictRules.DistrictCount - 1);
        _districtFaresRun[dIdx]++;
        if (dIdx == (int)DistrictRules.DistrictId.Docks && HasLocalPermitForDistrict(dIdx))
            _extraBonusScrapRun += DistrictRules.DocksExpressBonusScrap;
        bool golden = passenger.IsGolden && _endlessRunActive;
        int neon = dIdx == (int)DistrictRules.DistrictId.Harbor ? WeaponCatalog.HarborFareNeonCells : 0;
        int tech = dIdx == (int)DistrictRules.DistrictId.Ringway ? WeaponCatalog.RingwayFareTech : 0;
        if (golden || neon > 0 || tech > 0)
        {
            var record = RunRecordManager.Load();
            record.NeonCells += neon;
            record.ContrabandTech += tech;
            var drop = golden ? RunRecordManager.ApplyGoldenDelivery(record, TrackBuilder.Instance?.Seed ?? 1337) : default;
            if (RunRecordManager.SaveReward(record) && golden)
                LastGoldenDrop = drop;
        }

        int styleTip = Math.Max(0, breakdown.StyleTip);
        _styleTipsRun += styleTip;
        if (_endlessRunActive)
            _shiftStyleTips += breakdown.DriftTip;
        _highestSingleFareRun = Math.Max(_highestSingleFareRun, breakdown.FinalPayout);
    }

    public void RecordBountyCollected(int peerId, int extraScrap = 0, int bonusXp = 0)
    {
        if (!Multiplayer.IsServer() || peerId != 1)
            return;

        _bountiesCollectedRun++;
        _extraBonusScrapRun += Math.Max(0, extraScrap);
        _extraBonusXpRun += Math.Max(0, bonusXp);
    }

    public void RecordBumperCrateBroken(int peerId)
    {
        if (!Multiplayer.IsServer() || !_endlessRunActive || peerId != 1)
            return;

        _cratesBrokenRun++;
    }

    public void OnRivalWrecked(int rivalPeerId, int attackerPeerId, Vector3 wreckPos, GameManager.CustomerData? stolenPassenger)
    {
        if (!Multiplayer.IsServer() || _phase != MatchPhase.Active)
            return;

        if (IsRaid)
        {
            AwardRaidWreck(rivalPeerId, attackerPeerId, wreckPos);
            return;
        }

        if (attackerPeerId == 1)
        {
            _rivalsWreckedRun++;
            AddCityHeat(DistrictRules.HeatWreckGain);
            if (_endlessRunActive)
                _shiftRivalWrecksNoRocket++;
        }

        Kart wreckedKart = GameManager.Instance?.GetKart(rivalPeerId);
        var archetype = wreckedKart != null && GodotObject.IsInstanceValid(wreckedKart)
            ? wreckedKart.RivalArchetype
            : RivalArchetypeRules.RivalArchetype.Hustler;
        if (rivalPeerId == GameManager.InterceptorPeerId)
            archetype = RivalArchetypeRules.RivalArchetype.MetroInterceptor;
        var spec = RivalArchetypeRules.Get(archetype);

        // Respawn reuses the same kart. A second wreck must not pay out the original ace again.
        if (attackerPeerId == 1 && _aceRivals.Remove(rivalPeerId))
        {
            if (GodotObject.IsInstanceValid(wreckedKart))
            {
                wreckedKart.ArchetypeSpeedScale = spec.SpeedScale;
                GameManager.Instance.TuneAce(wreckedKart, false);
            }
            var drop = RunRecordManager.RecordAceWreck(TrackBuilder.Instance?.Seed ?? 1337);
            string reward = drop.Kind == "cosmetic"
                ? CosmeticCatalog.Find(drop.CosmeticId)?.Name.ToUpperInvariant() ?? "NEW COSMETIC"
                : drop.Kind == "duplicate"
                    ? $"+{drop.ScrapBonus} SCRAP • +{drop.XpBonus} XP"
                    : $"+{drop.ScrapBonus} SCRAP • +{drop.NeonBonus} NEON";
            AlertBannerRequested?.Invoke($"ACE WRECKED • {reward}");
        }

        bool isInterceptor = archetype == RivalArchetypeRules.RivalArchetype.MetroInterceptor;
        if (isInterceptor)
        {
            if (attackerPeerId == 1) _interceptorsWreckedRun++;
            CityHeat = 0.0f;
            _interceptorCooldown = DistrictRules.InterceptorCooldownSeconds;
            AlertBannerRequested?.Invoke("INTERCEPTOR WRECKED! HEAT CLEARED");
        }

        int techDrop = isInterceptor
            ? WeaponCatalog.InterceptorTechDrop
            : archetype == RivalArchetypeRules.RivalArchetype.Gunner
                ? WeaponCatalog.GunnerTechDrop
                : 0;

        var bounty = new BountyCrate
        {
            Name = $"BountyCrate_{rivalPeerId}_{Time.GetTicksMsec()}",
            CashOverride = isInterceptor
                ? DistrictRules.InterceptorCashBounty
                : Mathf.RoundToInt(ProgressionRules.BountyCashReward * spec.CashMultiplier * (IsTurfWar ? 2 : 1)),
            ScrapMultiplier = spec.ScrapMultiplier,
            BonusXp = isInterceptor ? DistrictRules.InterceptorXpBounty : 0,
            IsInterceptorBounty = isInterceptor,
            TechAmount = techDrop,
            Position = new Vector3(wreckPos.X, 0.1f, wreckPos.Z)
        };
        AddChild(bounty);
        _activeBounties.Add(bounty);

        if (archetype == RivalArchetypeRules.RivalArchetype.Gunner)
        {
            var drop = new WeaponPickup
            {
                Name = $"GunnerDrop_{rivalPeerId}_{Time.GetTicksMsec()}",
                WeaponType = GameManager.WeaponClass.Rocket,
                Position = new Vector3(wreckPos.X + 1.4f, 0.1f, wreckPos.Z)
            };
            AddChild(drop);
            _activeWeaponPickups.Add(drop);
        }

        if (stolenPassenger.HasValue)
            SpawnRescuedPickupZone(wreckPos, stolenPassenger.Value);
        ResolveBossWreck(rivalPeerId, attackerPeerId);
    }

    // Settle at the wreck on the server. A local-only crate would let the host
    // collect another driver's escort bonus and leave clients unable to see it.
    private void AwardRaidWreck(int rivalId, int attackerId, Vector3 wreckPos)
    {
        var manager = GameManager.Instance;
        if (manager == null || !manager.IsRaidRival(rivalId) || attackerId <= 0)
            return;

        bool credited = false;
        bool escort = false;
        foreach (int peer in GetConnectedPeerIds())
        {
            var cab = manager.GetKart(peer);
            if (!GodotObject.IsInstanceValid(cab) || cab.IsAI) continue;
            if (peer == attackerId)
                credited = true;
            else if (cab.HasPassenger() && cab.GlobalPosition.DistanceSquaredTo(wreckPos)
                <= RaidRules.EscortRadiusMeters * RaidRules.EscortRadiusMeters)
                escort = true;
        }
        if (!credited) return;

        int cash = RaidBountyCash(escort);
        manager.AwardPayout(attackerId, cash);
        if (attackerId == Multiplayer.GetUniqueId())
            ReceiveRaidBountyRpc(escort);
        else
            RpcId(attackerId, nameof(ReceiveRaidBountyRpc), escort);
        AddCashScore(attackerId, cash);
    }

    private static int RaidBountyCash(bool escort) =>
        Mathf.RoundToInt(ProgressionRules.BountyCashReward * (escort ? 1.5f : 1f));

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveRaidBountyRpc(bool escort)
    {
        int xp = Mathf.RoundToInt(ProgressionRules.BountyXpReward * (escort ? 1.5f : 1f));
        bool saved = RunRecordManager.AwardProgression(xp, ProgressionRules.BountyScrapReward, 1, 0, out _);
        string label = escort ? "ESCORT BONUS!" : "RIVAL WRECKED";
        AlertBannerRequested?.Invoke($"{label} • +${RaidBountyCash(escort)} • +{xp} XP" + (saved ? "" : " • SAVE PENDING"));
    }

    private void SpawnRescuedPickupZone(Vector3 nearPos, GameManager.CustomerData stolen)
    {
        if (TrackBuilder.Instance == null || TrackBuilder.Instance.IntersectionPositions.Count == 0)
            return;

        Vector3 bestPos = Vector3.Zero;
        float bestDistSq = float.MaxValue;
        foreach (Vector3 pos in TrackBuilder.Instance.IntersectionPositions)
        {
            if (IsStopOccupied(pos)) continue;
            float dSq = pos.DistanceSquaredTo(nearPos);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestPos = pos;
            }
        }

        if (bestDistSq == float.MaxValue)
            return;

        var rescuedWealth = stolen.Wealth < GameManager.CustomerWealth.Medium
            ? GameManager.CustomerWealth.Medium
            : stolen.Wealth;

        var rescuedZone = new PickupZone
        {
            Name = $"PickupZone_Rescued_{_pickupZoneCounter++}",
            Distance = stolen.Distance,
            Wealth = rescuedWealth,
            Archetype = stolen.Archetype,
            MaxAcceptableDamage = Math.Max(stolen.MaxAcceptableDamage, 50),
            GroupSize = Math.Max(1, stolen.GroupSize),
            LoadTime = 0.8f,
            IsRescuedFare = true,
            DistrictIndex = stolen.DistrictIndex,
            Position = bestPos + Vector3.Up * 0.1f
        };
        if (DispatchEnabled && stolen.Offer is { } old)
        {
            var to = old.Destination;
            if (to.DistanceTo(bestPos) < 55 || IsStopOccupied(to))
                to = PickRandomDestination(1, old.Band);
            rescuedZone.Offer = RouteOffer(rescuedZone.Position, to, old.Price, "RESCUE", "GEAR", "Safe stop", "rescue")
                with { Fixed = false };
            rescuedZone.Distance = rescuedZone.Offer.Band;
            rescuedZone.MaxAcceptableDamage = 100;
            AlertBannerRequested?.Invoke("RIDER SAFE  •  1.25x RESCUE AT THE CURB");
        }
        AddChild(rescuedZone);
        _activeZones.Add(rescuedZone);
        BroadcastPickupSnapshot();
    }

    public bool DailySetPaid { get; private set; }

    private void TryAwardSoloCityAchievements(RunRecordManager.RunRecordData records)
    {
        if (!_endlessRunActive || records == null)
            return;

        if (_whiteGloveVipRun >= 3)
            RunRecordManager.ApplyAchievement(records, "white_glove");
        if (!_paidRepairUsedRun && _clearedShiftsRun >= 3)
            RunRecordManager.ApplyAchievement(records, "zero_pit_ironman");
        if (_shiftStyleTips >= 500)
            RunRecordManager.ApplyAchievement(records, "drift_king");
        if (_speedDemonEarnedRun)
            RunRecordManager.ApplyAchievement(records, "speed_demon");
        if (_shiftRivalWrecksNoRocket >= 3 && !_rocketFiredThisShift)
            RunRecordManager.ApplyAchievement(records, "demolition_dispatch");
        if (_bountiesCollectedRun >= 5)
            RunRecordManager.ApplyAchievement(records, "bounty_hunter");
        if (_interceptorsWreckedRun > 0)
            RunRecordManager.ApplyAchievement(records, "cop_breaker");
        if (_shiftSideFlakHits >= 3)
        {
            RunRecordManager.ApplyAchievement(records, "window_justice");
        }
        if (Array.TrueForAll(_districtFaresRun, count => count > 0))
            RunRecordManager.ApplyAchievement(records, "district_tour");
        if (_clearedShiftsRun >= 5)
            RunRecordManager.ApplyAchievement(records, "shift_five_legend");
    }

    private void BankPendingProgression()
    {
        int dNear = Math.Max(0, _nearFaresRun - _bankedNearFares);
        int dMod = Math.Max(0, _modFaresRun - _bankedModFares);
        int dFar = Math.Max(0, _farFaresRun - _bankedFarFares);
        int dCleanVip = Math.Max(0, _cleanVipRun - _bankedCleanVips);
        int dBounties = Math.Max(0, _bountiesCollectedRun - _bankedBounties);
        int dCrates = Math.Max(0, _cratesBrokenRun - _bankedCrates);
        int dRivals = Math.Max(0, _rivalsWreckedRun - _bankedRivalsWrecked);
        int dScannerScrap = Math.Max(0, _scannerBonusScrapRun - _bankedScannerScrap);
        int dExtraScrap = Math.Max(0, _extraBonusScrapRun - _bankedExtraScrap);
        int dExtraXp = Math.Max(0, _extraBonusXpRun - _bankedExtraXp);
        int dInterceptors = Math.Max(0, _interceptorsWreckedRun - _bankedInterceptorsWrecked);
        var dDistricts = new int[DistrictRules.DistrictCount];
        bool hasDistrictDelta = false;
        for (int i = 0; i < DistrictRules.DistrictCount; i++)
        {
            dDistricts[i] = Math.Max(0, _districtFaresRun[i] - _bankedDistrictFares[i]);
            if (dDistricts[i] > 0) hasDistrictDelta = true;
        }

        int shiftStart = _bankedClearedShifts + 1;
        int shiftEnd = _clearedShiftsRun;

        int xp = ProgressionRules.ComputeCityRunXp(dNear, dMod, dFar, dCleanVip, shiftStart, shiftEnd, dBounties, dCrates) + dExtraXp;
        int scrap = ProgressionRules.ComputeCityRunScrap(shiftStart, shiftEnd, dBounties, dCrates) + dScannerScrap + dExtraScrap;
        if (IsBlackoutShift && shiftEnd >= shiftStart)
        {
            xp *= 2;
            scrap = 2 * scrap + 150;
        }
        if (GameManager.Instance?.IsDailyCity == true)
            xp = Mathf.RoundToInt(xp * DailyCityRules.RewardMultiplier);

        // Flak can earn a medal without a wreck or any other progression delta.
        if (xp > 0 || scrap > 0 || dRivals > 0 || hasDistrictDelta || dInterceptors > 0 || _shiftSideFlakHits >= 3)
        {
            int vehicleOption = GameManager.Instance?.GetKart(1)?.VehicleOption ?? -1;
            bool paid = false;
            bool saved = RunRecordManager.AwardProgression(xp, scrap, dRivals, 0, vehicleOption, out var summary, records =>
            {
                RunRecordManager.ApplyDistrictProgress(records, dDistricts, dInterceptors);
                int outer = dDistricts[(int)DistrictRules.DistrictId.Harbor] + dDistricts[(int)DistrictRules.DistrictId.Docks];
                paid = DailyContracts.Apply(records, DailyContracts.Today,
                    fares: dNear + dMod + dFar, outerFares: outer, wrecks: dRivals,
                    clearedShift: shiftEnd >= shiftStart ? shiftEnd : 0);
                TryAwardSoloCityAchievements(records);
            });
            if (saved)
            {
                DailySetPaid |= paid;
                LastProgressionSummary = summary;
            }
            if (_shiftSideFlakHits >= 3) _shiftSideFlakHits = 0;
        }
        else if (LastProgressionSummary.NewRank == 0)
        {
            var data = RunRecordManager.Load();
            LastProgressionSummary = new ProgressionRules.RunProgressionSummary(0, 0, data.DispatchXp, data.DispatchRank, data.DispatchRank);
        }

        // These deltas now belong to the committed or pending reward snapshot.
        // A retry writes that snapshot without applying the deltas again.
        Array.Copy(_districtFaresRun, _bankedDistrictFares, _districtFaresRun.Length);
        _bankedNearFares = _nearFaresRun;
        _bankedModFares = _modFaresRun;
        _bankedFarFares = _farFaresRun;
        _bankedCleanVips = _cleanVipRun;
        _bankedBounties = _bountiesCollectedRun;
        _bankedCrates = _cratesBrokenRun;
        _bankedRivalsWrecked = _rivalsWreckedRun;
        _bankedScannerScrap = _scannerBonusScrapRun;
        _bankedExtraScrap = _extraBonusScrapRun;
        _bankedExtraXp = _extraBonusXpRun;
        _bankedInterceptorsWrecked = _interceptorsWreckedRun;
        _bankedClearedShifts = _clearedShiftsRun;
    }

    private void BankRunRecordsDelta(int recordedShift)
    {
        int dFares = Math.Max(0, FaresDeliveredRun - _recordsFaresBanked);
        int dTips = Math.Max(0, _styleTipsRun - _recordsTipsBanked);
        int? dailySeed = GameManager.Instance is { IsDailyCity: true } manager ? manager.DailyCitySeed : null;
        RunRecordManager.TryCheckAndRecordRun(recordedShift, _totalRunCash, _highestSingleFareRun, dFares, dTips, out _, out _, dailySeed);
        _recordsFaresBanked = FaresDeliveredRun;
        _recordsTipsBanked = _styleTipsRun;
    }

    public void FlushRunProgressionOnExit()
    {
        if (!Multiplayer.IsServer() || !_endlessRunActive)
            return;

        BankPendingProgression();
        BankRunRecordsDelta(Math.Max(1, _clearedShiftsRun > 0 ? _clearedShiftsRun : 1));
    }
}
