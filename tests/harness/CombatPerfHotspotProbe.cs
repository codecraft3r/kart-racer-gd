using Godot;
using System.Collections.Generic;

/// <summary>Checks that combat hotspots are counted only while PerfProbe is enabled.</summary>
public partial class CombatPerfHotspotProbe : RefCounted
{
    public string[] CheckCombatPerfHotspots()
    {
        var failures = new List<string>();
        void Check(bool ok, string label)
        {
            if (ok) GD.Print("PASS: " + label);
            else { GD.Print("FAIL: " + label); failures.Add(label); }
        }

        PerfProbe.Enabled = true;
        PerfProbe.Reset();
        var damage = new DamageService();
        damage.Initialize();
        var ignored = new HitInfo { Damage = 1, Type = DamageType.Ballistic, ImpactPoint = Vector3.Zero, ShotId = 1, SelfDamageScale = 1f };
        for (int i = 0; i < 20; i++)
            damage.ApplyHit(null, in ignored);

        var blast = new BlastResolver { DamageService = damage };
        blast.Initialize();
        for (int i = 0; i < 5; i++)
            blast.Explode(null, Vector3.Zero, null, default, damage);

        ResolvedWeaponStats stats = WeaponRules.Resolve(WeaponCatalog.RattleMg, 1);
        var targets = new AimTarget[AimSolver.MaxCandidates];
        var query = new AimQuery(Vector3.Zero, Vector3.Forward, Vector3.Up, AimInputMode.Mouse, false, targets, 0);
        var solver = new AimSolver();
        for (int i = 0; i < 12; i++)
            solver.Solve(stats, in query, 0f, false);

        IReadOnlyList<PerfProbeSnapshot> rows = PerfProbe.Capture();
        PerfProbeSnapshot damageRow = rows[(int)PerfHotspot.DamageApply];
        PerfProbeSnapshot blastRow = rows[(int)PerfHotspot.BlastResolve];
        PerfProbeSnapshot aimRow = rows[(int)PerfHotspot.AimSolve];
        Check(damageRow.Calls == 20 && damageRow.TotalMilliseconds >= 0.0 && damageRow.MaxMilliseconds >= 0.0,
            "DamageApply hotspot records 20 measured calls");
        Check(blastRow.Calls == 5 && blastRow.AllocatedBytes >= 0,
            "BlastResolve hotspot records 5 measured calls");
        Check(aimRow.Calls == 12 && aimRow.AllocatedBytes >= 0,
            "AimSolve hotspot records 12 measured calls");

        var harness = new HarnessProbe();
        Godot.Collections.Array<Godot.Collections.Dictionary> exported = harness.CapturePerfHotspots();
        bool foundDamage = false;
        for (int i = 0; i < exported.Count; i++)
        {
            Godot.Collections.Dictionary row = exported[i];
            if (row.TryGetValue("hotspot", out Variant name) && name.AsString() == nameof(PerfHotspot.DamageApply))
            {
                foundDamage = row.TryGetValue("calls", out Variant calls) && calls.AsInt32() == 20
                    && row.ContainsKey("avg_ms") && row.ContainsKey("max_ms");
            }
        }
        Check(foundDamage, "HarnessProbe exports combat hotspots for GDScript summaries");

        PerfProbe.Enabled = false;
        PerfProbe.Reset();
        damage.ApplyHit(null, in ignored);
        Check(PerfProbe.Capture()[(int)PerfHotspot.DamageApply].Calls == 0,
            "hotspot counters stay idle when PerfProbe is disabled");

        harness.Free();
        solver.Free();
        blast.Free();
        damage.Free();
        return failures.ToArray();
    }
}
