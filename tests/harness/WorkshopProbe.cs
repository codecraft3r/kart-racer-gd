using Godot;
using System;
using System.Collections.Generic;

/// <summary>Isolated workshop checks on a real kart. The caller adds this probe to
/// the tree in offline mode; records stay in memory and no profile is read or written.</summary>
public partial class HarnessProbe
{
    public string[] CheckWorkshopEconomy()
    {
        var failures = new List<string>();
        void Check(bool ok, string label)
        {
            if (!ok) failures.Add(label);
        }

        foreach (var weapon in WeaponCatalog.Craftables)
        {
            for (int tier = 0; tier < 2; tier++)
            {
                int scrap = tier == 0 ? weapon.CraftScrap : weapon.UpgradeScrap;
                int neon = tier == 0 ? weapon.CraftNeon : weapon.UpgradeNeon;
                int tech = tier == 0 ? weapon.CraftTech : weapon.UpgradeTech;
                bool CanBuy(int s, int n, int t) => WeaponCatalog.CanCraftOrUpgrade(weapon.Id, tier, s, n, t);
                string label = $"{weapon.Id} tier {tier + 1}";
                Check(scrap >= 0 && neon >= 0 && tech >= 0 && (scrap > 0 || neon > 0 || tech > 0),
                    $"{label} requires a positive cost and never refunds currency");
                Check(CanBuy(scrap, neon, tech), $"{label} accepts exact payment");
                Check(!CanBuy(scrap - 1, neon, tech), $"{label} rejects insufficient scrap");
                Check(!CanBuy(scrap, neon - 1, tech), $"{label} rejects insufficient neon");
                Check(!CanBuy(scrap, neon, tech - 1), $"{label} rejects insufficient tech");
            }
            Check(!WeaponCatalog.CanCraftOrUpgrade(weapon.Id, 2, int.MaxValue, int.MaxValue, int.MaxValue),
                $"{weapon.Id} refuses purchases beyond Mk.II");
        }

        Check(ProgressionRules.ComputeCityRunXp(-1, -1, -1, -1, 3, 2, -1, -1) == 0
            && ProgressionRules.ComputeCityRunScrap(3, 2, -1, -1) == 0,
            "empty shift range and negative events cannot generate rewards");
        Check(ProgressionRules.ComputeEndlessRunXp(0, 0, int.MaxValue) == 80 * 8,
            "repeated near misses stop paying XP at 80");
        int threshold = 0;
        for (int rank = 1; rank <= 20; rank++)
        {
            threshold += ProgressionRules.XpForNextRank(rank);
            Check(ProgressionRules.ComputeRankFromTotalXp(threshold - 1) == rank
                && ProgressionRules.ComputeRankFromTotalXp(threshold) == rank + 1
                && ProgressionRules.XpIntoCurrentRank(threshold, out _) == 0,
                $"rank {rank + 1} unlocks exactly at its XP threshold");
        }
        return failures.ToArray();
    }

    public bool CheckGroundBlending()
    {
        Vector3 current = Vector3.Up;
        for (int i = 0; i < 4096; ++i)
        {
            float tilt = Mathf.Pow(10f, -16 - i % 13);
            current = Kart.BlendGroundNormal(current, new Vector3(tilt, 5f, -tilt), .23f);
            if (!current.IsNormalized() || current.Y < .9999f) return false;
        }
        Vector3 slope = new Vector3(.25f, 1f, .15f).Normalized();
        for (int i = 0; i < 75; ++i)
            current = Kart.BlendGroundNormal(current, slope * 3f, .23f);
        return current.IsEqualApprox(slope)
            && Kart.BlendGroundNormal(current, Vector3.Zero, .25f) == current
            && Kart.BlendGroundNormal(current, -current, .5f) == current;
    }

    // Both peers run this on their local kart after connecting. A loaded,
    // fully upgraded solo profile must leave the live race on stock handling.
    public bool CheckStockNetworkCab(Kart kart)
    {
        if (!GodotObject.IsInstanceValid(kart) || !kart.IsLocalPlayer || kart.IsAI) return false;
        var data = new RunRecordManager.RunRecordData { Scrap = 1000 };
        for (int track = 0; track < CabUpgradeRules.TrackCount; ++track)
            for (int level = 0; level < CabUpgradeRules.MaxLevel; ++level)
                if (!CabUpgradeRules.TryBuy(data, kart.VehicleOption, track)) return false;
        kart.ApplyLocalStyle(data);
        Kart.VehicleArchetype stock = kart.GetCurrentArchetype();
        return Mathf.IsEqualApprox(kart.Acceleration, stock.Acceleration)
            && Mathf.IsEqualApprox(kart.SteeringSpeed, stock.SteeringSpeed)
            && Mathf.IsEqualApprox(kart.DamageScale, 1f);
    }

    /// <summary>Proves bought Engine/Tires/Armor ranks change the actual cab's
    /// acceleration, steering and damage scale, that armor survives the hit which
    /// strips a stock bumper, and that switching cabs clears the stats. Returns failure
    /// labels only.</summary>
    public string[] CheckWorkshopPerformance()
    {
        var failures = new List<string>();
        void Check(bool ok, string label)
        {
            if (ok) GD.Print("PASS: " + label); else failures.Add(label);
        }

        Kart kart = null;
        try
        {
            PackedScene scene = GD.Load<PackedScene>("res://kart.tscn");
            Check(scene != null, "kart.tscn loads");
            if (scene == null) return failures.ToArray();

            kart = scene.Instantiate<Kart>();
            Check(kart != null, "kart.tscn instantiates as Kart");
            if (kart == null) return failures.ToArray();

            // Unowned, non-AI cab: no local input, no player, no peer.
            kart.IsAI = false;
            kart.IsLocalPlayer = false;
            kart.UseLocalInput = false;
            kart.OwnerPeerId = 0;
            AddChild(kart);
            kart.SetVehicleOption(0);

            const int cab = 0;
            var data = new RunRecordManager.RunRecordData { Scrap = 1000 };
            Kart.VehicleArchetype arch = kart.GetCurrentArchetype();
            for (int rank = 0; rank <= CabUpgradeRules.MaxLevel; rank++)
            {
                if (rank > 0)
                {
                    CabUpgradeRules.TryBuy(data, cab, CabUpgradeRules.Engine);
                    CabUpgradeRules.TryBuy(data, cab, CabUpgradeRules.Tires);
                    CabUpgradeRules.TryBuy(data, cab, CabUpgradeRules.Armor);
                }
                kart.ApplyLocalStyle(data);
                Check(Mathf.IsEqualApprox(kart.Acceleration, arch.Acceleration * (1f + .05f * rank)),
                    $"engine rank {rank} raises acceleration on the real cab");
                Check(Mathf.IsEqualApprox(kart.SteeringSpeed, arch.SteeringSpeed * (1f + .04f * rank)),
                    $"tires rank {rank} raises steering on the real cab");
                Check(Mathf.IsEqualApprox(kart.DamageScale, 1f - .06f * rank),
                    $"armor rank {rank} lowers damage scale on the real cab");
            }

            // 14 m/s strips the stock bumper. Rank 3 reduces the hit to 11.48 m/s.
            Vector3 contact = kart.ToGlobal(new Vector3(0f, 0.2f, 1.3f));
            kart.ApplyLocalStyle(new RunRecordManager.RunRecordData());
            kart.RestoreCab();
            kart.ApplyCabImpact(contact, 14f);
            Check((kart.GetMissingPanels() & (1 << 1)) != 0, "stock bumper detaches at 14 m/s");

            var armored = new RunRecordManager.RunRecordData { Scrap = 1000 };
            for (int i = 0; i < CabUpgradeRules.MaxLevel; i++)
                CabUpgradeRules.TryBuy(armored, cab, CabUpgradeRules.Armor);
            kart.ApplyLocalStyle(armored);
            kart.RestoreCab();
            kart.ApplyCabImpact(contact, 14f);
            Check((kart.GetMissingPanels() & (1 << 1)) == 0, "fully armored cab survives the same bumper hit");

            int next = (cab + 1) % Kart.VehicleCount;
            kart.SetVehicleOption(next);
            Kart.VehicleArchetype nextArch = kart.GetCurrentArchetype();
            Check(Mathf.IsEqualApprox(kart.Acceleration, nextArch.Acceleration)
                && Mathf.IsEqualApprox(kart.SteeringSpeed, nextArch.SteeringSpeed)
                && Mathf.IsEqualApprox(kart.DamageScale, 1f),
                "cab switch clears engine, tires and armor stats");

            // Roof cosmetic toppers (in-memory only): real kart, no profile writes.
            const int roofCab = 0;
            kart.SetVehicleOption(roofCab);
            var roofData = new RunRecordManager.RunRecordData();
            Vector3 roofContact = kart.ToGlobal(new Vector3(0f, 1.0f, 0f));
            foreach (CosmeticCatalog.CosmeticDef def in CosmeticCatalog.All)
            {
                if (def.Slot != CosmeticCatalog.CosmeticSlot.Topper || def.Id == "topper_none")
                    continue;
                if (!RunRecordManager.HasCosmetic(roofData, def.Id))
                    roofData.UnlockedCosmetics.Add(def.Id);
                Check(CabLoadout.Equip(roofData, roofCab, CosmeticCatalog.CosmeticSlot.Topper, def.Id), $"equip {def.Id}");
                kart.ApplyLocalStyle(roofData);
                kart.RestoreCab();

                var topper = kart.GetNodeOrNull<MeshInstance3D>("VisualContainer/CabTopper");
                Check(topper != null, $"{def.Id} topper is a single MeshInstance3D");
                Check(topper?.Mesh != null && topper.Mesh.GetSurfaceCount() == 1, $"{def.Id} topper has one shared surface");
                Mesh roofMesh = topper?.Mesh;

                kart.ApplyCabImpact(roofContact, 30f);
                Check(topper != null && !topper.Visible, $"{def.Id} topper hides on centered roof impact");

                CabDebris debris = kart.GetNodeOrNull<CabDebris>("CabDebris");
                Check(debris != null, $"{def.Id} cab debris node exists");
                bool foundDebris = false;
                if (debris != null && roofMesh != null)
                {
                    foreach (Node child in debris.GetChildren())
                    {
                        if (child is MeshInstance3D mi && mi.Visible && mi.Mesh == roofMesh)
                        { foundDebris = true; break; }
                    }
                }
                Check(foundDebris, $"{def.Id} launches same rooftop mesh as visible pooled debris");

                kart.RestoreCab();
                bool debrisCleared = true;
                if (debris != null)
                {
                    foreach (Node child in debris.GetChildren())
                    {
                        if (child is MeshInstance3D mi && mi.Visible) { debrisCleared = false; break; }
                    }
                }
                Check(debrisCleared, $"{def.Id} RestoreCab clears roof debris");
                Check(topper != null && GodotObject.IsInstanceValid(topper) && topper.Visible, $"{def.Id} RestoreCab shows topper");
            }

            Check(CabLoadout.Equip(roofData, roofCab, CosmeticCatalog.CosmeticSlot.Topper, "topper_none"), "equip topper_none");
            kart.ApplyLocalStyle(roofData);
            kart.RestoreCab();
            Check(kart.GetNodeOrNull<Node3D>("VisualContainer/CabTopper") == null, "topper_none has no roof accessory");
            // 15.5 m/s tears off a sign, but leaves the windscreen intact.
            kart.ApplyCabImpact(roofContact, 15.5f);
            Check(kart.GetMissingPanels() == 0, "a deleted roof sign cannot become a missing panel");
            {
                CabDebris debris = kart.GetNodeOrNull<CabDebris>("CabDebris");
                bool anyVisible = false;
                if (debris != null)
                {
                    foreach (Node child in debris.GetChildren())
                    {
                        if (child is MeshInstance3D mi && mi.Visible) { anyVisible = true; break; }
                    }
                }
                Check(!anyVisible, "topper_none roof impact creates no false sign debris");
            }
        }
        catch (Exception ex)
        {
            failures.Add(ex.ToString());
        }
        finally
        {
            kart?.QueueFree();
        }
        return failures.ToArray();
    }
}
