using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Focused checks for original Vancouver landmark structural destruction:
/// compact field registration, HP/material multipliers, stage thresholds, visual
/// hiding/restoration, collision shape updates, point/ray resolution via DamageService,
/// blast falloff/cap, bounded visual queue, and reset.
/// </summary>
public partial class LandmarkDestructionProbe : RefCounted
{
    public string[] CheckLandmarkDestruction()
    {
        var failures = new List<string>();
        void Check(bool ok, string label)
        {
            if (ok) GD.Print("PASS: " + label);
            else { GD.Print("FAIL: " + label); failures.Add(label); }
        }

        try
        {
            Run(Check);
        }
        catch (Exception ex)
        {
            failures.Add(ex.ToString());
            GD.Print("FAIL: " + ex);
        }

        return failures.ToArray();
    }

    private static void Run(Action<bool, string> Check)
    {
        // Synthetic 3-landmark setup with real kinds/AABBs.
        string[] kinds = { "steam_clock", "science_world", "bc_place" };
        Aabb[] bounds =
        {
            new Aabb(new Vector3(-1f, 0f, -1f), new Vector3(2f, 8f, 2f)),
            new Aabb(new Vector3(-18f, 0f, -18f), new Vector3(36f, 36f, 36f)),
            new Aabb(new Vector3(-45f, 0f, -45f), new Vector3(90f, 31f, 90f)),
        };
        Vector3[] positions = { new Vector3(0f, 0f, 0f), new Vector3(120f, 0f, 0f), new Vector3(300f, 0f, 0f) };

        var root = new Node3D();
        var originalNodes = new List<MeshInstance3D>();
        for (int i = 0; i < kinds.Length; i++)
        {
            var meshNode = new MeshInstance3D
            {
                Name = $"Landmark_{kinds[i]}",
                Mesh = new BoxMesh { Size = bounds[i].Size },
                Position = positions[i],
                Visible = true
            };
            root.AddChild(meshNode);
            originalNodes.Add(meshNode);
        }

        var collisionFaces = new Vector3[kinds.Length * LandmarkDestruction.CollisionVertexCount];
        for (int i = 0; i < kinds.Length; i++)
        {
            Vector3 size = bounds[i].Size;
            Vector3 center = bounds[i].Position + size * 0.5f;
            float hx = size.X * 0.5f + 0.15f;
            float hz = size.Z * 0.5f + 0.15f;
            float h = bounds[i].Position.Y + size.Y;
            Vector3 worldCenter = LandmarkDestruction.LocalToWorld(positions[i], 0f, center);
            LandmarkDestruction.BuildBoxWalls(collisionFaces, i * LandmarkDestruction.CollisionVertexCount, worldCenter, 0f, hx, hz, h);
        }
        var collisionShape = new ConcavePolygonShape3D { BackfaceCollision = true };
        collisionShape.SetFaces(collisionFaces);
        var collisionBody = new StaticBody3D { Name = "LandmarkCollision" };
        collisionBody.AddChild(new CollisionShape3D { Name = "LandmarkGeometry", Shape = collisionShape });
        root.AddChild(collisionBody);

        var field = new LandmarkDestruction { Name = "LandmarkDestruction" };
        root.AddChild(field);
        ((SceneTree)Engine.GetMainLoop()).Root.AddChild(root);

        field.Configure(collisionBody, collisionShape, collisionFaces, root);
        for (int i = 0; i < kinds.Length; i++)
            field.AddLandmark(i, kinds[i], positions[i], 0f, bounds[i], originalNodes[i]);
        field.AssignDamageRootIds(950000);
        DamageService.RegisterPointResolver(field);

        Check(field.LandmarkCount == 3, "field registers all landmarks");
        Check(field.DamagedCount == 0 && field.DestroyedCount == 0, "field starts undamaged");
        Check(field.GetMaxHealthForIndex(0) == 180, "steam_clock HP is 180");
        Check(field.GetMaxHealthForIndex(1) == 440, "science_world HP is 440");
        Check(field.GetMaxHealthForIndex(2) == 600, "bc_place HP is 600");

        // Material multipliers and stage thresholds.
        DamageResult r1 = field.ApplyDamageToIndexForTest(0, 50, DamageType.Ballistic, 100); // 50 * 0.5 steel/concrete = 25
        Check(r1.Applied && r1.AppliedDamage == 25, "ballistic uses concrete/steel multiplier (25)");
        DamageResult r2 = field.ApplyDamageToIndexForTest(0, 50, DamageType.Explosive, 101); // 50 * 1.2 steel = 60
        Check(r2.Applied && r2.AppliedDamage == 60, "explosive uses steel multiplier (60)");
        Check(field.GetHealthForIndex(0) == 95, "health tracks applied damage");
        Check(field.GetStageForIndex(0) == 1, "stage 1 at <=75% health");
        Check(originalNodes[0].Visible == true, "original node still visible before visual queue drain");
        field.DebugForceProcessVisualQueue(4);
        Check(field.PendingVisualCount == 0, "visual queue drained after processing");
        Check(originalNodes[0].Visible == false, "stage > 0 hides original landmark node");

        // Shock/EMP rejected with no health loss.
        int beforeShock = field.GetHealthForIndex(0);
        DamageResult shock = field.ApplyDamageToIndexForTest(0, 100, DamageType.Shock, 102);
        Check(!shock.Applied && shock.Blocked && field.GetHealthForIndex(0) == beforeShock, "shock/EMP rejected with no health loss");

        // Point hit routing via DamageService.ApplyHit on landmark collision body.
        var service = new DamageService();
        service.Initialize();
        var hit = new HitInfo
        {
            Damage = 100,
            Type = DamageType.Ballistic,
            ImpactPoint = field.GetLandmarkPosition(1) + Vector3.Up * 2f,
            Normal = Vector3.Back,
            Direction = Vector3.Forward,
            ShotId = 200,
            SelfDamageScale = 1f,
            WeaponId = "rattle_mg"
        };
        DamageResult direct = service.ApplyHit(collisionBody, in hit, -1, true);
        Check(direct.Applied && direct.DamageRootId == field.GetDamageRootIdForIndex(1), "point-aware hit resolves correct landmark root");
        Check(field.GetHealthForIndex(1) == 390, "resolved hit applies damage to landmark 1");

        // Shooter self-damage scale must not discount landmark damage.
        var rocketHit = hit;
        rocketHit.Damage = 95;
        rocketHit.Type = DamageType.Explosive;
        rocketHit.SelfDamageScale = 0.35f;
        rocketHit.SourceActorId = 1;
        rocketHit.ShotId = 201;
        DamageResult rocket = service.ApplyHit(collisionBody, in rocketHit, -1, true);
        Check(rocket.Applied && rocket.AppliedDamage == 114 && field.GetHealthForIndex(1) == 276,
            "rocket direct hit keeps full 114 landmark damage (self-damage scale ignored)");

        // Collision height changes by stage.
        float topYBefore = MaxY(collisionFaces, 2 * LandmarkDestruction.CollisionVertexCount, LandmarkDestruction.CollisionVertexCount);
        Check(Mathf.Abs(topYBefore - 31f) < 0.05f, "intact landmark has full collision height");
        field.ApplyDamageToIndexForTest(2, 200, DamageType.Explosive, 300); // 240 dmg, 360 remain -> stage 1
        field.DebugForceProcessVisualQueue(4);
        float topYStage1 = MaxY(collisionFaces, 2 * LandmarkDestruction.CollisionVertexCount, LandmarkDestruction.CollisionVertexCount);
        Check(topYStage1 < topYBefore && topYStage1 > 1f, "stage 1 lowers collision height");
        field.ApplyDamageToIndexForTest(2, 200, DamageType.Explosive, 301); // 120 remain -> stage 2
        field.ApplyDamageToIndexForTest(2, 200, DamageType.Explosive, 302); // rubble
        field.DebugForceProcessVisualQueue(4);
        float topYRubble = MaxY(collisionFaces, 2 * LandmarkDestruction.CollisionVertexCount, LandmarkDestruction.CollisionVertexCount);
        Check(topYRubble <= 0.7f && topYRubble > 0.1f, "rubble keeps low collision obstacle");
        Check(field.GetStageForIndex(2) == 3, "landmark reaches rubble stage");

        // Bounded visual queue.
        var field2 = MakeSmallField(out Node3D root2, out StaticBody3D body2, out ConcavePolygonShape3D shape2);
        field2.ApplyDamageToIndexForTest(0, 120, DamageType.Explosive, 400);
        field2.ApplyDamageToIndexForTest(1, 200, DamageType.Explosive, 401);
        field2.ApplyDamageToIndexForTest(2, 200, DamageType.Explosive, 402);
        int pendingBefore = field2.PendingVisualCount;
        Check(pendingBefore >= 3, "stage changes queue visual updates (3 landmarks)");
        field2.DebugForceProcessVisualQueue(1);
        Check(field2.PendingVisualCount == pendingBefore - 1, "bounded visual processing applies at most budget per tick");

        // Blast collector falloff/cap.
        List<BlastTarget> collected = new();
        Vector3 origin = field.GetLandmarkPosition(0) + Vector3.Up * 1.5f;
        int ccount = field.CollectBlastTargets(collisionBody, origin, 500f, collected, 32);
        Check(ccount >= 1, "blast collector finds landmarks within radius");
        int ccountCap = field.CollectBlastTargets(collisionBody, origin, 500f, new List<BlastTarget>(), 1);
        Check(ccountCap <= 1, "blast collector respects maxResults");

        // Reset restores originals and collision.
        field.ResetAll();
        Check(field.DamagedCount == 0 && field.DestroyedCount == 0, "ResetAll restores damage state");
        Check(field.GetStageForIndex(0) == 0 && field.GetHealthForIndex(0) == 180, "ResetAll restores landmark 0");
        Check(originalNodes[0].Visible == true, "ResetAll restores original node visibility");
        float topYReset = MaxY(collisionFaces, 2 * LandmarkDestruction.CollisionVertexCount, LandmarkDestruction.CollisionVertexCount);
        Check(Mathf.Abs(topYReset - 31f) < 0.05f, "ResetAll restores collision shape");
        Check(field.PendingVisualCount == 0, "ResetAll clears visual queue");

        // Stage-mesh prewarm: bounded incremental warm fills cache without creating stage nodes.
        LandmarkStageKit.ReleaseCaches();
        Check(LandmarkStageKit.CachedMeshCount == 0, "ReleaseCaches clears landmark stage mesh cache");
        Aabb measureBounds = new Aabb(new Vector3(-1f, 0f, -1f), new Vector3(2f, 8f, 2f));
        long coldTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        LandmarkStageKit.GetMesh("steam_clock", 1, measureBounds);
        coldTicks = System.Diagnostics.Stopwatch.GetTimestamp() - coldTicks;
        long warmTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        LandmarkStageKit.GetMesh("steam_clock", 1, measureBounds);
        warmTicks = System.Diagnostics.Stopwatch.GetTimestamp() - warmTicks;
        double tickMs = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        GD.Print($"MEASURE: landmark_stage_mesh cold_ms={coldTicks * tickMs:F3} warm_ms={warmTicks * tickMs:F3} cached={LandmarkStageKit.CachedMeshCount}");
        LandmarkStageKit.ReleaseCaches();
        int target = field.DamageStageMeshTargetCount();
        Check(target == 9, "landmark damage-stage prewarm target is 9 (3 kinds * 3 stages)");
        int totalBuilt = 0;
        int steps = 0;
        int safety = 0;
        while (!field.IsStageMeshCacheWarmed() && safety++ < 200)
        {
            int built = field.PrewarmStageMeshes(1);
            totalBuilt += built;
            steps++;
            Check(built <= 1, "landmark prewarm step is bounded");
            if (built == 0)
                break;
        }
        Check(field.IsStageMeshCacheWarmed(), "landmark prewarm warms all damage-stage meshes");
        Check(field.WarmedDamageStageMeshCount() == target, "landmark warmed damage-stage count matches target");
        Check(totalBuilt == target, "landmark prewarm builds exactly target mesh count");
        Check(steps > 1, "landmark prewarm completes incrementally across multiple steps");

        int cachedBeforeHit = field.CachedStageMeshCount();
        field.ApplyDamageToIndexForTest(0, 50, DamageType.Explosive, 9000); // 60 dmg -> health 120/180 = stage 1
        field.DebugForceProcessVisualQueue(4);
        Check(field.GetStageForIndex(0) == 1, "warmed landmark first hit still reaches stage 1");
        Check(field.CachedStageMeshCount() == cachedBeforeHit, "warmed landmark hit does not build new stage meshes");
        field.ResetAll();
        Check(field.GetStageForIndex(0) == 0 && field.DamagedCount == 0, "ResetAll clears landmark damage state after warmed hit");
        Check(field.IsStageMeshCacheWarmed(), "ResetAll keeps warmed landmark mesh cache");
        LandmarkStageKit.ReleaseCaches();
        Check(LandmarkStageKit.CachedMeshCount == 0, "ReleaseCaches clears landmark stage mesh cache after warm");

        var emptyField = new LandmarkDestruction();
        Check(emptyField.IsStageMeshCacheWarmed(), "empty landmark field reports prewarm complete");
        Check(emptyField.PrewarmStageMeshes(2) == 0 && emptyField.DamageStageMeshTargetCount() == 0,
            "empty landmark field has no prewarm work");
        emptyField.Free();

        DamageService.UnregisterPointResolver(field);
        DamageService.UnregisterPointResolver(field2);

        service.Free();
        LandmarkStageKit.ReleaseCaches();
        collisionShape.Dispose();
        shape2.Dispose();
        root2.Free();
        root.Free();
    }

    private static LandmarkDestruction MakeSmallField(out Node3D root, out StaticBody3D body, out ConcavePolygonShape3D shape)
    {
        string[] kinds = { "steam_clock", "art_gallery", "central_library" };
        Aabb[] bounds =
        {
            new Aabb(new Vector3(-1f, 0f, -1f), new Vector3(2f, 8f, 2f)),
            new Aabb(new Vector3(-10f, 0f, -10f), new Vector3(20f, 19f, 20f)),
            new Aabb(new Vector3(-24f, 0f, -24f), new Vector3(48f, 29f, 48f)),
        };
        root = new Node3D();
        var faces = new Vector3[kinds.Length * LandmarkDestruction.CollisionVertexCount];
        for (int i = 0; i < kinds.Length; i++)
        {
            Vector3 pos = new Vector3(i * 80f, 0f, 0f);
            Vector3 size = bounds[i].Size;
            Vector3 center = bounds[i].Position + size * 0.5f;
            Vector3 worldCenter = LandmarkDestruction.LocalToWorld(pos, 0f, center);
            LandmarkDestruction.BuildBoxWalls(faces, i * LandmarkDestruction.CollisionVertexCount, worldCenter, 0f, size.X * 0.5f + 0.15f, size.Z * 0.5f + 0.15f, bounds[i].Position.Y + size.Y);
            var meshNode = new MeshInstance3D { Name = $"L{i}", Mesh = new BoxMesh { Size = bounds[i].Size }, Position = pos };
            root.AddChild(meshNode);
        }
        shape = new ConcavePolygonShape3D { BackfaceCollision = true };
        shape.SetFaces(faces);
        body = new StaticBody3D { Name = "LandmarkCollision" };
        body.AddChild(new CollisionShape3D { Shape = shape });
        root.AddChild(body);
        var field = new LandmarkDestruction { Name = "LandmarkDestruction" };
        root.AddChild(field);
        ((SceneTree)Engine.GetMainLoop()).Root.AddChild(root);
        field.Configure(body, shape, faces, root);
        for (int i = 0; i < kinds.Length; i++)
        {
            var node = root.GetNode<MeshInstance3D>($"L{i}");
            field.AddLandmark(i, kinds[i], new Vector3(i * 80f, 0f, 0f), 0f, bounds[i], node);
        }
        field.AssignDamageRootIds(960000);
        DamageService.RegisterPointResolver(field);
        return field;
    }

    private static float MaxY(Vector3[] faces, int start, int count)
    {
        float max = float.MinValue;
        for (int i = start; i < start + count && i < faces.Length; i++)
            if (faces[i].Y > max) max = faces[i].Y;
        return max;
    }
}
