using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Small, opt-in C# surface shared by scene harnesses and runtime exploration. It is
/// deliberately a normal Node rather than an autoload: callers instantiate it and call
/// ConfigureScene before adding the game scene to the tree.
/// </summary>
public partial class HarnessProbe : Node
{
    public const string DefaultSetupMode = "fixture";

    public Godot.Collections.Dictionary BossShiftRules(int seed, int shift)
    {
        var boss = RaidRules.GetEvent(RaidRules.SelectBossEvent(seed, shift));
        return new Godot.Collections.Dictionary
        {
            ["active"] = RaidRules.IsBossShift(shift),
            ["id"] = boss.Id,
            ["hp"] = boss.BossHp,
            ["quota"] = boss.QuotaMultiplier,
            ["reward"] = boss.RewardMultiplier
        };
    }

    public int[] RaidWaveQuotas(int players)
    {
        var quotas = new int[RaidRules.RaidWaveCount];
        for (int wave = 1; wave <= quotas.Length; wave++)
            quotas[wave - 1] = RaidRules.RaidQuotaForWave(wave, players);
        return quotas;
    }

    public string DailyCityModifiers(int seed) => MutatorRules.DailyMutatorsJson(seed);

    public Vector2[] RadarSegment(Vector2 a, Vector2 b, float radius)
        => StreetRadar.TryClipSegment(a, b, radius, out var start, out var end)
            ? new[] { start, end } : Array.Empty<Vector2>();

    public Vector3[] BuildRoute(TrackBuilder track, Vector3 from, Vector3 to)
        => track.BuildStreetRoute(from, to).ToArray();

    public int ConfiguredSeed { get; private set; } = -1;
    public string ProfileDirectory { get; private set; } = string.Empty;
    public string SetupMode { get; private set; } = DefaultSetupMode;

    /// <summary>
    /// Configure values that must be in place before any scene _Ready methods run.
    /// TrackBuilder.Seed is set on the instantiated scene before its parent is added.
    /// </summary>
    public void ConfigureScene(Node scene, int seed, string profileDir)
    {
        ConfiguredSeed = seed;
        ProfileDirectory = profileDir?.Trim() ?? string.Empty;
        if (!string.IsNullOrEmpty(ProfileDirectory))
            HarnessProfile.Configure(ProfileDirectory);

        // These are process-local defaults. A fresh explicit profile has no settings file,
        // while normal gameplay never enters this method.
        AccessibilitySettings.ReducedMotion = false;

        if (scene == null)
            return;

        TrackBuilder track = FindNode<TrackBuilder>(scene, "TrackBuilder");
        if (track != null && seed >= 0)
            track.Seed = seed;
    }

    /// <summary>Records the setup mode for metadata without changing production behavior.</summary>
    public void SetSetupMode(string setupMode)
    {
        if (!string.IsNullOrWhiteSpace(setupMode))
            SetupMode = setupMode.Trim().ToLowerInvariant();
    }

    /// <summary>
    /// Flush managed Godot wrappers after a test has explicitly freed its scene and
    /// autoloads. This is test-only and is never reached by normal gameplay.
    /// </summary>
    public void CollectManagedResources()
    {
        // Godot's managed wrappers can release native resources in more than one
        // finalizer wave (an AudioStream playback wrapper may retain its stream).
        // Drain those waves synchronously so test shutdown does not depend on log I/O.
        for (int pass = 0; pass < 3; pass++)
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
        }
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
    }

    /// <summary>Use the same teardown path as the autoload and allow the mixer to drain.</summary>
    public void ReleaseAudioManagerResources() => AudioManager.Instance?.ReleaseAudioResources();

    public void SetReducedMotion(bool enabled) => AccessibilitySettings.ReducedMotion = enabled;

    /// <summary>
    /// Focused economy checks for CabUpgradeRules: every cab and track, rank costs,
    /// normalization, refused purchases, max rank, unrelated progress, and a save/load
    /// round trip inside the disposable harness profile. Returns failure labels only.
    /// </summary>
    public string[] CheckCabUpgradeEconomy(string profileDirectory)
    {
        var failures = new List<string>();
        void Check(bool ok, string label)
        {
            if (ok) GD.Print("PASS: " + label);
            else failures.Add(label);
        }

        try
        {
            Check(CabUpgradeRules.UpgradeCount == CabPerkRules.VehicleCount * CabUpgradeRules.TrackCount,
                "upgrade count covers every cab and track");
            Check(CabUpgradeRules.UpgradeCount == 18, "six cabs x three tracks = 18 slots");

            // Every cab, every track: rank 0..3 costs 30/70/130 and stops at max.
            for (int vehicle = 0; vehicle < CabPerkRules.VehicleCount; vehicle++)
            {
                for (int track = 0; track < CabUpgradeRules.TrackCount; track++)
                {
                    string slot = $"cab {vehicle} track {track}";
                    var data = new RunRecordManager.RunRecordData { Scrap = 500 };
                    Check(CabUpgradeRules.Level(data, vehicle, track) == 0, slot + " starts at rank 0");
                    int spent = 0;
                    for (int rank = 0; rank < CabUpgradeRules.MaxLevel; rank++)
                    {
                        int cost = CabUpgradeRules.Cost(rank);
                        int bank = data.Scrap;
                        Check(CabUpgradeRules.TryBuy(data, vehicle, track), $"{slot} buys rank {rank + 1}");
                        spent += cost;
                        Check(data.Scrap == bank - cost, $"{slot} rank {rank + 1} costs {cost}");
                        Check(CabUpgradeRules.Level(data, vehicle, track) == rank + 1, $"{slot} reads rank {rank + 1}");
                    }
                    Check(spent == 230, slot + " ranks cost 30+70+130");
                    Check(data.CabUpgrades[vehicle * CabUpgradeRules.TrackCount + track] == CabUpgradeRules.MaxLevel,
                        slot + " stores max rank at its index");
                    int maxedScrap = data.Scrap;
                    Check(!CabUpgradeRules.TryBuy(data, vehicle, track), slot + " refuses a purchase past max rank");
                    Check(data.Scrap == maxedScrap, slot + " max-rank refusal spends nothing");
                }
            }

            Check(CabUpgradeRules.Cost(-1) == 0 && CabUpgradeRules.Cost(CabUpgradeRules.MaxLevel) == 0
                && CabUpgradeRules.Cost(CabUpgradeRules.MaxLevel + 1) == 0, "out-of-range ranks have no cost");

            // Invalid slots, null records, and empty wallets mutate nothing.
            var invalid = new RunRecordManager.RunRecordData { Scrap = 500 };
            Check(!CabUpgradeRules.TryBuy(null, 0, 0), "null record purchase is refused");
            Check(!CabUpgradeRules.TryBuy(invalid, -1, 0), "negative cab is refused");
            Check(!CabUpgradeRules.TryBuy(invalid, CabPerkRules.VehicleCount, 0), "high cab is refused");
            Check(!CabUpgradeRules.TryBuy(invalid, 0, -1), "negative track is refused");
            Check(!CabUpgradeRules.TryBuy(invalid, 0, CabUpgradeRules.TrackCount), "high track is refused");
            Check(invalid.Scrap == 500 && Array.TrueForAll(invalid.CabUpgrades, value => value == 0),
                "invalid purchases do not mutate");
            Check(CabUpgradeRules.Level(null, 0, 0) == 0, "null record reads rank 0");
            Check(CabUpgradeRules.Level(invalid, -1, 0) == 0 && CabUpgradeRules.Level(invalid, 0, -1) == 0,
                "invalid slot reads rank 0");

            var broke = new RunRecordManager.RunRecordData { Scrap = CabUpgradeRules.Cost(0) - 1 };
            Check(!CabUpgradeRules.TryBuy(broke, 0, 0), "insufficient scrap is refused");
            Check(broke.Scrap == CabUpgradeRules.Cost(0) - 1 && CabUpgradeRules.Level(broke, 0, 0) == 0,
                "insufficient-scrap refusal does not mutate");

            // Truncated, null, and out-of-range arrays normalize to 18 clamped slots.
            int[] nullRanks = CabUpgradeRules.Normalize(null);
            Check(nullRanks.Length == CabUpgradeRules.UpgradeCount && Array.TrueForAll(nullRanks, value => value == 0),
                "null ranks normalize to 18 zeroes");

            int[] shortRanks = CabUpgradeRules.Normalize(new[] { 1, 2, 3 });
            Check(shortRanks.Length == CabUpgradeRules.UpgradeCount, "truncated ranks pad to 18");
            Check(shortRanks[0] == 1 && shortRanks[1] == 2 && shortRanks[2] == 3 && shortRanks[17] == 0,
                "truncated ranks keep their prefix");

            int[] invalidRanks = CabUpgradeRules.Normalize(new[] { -4, 9, 2 });
            Check(invalidRanks.Length == CabUpgradeRules.UpgradeCount, "invalid ranks normalize to 18");
            Check(invalidRanks[0] == 0 && invalidRanks[1] == CabUpgradeRules.MaxLevel && invalidRanks[2] == 2,
                "invalid ranks clamp to 0..3");

            var truncatedData = new RunRecordManager.RunRecordData { CabUpgrades = new[] { 3 }, Scrap = 100 };
            Check(CabUpgradeRules.Level(truncatedData, 0, 0) == 3, "short array keeps a valid rank");
            Check(CabUpgradeRules.Level(truncatedData, 0, 1) == 0, "short array missing slot reads 0");
            Check(CabUpgradeRules.TryBuy(truncatedData, 0, 1), "buy repairs a truncated array");
            Check(truncatedData.CabUpgrades.Length == CabUpgradeRules.UpgradeCount, "repaired array has 18 slots");
            Check(truncatedData.CabUpgrades[0] == 3 && truncatedData.CabUpgrades[1] == 1, "repair keeps earlier ranks");

            var corruptData = new RunRecordManager.RunRecordData { CabUpgrades = new[] { 99, -2 } };
            Check(CabUpgradeRules.Level(corruptData, 0, 0) == CabUpgradeRules.MaxLevel, "stored rank above max reads max");
            Check(CabUpgradeRules.Level(corruptData, 0, 1) == 0, "stored negative rank reads 0");

            // A purchase only touches its slot and scrap.
            var progress = new RunRecordManager.RunRecordData
            {
                Scrap = 100,
                BestShiftNumber = 7,
                HighestTotalCash = 12345,
                TotalFaresDelivered = 42,
                NeonCells = 9,
                CabMasteryXp = new[] { 5, 4, 3, 2, 1, 0 }
            };
            string masteryBefore = string.Join(",", progress.CabMasteryXp);
            Check(CabUpgradeRules.TryBuy(progress, 4, 2), "purchase on a populated record succeeds");
            Check(progress.CabUpgrades[4 * CabUpgradeRules.TrackCount + 2] == 1, "purchase lands in the requested slot");
            Check(progress.BestShiftNumber == 7 && progress.HighestTotalCash == 12345
                && progress.TotalFaresDelivered == 42 && progress.NeonCells == 9
                && string.Join(",", progress.CabMasteryXp) == masteryBefore, "purchase preserves unrelated progress");

            if (string.IsNullOrWhiteSpace(profileDirectory))
            {
                failures.Add("a disposable profile directory is required for the save/load round trip");
                return failures.ToArray();
            }

            HarnessProfile.Configure(profileDirectory);
            var saved = new RunRecordManager.RunRecordData
            {
                Scrap = 777,
                BestShiftNumber = 9,
                HighestTotalCash = 4321,
                TotalFaresDelivered = 12,
                NeonCells = 5,
                CabMasteryXp = new[] { 1, 2, 3, 4, 5, 0 },
                CabUpgrades = new int[CabUpgradeRules.UpgradeCount]
            };
            saved.CabUpgrades[2] = 2;
            saved.CabUpgrades[5 * CabUpgradeRules.TrackCount + 0] = 3;
            saved.CabUpgrades[5 * CabUpgradeRules.TrackCount + 1] = 2;
            saved.CabUpgrades[5 * CabUpgradeRules.TrackCount + 2] = 1;
            RunRecordManager.Save(saved);

            var loaded = RunRecordManager.Load();
            Check(loaded.CabUpgrades.Length == CabUpgradeRules.UpgradeCount, "save/load keeps 18 slots");
            Check(string.Join(",", loaded.CabUpgrades) == string.Join(",", saved.CabUpgrades),
                "save/load round-trips every rank");
            Check(loaded.Scrap == 777, "save/load keeps scrap");
            Check(loaded.BestShiftNumber == 9 && loaded.HighestTotalCash == 4321
                && loaded.TotalFaresDelivered == 12 && loaded.NeonCells == 5, "save/load preserves unrelated progress");
            Check(string.Join(",", loaded.CabMasteryXp) == "1,2,3,4,5,0", "save/load preserves mastery");

            // A hand-edited file is normalized on load instead of throwing.
            string recordsPath = System.IO.Path.Combine(HarnessProfile.DirectoryPath, "pain_taxi_records.json");
            System.IO.File.WriteAllText(recordsPath,
                "{\"SchemaVersion\":7,\"Scrap\":50,\"HighestTotalCash\":321,\"CabUpgrades\":[-1,99,2]}");
            var recovered = RunRecordManager.Load();
            Check(recovered.CabUpgrades.Length == CabUpgradeRules.UpgradeCount, "load pads truncated ranks");
            Check(recovered.CabUpgrades[0] == 0 && recovered.CabUpgrades[1] == CabUpgradeRules.MaxLevel
                && recovered.CabUpgrades[2] == 2 && recovered.CabUpgrades[17] == 0, "load clamps invalid ranks");
            Check(recovered.Scrap == 50 && recovered.HighestTotalCash == 321, "load keeps unrelated fields");
        }
        catch (Exception ex)
        {
            failures.Add(ex.ToString());
        }
        return failures.ToArray();
    }

    public Godot.Collections.Dictionary Observe(Node scene)
    {
        RetroNeonCabShell shell = FindNode<RetroNeonCabShell>(scene, "RetroNeonCabShell");
        Godot.Collections.Dictionary result = shell?.ObserveHarnessState() ?? new Godot.Collections.Dictionary();
        result["harness_observed"] = shell != null;
        result["configured_seed"] = ConfiguredSeed;
        result["profile_directory"] = ProfileDirectory;
        result["setup_mode"] = SetupMode;
        return result;
    }

    public bool StartTaxiRun(Node scene)
    {
        RetroNeonCabShell shell = FindNode<RetroNeonCabShell>(scene, "RetroNeonCabShell");
        if (shell == null)
            return false;
        shell.StartRun();
        return true;
    }

    public bool StartSeededEndless(Node scene, int seed)
    {
        RetroNeonCabShell shell = FindNode<RetroNeonCabShell>(scene, "RetroNeonCabShell");
        if (shell == null)
            return false;
        shell.StartEndlessRoadWithSeed(seed);
        return true;
    }

    /// <summary>Arrange a passenger fixture by using Kart's production passenger API.</summary>
    public void BoardBeforeReconnect(Kart host)
    {
        host.BoardPassenger(new GameManager.CustomerData
        {
            Distance = GameManager.CustomerDistance.Far,
            Wealth = GameManager.CustomerWealth.High,
            Archetype = GameManager.CustomerArchetype.VIP,
            MaxAcceptableDamage = 30,
            GroupSize = 1,
            LoadTime = 1f,
            IsGolden = true,
            RescuedMultiplier = 1.25f,
            DistrictIndex = 2
        });
    }

    public bool HasReconnectPassenger(Kart host) =>
        host.ActivePassenger is { IsGolden: true, DistrictIndex: 2, RescuedMultiplier: 1.25f,
            Archetype: GameManager.CustomerArchetype.VIP } &&
        host.FindChild("PassengerInCab", true, false) is PassengerActor;

    public bool ArrangePassenger(Node scene, bool boarding = false)
    {
        Kart kart = FindNode<Kart>(scene, "Kart");
        if (kart == null)
            return false;

        var customer = new GameManager.CustomerData
        {
            Distance = GameManager.CustomerDistance.Moderate,
            Wealth = GameManager.CustomerWealth.Medium,
            Archetype = GameManager.CustomerArchetype.Standard,
            MaxAcceptableDamage = 30,
            GroupSize = 1,
            LoadTime = 1.0f
        };
        kart.BoardPassenger(customer);
        // Keep the fixture on the same production path as PickupZone: boarding also
        // chooses a destination and spawns the drop-off beacon.
        FindNode<TaxiMode>(scene, "TaxiMode")?.OnPassengerBoarded(1, customer);
        kart.SetBoardingProgress(boarding ? 0.55f : 0.0f);
        return true;
    }

    /// <summary>Arrange the taxi at its production destination after ensuring a passenger.</summary>
    public bool ArrangeDropoff(Node scene)
    {
        Kart kart = FindNode<Kart>(scene, "Kart");
        TaxiMode mode = FindNode<TaxiMode>(scene, "TaxiMode");
        if (kart == null || mode == null)
            return false;
        if (!kart.ActivePassenger.HasValue && !ArrangePassenger(scene))
            return false;

        Vector3 destination = mode.GetPlayerDestination(1);
        if (destination == Vector3.Zero)
            return false;
        kart.GlobalPosition = destination + Vector3.Up * 0.65f;
        kart.LinearVelocity = Vector3.Zero;
        return true;
    }

    /// <summary>Arrange a damaged taxi at the nearest production repair shop.</summary>
    public bool ArrangeRepair(Node scene)
    {
        Kart kart = FindNode<Kart>(scene, "Kart");
        TrackBuilder track = FindNode<TrackBuilder>(scene, "TrackBuilder");
        if (kart == null || track == null)
            return false;

        GameManager.Instance?.AwardPayout(1, 500);
        GameManager.Instance?.ApplyVehicleDamage(1, 40);
        RepairShop shop = track.GetNearestRepairShop(kart.GlobalPosition);
        if (shop == null)
            return false;
        // The service lane runs along shop-local Z. Face down the lane.
        kart.GlobalTransform = new Transform3D(shop.GlobalBasis, shop.GlobalPosition + Vector3.Up * 0.5f);
        kart.AngularVelocity = Vector3.Zero;
        kart.LinearVelocity = Vector3.Zero;
        return true;
    }

    public bool ArrangeResults(Node scene)
    {
        RetroNeonCabShell shell = FindNode<RetroNeonCabShell>(scene, "RetroNeonCabShell");
        if (shell == null)
            return false;
        shell.ShowResults(1);
        return true;
    }

    /// <summary>Test-only: equip a crafted weapon on a peer using the production authority path.</summary>
    public bool EquipCraftedWeaponForPeer(Node scene, int peerId, string weaponId, int tier)
    {
        GameManager gm = FindNode<GameManager>(scene, "GameManager");
        return gm != null && gm.EquipCraftedWeapon(peerId, weaponId, tier);
    }

    /// <summary>Test-only: award a payout on a peer using the production authority path.</summary>
    public bool AwardPayoutForPeer(Node scene, int peerId, int amount)
    {
        GameManager gm = FindNode<GameManager>(scene, "GameManager");
        if (gm == null)
            return false;
        gm.AwardPayout(peerId, amount);
        return true;
    }

    /// <summary>Observe a peer's replicated weapon state for harness assertions.</summary>
    public Godot.Collections.Dictionary ObservePeerWeapon(Node scene, int peerId)
    {
        GameManager gm = FindNode<GameManager>(scene, "GameManager");
        var result = new Godot.Collections.Dictionary();
        GameManager.Weapon weapon = gm?.GetPlayerWeapon(peerId);
        result["found"] = weapon != null;
        result["weapon_id"] = weapon?.WeaponId ?? string.Empty;
        result["weapon_tier"] = weapon?.Tier ?? 0;
        result["weapon_max_ammo"] = weapon?.MaxAmmo ?? 0;
        result["weapon_ammo"] = weapon?.Ammo ?? 0;
        result["weapon_class"] = weapon == null ? -1 : (int)weapon.Class;
        return result;
    }

    /// <summary>Enable or disable PerfProbe measurement for rendered stress scripts.</summary>
    public void SetPerfProbeEnabled(bool enabled) => PerfProbe.Enabled = enabled;

    public void ResetPerfProbe() => PerfProbe.Reset();

    /// <summary>Snapshots active hotspot counters for JSON summaries in GDScript probes.</summary>
    public Godot.Collections.Array<Godot.Collections.Dictionary> CapturePerfHotspots()
    {
        var result = new Godot.Collections.Array<Godot.Collections.Dictionary>();
        IReadOnlyList<PerfProbeSnapshot> snapshots = PerfProbe.Capture();
        for (int i = 0; i < snapshots.Count; i++)
        {
            PerfProbeSnapshot snapshot = snapshots[i];
            if (snapshot.Calls <= 0)
                continue;
            var row = new Godot.Collections.Dictionary();
            row["hotspot"] = snapshot.Hotspot.ToString();
            row["calls"] = snapshot.Calls;
            row["total_ms"] = Math.Round(snapshot.TotalMilliseconds, 3);
            row["max_ms"] = Math.Round(snapshot.MaxMilliseconds, 3);
            row["avg_ms"] = Math.Round(snapshot.TotalMilliseconds / snapshot.Calls, 4);
            row["allocated_bytes"] = snapshot.AllocatedBytes;
            result.Add(row);
        }
        return result;
    }

    private static T FindNode<T>(Node scene, string name) where T : Node
    {
        if (scene == null)
            return null;
        if (scene is T typed && (string.IsNullOrEmpty(name) || typed.Name == name))
            return typed;
        return scene.FindChild(name, true, false) as T;
    }
}
