using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

public partial class DailyContractProbe : RefCounted
{
    private static readonly JsonSerializerOptions Json = new();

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

            var data = new RunRecordManager.RunRecordData { DailyContractProgress = null, DailyContractClaimed = null };
            bool setPaid = DailyContracts.Apply(data, seed, -1, -1, -1, -1, -1, -1);
            Check(!setPaid && data.DailyContractProgress.All(n => n == 0) && data.DailyContractClaimed.All(c => !c),
                $"negative increments ignored on {seed}");

            // Partial progress: no job should complete from two tiny increments except impossible targets.
            setPaid = DailyContracts.Apply(data, seed, 1, 1, 1, 1, 1, 1);
            Check(!setPaid, $"no set payout after first small increment on {seed}");
            setPaid = DailyContracts.Apply(data, seed, 1, 1, 1, 1, 1, 1);
            Check(!setPaid, $"no set payout after second small increment on {seed}");
            int shiftSlot = Array.FindIndex(jobs, j => j.Id == "daily_shift_2");
            for (int i = 0; i < choices.Length; i++)
            {
                int expected = i == shiftSlot ? 0 : Math.Min(2, jobs[i].Target);
                Check(data.DailyContractProgress[i] == expected, $"two increments for {jobs[i].Id} on {seed}");
            }

            // Per-job payout: complete one non-shift job only, verify only that job paid and claimed.
            var single = new RunRecordManager.RunRecordData();
            int singleSlot = shiftSlot == 0 ? 1 : 0;
            var singleJob = jobs[singleSlot];
            bool singleSetPaid = ApplyForJob(single, seed, singleJob, singleJob.Target);
            Check(!singleSetPaid, $"single-job completion does not pay set bonus on {seed}/{singleJob.Id}");
            Check(single.DailyContractClaimed[singleSlot] && single.DailyContractProgress[singleSlot] == singleJob.Target,
                $"single job claimed individually on {seed}/{singleJob.Id}");
            Check(single.DispatchXp == singleJob.XpReward && single.Scrap == singleJob.ScrapReward
                && single.NeonCells == singleJob.NeonReward && single.ContrabandTech == singleJob.TechReward
                && single.CosmeticRollNonce == (singleJob.GrantsDropRoll ? 1 : 0),
                $"single job paid exact rewards on {seed}/{singleJob.Id}");
            for (int i = 0; i < jobs.Length; i++)
            {
                if (i == singleSlot) continue;
                Check(!single.DailyContractClaimed[i], $"other jobs remain unclaimed on {seed}/{jobs[i].Id}");
            }
            var singleBank = Snapshot(single);
            // Reload simulation: re-apply same completion; claimed job must not pay again.
            var reloaded = Clone(single);
            bool reloadPaid = ApplyForJob(reloaded, seed, singleJob, singleJob.Target);
            Check(!reloadPaid && Snapshot(reloaded).Equals(singleBank), $"claimed job not double-paid across reload on {seed}/{singleJob.Id}");

            // Finish the rest of the set, one job at a time. Shift-1 should never satisfy shift-2.
            var staged = Clone(single);
            bool setPaidNow = false;
            for (int i = 0; i < jobs.Length; i++)
            {
                if (staged.DailyContractClaimed[i]) continue;
                if (jobs[i].Id == "daily_shift_2")
                {
                    bool bad = DailyContracts.Apply(staged, seed, clearedShift: 1);
                    Check(!bad && !staged.DailyContractClaimed[i], $"shift one never substitutes for shift two on {seed}");
                    setPaidNow = DailyContracts.Apply(staged, seed, clearedShift: 2);
                }
                else
                {
                    setPaidNow = ApplyForJob(staged, seed, jobs[i], jobs[i].Target);
                }
            }
            bool expectedSetPayOnLast = true; // completing the final unclaimed job completes the set
            Check(setPaidNow == expectedSetPayOnLast, $"set pays when final job completes on {seed}");
            Check(staged.DailyContractRewardClaimed && staged.DailyContractProgress.SequenceEqual(jobs.Select(j => j.Target))
                && staged.DailyContractClaimed.All(c => c), $"all jobs claimed and clamped on {seed}");

            int expectedXp = jobs.Sum(j => j.XpReward);
            int expectedScrap = jobs.Sum(j => j.ScrapReward) + DailyContracts.SetBonusScrap;
            int expectedNeon = jobs.Sum(j => j.NeonReward);
            int expectedTech = jobs.Sum(j => j.TechReward);
            int expectedRolls = jobs.Count(j => j.GrantsDropRoll);
            // A daily roll can itself give resources instead of a cosmetic.
            var rolls = new RunRecordManager.RunRecordData();
            for (int i = 0; i < expectedRolls; i++) RunRecordManager.ApplyCosmeticDrop(rolls, seed);
            expectedScrap += rolls.Scrap;
            expectedNeon += rolls.NeonCells;
            expectedXp += rolls.DispatchXp;
            Check(staged.DispatchXp == expectedXp && staged.Scrap == expectedScrap
                && staged.NeonCells == expectedNeon && staged.ContrabandTech == expectedTech
                && staged.CosmeticRollNonce == expectedRolls,
                $"per-job rewards + one-time set bonus paid exactly once on {seed}");

            var bank = Snapshot(staged);
            Check(!DailyContracts.Apply(staged, seed, 10, 10, 10, 5000, 99, 3)
                && Snapshot(staged).Equals(bank), $"no repeated award after full claim on {seed}");

            // Reload after full completion: must not re-pay.
            var reloadedFull = Clone(staged);
            Check(!DailyContracts.Apply(reloadedFull, seed, 10, 10, 10, 5000, 99, 3)
                && Snapshot(reloadedFull).Equals(bank), $"no repeated award across reload after full claim on {seed}");

            // Migration: old save had whole-set flag but no per-job claimed flags.
            var migrated = new RunRecordManager.RunRecordData
            {
                DailyContractSeed = seed,
                DailyContractProgress = jobs.Select(j => j.Target).ToArray(),
                DailyContractClaimed = new bool[jobs.Length], // missing/old default
                DailyContractRewardClaimed = true,
                DispatchXp = 777,
                Scrap = 333,
                NeonCells = 44,
                ContrabandTech = 55,
                CosmeticRollNonce = 2
            };
            var migratedBank = Snapshot(migrated);
            bool migratedPaid = DailyContracts.Apply(migrated, seed, 10, 10, 10, 5000, 99, 3);
            Check(!migratedPaid && Snapshot(migrated).Equals(migratedBank) && migrated.DailyContractClaimed.All(c => c),
                $"old already-claimed set migrates without repeat payouts on {seed}");

            int tomorrow = day == 31 ? 20270101 : seed + 1;
            Check(!DailyContracts.Apply(staged, tomorrow) && !staged.DailyContractRewardClaimed
                && staged.DailyContractSeed == tomorrow && staged.DailyContractProgress.All(n => n == 0)
                && staged.DailyContractClaimed.All(c => !c)
                && Snapshot(staged).Equals(bank),
                $"next day resets progress/claims but keeps rewards on {tomorrow}");
        }
        Check(seen.Count == AchievementCatalog.DailyTemplates.Length, "every contract was exercised");

        // Explicit partial-set migration: old flag set but only some jobs complete -> complete ones stay claimed, incomplete remain claimable.
        {
            int seed = 20261201;
            var jobs = DailyContracts.Selection(seed).Select(i => AchievementCatalog.DailyTemplates[i]).ToArray();
            int completeSlot = Array.FindIndex(jobs, j => j.Id != "daily_shift_2");
            if (completeSlot < 0) completeSlot = 0;
            int incompleteSlot = completeSlot == 0 ? 1 : 0;
            var old = new RunRecordManager.RunRecordData
            {
                DailyContractSeed = seed,
                DailyContractProgress = new int[jobs.Length],
                DailyContractClaimed = new bool[jobs.Length],
                DailyContractRewardClaimed = true, // legacy whole-set flag
                DispatchXp = 10,
                Scrap = 20
            };
            old.DailyContractProgress[completeSlot] = jobs[completeSlot].Target; // complete before migration
            old.DailyContractProgress[incompleteSlot] = 0; // incomplete
            var before = Snapshot(old);
            bool paid = ApplyForJob(old, seed, jobs[completeSlot], jobs[completeSlot].Target);
            Check(!paid && old.DailyContractClaimed[completeSlot] && Snapshot(old).Equals(before),
                "migration keeps completed claimed job from repaying");
            bool paidIncomplete = ApplyForJob(old, seed, jobs[incompleteSlot], jobs[incompleteSlot].Target);
            Check(old.DailyContractClaimed[incompleteSlot] && old.DispatchXp == before.Xp + jobs[incompleteSlot].XpReward
                && old.Scrap == before.Scrap + jobs[incompleteSlot].ScrapReward,
                "migration allows incomplete job to claim after upgrade");
        }

        return failures.ToArray();
    }

    private static bool ApplyForJob(RunRecordManager.RunRecordData data, int seed, AchievementCatalog.DailyTemplate job, int amount)
    {
        int fares = 0, outer = 0, wrecks = 0, road = 0, near = 0, shift = 0;
        switch (job.Id)
        {
            case "daily_fares_6": fares = amount; break;
            case "daily_outer_2": outer = amount; break;
            case "daily_wrecks_4": wrecks = amount; break;
            case "daily_road_2500": road = amount; break;
            case "daily_nearmiss_15": near = amount; break;
            case "daily_shift_2": shift = 2; break;
        }
        return DailyContracts.Apply(data, seed, fares, outer, wrecks, road, near, shift);
    }

    private static RunRecordManager.RunRecordData Clone(RunRecordManager.RunRecordData data)
    {
        return JsonSerializer.Deserialize<RunRecordManager.RunRecordData>(JsonSerializer.Serialize(data, Json), Json);
    }

    private static (int Xp, int Scrap, int Neon, int Tech, int Rolls) Snapshot(RunRecordManager.RunRecordData data)
        => (data.DispatchXp, data.Scrap, data.NeonCells, data.ContrabandTech, data.CosmeticRollNonce);
}
