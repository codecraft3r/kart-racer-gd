using System;

/// <summary>Three UTC-day contracts shared by city shifts and highway runs.</summary>
public static class DailyContracts
{
    // Small clearly labeled set bonus: paid once when the full daily set is completed.
    public const int SetBonusScrap = 25;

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
    // Returns true only when the full set just became paid (set bonus moment).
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
            data.DailyContractClaimed = new bool[indices.Length];
            data.DailyContractRewardClaimed = false;
        }

        int[] progress = data.DailyContractProgress;
        if (progress?.Length != indices.Length)
        {
            Array.Resize(ref progress, indices.Length);
            data.DailyContractProgress = progress;
        }
        bool[] claimed = data.DailyContractClaimed;
        if (claimed?.Length != indices.Length)
        {
            Array.Resize(ref claimed, indices.Length);
            data.DailyContractClaimed = claimed;
        }

        // Migration safety: older records used only the whole-set flag. Mark completed jobs as
        // claimed so they are never paid twice; leave incomplete jobs claimable.
        if (data.DailyContractRewardClaimed)
        {
            for (int i = 0; i < indices.Length; i++)
            {
                int target = AchievementCatalog.DailyTemplates[indices[i]].Target;
                if (progress[i] >= target)
                    claimed[i] = true;
            }
        }

        bool paidAny = false;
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

            if (progress[i] >= job.Target && !claimed[i])
            {
                PayJob(data, seed, job);
                claimed[i] = true;
                paidAny = true;
            }
            complete &= claimed[i] && progress[i] >= job.Target;
        }

        bool setJustPaid = false;
        if (complete && !data.DailyContractRewardClaimed)
        {
            data.DailyContractRewardClaimed = true;
            data.Scrap += SetBonusScrap;
            paidAny = true;
            setJustPaid = true;
        }
        else if (complete)
        {
            data.DailyContractRewardClaimed = true;
        }

        if (paidAny)
            data.DispatchRank = ProgressionRules.ComputeRankFromTotalXp(data.DispatchXp);

        return setJustPaid;
    }

    private static void PayJob(RunRecordManager.RunRecordData data, int seed, AchievementCatalog.DailyTemplate job)
    {
        data.DispatchXp += job.XpReward;
        data.Scrap += job.ScrapReward;
        data.NeonCells += job.NeonReward;
        data.ContrabandTech += job.TechReward;
        if (job.GrantsDropRoll)
            RunRecordManager.ApplyCosmeticDrop(data, seed);
    }
}
