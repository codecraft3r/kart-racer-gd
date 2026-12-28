using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;
using File = System.IO.File;
using System.Text.Json;

public static class RunRecordManager
{
    private const string RecordsFilePath = "user://pain_taxi_records.json";
    private static readonly JsonSerializerOptions SaveFormat = new() { WriteIndented = true };
    private const string BackupFileSuffix = ".bak";
    private static string ResolvedRecordsFilePath => HarnessProfile.Resolve(RecordsFilePath);

    static RunRecordManager()
    {
        // Build both JSON contracts on the first menu/profile load. Even a brand-new
        // driver should not pay this initialization cost during their first payout.
        // Only a blank record is used here, without touching either save file.
        string json = System.Text.Encoding.UTF8.GetString(
            JsonSerializer.SerializeToUtf8Bytes(new RunRecordData(), SaveFormat));
        _ = JsonSerializer.Deserialize<RunRecordData>(json);
    }

    public class RunRecordData
    {
        public int SchemaVersion { get; set; } = ProgressionRules.CurrentSchemaVersion;
        public int BestShiftNumber { get; set; } = 1;
        public int HighestTotalCash { get; set; } = 0;
        public int HighestSingleFare { get; set; } = 0;
        public int TotalFaresDelivered { get; set; } = 0;
        public int TotalStyleTipsEarned { get; set; } = 0;

        /// <summary>
        /// Best endless distance per run seed, keyed by the seed as text. Seeded runs are
        /// repeatable, so a seed is a fair yardstick for comparing attempts.
        /// </summary>
        public Dictionary<string, int> BestEndlessDistanceBySeed { get; set; } = new();

        /// <summary>Best endless distance across every seed, used for garage unlocks.</summary>
        public int BestEndlessDistance { get; set; } = 0;

        // Stage 01 (SchemaVersion 2) progression fields
        public int DispatchXp { get; set; } = 0;
        public int DispatchRank { get; set; } = 1;
        public int Scrap { get; set; } = 0;
        public int LifetimeRivalsWrecked { get; set; } = 0;
        public int LifetimeEndlessTakedowns { get; set; } = 0;

        // Stage 02 (SchemaVersion 3) Cab Mastery & Pit Stop draft tracking
        public int[] CabMasteryXp { get; set; } = new int[CabPerkRules.VehicleCount];
        public int TotalSkillDraftsBought { get; set; } = 0;

        // Persistent cab upgrades (vehicle * 3 + track: Engine/Tires/Armor), 0..3 ranks.
        public int[] CabUpgrades { get; set; } = new int[CabPerkRules.VehicleCount * 3];

        // Stage 03 (SchemaVersion 4) Dispatcher Permits, Districts & Rival Factions
        public List<string> UnlockedPermits { get; set; } = new() { "permit_downtown" };
        public int[] DistrictFaresDelivered { get; set; } = new int[DistrictRules.DistrictCount];
        public int LifetimeInterceptorsWrecked { get; set; } = 0;

        // Stage 04 (SchemaVersion 5) 3-Resource Economy & Craftable Special Weapons
        public int NeonCells { get; set; } = 0;
        public int ContrabandTech { get; set; } = 0;
        public Dictionary<string, int> CraftedWeapons { get; set; } = new();
        public string EquippedStartingWeaponId { get; set; } = string.Empty;

        // Stage 05 (SchemaVersion 6) Achievements, Daily Contracts & Full-Fleet Cosmetics
        public List<string> UnlockedAchievements { get; set; } = new();
        public int DailyContractSeed { get; set; } = 0;
        public int[] DailyContractProgress { get; set; } = new int[3];
        public bool[] DailyContractClaimed { get; set; } = new bool[3];
        public bool DailyContractRewardClaimed { get; set; } = false;
        public List<string> UnlockedCosmetics { get; set; } = new(CosmeticCatalog.StarterIds);
        public int CosmeticPityCounter { get; set; } = 0;
        public int CosmeticRollNonce { get; set; } = 0;
        public Dictionary<string, Dictionary<string, string>> EquippedCosmeticsByCab { get; set; } = new();
        public string EquippedBadgeId { get; set; } = "badge_rookie_meter";
        public int GoldenFaresDelivered { get; set; } = 0;
        public int AceRivalsWrecked { get; set; } = 0;

        /// <summary>Optional per-road-seed high score, separate from distance records.</summary>
        public int TrackedKit { get; set; } = -1;
        public Dictionary<string, int> BestRoadScoreBySeed { get; set; } = new();

        // Stage 06 (SchemaVersion 7) Boss Shifts, Co-op Raids, Daily City & Endless Pace Splits
        public int BossShiftsCleared { get; set; } = 0;
        public int CoopRaidsCleared { get; set; } = 0;
        public Dictionary<string, int> DailyCityBestBySeed { get; set; } = new();
        public Dictionary<string, float[]> EndlessSplitsBySeed { get; set; } = new();
    }

    private static int[] NormalizeIntArray(int[] raw, int length)
    {
        var result = new int[length];
        if (raw == null)
            return result;

        int count = Math.Min(raw.Length, result.Length);
        for (int i = 0; i < count; i++)
            result[i] = Math.Max(0, raw[i]);

        return result;
    }

    private static bool[] NormalizeBoolArray(bool[] raw, int length)
    {
        var result = new bool[length];
        if (raw == null)
            return result;
        int count = Math.Min(raw.Length, result.Length);
        for (int i = 0; i < count; i++)
            result[i] = raw[i];
        return result;
    }

    private static List<string> NormalizePermits(List<string> raw)
    {
        var set = new HashSet<string>(StringComparer.Ordinal) { "permit_downtown" };
        var result = new List<string> { "permit_downtown" };
        if (raw != null)
        {
            foreach (string id in raw)
            {
                string trimmed = id?.Trim() ?? string.Empty;
                if (!string.IsNullOrEmpty(trimmed) && PermitCatalog.Find(trimmed) != null && set.Add(trimmed))
                    result.Add(trimmed);
            }
        }
        return result;
    }

    private static Dictionary<string, int> NormalizeCraftedWeapons(Dictionary<string, int> raw)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        if (raw == null)
            return result;
        foreach (var kv in raw)
        {
            if (WeaponCatalog.Find(kv.Key) != null && kv.Value >= 1)
                result[kv.Key.Trim()] = Math.Clamp(kv.Value, 1, 2);
        }
        return result;
    }

    private static string ToSystemPath(string path)
    {
        return path.StartsWith("user://", StringComparison.OrdinalIgnoreCase) ||
               path.StartsWith("res://", StringComparison.OrdinalIgnoreCase)
            ? ProjectSettings.GlobalizePath(path)
            : path;
    }

    private static RunRecordData NormalizeRecord(RunRecordData data)
    {
        // Records written before endless tracking existed have no map for it.
        data.BestEndlessDistanceBySeed ??= new Dictionary<string, int>();
        data.BestRoadScoreBySeed ??= new Dictionary<string, int>();
        data.EndlessSplitsBySeed ??= new();
        data.DailyCityBestBySeed ??= new();
        data.EquippedCosmeticsByCab ??= new();
        data.UnlockedAchievements ??= new();
        data.UnlockedCosmetics ??= new(CosmeticCatalog.StarterIds);
        data.DailyContractProgress = NormalizeIntArray(data.DailyContractProgress, 3);
        data.DailyContractClaimed = NormalizeBoolArray(data.DailyContractClaimed, 3);
        // Migration: older saves only tracked "whole set paid". Mark visible/complete jobs as
        // claimed so we don't double-pay individual rewards, while still allowing partial sets
        // to claim newly completed jobs.
        if (data.DailyContractRewardClaimed)
        {
            int[] claimedIndices = DailyContracts.Selection(data.DailyContractSeed);
            for (int i = 0; i < claimedIndices.Length && i < data.DailyContractClaimed.Length; i++)
            {
                int target = AchievementCatalog.DailyTemplates[claimedIndices[i]].Target;
                if (i < data.DailyContractProgress.Length && data.DailyContractProgress[i] >= target)
                    data.DailyContractClaimed[i] = true;
            }
        }
        // A current-version save can still have missing or malformed values.
        // Retain the valid parts of the garage when an individual field is bad.
        data.SchemaVersion = Math.Max(data.SchemaVersion, ProgressionRules.CurrentSchemaVersion);
        data.DispatchXp = Math.Max(0, data.DispatchXp);
        data.Scrap = Math.Max(0, data.Scrap);
        data.LifetimeRivalsWrecked = Math.Max(0, data.LifetimeRivalsWrecked);
        data.LifetimeEndlessTakedowns = Math.Max(0, data.LifetimeEndlessTakedowns);
        data.TotalSkillDraftsBought = Math.Max(0, data.TotalSkillDraftsBought);
        data.LifetimeInterceptorsWrecked = Math.Max(0, data.LifetimeInterceptorsWrecked);
        data.AceRivalsWrecked = Math.Max(0, data.AceRivalsWrecked);
        data.BossShiftsCleared = Math.Max(0, data.BossShiftsCleared);
        data.CoopRaidsCleared = Math.Max(0, data.CoopRaidsCleared);
        data.NeonCells = Math.Max(0, data.NeonCells);
        data.ContrabandTech = Math.Max(0, data.ContrabandTech);
        data.CabMasteryXp = NormalizeIntArray(data.CabMasteryXp, CabPerkRules.VehicleCount);
        data.CabUpgrades = CabUpgradeRules.Normalize(data.CabUpgrades);
        data.UnlockedPermits = NormalizePermits(data.UnlockedPermits);
        data.DistrictFaresDelivered = NormalizeIntArray(data.DistrictFaresDelivered, DistrictRules.DistrictCount);
        data.CraftedWeapons = NormalizeCraftedWeapons(data.CraftedWeapons);
        data.EquippedStartingWeaponId = data.EquippedStartingWeaponId != null && data.CraftedWeapons.ContainsKey(data.EquippedStartingWeaponId)
            ? data.EquippedStartingWeaponId
            : string.Empty;
        data.DispatchRank = ProgressionRules.ComputeRankFromTotalXp(data.DispatchXp);
        return data;
    }

    private static bool TryLoadRecord(string path, out RunRecordData data)
    {
        data = null;
        if (!FileAccess.FileExists(path))
            return false;

        string json;
        using (var file = FileAccess.Open(path, FileAccess.ModeFlags.Read))
        {
            if (file == null)
                return false;
            json = file.GetAsText();
        }

        // Deserializing {} would silently replace a player's progress with
        // defaults and rotate that empty file over the last good backup.
        ReadOnlySpan<char> record = json.AsSpan().Trim();
        if (record.Length < 2 || record[0] != '{' || record[^1] != '}' || record[1..^1].Trim().IsEmpty)
            return false;

        try
        {
            RunRecordData parsed = JsonSerializer.Deserialize<RunRecordData>(json);
            if (parsed == null)
                return false;
            data = NormalizeRecord(parsed);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static RunRecordData Load()
    {
        string path = ResolvedRecordsFilePath;
        // Never mutate the pending snapshot through a failed shop transaction.
        if (_pendingReward != null && path == _pendingPath)
            return JsonSerializer.Deserialize<RunRecordData>(_pendingReward);
        if (TryLoadRecord(path, out RunRecordData data))
            return data;

        // A truncated or hand-edited file must not wipe progress: recover the
        // last good backup instead of silently starting over.
        if (TryLoadRecord(path + BackupFileSuffix, out data))
        {
            GD.PushWarning("RunRecordManager: recovered run records from the last good backup.");
            return data;
        }

        if (FileAccess.FileExists(path) || FileAccess.FileExists(path + BackupFileSuffix))
            GD.PushWarning("RunRecordManager: run records are unreadable and no usable backup exists.");
        return new RunRecordData();
    }

    private static byte[] _pendingReward;
    private static string _pendingPath;
    public static bool HasPendingReward => _pendingReward != null && ResolvedRecordsFilePath == _pendingPath;

    // Gameplay rewards survive a temporary write failure in memory. Purchases
    // use TrySave directly so a rejected spend can never be replayed later.
    internal static bool SaveReward(RunRecordData data)
    {
        if (TrySave(data)) return true;
        _pendingPath = ResolvedRecordsFilePath;
        _pendingReward = JsonSerializer.SerializeToUtf8Bytes(data);
        return false;
    }

    public static void RetryPendingReward()
    {
        if (HasPendingReward) TrySave(Load());
    }

    public static void Save(RunRecordData data) => TrySave(data);

    public static bool TrySave(RunRecordData data)
    {
        NormalizeRecord(data);

        string path = ResolvedRecordsFilePath;
        string systemPath = ToSystemPath(path);
        // Separate temporary files also protect simultaneous game instances.
        string tempPath = systemPath + "." + System.Environment.ProcessId + ".tmp";
        try
        {
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(data, SaveFormat);
            using (var file = File.Open(tempPath, System.IO.FileMode.Create, System.IO.FileAccess.Write, System.IO.FileShare.None))
            {
                file.Write(bytes);
                file.Flush(flushToDisk: true);
            }

            // A broken primary must never displace the last good backup.
            if (TryLoadRecord(path, out _))
                File.Replace(tempPath, systemPath, systemPath + BackupFileSuffix);
            else
                File.Move(tempPath, systemPath, overwrite: true);
            if (_pendingPath == path)
            {
                _pendingReward = null;
                _pendingPath = null;
            }
            return true;
        }
        catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException
            or JsonException or ArgumentException or NotSupportedException)
        {
            GD.PushWarning($"RunRecordManager: could not save records ({error.Message}).");
            try { File.Delete(tempPath); }
            catch (System.IO.IOException) { }
            catch (UnauthorizedAccessException) { }
            return false;
        }
    }

    public static bool AwardResources(int scrapDelta, int neonDelta, int techDelta)
    {
        if (scrapDelta <= 0 && neonDelta <= 0 && techDelta <= 0)
            return true;
        RunRecordData current = Load();
        current.Scrap += Math.Max(0, scrapDelta);
        current.NeonCells += Math.Max(0, neonDelta);
        current.ContrabandTech += Math.Max(0, techDelta);
        return SaveReward(current);
    }

    public static int GetWeaponTier(RunRecordData data, string weaponId)
    {
        if (data?.CraftedWeapons == null || string.IsNullOrWhiteSpace(weaponId))
            return 0;
        return data.CraftedWeapons.TryGetValue(weaponId.Trim(), out int tier) ? Math.Clamp(tier, 0, 2) : 0;
    }

    public static bool TryCraftOrUpgradeWeapon(string weaponId)
    {
        WeaponCatalog.WeaponDef? found = WeaponCatalog.Find(weaponId);
        if (found == null)
            return false;
        RunRecordData current = Load();
        int tier = GetWeaponTier(current, found.Value.Id);
        if (!WeaponCatalog.CanCraftOrUpgrade(found.Value.Id, tier, current.Scrap, current.NeonCells, current.ContrabandTech))
            return false;

        if (tier <= 0)
        {
            current.Scrap -= found.Value.CraftScrap;
            current.NeonCells -= found.Value.CraftNeon;
            current.ContrabandTech -= found.Value.CraftTech;
            current.CraftedWeapons[found.Value.Id] = 1;
        }
        else
        {
            current.Scrap -= found.Value.UpgradeScrap;
            current.NeonCells -= found.Value.UpgradeNeon;
            current.ContrabandTech -= found.Value.UpgradeTech;
            current.CraftedWeapons[found.Value.Id] = 2;
        }
        EvaluateCareerAchievements(current);
        return TrySave(current);
    }

    public static bool TryEquipStartingWeapon(string weaponId)
    {
        RunRecordData current = Load();
        if (string.IsNullOrWhiteSpace(weaponId))
        {
            current.EquippedStartingWeaponId = string.Empty;
            return TrySave(current);
        }
        if (GetWeaponTier(current, weaponId) < 1)
            return false;
        current.EquippedStartingWeaponId = weaponId.Trim();
        return TrySave(current);
    }

    public static bool HasCosmetic(RunRecordData data, string cosmeticId)
    {
        if (string.IsNullOrWhiteSpace(cosmeticId)) return false;
        if (Array.IndexOf(CosmeticCatalog.StarterIds, cosmeticId) >= 0) return true;
        return data?.UnlockedCosmetics != null && data.UnlockedCosmetics.Contains(cosmeticId);
    }

    public static bool ApplyAchievement(RunRecordData data, string achievementId)
    {
        var found = AchievementCatalog.Find(achievementId);
        if (found == null || data == null)
            return false;

        data.UnlockedAchievements ??= new List<string>();
        if (data.UnlockedAchievements.Contains(found.Value.Id))
            return false;

        data.UnlockedAchievements.Add(found.Value.Id);
        data.DispatchXp += Math.Max(0, found.Value.XpReward);
        data.Scrap += Math.Max(0, found.Value.ScrapReward);
        data.NeonCells += Math.Max(0, found.Value.NeonReward);
        data.ContrabandTech += Math.Max(0, found.Value.TechReward);
        data.UnlockedCosmetics ??= new List<string>(CosmeticCatalog.StarterIds);
        if (!string.IsNullOrEmpty(found.Value.CosmeticRewardId) && !data.UnlockedCosmetics.Contains(found.Value.CosmeticRewardId))
            data.UnlockedCosmetics.Add(found.Value.CosmeticRewardId);
        data.DispatchRank = ProgressionRules.ComputeRankFromTotalXp(data.DispatchXp);
        return true;
    }

    public static bool TryUnlockAchievement(string achievementId, out AchievementCatalog.AchievementDef unlocked)
    {
        unlocked = default;
        var found = AchievementCatalog.Find(achievementId);
        if (found == null)
            return false;

        var current = Load();
        if (!ApplyAchievement(current, found.Value.Id))
            return false;

        Save(current);
        unlocked = found.Value;
        return true;
    }

    private static void EvaluateCareerAchievements(RunRecordData data)
    {
        if (data == null)
            return;

        // Walk the actual catalogs so duplicate, obsolete and invalid save entries don't count.
        if (Array.TrueForAll(PermitCatalog.All, permit => HasPermit(data, permit.Id)))
            ApplyAchievement(data, "full_license");

        int craftedCount = 0;
        foreach (var weapon in WeaponCatalog.Craftables)
            if (GetWeaponTier(data, weapon.Id) > 0) craftedCount++;
        if (craftedCount >= 3)
            ApplyAchievement(data, "chop_shop_regular");

        if (ProgressionRules.ComputeRankFromTotalXp(data.DispatchXp) >= 3)
        {
            data.UnlockedCosmetics ??= new List<string>(CosmeticCatalog.StarterIds);
            if (!data.UnlockedCosmetics.Contains("cyan_plasma")) data.UnlockedCosmetics.Add("cyan_plasma");
        }

        if (data.GoldenFaresDelivered >= 3)
            ApplyAchievement(data, "golden_touch");

        if (data.CabMasteryXp != null)
        {
            int count = Math.Min(data.CabMasteryXp.Length, CabPerkRules.VehicleCount);
            for (int i = 0; i < count; i++)
            {
                if (CabPerkRules.ComputeMasteryLevel(data.CabMasteryXp[i]) >= 5)
                {
                    ApplyAchievement(data, "cab_master");
                    break;
                }
            }
        }

        int rank = ProgressionRules.ComputeRankFromTotalXp(data.DispatchXp);
        bool allUnlocked = true;
        for (int i = 0; i < CabPerkRules.VehicleCount; i++)
        {
            if (!CabPerkRules.CheckVehicleUnlock(i, data.HighestTotalCash, data.BestEndlessDistance, rank))
            {
                allUnlocked = false;
                break;
            }
        }
        if (allUnlocked)
            ApplyAchievement(data, "full_fleet");
    }

    public static LootRollRules.DropOutcome ExecuteCosmeticDropRoll(int seed, bool guaranteeCosmetic = false)
    {
        var current = Load();
        var outcome = ApplyCosmeticDrop(current, seed, guaranteeCosmetic);
        Save(current);
        return outcome;
    }

    private static int AddReward(int value, int delta) =>
        (int)Math.Min(int.MaxValue, (long)Math.Max(0, value) + Math.Max(0, delta));

    /// <summary>Call once on the victory transition. A failed write retries the entire reward snapshot.</summary>
    public static LootRollRules.DropOutcome RecordRaidClear(int seed)
    {
        var data = Load();
        data.CoopRaidsCleared = AddReward(data.CoopRaidsCleared, 1);
        data.ContrabandTech = AddReward(data.ContrabandTech, 150);
        data.DispatchXp = AddReward(data.DispatchXp, 500);
        const string badge = "badge_syndicate_slayer";
        if (!data.UnlockedCosmetics.Contains(badge))
            data.UnlockedCosmetics.Add(badge);

        // Exhaust the exclusive pool before salvaging duplicates. Normal drop pity is independent.
        var pool = CosmeticCatalog.DropPool("raid");
        var unowned = Array.FindAll(pool, item => !data.UnlockedCosmetics.Contains(item.Id));
        bool duplicate = unowned.Length == 0;
        var choices = duplicate ? pool : unowned;
        var random = new Random(unchecked(seed * 397 ^ data.CoopRaidsCleared));
        string id = choices[random.Next(choices.Length)].Id;
        int scrap = duplicate ? LootRollRules.DuplicateScrap : 0;
        int xp = duplicate ? LootRollRules.DuplicateXp : 0;
        if (!duplicate) data.UnlockedCosmetics.Add(id);
        data.Scrap = AddReward(data.Scrap, scrap);
        data.DispatchXp = AddReward(data.DispatchXp, xp);
        SaveReward(data);
        return new LootRollRules.DropOutcome(duplicate ? "duplicate" : "cosmetic", id, scrap, 0, xp, data.CosmeticPityCounter);
    }

    public static LootRollRules.DropOutcome RecordBossClear(int seed, bool grantCosmetic = true, int tech = 0)
    {
        var data = Load();
        data.BossShiftsCleared = AddReward(data.BossShiftsCleared, 1);
        data.ContrabandTech = AddReward(data.ContrabandTech, tech);
        var drop = grantCosmetic ? ApplyCosmeticDrop(data, seed, guaranteeCosmetic: true) : default;
        SaveReward(data);
        return drop;
    }

    public static LootRollRules.DropOutcome RecordBossWreck(int seed)
    {
        var data = Load();
        data.ContrabandTech = AddReward(data.ContrabandTech, 100);
        var drop = ApplyCosmeticDrop(data, seed, guaranteeCosmetic: true);
        SaveReward(data);
        return drop;
    }

    public static LootRollRules.DropOutcome RecordAceWreck(int seed)
    {
        var data = Load();
        data.AceRivalsWrecked = AddReward(data.AceRivalsWrecked, 1);
        var drop = ApplyCosmeticDrop(data, seed);
        SaveReward(data);
        return drop;
    }

    internal static LootRollRules.DropOutcome ApplyGoldenDelivery(RunRecordData data, int seed)
    {
        data.GoldenFaresDelivered++;
        var drop = ApplyCosmeticDrop(data, seed);
        EvaluateCareerAchievements(data);
        data.DispatchRank = ProgressionRules.ComputeRankFromTotalXp(data.DispatchXp);
        return drop;
    }

    public static LootRollRules.DropOutcome RecordGoldenDelivery(int seed)
    {
        var data = Load();
        var drop = ApplyGoldenDelivery(data, seed);
        Save(data);
        return drop;
    }

    public static bool TryRecordGoldenDelivery(int seed, out LootRollRules.DropOutcome outcome)
    {
        var data = Load();
        outcome = ApplyGoldenDelivery(data, seed);
        if (TrySave(data))
            return true;

        outcome = default;
        return false;
    }

    internal static LootRollRules.DropOutcome ApplyCosmeticDrop(RunRecordData current, int seed, bool guaranteeCosmetic = false)
    {
        current.UnlockedCosmetics ??= new List<string>(CosmeticCatalog.StarterIds);
        int nonce = ++current.CosmeticRollNonce;
        var outcome = LootRollRules.Roll(seed, nonce, current.CosmeticPityCounter, current.UnlockedCosmetics, guaranteeCosmetic);
        current.CosmeticPityCounter = outcome.NewPityCounter;
        if (outcome.Kind == "cosmetic" && !string.IsNullOrEmpty(outcome.CosmeticId) && !current.UnlockedCosmetics.Contains(outcome.CosmeticId))
            current.UnlockedCosmetics.Add(outcome.CosmeticId);
        current.Scrap = AddReward(current.Scrap, outcome.ScrapBonus);
        current.NeonCells = AddReward(current.NeonCells, outcome.NeonBonus);
        current.DispatchXp = AddReward(current.DispatchXp, outcome.XpBonus);
        return outcome;
    }

    public static bool TryEquipCosmetic(int vehicleOption, string cosmeticId)
    {
        var found = CosmeticCatalog.Find(cosmeticId);
        if (found == null) return false;
        var current = Load();
        return CabLoadout.Equip(current, vehicleOption, found.Value.Slot, cosmeticId) && TrySave(current);
    }

    public static bool HasPermit(RunRecordData data, string permitId)
    {
        if (string.IsNullOrWhiteSpace(permitId))
            return false;
        if (permitId == "permit_downtown")
            return true;
        return data?.UnlockedPermits != null && data.UnlockedPermits.Contains(permitId);
    }

    public static bool HasPermitForDistrict(RunRecordData data, int districtIndex)
    {
        if (districtIndex <= 0)
            return true;
        return HasPermit(data, PermitCatalog.ForDistrict(districtIndex).Id);
    }

    public static bool TryUnlockPermit(string permitId)
    {
        RunRecordData current = Load();
        if (!PermitCatalog.CanUnlock(permitId, current.DispatchRank, current.Scrap, current.UnlockedPermits))
            return false;

        PermitCatalog.PermitDef def = PermitCatalog.Find(permitId)!.Value;
        current.Scrap = Math.Max(0, current.Scrap - def.ScrapCost);
        current.UnlockedPermits.Add(def.Id);
        EvaluateCareerAchievements(current);
        return TrySave(current);
    }

    public static bool RecordDistrictProgress(int[] districtFaresDelta, int interceptorsWreckedDelta)
    {
        RunRecordData current = Load();
        ApplyDistrictProgress(current, districtFaresDelta, interceptorsWreckedDelta);
        return TrySave(current);
    }

    internal static void ApplyDistrictProgress(RunRecordData current, int[] districtFaresDelta, int interceptorsWreckedDelta)
    {
        if (districtFaresDelta != null)
        {
            int count = Math.Min(districtFaresDelta.Length, DistrictRules.DistrictCount);
            for (int i = 0; i < count; i++)
                current.DistrictFaresDelivered[i] += Math.Max(0, districtFaresDelta[i]);
        }
        current.LifetimeInterceptorsWrecked += Math.Max(0, interceptorsWreckedDelta);
    }

    public static bool AwardProgression(int earnedXp, int earnedScrap, int rivalsWrecked, int endlessTakedowns, out ProgressionRules.RunProgressionSummary summary)
        => AwardProgression(earnedXp, earnedScrap, rivalsWrecked, endlessTakedowns, -1, out summary);

    /// <summary>
    /// Awards Dispatch XP, Scrap, Cab Mastery XP (when a valid vehicleOption is supplied), and takedown tallies atomically.
    /// Returns true only when the updated record was saved.
    /// </summary>
    public static bool AwardProgression(int earnedXp, int earnedScrap, int rivalsWrecked, int endlessTakedowns, int vehicleOption,
        out ProgressionRules.RunProgressionSummary summary, Action<RunRecordData> updateRun = null)
    {
        RunRecordData current = Load();
        int oldXp = current.DispatchXp;
        int oldScrap = current.Scrap;
        int oldRank = ProgressionRules.ComputeRankFromTotalXp(current.DispatchXp);
        int safeXp = Math.Max(0, earnedXp);
        int safeScrap = Math.Max(0, earnedScrap);

        current.DispatchXp += safeXp;
        current.Scrap += safeScrap;
        current.LifetimeRivalsWrecked += Math.Max(0, rivalsWrecked);
        current.LifetimeEndlessTakedowns += Math.Max(0, endlessTakedowns);
        if (vehicleOption >= 0 && vehicleOption < CabPerkRules.VehicleCount && safeXp > 0)
            current.CabMasteryXp[vehicleOption] += safeXp;

        // Persist run totals, checkpoint records and one-time bonuses together.
        updateRun?.Invoke(current);
        EvaluateCareerAchievements(current);
        int newRank = ProgressionRules.ComputeRankFromTotalXp(current.DispatchXp);
        current.DispatchRank = newRank;

        if (!SaveReward(current))
        {
            summary = default;
            return false;
        }

        summary = new ProgressionRules.RunProgressionSummary(current.DispatchXp - oldXp, current.Scrap - oldScrap, current.DispatchXp, oldRank, newRank);
        return true;
    }

    public static bool RecordSkillDraftPurchased(int count = 1)
    {
        if (count <= 0)
            return true;

        RunRecordData current = Load();
        current.TotalSkillDraftsBought = Math.Max(0, current.TotalSkillDraftsBought) + count;
        return TrySave(current);
    }

    /// <summary>
    /// Records an endless run against its seed and reports the previous best, so the
    /// results screen can say whether the attempt beat it.
    /// </summary>
    public static int RecordEndlessRun(int seed, int distanceMeters)
    {
        TryRecordEndlessRun(seed, distanceMeters, out int previous);
        return previous;
    }

    public static bool TryRecordEndlessRun(int seed, int distanceMeters, out int previousBest)
    {
        RunRecordData current = Load();
        previousBest = ApplyRoadRecord(current, seed, distanceMeters, null);
        EvaluateCareerAchievements(current);
        return TrySave(current);
    }

    internal static int ApplyRoadRecord(RunRecordData current, int seed, int distanceMeters, RoadPace pace)
    {
        string key = RoadKey(seed);
        current.EndlessSplitsBySeed.TryGetValue(key, out float[] best);
        if (pace != null && pace.MergeFasterInto(ref best))
            current.EndlessSplitsBySeed[key] = best;
        current.BestEndlessDistanceBySeed.TryGetValue(key, out int previousBest);
        if (distanceMeters > previousBest)
            current.BestEndlessDistanceBySeed[key] = distanceMeters;

        if (distanceMeters > current.BestEndlessDistance)
            current.BestEndlessDistance = distanceMeters;

        return previousBest;
    }

    // Plain numeric keys were estimated from a timer. Preserve them and all garage
    // unlocks, but compare new runs only against measured progress on the same road.
    internal static string RoadKey(int seed) => "z:" + seed.ToString(CultureInfo.InvariantCulture);

    public static int GetEndlessBest(int seed)
    {
        RunRecordData current = Load();
        string key = RoadKey(seed);
        return current.BestEndlessDistanceBySeed.TryGetValue(key, out int best) ? best : 0;
    }

    /// <summary>Per-road-seed high score (separate from distance). Optional for callers.</summary>
    public static int GetRoadScore(int seed)
    {
        RunRecordData data = Load();
        string key = RoadKey(seed);
        return data.BestRoadScoreBySeed.TryGetValue(key, out int best) ? best : 0;
    }

    /// <summary>Records a road score if it beats the stored per-seed best. Caller owns save.</summary>
    public static void ApplyRoadScore(RunRecordData data, int seed, int score)
    {
        if (data == null || score <= 0) return;
        string key = RoadKey(seed);
        data.BestRoadScoreBySeed ??= new Dictionary<string, int>();
        data.BestRoadScoreBySeed.TryGetValue(key, out int best);
        if (score > best)
            data.BestRoadScoreBySeed[key] = score;
    }

    public static bool CheckAndRecordRun(int shiftNumber, int totalCash, int singleFare, int faresCount, int styleTips, out List<string> newRecords)
        => TryCheckAndRecordRun(shiftNumber, totalCash, singleFare, faresCount, styleTips, out newRecords, out bool isNew) && isNew;

    public static int GetDailyCityBest(int seed) =>
        Math.Max(0, Load().DailyCityBestBySeed.GetValueOrDefault(seed.ToString(CultureInfo.InvariantCulture)));

    public static bool TryCheckAndRecordRun(int shiftNumber, int totalCash, int singleFare, int faresCount, int styleTips, out List<string> newRecords, out bool isNewRecord, int? dailyCitySeed = null)
    {
        newRecords = new List<string>();
        RunRecordData current = Load();
        isNewRecord = false;

        if (dailyCitySeed.HasValue && totalCash > 0)
        {
            string key = dailyCitySeed.Value.ToString(CultureInfo.InvariantCulture);
            if (totalCash > current.DailyCityBestBySeed.GetValueOrDefault(key))
            {
                current.DailyCityBestBySeed[key] = totalCash;
                newRecords.Add($"DAILY CITY BEST: ${totalCash:N0}");
                isNewRecord = true;
            }
        }

        if (shiftNumber > current.BestShiftNumber)
        {
            current.BestShiftNumber = shiftNumber;
            newRecords.Add($"BEST SHIFT: SHIFT {shiftNumber}");
            isNewRecord = true;
        }

        if (totalCash > current.HighestTotalCash)
        {
            current.HighestTotalCash = totalCash;
            newRecords.Add($"HIGHEST CASH: ${totalCash:N0}");
            isNewRecord = true;
        }

        if (singleFare > current.HighestSingleFare)
        {
            current.HighestSingleFare = singleFare;
            newRecords.Add($"BEST SINGLE FARE: ${singleFare:N0}");
            isNewRecord = true;
        }

        current.TotalFaresDelivered += Math.Max(0, faresCount);
        current.TotalStyleTipsEarned += Math.Max(0, styleTips);

        EvaluateCareerAchievements(current);
        return SaveReward(current);
    }
}
