using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class TrackBuilder : Node3D
{
    public static TrackBuilder Instance { get; private set; }

    [Export] public int CityColumns = 5;
    [Export] public int CityRows = 4;
    [Export] public float CityBlockSize = 30.0f;
    [Export] public float CityBlockSizeJitter = 5.0f;
    [Export] public float MainAvenueWidthMultiplier = 1.35f;
    [Export] public float SideStreetMinWidthMultiplier = 0.82f;
    [Export] public float SideStreetMaxWidthMultiplier = 1.05f;
    [Export] public int BuildingCount = 72;
    [Export] public int BuildingsPerBlockMax = 4;
    [Export] public float TrackWidth = 14.0f;
    [Export] public int DecorationCount = 22;
    [Export] public int TrackLightCount = 16;
    [Export] public float BuildingSetback = 7.0f;
    [Export] public float BuildingJitter = 4.0f;
    [Export] public float BuildingFootprintMin = 8.5f;
    [Export] public float BuildingFootprintMax = 13.5f;
    [Export] public float DecorationFootprintMin = 3.0f;
    [Export] public float DecorationFootprintMax = 5.5f;
    [Export] public float TrackLightEnergy = 0.95f;
    [Export] public float TrackLightRange = 16.0f;
    [Export] public int Seed = -1;
    [Export] public bool UseVancouverMap = false;

    // Procedural kit pieces (world/CityBlockKit, world/CityRooftopKit) replace
    // the imported industrial pack; every block is one vertex-coloured mesh.
    private ArrayMesh[] _buildingMeshes = Array.Empty<ArrayMesh>();
    private ArrayMesh[] _decorationMeshes = Array.Empty<ArrayMesh>();
    private readonly List<RoofAnchor> _roofAnchors = new();
    private RandomNumberGenerator _rng = new();
    private ShaderMaterial _roadMaterial;
    private StandardMaterial3D _laneMarkerMaterial;
    private StandardMaterial3D _curbRedMaterial;
    private StandardMaterial3D _curbWhiteMaterial;
    private StandardMaterial3D _lightPoleMaterial;
    private StandardMaterial3D _lightHeadMaterial;
    private StandardMaterial3D _lightHeadAltMaterial;
    private ShaderMaterial _intersectionMaterial;
    private StandardMaterial3D _crosswalkMaterial;
    // Repeated decorative meshes accumulate here and are submitted as MultiMeshes.
    private readonly List<Transform3D> _laneMarkerBatch = new();
    private readonly List<Transform3D> _laneDividerBatch = new();
    private readonly List<Transform3D> _curbWhiteBatch = new();
    private readonly List<Transform3D> _curbRedBatch = new();
    private readonly List<Transform3D> _crosswalkBatch = new();
    private readonly List<Transform3D> _lightPoleBatch = new();
    private readonly List<Transform3D> _lightHeadBatch = new();
    private readonly List<Transform3D> _lightHeadAltBatch = new();
    private readonly List<Transform3D> _roadBatch = new();
    private readonly List<Transform3D> _intersectionBatch = new();
    private readonly Dictionary<(ulong meshId, ulong materialId), SceneMeshBatch> _sceneMeshBatches = new();
    private readonly List<MultiMeshInstance3D> _instancedBatchNodes = new();
    private readonly List<MeshInstance3D> _layoutProbeMeshes = new();

    // Each district draws from a curated palette of the procedural kit. The
    // roll still consumes the seeded RNG exactly like a uniform pick, so city
    // lots and repairs remain stable while the skyline gains local identity.
    private static readonly int[][] DistrictKitVariants =
    {
        new[] { 5, 7, 10, 11, 8, 9, 4, 6, 3, 11, 9, 7 }, // Downtown: taller towers and ribbon glass
        new[] { 1, 4, 8, 3, 7, 11, 6, 1, 4, 8, 3, 7 },  // Harbor: mint, sea-glass and lilac
        new[] { 2, 5, 6, 10, 0, 1, 9, 8, 2, 6, 5, 10 }, // Docks: warm peach, coral and cream
        new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11 }, // Ringway: every silhouette
    };
    private float[] _verticalStreetCenters = Array.Empty<float>();
    private float[] _horizontalStreetCenters = Array.Empty<float>();
    private float[] _verticalStreetWidths = Array.Empty<float>();
    private float[] _horizontalStreetWidths = Array.Empty<float>();
    private float[] _blockWidths = Array.Empty<float>();
    private float[] _blockDepths = Array.Empty<float>();
    private readonly List<Vector3> _intersectionPositions = new();
    private readonly List<RepairShop> _repairShops = new();
    // Retained for decoration placement. Buildings use per-shop footprints so
    // the rest of a repair-shop block remains available.
    private readonly HashSet<(int col, int row)> _repairShopSlots = new();
    private readonly List<Footprint> _repairShopFootprints = new();
    private readonly List<Footprint> _occupiedCurbs = new();
    private bool _buildingCapacityWarningEmitted;

    private readonly struct SceneMeshTransform
    {
        public readonly Mesh Mesh;
        public readonly Material Material;
        public readonly Transform3D Transform;

        public SceneMeshTransform(Mesh mesh, Material material, Transform3D transform)
        {
            Mesh = mesh;
            Material = material;
            Transform = transform;
        }
    }

    private sealed class SceneMeshBatch
    {
        public readonly Mesh Mesh;
        public readonly Material Material;
        public readonly List<Transform3D> Transforms = new();
        public readonly List<Color> Tints = new();
        public bool Tinted;

        public SceneMeshBatch(Mesh mesh, Material material)
        {
            Mesh = mesh;
            Material = material;
        }
    }

    /// <summary>
    /// A horizontal, axis-aligned footprint in TrackBuilder-local space. Road
    /// blocks are axis-aligned and repair-shop rotations are orthogonal, so a
    /// conservative AABB keeps placement deterministic without a physics query.
    /// </summary>
    private readonly struct Footprint
    {
        public readonly Vector2 Min;
        public readonly Vector2 Max;

        public Footprint(Vector2 min, Vector2 max)
        {
            Min = min;
            Max = max;
        }

        public bool Intersects(Footprint other) =>
            Min.X < other.Max.X && Max.X > other.Min.X &&
            Min.Y < other.Max.Y && Max.Y > other.Min.Y;

        public bool Contains(Footprint other) =>
            other.Min.X >= Min.X && other.Max.X <= Max.X &&
            other.Min.Y >= Min.Y && other.Max.Y <= Max.Y;

        public static Footprint FromBounds(Aabb bounds) => new(
            new Vector2(bounds.Position.X, bounds.Position.Z),
            new Vector2(bounds.End.X, bounds.End.Z));
    }

    private readonly struct BuildingLot
    {
        public readonly int Column;
        public readonly int Row;
        public readonly int Slot;
        public readonly Vector3 Position;

        public BuildingLot(int column, int row, int slot, Vector3 position)
        {
            Column = column;
            Row = row;
            Slot = slot;
            Position = position;
        }
    }

    private readonly struct RoofAnchor
    {
        public readonly Vector2 Center;
        public readonly float RoofY;
        public readonly float HalfExtent;

        public RoofAnchor(Vector2 center, float roofY, float halfExtent)
        {
            Center = center;
            RoofY = roofY;
            HalfExtent = halfExtent;
        }
    }

    public int BuildingCapacityWarningCount { get; private set; }

    public IReadOnlyList<Vector3> IntersectionPositions => _intersectionPositions;
    public Vector3[] GetIntersectionPositionsArray() => _intersectionPositions.ToArray();
    internal IReadOnlyList<VancouverMap.Road> VancouverRoadsMap => _vancouverMap?.Roads;
    public IReadOnlyList<RepairShop> RepairShops => _repairShops;
    public float MaxHalfX { get; private set; } = 120.0f;
    public float MaxHalfZ { get; private set; } = 80.0f;

    /// <summary>
    /// Endless Road starts at the same origin as the taxi depot. Keep the depot's large neon
    /// pad and gateway out of that presentation so it does not read as a broken foreground
    /// road slab or a giant pillar clipping into the chase camera.
    /// </summary>
    public void SetEndlessPresentation(bool active)
    {
        // The highway has its own road and barriers. Hiding only the depot
        // left the city's south collision wall across the highway at ~94 m.
        Visible = !active;
        ProcessMode = active ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
        if (GetNodeOrNull<CsgBox3D>("../Ground") is { } ground)
        {
            ground.Visible = !active;
            ground.UseCollision = !active;
        }
        GetNodeOrNull<DistantSkyline>("../DistantSkyline")?.SetHighway(active);
    }


    public override void _ExitTree()
    {
        foreach (MultiMeshInstance3D batchNode in _instancedBatchNodes)
        {
            if (!GodotObject.IsInstanceValid(batchNode))
                continue;

            batchNode.Multimesh = null;
            batchNode.MaterialOverride = null;
        }
        _instancedBatchNodes.Clear();

        foreach (MeshInstance3D probeMesh in _layoutProbeMeshes)
        {
            if (!GodotObject.IsInstanceValid(probeMesh))
                continue;

            probeMesh.Mesh = null;
            probeMesh.MaterialOverride = null;
        }
        _layoutProbeMeshes.Clear();
        _sceneMeshBatches.Clear();

        if (Instance == this)
            Instance = null;
    }

    public override void _Ready()
    {
        Instance = this;
        bool isNetworked = Multiplayer.HasMultiplayerPeer() && Multiplayer.MultiplayerPeer is not OfflineMultiplayerPeer;
        if (isNetworked && MultiplayerManager.Instance != null)
        {
            _rng.Seed = (ulong)MultiplayerManager.Instance.SyncedSeed;
            GD.Print($"TrackBuilder: Seeding generation with synced seed: {MultiplayerManager.Instance.SyncedSeed}");
        }
        else if (Seed >= 0)
        {
            _rng.Seed = (ulong)Seed;
            GD.Print($"TrackBuilder: Seeding generation with inspector seed: {Seed}");
        }
        else
        {
            _rng.Randomize();
            GD.Print($"TrackBuilder: Seeding generation with random seed: {_rng.Seed}");
        }

        if (UseVancouverMap)
        {
            BuildDowntownVancouver();
            return;
        }

        CreateMaterials();
        BuildCityLayout();
        GenerateRoadSurface();
        GenerateIntersections();
        GenerateDepot();
        GenerateWorldBounds();
        GenerateLaneMarkers();
        GenerateCurbs();
        GenerateSidewalks();
        GenerateCrosswalks();
        var lighting = new BoulevardLighting(new Vector2(CityMinX(), CityMinZ()),
            new Vector2(CityWidth(), CityDepth()), TrackLightCount);
        GenerateTrackLights(lighting);

        BuildCityKit();
        GenerateRepairShops();
        PlaceBuildings();
        PlaceDecorations();
        GenerateBeach(lighting);
        GenerateStreetPalms(lighting);
        lighting.Finish(this, _roadMaterial, _intersectionMaterial);
        GenerateCornerBeacons();
        GenerateTaxiStands();
        FlushInstancedBatches();
        FlushSceneMeshBatches();
        GenerateNeonLandmarks();
    }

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
        _vancouverRoadMaterial.SetShaderParameter("road_grain", GD.Load<Texture2D>("res://assets/shader/road_grain.res"));
        _vancouverRoadMaterial.SetShaderParameter("daylight", 0f);
        _vancouverRoadMaterial.SetShaderParameter("rainfall", 0f);

        _vancouverWaterMaterial = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://assets/shader/vancouver_water.gdshader")
        };
        _vancouverWaterMaterial.SetShaderParameter("motion", AccessibilitySettings.ReducedMotion ? 0f : 1f);
        _vancouverWaterMaterial.SetShaderParameter("atmosphere", 1f);
        _vancouverWater = new MeshInstance3D
        {
            Name = "DowntownVancouverWater",
            Mesh = new PlaneMesh { Size = new Vector2(_vancouverMap.Width + 4200f, _vancouverMap.Depth + 4200f) },
            MaterialOverride = _vancouverWaterMaterial,
            // The unbounded horizon fill sits well below the disjoint
            // OpenCities water/land polygons so it cannot z-fight with them
            // from the whole-island camera.
            Position = new Vector3(0f, openCities != null ? -60f : 0.036f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_vancouverWater);

        _openCitiesFacadeMaterial = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://assets/shader/opencities_facade.gdshader")
        };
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
            // the gameplay, routing and collision authority.
            if (openCities.GetLayer("water") is { } waterLayer)
            {
                AddChild(new MeshInstance3D
                {
                    Name = "OpenCitiesWater",
                    Mesh = openCities.BuildPositionMesh(waterLayer, "OpenCitiesWater"),
                    MaterialOverride = _vancouverWaterMaterial,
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
            ? OpenCitiesGroundMaterial(new Color(.165f, .185f, .305f), new Color(.24f, .25f, .38f), .38f, .16f, 1f, 1f)
            : new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shader/vancouver_ground.gdshader") };
        AddChild(new MeshInstance3D
        {
            Name = "DowntownVancouverLand",
            Mesh = landMesh,
            MaterialOverride = landMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        if (openCities != null)
        {
            AddOpenCitiesGroundLayer(openCities, "green", "OpenCitiesGreen",
                new Color(.06f, .16f, .105f), new Color(.16f, .28f, .16f), .62f, .04f, 0f, 0f);
            AddOpenCitiesGroundLayer(openCities, "piers", "OpenCitiesPiers",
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
        foreach (VancouverMap.Building building in _vancouverMap.Buildings)
        {
            int model = Mathf.Clamp(building.Model, 0, _buildingMeshes.Length - 1);
            int cx = Mathf.FloorToInt((building.Position.X + MaxHalfX) / VancouverMap.GridChunkMeters);
            int cz = Mathf.FloorToInt((building.Position.Y + MaxHalfZ) / VancouverMap.GridChunkMeters);
            var key = (cx, cz, model);
            if (!buildingGroups.TryGetValue(key, out List<Transform3D> group))
                buildingGroups[key] = group = new List<Transform3D>();
            group.Add(new Transform3D(new Basis(Vector3.Up, building.Yaw),
                new Vector3(building.Position.X, 0f, building.Position.Y)));
        }
        foreach (var entry in buildingGroups)
        {
            var key = entry.Key;
            AddOpenWorldBatch($"CityBlock{key.Model:00}_{key.X:00}_{key.Z:00}", entry.Value,
                _facadeFinish, _buildingMeshes[key.Model], 420f);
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
        var proxyGroups = new Dictionary<(int X, int Z), List<int>>();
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
            AddChild(new MultiMeshInstance3D
            {
                Name = $"VancouverFarBuildings_{key.X:00}_{key.Z:00}",
                Multimesh = proxy,
                MaterialOverride = proxyMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                VisibilityRangeBegin = 420f,
                VisibilityRangeBeginMargin = 60f,
                VisibilityRangeEnd = 2800f,
                VisibilityRangeEndMargin = 260f
            });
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
                    AddInstancedBatch($"VancouverCrowd{i}", crowdGroups[i], PromenadeCrowd.SharedMaterial,
                        PromenadeCrowd.BuildVariant(i), false);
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

        foreach (VancouverMap.Landmark landmark in _vancouverMap.Landmarks)
        {
            // Canada Place, BC Place and Science World now come from the
            // OpenCities landmark models. Keep their named position anchors
            // for cameras/minimap lookup without drawing a duplicate mesh.
            bool bakedByOpenCities = openCities != null &&
                (landmark.Kind == "canada_place" || landmark.Kind == "bc_place" || landmark.Kind == "science_world");
            AddChild(new MeshInstance3D
            {
                Name = $"Landmark_{landmark.Kind}",
                Mesh = bakedByOpenCities ? null : VancouverLandmarks.Build(landmark.Kind),
                MaterialOverride = bakedByOpenCities ? null : _landmarkMaterial,
                Position = new Vector3(landmark.Position.X, 0f, landmark.Position.Y),
                Rotation = Vector3.Up * landmark.Yaw,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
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

        VancouverStreetDetail.Result streetDetail = VancouverStreetDetail.Build(this, _vancouverMap, _vancouverMap.RepairBays);
        _vancouverStreetDetailMaterial = streetDetail.Material;
        GD.Print($"TrackBuilder: Vancouver street detail: {streetDetail.TriangleCount} tris ({streetDetail.CurbTriangleCount} curb + {streetDetail.CrosswalkTriangleCount} crosswalk), {streetDetail.DrawCalls} draw calls, {streetDetail.MaterialCount} material, nodes [{string.Join(", ", streetDetail.NodeNames)}], crosswalk intersections {streetDetail.CrosswalkIntersectionCount}/{_vancouverMap.Intersections.Count}, bars {streetDetail.CrosswalkBarCount}, skipped {streetDetail.SkippedIntersections}, repair-bay gaps {streetDetail.RepairBayGapSkips}.");

        var collisionTriangles = new List<Vector3>(_vancouverMap.Buildings.Count * 12 + _vancouverMap.Boundary.Count * 6);
        _vancouverMap.AppendCollisionTriangles(collisionTriangles);
        var collisionShape = new ConcavePolygonShape3D { BackfaceCollision = true };
        collisionShape.SetFaces(collisionTriangles.ToArray());
        var collisionBody = new StaticBody3D
        {
            Name = "VancouverCollision",
            CollisionLayer = 1,
            CollisionMask = 0
        };
        collisionBody.AddChild(new CollisionShape3D { Name = "IslandGeometry", Shape = collisionShape });
        AddChild(collisionBody);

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

    private void AddOpenCitiesBuildings(OpenCitiesVancouver openCities)
    {
        foreach (OpenCitiesVancouver.BuildingBatch batch in openCities.BuildBuildingMeshes())
        {
            bool far = string.Equals(batch.Lod, "far", StringComparison.OrdinalIgnoreCase);
            AddChild(new MeshInstance3D
            {
                Name = $"OpenCities{(far ? "Far" : "Near")}_{batch.Name}",
                Mesh = batch.Mesh,
                MaterialOverride = _openCitiesFacadeMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                PhysicsInterpolationMode = Node.PhysicsInterpolationModeEnum.Off
            });
        }
    }

    private ShaderMaterial OpenCitiesGroundMaterial(Color baseColor, Color accentColor, float variation, float wetness,
        float paving, float inlay)
    {
        var material = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://assets/shader/opencities_ground.gdshader")
        };
        material.SetShaderParameter("base_color", baseColor);
        material.SetShaderParameter("accent_color", accentColor);
        material.SetShaderParameter("variation", variation);
        material.SetShaderParameter("wetness", wetness);
        material.SetShaderParameter("paving", paving);
        material.SetShaderParameter("inlay", inlay);
        _openCitiesGroundMaterials.Add(material);
        return material;
    }

    private void AddOpenCitiesGroundLayer(OpenCitiesVancouver openCities, string layerKey, string nodeName,
        Color baseColor, Color accentColor, float variation, float wetness, float paving, float inlay)
    {
        OpenCitiesVancouver.LayerInfo layer = openCities.GetLayer(layerKey);
        if (layer == null || layer.VertexCount < 3)
            return;
        AddChild(new MeshInstance3D
        {
            Name = nodeName,
            Mesh = openCities.BuildPositionMesh(layer, nodeName),
            MaterialOverride = OpenCitiesGroundMaterial(baseColor, accentColor, variation, wetness, paving, inlay),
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


    private void BuildCityKit()
    {
        // Original PAIN TAXI block and rooftop kit; one material for every piece
        // so the MultiMesh batches stay at a single draw each.
        _facadeFinish ??= new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shader/facade_finish.gdshader") };
        _buildingMeshes = new ArrayMesh[CityBlockKit.VariantCount];
        for (int i = 0; i < _buildingMeshes.Length; ++i)
            _buildingMeshes[i] = CityBlockKit.Build(i);
        _decorationMeshes = new ArrayMesh[CityRooftopKit.VariantCount];
        for (int i = 0; i < _decorationMeshes.Length; ++i)
            _decorationMeshes[i] = CityRooftopKit.Build(i);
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

    private Node3D CreateKitInstance(ArrayMesh mesh)
    {
        var root = new Node3D { Name = "KitPiece" };
        root.AddChild(new MeshInstance3D { Name = "Mesh", Mesh = mesh, MaterialOverride = _facadeFinish });
        return root;
    }

    private void CreateMaterials()
    {
        // One lit shader dresses both asphalt surfaces; the intersection
        // material only flips its pooled four-way finish.
        Shader boulevard = GD.Load<Shader>("res://assets/shader/boulevard.gdshader");
        _roadMaterial = new ShaderMaterial { Shader = boulevard };
        var grain = GD.Load<Texture2D>("res://assets/shader/road_grain.res");
        _roadMaterial.SetShaderParameter("road_grain", grain);

        _laneMarkerMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.72f, 0.12f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.48f, 0.04f) * 0.55f,
            Roughness = 0.8f
        };

        _curbRedMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.02f, 0.46f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.0f, 0.38f) * 0.42f,
            Roughness = 0.82f
        };

        _curbWhiteMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.58f, 0.96f, 1.0f),
            EmissionEnabled = true,
            Emission = new Color(0.0f, 0.78f, 1.0f) * 0.36f,
            Roughness = 0.82f
        };

        _lightPoleMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.12f, 0.13f, 0.14f),
            Roughness = 0.65f
        };

        _lightHeadMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.68f, 0.18f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.38f, 0.05f),
            Roughness = 0.35f
        };

        _lightHeadAltMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.1f, 0.9f, 1.0f),
            EmissionEnabled = true,
            Emission = new Color(0.0f, 0.72f, 1.0f),
            Roughness = 0.3f
        };

        _intersectionMaterial = new ShaderMaterial { Shader = boulevard };
        _intersectionMaterial.SetShaderParameter("road_grain", grain);
        _intersectionMaterial.SetShaderParameter("intersection_surface", 1.0f);

        _crosswalkMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.65f, 0.68f, 0.77f),
            EmissionEnabled = true,
            Emission = new Color(0.15f, 0.45f, 0.85f) * 0.1f,
            Roughness = 0.82f
        };
    }

    private void GenerateRoadSurface()
    {
        int columns = CityColumnCount();
        int rows = CityRowCount();

        for (int row = 0; row <= rows; row++)
        {
            Vector3 size = new(CityWidth(), 0.04f, HorizontalStreetWidth(row));
            Vector3 position = new(CityCenterX(), 0.025f, HorizontalStreetCoordinate(row));
            _roadBatch.Add(CreateScaledUnitBoxTransform(size, position));

            var road = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = size },
                MaterialOverride = _roadMaterial,
                Position = position,
                Visible = false,
                Name = $"RoadSegmentHorizontal{row:000}"
            };
            AddChild(road);
            _layoutProbeMeshes.Add(road);
        }

        for (int column = 0; column <= columns; column++)
        {
            Vector3 size = new(VerticalStreetWidth(column), 0.045f, CityDepth());
            Vector3 position = new(VerticalStreetCoordinate(column), 0.03f, CityCenterZ());
            _roadBatch.Add(CreateScaledUnitBoxTransform(size, position));

            var road = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = size },
                MaterialOverride = _roadMaterial,
                Position = position,
                Visible = false,
                Name = $"RoadSegmentVertical{column:000}"
            };
            AddChild(road);
            _layoutProbeMeshes.Add(road);
        }
    }

    private void GenerateIntersections()
    {
        int columns = CityColumnCount();
        int rows = CityRowCount();
        _intersectionPositions.Clear();

        for (int column = 0; column <= columns; column++)
        {
            for (int row = 0; row <= rows; row++)
            {
                Vector3 pos = new Vector3(VerticalStreetCoordinate(column), 0.06f, HorizontalStreetCoordinate(row));
                Vector3 size = new(VerticalStreetWidth(column) * 1.08f, 0.055f, HorizontalStreetWidth(row) * 1.08f);
                _intersectionBatch.Add(CreateScaledUnitBoxTransform(size, pos));

                var intersection = new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = size },
                    MaterialOverride = _intersectionMaterial,
                    Position = pos,
                    Visible = false,
                    Name = $"Intersection{column:00}_{row:00}"
                };
                AddChild(intersection);
                _layoutProbeMeshes.Add(intersection);
                _intersectionPositions.Add(pos);
            }
        }

        float maxX = 40.0f;
        float maxZ = 40.0f;
        foreach (Vector3 pos in _intersectionPositions)
        {
            maxX = Math.Max(maxX, Math.Abs(pos.X));
            maxZ = Math.Max(maxZ, Math.Abs(pos.Z));
        }
        MaxHalfX = maxX;
        MaxHalfZ = maxZ;
    }

    // Start a solo shift on the palm-lined east avenue. Rivals disperse
    // from the central depot, as do all networked starts and respawns.
    public Transform3D GetCoastalStart()
    {
        if (_vancouverMap != null)
            return _vancouverMap.GetSpawnTransform();
        int east = CityColumnCount();
        var origin = new Vector3(VerticalStreetCoordinate(east), .71f,
            HorizontalStreetCoordinate(0) + HorizontalStreetWidth(0) * .5f + 5f);
        return new Transform3D(Basis.Identity, origin);
    }

    public Transform3D GetSpawnTransform(int slot)
    {
        if (_vancouverMap != null)
        {
            // Grid starts fan across Burrard Street at the same real road
            // heading; 2.45 m lateral spacing keeps seven cabs inside its
            // 17 m carriageway instead of placing rivals inside shops.
            Basis heading = new(Vector3.Up, _vancouverMap.SpawnYaw);
            float lateral = (Mathf.Clamp(slot, 0, 6) - 3) * 2.45f;
            Vector3 gridPosition = _vancouverMap.Spawn - heading.Z * 6.0f + heading.X * lateral + Vector3.Up * 0.65f;
            return new Transform3D(heading, gridPosition);
        }
        Vector3 depot = GetDepotPosition();
        float lateralOffset = (slot - 1) * 3.4f;
        Vector3 position = depot + Vector3.Back * 6.0f + Vector3.Right * lateralOffset + Vector3.Up * 0.65f;
        return new Transform3D(Basis.Identity, position);
    }

    public Vector3 GetDepotPosition()
    {
        if (_vancouverMap != null)
            return _vancouverMap.NearestIntersectionToOrigin();
        if (_intersectionPositions.Count == 0)
            return new Vector3(0.0f, 0.1f, 0.0f);

        Vector3 nearest = _intersectionPositions[0];
        float nearestDistance = nearest.LengthSquared();
        foreach (Vector3 position in _intersectionPositions)
        {
            float distance = position.LengthSquared();
            if (distance < nearestDistance)
            {
                nearest = position;
                nearestDistance = distance;
            }
        }

        return nearest;
    }

    public Vector3 GetNearestIntersection(Vector3 position)
    {
        if (_vancouverMap != null)
            return _vancouverMap.NearestIntersection(position);
        if (_intersectionPositions.Count == 0)
            return position;

        Vector3 nearest = _intersectionPositions[0];
        float nearestDistance = position.DistanceSquaredTo(nearest);
        foreach (Vector3 intersection in _intersectionPositions)
        {
            float distance = position.DistanceSquaredTo(intersection);
            if (distance < nearestDistance)
            {
                nearest = intersection;
                nearestDistance = distance;
            }
        }

        return nearest;
    }

    public List<Vector3> BuildStreetRoute(Vector3 from, Vector3 to)
    {
        var route = new List<Vector3>();
        FillStreetRoute(from, to, route);
        return route;
    }

    public Vector3[] GetStreetRoute(Vector3 from, Vector3 to) => BuildStreetRoute(from, to).ToArray();
    public Rect2 GetBeachMapBounds() => BeachMapBounds;

    internal void FillStreetRoute(Vector3 from, Vector3 to, List<Vector3> route)
    {
        route.Clear();
        if (_vancouverMap != null)
        {
            _vancouverMap.FillRoute(from, to, route);
            return;
        }
        if (_intersectionPositions.Count == 0)
        {
            route.Add(to);
            return;
        }

        (int startColumn, int startRow) = GetNearestIntersectionCoordinates(from);
        (int targetColumn, int targetRow) = GetNearestIntersectionCoordinates(to);
        int column = startColumn;
        int row = startRow;

        // Stay on the current street until the turn. If the turn is at the
        // nearest crossing, include it explicitly rather than cutting through a lot.
        float across = Mathf.Abs(from.X - VerticalStreetCoordinate(column));
        float along = Mathf.Abs(from.Z - HorizontalStreetCoordinate(row));
        bool travelRowsFirst = along > across;
        bool turnHere = travelRowsFirst ? row == targetRow : column == targetColumn;
        if (turnHere && (row != targetRow || column != targetColumn) && Mathf.Max(across, along) > .5f)
            route.Add(new Vector3(VerticalStreetCoordinate(column), .1f, HorizontalStreetCoordinate(row)));

        if (travelRowsFirst)
        {
            AppendRowRoute(route, column, ref row, targetRow);
            AppendColumnRoute(route, row, ref column, targetColumn);
        }
        else
        {
            AppendColumnRoute(route, row, ref column, targetColumn);
            AppendRowRoute(route, column, ref row, targetRow);
        }

        if (route.Count == 0 || route[^1].DistanceSquaredTo(to) > 0.25f)
            route.Add(new Vector3(to.X, 0.1f, to.Z));
    }

    private (int Column, int Row) GetNearestIntersectionCoordinates(Vector3 position)
    {
        // On a Cartesian grid both axes can be minimized independently.
        return (NearestStreet(_verticalStreetCenters, position.X), NearestStreet(_horizontalStreetCenters, position.Z));
    }

    private static int NearestStreet(float[] centers, float value)
    {
        int best = 0;
        for (int i = 1; i < centers.Length; i++)
            if (Mathf.Abs(value - centers[i]) < Mathf.Abs(value - centers[best])) best = i;
        return best;
    }

    private void AppendRowRoute(List<Vector3> route, int column, ref int row, int targetRow)
    {
        int direction = Math.Sign(targetRow - row);
        while (row != targetRow)
        {
            row += direction;
            route.Add(new Vector3(VerticalStreetCoordinate(column), 0.1f, HorizontalStreetCoordinate(row)));
        }
    }

    private void AppendColumnRoute(List<Vector3> route, int row, ref int column, int targetColumn)
    {
        int direction = Math.Sign(targetColumn - column);
        while (column != targetColumn)
        {
            column += direction;
            route.Add(new Vector3(VerticalStreetCoordinate(column), 0.1f, HorizontalStreetCoordinate(row)));
        }
    }

    private void GenerateDepot()
    {
        Vector3 depotPosition = GetDepotPosition();
        var depot = new Node3D { Name = "TaxiDepot", Position = depotPosition };
        AddChild(depot);

        var padMaterial = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.02f, 0.08f, 0.11f),
            EmissionEnabled = true,
            Emission = new Color(0.0f, 0.38f, 0.5f),
            Roughness = 0.75f
        };
        var accentMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.0f, 0.5f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.0f, 0.5f) * 0.75f
        };
        var headerMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.72f, 0.08f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.38f, 0.03f) * 0.40f
        };
        // Dark backer so the amber crossbar reads as a gantry beam rather than a stripe
        // of HUD-coloured light floating above the road.
        var beamMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.07f, 0.05f, 0.12f),
            Roughness = 0.85f,
            Metallic = 0.2f
        };

        depot.AddChild(new MeshInstance3D
        {
            Name = "DepotPad",
            Mesh = DispatchMark.Depot,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = padMaterial,
            Position = Vector3.Up * .068f
        });

        const float headerHeight = 5.6f;
        for (int side = -1; side <= 1; side += 2)
        {
            depot.AddChild(new MeshInstance3D
            {
                Name = side < 0 ? "DepotPostLeft" : "DepotPostRight",
                Mesh = new BoxMesh { Size = new Vector3(0.34f, headerHeight, 0.34f) },
                MaterialOverride = headerMaterial,
                Position = new Vector3(side * 8.2f, headerHeight * 0.5f, 8.0f)
            });
        }

        depot.AddChild(new MeshInstance3D
        {
            Name = "DepotBeam",
            Mesh = new BoxMesh { Size = new Vector3(16.7f, 0.92f, 0.24f) },
            MaterialOverride = beamMaterial,
            Position = new Vector3(0.0f, headerHeight, 8.12f)
        });

        depot.AddChild(new MeshInstance3D
        {
            Name = "DepotHeader",
            Mesh = new BoxMesh { Size = new Vector3(16.7f, 0.38f, 0.38f) },
            MaterialOverride = headerMaterial,
            Position = new Vector3(0.0f, headerHeight, 8.0f)
        });

    }

    /// <summary>
    /// Drives the GDD's economy-based repair shop system. Spawns a small number
    /// of single-bay drive-through repair shops across the city grid. Each shop
    /// sits on a city block (between two parallel streets) and connects them
    /// with a one-lane driveway. Orientation per block is chosen so the shop
    /// bridges the pair of streets whose uninterrupted segment between the
    /// flanking intersections is longest.
    /// </summary>
    [Export] public int RepairShopCount = 5;

    private struct RepairShopCandidate
    {
        public int Column;
        public int Row;
        public float LaneLength;       // Driveway direction, shrunk to fit block interior minus margin
        public float LaneWidth;        // Perpendicular, ~2/3 of the bridged street pair's width
        public bool DrivewayAlongX;
        public Vector3 Position;       // Interior center, NOT block center (so the box doesn't sit on the road)
        public float YawRadians;
    }

    private void GenerateRepairShops()
    {
        int columns = CityColumnCount();
        int rows = CityRowCount();
        if (columns <= 0 || rows <= 0) return;

        // Inset from the curb so the shop's collision box lives entirely inside
        // the block interior and never spills onto the bounding streets.
        const float CurbInset = 1.5f;

        // Build candidates for every block. Each block yields two orientations;
        // we keep the best one (longer uninterrupted segment between the two
        // bounding intersections along the driveway axis).
        var candidates = new List<RepairShopCandidate>(columns * rows);
        for (int c = 0; c < columns; c++)
        {
            for (int r = 0; r < rows; r++)
            {
                float gapX = Mathf.Abs(VerticalStreetCoordinate(c + 1) - VerticalStreetCoordinate(c));
                float gapZ = Mathf.Abs(HorizontalStreetCoordinate(r + 1) - HorizontalStreetCoordinate(r));

                // Block interior spans — distance between the inner edges of the
                // bounding street pairs. Box must fit inside these.
                Vector2 interior = BlockInteriorSize(c, r);
                float interiorWidth = interior.X;
                float interiorDepth = interior.Y;

                // Pick orientation by which parallel-street pair has the longer
                // uninterrupted front/back segment.
                bool alongX = gapZ >= gapX;

                // Driveway length: the gap between the two bridged streets, but
                // shrunk so the box doesn't sit on the road surface.
                float laneLength = (alongX ? interiorWidth : interiorDepth) - 2.0f * CurbInset;
                if (laneLength < 4.0f) continue;   // block too narrow to host a shop

                // Lane width: ~2/3 of the bridged street pair's width, clamped
                // to the perpendicular interior span minus margin.
                float bridgedStreetWidth = alongX
                    ? (VerticalStreetWidth(c) + VerticalStreetWidth(c + 1)) * 0.5f
                    : (HorizontalStreetWidth(r) + HorizontalStreetWidth(r + 1)) * 0.5f;
                float laneWidth = Mathf.Min(
                    bridgedStreetWidth * (2.0f / 3.0f),
                    (alongX ? interiorDepth : interiorWidth) - 2.0f * CurbInset);

                // Interior center, NOT block center — shifts away from the road
                // if the bounding street widths are asymmetric.
                float cx = VerticalStreetCoordinate(c) + VerticalStreetWidth(c) * 0.5f + interiorWidth * 0.5f;
                float cz = HorizontalStreetCoordinate(r) + HorizontalStreetWidth(r) * 0.5f + interiorDepth * 0.5f;
                Vector3 interiorCenter = new Vector3(cx, 0.0f, cz);

                candidates.Add(new RepairShopCandidate
                {
                    Column = c,
                    Row = r,
                    LaneLength = laneLength,
                    LaneWidth = laneWidth,
                    DrivewayAlongX = alongX,
                    Position = interiorCenter,
                    YawRadians = alongX ? Mathf.Pi * 0.5f : 0.0f,
                });
            }
        }

        // Greedy: pick the highest-laneLength candidates, but spread them out so
        // they don't cluster in one corner. Use deterministic seeded RNG so the
        // layout is reproducible per seed.
        int target = Mathf.Min(RepairShopCount, candidates.Count);
        var chosen = new List<RepairShopCandidate>();
        var remaining = new List<RepairShopCandidate>(candidates);
        // A long coastal lane can otherwise claim every beachfront block for garages.
        // Keep two hotel blocks when the inland lots can still serve the whole shop budget.
        int inland = candidates.Count(c => c.Column != columns - 1);
        int coastalBudget = Math.Max(target - inland, Math.Max(0, rows - 2));

        // Sort by lane length descending to consider the longest first.
        remaining.Sort((a, b) => b.LaneLength.CompareTo(a.LaneLength));

        for (int i = 0; i < target && remaining.Count > 0; i++)
        {
            if (coastalBudget == 0)
            {
                remaining.RemoveAll(c => c.Column == columns - 1);
                coastalBudget = -1;
            }
            // Among the top tier (within 10% of the current max length), pick the
            // one whose Manhattan distance to existing picks is greatest — spreads
            // shops out across the grid.
            float topLen = remaining[0].LaneLength;
            float tierCutoff = topLen * 0.90f;
            int tierEnd = 0;
            while (tierEnd < remaining.Count && remaining[tierEnd].LaneLength >= tierCutoff)
                tierEnd++;

            int bestIdx = 0;
            float bestMinDist = -1.0f;
            for (int j = 0; j < tierEnd; j++)
            {
                var cand = remaining[j];
                float minDist = float.MaxValue;
                foreach (var existing in chosen)
                {
                    float d = Mathf.Abs(cand.Column - existing.Column) + Mathf.Abs(cand.Row - existing.Row);
                    if (d < minDist) minDist = d;
                }
                if (chosen.Count == 0) minDist = 0.0f;
                if (minDist > bestMinDist)
                {
                    bestMinDist = minDist;
                    bestIdx = j;
                }
            }

            if (remaining[bestIdx].Column == columns - 1) coastalBudget--;
            chosen.Add(remaining[bestIdx]);
            remaining.RemoveAt(bestIdx);
        }

        foreach (var cand in chosen)
        {
            _repairShopSlots.Add((cand.Column, cand.Row));
            var shop = new RepairShop
            {
                Name = $"RepairShop_{cand.Column:00}_{cand.Row:00}",
                Position = cand.Position,
                Rotation = new Vector3(0.0f, cand.YawRadians, 0.0f),
                LaneWidth = cand.LaneWidth,
                DrivewayLength = cand.LaneLength
            };
            _repairShops.Add(shop);
            _repairShopFootprints.Add(BuildRepairShopFootprint(cand));
            AddChild(shop);
        }

        GD.Print($"TrackBuilder: spawned {_repairShops.Count} repair shop(s) across the grid.");
    }

    public bool IsRepairShopSlot(int column, int row) => _repairShopSlots.Contains((column, row));

    private static Footprint BuildRepairShopFootprint(RepairShopCandidate candidate)
    {
        // The lane occupies the full driveway length. The canopy posts protrude
        // 0.39 m beyond each side of the lane; add the requested 1 m clearance
        // so a generated building and its coarse collider cannot meet the shop.
        const float safetyMargin = 1.0f;
        const float canopyOverhang = 0.39f;
        float crossAxis = candidate.LaneWidth + 2.0f * (canopyOverhang + safetyMargin);
        float drivewayAxis = candidate.LaneLength + 2.0f * safetyMargin;
        Vector2 halfSize = candidate.DrivewayAlongX
            ? new Vector2(drivewayAxis, crossAxis) * 0.5f
            : new Vector2(crossAxis, drivewayAxis) * 0.5f;
        Vector2 center = new(candidate.Position.X, candidate.Position.Z);
        return new Footprint(center - halfSize, center + halfSize);
    }

    public RepairShop GetNearestRepairShop(Vector3 position)
    {
        RepairShop best = null;
        float bestDistSq = float.MaxValue;
        foreach (var shop in _repairShops)
        {
            if (shop == null || !GodotObject.IsInstanceValid(shop)) continue;
            float d = position.DistanceSquaredTo(shop.GlobalPosition);
            if (d < bestDistSq)
            {
                bestDistSq = d;
                best = shop;
            }
        }
        return best;
    }

    /// <summary>
    /// Returns true if any repair shop in the city currently has an active
    /// repair for the given peer. Used by <see cref="GameManager.ApplyVehicleDamage"/>
    /// to suppress collision damage while a kart is being repaired.
    /// </summary>
    public bool IsPeerBeingRepaired(int peerId)
    {
        foreach (var shop in _repairShops)
        {
            if (shop != null && GodotObject.IsInstanceValid(shop) && shop.IsRepairingPeer(peerId))
                return true;
        }
        return false;
    }

    private void GenerateWorldBounds()
    {
        const float wallThickness = 2.0f;
        const float wallHeight = 5.0f;
        float width = CityWidth() + 10.0f;
        float depth = CityDepth() + 10.0f;
        float centerX = CityCenterX();
        float centerZ = CityCenterZ();

        AddWorldCollider(
            "WorldBoundaryNorth",
            new Vector3(width, wallHeight, wallThickness),
            new Vector3(centerX, wallHeight * 0.5f, CityMinZ() - 5.0f));
        AddWorldCollider(
            "WorldBoundarySouth",
            new Vector3(width, wallHeight, wallThickness),
            new Vector3(centerX, wallHeight * 0.5f, CityMaxZ() + 5.0f));
        AddWorldCollider(
            "WorldBoundaryWest",
            new Vector3(wallThickness, wallHeight, depth),
            new Vector3(CityMinX() - 5.0f, wallHeight * 0.5f, centerZ));
        AddWorldCollider(
            "WorldBoundaryEast",
            new Vector3(wallThickness, wallHeight, depth),
            new Vector3(CityMaxX() + 5.0f, wallHeight * 0.5f, centerZ));

        // Follow the inside face of the existing physical boundary. One batch
        // for the four banks, fitted to any seeded street layout.
        var sections = new List<Transform3D>();
        void Bank(Vector3 midpoint, float span, float yaw)
        {
            int count = Mathf.CeilToInt(span / 8f);
            float pitch = span / count;
            var rotation = new Basis(Vector3.Up, yaw);
            var basis = rotation * Basis.FromScale(new Vector3(pitch / 8f, 1, 1));
            for (int i = 0; i < count; i++)
            {
                float offset = (i + .5f) * pitch - span * .5f;
                sections.Add(new Transform3D(basis, midpoint + rotation.X * offset));
            }
        }
        Bank(new Vector3(centerX, 0, CityMinZ() - 4), width - wallThickness, Mathf.Pi);
        Bank(new Vector3(centerX, 0, CityMaxZ() + 4), width - wallThickness, 0);
        Bank(new Vector3(CityMinX() - 4, 0, centerZ), depth - wallThickness, -Mathf.Pi / 2);
        Bank(new Vector3(CityMaxX() + 4, 0, centerZ), depth - wallThickness, Mathf.Pi / 2);
        AddInstancedBatch("HarborRail", sections, HighwayBeacons.SignalMaterial, Seawall.Build(), false);
        DistantSkyline.AddCityHarbor(this, new Vector3(centerX, 0, centerZ),
            width - wallThickness + .2f, depth - wallThickness + .2f);
    }

    private void AddWorldCollider(string name, Vector3 size, Vector3 position)
    {
        var body = new StaticBody3D { Name = name, Position = position, CollisionLayer = 1, CollisionMask = 0 };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        AddChild(body);
    }

    private void GenerateLaneMarkers()
    {
        for (int row = 0; row < _horizontalStreetCenters.Length; row++)
            AddLaneDashes(true, HorizontalStreetCoordinate(row), HorizontalStreetWidth(row),
                _verticalStreetCenters, _verticalStreetWidths);
        for (int column = 0; column < _verticalStreetCenters.Length; column++)
            AddLaneDashes(false, VerticalStreetCoordinate(column), VerticalStreetWidth(column),
                _horizontalStreetCenters, _horizontalStreetWidths);
    }

    private void GenerateCurbs()
    {
        int columns = CityColumnCount();
        int rows = CityRowCount();
        int curbIndex = 0;

        for (int row = 0; row <= rows; row++)
        {
            float z = HorizontalStreetCoordinate(row);
            float streetHalfWidth = HorizontalStreetWidth(row) * 0.5f;
            for (int column = 0; column < columns; column++)
            {
                float x0 = VerticalStreetCoordinate(column) + VerticalStreetWidth(column) * 0.5f + 0.25f;
                float x1 = VerticalStreetCoordinate(column + 1) - VerticalStreetWidth(column + 1) * 0.5f - 0.25f;
                float length = Mathf.Max(0.1f, x1 - x0);
                float centerX = (x0 + x1) * 0.5f;

                AddCurbSegment(new Vector3(length, 0.22f, 0.6f), new Vector3(centerX, 0.105f, z - streetHalfWidth - 0.35f), $"CurbMarkerHorizontal{curbIndex++:000}");
                AddCurbSegment(new Vector3(length, 0.22f, 0.6f), new Vector3(centerX, 0.105f, z + streetHalfWidth + 0.35f), $"CurbMarkerHorizontal{curbIndex++:000}");
            }
        }

        for (int column = 0; column <= columns; column++)
        {
            float x = VerticalStreetCoordinate(column);
            float streetHalfWidth = VerticalStreetWidth(column) * 0.5f;
            for (int row = 0; row < rows; row++)
            {
                float z0 = HorizontalStreetCoordinate(row) + HorizontalStreetWidth(row) * 0.5f + 0.25f;
                float z1 = HorizontalStreetCoordinate(row + 1) - HorizontalStreetWidth(row + 1) * 0.5f - 0.25f;
                float length = Mathf.Max(0.1f, z1 - z0);
                float centerZ = (z0 + z1) * 0.5f;

                AddCurbSegment(new Vector3(0.6f, 0.22f, length), new Vector3(x - streetHalfWidth - 0.35f, 0.105f, centerZ), $"CurbMarkerVertical{curbIndex++:000}");
                AddCurbSegment(new Vector3(0.6f, 0.22f, length), new Vector3(x + streetHalfWidth + 0.35f, 0.105f, centerZ), $"CurbMarkerVertical{curbIndex++:000}");
            }
        }
    }

    private void GenerateSidewalks()
    {
        // Flush with the road shoulder. Keep the authored ground collider
        // and storefront thresholds, so every existing route stays drivable.
        var paving = new List<Transform3D>();
        for (int row = 0; row < CityRowCount(); row++)
        for (int column = 0; column < CityColumnCount(); column++)
        {
            if (IsRepairShopSlot(column, row)) continue;
            Footprint lot = BlockFootprint(column, row);
            Vector2 center = (lot.Min + lot.Max) * .5f;
            Vector2 size = lot.Max - lot.Min;
            paving.Add(new Transform3D(Basis.FromScale(new Vector3(size.X, 1f, size.Y)),
                new Vector3(center.X, .071f, center.Y)));
        }

        // Narrow promenade between avenue and seawall, where the curb
        // used to border a bare strip of world floor.
        float z = CityCenterZ();
        paving.Add(new Transform3D(Basis.FromScale(new Vector3(3.9f, 1f, CityDepth())),
            new Vector3(CityMaxX() + 1.95f, .071f, z)));
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shader/sidewalk.gdshader") };
        _sidewalkMaterial = material;
        AddInstancedBatch("TerrazzoPaving", paving, material, new PlaneMesh { Size = Vector2.One }, false);
    }

    private void GenerateCrosswalks()
    {
        int columns = CityColumnCount();
        int rows = CityRowCount();
        for (int column = 0; column <= columns; column++)
        for (int row = 0; row <= rows; row++)
        {
            float x = VerticalStreetCoordinate(column);
            float z = HorizontalStreetCoordinate(row);
            float width = VerticalStreetWidth(column);
            float depth = HorizontalStreetWidth(row);
            for (int side = -1; side <= 1; side += 2)
            {
                _crosswalkBatch.Add(new Transform3D(Basis.FromScale(new Vector3(1f, 1f, depth * .67f)),
                    new Vector3(x + side * width * .4f, .097f, z)));
                var rotated = new Basis(Vector3.Up, Mathf.Pi * .5f) * Basis.FromScale(new Vector3(1f, 1f, width * .67f));
                _crosswalkBatch.Add(new Transform3D(rotated, new Vector3(x, .097f, z + side * depth * .4f)));
            }
        }
    }

    // Six painted quads cost as many triangles as the old single box.
    private static ArrayMesh CrosswalkPaint()
    {
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        surface.SetNormal(Vector3.Up);
        for (int i = 0; i < 6; ++i)
        {
            float z = (i - 2.5f) / 6f;
            var a = new Vector3(-.5f, 0f, z - .044f);
            var b = new Vector3(.5f, 0f, z - .044f);
            var c = new Vector3(.5f, 0f, z + .044f);
            var d = new Vector3(-.5f, 0f, z + .044f);
            surface.AddVertex(a);
            surface.AddVertex(b);
            surface.AddVertex(c);
            surface.AddVertex(a);
            surface.AddVertex(c);
            surface.AddVertex(d);
        }
        return surface.Commit();
    }

    /// <summary>
    /// Submits the accumulated decorative meshes as MultiMeshes. Each group shares one
    /// material and holds no gameplay state, so one draw call per group replaces several
    /// hundred nodes in the colour pass and again in the shadow pass.
    /// </summary>
    private void FlushInstancedBatches()
    {
        AddInstancedBatch("RoadSurfaceBatch", _roadBatch, _roadMaterial);
        AddInstancedBatch("CityIntersectionBatch", _intersectionBatch, _intersectionMaterial);
        var dash = new PlaneMesh { Size = Vector2.One };
        AddInstancedBatch("LaneMarkerBatch", _laneMarkerBatch, _laneMarkerMaterial, dash, false);
        AddInstancedBatch("WhiteDividerBatch", _laneDividerBatch, _crosswalkMaterial, dash, false);
        AddInstancedBatch("CurbMarkerWhiteBatch", _curbWhiteBatch, _curbWhiteMaterial);
        AddInstancedBatch("CurbMarkerRedBatch", _curbRedBatch, _curbRedMaterial);
        AddInstancedBatch("CrosswalkBatch", _crosswalkBatch, _crosswalkMaterial, CrosswalkPaint(), false);
        AddInstancedBatch("TrackLightPoleBatch", _lightPoleBatch, _lightPoleMaterial);
        AddInstancedBatch("TrackLightHeadBatch", _lightHeadBatch, _lightHeadMaterial);
        AddInstancedBatch("TrackLightHeadAltBatch", _lightHeadAltBatch, _lightHeadAltMaterial);
    }

    private void AddInstancedBatch(string name, List<Transform3D> transforms, Material material, Mesh mesh = null, bool shadows = true)
    {
        if (transforms.Count == 0)
            return;

        var multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            InstanceCount = transforms.Count,
            Mesh = mesh ?? new BoxMesh { Size = Vector3.One },
            CustomAabb = ComputeInstanceBounds(transforms, mesh)
        };

        for (int index = 0; index < transforms.Count; index++)
            multimesh.SetInstanceTransform(index, transforms[index]);

        var batchNode = new MultiMeshInstance3D
        {
            Name = name,
            Multimesh = multimesh,
            MaterialOverride = material,
            Layers = transforms == _roadBatch || transforms == _intersectionBatch ? 5u : 1u,
            // Flat paint and asphalt still receive shadows. Only the raised
            // street furniture needs to enter the sun's shadow maps.
            CastShadow = !shadows || transforms == _roadBatch || transforms == _intersectionBatch ||
                         transforms == _laneMarkerBatch || transforms == _crosswalkBatch
                ? GeometryInstance3D.ShadowCastingSetting.Off
                : GeometryInstance3D.ShadowCastingSetting.On
        };
        AddChild(batchNode);
        _instancedBatchNodes.Add(batchNode);
    }

    private void AddOpenWorldBatch(string name, List<Transform3D> transforms, Material material, Mesh mesh, float range)
    {
        AddInstancedBatch(name, transforms, material, mesh, false);
        if (GetChild(GetChildCount() - 1) is MultiMeshInstance3D batch)
        {
            batch.VisibilityRangeEnd = range;
            batch.VisibilityRangeEndMargin = range * 0.17f;
        }
    }

    private void FlushSceneMeshBatches()
    {
        foreach (SceneMeshBatch batch in _sceneMeshBatches.Values)
        {
            string name = string.IsNullOrEmpty(batch.Mesh?.ResourceName) ? "CityMesh" : batch.Mesh.ResourceName;
            AddSceneMeshBatch(name, batch);
        }

        _sceneMeshBatches.Clear();
    }

    private void AddSceneMeshBatch(string name, SceneMeshBatch batch)
    {
        if (batch.Transforms.Count == 0)
            return;

        Material drawMaterial = batch.Material;
        var source = drawMaterial as StandardMaterial3D;
        if (drawMaterial == null && batch.Mesh.GetSurfaceCount() == 1)
            source = batch.Mesh.SurfaceGetMaterial(0) as StandardMaterial3D;
        bool tint = source != null && batch.Tinted;
        if (tint)
        {
            var colored = (StandardMaterial3D)source.Duplicate();
            colored.VertexColorUseAsAlbedo = true;
            drawMaterial = colored;
        }

        var multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = tint,
            InstanceCount = batch.Transforms.Count,
            Mesh = batch.Mesh,
            CustomAabb = ComputeMeshInstanceBounds(batch.Mesh, batch.Transforms)
        };

        for (int index = 0; index < batch.Transforms.Count; index++)
        {
            multimesh.SetInstanceTransform(index, batch.Transforms[index]);
            if (tint) multimesh.SetInstanceColor(index, batch.Tints[index]);
        }

        var batchNode = new MultiMeshInstance3D
        {
            Name = name,
            Multimesh = multimesh,
            MaterialOverride = drawMaterial
        };
        AddChild(batchNode);
        _instancedBatchNodes.Add(batchNode);
    }

    private static Transform3D CreateScaledUnitBoxTransform(Vector3 size, Vector3 position) =>
        new(new Basis(Vector3.Right * size.X, Vector3.Up * size.Y, Vector3.Back * size.Z), position);

    private static Aabb ComputeMeshInstanceBounds(Mesh mesh, List<Transform3D> transforms)
    {
        Aabb meshBounds = mesh.GetAabb();
        bool started = false;
        Aabb bounds = default;

        foreach (Transform3D transform in transforms)
        {
            Aabb transformedBounds = TransformAabb(transform, meshBounds);
            if (started)
                bounds = bounds.Merge(transformedBounds);
            else
            {
                bounds = transformedBounds;
                started = true;
            }
        }

        return started ? bounds : new Aabb(Vector3.Zero, Vector3.One);
    }

    /// <summary>
    /// Exact bounds for the unit-box instances, so nothing is culled while the city is
    /// off camera or streamed out of the shadow pass.
    /// </summary>
    private static Aabb ComputeInstanceBounds(List<Transform3D> transforms, Mesh mesh)
    {
        Aabb local = mesh?.GetAabb() ?? new Aabb(-Vector3.One * .5f, Vector3.One);
        bool started = false;
        Aabb bounds = default;

        foreach (Transform3D transform in transforms)
        {
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 offset = local.GetEndpoint(corner);
                Vector3 point = transform * offset;

                if (started)
                {
                    bounds = bounds.Expand(point);
                }
                else
                {
                    bounds = new Aabb(point, Vector3.Zero);
                    started = true;
                }
            }
        }

        return started ? bounds.Grow(1.0f) : new Aabb(Vector3.Zero, Vector3.One);
    }

    private void GenerateTrackLights(BoulevardLighting lighting)
    {
        int lightCount = Math.Max(0, TrackLightCount);
        if (lightCount == 0) return;

        int columns = CityColumnCount();
        int rows = CityRowCount();
        Vector3 poleSize = new Vector3(0.22f, 5.2f, 0.22f);
        Vector3 headSize = new Vector3(1.1f, 0.3f, 0.55f);
        var candidates = new List<LightCandidate>();

        for (int column = 0; column <= columns; column++)
        {
            float x = VerticalStreetCoordinate(column);
            float xOffset = VerticalStreetWidth(column) * 0.5f + 1.5f;
            for (int row = 0; row <= rows; row++)
            {
                float z = HorizontalStreetCoordinate(row);
                float zOffset = HorizontalStreetWidth(row) * 0.5f + 1.5f;
                AddLightCandidate(candidates, new Vector3(x - xOffset, 0.0f, z - zOffset), new Vector3(1.0f, 0.0f, 1.0f));
                AddLightCandidate(candidates, new Vector3(x + xOffset, 0.0f, z - zOffset), new Vector3(-1.0f, 0.0f, 1.0f));
                AddLightCandidate(candidates, new Vector3(x - xOffset, 0.0f, z + zOffset), new Vector3(1.0f, 0.0f, -1.0f));
                AddLightCandidate(candidates, new Vector3(x + xOffset, 0.0f, z + zOffset), new Vector3(-1.0f, 0.0f, -1.0f));
            }
        }

        for (int i = 0; i < lightCount; i++)
        {
            LightCandidate candidate = candidates[Mathf.Clamp(i * candidates.Count / lightCount, 0, candidates.Count - 1)];
            Vector3 position = candidate.Position;
            Vector3 forward = candidate.Forward.Normalized();
            Vector3 right = Vector3.Up.Cross(forward).Normalized();
            Basis basis = new Basis(right, Vector3.Up, forward).Orthonormalized();
            
            Basis poleBasis = new Basis(basis.X * poleSize.X, basis.Y * poleSize.Y, basis.Z * poleSize.Z);
            _lightPoleBatch.Add(new Transform3D(poleBasis, position + Vector3.Up * 2.6f));

            Basis headBasis = new Basis(basis.X * headSize.X, basis.Y * headSize.Y, basis.Z * headSize.Z);
            Transform3D headTransform = new(headBasis, position + Vector3.Up * 5.35f + forward * 0.85f);
            if (i % 3 == 0)
                _lightHeadAltBatch.Add(headTransform);
            else
                _lightHeadBatch.Add(headTransform);
            
            DistrictRules.DistrictId district = DistrictRules.Classify(position.X, position.Z, MaxHalfX, MaxHalfZ);
            Color lampColor = district switch
            {
                DistrictRules.DistrictId.Harbor => i % 3 == 0 ? new Color(0.22f, 0.98f, 0.84f) : new Color(0.0f, 0.94f, 1.0f),
                DistrictRules.DistrictId.Docks => i % 3 == 0 ? new Color(1.0f, 0.27f, 0.0f) : new Color(1.0f, 0.54f, 0.12f),
                DistrictRules.DistrictId.Ringway => i % 3 == 0 ? new Color(0.66f, 0.33f, 0.97f) : new Color(1.0f, 0.12f, 0.34f),
                _ => i % 3 == 0 ? new Color(0.96f, 0.77f, 0.32f) : new Color(1.0f, 0.18f, 0.48f),
            };
            lighting.Lamp(i, headTransform.Origin, forward, lampColor,
                TrackLightEnergy * (i % 3 == 0 ? .82f : 1f), TrackLightRange);
        }
    }

    private void GenerateNeonLandmarks()
    {
        string[] messages = { "PAIN", "24H CAB", "NO BRAKES", "FARE//FASTER", "RUSH", "DOWNTOWN" };
        Color[] colors =
        {
            new Color(1.0f, 0.02f, 0.48f),
            new Color(0.0f, 0.88f, 1.0f),
            new Color(1.0f, 0.72f, 0.1f)
        };

        int columns = CityColumnCount();
        int rows = CityRowCount();
        var font = GD.Load<Font>("res://assets/fonts/VT323-Regular.ttf");
        for (int i = 0; i < messages.Length; i++)
        {
            int column = i * 2 % columns;
            int row = (i * 3 + 1) % rows;
            Vector3 center = BlockCenter(column, row);
            var sign = new Label3D
            {
                Name = $"NeonLandmark{i:00}",
                Text = messages[i],
                Font = font,
                FontSize = 72,
                PixelSize = 0.018f,
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                NoDepthTest = false,
                Modulate = colors[i % colors.Length],
                OutlineModulate = new Color(0.025f, 0.01f, 0.06f),
                OutlineSize = 16,
                Position = center + Vector3.Up * (7.5f + i % 2 * 2.0f)
            };
            AddChild(sign);
        }
    }

    private void PlaceBuildings()
    {
        if (_buildingMeshes.Length == 0) return;

        _roofAnchors.Clear();
        int columns = CityColumnCount();
        int rows = CityRowCount();
        int slotsPerBlock = Math.Max(1, BuildingsPerBlockMax);
        int targetBuildingCount = Math.Max(0, BuildingCount);
        int buildingIndex = 0;
        var vacant = new List<BuildingLot>();

        foreach (BuildingLot lot in BuildBuildingLots(columns, rows, slotsPerBlock))
        {
            if (buildingIndex >= targetBuildingCount) break;
            if (TryPlaceBuildingInLot(lot, buildingIndex)) buildingIndex++;
            else vacant.Add(lot);
        }

        // Only retry on a shortfall: clear corners of blocks bisected by a
        // repair-shop lane with the minimum footprint.
        foreach (var lot in vacant)
        {
            if (buildingIndex >= targetBuildingCount) break;
            for (int corner = 0; corner < 4; ++corner)
            {
                if (!TryPlaceBuildingInLot(lot, buildingIndex, corner)) continue;
                buildingIndex++;
                break;
            }
        }

        if (buildingIndex < targetBuildingCount)
            WarnBuildingCapacity(targetBuildingCount, buildingIndex, columns * rows * slotsPerBlock);
    }

    private IEnumerable<BuildingLot> BuildBuildingLots(int columns, int rows, int slotsPerBlock)
    {
        // Four corner lots and a central lot. Corner lots are centred in their
        // quadrant of the block interior; the fifth lot sits on the block
        // centre. TryPlaceBuildingInLot sizes each footprint to its quadrant.
        Vector2[] normalizedSlots =
        {
            new Vector2(-1.0f, -1.0f),
            new Vector2(1.0f, -1.0f),
            new Vector2(-1.0f, 1.0f),
            new Vector2(1.0f, 1.0f),
            Vector2.Zero
        };

        var blocks = new List<(int Column, int Row)>(columns * rows);
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
                blocks.Add((column, row));
        }

        // A seeded start offset gives every seed a stable layout while each pass
        // still touches every city block before returning for another lot.
        int start = blocks.Count > 0 ? _rng.RandiRange(0, blocks.Count - 1) : 0;
        for (int slot = 0; slot < slotsPerBlock; slot++)
        {
            Vector2 normalized = normalizedSlots[Mathf.Min(slot, normalizedSlots.Length - 1)];
            for (int offset = 0; offset < blocks.Count; offset++)
            {
                (int column, int row) = blocks[(start + offset) % blocks.Count];
                Vector2 interior = BlockInteriorSize(column, row);
                Vector3 position = BlockCenter(column, row) + new Vector3(
                    normalized.X * interior.X * 0.25f,
                    0.0f,
                    normalized.Y * interior.Y * 0.25f);
                yield return new BuildingLot(column, row, slot, position);
            }
        }
    }

    // Front (-Z) of a corner lot opens onto the street its quadrant faces;
    // the central lot faces the same street as slot 0.
    private static float SlotFacing(int slot) => slot switch
    {
        1 => -Mathf.Pi * 0.5f,
        2 => Mathf.Pi * 0.5f,
        3 => Mathf.Pi,
        _ => 0f
    };

    private bool TryPlaceBuildingInLot(BuildingLot lot, int buildingIndex, int corner = -1)
    {
        if (_buildingMeshes.Length == 0) return false;
        bool retry = corner >= 0;

        // Coastal blocks keep their bespoke hotel row; the kit only fills the
        // inland columns.
        bool hotel = !retry && lot.Column == CityColumnCount() - 1
            && !IsRepairShopSlot(lot.Column, lot.Row) && lot.Slot < 4;
        if (hotel)
        {
            Aabb hotelBounds = PlaceHotel(lot);
            AddChild(new Node3D
            {
                Name = $"BuildingBlock{lot.Column:00}_{lot.Row:00}_{lot.Slot:00}_{buildingIndex:000}",
                Position = hotelBounds.GetCenter() - Vector3.Up * hotelBounds.Size.Y * .5f
            });
            _occupiedCurbs.Add(Footprint.FromBounds(hotelBounds));
            AddBuildingCollision(hotelBounds, buildingIndex);
            return true;
        }

        var district = DistrictRules.Classify(lot.Position.X, lot.Position.Z, MaxHalfX, MaxHalfZ);
        int[] variants = DistrictKitVariants[(int)district];
        int variantRoll = retry ? lot.Row * 7 + lot.Column + lot.Slot + corner
            : _rng.RandiRange(0, variants.Length - 1);
        int model = Mathf.Clamp(variants[variantRoll % variants.Length], 0, _buildingMeshes.Length - 1);
        Node3D building = CreateKitInstance(_buildingMeshes[model]);
        Vector2 span = BlockInteriorSize(lot.Column, lot.Row);

        // Every lot - corner or centre - is capped to one quadrant of the block
        // minus a kerb margin, so neighbouring footprints can never meet and
        // the street palms keep their corner space.
        const float edgeMargin = 1.2f;
        float maxFootprint = Mathf.Min(span.X, span.Y) * 0.5f - 2f * edgeMargin;
        float target = retry ? BuildingFootprintMin : RandomRangeOrdered(BuildingFootprintMin, BuildingFootprintMax);
        target = Mathf.Min(target, maxFootprint);
        if (target < 4.0f)
        {
            building.Free();
            return false;
        }

        building.Rotation = Vector3.Up * (SlotFacing(lot.Slot) + (retry ? 0f : _rng.RandfRange(-.03f, .03f)));
        ScaleAndGroundNode(building, target);

        if (!TryGetLocalVisualBounds(building, out Aabb bounds))
        {
            building.Free();
            return false;
        }

        Vector3 anchor = lot.Position;
        if (retry)
            anchor = BlockCenter(lot.Column, lot.Row) + new Vector3(
                (corner % 2 == 0 ? -1 : 1) * span.X * 0.25f, 0.0f, (corner < 2 ? -1 : 1) * span.Y * 0.25f);
        Vector3 center = bounds.GetCenter();
        Vector3 shift = new(anchor.X - center.X, -bounds.Position.Y, anchor.Z - center.Z);
        building.Position += shift;
        bounds.Position += shift;

        Footprint footprint = Footprint.FromBounds(bounds);
        bool outsideBlock = !BlockFootprint(lot.Column, lot.Row).Contains(footprint);
        bool overlapsShop = _repairShopFootprints.Any(shop => shop.Intersects(footprint));
        if (outsideBlock || overlapsShop || (retry && _occupiedCurbs.Any(f => f.Intersects(footprint))))
        {
            building.Free();
            return false;
        }

        if (!TryCollectSceneMeshTransforms(building, out List<SceneMeshTransform> visualMeshes))
        {
            building.Free();
            return false;
        }

        AddSceneMeshTransforms(visualMeshes);
        StripBatchedSceneMeshes(building);
        AddChild(building);
        building.Name = $"BuildingBlock{lot.Column:00}_{lot.Row:00}_{lot.Slot:00}_{buildingIndex:000}";
        _occupiedCurbs.Add(footprint);
        AddBuildingCollision(bounds, buildingIndex);
        RecordRoofAnchor(model, building.Scale.X, bounds);
        return true;
    }

    private void RecordRoofAnchor(int model, float scale, Aabb bounds)
    {
        CityBlockKit.Roof roof = CityBlockKit.RoofFor(model);
        if (!roof.HoldsProps) return;
        Vector3 center = bounds.GetCenter();
        _roofAnchors.Add(new RoofAnchor(
            new Vector2(center.X, center.Z),
            bounds.Position.Y + roof.Top * scale,
            Mathf.Min(roof.HalfX, roof.HalfZ) * scale));
    }

    private ShaderMaterial _facadeFinish;
    private ShaderMaterial _sidewalkMaterial;
    private ShaderMaterial _foreshore;
    private ShaderMaterial _gullMotion;
    private VancouverMap _vancouverMap;
    private OpenCitiesVancouver _openCities;
    private ShaderMaterial _openCitiesFacadeMaterial;
    private ShaderMaterial _openCitiesTreeMaterial;
    private readonly List<ShaderMaterial> _openCitiesGroundMaterials = new();
    private ShaderMaterial _vancouverRoadMaterial;
    private ShaderMaterial _vancouverWaterMaterial;
    private MeshInstance3D _vancouverWater;
    private StandardMaterial3D _landmarkMaterial;
    private ShaderMaterial _vancouverStreetDetailMaterial;

    internal void SetForeshoreMotion(bool reduced)
    {
        float motion = reduced ? 0f : 1f;
        _foreshore?.SetShaderParameter("motion", motion);
        _gullMotion?.SetShaderParameter("motion", motion);
        PromenadeCrowd.SetMotion(reduced);
        BayAirship.SetMotion(reduced);
        DistantSkyline.SetPalmMotion(reduced);
        _vancouverWaterMaterial?.SetShaderParameter("motion", motion);
    }

    internal void SetFacadeAtmosphere(int atmosphere)
    {
        _facadeFinish?.SetShaderParameter("atmosphere", atmosphere);
        _openCitiesFacadeMaterial?.SetShaderParameter("atmosphere", atmosphere);
        _openCitiesTreeMaterial?.SetShaderParameter("atmosphere", atmosphere);
        foreach (ShaderMaterial groundMaterial in _openCitiesGroundMaterials)
            groundMaterial.SetShaderParameter("atmosphere", atmosphere);
        float daylight = atmosphere == 0 ? 1f : atmosphere == 3 ? .26f : 0f;
        float rain = atmosphere == 2 ? 1f : 0f;
        _roadMaterial?.SetShaderParameter("daylight", daylight);
        _intersectionMaterial?.SetShaderParameter("daylight", daylight);
        _roadMaterial?.SetShaderParameter("rainfall", rain);
        _intersectionMaterial?.SetShaderParameter("rainfall", rain);
        _sidewalkMaterial?.SetShaderParameter("rainfall", rain);
        _vancouverRoadMaterial?.SetShaderParameter("daylight", daylight);
        _vancouverRoadMaterial?.SetShaderParameter("rainfall", rain);
        VancouverStreetDetail.ApplyAtmosphere(_vancouverStreetDetailMaterial, atmosphere);
        float waterAtmosphere = atmosphere == 0 ? 0f : atmosphere == 2 ? 0.62f : 1f;
        _vancouverWaterMaterial?.SetShaderParameter("atmosphere", waterAtmosphere);
    }

    private readonly List<Transform3D>[] _hotelLots = { new(), new(), new(), new(), new() };
    private readonly List<Transform3D>[] _terraceLots = { new(), new() };

    private Aabb PlaceHotel(BuildingLot lot)
    {
        // Split each coastal block into two double-fronted pairs. Keep one
        // collider per accepted lot and leave the repair shop lots untouched.
        var block = BlockInteriorSize(lot.Column, lot.Row);
        int side = lot.Slot % 2 == 1 ? 1 : -1;
        int half = lot.Slot < 2 ? -1 : 1;
        int variant = (lot.Row * 2 + lot.Slot) % 3;
        if (side > 0 && half == 1)
            variant = lot.Row % 2 == 0 ? 3 : 4;
        var center = BlockCenter(lot.Column, lot.Row)
            + new Vector3(side * block.X * .226f, 0, half * block.Y * .228f);
        var size = new Vector3(block.X * .43f, variant >= 3 ? 11f : 10.5f + variant * 1.65f, block.Y * .445f);
        var rotation = new Basis(Vector3.Up, -side * Mathf.Pi / 2);
        var scale = new Vector3(size.Z / 12, size.Y / 11, size.X / 10);
        _hotelLots[variant].Add(new Transform3D(rotation * Basis.FromScale(scale), center));
        var bounds = new Aabb(center - new Vector3(size.X, 0, size.Z) * .5f, size);
        if (side > 0 && half > 0)
            PlaceCafeTerrace(lot, bounds);
        return bounds;
    }

    private void PlaceCafeTerrace(BuildingLot lot, Aabb building)
    {
        Footprint block = BlockFootprint(lot.Column, lot.Row);
        float width = block.Max.X - building.End.X - .32f;
        float z = building.GetCenter().Z;
        if (width < 1.15f || Mathf.Abs(z - (block.Max.Y - 4f)) < 1.9f)
            return;

        // The café sits wholly between the façade and the curb. Rotate the
        // screen toward the building and compress the dais to the setback.
        float fit = Mathf.Min(.86f, width / 3.1f);
        var pose = new Basis(Vector3.Up, -Mathf.Pi * .5f) * Basis.FromScale(new Vector3(.88f, .87f, fit));
        var center = new Vector3(building.End.X + width * .5f + .035f, .073f, z);
        _terraceLots[lot.Row % 2].Add(new Transform3D(pose, center));
        var half = new Vector2(3.1f * fit * .5f, 1.05f * .88f);
        _occupiedCurbs.Add(new Footprint(new Vector2(center.X, center.Z) - half,
            new Vector2(center.X, center.Z) + half));
    }

    private void GenerateBeach(BoulevardLighting lighting)
    {
        var paint = HighwayBeacons.SignalMaterial;
        AddChild(new MeshInstance3D
        {
            Name = "BayAirship",
            Mesh = BayAirship.Build(),
            MaterialOverride = BayAirship.SharedMaterial,
            Position = new Vector3(CityMaxX() + 36f, 38f, CityCenterZ() + 84f),
            RotationDegrees = new Vector3(0, 18, -9),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        _facadeFinish ??= new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shader/facade_finish.gdshader") };
        for (int i = 0; i < _hotelLots.Length; ++i)
        {
            if (_hotelLots[i].Count == 0) continue;
            var building = i switch { 3 => OrbitDiner.Build(), 4 => PlazaArcade.Build(), _ => DecoHotel.Build(i) };
            AddInstancedBatch($"DecoHotel{i}", _hotelLots[i], _facadeFinish, building, false);
            foreach (Transform3D lot in _hotelLots[i])
                lighting.Facade(lot, i);
        }

        for (int i = 0; i < _terraceLots.Length; ++i)
            AddInstancedBatch($"CafeTerrace{i}", _terraceLots[i], _facadeFinish, SidewalkCafe.Build(i), false);

        // Beach furniture is beyond the solid rail. Surface and props are
        // anchored to the actual city extent, independent of the skyline.
        float x = CityMaxX() + 4f;
        float start = CityMinZ() - 4f;
        float length = CityDepth() + 8f;
        var gulls = HarborGulls.Create(new Vector3(x + 17f, 16f, start + 65f), AccessibilitySettings.ReducedMotion);
        _gullMotion = gulls.MaterialOverride as ShaderMaterial;
        AddChild(gulls);
        AddChild(new MeshInstance3D
        {
            Name = "SunsetMarker", Mesh = IslandMarquee.Build(), MaterialOverride = paint,
            Position = new Vector3(x + 4.66f, .24f, start + 45f),
            RotationDegrees = new Vector3(0, 27, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        var deck = new List<Transform3D>();
        var stands = new List<Transform3D>();
        var chairs = new List<Transform3D>();
        var people = new[] { new List<Transform3D>(), new List<Transform3D>(), new List<Transform3D>() };
        var boardwalk = new List<Transform3D>();
        var palms = new List<Transform3D>();
        var kiosks = new List<Transform3D>();
        var flowers = new List<Transform3D>();
        var boardhire = new List<Transform3D>();
        var bikeRacks = new List<Transform3D>();
        var pierpole = new List<Transform3D>();
        int bays = Mathf.Max(1, Mathf.FloorToInt(length / 11f));
        for (int i = 0; i < bays; i++)
        {
            float z = start + (i + .5f) * length / bays;
            if (i % 3 != 0)
                flowers.Add(new Transform3D(new Basis(Vector3.Up, Mathf.Pi / 2), new Vector3(x + .95f, .29f, z + 3f)));
            if (i % 4 == 2)
                bikeRacks.Add(new Transform3D(new Basis(Vector3.Up, Mathf.Pi * .5f),
                    new Vector3(x + 3.16f, .292f, z - 3.8f)));
            if (i % 6 == 3)
                boardhire.Add(new Transform3D(new Basis(Vector3.Up, .97f), new Vector3(x + 6.5f, .23f, z - 3.2f)));
            if (i % 2 == 0)
                pierpole.Add(new Transform3D(new Basis(Vector3.Up, 0), new Vector3(x + .52f, .29f, z - 4f)));
            if (i % 4 == 0)
                kiosks.Add(new Transform3D(new Basis(Vector3.Up, 1.28f), new Vector3(x + 8.6f, .23f, z)));
            float height = .87f + (i * 17 % 7) * .098f;
            var pose = new Basis(Vector3.Up, 1.18f * i) * Basis.FromScale(Vector3.One * height);
            palms.Add(new Transform3D(pose, new Vector3(x + .91f, .14f, z)));
            if (i % 6 == 3)
                stands.Add(new Transform3D(new Basis(Vector3.Up, 1.13f), new Vector3(x + 10, .23f, z)));
            else if (i % 4 != 0)
                chairs.Add(new Transform3D(new Basis(Vector3.Up, -1.21f + i % 3 * .24f),
                    new Vector3(x + 8f + i % 4 * 2.1f, .23f, z)));
            if (i % 3 != 0)
                people[(i / 2) % 3].Add(new Transform3D(new Basis(Vector3.Up, i % 2 * Mathf.Pi + .24f),
                    new Vector3(x + 3.22f, .29f, z + (i * 7 % 5) - 2f)));
            if (i % 2 == 0)
                people[(i + 1) % 3].Add(new Transform3D(new Basis(Vector3.Up, i % 3 * .35f),
                    new Vector3(x + 5.55f, .23f, z + 3.65f)));
        }
        deck.Add(CreateScaledUnitBoxTransform(new Vector3(19f, 1f, length), new Vector3(x + 9.5f, .23f, CityCenterZ())));
        boardwalk.Add(CreateScaledUnitBoxTransform(new Vector3(4.5f, .07f, length), new Vector3(x + 2.25f, .255f, CityCenterZ())));
        _foreshore = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shader/foreshore.gdshader") };
        SetForeshoreMotion(AccessibilitySettings.ReducedMotion);
        AddInstancedBatch("CoralSand", deck, _foreshore,
            new PlaneMesh { Size = Vector2.One, SubdivideWidth = 9 }, false);
        AddInstancedBatch("Boardwalk", boardwalk, new StandardMaterial3D { AlbedoColor = new Color("dbabbd") }, shadows:false);
        AddInstancedBatch("IslandPlanter", flowers, paint, IslandPlanter.Build(), false);
        AddInstancedBatch("BoardHire", boardhire, paint, BoardHire.Build(), false);
        AddInstancedBatch("PromenadeBikes", bikeRacks, paint, PromenadeRack.Build(), false);
        AddInstancedBatch("PierLamp", pierpole, paint, PierLamp.Build(), false);
        AddInstancedBatch("BeachKiosks", kiosks, paint, JuiceHut.Build(), false);
        AddInstancedBatch("Sunbeds", chairs, paint, BeachClub.Build(), false);
        AddInstancedBatch("WatchStations", stands, paint, LifeguardTower.Build(), false);
        for (int i = 0; i < people.Length; i++)
            AddInstancedBatch(i == 0 ? "Promenade" : $"Promenade{i}", people[i], PromenadeCrowd.SharedMaterial,
                PromenadeCrowd.BuildVariant(i), false);
        foreach (var pose in palms) lighting.Palm(pose);
        DistantSkyline.AddPalmBand(this, "CoastalPalms", palms,
            new Aabb(new Vector3(x - 7, -1, start - 6), new Vector3(16, 20, length + 12)));
    }

    private void GenerateStreetPalms(BoulevardLighting lighting)
    {
        // The skyline follows the camera. Street trees belong to the static
        // blocks, so they stay anchored at corners and hide with the city.
        using var rng = new RandomNumberGenerator { Seed = _rng.Seed + 317 };
        var palms = new List<Transform3D>();
        for (int row = 0; row < CityRowCount(); row++)
        for (int column = 0; column < CityColumnCount(); column++)
        {
            var block = BlockFootprint(column, row);
            if (block.Max.X - block.Min.X < 9f || block.Max.Y - block.Min.Y < 9f) continue;
            for (int corner = 0; corner < 2; corner++)
            {
                bool east = (row + column + corner) % 2 == 0;
                float x = east ? block.Max.X - 0.86f : block.Min.X + 0.86f;
                float z = corner == 0 ? block.Min.Y + 4f : block.Max.Y - 4f;
                var center = new Vector2(x, z);
                var trunk = new Footprint(center - Vector2.One, center + Vector2.One);
                if (_repairShopFootprints.Any(shop => shop.Intersects(trunk))) continue;
                float scale = rng.RandfRange(0.84f, 1.26f);
                var basis = new Basis(Vector3.Up, rng.RandfRange(0f, Mathf.Tau)) * Basis.FromScale(Vector3.One * scale);
                palms.Add(new Transform3D(basis, new Vector3(x, -0.10f, z)));
                _occupiedCurbs.Add(trunk);
            }
        }
        foreach (var pose in palms) lighting.Palm(pose);
        DistantSkyline.AddPalmBand(this, "StreetPalms", palms,
            new Aabb(new Vector3(CityMinX() - 6f, -1f, CityMinZ() - 6f),
                new Vector3(CityWidth() + 12f, 16f, CityDepth() + 12f)));
    }

    private void GenerateCornerBeacons()
    {
        // Keep the coast intersections legible without putting another
        // collision object in the driving or repair lanes.
        var beacons = new List<Transform3D>();
        for (int row = 1; row <= CityRowCount(); row++)
        {
            float z = HorizontalStreetCoordinate(row) - HorizontalStreetWidth(row) * .5f;
            var coast = new Vector3(CityMaxX() + 1.10f, .075f, z - .65f);
            beacons.Add(new Transform3D(new Basis(Vector3.Up, -2.60f), coast));
        }

        for (int row = 0; row < CityRowCount(); row++)
        for (int column = 1; column + 1 < CityColumnCount(); column++)
        {
            if ((row + column) % 2 == 0 || IsRepairShopSlot(column, row)) continue;
            Footprint lot = BlockFootprint(column, row);
            Vector2 baseCenter = new(lot.Min.X + .9f, lot.Min.Y + .85f);
            Vector2 clearance = new(.52f, .53f);
            var foot = new Footprint(baseCenter - clearance, baseCenter + clearance);
            if (_occupiedCurbs.Any(o => o.Intersects(foot)) ||
                _repairShopFootprints.Any(o => o.Intersects(foot))) continue;
            _occupiedCurbs.Add(foot);
            var position = new Vector3(baseCenter.X, .074f, baseCenter.Y);
            beacons.Add(new Transform3D(new Basis(Vector3.Up, -2.60f), position));
        }

        AddInstancedBatch("CrossingBeacons", beacons, HighwayBeacons.SignalMaterial, IntersectionBeacon.Build(), false);
    }

    private void GenerateTaxiStands()
    {
        // All shelters use one mesh and material. Try the middle of a free curb,
        // away from the corner palms. No gameplay RNG or new traffic obstacles.
        var stands = new List<Transform3D>();
        for (int row = 0; row < CityRowCount(); row++)
        for (int column = 0; column < CityColumnCount(); column++)
        {
            if ((row + column) % 2 == 1 || IsRepairShopSlot(column, row)) continue;
            Footprint block = BlockFootprint(column, row);
            Vector2 midpoint = (block.Min + block.Max) * .5f;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                int face = (row + column / 2 + attempt) % 4;
                bool horizontal = face % 2 == 0;
                Vector2 center = face switch
                {
                    0 => new Vector2(midpoint.X, block.Min.Y + 1.1f),
                    1 => new Vector2(block.Min.X + 1.1f, midpoint.Y),
                    2 => new Vector2(midpoint.X, block.Max.Y - 1.1f),
                    _ => new Vector2(block.Max.X - 1.1f, midpoint.Y)
                };
                var half = horizontal ? new Vector2(1.72f, .89f) : new Vector2(.89f, 1.72f);
                var area = new Footprint(center - half, center + half);
                if (!block.Contains(area) || _occupiedCurbs.Any(item => item.Intersects(area)) ||
                    _repairShopFootprints.Any(shop => shop.Intersects(area))) continue;
                stands.Add(new Transform3D(new Basis(Vector3.Up, face * Mathf.Pi * .5f),
                    new Vector3(center.X, .035f, center.Y)));
                break;
            }
        }
        _occupiedCurbs.Clear();
        if (stands.Count > 0)
            AddInstancedBatch("TaxiStandBatch", stands, null, CurbFurniture.BuildShelter());
    }

    private void WarnBuildingCapacity(int requested, int generated, int candidateCapacity)
    {
        if (_buildingCapacityWarningEmitted) return;

        _buildingCapacityWarningEmitted = true;
        BuildingCapacityWarningCount++;
        GD.PushWarning($"TrackBuilder: building capacity reached; requested {requested}, generated {generated}, candidate capacity {candidateCapacity}.");
    }

    private Footprint BlockFootprint(int column, int row)
    {
        float x0 = VerticalStreetCoordinate(column) + VerticalStreetWidth(column) * 0.5f;
        float x1 = VerticalStreetCoordinate(column + 1) - VerticalStreetWidth(column + 1) * 0.5f;
        float z0 = HorizontalStreetCoordinate(row) + HorizontalStreetWidth(row) * 0.5f;
        float z1 = HorizontalStreetCoordinate(row + 1) - HorizontalStreetWidth(row + 1) * 0.5f;
        return new Footprint(new Vector2(x0, z0), new Vector2(x1, z1));
    }

    private void AddBuildingCollision(Aabb bounds, int buildingIndex)
    {
        Vector3 size = bounds.Size;
        size.X = Mathf.Max(1.0f, size.X * 0.86f);
        size.Y = Mathf.Max(1.5f, size.Y);
        size.Z = Mathf.Max(1.0f, size.Z * 0.86f);

        var body = new StaticBody3D
        {
            Name = $"WorldCollider{buildingIndex:000}",
            Position = bounds.GetCenter(),
            CollisionLayer = 1,
            CollisionMask = 0
        };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        AddChild(body);
    }

    private void PlaceDecorations()
    {
        // Rooftop props (water towers, billboards, plant, masts, penthouses)
        // replace the imported ground-level chimneys and tanks.
        if (_decorationMeshes.Length == 0 || _roofAnchors.Count == 0) return;
        var used = new bool[_roofAnchors.Count];
        int placed = 0;
        int attempts = 0;
        int attemptBudget = Mathf.Max(DecorationCount * 16, 64);
        while (placed < DecorationCount && attempts < attemptBudget)
        {
            attempts++;
            int roofIndex = _rng.RandiRange(0, _roofAnchors.Count - 1);
            if (used[roofIndex]) continue;
            RoofAnchor anchor = _roofAnchors[roofIndex];
            int model = _rng.RandiRange(0, _decorationMeshes.Length - 1);
            Node3D deco = CreateKitInstance(_decorationMeshes[model]);
            deco.Rotation = Vector3.Up * _rng.RandfRange(0f, Mathf.Tau);
            float target = RandomRangeOrdered(DecorationFootprintMin, DecorationFootprintMax);
            target = Mathf.Min(target, anchor.HalfExtent * 1.30f);
            if (target < 1.8f)
            {
                deco.Free();
                continue;
            }
            ScaleAndGroundNode(deco, target);
            if (!TryGetLocalVisualBounds(deco, out Aabb propBounds))
            {
                deco.Free();
                continue;
            }
            if (Mathf.Max(propBounds.Size.X, propBounds.Size.Z) * 0.5f > anchor.HalfExtent + 0.30f)
            {
                deco.Free();
                continue;
            }
            Vector3 center = propBounds.GetCenter();
            deco.Position += new Vector3(anchor.Center.X - center.X, anchor.RoofY + 0.01f - propBounds.Position.Y, anchor.Center.Y - center.Z);
            if (TryCollectSceneMeshTransforms(deco, out List<SceneMeshTransform> visualMeshes))
            {
                AddSceneMeshTransforms(visualMeshes);
                StripBatchedSceneMeshes(deco);
            }
            AddChild(deco);
            deco.Name = $"Decoration{placed:000}";
            used[roofIndex] = true;
            placed++;
        }
    }

    private static void StripBatchedSceneMeshes(Node node)
    {
        foreach (Node child in node.GetChildren())
        {
            if (child is MeshInstance3D)
                child.Free();
            else
                StripBatchedSceneMeshes(child);
        }
    }

    private void AddSceneMeshTransforms(List<SceneMeshTransform> visualMeshes, Color? tint = null)
    {
        foreach (SceneMeshTransform visualMesh in visualMeshes)
        {
            ulong meshId = visualMesh.Mesh.GetInstanceId();
            ulong materialId = visualMesh.Material?.GetInstanceId() ?? 0UL;
            var key = (meshId, materialId);

            if (!_sceneMeshBatches.TryGetValue(key, out SceneMeshBatch batch))
            {
                batch = new SceneMeshBatch(visualMesh.Mesh, visualMesh.Material);
                _sceneMeshBatches.Add(key, batch);
            }

            batch.Transforms.Add(visualMesh.Transform);
            batch.Tints.Add(tint ?? Colors.White);
            batch.Tinted |= tint.HasValue && tint.Value != Colors.White;
        }
    }

    private static bool TryCollectSceneMeshTransforms(Node3D root, out List<SceneMeshTransform> visualMeshes)
    {
        visualMeshes = new List<SceneMeshTransform>();
        bool hasMesh = false;
        bool canBatch = CollectSceneMeshTransforms(root, Transform3D.Identity, true, visualMeshes, ref hasMesh);
        return canBatch && hasMesh;
    }

    private static bool CollectSceneMeshTransforms(
        Node node,
        Transform3D parentTransform,
        bool parentVisible,
        List<SceneMeshTransform> visualMeshes,
        ref bool hasMesh)
    {
        Transform3D localTransform = parentTransform;
        bool visible = parentVisible;
        if (node is Node3D node3D)
        {
            localTransform = parentTransform * node3D.Transform;
            visible &= node3D.Visible;
        }

        if (node is MeshInstance3D meshInstance)
        {
            if (!visible)
                return true;

            hasMesh = true;
            if (meshInstance.Mesh == null || meshInstance.MaterialOverlay != null)
                return false;

            for (int surface = 0; surface < meshInstance.Mesh.GetSurfaceCount(); surface++)
            {
                if (meshInstance.GetSurfaceOverrideMaterial(surface) != null)
                    return false;
            }

            visualMeshes.Add(new SceneMeshTransform(meshInstance.Mesh, meshInstance.MaterialOverride, localTransform));
        }
        else if (node is GeometryInstance3D)
        {
            return false;
        }

        foreach (Node child in node.GetChildren())
        {
            if (!CollectSceneMeshTransforms(child, localTransform, visible, visualMeshes, ref hasMesh))
                return false;
        }

        return true;
    }

    private void BuildCityLayout()
    {
        int columns = CityColumnCount();
        int rows = CityRowCount();

        _blockWidths = BuildBlockSizes(columns);
        _blockDepths = BuildBlockSizes(rows);
        _verticalStreetWidths = BuildStreetWidths(columns + 1, columns);
        _horizontalStreetWidths = BuildStreetWidths(rows + 1, rows);
        _verticalStreetCenters = BuildStreetCenters(_blockWidths, _verticalStreetWidths);
        _horizontalStreetCenters = BuildStreetCenters(_blockDepths, _horizontalStreetWidths);
    }

    private float[] BuildBlockSizes(int blockCount)
    {
        var sizes = new float[blockCount];
        float jitter = Mathf.Max(0.0f, CityBlockSizeJitter);

        for (int i = 0; i < blockCount; i++)
        {
            float centerBias = 1.0f - 0.08f * DowntownWeight(i, blockCount);
            sizes[i] = Mathf.Max(16.0f, CityBlockSize * centerBias + _rng.RandfRange(-jitter, jitter));
        }

        return sizes;
    }

    private float[] BuildStreetWidths(int streetCount, int blockCount)
    {
        var widths = new float[streetCount];
        float sideMin = Mathf.Min(SideStreetMinWidthMultiplier, SideStreetMaxWidthMultiplier);
        float sideMax = Mathf.Max(SideStreetMinWidthMultiplier, SideStreetMaxWidthMultiplier);

        for (int i = 0; i < streetCount; i++)
        {
            bool isPerimeter = i == 0 || i == streetCount - 1;
            bool isMainAvenue = IsPrimaryAvenue(i, blockCount);
            float multiplier = isMainAvenue
                ? MainAvenueWidthMultiplier
                : _rng.RandfRange(sideMin, sideMax);

            if (isPerimeter)
                multiplier = Mathf.Max(multiplier, 1.05f);

            widths[i] = Mathf.Max(8.0f, TrackWidth * multiplier);
        }

        return widths;
    }

    private static float[] BuildStreetCenters(float[] blockSizes, float[] streetWidths)
    {
        var centers = new float[streetWidths.Length];

        for (int i = 1; i < streetWidths.Length; i++)
        {
            centers[i] = centers[i - 1]
                + streetWidths[i - 1] * 0.5f
                + blockSizes[i - 1]
                + streetWidths[i] * 0.5f;
        }

        float minEdge = centers[0] - streetWidths[0] * 0.5f;
        float maxEdge = centers[^1] + streetWidths[^1] * 0.5f;
        float centerOffset = (minEdge + maxEdge) * 0.5f;

        for (int i = 0; i < centers.Length; i++)
            centers[i] -= centerOffset;

        return centers;
    }

    private bool IsPrimaryAvenue(int streetIndex, int blockCount)
    {
        float cityMid = blockCount * 0.5f;
        return Mathf.Abs(streetIndex - cityMid) < 0.75f;
    }

    private float DowntownWeight(int index, int count)
    {
        if (count <= 1) return 1.0f;

        float center = (count - 1) * 0.5f;
        float distance = Mathf.Abs(index - center) / Mathf.Max(1.0f, center);
        return 1.0f - Mathf.Clamp(distance, 0.0f, 1.0f);
    }

    private void AddLaneDashes(bool horizontal, float center, float width, float[] crossings, float[] widths)
    {
        bool avenue = width >= 14f;
        // Space the paint inside each actual block. The old world-space grid
        // sometimes skipped most of a short block or cut across a crossing.
        for (int i = 1; i < crossings.Length; i++)
        {
            float start = crossings[i - 1] + widths[i - 1] * .5f;
            float end = crossings[i] - widths[i] * .5f;
            int count = Mathf.Max(1, Mathf.RoundToInt((end - start) / 7f));
            float step = (end - start) / count;
            for (int j = 0; j < count; j++)
            {
                float along = start + (j + .5f) * step;
                Mark(_laneMarkerBatch, along, avenue ? -.145f : 0f, step * .57f, avenue ? .115f : .18f);
                if (!avenue) continue;
                Mark(_laneMarkerBatch, along, .145f, step * .57f, .115f);
                Mark(_laneDividerBatch, along, -width * .25f, step * .35f, .125f);
                Mark(_laneDividerBatch, along, width * .25f, step * .35f, .125f);
            }
        }

        void Mark(List<Transform3D> batch, float along, float offset, float length, float thickness)
        {
            Vector3 pos = horizontal ? new(along, .085f, center + offset) : new(center + offset, .085f, along);
            Vector3 size = horizontal ? new(length, 1f, thickness) : new(thickness, 1f, length);
            batch.Add(new Transform3D(Basis.FromScale(size), pos));
        }
    }

    private void AddCurbSegment(Vector3 size, Vector3 position, string name)
    {
        var transform = new Transform3D(Basis.FromScale(size), position);
        if (StableNameIndex(name) % 2 == 0)
            _curbWhiteBatch.Add(transform);
        else
            _curbRedBatch.Add(transform);
    }

    private static void AddLightCandidate(List<LightCandidate> candidates, Vector3 position, Vector3 forward)
    {
        candidates.Add(new LightCandidate(position, forward.Normalized()));
    }

    private Vector3 BlockCenter(int column, int row)
    {
        float x0 = VerticalStreetCoordinate(column) + VerticalStreetWidth(column) * 0.5f;
        float x1 = VerticalStreetCoordinate(column + 1) - VerticalStreetWidth(column + 1) * 0.5f;
        float z0 = HorizontalStreetCoordinate(row) + HorizontalStreetWidth(row) * 0.5f;
        float z1 = HorizontalStreetCoordinate(row + 1) - HorizontalStreetWidth(row + 1) * 0.5f;
        return new Vector3((x0 + x1) * 0.5f, 0.0f, (z0 + z1) * 0.5f);
    }

    private Vector2 BlockInteriorSize(int column, int row)
    {
        float x0 = VerticalStreetCoordinate(column) + VerticalStreetWidth(column) * 0.5f;
        float x1 = VerticalStreetCoordinate(column + 1) - VerticalStreetWidth(column + 1) * 0.5f;
        float z0 = HorizontalStreetCoordinate(row) + HorizontalStreetWidth(row) * 0.5f;
        float z1 = HorizontalStreetCoordinate(row + 1) - HorizontalStreetWidth(row + 1) * 0.5f;
        return new Vector2(Mathf.Max(2.0f, x1 - x0), Mathf.Max(2.0f, z1 - z0));
    }

    private Vector3 BuildingSlotOffset(int column, int row, int slot)
    {
        Vector2 blockSize = BlockInteriorSize(column, row);
        float xSign = slot % 2 == 0 ? -1.0f : 1.0f;
        float zSign = slot / 2 % 2 == 0 ? -1.0f : 1.0f;
        float marginX = Mathf.Max(2.0f, Mathf.Min(BuildingSetback, blockSize.X * 0.2f));
        float marginZ = Mathf.Max(2.0f, Mathf.Min(BuildingSetback, blockSize.Y * 0.2f));

        return new Vector3(
            xSign * Mathf.Max(0.0f, blockSize.X * 0.25f - marginX * 0.25f) + _rng.RandfRange(-BuildingJitter, BuildingJitter) * 0.35f,
            0.0f,
            zSign * Mathf.Max(0.0f, blockSize.Y * 0.25f - marginZ * 0.25f) + _rng.RandfRange(-BuildingJitter, BuildingJitter) * 0.35f
        );
    }

    private float OrthogonalRotation()
    {
        return _rng.RandiRange(0, 3) * Mathf.Pi * 0.5f;
    }

    private static int StableNameIndex(string name)
    {
        int result = 0;
        for (int i = 0; i < name.Length; i++)
        {
            if (char.IsDigit(name[i]))
                result = result * 10 + name[i] - '0';
        }

        return result;
    }

    private int CityColumnCount()
    {
        return Math.Max(1, CityColumns);
    }

    private int CityRowCount()
    {
        return Math.Max(1, CityRows);
    }

    private float VerticalStreetCoordinate(int column)
    {
        return _verticalStreetCenters[Mathf.Clamp(column, 0, _verticalStreetCenters.Length - 1)];
    }

    private float HorizontalStreetCoordinate(int row)
    {
        return _horizontalStreetCenters[Mathf.Clamp(row, 0, _horizontalStreetCenters.Length - 1)];
    }

    private float VerticalStreetWidth(int column)
    {
        return _verticalStreetWidths[Mathf.Clamp(column, 0, _verticalStreetWidths.Length - 1)];
    }

    private float HorizontalStreetWidth(int row)
    {
        return _horizontalStreetWidths[Mathf.Clamp(row, 0, _horizontalStreetWidths.Length - 1)];
    }

    internal Rect2 BeachMapBounds => _vancouverMap != null
        ? new Rect2(-MaxHalfX, -MaxHalfZ, MaxHalfX * 2f, MaxHalfZ * 2f)
        : new Rect2(CityMaxX() + 4f, CityMinZ() - 4f, 19f, CityDepth() + 8f);

    private float CityMinX()
    {
        return _verticalStreetCenters[0] - _verticalStreetWidths[0] * 0.5f;
    }

    private float CityMaxX()
    {
        return _verticalStreetCenters[^1] + _verticalStreetWidths[^1] * 0.5f;
    }

    private float CityMinZ()
    {
        return _horizontalStreetCenters[0] - _horizontalStreetWidths[0] * 0.5f;
    }

    private float CityMaxZ()
    {
        return _horizontalStreetCenters[^1] + _horizontalStreetWidths[^1] * 0.5f;
    }

    private float CityCenterX()
    {
        return (CityMinX() + CityMaxX()) * 0.5f;
    }

    private float CityCenterZ()
    {
        return (CityMinZ() + CityMaxZ()) * 0.5f;
    }

    private float CityWidth()
    {
        return CityMaxX() - CityMinX();
    }

    private float CityDepth()
    {
        return CityMaxZ() - CityMinZ();
    }

    private float RandomRangeOrdered(float min, float max)
    {
        float orderedMin = Mathf.Min(min, max);
        float orderedMax = Mathf.Max(min, max);
        return _rng.RandfRange(orderedMin, orderedMax);
    }

    private static void ScaleAndGroundNode(Node3D node, float targetFootprint)
    {
        if (targetFootprint <= 0.0f) return;

        if (TryGetLocalVisualBounds(node, out Aabb bounds) == false) return;

        float footprint = Mathf.Max(bounds.Size.X, bounds.Size.Z);
        if (footprint <= 0.001f) return;

        float scale = targetFootprint / footprint;
        node.Scale *= scale;
        node.Position += Vector3.Up * -bounds.Position.Y * scale;
    }

    private static bool TryGetLocalVisualBounds(Node root, out Aabb bounds)
    {
        bool hasBounds = false;
        bounds = new Aabb();
        AccumulateVisualBounds(root, Transform3D.Identity, ref bounds, ref hasBounds);
        return hasBounds;
    }

    private static void AccumulateVisualBounds(Node node, Transform3D parentTransform, ref Aabb bounds, ref bool hasBounds)
    {
        Transform3D localTransform = parentTransform;
        if (node is Node3D node3D)
            localTransform = parentTransform * node3D.Transform;

        if (node is MeshInstance3D meshInstance && meshInstance.Mesh != null)
        {
            Aabb transformedBounds = TransformAabb(localTransform, meshInstance.GetAabb());
            if (hasBounds)
                bounds = bounds.Merge(transformedBounds);
            else
            {
                bounds = transformedBounds;
                hasBounds = true;
            }
        }

        foreach (Node child in node.GetChildren())
            AccumulateVisualBounds(child, localTransform, ref bounds, ref hasBounds);
    }

    private static Aabb TransformAabb(Transform3D transform, Aabb aabb)
    {
        Vector3 start = aabb.Position;
        Vector3 end = aabb.Position + aabb.Size;
        Vector3 min = new(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
        Vector3 max = new(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);

        for (int x = 0; x <= 1; x++)
        {
            for (int y = 0; y <= 1; y++)
            {
                for (int z = 0; z <= 1; z++)
                {
                    Vector3 point = transform * new Vector3(
                        x == 0 ? start.X : end.X,
                        y == 0 ? start.Y : end.Y,
                        z == 0 ? start.Z : end.Z
                    );

                    min = new Vector3(
                        Mathf.Min(min.X, point.X),
                        Mathf.Min(min.Y, point.Y),
                        Mathf.Min(min.Z, point.Z)
                    );
                    max = new Vector3(
                        Mathf.Max(max.X, point.X),
                        Mathf.Max(max.Y, point.Y),
                        Mathf.Max(max.Z, point.Z)
                    );
                }
            }
        }

        return new Aabb(min, max - min);
    }

    private readonly record struct LightCandidate(Vector3 Position, Vector3 Forward);
}
