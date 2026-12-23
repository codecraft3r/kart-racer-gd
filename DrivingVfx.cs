using Godot;

/// <summary>
/// High-performance visual juice: Headlights, neon underglow, speed streaks,
/// exhaust flames, brake lamps, and drift spark/smoke particles for the taxi.
/// </summary>
public partial class DrivingVfx : Node3D
{
    private Kart _kart;
    private MeshInstance3D _streaks;
    private ShaderMaterial _streakMaterial;
    private static Shader _trailShader;
    private static ArrayMesh _trailMesh;
    private static readonly StringName TrailParam = new("trail");
    private static readonly StringName TrailShapeParam = new("trail_shape");
    private Vector4 _trailShape;
    private Color _lastStreakColor;
    private MeshInstance3D _exhaust;
    private static ArrayMesh _jetMesh;
    private float _nitrousSeconds;
    private SpotLight3D _headlightSpot;
    private OmniLight3D _underglow;
    private ShaderMaterial _roadContact;
    private static readonly StringName ContactGlow = new("tube");
    private static readonly StringName ContactLamps = new("lamps");
    private Color _lastGlow = Colors.White;
    private Vector3 _lastLamps;
    private MeshInstance3D[] _driftSparks;
    private StandardMaterial3D _driftSparkMaterial;
    private float _sparkTimer;
    private bool _lightBudgetApplied;
    private int _lastVehicleOption = -1;

    private Color? _glowColor;
    private bool _noGlow;
    private bool _prismatic;
    private Color _trailBaseColor = new(0.0f, 0.9f, 1.0f);
    private Color _trailHotColor = new(1.0f, 0.08f, 0.52f);

    public void SetCosmetics(string glowId, string trailId)
    {
        _glowColor = Swatch(glowId, CosmeticCatalog.CosmeticSlot.Underglow);
        _noGlow = glowId == "underglow_none";
        _prismatic = glowId == "prismatic";
        _lastVehicleOption = -1; // Refresh visibility even when changing the same cab.
        Color? trail = Swatch(trailId, CosmeticCatalog.CosmeticSlot.DriftTrail);
        _trailBaseColor = trail ?? new Color(0.0f, 0.9f, 1.0f);
        _trailHotColor = trailId switch
        {
            "cyan_plasma" => new Color(0.75f, 1.0f, 1.0f),
            "magenta_smoke" => new Color(1.0f, 0.45f, 0.85f),
            "nitro_blue" => new Color(0.55f, 0.85f, 1.0f),
            "gold_confetti" => new Color(1.0f, 0.95f, 0.55f),
            "sparks" => new Color(1.0f, 0.46f, 0.02f),
            _ => new Color(1.0f, 0.08f, 0.52f)
        };
    }

    private static Color? Swatch(string id, CosmeticCatalog.CosmeticSlot slot)
        => CosmeticCatalog.Find(id) is { } item && item.Slot == slot
            ? Color.FromString(item.HexColor, Colors.White) : null;

    private static Color PrismaticColor()
    {
        if (AccessibilitySettings.ReducedMotion)
            return Color.FromHsv(0.58f, 0.75f, 1.0f); // static, pleasant cyan-violet
        float hue = (Time.GetTicksMsec() % 6000UL) / 6000.0f;
        return Color.FromHsv(hue, 0.85f, 1.0f);
    }

    public override void _Ready()
    {
        _kart = GetParent()?.GetParent() as Kart ?? GetParent() as Kart;
        
        _streakMaterial = new ShaderMaterial
        {
            Shader = _trailShader ??= GD.Load<Shader>("res://assets/shader/tire_ribbon.gdshader")
        };
        _streaks = new MeshInstance3D
        {
            Name = "TireRibbons",
            Mesh = _trailMesh ??= BuildTireRibbons(),
            MaterialOverride = _streakMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 5f,
            Visible = false
        };
        AddChild(_streaks);

        // Keep the tail lamps clear at cruise. Both boost plumes share a draw.
        if (_kart != null) _kart.NitrousFired += OnNitrous;
        _exhaust = new MeshInstance3D
        {
            Name = "ExhaustGlow",
            Mesh = _jetMesh ??= BuildJets(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
            Position = new Vector3(0, 0.015f, -1.41f)
        };
        AddChild(_exhaust);

        // Reserve render layer 2 for unlit highway signals. GLES still requests
        // light permutations on unshaded geometry unless we explicitly mask it.
        // Headlight cones hit the asphalt on layer 3. A beam sweeping over
        // city decorations must not compile spot variants of every material.
        _headlightSpot = new SpotLight3D
        {
            Name = "HeadlightSpot",
            LightCullMask = 4,
            Position = new Vector3(0, 0.42f, 1.40f),
            RotationDegrees = new Vector3(-8.0f, 180f, 0), // Forward is +Z on the cab.
            SpotRange = 26.0f,
            SpotAngle = 38.0f,
            LightColor = new Color(0.92f, 0.97f, 1.0f),
            LightEnergy = 1.85f,
            ShadowEnabled = false
        };
        AddChild(_headlightSpot);

        // Neon Chassis Underglow
        _underglow = new OmniLight3D
        {
            Name = "NeonUnderglow",
            LightCullMask = 4,
            Position = new Vector3(0, 0.14f, 0),
            OmniRange = 4.2f,
            LightColor = new Color(0.0f, 0.92f, 1.0f),
            LightEnergy = 1.25f,
            ShadowEnabled = false
        };
        AddChild(_underglow);

        // Drift Spark Particles
        _driftSparks = new MeshInstance3D[4];
        _driftSparkMaterial = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.85f, 0.1f),
            EmissionEnergyMultiplier = 3.0f,
            AlbedoColor = new Color(1.0f, 0.85f, 0.1f, 0.0f)
        };
        var driftSparkMesh = new SphereMesh { Radius = 0.08f, Height = 0.16f, RadialSegments = 12, Rings = 6 };
        for (int i = 0; i < 4; i++)
        {
            var spark = new MeshInstance3D
            {
                Name = $"DriftSpark{i}",
                Mesh = driftSparkMesh,
                MaterialOverride = _driftSparkMaterial,
                Position = new Vector3((i % 2 == 0 ? -0.48f : 0.48f), 0.05f, -0.85f),
                Visible = false
            };
            AddChild(spark);
            _driftSparks[i] = spark;
        }
    }

    private static ArrayMesh BuildJets()
    {
        using var builder = new SurfaceTool();
        builder.Begin(Mesh.PrimitiveType.Triangles);
        builder.SetMaterial(new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        });
        foreach (float x in new[] { -0.41f, 0.41f })
        {
            // Two nested tapered fans. The core ends before the violet tip.
            for (int layer = 0; layer < 2; ++layer)
            {
                float radius = layer == 0 ? 0.105f : 0.064f;
                var hot = layer == 0 ? new Color(0.03f, 0.66f, 1f) : new Color(0.95f, 1f, 1f);
                for (int i = 0; i < 4; ++i)
                {
                    builder.SetColor(hot);
                    for (int j = i; j <= i + 1; ++j)
                    {
                        float angle = j * Mathf.Pi * 0.5f;
                        builder.AddVertex(new Vector3(x + radius * Mathf.Cos(angle), radius * Mathf.Sin(angle), 0));
                    }
                    builder.SetColor(layer == 0 ? new Color(0.8f, 0.04f, 1f, 0f) : new Color(0.04f, 0.86f, 1f, 0.4f));
                    builder.AddVertex(new Vector3(x, 0f, layer == 0 ? -1.3f : -0.55f));
                }
            }
        }
        return builder.Commit();
    }

    private static ArrayMesh BuildTireRibbons()
    {
        using var builder = new SurfaceTool();
        builder.Begin(Mesh.PrimitiveType.Triangles);
        for (int side = -1; side <= 1; side += 2)
        {
            builder.SetUV2(new Vector2(side, 0));
            Vertex(0, 0); Vertex(1, 0); Vertex(1, 1);
            Vertex(0, 0); Vertex(1, 1); Vertex(0, 1);
        }
        return builder.Commit();

        void Vertex(float x, float y)
        {
            builder.SetUV(new Vector2(x, y));
            builder.AddVertex(new Vector3((x - .5f) * .168f, -.112f, -y));
        }
    }

    private void OnNitrous() => _nitrousSeconds = 0.48f;

    public override void _ExitTree()
    {
        if (IsInstanceValid(_kart)) _kart.NitrousFired -= OnNitrous;
        SetProcess(false);
    }

    private void ApplyLightBudget()
    {
        if (_lightBudgetApplied || _kart == null || !GodotObject.IsInstanceValid(_kart) || _headlightSpot == null || _underglow == null)
            return;

        // Every kart carried a realtime spot plus an omni. AI rivals keep their emissive
        // lenses and skip the clustered lights, which is where a full grid adds up.
        bool realtime = !_kart.IsAI;
        _headlightSpot.Visible = realtime;
        _underglow.Visible = realtime && !_noGlow;
        if (realtime)
        {
            _roadContact = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shader/cab_contact.gdshader") };
            _roadContact.SetShaderParameter("road_grain", GD.Load<Texture2D>("res://assets/shader/road_grain.res"));
            AddChild(new MeshInstance3D
            {
                Name = "RoadContact",
                Mesh = new PlaneMesh { Size = new Vector2(3.1f, 5.6f), CenterOffset = new Vector3(0f, 0f, -.59f) },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                MaterialOverride = _roadContact,
                Layers = 2,
                ExtraCullMargin = 1f
            });
        }
        if (!realtime)
        {
            // The base kart scene also has a pair of long-range spots.
            // The emissive headlamp lenses already identify approaching AI.
            foreach (string name in new[] { "HeadlightLeft", "HeadlightRight" })
                if (GetParent().GetNodeOrNull<SpotLight3D>(name) is { } spot)
                    spot.Visible = false;
        }
        _lightBudgetApplied = true;
    }

    public override void _Process(double delta)
    {
        ApplyLightBudget();
        using var perf = PerfProbe.Measure(PerfHotspot.DrivingVfxProcess);
        if (_kart == null || !GodotObject.IsInstanceValid(_kart)) return;

        if (_lastVehicleOption != _kart.VehicleOption)
        {
            _lastVehicleOption = _kart.VehicleOption;
            var body = GetParent()?.GetNodeOrNull<MeshInstance3D>("VehicleOptionVisual")?.Mesh;
            var axles = body != null && body.HasMeta("axles") ? body.GetMeta("axles").AsVector4()
                : new Vector4(.48f, .2f, .76f, -.82f);
            _trailShape.Z = axles.W;
            _trailShape.W = axles.X;
            _underglow.Visible = !_kart.IsAI && !_noGlow;
            _exhaust.Position = new Vector3(0f, .01f, _lastVehicleOption switch
            {
                1 => -1.41f, 2 or 3 or 4 => -1.62f, 5 => -1.70f, _ => -1.52f
            });
        }

        float dt = (float)delta;
        float speed = _kart.LinearVelocity.Length();
        float speedRatio = Mathf.Clamp(speed / Mathf.Max(1.0f, _kart.MaxForwardSpeed), 0.0f, 1.0f);
        float drift = _kart.DriftAmount;

        _nitrousSeconds = Mathf.Max(0f, _nitrousSeconds - dt);
        bool boosting = EndlessRoadMode.Instance?.IsBoostingFor(_kart) == true;
        bool showFlame = boosting || _nitrousSeconds > 0f;
        float boostFx = boosting ? 1f : Mathf.Clamp(_nitrousSeconds / .40f, 0f, 1f);
        if (AccessibilitySettings.ReducedMotion) boostFx *= .50f;
        float trailIntensity = Mathf.Clamp((speed - 7.0f) / 14.0f, 0.0f, 1.0f) * Mathf.Lerp(.19f, .8f, drift);
        trailIntensity = Mathf.Clamp(trailIntensity + .53f * boostFx, 0f, 1f);
        _streaks.Visible = trailIntensity > .057f;
        if (_streaks.Visible)
        {
            Color tint = drift > .45f ? _trailHotColor : _trailBaseColor.Lerp(new Color("fff3a8"), boostFx * .30f);
            tint.A = trailIntensity * (drift > .45f ? .72f : .54f);
            if (tint != _lastStreakColor)
            {
                _lastStreakColor = tint;
                _streakMaterial.SetShaderParameter(TrailParam, tint);
            }
            _trailShape.X = trailIntensity;
            _trailShape.Y = boostFx;
            _streakMaterial.SetShaderParameter(TrailShapeParam, _trailShape);
        }

        _exhaust.Visible = showFlame;
        if (showFlame)
        {
            float length = boosting ? 0.65f + 0.55f * speedRatio : Mathf.Min(1f, _nitrousSeconds * 5f);
            _exhaust.Scale = new Vector3(1f, 1f, length);
        }

        // Braking lamps
        bool braking = _kart.CurrentDriftPhase != Kart.DriftPhase.None || (speed > 2.0f && _kart.BrakeInputActive);
        _kart.StepWheels(dt, braking, showFlame);

        // Drift Sparks & Tire Friction Particles
        bool isDrifting = drift > 0.2f && speed > 5.0f;
        _sparkTimer += dt * 35.0f;
        if (isDrifting)
        {
            float chargeRatio = _kart.DriftMaxChargeTime > 0.001f ? _kart.DriftCharge / _kart.DriftMaxChargeTime : 0.0f;
            Color sparkColor = chargeRatio >= 0.75f
                ? new Color(1.0f, 0.95f, 0.2f) // Tier 3 Gold/Yellow
                : chargeRatio >= 0.35f
                    ? new Color(1.0f, 0.15f, 0.65f) // Tier 2 Hot Pink
                    : new Color(0.0f, 0.85f, 1.0f);  // Tier 1 Cyan
            _driftSparkMaterial.AlbedoColor = new Color(sparkColor.R, sparkColor.G, sparkColor.B, 0.85f);
            _driftSparkMaterial.Emission = sparkColor * 2.5f;
        }

        for (int i = 0; i < _driftSparks.Length; i++)
        {
            _driftSparks[i].Visible = isDrifting;
            if (isDrifting)
            {
                float jitterX = Mathf.Sin(_sparkTimer + i * 1.7f) * 0.12f;
                float jitterY = Mathf.Abs(Mathf.Cos(_sparkTimer * 1.3f + i)) * 0.14f;
                float jitterZ = -0.85f - Mathf.Abs(Mathf.Sin(_sparkTimer * 0.9f + i)) * 0.45f;
                float baseWheelX = (i % 2 == 0 ? -0.48f : 0.48f);
                _driftSparks[i].Position = new Vector3(baseWheelX + jitterX, -.19f + jitterY, jitterZ);
            }
        }

        if (!_kart.IsAI && !_noGlow)
        {
            _underglow.LightColor = _prismatic ? PrismaticColor() : _glowColor ??
                (drift > 0.35f ? new Color(1.0f, 0.05f, 0.6f) : new Color(0.0f, 0.9f, 1.0f));
            _underglow.LightEnergy = 1.0f + speedRatio * 0.6f;
        }
        if (_roadContact != null)
        {
            Color glow = _noGlow ? new Color(0, 0, 0, 0) : _underglow.LightColor;
            if (glow != _lastGlow)
                _roadContact.SetShaderParameter(ContactGlow, _lastGlow = glow);
            var lamps = new Vector3(braking ? 1 : 0, showFlame ? 1 : 0, Mathf.Snapped(speedRatio, .05f));
            if (lamps != _lastLamps)
                _roadContact.SetShaderParameter(ContactLamps, _lastLamps = lamps);
        }
    }
}
