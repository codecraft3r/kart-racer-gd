using Godot;
using System;
using System.Collections.Generic;

/// <summary>Isolated, in-memory checks for cab cosmetic loadout selection and equipping.</summary>
public partial class CabLoadoutProbe : RefCounted
{
    public string[] CheckCabLoadout()
    {
        var failures = new List<string>();
        void Check(bool ok, string label)
        {
            if (ok) GD.Print("PASS: " + label);
            else failures.Add(label);
        }

        try
        {
            // Every slot round-trips its starter, then resets to the factory fallback.
            string StarterFor(CosmeticCatalog.CosmeticSlot slot)
            {
                foreach (string candidate in CosmeticCatalog.StarterIds)
                {
                    CosmeticCatalog.CosmeticDef? found = CosmeticCatalog.Find(candidate);
                    if (found != null && found.Value.Slot == slot)
                        return candidate;
                }
                return string.Empty;
            }

            foreach (CosmeticCatalog.CosmeticSlot slot in Enum.GetValues(typeof(CosmeticCatalog.CosmeticSlot)))
            {
                var data = new RunRecordManager.RunRecordData();
                string starter = StarterFor(slot);
                Check(!string.IsNullOrEmpty(starter), $"starter exists for {slot}");
                Check(CabLoadout.Equip(data, 0, slot, starter), $"starter equips for {slot}");
                Check(CabLoadout.Selected(data, 0, slot) == starter, $"starter round-trips for {slot}");
                Check(CabLoadout.Equip(data, 0, slot, ""), $"reset succeeds for {slot}");
                Check(CabLoadout.Selected(data, 0, slot) == "", $"reset falls back for {slot}");
            }

            // Per-cab separation, while badges remain global.
            var cross = new RunRecordManager.RunRecordData();
            Check(CabLoadout.Equip(cross, 0, CosmeticCatalog.CosmeticSlot.Paint, "taxi_yellow"), "cab 0 paint equips");
            Check(CabLoadout.Equip(cross, 1, CosmeticCatalog.CosmeticSlot.Paint, "midnight_blue"), "cab 1 paint equips");
            Check(CabLoadout.Selected(cross, 0, CosmeticCatalog.CosmeticSlot.Paint) == "taxi_yellow", "cab 0 keeps its paint");
            Check(CabLoadout.Selected(cross, 1, CosmeticCatalog.CosmeticSlot.Paint) == "midnight_blue", "cab 1 keeps its paint");
            Check(CabLoadout.Selected(cross, 2, CosmeticCatalog.CosmeticSlot.Paint) == "", "unset cab has no paint");
            cross.UnlockedCosmetics.Add("badge_white_glove");
            Check(CabLoadout.Equip(cross, 5, CosmeticCatalog.CosmeticSlot.Badge, "badge_white_glove"), "badge equips from any cab");
            Check(CabLoadout.Selected(cross, 0, CosmeticCatalog.CosmeticSlot.Badge) == "badge_white_glove"
                && CabLoadout.Selected(cross, 4, CosmeticCatalog.CosmeticSlot.Badge) == "badge_white_glove", "badge is global");
            Check(!cross.EquippedCosmeticsByCab.ContainsKey("5"), "badge is not stored per cab");

            // A valid appearance stores the canonical id under the existing lowercase schema.
            var valid = new RunRecordManager.RunRecordData();
            valid.UnlockedCosmetics.Add("gold_foil");
            Check(CabLoadout.Equip(valid, 2, CosmeticCatalog.CosmeticSlot.Paint, " gold_foil "), "owned cosmetic equips");
            Check(CabLoadout.Selected(valid, 2, CosmeticCatalog.CosmeticSlot.Paint) == "gold_foil", "equipped cosmetic is selected");
            Check(valid.EquippedCosmeticsByCab["2"]["paint"] == "gold_foil", "schema stores lowercase slot under cab");
            Check(CabLoadout.Equip(valid, 2, CosmeticCatalog.CosmeticSlot.DriftTrail, "sparks"), "drift trail equips");
            Check(valid.EquippedCosmeticsByCab["2"].ContainsKey("drifttrail"), "drift trail uses the legacy lowercase key");

            // Locks and invalid arguments are refused without mutation.
            var locked = new RunRecordManager.RunRecordData();
            Check(!CabLoadout.Equip(locked, 0, CosmeticCatalog.CosmeticSlot.Paint, "gold_foil"), "unowned cosmetic is locked");
            Check(!CabLoadout.Equip(locked, 0, CosmeticCatalog.CosmeticSlot.Paint, "cyan"), "wrong-slot cosmetic is refused");
            Check(!CabLoadout.Equip(locked, 0, CosmeticCatalog.CosmeticSlot.Paint, "not_a_cosmetic"), "unknown cosmetic is refused");
            Check(!CabLoadout.Equip(locked, -1, CosmeticCatalog.CosmeticSlot.Paint, "taxi_yellow"), "negative cab is refused");
            Check(!CabLoadout.Equip(locked, CabPerkRules.VehicleCount, CosmeticCatalog.CosmeticSlot.Paint, "taxi_yellow"), "high cab is refused");
            Check(!CabLoadout.Equip(locked, 0, (CosmeticCatalog.CosmeticSlot)99, "taxi_yellow"), "invalid slot is refused");
            Check(!CabLoadout.Equip(null, 0, CosmeticCatalog.CosmeticSlot.Paint, "taxi_yellow"), "null record is refused");
            Check(locked.EquippedCosmeticsByCab.Count == 0, "failed equips do not mutate");
            Check(CabLoadout.Selected(null, 0, CosmeticCatalog.CosmeticSlot.Paint) == "", "null record selects nothing");

            // Corruption falls back instead of throwing, and equipping can rebuild a null map.
            var corrupt = new RunRecordManager.RunRecordData
            {
                EquippedCosmeticsByCab = new Dictionary<string, Dictionary<string, string>>
                {
                    ["0"] = new Dictionary<string, string>
                    {
                        ["paint"] = "not_a_cosmetic",
                        ["topper"] = "cyan",
                        ["underglow"] = "magenta",
                        ["drifttrail"] = ""
                    },
                    ["1"] = null,
                    ["garbage"] = new Dictionary<string, string> { ["paint"] = "taxi_yellow" }
                },
                EquippedBadgeId = "cyan"
            };
            Check(CabLoadout.Selected(corrupt, 0, CosmeticCatalog.CosmeticSlot.Paint) == "", "unknown stored id falls back");
            Check(CabLoadout.Selected(corrupt, 0, CosmeticCatalog.CosmeticSlot.Topper) == "", "mismatched stored slot falls back");
            Check(CabLoadout.Selected(corrupt, 0, CosmeticCatalog.CosmeticSlot.Underglow) == "", "unowned stored id falls back");
            Check(CabLoadout.Selected(corrupt, 0, CosmeticCatalog.CosmeticSlot.DriftTrail) == "", "empty stored id falls back");
            Check(CabLoadout.Selected(corrupt, 1, CosmeticCatalog.CosmeticSlot.Paint) == "", "null cab map falls back");
            Check(CabLoadout.Selected(corrupt, 2, CosmeticCatalog.CosmeticSlot.Paint) == "", "missing cab map falls back");
            Check(CabLoadout.Selected(corrupt, 0, CosmeticCatalog.CosmeticSlot.Badge) == "", "mismatched badge falls back");
            corrupt.EquippedCosmeticsByCab = null;
            corrupt.UnlockedCosmetics = null;
            Check(CabLoadout.Selected(corrupt, 0, CosmeticCatalog.CosmeticSlot.Paint) == "", "null maps fall back");
            Check(CabLoadout.Equip(corrupt, 3, CosmeticCatalog.CosmeticSlot.Paint, "taxi_yellow"), "starter stays owned without unlock list");
            Check(CabLoadout.Selected(corrupt, 3, CosmeticCatalog.CosmeticSlot.Paint) == "taxi_yellow", "equip rebuilds a null map");
        }
        catch (Exception ex)
        {
            failures.Add(ex.ToString());
        }
        return failures.ToArray();
    }
}
