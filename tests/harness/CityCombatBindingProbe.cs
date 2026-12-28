using Godot;
using System.Collections.Generic;

/// <summary>Local proof of the city-building -> sparse break delta -> replica binding path.</summary>
public partial class CityCombatBindingProbe : RefCounted
{
    public string[] CheckCityCombatBinding()
    {
        var failures = new List<string>();
        void Check(bool ok, string label)
        {
            if (ok) GD.Print("PASS: " + label);
            else { GD.Print("FAIL: " + label); failures.Add(label); }
        }

        CityBlockDestruction serverField = BuildField(920000, out Node serverRoot, out ConcavePolygonShape3D serverShape);
        CityBlockDestruction clientField = BuildField(930000, out Node clientRoot, out ConcavePolygonShape3D clientShape);
        var serverBridge = new NetworkCombatBridge { Name = "ServerBridgeProbe" };
        var clientBridge = new NetworkCombatBridge { Name = "ClientBridgeProbe" };
        var serverBinding = new CityCombatBridgeBinding();
        var clientBinding = new CityCombatBridgeBinding();
        Check(serverBinding.TryBind(serverBridge, serverField), "binding subscribes to server city field");
        Check(clientBinding.TryBind(clientBridge, clientField), "binding subscribes to client city field");

        int dealt = serverField.DamageForTest(0, 300, 0, 1000); // ballistic 0.5 -> 150; 70/220 -> stage 2
        Check(dealt == 150 && serverField.GetStageForIndex(0) == 2, "server city hit reaches stage 2");
        Check(serverBridge.PendingBreakCount == 1, "server city stage change queues one external break delta");
        Check(clientBridge.PendingBreakCount == 0, "client binding does not echo a delta back to the server");

        var snapshot = serverBinding.BuildSnapshotEntries();
        Check(snapshot.Count == 1 && snapshot[0].ReceiverId == CityCombatBridgeBinding.ReceiverNamespace
            && snapshot[0].Index == 0 && snapshot[0].Stage == 2 && snapshot[0].Broken == false,
            "snapshot contains the damaged building namespace/index/stage");
        byte[] encoded = CombatBreakCodec.EncodeBatch(snapshot);
        var decoded = new List<CombatBreakEntry>();
        Check(encoded.Length <= NetworkCombatBridge.MaxEventBytes * 8 && CombatBreakCodec.TryDecodeBatch(encoded, decoded)
            && decoded.Count == 1 && decoded[0].ReceiverId == 1 && decoded[0].Index == 0 && decoded[0].Stage == 2,
            "external city entry round-trips through bounded break codec");

        CombatBreakEntry entry = decoded[0];
        clientBridge.InvokeExternalStageDeltaForTest(entry.ReceiverId, entry.Index, entry.Stage, entry.HealthBucket);
        Check(clientField.GetStageForIndex(0) == 2 && clientField.GetHealthForIndex(0) == serverField.GetHealthForIndex(0),
            "client binding applies replicated stage and health bucket without local damage");
        Check(clientBridge.PendingBreakCount == 0, "replicated client application stays non-authoritative");
        Check(clientField.PendingVisualCount == 1, "client replica queues one staged visual update");

        clientBridge.InvokeExternalStageDeltaForTest(2, 0, 3, 0);
        Check(clientField.GetStageForIndex(0) == 2, "unrelated receiver namespace is ignored");

        // Landmark receiver namespace uses the same sparse stream and snapshot builder.
        LandmarkDestruction serverLandmarks = BuildLandmarkField(950000, out Node landmarksServerRoot, out ConcavePolygonShape3D landmarksServerShape);
        LandmarkDestruction clientLandmarks = BuildLandmarkField(960000, out Node landmarksClientRoot, out ConcavePolygonShape3D landmarksClientShape);
        var landmarkServerBridge = new NetworkCombatBridge { Name = "LandmarkServerBridgeProbe" };
        var landmarkClientBridge = new NetworkCombatBridge { Name = "LandmarkClientBridgeProbe" };
        var landmarkServerBinding = new CityCombatBridgeBinding();
        var landmarkClientBinding = new CityCombatBridgeBinding();
        Check(landmarkServerBinding.TryBind(landmarkServerBridge, null, serverLandmarks), "binding accepts landmark-only field");
        Check(landmarkClientBinding.TryBind(landmarkClientBridge, null, clientLandmarks), "client binding subscribes to landmark field");
        int landmarkDealt = serverLandmarks.DamageForTest(0, 300, 0, 1001); // 180 HP, ballistic 0.5 -> 150 => stage 3
        Check(landmarkDealt == 150 && serverLandmarks.GetStageForIndex(0) == 3,
            "server landmark stage change fires through receiver path");
        Check(landmarkServerBridge.PendingBreakCount == 1, "server landmark stage change queues one external delta");
        var landmarkSnapshot = landmarkServerBinding.BuildSnapshotEntries();
        Check(landmarkSnapshot.Count == 1 && landmarkSnapshot[0].ReceiverId == CityCombatBridgeBinding.LandmarkReceiverNamespace
            && landmarkSnapshot[0].Index == 0 && landmarkSnapshot[0].Stage == 3 && landmarkSnapshot[0].Broken,
            "snapshot carries landmark namespace/index/stage");
        CombatBreakEntry landmarkEntry = landmarkSnapshot[0];
        landmarkClientBridge.InvokeExternalStageDeltaForTest(landmarkEntry.ReceiverId, landmarkEntry.Index,
            landmarkEntry.Stage, landmarkEntry.HealthBucket);
        Check(clientLandmarks.GetStageForIndex(0) == 3
            && clientLandmarks.GetHealthForIndex(0) == serverLandmarks.GetHealthForIndex(0),
            "client applies replicated landmark stage without local damage");

        landmarkServerBinding.Dispose();
        landmarkClientBinding.Dispose();
        landmarkServerBridge.Free();
        landmarkClientBridge.Free();
        LandmarkStageKit.ReleaseCaches();
        landmarksServerShape.Dispose();
        landmarksClientShape.Dispose();
        landmarksServerRoot.Free();
        landmarksClientRoot.Free();

        serverBinding.Dispose();
        clientBinding.Dispose();
        serverBridge.Free();
        clientBridge.Free();
        CityBlockStageKit.ReleaseCaches();
        serverShape.Dispose();
        clientShape.Dispose();
        serverRoot.Free();
        clientRoot.Free();
        if (failures.Count == 0)
            GD.Print("CityCombatBinding probe passed");
        return failures.ToArray();
    }

    private static CityBlockDestruction BuildField(int firstRootId, out Node root, out ConcavePolygonShape3D shape)
    {
        var buildings = new List<VancouverMap.Building>
        {
            new VancouverMap.Building { Model = 0, Position = new Vector2(0f, 0f), Yaw = 0f },
            new VancouverMap.Building { Model = 0, Position = new Vector2(20f, 0f), Yaw = 0f }
        };
        var faces = new List<Vector3>();
        var infos = new List<VancouverMap.BuildingCollisionInfo>();
        for (int i = 0; i < buildings.Count; i++)
        {
            VancouverMap.Building b = buildings[i];
            int start = faces.Count;
            float h = VancouverMap.BuildingHeights[b.Model];
            Vector3 a = new(b.Position.X - 4.95f, 0f, b.Position.Y - 4.75f);
            Vector3 bb = new(b.Position.X + 4.95f, 0f, b.Position.Y - 4.75f);
            Vector3 cc = new(b.Position.X + 4.95f, 0f, b.Position.Y + 4.75f);
            Vector3 d = new(b.Position.X - 4.95f, 0f, b.Position.Y + 4.75f);
            AddWall(faces, a, bb, h); AddWall(faces, bb, cc, h); AddWall(faces, cc, d, h); AddWall(faces, d, a, h);
            infos.Add(new VancouverMap.BuildingCollisionInfo(i, start, VancouverMap.BuildingCollisionVertexCount, h));
        }
        Vector3[] faceArray = faces.ToArray();
        shape = new ConcavePolygonShape3D { BackfaceCollision = true };
        shape.SetFaces(faceArray);
        var body = new StaticBody3D { Name = "CityProbeCollision" };
        body.AddChild(new CollisionShape3D { Name = "IslandGeometry", Shape = shape });
        root = new Node3D { Name = $"CityBindingProbe_{firstRootId}" };
        root.AddChild(body);
        var field = new CityBlockDestruction { Name = "CityBlockDestruction" };
        root.AddChild(field);
        ((SceneTree)Engine.GetMainLoop()).Root.AddChild(root);
        field.Configure(body, shape, faceArray, infos, buildings, root);
        field.AssignDamageRootIds(firstRootId);
        return field;
    }

    private static LandmarkDestruction BuildLandmarkField(int firstRootId, out Node root, out ConcavePolygonShape3D shape)
    {
        const float hx = 2.0f, hz = 2.0f, height = 8.0f;
        var faces = new Vector3[LandmarkDestruction.CollisionVertexCount];
        LandmarkDestruction.BuildBoxWalls(faces, 0, Vector3.Zero, 0f, hx, hz, height);
        shape = new ConcavePolygonShape3D { BackfaceCollision = true };
        shape.SetFaces(faces);
        var body = new StaticBody3D { Name = "LandmarkProbeCollision" };
        body.AddChild(new CollisionShape3D { Name = "LandmarkGeometry", Shape = shape });
        root = new Node3D { Name = $"LandmarkBindingProbe_{firstRootId}" };
        root.AddChild(body);
        var field = new LandmarkDestruction { Name = "LandmarkDestruction" };
        root.AddChild(field);
        ((SceneTree)Engine.GetMainLoop()).Root.AddChild(root);
        field.Configure(body, shape, faces, root);
        field.AddLandmark(0, "steam_clock", Vector3.Zero, 0f, new Aabb(-hx, 0f, -hz, hx * 2f, height, hz * 2f), null);
        field.AssignDamageRootIds(firstRootId);
        return field;
    }

    private static void AddWall(List<Vector3> faces, Vector3 a, Vector3 b, float h)
    {
        Vector3 up = Vector3.Up * h;
        faces.Add(a); faces.Add(b); faces.Add(b + up);
        faces.Add(a); faces.Add(b + up); faces.Add(a + up);
    }
}
