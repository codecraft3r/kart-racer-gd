using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Exercises the achievement catalog awards and the career checks AwardProgression runs,
/// entirely against disposable harness profiles so the player's save is never touched.
/// </summary>
public partial class AchievementProbe : RefCounted
{
    public string[] CheckAchievements()
    {
        var failures = new List<string>();
        void Check(bool ok, string label)
        {
            if (ok) GD.Print("PASS: " + label);
            else failures.Add(label);
        }

        try
        {
            CheckCatalogAwards(Check);
            CheckCareerDetection(Check);
        }
        catch (Exception ex)
        {
            failures.Add(ex.ToString());
        }
        return failures.ToArray();
    }

    private static void CheckCatalogAwards(Action<bool, string> check)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var def in AchievementCatalog.All)
        {
            seen.Add(def.Id);
            var data = new RunRecordManager.RunRecordData
            {
                UnlockedAchievements = null,
                UnlockedCosmetics = null,
            };

            check(RunRecordManager.ApplyAchievement(data, def.Id), $"awards {def.Id} once");
            check(data.UnlockedAchievements != null && data.UnlockedAchievements.Count == 1
                && data.UnlockedAchievements.Contains(def.Id), $"records {def.Id} once");
            check(data.DispatchXp == def.XpReward && data.Scrap == def.ScrapReward
                && data.NeonCells == def.NeonReward && data.ContrabandTech == def.TechReward,
                $"pays {def.Id} its catalog currency");
            check(data.DispatchRank == ProgressionRules.ComputeRankFromTotalXp(data.DispatchXp),
                $"ranks {def.Id} from awarded xp");
            check(data.UnlockedCosmetics != null, $"initializes cosmetics for {def.Id}");
            if (!string.IsNullOrEmpty(def.CosmeticRewardId))
            {
                check(CosmeticCatalog.Find(def.CosmeticRewardId) != null, $"cosmetic {def.CosmeticRewardId} is valid");
                check(data.UnlockedCosmetics != null && data.UnlockedCosmetics.Contains(def.CosmeticRewardId),
                    $"grants {def.CosmeticRewardId} for {def.Id}");
            }

            int xp = data.DispatchXp, scrap = data.Scrap, neon = data.NeonCells, tech = data.ContrabandTech;
            int cosmetics = data.UnlockedCosmetics?.Count ?? -1;
            check(!RunRecordManager.ApplyAchievement(data, def.Id), $"rejects duplicate {def.Id}");
            check(data.UnlockedAchievements?.Count == 1 && data.DispatchXp == xp && data.Scrap == scrap
                && data.NeonCells == neon && data.ContrabandTech == tech
                && (data.UnlockedCosmetics?.Count ?? -1) == cosmetics, $"duplicate {def.Id} pays nothing");
            check(!RunRecordManager.ApplyAchievement(data, "unknown_achievement"), $"rejects unknown after {def.Id}");
            check(!RunRecordManager.ApplyAchievement(data, "  "), $"rejects blank after {def.Id}");
            check(data.DispatchXp == xp && data.Scrap == scrap && data.NeonCells == neon
                && data.ContrabandTech == tech && data.UnlockedAchievements?.Count == 1,
                $"unknown {def.Id} pays nothing");
        }
        check(seen.Count == AchievementCatalog.All.Length, "every achievement id is unique");

        var all = new RunRecordManager.RunRecordData();
        foreach (var def in AchievementCatalog.All)
            check(RunRecordManager.ApplyAchievement(all, def.Id), $"cumulative award {def.Id}");
        check(all.UnlockedAchievements?.Count == AchievementCatalog.All.Length, "cumulative catalog is recorded once");
        check(all.DispatchXp == AchievementCatalog.All.Sum(d => d.XpReward)
            && all.Scrap == AchievementCatalog.All.Sum(d => d.ScrapReward)
            && all.NeonCells == AchievementCatalog.All.Sum(d => d.NeonReward)
            && all.ContrabandTech == AchievementCatalog.All.Sum(d => d.TechReward),
            "cumulative catalog currency matches");
        check(all.DispatchRank == ProgressionRules.ComputeRankFromTotalXp(all.DispatchXp), "cumulative rank matches xp");

        check(!RunRecordManager.ApplyAchievement(null, "white_glove"), "rejects null records");
        var nullId = new RunRecordManager.RunRecordData();
        check(!RunRecordManager.ApplyAchievement(nullId, null), "rejects null achievement id");
        check(!RunRecordManager.ApplyAchievement(nullId, "  "), "rejects blank achievement id");
        check(nullId.UnlockedAchievements?.Count == 0 && nullId.DispatchXp == 0, "invalid ids pay nothing");
    }

    private static void CheckCareerDetection(Action<bool, string> check)
    {
        void Fresh(string label)
        {
            HarnessProfile.Configure($"res://artifacts/harness/achievements-{Guid.NewGuid():N}");
            GD.Print("ACHIEVEMENT PROFILE: " + label);
        }

        RunRecordManager.RunRecordData Award(Action<RunRecordManager.RunRecordData> update)
        {
            RunRecordManager.AwardProgression(1, 0, 0, 0, -1, out _, update);
            return RunRecordManager.Load();
        }

        bool Has(RunRecordManager.RunRecordData data, string id)
            => data.UnlockedAchievements != null && data.UnlockedAchievements.Contains(id);

        Fresh("permits");
        var records = Award(d => d.UnlockedPermits = new List<string>
            { "permit_downtown", "permit_harbor", "permit_docks", "permit_harbor", "not_a_permit" });
        check(!Has(records, "full_license"), "three valid permits plus duplicates and unknown do not award full_license");
        records = Award(d => d.UnlockedPermits.Add("permit_ringway"));
        check(Has(records, "full_license"), "all four valid permits award full_license");
        int scrap = records.Scrap, neon = records.NeonCells, tech = records.ContrabandTech;
        records = Award(_ => { });
        check(records.UnlockedAchievements.Count(id => id == "full_license") == 1
            && records.Scrap == scrap && records.NeonCells == neon && records.ContrabandTech == tech,
            "full_license pays only once");

        Fresh("weapons");
        records = Award(d => d.CraftedWeapons = new Dictionary<string, int>
            { ["oil_slick"] = 2, ["emp_horn"] = 2, ["not_a_weapon"] = 2 });
        check(!Has(records, "chop_shop_regular"), "two distinct weapons plus an unknown do not award chop_shop_regular");
        records = Award(d => d.CraftedWeapons["side_flak"] = 1);
        check(Has(records, "chop_shop_regular"), "three distinct weapons award chop_shop_regular");

        Fresh("golden");
        records = Award(d => d.GoldenFaresDelivered = 2);
        check(!Has(records, "golden_touch"), "two golden fares do not award golden_touch");
        records = Award(d => d.GoldenFaresDelivered = 3);
        check(Has(records, "golden_touch"), "three golden fares award golden_touch");

        Fresh("mastery");
        records = Award(d => d.CabMasteryXp[2] = CabPerkRules.MasteryXpForLevel(5) - 1);
        check(CabPerkRules.ComputeMasteryLevel(records.CabMasteryXp[2]) == 4 && !Has(records, "cab_master"),
            "level 4 cab mastery does not award cab_master");
        records = Award(d => d.CabMasteryXp[2] = CabPerkRules.MasteryXpForLevel(5));
        check(Has(records, "cab_master"), "level 5 cab mastery awards cab_master");

        Fresh("fleet");
        records = Award(d => { d.HighestTotalCash = 8500; d.BestEndlessDistance = 3999; });
        check(!Has(records, "full_fleet"), "five unlocked cabs do not award full_fleet");
        records = Award(d => d.BestEndlessDistance = 4000);
        check(Has(records, "full_fleet"), "all six unlocked cabs award full_fleet");

        Fresh("null lists");
        records = Award(d =>
        {
            d.UnlockedPermits = null;
            d.CraftedWeapons = null;
            d.CabMasteryXp = null;
            d.UnlockedCosmetics = null;
            d.UnlockedAchievements = null;
        });
        check(records.UnlockedPermits != null && records.CraftedWeapons != null && records.CabMasteryXp != null
            && records.UnlockedCosmetics != null && records.UnlockedAchievements != null,
            "career detection tolerates null record lists");
    }
}
