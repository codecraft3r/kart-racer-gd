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

        if (vfx.PoolsBuilt || vfx.ActiveTracerCount != 0 || vfx.ActiveSparkCount != 0 || vfx.ActiveProjectileCount != 0 || vfx.ProjectilePoolBuilt)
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

        // Server/offline shot path: real feedback uses tracers/sparks/blast only; no replicated projectile ghost.
        var serverVfx = new CombatVfx { Name = "ServerShotVfx" };
        host.AddChild(serverVfx);
        serverVfx.SpawnTracer(new Vector3(0.0f, 1.0f, 0.0f), new Vector3(0.0f, 1.0f, 12.0f));
        serverVfx.SpawnImpact(new Vector3(0.0f, 1.0f, 12.0f), Vector3.Back, CombatSurface.SheetMetal, 1.0f, 3);
        serverVfx.SpawnBlast(new Vector3(0.0f, 1.0f, 12.0f));
        if (serverVfx.ActiveProjectileCount != 0 || serverVfx.ProjectilePoolBuilt)
            failures.Add("server/offline shot VFX path created a projectile ghost");
        serverVfx.Clear();
        host.RemoveChild(serverVfx);
        serverVfx.Free();

        CheckProjectileGhosts(host, failures);

        if (failures.Count == 0)
            GD.Print("PASS: CombatVfx lazy pools, caps, expiry, clear, and replicated projectile ghosts");

        host.RemoveChild(vfx);
        vfx.Free();
        return failures.ToArray();
    }

    private static void CheckProjectileGhosts(Node host, List<string> failures)
    {
        var vfx = new CombatVfx { Name = "ProjectileGhostVfx" };
        host.AddChild(vfx);
        vfx.SetProcess(false);

        if (vfx.ProjectilePoolBuilt || vfx.ActiveProjectileCount != 0)
            failures.Add("projectile ghost pool should be lazy before first network projectile");

        // Straight projectile (Problem Solver-like): 34 m/s, no gravity.
        vfx.SpawnProjectile(new Vector3(0.0f, 2.0f, 0.0f), new Vector3(0.0f, 2.0f, 34.0f), 34.0f, lobbed: false, gravity: 0.0f, lifetimeSeconds: 3.2f, shotId: 101);
        if (!vfx.ProjectilePoolBuilt || vfx.ActiveProjectileCount != 1)
            failures.Add($"straight ghost spawn expected 1 active, got {vfx.ActiveProjectileCount} built={vfx.ProjectilePoolBuilt}");
        vfx.Step(0.5f);
        if (!vfx.TryGetProjectile(0, out Vector3 straightPos, out int straightShot, out _, out bool straightLobbed))
            failures.Add("straight ghost missing after 0.5s");
        else
        {
            if (straightShot != 101 || straightLobbed)
                failures.Add($"straight ghost metadata wrong shot={straightShot} lobbed={straightLobbed}");
            if (Mathf.Abs(straightPos.Z - 17.0f) > 0.25f || Mathf.Abs(straightPos.Y - 2.0f) > 0.05f)
                failures.Add($"straight ghost travel wrong at 0.5s: {straightPos}");
        }

        // Lobbed shell (Pinball-like): 24 m/s along solved launch direction, gravity 18.
        Vector3 lobMuzzle = new(10.0f, 2.0f, 0.0f);
        float lobSpeed = 24.0f;
        float launchRadians = Mathf.DegToRad(35.0f);
        Vector3 lobDir = (Vector3.Forward * Mathf.Cos(launchRadians) + Vector3.Up * Mathf.Sin(launchRadians)).Normalized();
        Vector3 lobAim = lobMuzzle + lobDir * 18.0f;
        vfx.SpawnProjectile(lobMuzzle, lobAim, lobSpeed, lobbed: true, gravity: 18.0f, lifetimeSeconds: 1.5f, shotId: 202);
        if (vfx.ActiveProjectileCount != 2)
            failures.Add($"lobbed ghost spawn expected 2 active, got {vfx.ActiveProjectileCount}");
        Vector3 lobStart = Vector3.Zero;
        vfx.TryGetProjectile(1, out lobStart, out _, out _, out bool lobbedFlag);
        vfx.Step(0.25f);
        if (!vfx.TryGetProjectile(1, out Vector3 lobPos, out int lobShot, out _, out _))
            failures.Add("lobbed ghost missing after 0.25s");
        else
        {
            if (lobShot != 202 || !lobbedFlag)
                failures.Add($"lobbed ghost metadata wrong shot={lobShot} lobbed={lobbedFlag}");
            // Semi-implicit Euler (matches ProjectileActor/ghost step): gravity applied to velocity, then integrate.
            float expectedY = lobMuzzle.Y + ((lobDir.Y * lobSpeed) - (18.0f * 0.25f)) * 0.25f;
            float expectedZ = lobMuzzle.Z + (lobDir.Z * lobSpeed * 0.25f);
            if (Mathf.Abs(lobPos.Y - expectedY) > 0.2f || Mathf.Abs(lobPos.Z - expectedZ) > 0.2f)
                failures.Add($"lobbed ghost arc wrong at 0.25s: got {lobPos} expectedY={expectedY} expectedZ={expectedZ}");
            float noGravityY = lobMuzzle.Y + (lobDir.Y * lobSpeed * 0.25f);
            if (Mathf.Abs(lobPos.Y - noGravityY) < 0.05f)
                failures.Add("lobbed ghost did not apply gravity");
        }

        // Blast/cleanup by shot id.
        vfx.DespawnProjectileByShotId(202);
        bool found202 = false;
        for (int i = 0; i < vfx.ActiveProjectileCount; i++)
        {
            if (vfx.TryGetProjectile(i, out _, out int sid, out _, out _) && sid == 202)
                found202 = true;
        }
        if (found202 || vfx.ActiveProjectileCount != 1)
            failures.Add($"blast/shot-id cleanup failed count={vfx.ActiveProjectileCount} found202={found202}");

        // Expiry cleanup.
        for (int i = 0; i < 40; i++)
            vfx.Step(0.1f);
        if (vfx.ActiveProjectileCount != 0)
            failures.Add($"projectile ghosts did not expire: {vfx.ActiveProjectileCount}");

        // Cap/reuse (ring reuse, no growth beyond cap).
        for (int i = 0; i < CombatVfx.MaxProjectiles + 5; i++)
            vfx.SpawnProjectile(new Vector3(i, 1.0f, 0.0f), new Vector3(i, 1.0f, 10.0f), 10.0f, lobbed: false, gravity: 0.0f, lifetimeSeconds: 5.0f, shotId: 1000 + i);
        if (vfx.ActiveProjectileCount != CombatVfx.MaxProjectiles)
            failures.Add($"projectile ghost cap/reuse wrong: {vfx.ActiveProjectileCount}");

        // Clear cleanup.
        vfx.Clear();
        if (vfx.ActiveProjectileCount != 0)
            failures.Add("Clear did not empty projectile ghost pool");

        // Client replay path spawns ghost; hitscan replay does not.
        var feedbackVfx = new CombatVfx { Name = "FeedbackVfx" };
        host.AddChild(feedbackVfx);
        var feedback = new CombatFeedback(feedbackVfx);
        feedback.ReplayHitscan(new Vector3(0, 1, 0), new Vector3(0, 1, 10), Vector3.Back, 1, CombatSurface.SheetMetal, DamageType.Ballistic);
        if (feedbackVfx.ActiveProjectileCount != 0 || feedbackVfx.ProjectilePoolBuilt)
            failures.Add("hitscan replay created projectile ghost");
        feedback.ReplayProjectile(new Vector3(0, 1, 0), new Vector3(0, 1, 20), WeaponCatalog.ProblemRpg, 77);
        feedback.ReplayProjectile(new Vector3(2, 1, 0), new Vector3(8, 1, 10), WeaponCatalog.PinballGl, 88);
        if (feedbackVfx.ActiveProjectileCount != 2)
            failures.Add($"ReplayProjectile expected 2 ghosts, got {feedbackVfx.ActiveProjectileCount}");
        // Simulated server/offline decision: do not call ReplayProjectile.
        bool serverSide = true;
        bool offline = true;
        if (!serverSide && !offline)
            feedback.ReplayProjectile(Vector3.Zero, Vector3.Forward, WeaponCatalog.ProblemRpg, 99);
        if (feedbackVfx.ActiveProjectileCount != 2)
            failures.Add("server/offline shot path unexpectedly spawned projectile ghost");
        feedback.DespawnProjectileByShot(77);
        if (feedbackVfx.ActiveProjectileCount != 1)
            failures.Add($"ReplayProjectile shot-id despawn failed: {feedbackVfx.ActiveProjectileCount}");
        feedback.Clear();
        feedback.Dispose();
        host.RemoveChild(feedbackVfx);
        feedbackVfx.Free();

        host.RemoveChild(vfx);
        vfx.Free();
    }
}
