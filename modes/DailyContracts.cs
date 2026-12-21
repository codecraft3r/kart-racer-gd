using System;

/// <summary>Three UTC-day contracts shared by city shifts and highway runs.</summary>
public static class DailyContracts
{
    public static int Today
    {
        get
        {
            var date = DateTime.UtcNow;
            return date.Year * 10000 + date.Month * 100 + date.Day;
        }
    }

    public static int[] Selection(int seed) => AchievementCatalog.PickDailyContractIndices(seed);

    // Deltas come from the same banking points as Dispatch XP. A cleared shift is
    // a milestone, not a delta. Replaying shift one cannot clear the shift-two task.
    public static bool Apply(RunRecordManager.RunRecordData data, int seed,
        int fares = 0, int outerFares = 0, int wrecks = 0, int roadMeters = 0,
        int nearMisses = 0, int clearedShift = 0)
    {
        if (data == null) return false;
        int[] indices = Selection(seed);
        if (data.DailyContractSeed != seed)
        {
            data.DailyContractSeed = seed;
            data.DailyContractProgress = new int[indices.Length];
            data.DailyContractRewardClaimed = false;
        }

        int[] progress = data.DailyContractProgress;
        if (progress?.Length != indices.Length)
        {
            Array.Resize(ref progress, indices.Length);
            data.DailyContractProgress = progress;
        }

        bool complete = true;
        for (int i = 0; i < indices.Length; i++)
        {
            var job = AchievementCatalog.DailyTemplates[indices[i]];
            int delta = job.Id switch
            {
                "daily_fares_6" => fares,
                "daily_outer_2" => outerFares,
                "daily_wrecks_4" => wrecks,
                "daily_road_2500" => roadMeters,
                "daily_nearmiss_15" => nearMisses,
                "daily_shift_2" => clearedShift >= 2 ? 1 : 0,
                _ => 0
            };
            int prior = Math.Clamp(progress[i], 0, job.Target);
            progress[i] = prior + Math.Clamp(delta, 0, job.Target - prior);
            complete &= progress[i] >= job.Target;
        }

        if (!complete || data.DailyContractRewardClaimed) return false;
        data.DailyContractRewardClaimed = true;
        foreach (int index in indices)
        {
            var job = AchievementCatalog.DailyTemplates[index];
            data.DispatchXp += job.XpReward;
            data.Scrap += job.ScrapReward;
            data.NeonCells += job.NeonReward;
            data.ContrabandTech += job.TechReward;
            if (job.GrantsDropRoll)
                RunRecordManager.ApplyCosmeticDrop(data, seed);
        }
        data.DispatchRank = ProgressionRules.ComputeRankFromTotalXp(data.DispatchXp);
        return true;
    }
}
