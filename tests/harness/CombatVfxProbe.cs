using Godot;
using System.Collections.Generic;

/// <summary>
/// Deterministic pool checks for combat feedback. Exercised from
/// combat_core_smoke_test.gd with a real scene-tree host.
/// </summary>
public partial class CombatVfxProbe : RefCounted
{
    public string[] CheckCombatVfx(Node host)
    {
        var failures = new List<string>();
        if (host == null)
        {
            failures.Add("host is null");
            return failures.ToArray();
        }

        var vfx = new CombatVfx { Name = "CombatVfxProbe" };
        host.AddChild(vfx);
        vfx.SetProcess(false);

        if (vfx.PoolsBuilt || vfx.ActiveTracerCount != 0 || vfx.ActiveSparkCount != 0)
            failures.Add("pools should be lazy and empty before first effect");

        for (int i = 0; i < CombatVfx.MaxTracers + 8; i++)
            vfx.SpawnTracer(Vector3.Zero, new Vector3(1.0f + i, 1.0f, 14.0f), i % 2 == 0);
        if (!vfx.PoolsBuilt || vfx.ActiveTracerCount != CombatVfx.MaxTracers)
            failures.Add($"tracer pool cap expected {CombatVfx.MaxTracers}, got {vfx.ActiveTracerCount}");

        vfx.SpawnImpact(new Vector3(0.0f, 1.0f, 0.0f), Vector3.Up, CombatSurface.Concrete, 2.0f, 10);
        vfx.SpawnBlast(new Vector3(0.0f, 1.0f, 0.0f), 5.5f);
        if (vfx.ActiveSparkCount <= 0 || vfx.ActiveSparkCount > CombatVfx.MaxSparks)
            failures.Add($"spark pool out of range: {vfx.ActiveSparkCount}");

        int before = vfx.ActiveSparkCount;
        for (int i = 0; i < CombatVfx.MaxSparks + 12; i++)
            vfx.SpawnImpact(new Vector3(0.0f, 1.0f, 0.0f), Vector3.Up, CombatSurface.Wood, 1.0f, 4);
        if (vfx.ActiveSparkCount != CombatVfx.MaxSparks)
            failures.Add($"spark pool overflow/underfill: {vfx.ActiveSparkCount} (was {before})");

        vfx.Step(0.2f);
        if (vfx.ActiveTracerCount != 0)
            failures.Add($"tracers did not expire at 0.2s: {vfx.ActiveTracerCount}");

        vfx.Step(1.0f);
        if (vfx.ActiveSparkCount != 0)
            failures.Add($"sparks did not expire at 1.2s: {vfx.ActiveSparkCount}");

        vfx.SpawnTracer(Vector3.Zero, new Vector3(0.0f, 0.0f, 5.0f));
        vfx.SpawnImpact(new Vector3(0.0f, 1.0f, 0.0f), Vector3.Right, CombatSurface.Glass, 1.0f, 5);
        vfx.Clear();
        if (vfx.ActiveTracerCount != 0 || vfx.ActiveSparkCount != 0)
            failures.Add("Clear did not empty both pools");

        if (failures.Count == 0)
            GD.Print("PASS: CombatVfx lazy two-batch pools, caps, expiry and clear");

        host.RemoveChild(vfx);
        vfx.Free();
        return failures.ToArray();
    }
}
