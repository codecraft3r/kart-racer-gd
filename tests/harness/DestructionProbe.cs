using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Deterministic checks for the destructible world: profile/material rules, prop
/// damage and stage transitions, world registration/lookup/queue budget, pooled
/// debris, and the street breakable kit. Runs without a scene tree.
/// </summary>
public partial class DestructionProbe : RefCounted
{
    public string[] CheckDestruction()
    {
        var failures = new List<string>();
        void Check(bool ok, string label)
        {
            if (ok) GD.Print("PASS: " + label);
            else failures.Add(label);
        }

        try
        {
            CheckProfiles(Check);
            CheckPropDamage(Check);
            CheckWorldLookupAndQueue(Check);
            CheckRespawnAndReset(Check);
            CheckDebrisPool(Check);
            CheckStreetKit(Check);
        }
        catch (Exception ex)
        {
            failures.Add(ex.ToString());
        }

        return failures.ToArray();
    }

    private static void CheckProfiles(Action<bool, string> Check)
    {
        Check(DestructibleProfile.TryGet("hydrant", out DestructibleProfile hydrant) && hydrant != null,
            "registry finds authored profile");
        Check(DestructibleProfile.Get("missing_profile") == null,
            "unknown profile returns null");
        Check(DestructibleProfile.All.Count >= 14, "authored street set is registered");

        // Material table spot checks (design contract).
        Check(Near(DestructibleProfile.MaterialMultiplier(CombatSurface.Glass, DamageType.Ballistic), 1.50f),
            "glass ballistic multiplier");
        Check(Near(DestructibleProfile.MaterialMultiplier(CombatSurface.Glass, DamageType.Explosive), 2.50f),
            "glass explosive multiplier");
        Check(Near(DestructibleProfile.MaterialMultiplier(CombatSurface.Glass, DamageType.Crush), 2.00f),
            "glass crush multiplier");
        Check(Near(DestructibleProfile.MaterialMultiplier(CombatSurface.Glass, DamageType.Shock), 0.00f),
            "glass rejects shock");
        Check(Near(DestructibleProfile.MaterialMultiplier(CombatSurface.Concrete, DamageType.Ballistic), 0.35f),
            "concrete resists ballistic");
        Check(Near(DestructibleProfile.MaterialMultiplier(CombatSurface.Concrete, DamageType.Explosive), 1.00f),
            "concrete explosive baseline");
        Check(Near(DestructibleProfile.MaterialMultiplier(CombatSurface.Electronics, DamageType.Shock), 2.00f),
            "electronics weak to shock");
        Check(Near(DestructibleProfile.MaterialMultiplier(CombatSurface.Steel, DamageType.Ballistic), 0.50f),
            "steel resists ballistic");
        Check(Near(DestructibleProfile.MaterialMultiplier(CombatSurface.Flesh, DamageType.Explosive), 1.00f),
            "flesh baseline");
        Check(Near(DestructibleProfile.MaterialMultiplier(CombatSurface.Generic, DamageType.Shock), 1.00f),
            "generic shock baseline");

        // Pellet shares ballistic row; fall shares crush row.
        Check(Near(DestructibleProfile.MaterialMultiplier(CombatSurface.Wood, DamageType.Pellet),
                DestructibleProfile.MaterialMultiplier(CombatSurface.Wood, DamageType.Ballistic)),
            "pellet uses ballistic row");
        Check(Near(DestructibleProfile.MaterialMultiplier(CombatSurface.Wood, DamageType.Fall),
                DestructibleProfile.MaterialMultiplier(CombatSurface.Wood, DamageType.Crush)),
            "fall uses crush row");

        // Secondary surface: effective multiplier takes the stronger of the two.
        Check(DestructibleProfile.NeonSign.SecondarySurface == CombatSurface.Electronics,
            "compound profile keeps secondary surface");
        Check(Near(DestructibleProfile.NeonSign.EffectiveMultiplier(DamageType.Shock), 2.00f),
            "compound prop uses stronger secondary (shock on electronics)");
        Check(Near(DestructibleProfile.NeonSign.EffectiveMultiplier(DamageType.Ballistic), 0.70f),
            "compound prop uses stronger secondary when primary is weaker");

        // Stage computation.
        var staged = new DestructibleProfile("probe_staged", CombatSurface.Wood, 2, 100, new[] { 0.66f, 0.33f });
        Check(staged.StageCount == 3, "two thresholds yield three stages");
        Check(staged.ComputeStage(100) == 0, "full health is stage 0");
        Check(staged.ComputeStage(67) == 0, "above first threshold stays stage 0");
        Check(staged.ComputeStage(66) == 1, "at first threshold enters stage 1");
        Check(staged.ComputeStage(33) == 2, "at second threshold enters stage 2");
        Check(staged.ComputeStage(0) == 2, "zero health clamps to last stage");

        var single = new DestructibleProfile("probe_single", CombatSurface.Glass, 1, 10);
        Check(single.StageCount == 1, "no thresholds yields one stage");
        Check(single.ComputeStage(10) == 0 && single.ComputeStage(0) == 0,
            "single-stage profile clamps");

        Check(DestructibleProfile.Hydrant.Tier == 1 && DestructibleProfile.Hydrant.RespawnSeconds > 0f,
            "T1 prop is cheap and respawns");
        Check(DestructibleProfile.Storefront.Tier == 3 && DestructibleProfile.Storefront.IsStructurePart,
            "T3 storefront is a structure part");
    }

    private static void CheckPropDamage(Action<bool, string> Check)
    {
        var world = new DestructibleWorld();
        var profile = new DestructibleProfile("probe_damage", CombatSurface.Wood, 1, 20,
            new[] { 0.5f }, respawnSeconds: 5f, fragmentCount: 3);
        var prop = new DestructibleProp();
        prop.Configure(profile);
        world.Register(prop);

        Check(prop.Health == 20 && prop.Stage == 0 && !prop.IsBroken && prop.DamageRootId == 1,
            "configured prop starts intact with assigned root");

        // Ballistic on wood: multiplier 1.0.
        DamageResult r1 = prop.ApplyDamage(MakeHit(DamageType.Ballistic, 5, shotId: 1));
        Check(r1.Applied && !r1.Destroyed && r1.AppliedDamage == 5 && r1.RemainingHealth == 15,
            "damage applies material multiplier");
        Check(prop.Health == 15 && prop.Stage == 0, "health reduced, stage unchanged");

        // Stage change at 50%.
        DamageResult r2 = prop.ApplyDamage(MakeHit(DamageType.Ballistic, 5, shotId: 2));
        Check(r2.Applied && r2.AppliedDamage == 5 && r2.RemainingHealth == 10 && prop.Stage == 1,
            "crossing threshold advances stage");

        // Same shot id is deduped.
        DamageResult dup = prop.ApplyDamage(MakeHit(DamageType.Ballistic, 99, shotId: 2));
        Check(!dup.Applied && prop.Health == 10, "same shot id is ignored");

        // Shot id 0 is not deduped (service owns dedupe; guard is only for >0).
        DamageResult z1 = prop.ApplyDamage(MakeHit(DamageType.Ballistic, 1, shotId: 0));
        DamageResult z2 = prop.ApplyDamage(MakeHit(DamageType.Ballistic, 1, shotId: 0));
        Check(z1.Applied && z2.Applied && prop.Health == 8, "shot id 0 is not deduped by prop");

        // Zero-multiplier is rejected (shock on glass).
        var glass = new DestructibleProp();
        glass.Configure(new DestructibleProfile("probe_glass", CombatSurface.Glass, 1, 10));
        DamageResult shock = glass.ApplyDamage(MakeHit(DamageType.Shock, 10, shotId: 10));
        Check(!shock.Applied && shock.Blocked && glass.Health == 10,
            "zero multiplier is rejected without damage");

        // Zero damage is rejected.
        DamageResult zero = prop.ApplyDamage(MakeHit(DamageType.Ballistic, 0, shotId: 11));
        Check(!zero.Applied && zero.Blocked && prop.Health == 8, "zero damage is rejected");

        // Self-damage scale is clamped and defaults when <= 0.
        var scaled = new DestructibleProp();
        scaled.Configure(new DestructibleProfile("probe_scale", CombatSurface.Generic, 1, 100));
        DamageResult s1 = scaled.ApplyDamage(MakeHit(DamageType.Explosive, 10, shotId: 20, selfDamageScale: 0.5f));
        Check(s1.AppliedDamage == 5, "self-damage scale applies");
        DamageResult s2 = scaled.ApplyDamage(MakeHit(DamageType.Explosive, 10, shotId: 21, selfDamageScale: 0f));
        Check(s2.AppliedDamage == 10, "self-damage scale <= 0 defaults to 1");
        DamageResult s3 = scaled.ApplyDamage(MakeHit(DamageType.Explosive, 10, shotId: 22, selfDamageScale: 99f));
        Check(s3.AppliedDamage == 20, "self-damage scale clamps to 2");

        // Break.
        DamageResult fatal = prop.ApplyDamage(MakeHit(DamageType.Ballistic, 100, shotId: 30));
        Check(fatal.Applied && fatal.Destroyed && prop.IsBroken && prop.Health == 0,
            "fatal hit breaks prop");
        Check(prop.Stage == prop.StageCount - 1, "broken prop sits at last stage");

        // Broken prop ignores further damage.
        DamageResult after = prop.ApplyDamage(MakeHit(DamageType.Ballistic, 5, shotId: 31));
        Check(!after.Applied && !after.Blocked && prop.Health == 0,
            "broken prop ignores damage");

        // Manual respawn restores.
        prop.Respawn();
        Check(!prop.IsBroken && prop.Health == profile.MaxHealth && prop.Stage == 0,
            "respawn restores intact state");

        // Reset alias.
        prop.ApplyDamage(MakeHit(DamageType.Ballistic, 100, shotId: 40));
        Check(prop.IsBroken, "prop broken before reset");
        prop.ResetProp();
        Check(!prop.IsBroken && prop.Health == profile.MaxHealth && prop.Stage == 0,
            "ResetProp restores intact state");

        world.Free();
        prop.Free();
        glass.Free();
        scaled.Free();
    }

    private static void CheckWorldLookupAndQueue(Action<bool, string> Check)
    {
        var world = new DestructibleWorld();
        var a = new DestructibleProp();
        a.Configure(DestructibleProfile.Hydrant);
        var b = new DestructibleProp();
        b.Configure(DestructibleProfile.Crate);

        int rootA = world.Register(a);
        int rootB = world.Register(b);
        Check(rootA == 1 && rootB == 2, "world assigns unique root ids");
        Check(world.Register(a) == rootA, "re-register returns existing root id");
        Check(world.RegisteredPropCount == 2, "registered prop count tracks unique props");

        // Shape lookup.
        Check(world.RegisterShapeLookup(100ul, 0, a), "shape lookup registers");
        Check(world.Resolve(100ul, 0) == a, "shape lookup resolves");
        Check(world.Resolve(new Rid(), 0) == null, "unknown rid resolves null");
        Check(world.Resolve(100ul, 1) == null, "unknown shape index resolves null");

        // Node ancestor fallback.
        var body = new StaticBody3D();
        var shape = new CollisionShape3D();
        body.AddChild(shape);
        a.AddChild(body);
        Check(world.Resolve(shape) == a, "ancestor walk resolves prop");

        // Chunk lookup callback.
        var chunkProp = new DestructibleProp();
        chunkProp.Configure(DestructibleProfile.Planter);
        world.ChunkLookup = p => p.X > 50f ? chunkProp : null;
        Check(world.ResolveAt(new Vector3(60f, 0f, 0f)) == chunkProp, "chunk point lookup resolves");
        Check(world.ResolveAt(new Vector3(0f, 0f, 0f)) == null, "chunk point lookup miss returns null");
        world.ChunkLookup = null;

        // Unregister clears shape lookup.
        Check(world.Unregister(a), "unregister succeeds");
        Check(!world.Unregister(a), "double unregister fails");
        Check(world.Resolve(100ul, 0) == null, "unregister clears shape lookup");
        Check(world.RegisteredPropCount == 1, "unregister updates count");

        // Visual queue budget and collapse.
        var world2 = new DestructibleWorld();
        var props = new List<DestructibleProp>();
        for (int i = 0; i < 6; i++)
        {
            var p = new DestructibleProp();
            p.Configure(DestructibleProfile.CafeTable);
            world2.Register(p);
            props.Add(p);
        }

        // Request same prop twice: collapsed.
        world2.RequestVisualUpdate(props[0]);
        world2.RequestVisualUpdate(props[0]);
        Check(world2.PendingVisualCount == 1, "duplicate visual request collapses");

        // Queue more than budget.
        for (int i = 1; i < 6; i++)
            world2.RequestVisualUpdate(props[i]);
        Check(world2.PendingVisualCount == 6, "six distinct props queued");

        int applied = world2.ProcessPending(DestructibleWorld.MaxBreakApplicationsPerTick);
        Check(applied == 4, "process respects max-4 budget");
        Check(world2.PendingVisualCount == 2, "remaining visuals stay queued");
        Check(world2.LastProcessedVisuals == 4, "last processed count reported");

        int applied2 = world2.ProcessPending(DestructibleWorld.MaxBreakApplicationsPerTick);
        Check(applied2 == 2 && world2.PendingVisualCount == 0, "drains remaining visuals");

        // Clear pending.
        world2.RequestVisualUpdate(props[0]);
        world2.RequestVisualUpdate(props[1]);
        world2.ClearPendingVisuals();
        Check(world2.PendingVisualCount == 0, "clear empties visual queue");
        Check(!props[0].HasPendingVisual && !props[1].HasPendingVisual,
            "clear unmarks pending props");

        world.Free();
        world2.Free();
        a.Free();
        b.Free();
        chunkProp.Free();
        foreach (var p in props) p.Free();
    }

    private static void CheckRespawnAndReset(Action<bool, string> Check)
    {
        var world = new DestructibleWorld();

        var timed = new DestructibleProp();
        timed.Configure(new DestructibleProfile("probe_timed", CombatSurface.Wood, 1, 10, respawnSeconds: 2f));
        world.Register(timed);
        timed.ApplyDamage(MakeHit(DamageType.Ballistic, 100, shotId: 1));
        Check(timed.IsBroken && timed.RespawnSecondsRemaining > 1.9f,
            "broken timed prop schedules respawn");

        var permanent = new DestructibleProp();
        permanent.Configure(new DestructibleProfile("probe_perm", CombatSurface.Concrete, 2, 10));
        world.Register(permanent);
        permanent.ApplyDamage(MakeHit(DamageType.Ballistic, 100, shotId: 2));
        Check(permanent.IsBroken && permanent.RespawnSecondsRemaining == 0f,
            "no-respawn prop stays broken without timer");

        // ResetAll restores both and clears queue.
        world.RequestVisualUpdate(timed);
        world.ResetAll();
        Check(!timed.IsBroken && timed.Health == 10 && !permanent.IsBroken && permanent.Health == 10,
            "ResetAll restores all props");
        Check(world.PendingVisualCount == 0, "ResetAll clears visual queue");

        // RespawnAll only revives broken props.
        timed.ApplyDamage(MakeHit(DamageType.Ballistic, 100, shotId: 3));
        permanent.ApplyDamage(MakeHit(DamageType.Ballistic, 100, shotId: 4));
        var healthy = new DestructibleProp();
        healthy.Configure(new DestructibleProfile("probe_healthy", CombatSurface.Wood, 1, 10));
        world.Register(healthy);
        healthy.ApplyDamage(MakeHit(DamageType.Ballistic, 3, shotId: 5));
        int healthyHealth = healthy.Health;
        world.RespawnAll();
        Check(!timed.IsBroken && !permanent.IsBroken, "RespawnAll revives broken props");
        Check(healthy.Health == healthyHealth, "RespawnAll leaves unbroken props alone");

        world.Free();
        timed.Free();
        permanent.Free();
        healthy.Free();
    }

    private static void CheckDebrisPool(Action<bool, string> Check)
    {
        var pool = new DebrisPool();
        pool._Ready(); // initialize without scene tree

        pool.Burst(Vector3.Zero, Vector3.Up, CombatSurface.Glass, 2.0f, 10);
        Check(pool.ActiveCount == 10, "burst spawns requested fragments");
        Check(pool.ActiveMarkCount == 1, "burst leaves one impact mark");

        // Cap at 192.
        pool.Clear();
        pool.Burst(Vector3.Zero, Vector3.Up, CombatSurface.Concrete, 1.0f, 300);
        Check(pool.ActiveCount == DebrisPool.MaxFragments, "fragment count is hard-capped at 192");
        Check(pool.ActiveMarkCount == 1, "one mark per burst even when capped");

        // Oldest reuse: fill, record first slot serial, burst one more.
        pool.Clear();
        pool.Burst(Vector3.Zero, Vector3.Up, CombatSurface.Wood, 1.0f, DebrisPool.MaxFragments);
        int serial0Before = pool.SlotSerial(0);
        int serial1Before = pool.SlotSerial(1);
        Check(serial0Before > 0 && pool.SlotActive(0), "slots have serials when active");
        pool.Burst(Vector3.Zero, Vector3.Up, CombatSurface.Wood, 1.0f, 1);
        Check(pool.SlotSerial(0) > serial0Before, "oldest slot reused first");
        Check(pool.SlotSerial(1) == serial1Before, "second-oldest slot untouched by single reuse");
        Check(pool.ActiveCount == DebrisPool.MaxFragments, "reuse does not exceed cap");

        // Step ages fragments out.
        pool.Clear();
        pool.Burst(Vector3.Zero, Vector3.Up, CombatSurface.Electronics, 1.0f, 5);
        Check(pool.ActiveCount == 5, "electronics burst spawned");
        // Electronics life is ~0.7s * (0.75..1.25); step well past max life.
        for (int i = 0; i < 120; i++)
            pool.Step(0.05f);
        Check(pool.ActiveCount == 0, "fragments age out after life");
        Check(pool.ActiveMarkCount == 0, "impact marks age out after life");

        // Clear resets.
        pool.Burst(Vector3.Zero, Vector3.Up, CombatSurface.Wood, 1.0f, 5);
        pool.Clear();
        Check(pool.ActiveCount == 0 && pool.ActiveMarkCount == 0, "clear empties pool");
        Check(pool.Capacity == DebrisPool.MaxFragments, "capacity constant exposed");

        pool.Free();
    }

    private static void CheckStreetKit(Action<bool, string> Check)
    {
        // Profile mapping covers every kind.
        foreach (StreetBreakableKind kind in Enum.GetValues(typeof(StreetBreakableKind)))
        {
            DestructibleProfile profile = StreetBreakableKit.ProfileFor(kind);
            Check(profile != null, $"{kind} maps to a profile");
        }

        // Build a representative prop and verify structure.
        var world = new DestructibleWorld();
        var neon = StreetBreakableKit.Build(StreetBreakableKind.NeonSign, new Vector3(1f, 0f, 2f),
            Vector3.Zero, null, world);
        Check(neon.Profile == DestructibleProfile.NeonSign, "built prop uses expected profile");
        Check(neon.DamageRootId > 0, "built prop registered with world");
        Check(neon.GetChildCount() >= 2, "built prop has body and visuals");
        StaticBody3D body = neon.GetNodeOrNull<StaticBody3D>("Body");
        Check(body != null, "built prop has static body");
        Check(body != null && body.GetChildCount() >= 1, "body has collision shapes");
        Check(neon.ColliderCount == 2, "two-stage prop has two collider entries");

        var hydrant = StreetBreakableKit.Build(StreetBreakableKind.Hydrant, Vector3.Zero);
        Check(hydrant.ColliderCount == 1, "single-stage prop has one collider entry");
        Check(hydrant.Profile == DestructibleProfile.Hydrant, "hydrant uses hydrant profile");

        var window = StreetBreakableKit.Build(StreetBreakableKind.ShopWindow, Vector3.Zero);
        Check(window.Profile.Surface == CombatSurface.Glass, "shop window is glass");

        var crate = StreetBreakableKit.Build(StreetBreakableKind.WeaponCrate, Vector3.Zero);
        Check(crate.Profile.HasLoot && crate.Profile.LootTag == "pickup", "weapon crate is loot-bearing");

        // Built prop takes damage and breaks.
        int before = neon.Health;
        DamageResult hit = neon.ApplyDamage(MakeHit(DamageType.Ballistic, 10, shotId: 100));
        Check(hit.Applied && neon.Health < before, "built prop accepts damage");
        DamageResult shockHit = neon.ApplyDamage(MakeHit(DamageType.Shock, 100, shotId: 101));
        Check(shockHit.Applied && shockHit.Destroyed, "neon sign is weak to shock via secondary surface");

        world.Free();
        neon.Free();
        hydrant.Free();
        window.Free();
        crate.Free();
    }

    private static HitInfo MakeHit(DamageType type, int damage, int shotId = 1, float selfDamageScale = 1f)
    {
        return new HitInfo
        {
            Type = type,
            Damage = damage,
            ShotId = shotId,
            SelfDamageScale = selfDamageScale,
            DamageRootId = -1,
            PartId = -1,
            Normal = Vector3.Up,
            ImpactPoint = Vector3.Zero
        };
    }

    private static bool Near(float a, float b) => Math.Abs(a - b) < 0.0001f;
}
