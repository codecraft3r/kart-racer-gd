using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class DailyContractProbe : RefCounted
{
    public string[] CheckDailyContracts()
    {
        var failures = new List<string>();
        void Check(bool ok, string label)
        {
            if (ok) GD.Print("PASS: " + label);
            else failures.Add(label);
        }

        // Use real calendar dates to exercise the entire catalog, including sets
        // with and without the shift milestone and its bonus drop.
        var seen = new HashSet<string>();
        for (int day = 1; day <= 31; day++)
        {
            int seed = 20261200 + day;
            var choices = DailyContracts.Selection(seed);
            var jobs = choices.Select(i => AchievementCatalog.DailyTemplates[i]).ToArray();
            Check(choices.Length == 3 && choices.Distinct().Count() == 3
                && choices.SequenceEqual(DailyContracts.Selection(seed)), $"three stable contracts on {seed}");
            foreach (var job in jobs) seen.Add(job.Id);

            var data = new RunRecordManager.RunRecordData { DailyContractProgress = null };
            bool paid = DailyContracts.Apply(data, seed, -1, -1, -1, -1, -1, -1);
            Check(!paid && data.DailyContractProgress.All(n => n == 0), $"negative increments ignored on {seed}");
            DailyContracts.Apply(data, seed, 1, 1, 1, 1, 1, 1);
            DailyContracts.Apply(data, seed, 1, 1, 1, 1, 1, 1);
            int shiftSlot = Array.FindIndex(jobs, j => j.Id == "daily_shift_2");
            for (int i = 0; i < choices.Length; i++)
            {
                int expected = i == shiftSlot ? 0 : Math.Min(2, jobs[i].Target);
                Check(data.DailyContractProgress[i] == expected, $"two increments for {jobs[i].Id} on {seed}");
            }

            paid = DailyContracts.Apply(data, seed, 99, 99, 99, 9999, 99, 1);
            Check(paid == (shiftSlot == -1), $"shift one never substitutes for shift two on {seed}");
            if (!paid)
                paid = DailyContracts.Apply(data, seed, clearedShift: 2);
            Check(paid && data.DailyContractRewardClaimed
                && data.DailyContractProgress.SequenceEqual(jobs.Select(j => j.Target)), $"clamped completion on {seed}");
            Check(data.DispatchXp >= jobs.Sum(j => j.XpReward) && data.Scrap >= jobs.Sum(j => j.ScrapReward)
                && data.NeonCells >= jobs.Sum(j => j.NeonReward) && data.ContrabandTech >= jobs.Sum(j => j.TechReward)
                && data.CosmeticRollNonce == jobs.Count(j => j.GrantsDropRoll), $"rewards paid on {seed}");
            var bank = (data.DispatchXp, data.Scrap, data.NeonCells, data.ContrabandTech, data.CosmeticRollNonce);
            Check(!DailyContracts.Apply(data, seed, 10, 10, 10, 5000, 99, 3)
                && bank == (data.DispatchXp, data.Scrap, data.NeonCells, data.ContrabandTech, data.CosmeticRollNonce),
                $"no repeated award on {seed}");
            int tomorrow = day == 31 ? 20270101 : seed + 1;
            Check(!DailyContracts.Apply(data, tomorrow) && !data.DailyContractRewardClaimed
                && data.DailyContractSeed == tomorrow && data.DailyContractProgress.All(n => n == 0)
                && bank == (data.DispatchXp, data.Scrap, data.NeonCells, data.ContrabandTech, data.CosmeticRollNonce),
                $"next day resets progress but keeps rewards on {tomorrow}");
        }
        Check(seen.Count == AchievementCatalog.DailyTemplates.Length, "every contract was exercised");
        return failures.ToArray();
    }
}
