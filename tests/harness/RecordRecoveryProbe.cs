using Godot;
using System;
using System.Collections.Generic;
using System.IO;

/// <summary>Exercises production save calls exclusively in a fresh harness profile.</summary>
public partial class RecordRecoveryProbe : RefCounted
{
    public string[] CheckRecovery()
    {
        var failures = new List<string>();
        void Check(bool ok, string label)
        {
            if (ok) GD.Print("PASS: " + label);
            else failures.Add(label);
        }

        try
        {
            HarnessProfile.Configure($"res://artifacts/harness/recovery-{Guid.NewGuid():N}");
            string file = Path.Combine(HarnessProfile.DirectoryPath, "pain_taxi_records.json");
            string backup = file + ".bak";
            Check(RunRecordManager.Load().HighestTotalCash == 0, "empty profile starts with no records");
            File.WriteAllText(file, "{\"HighestTotalCash\":1250,\"CabMasteryXp\":[25]}");
            var old = RunRecordManager.Load();
            Check(old.HighestTotalCash == 1250 && old.CabMasteryXp.Length == CabPerkRules.VehicleCount
                && old.CabMasteryXp[0] == 25, "legacy record loads without losing cash or mastery");
            old.HighestTotalCash = 2600;
            RunRecordManager.Save(old);
            Check(RunRecordManager.Load().HighestTotalCash == 2600 && File.Exists(backup),
                "save replaces the primary and rotates the previous record");
            File.WriteAllText(file, "{\"HighestTotalCash\":");
            var recovered = RunRecordManager.Load();
            Check(recovered.HighestTotalCash == 1250, "truncated primary recovers the last good record");
            recovered.HighestTotalCash = 3100;
            RunRecordManager.Save(recovered);
            Check(RunRecordManager.Load().HighestTotalCash == 3100, "a recovered profile can save again");
            File.WriteAllText(file, "null");
            Check(RunRecordManager.Load().HighestTotalCash == 1250, "a damaged primary never replaces the backup");
            File.Delete(file);
            Check(RunRecordManager.Load().HighestTotalCash == 1250, "a missing primary recovers from backup");
            old.CabUpgrades[0] = 2;
            old.Scrap = 165;
            RunRecordManager.Save(old);
            RunRecordManager.Save(old);
            File.WriteAllText(file, "{ \n }");
            var garage = RunRecordManager.Load();
            Check(garage.Scrap == 165 && garage.CabUpgrades[0] == 2, "empty JSON restores the garage and currency");
            File.WriteAllText(file, "{\"SchemaVersion\":7,\"Scrap\":-7,\"CabUpgrades\":[1,9,-1],\"DailyCityBestBySeed\":null,\"EquippedCosmeticsByCab\":null}");
            var damaged = RunRecordManager.Load();
            Check(damaged.Scrap == 0 && damaged.CabUpgrades[0] == 1 && damaged.CabUpgrades[1] == 3
                && damaged.CabUpgrades[2] == 0, "current save normalizes ranks and currency without dropping valid upgrades");
            Check(damaged.DailyCityBestBySeed != null && damaged.EquippedCosmeticsByCab != null,
                "missing maps in a current save are initialized");
            string blocked = file + "." + System.Environment.ProcessId + ".tmp";
            Directory.CreateDirectory(blocked);
            Check(!RunRecordManager.AwardProgression(12, 7, 0, 0, out var result)
                && result.Equals(default(ProgressionRules.RunProgressionSummary)), "failed reward is not announced");
            Check(RunRecordManager.HasPendingReward, "unsaved progress is retained");
            var rejected = RunRecordManager.Load();
            rejected.Scrap = 999;
            Check(!RunRecordManager.TrySave(rejected), "unsaved shop change rejected");
            Directory.Delete(blocked);
            RunRecordManager.RetryPendingReward();
            RunRecordManager.RetryPendingReward();
            Check(!RunRecordManager.HasPendingReward && RunRecordManager.Load().Scrap == 7,
                "retry persists the original reward exactly once without rejected changes");
            Check(Directory.GetFiles(HarnessProfile.DirectoryPath, "*.tmp").Length == 0, "no save scratch files remain");
        }
        catch (Exception ex)
        {
            failures.Add(ex.ToString());
        }
        return failures.ToArray();
    }
}
