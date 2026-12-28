using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class TrackBuilder
{
    /// <summary>
    /// Downtown Vancouver geography compiled from OpenStreetMap. The peninsula
    /// is the landmass; roads are real ribbons, while buildings reuse the
    /// existing CityBlockKit at native scale. Buildings/roof props/palms/lights
    /// share a handful of MultiMeshes and all building/shore collisions merge
    /// into one static concave shape, keeping the 2.7 km island inexpensive.
    /// </summary>
    private void BuildDowntownVancouver()
    {
        _vancouverMap = VancouverMap.Load();
        _openCities = null;
        try
        {
            _openCities = OpenCitiesVancouver.Load();
        }
        catch (Exception ex)
        {
            GD.PushWarning($"OpenCities Vancouver assets unavailable; using procedural map fallback: {ex.Message}");
        }
        OpenCitiesVancouver openCities = _openCities;
        CreateMaterials();
        MaxHalfX = _vancouverMap.Width * 0.5f;
        MaxHalfZ = _vancouverMap.Depth * 0.5f;
        _intersectionPositions.Clear();
        foreach (int node in _vancouverMap.Intersections)
            _intersectionPositions.Add(_vancouverMap.Nodes[node]);

        if (GetNodeOrNull<CsgBox3D>("../Ground") is { } ground)
        {
            ground.Size = new Vector3(_vancouverMap.Width + 3600f, 1f, _vancouverMap.Depth + 3600f);
            ground.Position = new Vector3(0f, -0.5f, 0f);
            if (openCities != null)
            {
                // Keep the CSG collision floor at y=0 for kart physics, but
                // make its visual surface transparent. OpenCities land/water
                // polygons supply the visible floor; at 840 m the CSG top and
                // the flat map layers otherwise lose their depth separation in
                // the depth buffer and flicker between water and land colors.
                ground.Material = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    AlbedoColor = new Color(0f, 0f, 0f, 0f),
                    CullMode = BaseMaterial3D.CullModeEnum.Disabled
                };
                ground.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            }
        }

        BuildCityKit();
        _vancouverRoadMaterial = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://assets/shader/vancouver_road.gdshader")
        };
        SurfaceDetail.Vancouver.Bind(_vancouverRoadMaterial);
        _vancouverRoadMaterial.SetShaderParameter("road_grain", GD.Load<Texture2D>("res://assets/shader/road_grain.res"));
        _vancouverRoadMaterial.SetShaderParameter("daylight", 0f);
        _vancouverRoadMaterial.SetShaderParameter("rainfall", 0f);

        WaterMaterial = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://assets/shader/vancouver_water.gdshader")
        };
        WaterMaterial.SetShaderParameter("motion", AccessibilitySettings.ReducedMotion ? 0f : 1f);
        _vancouverWater = new MeshInstance3D
        {
            Name = "DowntownVancouverWater",
            Mesh = new PlaneMesh { Size = new Vector2(_vancouverMap.Width + 4200f, _vancouverMap.Depth + 4200f) },
            MaterialOverride = WaterMaterial,
            // Match the imported sea level for reflection parallax. The water
            // shader biases only this fill behind land at aerial distances.
            Position = new Vector3(0f, .036f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_vancouverWater);
        IndexShoreline(_vancouverMap.Boundary);

        _openCitiesFacadeMaterial = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://assets/shader/opencities_facade.gdshader")
        };
        // Same axes as tools/bake_cab_walls.py. Cut only the three driveways
        // through the imported ground floors, preserving the buildings above.
        var lanes = new Vector4[3];
        for (int i = 0; i < Mathf.Min(lanes.Length, _vancouverMap.RepairBays.Count); i++)
        {
            var bay = _vancouverMap.RepairBays[i];
            lanes[i] = new Vector4(bay.Position.X, bay.Position.Y, Mathf.Sin(bay.Yaw), Mathf.Cos(bay.Yaw));
        }
        _serviceFacadeMaterial = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://assets/shader/opencities_service.gdshader")
        };
        SurfaceDetail.Plaster.Bind(_openCitiesFacadeMaterial);
        SurfaceDetail.Plaster.Bind(_serviceFacadeMaterial);
        _serviceFacadeMaterial.SetShaderParameter("service_lanes", lanes);
        _openCitiesTreeMaterial = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://assets/shader/opencities_tree.gdshader")
        };
        _openCitiesGroundMaterials.Clear();

        ArrayMesh landMesh = null;
        ArrayMesh roadMesh = null;
        if (openCities != null)
        {
            // OpenCities polygons replace the old island fill and ribbons as
            // the primary visual map while the existing road graph remains
            // the routing authority. Ground-level walls follow the near mesh.
            if (openCities.GetLayer("water") is { } waterLayer)
            {
                var waterMesh = openCities.BuildPositionMesh(waterLayer, "OpenCitiesWater");
                AddChild(new MeshInstance3D
                {
                    Name = "OpenCitiesWater",
                    Mesh = waterMesh,
                    MaterialOverride = WaterMaterial,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                });
            }
            if (openCities.GetLayer("land") is { } landLayer)
                landMesh = openCities.BuildPositionMesh(landLayer, "DowntownVancouverLand");
            roadMesh = openCities.BuildRoadMesh();
        }

        if (landMesh == null)
            landMesh = _vancouverMap.BuildLandMesh();
        ShaderMaterial landMaterial = openCities != null
            ? OpenCitiesGroundMaterial(SurfaceDetail.Sidewalk, new Color(.165f, .185f, .305f), new Color(.24f, .25f, .38f), .38f, .16f, 1f, 1f)
            : SurfaceDetail.Sidewalk.Finish("vancouver_ground");
        AddChild(new MeshInstance3D
        {
            Name = "DowntownVancouverLand",
            Mesh = landMesh,
            MaterialOverride = landMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        if (openCities != null)
        {
            AddOpenCitiesGroundLayer(openCities, SurfaceDetail.Turf, "green", "OpenCitiesGreen",
                new Color(.06f, .16f, .105f), new Color(.16f, .28f, .16f), .62f, .04f, 0f, 0f);
            AddOpenCitiesGroundLayer(openCities, SurfaceDetail.Deck, "piers", "OpenCitiesPiers",
                new Color(.30f, .27f, .24f), new Color(.42f, .36f, .29f), .48f, .08f, 1f, 0f);
        }
        roadMesh ??= _vancouverMap.BuildRoadMesh();
        AddChild(new MeshInstance3D
        {
            Name = "DowntownVancouverRoads",
            Mesh = roadMesh,
            MaterialOverride = _vancouverRoadMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        // OpenCities footprints, rooftop parts and landmark models replace the
        // procedural kit boxes. The old multi-mesh path remains below as a
        // resilient fallback when the baked OpenCities files are unavailable.
        Dictionary<(int X, int Z, int Model), List<int>> buildingIndexGroups = null;
        Dictionary<(int X, int Z, int Model), MultiMeshInstance3D> detailedBatches = null;
        Dictionary<(int X, int Z), MultiMeshInstance3D> proxyBatches = null;
        Dictionary<(int X, int Z), List<int>> proxyGroups = null;
        if (openCities != null)
        {
            AddOpenCitiesBuildings(openCities);
        }
        else
        {
        // Spatial chunks keep the 2.7 km city dense nearby without submitting
        // all four million building vertices every frame. Godot measures a
        // MultiMesh visibility range to its AABB, so each 384 m cell owns both
        // a detailed set and a matching cheap far proxy; the two sets swap at
        // the same distance and no chunk is ever absent from the skyline.
        var buildingGroups = new Dictionary<(int X, int Z, int Model), List<Transform3D>>();
        buildingIndexGroups = new Dictionary<(int X, int Z, int Model), List<int>>();
        for (int buildingIndex = 0; buildingIndex < _vancouverMap.Buildings.Count; buildingIndex++)
        {
            VancouverMap.Building building = _vancouverMap.Buildings[buildingIndex];
            int model = Mathf.Clamp(building.Model, 0, _buildingMeshes.Length - 1);
            int cx = Mathf.FloorToInt((building.Position.X + MaxHalfX) / VancouverMap.GridChunkMeters);
            int cz = Mathf.FloorToInt((building.Position.Y + MaxHalfZ) / VancouverMap.GridChunkMeters);
            var key = (cx, cz, model);
            if (!buildingGroups.TryGetValue(key, out List<Transform3D> group))
            {
                buildingGroups[key] = group = new List<Transform3D>();
                buildingIndexGroups[key] = new List<int>();
            }
            group.Add(new Transform3D(new Basis(Vector3.Up, building.Yaw),
                new Vector3(building.Position.X, 0f, building.Position.Y)));
            buildingIndexGroups[key].Add(buildingIndex);
        }
        detailedBatches = new Dictionary<(int X, int Z, int Model), MultiMeshInstance3D>();
        foreach (var entry in buildingGroups)
        {
            var key = entry.Key;
            AddOpenWorldBatch($"CityBlock{key.Model:00}_{key.X:00}_{key.Z:00}", entry.Value,
                _facadeFinish, _buildingMeshes[key.Model], 420f);
            if (GetChild(GetChildCount() - 1) is MultiMeshInstance3D detailed)
                detailedBatches[key] = detailed;
        }

        // Twelve-triangle distant proxies, one MultiMesh per cell. They carry
        // pastel silhouettes at the real building positions for aerials and
        // long sightlines; detailed chunks own the nearby hero range.
        float[] proxyHeights = { 12f, 15f, 12.5f, 15f, 20f, 20f, 23f, 26f, 33f, 36f, 27f, 30f };
        Color[] proxyColours =
        {
            new(.88f,.62f,.68f), new(.60f,.82f,.78f), new(.88f,.68f,.54f), new(.72f,.66f,.88f),
            new(.58f,.84f,.80f), new(.88f,.58f,.66f), new(.86f,.68f,.54f), new(.70f,.64f,.87f),
            new(.56f,.82f,.80f), new(.88f,.58f,.68f), new(.86f,.66f,.52f), new(.68f,.62f,.86f)
        };
        proxyGroups = new Dictionary<(int X, int Z), List<int>>();
        for (int i = 0; i < _vancouverMap.Buildings.Count; i++)
        {
            VancouverMap.Building b = _vancouverMap.Buildings[i];
            var key = (Mathf.FloorToInt((b.Position.X + MaxHalfX) / VancouverMap.GridChunkMeters),
                Mathf.FloorToInt((b.Position.Y + MaxHalfZ) / VancouverMap.GridChunkMeters));
            if (!proxyGroups.TryGetValue(key, out List<int> group))
                proxyGroups[key] = group = new List<int>();
            group.Add(i);
        }
        Mesh proxyBox = FarBuildingProxyMesh();
        var proxyMaterial = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
        proxyBatches = new Dictionary<(int X, int Z), MultiMeshInstance3D>();
        foreach (var entry in proxyGroups)
        {
            var key = entry.Key;
            var proxy = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                InstanceCount = entry.Value.Count,
                Mesh = proxyBox
            };
            for (int j = 0; j < entry.Value.Count; j++)
            {
                VancouverMap.Building b = _vancouverMap.Buildings[entry.Value[j]];
                int model = Mathf.Clamp(b.Model, 0, proxyHeights.Length - 1);
                float height = proxyHeights[model];
                Basis basis = new Basis(Vector3.Up, b.Yaw) * Basis.FromScale(new Vector3(10.0f, height, 9.2f));
                proxy.SetInstanceTransform(j, new Transform3D(basis, new Vector3(b.Position.X, height * 0.5f, b.Position.Y)));
                proxy.SetInstanceColor(j, proxyColours[model]);
            }
            var proxyNode = new MultiMeshInstance3D
            {
                Name = $"VancouverFarBuildings_{key.X:00}_{key.Z:00}",
                Multimesh = proxy,
                MaterialOverride = proxyMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                VisibilityRangeBegin = 420f,
                VisibilityRangeBeginMargin = 60f,
                VisibilityRangeEnd = 2800f,
                VisibilityRangeEndMargin = 260f
            };
            AddChild(proxyNode);
            proxyBatches[key] = proxyNode;
        }
        }

        // Rooftop props are tiny (about 340 instances total), so keep them in
        // six full-map batches instead of adding another swarm of chunk nodes.
        if (openCities == null)
        {
            var propGroups = new List<Transform3D>[_decorationMeshes.Length];
            for (int i = 0; i < propGroups.Length; i++) propGroups[i] = new();
            foreach (VancouverMap.Prop prop in _vancouverMap.Props)
            {
                int model = Mathf.Clamp(prop.Model, 0, _decorationMeshes.Length - 1);
                propGroups[model].Add(new Transform3D(new Basis(Vector3.Up, prop.Yaw), prop.Position));
            }
            for (int i = 0; i < propGroups.Length; i++)
            {
                if (propGroups[i].Count > 0)
                    AddInstancedBatch($"Roof{i:00}", propGroups[i], _facadeFinish, _decorationMeshes[i], false);
            }
        }

        if (_vancouverMap.Palms.Count > 0)
        {
            var palmGroups = new Dictionary<(int X, int Z), List<Transform3D>>();
            foreach (VancouverMap.Palm palm in _vancouverMap.Palms)
            {
                int cx = Mathf.FloorToInt((palm.Position.X + MaxHalfX) / VancouverMap.GridChunkMeters);
                int cz = Mathf.FloorToInt((palm.Position.Y + MaxHalfZ) / VancouverMap.GridChunkMeters);
                var key = (cx, cz);
                if (!palmGroups.TryGetValue(key, out List<Transform3D> group))
                    palmGroups[key] = group = new List<Transform3D>();
                var basis = new Basis(Vector3.Up, palm.Yaw) * Basis.FromScale(Vector3.One * palm.Scale);
                group.Add(new Transform3D(basis, new Vector3(palm.Position.X, 0.074f, palm.Position.Y)));
            }
            foreach (var entry in palmGroups)
            {
                var key = entry.Key;
                var tile = new Aabb(new Vector3(key.X * VancouverMap.GridChunkMeters - MaxHalfX, 0f,
                    key.Z * VancouverMap.GridChunkMeters - MaxHalfZ),
                    new Vector3(VancouverMap.GridChunkMeters, 26f, VancouverMap.GridChunkMeters));
                MultiMeshInstance3D palmBand = DistantSkyline.AddPalmBand(this,
                    $"VancouverPalms_{key.X:00}_{key.Z:00}", entry.Value, tile);
                if (palmBand != null)
                {
                    palmBand.VisibilityRangeEnd = 420f;
                    palmBand.VisibilityRangeEndMargin = 60f;
                }
            }
        }

        if (openCities != null)
            AddOpenCitiesTrees(openCities);

        if (_vancouverMap.Crowds.Count > 0)
        {
            var crowdGroups = new List<Transform3D>[3];
            for (int i = 0; i < crowdGroups.Length; i++) crowdGroups[i] = new List<Transform3D>();
            foreach (VancouverMap.Crowd crowd in _vancouverMap.Crowds)
            {
                int variant = Mathf.Clamp(crowd.Variant, 0, 2);
                crowdGroups[variant].Add(new Transform3D(new Basis(Vector3.Up, crowd.Yaw),
                    new Vector3(crowd.Position.X, 0.074f, crowd.Position.Y)));
            }
            for (int i = 0; i < crowdGroups.Length; i++)
            {
                if (crowdGroups[i].Count > 0)
                {
                    var person = CrowdBody.Bystander(i);
                    AddInstancedBatch($"VancouverCrowd{i}", crowdGroups[i], person.material, person.mesh, false);
                }
            }
        }

        var lighting = new BoulevardLighting(new Vector2(-MaxHalfX, -MaxHalfZ),
            new Vector2(MaxHalfX * 2f, MaxHalfZ * 2f), _vancouverMap.Lights.Count);
        var poleGroups = new Dictionary<(int X, int Z), List<Transform3D>>();
        var headGroups = new Dictionary<(int X, int Z), List<Transform3D>>();
        var altHeadGroups = new Dictionary<(int X, int Z), List<Transform3D>>();
        Vector3 poleSize = new(0.22f, 5.2f, 0.22f);
        Vector3 headSize = new(1.1f, 0.3f, 0.55f);
        for (int i = 0; i < _vancouverMap.Lights.Count; i++)
        {
            VancouverMap.Lamp lamp = _vancouverMap.Lights[i];
            Vector3 position = new(lamp.Position.X, 0f, lamp.Position.Y);
            Vector3 forward = new(lamp.Forward.X, 0f, lamp.Forward.Y);
            if (forward.LengthSquared() < 0.01f) forward = Vector3.Forward;
            forward = forward.Normalized();
            Vector3 right = Vector3.Up.Cross(forward).Normalized();
            Basis basis = new Basis(right, Vector3.Up, forward).Orthonormalized();
            int cx = Mathf.FloorToInt((lamp.Position.X + MaxHalfX) / VancouverMap.GridChunkMeters);
            int cz = Mathf.FloorToInt((lamp.Position.Y + MaxHalfZ) / VancouverMap.GridChunkMeters);
            var key = (cx, cz);
            if (!poleGroups.TryGetValue(key, out List<Transform3D> poleGroup))
            {
                poleGroups[key] = poleGroup = new List<Transform3D>();
                headGroups[key] = new List<Transform3D>();
                altHeadGroups[key] = new List<Transform3D>();
            }
            poleGroup.Add(new Transform3D(new Basis(basis.X * poleSize.X, basis.Y * poleSize.Y, basis.Z * poleSize.Z), position + Vector3.Up * 2.6f));
            Transform3D head = new(new Basis(basis.X * headSize.X, basis.Y * headSize.Y, basis.Z * headSize.Z), position + Vector3.Up * 5.35f + forward * 0.85f);
            if (i % 3 == 0)
                altHeadGroups[key].Add(head);
            else
                headGroups[key].Add(head);
            Color lampColor = ((i + lamp.Palette) % 3) switch
            {
                0 => new Color(1.0f, 0.72f, 0.36f),
                1 => new Color(0.12f, 0.86f, 0.98f),
                _ => new Color(1.0f, 0.22f, 0.58f)
            };
            lighting.Lamp(i, head.Origin, forward, lampColor, TrackLightEnergy * (i % 3 == 0 ? 0.82f : 1f), TrackLightRange);
        }
        foreach (var entry in poleGroups)
        {
            var key = entry.Key;
            AddOpenWorldBatch($"TrackLightPole_{key.X:00}_{key.Z:00}", entry.Value, _lightPoleMaterial, null, 420f);
            if (headGroups[key].Count > 0)
                AddOpenWorldBatch($"TrackLightHead_{key.X:00}_{key.Z:00}", headGroups[key], _lightHeadMaterial, null, 420f);
            if (altHeadGroups[key].Count > 0)
                AddOpenWorldBatch($"TrackLightHeadAlt_{key.X:00}_{key.Z:00}", altHeadGroups[key], _lightHeadAltMaterial, null, 420f);
        }
        lighting.Finish(this, _vancouverRoadMaterial, _vancouverRoadMaterial);
        FlushInstancedBatches();

        _landmarkMaterial ??= new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            AlbedoColor = Colors.White
        };

        var landmarkNodes = new List<MeshInstance3D>(_vancouverMap.Landmarks.Count);
        var landmarkAabbs = new List<Aabb>(_vancouverMap.Landmarks.Count);
        foreach (VancouverMap.Landmark landmark in _vancouverMap.Landmarks)
        {
            // Canada Place, BC Place and Science World now come from the
            // OpenCities landmark models. Keep their named position anchors
            // for cameras/minimap lookup without drawing a duplicate mesh.
            bool bakedByOpenCities = openCities != null &&
                (landmark.Kind == "canada_place" || landmark.Kind == "bc_place" || landmark.Kind == "science_world");
            ArrayMesh proceduralMesh = VancouverLandmarks.Build(landmark.Kind);
            Aabb bounds = proceduralMesh.GetAabb();
            var node = new MeshInstance3D
            {
                Name = $"Landmark_{landmark.Kind}",
                Mesh = bakedByOpenCities ? null : proceduralMesh,
                MaterialOverride = bakedByOpenCities ? null : _landmarkMaterial,
                Position = new Vector3(landmark.Position.X, 0f, landmark.Position.Y),
                Rotation = Vector3.Up * landmark.Yaw,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            AddChild(node);
            landmarkNodes.Add(node);
            landmarkAabbs.Add(bounds);
        }

        for (int i = 0; i < _vancouverMap.RepairBays.Count; i++)
        {
            VancouverMap.RepairBay bay = _vancouverMap.RepairBays[i];
            var shop = new RepairShop
            {
                Name = $"RepairShop_Vancouver_{i:00}",
                Position = new Vector3(bay.Position.X, 0f, bay.Position.Y),
                Rotation = Vector3.Up * bay.Yaw,
                LaneWidth = 6.0f,
                DrivewayLength = 24.0f,
                GroundLift = 0.032f
            };
            _repairShops.Add(shop);
            AddChild(shop);
        }
        GenerateVancouverStreetSigns();
        ForegroundFraming.AddVancouver(this, _vancouverMap);

        VancouverStreetDetail.Result streetDetail = VancouverStreetDetail.Build(this, _vancouverMap, _vancouverMap.RepairBays);
        _vancouverStreetDetailMaterial = streetDetail.Material;
        BurrardFrontage.Build(this, streetDetail.Material);
        WaterfrontDetail.Build(this, streetDetail.Material);
        var walkers = new SidewalkLife { Name = "FootTraffic" };
        AddChild(walkers);
        walkers.Build();
        GD.Print($"TrackBuilder: Vancouver street detail: {streetDetail.TriangleCount} tris ({streetDetail.CurbTriangleCount} curb + {streetDetail.CrosswalkTriangleCount} crosswalk), {streetDetail.DrawCalls} draw calls, {streetDetail.MaterialCount} material, nodes [{string.Join(", ", streetDetail.NodeNames)}], crosswalk intersections {streetDetail.CrosswalkIntersectionCount}/{_vancouverMap.Intersections.Count}, bars {streetDetail.CrosswalkBarCount}, skipped {streetDetail.SkippedIntersections}, repair-bay gaps {streetDetail.RepairBayGapSkips}.");

        var collisionTriangles = new List<Vector3>((openCities?.CabWalls.Length / 4 ?? _vancouverMap.Buildings.Count * 4) * 6 + _vancouverMap.Boundary.Count * 6);
        List<VancouverMap.BuildingCollisionInfo> collisionInfos = openCities == null
            ? new List<VancouverMap.BuildingCollisionInfo>(_vancouverMap.Buildings.Count)
            : null;
        if (collisionInfos != null)
            _vancouverMap.AppendCollisionTriangles(collisionTriangles, collisionInfos);
        else
            _vancouverMap.AppendCollisionTriangles(collisionTriangles, openCities);
        var collisionShape = new ConcavePolygonShape3D { BackfaceCollision = true };
        Vector3[] collisionFaces = collisionTriangles.ToArray();
        collisionShape.SetFaces(collisionFaces);
        var collisionBody = new StaticBody3D
        {
            Name = "VancouverCollision",
            CollisionLayer = 1,
            CollisionMask = 0
        };
        collisionBody.AddChild(new CollisionShape3D { Name = "IslandGeometry", Shape = collisionShape });
        AddChild(collisionBody);

        _cityBlockDestruction?.QueueFree();
        _cityBlockDestruction = null;
        if (openCities == null && collisionInfos != null)
        {
            _cityBlockDestruction = new CityBlockDestruction { Name = "CityBlockDestruction" };
            AddChild(_cityBlockDestruction);
            _cityBlockDestruction.Configure(collisionBody, collisionShape, collisionFaces, collisionInfos,
                _vancouverMap.Buildings, this);
            _cityBlockDestruction.AssignDamageRootIds(900000);
            if (detailedBatches != null && buildingIndexGroups != null)
            {
                foreach (var entry in detailedBatches)
                    if (buildingIndexGroups.TryGetValue(entry.Key, out List<int> indices))
                        _cityBlockDestruction.RegisterDetailedGroup(entry.Key.Model, entry.Value, indices);
            }
            if (proxyBatches != null && proxyGroups != null)
            {
                foreach (var entry in proxyBatches)
                    if (proxyGroups.TryGetValue(entry.Key, out List<int> indices))
                        _cityBlockDestruction.RegisterProxyGroup(entry.Value, indices);
            }
            _cityBlockDestruction.SetStageBatchMaterial(_facadeFinish);
        }

        // Landmark collision is a separate body so city and landmark resolvers can both run.
        var landmarkCollisionFaces = new Vector3[_vancouverMap.Landmarks.Count * LandmarkDestruction.CollisionVertexCount];
        for (int i = 0; i < _vancouverMap.Landmarks.Count; i++)
        {
            VancouverMap.Landmark lm = _vancouverMap.Landmarks[i];
            Aabb aabb = i < landmarkAabbs.Count ? landmarkAabbs[i] : default;
            Vector3 size = aabb.Size;
            Vector3 center = aabb.Position + size * 0.5f;
            float halfX = Mathf.Max(0.5f, size.X * 0.5f + 0.15f);
            float halfZ = Mathf.Max(0.5f, size.Z * 0.5f + 0.15f);
            float fullHeight = Mathf.Max(1.0f, aabb.Position.Y + size.Y);
            Vector3 worldCenter = LandmarkDestruction.LocalToWorld(new Vector3(lm.Position.X, 0f, lm.Position.Y), lm.Yaw, center);
            LandmarkDestruction.BuildBoxWalls(landmarkCollisionFaces, i * LandmarkDestruction.CollisionVertexCount, worldCenter, lm.Yaw, halfX, halfZ, fullHeight);
        }
        var landmarkCollisionShape = new ConcavePolygonShape3D { BackfaceCollision = true };
        landmarkCollisionShape.SetFaces(landmarkCollisionFaces);
        var landmarkCollisionBody = new StaticBody3D
        {
            Name = "LandmarkCollision",
            CollisionLayer = 1,
            CollisionMask = 0
        };
        landmarkCollisionBody.AddChild(new CollisionShape3D { Name = "LandmarkGeometry", Shape = landmarkCollisionShape });
        AddChild(landmarkCollisionBody);

        _landmarkDestruction?.QueueFree();
        _landmarkDestruction = new LandmarkDestruction { Name = "LandmarkDestruction" };
        AddChild(_landmarkDestruction);
        _landmarkDestruction.Configure(landmarkCollisionBody, landmarkCollisionShape, landmarkCollisionFaces, this);
        for (int i = 0; i < _vancouverMap.Landmarks.Count; i++)
        {
            VancouverMap.Landmark lm = _vancouverMap.Landmarks[i];
            _landmarkDestruction.AddLandmark(i, lm.Kind, new Vector3(lm.Position.X, 0f, lm.Position.Y), lm.Yaw,
                i < landmarkAabbs.Count ? landmarkAabbs[i] : default,
                i < landmarkNodes.Count ? landmarkNodes[i] : null);
        }
        _landmarkDestruction.AssignDamageRootIds(950000);
        _landmarkDestruction.SetStageBatchMaterial(_landmarkMaterial);
        _stagePrewarmPending = true;
        ProcessMode = ProcessModeEnum.Always;
        SetPhysicsProcess(true);

        if (GetParent()?.GetNodeOrNull<Node3D>("Kart") is { } kart)
            kart.GlobalTransform = _vancouverMap.GetSpawnTransform();
        string buildingSource = openCities != null
            ? $"OpenCities visuals ({openCities.NearBatchCount} near + {openCities.FarBatchCount} far chunks, " +
              $"{openCities.NearTriangleCount + openCities.FarTriangleCount} visual triangles, {openCities.TreeCount} street-tree records)"
            : $"{_vancouverMap.Buildings.Count} procedural buildings, {_vancouverMap.Props.Count} roof props";
        GD.Print($"TrackBuilder: Downtown Vancouver loaded: {_vancouverMap.Roads.Count} gameplay roads, " +
            $"{buildingSource}, {_vancouverMap.Palms.Count} palms, {_vancouverMap.Lights.Count} lamps, " +
            $"{_intersectionPositions.Count} intersections, {collisionTriangles.Count / 3} collision triangles.");
    }

    // Index the peninsula itself. The imported water mesh contains disjoint
    // patches and misses most of the open harbor in front of Canada Place.
    private readonly HashSet<Vector2I> _waterCells = new();
    private static Vector2I WaterCell(Vector2 p)
        => new(Mathf.FloorToInt(p.X / 32f), Mathf.FloorToInt(p.Y / 32f));

    private void IndexShoreline(List<Vector2> boundary)
    {
        _waterCells.Clear();
        for (int segment = 0; segment < boundary.Count; segment++)
        {
            Vector2 a = boundary[segment], b = boundary[(segment + 1) % boundary.Count];
            int steps = Mathf.Max(1, Mathf.CeilToInt(a.DistanceTo(b) / 16f));
            for (int i = 0; i <= steps; i++)
            {
                Vector2I cell = WaterCell(a.Lerp(b, i / (float)steps));
                for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++)
                    _waterCells.Add(cell + new Vector2I(x, z));
            }
        }
    }

    private void AddOpenCitiesBuildings(OpenCitiesVancouver openCities)
    {
        foreach (OpenCitiesVancouver.BuildingBatch batch in openCities.BuildBuildingMeshes())
        {
            // Restrict fragment discard to batches touching a driveway so
            // ordinary blocks can retain early depth rejection.
            var bounds = new Rect2(batch.Min.X, batch.Min.Z,
                batch.Max.X - batch.Min.X, batch.Max.Z - batch.Min.Z).Grow(26f);
            bool service = _vancouverMap.RepairBays.Exists(bay => bounds.HasPoint(bay.Position));
            bool far = string.Equals(batch.Lod, "far", StringComparison.OrdinalIgnoreCase);
            AddChild(new MeshInstance3D
            {
                Name = $"OpenCities{(far ? "Far" : "Near")}_{batch.Name}",
                Mesh = batch.Mesh,
                MaterialOverride = service ? _serviceFacadeMaterial : _openCitiesFacadeMaterial,
                Layers = 1u | WaterReflection.Layer,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                PhysicsInterpolationMode = Node.PhysicsInterpolationModeEnum.Off
            });
        }
    }

    private ShaderMaterial OpenCitiesGroundMaterial(SurfaceDetail detail, Color baseColor, Color accentColor, float variation, float wetness,
        float paving, float inlay)
    {
        var material = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://assets/shader/opencities_ground.gdshader")
        };
        detail.Bind(material);
        material.SetShaderParameter("base_color", baseColor);
        material.SetShaderParameter("accent_color", accentColor);
        material.SetShaderParameter("variation", variation);
        material.SetShaderParameter("wetness", wetness);
        material.SetShaderParameter("paving", paving);
        material.SetShaderParameter("inlay", inlay);
        _openCitiesGroundMaterials.Add(material);
        return material;
    }

    private void AddOpenCitiesGroundLayer(OpenCitiesVancouver openCities, SurfaceDetail detail, string layerKey, string nodeName,
        Color baseColor, Color accentColor, float variation, float wetness, float paving, float inlay)
    {
        OpenCitiesVancouver.LayerInfo layer = openCities.GetLayer(layerKey);
        if (layer == null || layer.VertexCount < 3)
            return;
        AddChild(new MeshInstance3D
        {
            Name = nodeName,
            Mesh = openCities.BuildPositionMesh(layer, nodeName),
            MaterialOverride = OpenCitiesGroundMaterial(detail, baseColor, accentColor, variation, wetness, paving, inlay),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            PhysicsInterpolationMode = Node.PhysicsInterpolationModeEnum.Off
        });
    }

    private void AddOpenCitiesTrees(OpenCitiesVancouver openCities)
    {
        OpenCitiesVancouver.TreeRecord[] records = openCities.BuildTreeRecords();
        if (records.Length == 0)
            return;
        // Variant 0 is palm-like. The hand-placed Vancouver palm bands already
        // own that silhouette, so the baked street-tree records contribute the
        // broadleaf and conifer species that were previously missing.
        var groups = new Dictionary<(int X, int Z, int Variant), List<Transform3D>>();
        for (int i = 0; i < records.Length; i++)
        {
            OpenCitiesVancouver.TreeRecord tree = records[i];
            int variant = tree.Variant;
            if (variant != 1 && variant != 2)
                continue;
            if (Mathf.Abs(tree.X) > MaxHalfX + 320f || Mathf.Abs(tree.Z) > MaxHalfZ + 320f)
                continue;
            bool nearRepair = false;
            foreach (VancouverMap.RepairBay bay in _vancouverMap.RepairBays)
            {
                float dx = tree.X - bay.Position.X, dz = tree.Z - bay.Position.Y;
                if (dx * dx + dz * dz < 18f * 18f)
                {
                    nearRepair = true;
                    break;
                }
            }
            if (nearRepair)
                continue;
            // Keep the planted palm silhouettes clear along the opening block.
            if (Mathf.Abs(tree.X + 12f) < 54f && Mathf.Abs(tree.Z + 371f) < 54f &&
                _vancouverMap.Palms.Exists(p => p.Position.DistanceSquaredTo(new Vector2(tree.X, tree.Z)) < 25f))
                continue;
            int cx = Mathf.FloorToInt((tree.X + MaxHalfX) / VancouverMap.GridChunkMeters);
            int cz = Mathf.FloorToInt((tree.Z + MaxHalfZ) / VancouverMap.GridChunkMeters);
            var key = (cx, cz, variant);
            if (!groups.TryGetValue(key, out List<Transform3D> group))
                groups[key] = group = new List<Transform3D>();
            uint hash = unchecked((uint)i * 747796405u + 2891336453u);
            float yaw = (hash % 3600u) * Mathf.Tau / 3600f;
            // OpenCities stores tree height in decimetres (roughly 3..30 m).
            // Map the ten-metre midpoint to unit scale so tall crowns stay
            // varied without swallowing the street.
            float scale = Mathf.Clamp(0.55f + tree.Scale * 0.055f, 0.68f, 1.36f);
            Basis basis = new Basis(Vector3.Up, yaw) * Basis.FromScale(Vector3.One * scale);
            group.Add(new Transform3D(basis, new Vector3(tree.X, 0.066f, tree.Z)));
        }
        if (groups.Count == 0)
            return;
        ArrayMesh broadleaf = OpenCitiesVancouver.BuildBroadleafTreeMesh();
        ArrayMesh conifer = OpenCitiesVancouver.BuildConiferTreeMesh();
        foreach (var entry in groups)
        {
            var key = entry.Key;
            ArrayMesh mesh = key.Variant == 2 ? conifer : broadleaf;
            AddOpenWorldBatch($"OpenCitiesTrees_{key.Variant}_{key.X:00}_{key.Z:00}", entry.Value,
                _openCitiesTreeMaterial, mesh, 420f);
        }
    }

    /// <summary>
    /// World-space neon blades name the real OSM roads as open-world navigation
    /// cues while retaining the arcade label language of the legacy city.
    /// </summary>
    private void GenerateVancouverStreetSigns()
    {
        string[] streets =
        {
            "Burrard Street", "Robson Street", "West Georgia Street", "Granville Street",
            "West Hastings Street", "Davie Street", "Pacific Boulevard", "Cambie Street",
            "Water Street", "Expo Boulevard", "Main Street", "West Pender Street"
        };
        Color[] inks = { new(0.25f,0.94f,1f), new(1f,0.78f,0.32f), new(1f,0.36f,0.68f) };
        Font font = GD.Load<Font>("res://assets/fonts/VT323-Regular.ttf");
        Vector3 spawn = _vancouverMap.Spawn;
        for (int s = 0; s < streets.Length; s++)
        {
            VancouverMap.Road best = null;
            float bestLength = 0f;
            float bestScore = float.MaxValue;
            foreach (VancouverMap.Road road in _vancouverMap.Roads)
            {
                if (road.Name != streets[s] || road.Points.Length < 2) continue;
                float length = 0f;
                for (int i = 0; i + 1 < road.Points.Length; i++)
                    length += road.Points[i].DistanceTo(road.Points[i + 1]);
                if (length < 75f) continue;
                Vector2 middle = road.Points[road.Points.Length / 2];
                // Keep Burrard's blade near the real cab spawn; other names use
                // their longest visible piece for balanced map coverage.
                float score = s == 0 ? middle.DistanceSquaredTo(new Vector2(spawn.X, spawn.Z)) : -length;
                if (score < bestScore)
                {
                    best = road;
                    bestLength = length;
                    bestScore = score;
                }
            }
            if (best == null || bestLength < 20f) continue;
            Vector2 p = best.Points[best.Points.Length / 2];
            string label = streets[s].ToUpperInvariant()
                .Replace(" STREET", " ST").Replace(" BOULEVARD", " BLVD")
                .Replace("WEST ", "W ").Replace("EAST ", "E ");
            AddChild(new Label3D
            {
                Name = $"VancouverStreetSign{s:00}",
                Text = label,
                Font = font,
                FontSize = 72,
                PixelSize = 0.018f,
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                NoDepthTest = false,
                Modulate = inks[s % inks.Length],
                OutlineModulate = new Color(0.025f, 0.012f, 0.07f),
                OutlineSize = 16,
                Position = new Vector3(p.X, 8.4f, p.Y)
            });
        }
    }

    private static ArrayMesh _farProxyMesh;
    private static ArrayMesh FarBuildingProxyMesh()
    {
        if (_farProxyMesh != null) return _farProxyMesh;
        using var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        Color side = new(0.58f, 0.63f, 0.80f);
        Color roof = new(1.0f, 0.92f, 0.78f);
        Color under = new(0.22f, 0.22f, 0.38f);
        void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col)
        {
            foreach (Vector3 p in new[] { a, b, c, a, c, d })
            {
                st.SetColor(col);
                st.AddVertex(p);
            }
        }
        Vector3 p000 = new(-.5f,-.5f,-.5f), p100 = new(.5f,-.5f,-.5f);
        Vector3 p110 = new(.5f,.5f,-.5f), p010 = new(-.5f,.5f,-.5f);
        Vector3 p001 = new(-.5f,-.5f,.5f), p101 = new(.5f,-.5f,.5f);
        Vector3 p111 = new(.5f,.5f,.5f), p011 = new(-.5f,.5f,.5f);
        Face(p100,p101,p111,p110,side);
        Face(p001,p000,p010,p011,side);
        Face(p010,p110,p111,p011,roof);
        Face(p001,p101,p100,p000,under);
        Face(p101,p001,p011,p111,side);
        Face(p000,p100,p110,p010,side);
        st.Index();
        _farProxyMesh = st.Commit();
        _farProxyMesh.ResourceName = "VancouverFarBuildingProxy";
        return _farProxyMesh;
    }
}
