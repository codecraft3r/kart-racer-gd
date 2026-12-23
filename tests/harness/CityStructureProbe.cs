using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Focused checks for original Vancouver city-block structural destruction:
/// compact field registration, stage/HP/material behavior, visual hiding/restoration,
/// collision shape updates, point/ray resolution, blast cap/falloff, bounded visual
/// queue processing, and reset.
/// </summary>
public partial class CityStructureProbe : RefCounted
{
    public string[] CheckCityStructure()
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
        // Synthetic 3-building setup.
        var buildings = new List<VancouverMap.Building>
        {
            new VancouverMap.Building { Model = 0, Position = new Vector2(0f, 0f), Yaw = 0f },      // 220 HP
            new VancouverMap.Building { Model = 8, Position = new Vector2(30f, 0f), Yaw = 0f },     // 460 HP
            new VancouverMap.Building { Model = 11, Position = new Vector2(60f, 0f), Yaw = 0.3f },   // 560 HP
        };

        var collisionFaces = new List<Vector3>();
        var infos = new List<VancouverMap.BuildingCollisionInfo>();
        AppendBuildingCollision(buildings, collisionFaces, infos);
        Vector3[] faces = collisionFaces.ToArray();
        Vector3[] originalFaces = (Vector3[])faces.Clone();

        var collisionShape = new ConcavePolygonShape3D { BackfaceCollision = true };
        collisionShape.SetFaces(faces);
        var collisionBody = new StaticBody3D { Name = "VancouverCollision" };
        collisionBody.AddChild(new CollisionShape3D { Name = "IslandGeometry", Shape = collisionShape });

        // Minimal detailed/proxy multimeshes for visual binding checks.
        var detail0 = MakeDetail(buildings, 0);
        var detail1 = MakeDetail(buildings, 1);
        var detail2 = MakeDetail(buildings, 2);
        var proxy = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = buildings.Count,
            Mesh = new BoxMesh { Size = Vector3.One }
        };
        for (int i = 0; i < buildings.Count; i++)
        {
            float h = VancouverMap.BuildingHeights[buildings[i].Model];
            proxy.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(new Vector3(10f, h, 9.2f)), new Vector3(buildings[i].Position.X, h * 0.5f, buildings[i].Position.Y)));
            proxy.SetInstanceColor(i, new Color(0.8f, 0.6f, 0.6f));
        }
        var detailNode0 = new MultiMeshInstance3D { Name = "D0", Multimesh = detail0 };
        var detailNode1 = new MultiMeshInstance3D { Name = "D1", Multimesh = detail1 };
        var detailNode2 = new MultiMeshInstance3D { Name = "D2", Multimesh = detail2 };
        var proxyNode = new MultiMeshInstance3D { Name = "P", Multimesh = proxy };

        var root = new Node3D();
        root.AddChild(collisionBody);
        root.AddChild(detailNode0);
        root.AddChild(detailNode1);
        root.AddChild(detailNode2);
        root.AddChild(proxyNode);

        var field = new CityBlockDestruction { Name = "CityBlockDestruction" };
        root.AddChild(field);
        ((SceneTree)Engine.GetMainLoop()).Root.AddChild(root);
        field.Configure(collisionBody, collisionShape, faces, infos, buildings, root);
        field.AssignDamageRootIds(900000);
        field.RegisterDetailedGroup(detail0, new List<int> { 0 });
        field.RegisterDetailedGroup(detail1, new List<int> { 1 });
        field.RegisterDetailedGroup(detail2, new List<int> { 2 });
        field.RegisterProxyGroup(proxy, new List<int> { 0, 1, 2 });
        // Manual registration for point-aware resolver (probe is not in tree _Ready-driven in this context).
        DamageService.RegisterPointResolver(field);

        Check(field.BuildingCount == 3, "field registers all buildings");
        Check(field.DamagedCount == 0 && field.DestroyedCount == 0, "field starts undamaged");
        Check(field.GetMaxHealthForIndex(0) == 220, "model 0 HP is 220");
        Check(field.GetMaxHealthForIndex(1) == 460, "model 8 HP is 460");
        Check(field.GetMaxHealthForIndex(2) == 560, "model 11 HP is 560");

        // Stage transitions / HP / material multipliers.
        DamageResult r1 = field.ApplyDamageToIndexForTest(0, 50, DamageType.Ballistic, 100); // 50 * 0.5 (steel/concrete max) = 25
        Check(r1.Applied && r1.AppliedDamage == 25, "ballistic uses concrete/steel multiplier (25)");
        DamageResult r2 = field.ApplyDamageToIndexForTest(0, 50, DamageType.Explosive, 101); // 50 * 1.2 = 60
        Check(r2.Applied && r2.AppliedDamage == 60, "explosive uses steel multiplier (60)");
        Check(field.GetHealthForIndex(0) == 135, "health tracks applied damage");
        Check(field.GetStageForIndex(0) == 1, "stage 1 at <=75% health");
        field.DebugForceProcessVisualQueue(4);
        Check(field.PendingVisualCount == 0, "visual queue drained after processing");
        Check(field.GetStageForIndex(0) == 1 && field.DebugHasDetailedBinding(0) && field.DebugHasProxyBinding(0),
            "damaged building has visual bindings and stage-1 state applied");

        // Hit resolution via DamageService.ApplyHit on collision body point.
        var service = new DamageService();
        service.Initialize();
        var hit = new HitInfo
        {
            Damage = 100,
            Type = DamageType.Ballistic,
            ImpactPoint = field.GetBuildingPosition(1) + Vector3.Up * 2f,
            Normal = Vector3.Back,
            Direction = Vector3.Forward,
            ShotId = 200,
            SelfDamageScale = 1f,
            WeaponId = "rattle_mg"
        };
        DamageResult direct = service.ApplyHit(collisionBody, in hit, -1, true);
        Check(direct.Applied && direct.DamageRootId == field.GetDamageRootIdForIndex(1), "point-aware hit resolves correct building root");
        Check(field.GetHealthForIndex(1) == 410, "resolved hit applies damage to building 1");

        var rocketHit = hit;
        rocketHit.Damage = 95;
        rocketHit.Type = DamageType.Explosive;
        rocketHit.SelfDamageScale = 0.35f;
        rocketHit.SourceActorId = 1; // shooter peer: must not discount damage to the building
        rocketHit.ShotId = 201;
        DamageResult rocket = service.ApplyHit(collisionBody, in rocketHit, -1, true);
        Check(rocket.Applied && rocket.AppliedDamage == 114 && field.GetHealthForIndex(1) == 296,
            "rocket direct hit keeps full 114 building damage (self-damage scale ignored)");

        // Collision removal/restoration on stage changes.
        float topYBefore = MaxY(faces, infos[2].FaceVertexStart, infos[2].FaceVertexCount);
        Check(Mathf.Abs(topYBefore - VancouverMap.BuildingHeights[11]) < 0.05f, "intact building has full collision height");
        field.ApplyDamageToIndexForTest(2, 200, DamageType.Explosive, 300); // 240 dmg, health 320 -> stage 1
        field.DebugForceProcessVisualQueue(4);
        float topYStage1 = MaxY(faces, infos[2].FaceVertexStart, infos[2].FaceVertexCount);
        Check(topYStage1 < topYBefore && topYStage1 > 1f, "stage 1 lowers collision height");
        // Drive to rubble.
        field.ApplyDamageToIndexForTest(2, 200, DamageType.Explosive, 301);
        field.ApplyDamageToIndexForTest(2, 200, DamageType.Explosive, 302);
        field.DebugForceProcessVisualQueue(4);
        float topYRubble = MaxY(faces, infos[2].FaceVertexStart, infos[2].FaceVertexCount);
        Check(topYRubble <= 0.7f && topYRubble > 0.1f, "rubble keeps low collision obstacle");
        Check(field.GetStageForIndex(2) == 3, "building reaches rubble stage");

        // Bounded per-tick visual updates.
        var field2 = new CityBlockDestruction { Name = "Field2" };
        root.AddChild(field2);
        field2.Configure(collisionBody, collisionShape, (Vector3[])originalFaces.Clone(), infos, buildings, root);
        field2.AssignDamageRootIds(910000);
        // reuse no visual bindings needed for queue count check; queue by stage-changing damage
        field2.ApplyDamageToIndexForTest(0, 100, DamageType.Explosive, 400);
        field2.ApplyDamageToIndexForTest(1, 200, DamageType.Explosive, 401);
        field2.ApplyDamageToIndexForTest(2, 200, DamageType.Explosive, 402);
        int pendingBefore = field2.PendingVisualCount;
        Check(pendingBefore >= 3, "stage changes queue visual updates (3 buildings)");
        field2.DebugForceProcessVisualQueue(1);
        Check(field2.PendingVisualCount == pendingBefore - 1, "bounded visual processing applies at most budget per tick");

        // Blast cap/falloff against structures.
        var blastField = BuildBlastField(out StaticBody3D blastBody, out ConcavePolygonShape3D blastShape, out List<Vector3> blastFaces, out List<VancouverMap.Building> blastBuildings);
        Node blastRoot = blastField.GetParent();
        DamageService.RegisterPointResolver(blastField);
        var blast = new BlastResolver();
        blast.DamageService = service;
        blast.Initialize();
        // Need a World3D for IntersectShape; use physics-less check by direct CollectBlastTargets and ApplyDamageToIndexForTest falloff.
        var collected = new List<BlastTarget>();
        Vector3 origin = blastField.GetBuildingPosition(0) + Vector3.Up * 1.5f;
        int ccount = blastField.CollectBlastTargets(blastBody, origin, 36f, collected, 32);
        Check(ccount >= 5, "blast collector finds multiple nearby buildings");
        int before0 = blastField.GetHealthForIndex(0);
        int before4 = blastField.GetHealthForIndex(4);
        blastField.ApplyDamageToIndexForTest(0, BlastResolver.BlastDamageAtDistance(120, 20, 0.5f, 36f), DamageType.Explosive, 500);
        blastField.ApplyDamageToIndexForTest(4, BlastResolver.BlastDamageAtDistance(120, 20, origin.DistanceTo(blastField.GetBuildingPosition(4) + Vector3.Up * 1.5f), 36f), DamageType.Explosive, 501);
        Check(blastField.GetHealthForIndex(0) < before0, "near blast damages building");
        Check(before4 - blastField.GetHealthForIndex(4) < before0 - blastField.GetHealthForIndex(0), "blast falloff applies by distance");

        // Reset.
        field.ResetAll();
        Check(field.DamagedCount == 0 && field.DestroyedCount == 0, "ResetAll restores damage state");
        Check(field.GetStageForIndex(0) == 0 && field.GetHealthForIndex(0) == 220, "ResetAll restores building 0");
        float topYReset = MaxY(faces, infos[2].FaceVertexStart, infos[2].FaceVertexCount);
        Check(Mathf.Abs(topYReset - VancouverMap.BuildingHeights[11]) < 0.05f, "ResetAll restores collision shape");
        Check(field.GetStageForIndex(2) == 0 && field.GetHealthForIndex(2) == 560, "ResetAll restores damaged building state");
        Check(field.PendingVisualCount == 0, "ResetAll clears visual queue");

        // Client replica application changes stage/health without resolving damage and is idempotent.
        int replicatedStage = -1;
        int replicatedIndex = -1;
        Action<int, int> onStage = (index, stage) => { replicatedIndex = index; replicatedStage = stage; };
        field.StageChanged += onStage;
        bool replicaChanged = field.ApplyReplicaStage(0, 1, 153);
        bool replicaRepeat = field.ApplyReplicaStage(0, 1, 153);
        field.StageChanged -= onStage;
        Check(replicaChanged && !replicaRepeat, "replica stage apply is idempotent");
        Check(field.GetStageForIndex(0) == 1 && field.GetHealthForIndex(0) == 132,
            "replica stage sets health bucket without material damage");
        Check(replicatedIndex == -1 && replicatedStage == -1,
            "client replica application does not echo a server stage event");
        field.ResetAll();

        // Stage-mesh prewarm: bounded incremental warm fills cache without creating stage nodes.
        CityBlockStageKit.ReleaseCaches();
        Check(CityBlockStageKit.CachedMeshCount == 0, "ReleaseCaches clears city stage mesh cache");
        long coldTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        CityBlockStageKit.GetMesh(0, 1);
        coldTicks = System.Diagnostics.Stopwatch.GetTimestamp() - coldTicks;
        long warmTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        CityBlockStageKit.GetMesh(0, 1);
        warmTicks = System.Diagnostics.Stopwatch.GetTimestamp() - warmTicks;
        double tickMs = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        GD.Print($"MEASURE: city_stage_mesh cold_ms={coldTicks * tickMs:F3} warm_ms={warmTicks * tickMs:F3} cached={CityBlockStageKit.CachedMeshCount}");
        CityBlockStageKit.ReleaseCaches();
        int target = field.DamageStageMeshTargetCount();
        Check(target == 36, "city damage-stage prewarm target is 36 (12 variants * 3 stages)");
        int totalBuilt = 0;
        int steps = 0;
        int safety = 0;
        while (!field.IsStageMeshCacheWarmed() && safety++ < 200)
        {
            int built = field.PrewarmStageMeshes(2);
            totalBuilt += built;
            steps++;
            Check(built <= 2, "city prewarm step is bounded");
            if (built == 0)
                break;
        }
        Check(field.IsStageMeshCacheWarmed(), "city prewarm warms all damage-stage meshes");
        Check(field.WarmedDamageStageMeshCount() == target, "city warmed damage-stage count matches target");
        Check(totalBuilt == target, "city prewarm builds exactly target mesh count");
        Check(steps > 1, "city prewarm completes incrementally across multiple steps");

        // Warmed first-hit path: no new mesh builds when damage triggers stage batch.
        int cachedBeforeHit = field.CachedStageMeshCount();
        field.ApplyDamageToIndexForTest(0, 50, DamageType.Explosive, 9000); // 60 dmg -> health 160/220 = stage 1
        field.DebugForceProcessVisualQueue(4);
        Check(field.GetStageForIndex(0) == 1, "warmed city first hit still reaches stage 1");
        Check(field.CachedStageMeshCount() == cachedBeforeHit, "warmed city hit does not build new stage meshes");
        field.ResetAll();
        Check(field.GetStageForIndex(0) == 0 && field.DamagedCount == 0, "ResetAll clears city damage state after warmed hit");
        Check(field.IsStageMeshCacheWarmed(), "ResetAll keeps warmed city mesh cache");
        CityBlockStageKit.ReleaseCaches();
        Check(CityBlockStageKit.CachedMeshCount == 0, "ReleaseCaches clears city stage mesh cache after warm");

        DamageService.UnregisterPointResolver(field);
        DamageService.UnregisterPointResolver(field2);
        DamageService.UnregisterPointResolver(blastField);

        blast.Free();
        service.Free();
        CityBlockStageKit.ReleaseCaches();
        collisionShape.Dispose();
        blastRoot.Free();
        root.Free();
    }

    private static MultiMesh MakeDetail(List<VancouverMap.Building> buildings, int index)
    {
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            InstanceCount = 1,
            Mesh = new BoxMesh { Size = Vector3.One }
        };
        VancouverMap.Building b = buildings[index];
        mm.SetInstanceTransform(0, new Transform3D(new Basis(Vector3.Up, b.Yaw), new Vector3(b.Position.X, 0.05f, b.Position.Y)));
        return mm;
    }

    private static void AppendBuildingCollision(List<VancouverMap.Building> buildings, List<Vector3> faces, List<VancouverMap.BuildingCollisionInfo> infos)
    {
        for (int i = 0; i < buildings.Count; i++)
        {
            VancouverMap.Building b = buildings[i];
            int start = faces.Count;
            float c = Mathf.Cos(b.Yaw);
            float s = Mathf.Sin(b.Yaw);
            Vector3 P(float x, float z) => new(b.Position.X + c * x + s * z, 0f, b.Position.Y - s * x + c * z);
            Vector3 a = P(-VancouverMap.BuildingCollisionHalfX, -VancouverMap.BuildingCollisionHalfZ);
            Vector3 bb = P(VancouverMap.BuildingCollisionHalfX, -VancouverMap.BuildingCollisionHalfZ);
            Vector3 cc = P(VancouverMap.BuildingCollisionHalfX, VancouverMap.BuildingCollisionHalfZ);
            Vector3 d = P(-VancouverMap.BuildingCollisionHalfX, VancouverMap.BuildingCollisionHalfZ);
            float h = VancouverMap.BuildingHeights[Mathf.Clamp(b.Model, 0, VancouverMap.BuildingHeights.Length - 1)];
            AddWall(faces, a, bb, h); AddWall(faces, bb, cc, h); AddWall(faces, cc, d, h); AddWall(faces, d, a, h);
            infos.Add(new VancouverMap.BuildingCollisionInfo(i, start, VancouverMap.BuildingCollisionVertexCount, h));
        }
    }

    private static void AddWall(List<Vector3> faces, Vector3 a, Vector3 b, float h)
    {
        Vector3 up = Vector3.Up * h;
        faces.Add(a); faces.Add(b); faces.Add(b + up);
        faces.Add(a); faces.Add(b + up); faces.Add(a + up);
    }

    private static float MaxY(Vector3[] faces, int start, int count)
    {
        float max = float.MinValue;
        for (int i = start; i < start + count && i < faces.Length; i++)
            if (faces[i].Y > max) max = faces[i].Y;
        return max;
    }

    private static CityBlockDestruction BuildBlastField(out StaticBody3D body, out ConcavePolygonShape3D shape, out List<Vector3> faces, out List<VancouverMap.Building> buildings)
    {
        buildings = new List<VancouverMap.Building>();
        for (int i = 0; i < 6; i++)
            buildings.Add(new VancouverMap.Building { Model = 0, Position = new Vector2(i * 10f, 0f), Yaw = 0f });
        faces = new List<Vector3>();
        var infos = new List<VancouverMap.BuildingCollisionInfo>();
        AppendBuildingCollision(buildings, faces, infos);
        shape = new ConcavePolygonShape3D { BackfaceCollision = true };
        shape.SetFaces(faces.ToArray());
        body = new StaticBody3D { Name = "BlastCollision" };
        body.AddChild(new CollisionShape3D { Shape = shape });
        var root = new Node3D();
        root.AddChild(body);
        var field = new CityBlockDestruction { Name = "BlastField" };
        root.AddChild(field);
        ((SceneTree)Engine.GetMainLoop()).Root.AddChild(root);
        field.Configure(body, shape, faces.ToArray(), infos, buildings, root);
        field.AssignDamageRootIds(920000);
        return field;
    }
}

