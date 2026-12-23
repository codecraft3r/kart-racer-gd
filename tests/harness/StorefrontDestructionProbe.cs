using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Focused checks for the T3 storefront and building-facade destruction slice:
/// profile registration and bands, material response, four-stage visual and collider
/// progression under projectile/explosive damage, structure-part root policy, and
/// cached-resource cleanup. Runs without a scene tree and returns failure labels only.
/// </summary>
public partial class StorefrontDestructionProbe : RefCounted
{
    public string[] CheckStorefrontDestruction()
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
            CheckKitStages(Check);
        }
        catch (Exception ex)
        {
            failures.Add(ex.ToString());
        }

        return failures.ToArray();
    }

    private static void CheckProfiles(Action<bool, string> Check)
    {
        Check(DestructibleProfile.TryGet("storefront", out DestructibleProfile storefront) && storefront != null,
            "storefront profile is registered");
        Check(DestructibleProfile.TryGet("building_facade", out DestructibleProfile facade) && facade != null,
            "building facade profile is registered");
        Check(storefront == DestructibleProfile.Storefront && facade == DestructibleProfile.BuildingFacade,
            "registry returns the authored profile instances");

        Check(storefront.Tier == 3 && facade.Tier == 3, "both new profiles are T3");
        Check(storefront.MaxHealth >= 220 && storefront.MaxHealth <= 320,
            "storefront health sits in the 220-320 band");
        Check(facade.MaxHealth >= 420 && facade.MaxHealth <= 600,
            "building facade health sits in the 420-600 band");
        Check(storefront.StageCount == 4 && facade.StageCount == 4,
            "both profiles author four stages");
        Check(storefront.RespawnSeconds == 0f && facade.RespawnSeconds == 0f,
            "both profiles reset on Shift instead of a timed respawn");
        Check(storefront.IsStructurePart, "storefront is treated as a structure part");
        Check(facade.RootPolicy == DamageRootPolicy.StructurePart && facade.IsStructurePart,
            "building facade claims a structure-part root");

        Check(storefront.Surface == CombatSurface.Concrete && storefront.SecondarySurface == CombatSurface.Glass,
            "storefront combines concrete and glass");
        Check(facade.Surface == CombatSurface.Concrete && facade.SecondarySurface == CombatSurface.Steel,
            "building facade combines concrete and steel");

        Check(Near(storefront.EffectiveMultiplier(DamageType.Ballistic), 1.50f),
            "storefront ballistic uses the glass row");
        Check(Near(storefront.EffectiveMultiplier(DamageType.Explosive), 2.50f),
            "storefront explosive uses the glass row");
        Check(Near(storefront.EffectiveMultiplier(DamageType.Shock), 0f),
            "storefront rejects shock");
        Check(Near(facade.EffectiveMultiplier(DamageType.Ballistic), 0.50f),
            "facade ballistic uses the steel row");
        Check(Near(facade.EffectiveMultiplier(DamageType.Explosive), 1.20f),
            "facade explosive uses the steel row");
        Check(Near(facade.EffectiveMultiplier(DamageType.Crush), 0.80f),
            "facade crush uses the steel row");
        Check(Near(facade.EffectiveMultiplier(DamageType.Shock), 0f),
            "facade rejects shock");

        Check(StreetBreakableKit.ProfileFor(StreetBreakableKind.Storefront) == DestructibleProfile.Storefront,
            "storefront kind maps to its profile");
        Check(StreetBreakableKit.ProfileFor(StreetBreakableKind.BuildingFacade) == DestructibleProfile.BuildingFacade,
            "building facade kind maps to its profile");
    }

    private static void CheckKitStages(Action<bool, string> Check)
    {
        var world = new DestructibleWorld();

        var storefront = StreetBreakableKit.Build(StreetBreakableKind.Storefront,
            Vector3.Zero, Vector3.Zero, null, world);
        Check(storefront.Profile == DestructibleProfile.Storefront,
            "built storefront uses the authored profile");
        Check(storefront.DamageRootId > 0, "built storefront registers with the world");
        Check(storefront.StageCount == 4, "built storefront exposes four stages");
        Check(storefront.ColliderCount == 4, "storefront registers one collider per stage");
        Check(CountStageVisuals(storefront) == 4, "storefront registers four cached stage visuals");
        Check(CountVisibleStageVisuals(storefront) == 1 && FocusedStageVisual(storefront) == "Stage0Visual",
            "storefront starts on the intact visual");
        Check(EnabledColliderName(storefront) == "MainShape",
            "storefront starts on the full-size collider");

        DamageResult first = storefront.ApplyDamage(MakeHit(DamageType.Explosive, 30, shotId: 1));
        world.ProcessPending(8);
        Check(first.Applied && first.AppliedDamage == 75 && storefront.Health == 225,
            "storefront explosive hit uses the glass multiplier");
        Check(storefront.Stage == 1 && FocusedStageVisual(storefront) == "Stage1Visual",
            "storefront advances to the cracked stage");
        Check(EnabledColliderName(storefront) == "Stage1Shape",
            "storefront swaps to the stage-1 collider");

        DamageResult second = storefront.ApplyDamage(MakeHit(DamageType.Explosive, 30, shotId: 2));
        world.ProcessPending(8);
        Check(second.Applied && storefront.Stage == 2 && FocusedStageVisual(storefront) == "Stage2Visual",
            "storefront advances to the breached stage");
        Check(EnabledColliderName(storefront) == "Stage2Shape",
            "storefront swaps to the stage-2 collider");

        DamageResult third = storefront.ApplyDamage(MakeHit(DamageType.Explosive, 30, shotId: 3));
        world.ProcessPending(8);
        Check(third.Applied && storefront.Stage == 3 && FocusedStageVisual(storefront) == "Stage3Visual",
            "storefront advances to the rubble stage");
        Check(EnabledColliderName(storefront) == "Stage3Shape",
            "storefront swaps to the stage-3 collider");

        DamageResult fourth = storefront.ApplyDamage(MakeHit(DamageType.Explosive, 30, shotId: 4));
        world.ProcessPending(8);
        Check(fourth.Applied && fourth.Destroyed && storefront.IsBroken && storefront.Health == 0,
            "storefront breaks on the fourth explosive hit");
        Check(EnabledColliderName(storefront) == "Stage3Shape",
            "broken storefront keeps its low rubble collider");

        var projectileTarget = StreetBreakableKit.Build(StreetBreakableKind.Storefront,
            new Vector3(8f, 0f, 0f));
        DamageResult projectile = projectileTarget.ApplyDamage(MakeHit(DamageType.Ballistic, 10, shotId: 50));
        Check(projectile.Applied && projectile.AppliedDamage == 15,
            "storefront projectile hit uses the glass multiplier");
        projectileTarget.Free();

        var facade = StreetBreakableKit.Build(StreetBreakableKind.BuildingFacade,
            Vector3.Zero, Vector3.Zero, null, world);
        Check(facade.Profile == DestructibleProfile.BuildingFacade,
            "built facade uses the authored profile");
        Check(facade.Profile.RootPolicy == DamageRootPolicy.StructurePart,
            "built facade keeps the structure-part root policy");
        Check(facade.DamageRootId > 0, "built facade registers with the world");
        Check(facade.ColliderCount == 4, "facade registers one collider per stage");
        Check(CountStageVisuals(facade) == 4, "facade registers four cached stage visuals");

        DamageResult f1 = facade.ApplyDamage(MakeHit(DamageType.Explosive, 110, shotId: 10));
        world.ProcessPending(8);
        Check(f1.Applied && f1.AppliedDamage == 132 && facade.Stage == 1,
            "facade explosive hit uses the steel multiplier and strips panels");
        DamageResult f2 = facade.ApplyDamage(MakeHit(DamageType.Explosive, 110, shotId: 11));
        world.ProcessPending(8);
        Check(f2.Applied && facade.Stage == 2 && FocusedStageVisual(facade) == "Stage2Visual",
            "facade reaches the breached-corner stage");
        Check(EnabledColliderName(facade) == "Stage2Shape",
            "facade swaps to the breached-corner collider");
        DamageResult f3 = facade.ApplyDamage(MakeHit(DamageType.Explosive, 110, shotId: 12));
        world.ProcessPending(8);
        Check(f3.Applied && facade.Stage == 3, "facade reaches the rubble-shell stage");
        DamageResult f4 = facade.ApplyDamage(MakeHit(DamageType.Explosive, 110, shotId: 13));
        world.ProcessPending(8);
        Check(f4.Applied && f4.Destroyed && facade.IsBroken,
            "facade breaks into its rubble shell");
        Check(EnabledColliderName(facade) == "Stage3Shape",
            "broken facade keeps its low rubble collider");

        Check(StorefrontDestructionKit.CachedMeshCount == 8,
            "two kinds x four stages of meshes are cached");
        Check(StorefrontDestructionKit.CachedShapeCount == 8,
            "two kinds x four stages of shapes are cached");
        Check(StorefrontDestructionKit.CachedMaterialCount == 4,
            "one shared material per visual state");

        world.Free();
        storefront.Free();
        facade.Free();

        StreetBreakableKit.ReleaseCaches();
        Check(StorefrontDestructionKit.CachedMeshCount == 0
            && StorefrontDestructionKit.CachedShapeCount == 0
            && StorefrontDestructionKit.CachedMaterialCount == 0,
            "ReleaseCaches drops the staged mesh, shape and material caches");

        var rebuilt = StreetBreakableKit.Build(StreetBreakableKind.Storefront, Vector3.Zero);
        Check(rebuilt.Profile == DestructibleProfile.Storefront
            && StorefrontDestructionKit.CachedMeshCount == 4
            && StorefrontDestructionKit.CachedShapeCount == 4,
            "the staged kit rebuilds cleanly after cache release");
        rebuilt.Free();
        StreetBreakableKit.ReleaseCaches();
    }

    private static int CountStageVisuals(DestructibleProp prop)
    {
        int count = 0;
        foreach (Node child in prop.GetChildren())
        {
            if (child is MeshInstance3D mesh && IsStageVisual(mesh))
                count++;
        }
        return count;
    }

    private static int CountVisibleStageVisuals(DestructibleProp prop)
    {
        int count = 0;
        foreach (Node child in prop.GetChildren())
        {
            if (child is MeshInstance3D mesh && mesh.Visible && IsStageVisual(mesh))
                count++;
        }
        return count;
    }

    private static string FocusedStageVisual(DestructibleProp prop)
    {
        foreach (Node child in prop.GetChildren())
        {
            if (child is MeshInstance3D mesh && mesh.Visible && IsStageVisual(mesh))
                return mesh.Name.ToString();
        }
        return string.Empty;
    }

    private static string EnabledColliderName(DestructibleProp prop)
    {
        StaticBody3D body = prop.GetNodeOrNull<StaticBody3D>("Body");
        if (body == null)
            return string.Empty;

        foreach (Node child in body.GetChildren())
        {
            if (child is CollisionShape3D shape && !shape.Disabled)
                return shape.Name.ToString();
        }
        return string.Empty;
    }

    private static bool IsStageVisual(MeshInstance3D mesh) =>
        mesh.Name.ToString().StartsWith("Stage", StringComparison.Ordinal);

    private static HitInfo MakeHit(DamageType type, int damage, int shotId = 1)
    {
        return new HitInfo
        {
            Type = type,
            Damage = damage,
            ShotId = shotId,
            SelfDamageScale = 1f,
            DamageRootId = -1,
            PartId = -1,
            Normal = Vector3.Up,
            ImpactPoint = Vector3.Zero
        };
    }

    private static bool Near(float a, float b) => Math.Abs(a - b) < 0.0001f;
}
