using Godot;

/// <summary>
/// High-performance visual juice: Headlights, neon underglow, speed streaks,
/// exhaust flames, and drift spark/smoke particles for the taxi.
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

    // Grounded rear-wheel dust/smoke (one coherent system with the tire ribbon).
    private CpuParticles3D[] _dust;
    private ShaderMaterial _dustMaterial;
    private static Shader _dustShader;
    private static SphereMesh _dustMesh;
    private static readonly StringName SmokeParam = new("smoke");
    private static readonly StringName HeatParam = new("heat");
    private float _lastKnownSpeed;
    private float _puffTimer;
    private bool _wasAirborneProxy;
    private bool _dustVisible;
    private Color _lastDustColor = Colors.Transparent;
    private float _lastDustHeat = -1.0f;
    private Vector4 _lastDustEmission = new(float.NaN, float.NaN, float.NaN, float.NaN); // initialVel, scaleMax, damping, gravityY

    private Color? _glowColor;
    private bool _noGlow;
    private bool _prismatic;
    private Color _trailBaseColor = new(0.0f, 0.9f, 1.0f);
    private Color _trailHotColor = new(1.0f, 0.08f, 0.52f);

    // The 1.0, 1.3 and 0.9 spark jitter terms all repeat over 20*Tau, so the
    // timer can wrap seamlessly instead of growing without bound.
    private const float SparkPhasePeriod = Mathf.Tau * 20.0f;
    private static readonly Color TrailWarmColor = new(1.0f, 0.953f, 0.659f);
    private static readonly Color TrailBrakeColor = new(1.0f, 0.58f, 0.12f);
    private static readonly string[] BaseHeadlightNames = { "HeadlightLeft", "HeadlightRight" };

    private bool _realtimeLights;
    private bool _streaksVisible;
    private bool _exhaustVisible;
    private bool _sparksVisible;
    private int _lastSparkTier = -1;
    private float _lastExhaustLength = -1.0f;
    private float _boostFxSmoothed;
    private Vector4 _lastTrailShape = new(float.NaN, float.NaN, float.NaN, float.NaN);
    private Color _lastUnderglowColor = Colors.White;
    private float _lastUnderglowEnergy = -1.0f;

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
        // Quantized hue keeps the neon cycle but lets the light write be
        // skipped on the frames between steps.
        float hue = Mathf.Floor((Time.GetTicksMsec() % 6000UL) / 6000.0f * 64.0f) / 64.0f;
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

        SetupDust();
    }

    private void SetupDust()
    {
        _dustShader ??= GD.Load<Shader>("res://assets/shader/drivefx_smoke.gdshader");
        _dustMesh ??= new SphereMesh { Radius = 0.26f, Height = 0.52f, RadialSegments = 8, Rings = 4 };
        _dustMaterial = new ShaderMaterial { Shader = _dustShader };
        _dustMaterial.SetShaderParameter(SmokeParam, new Color(0.74f, 0.76f, 0.78f, 0.0f));
        _dustMaterial.SetShaderParameter(HeatParam, 0.0f);

        // Fade out over lifetime so puffs settle instead of popping.
        var fade = new Gradient();
        fade.SetColor(0, new Color(1f, 1f, 1f, 0.0f));
        fade.AddPoint(0.18f, new Color(1f, 1f, 1f, 0.85f));
        fade.SetColor(fade.GetPointCount() - 1, new Color(1f, 1f, 1f, 0.0f));

        _dust = new CpuParticles3D[2];
        for (int i = 0; i < 2; i++)
        {
            var p = new CpuParticles3D
            {
                Name = $"RearDust{i}",
                Mesh = _dustMesh,
                MaterialOverride = _dustMaterial,
                Emitting = false,
                Amount = 14,
                Lifetime = 0.58f,
                OneShot = false,
                Explosiveness = 0.02f,
                Randomness = 0.42f,
                LocalCoords = false,
                Direction = new Vector3(0f, 1.0f, -0.35f),
                Spread = 30.0f,
                Gravity = new Vector3(0f, 0.55f, 0f),
                InitialVelocityMin = 0.45f,
                InitialVelocityMax = 1.35f,
                DampingMin = 0.8f,
                DampingMax = 1.8f,
                ScaleAmountMin = 0.28f,
                ScaleAmountMax = 0.72f,
                ColorRamp = fade,
                Position = new Vector3(i == 0 ? -0.48f : 0.48f, 0.03f, -0.82f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false
            };
            AddChild(p);
            _dust[i] = p;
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

        // Every kart carried a realtime spot plus an omni. AI rivals and remote
        // human karts keep their emissive lenses and skip the clustered lights,
        // which is where a full grid adds up. Offline play keeps them even when
        // IsLocalPlayer is not set on a scene kart.
        bool networked = _kart.Multiplayer.HasMultiplayerPeer() && _kart.Multiplayer.MultiplayerPeer is not OfflineMultiplayerPeer;
        _realtimeLights = !_kart.IsAI && (_kart.IsLocalPlayer || !networked);
        _headlightSpot.Visible = _realtimeLights;
        _underglow.Visible = _realtimeLights && !_noGlow;
        if (_realtimeLights)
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
        if (!_realtimeLights)
        {
            // The base kart scene also has a pair of long-range spots.
            // The emissive headlamp lenses already identify approaching AI or
            // remote players.
            foreach (string name in BaseHeadlightNames)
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
            _lastTrailShape = new Vector4(float.NaN, float.NaN, float.NaN, float.NaN); // Force the next shape push.
            _lastExhaustLength = -1.0f;
            _lastDustEmission = new Vector4(float.NaN, float.NaN, float.NaN, float.NaN);
            _underglow.Visible = _realtimeLights && !_noGlow;
            _exhaust.Position = new Vector3(0f, .01f, _lastVehicleOption switch
            {
                1 => -1.41f, 2 or 3 or 4 => -1.62f, 5 => -1.70f, _ => -1.52f
            });
            // Keep smoke at the rear wheel contact points for this body.
            if (_dust != null)
            {
                for (int i = 0; i < _dust.Length; i++)
                    _dust[i].Position = new Vector3(i == 0 ? -axles.X : axles.X, 0.03f, axles.W);
            }
        }

        float dt = (float)delta;
        float speed = _kart.LinearVelocity.Length();
        float speedRatio = Mathf.Clamp(speed / Mathf.Max(1.0f, _kart.MaxForwardSpeed), 0.0f, 1.0f);
        float drift = _kart.DriftAmount;
        bool braking = _kart.CurrentDriftPhase != Kart.DriftPhase.None || (speed > 2.0f && _kart.BrakeInputActive);
        bool grounded = Mathf.Abs(_kart.LinearVelocity.Y) < 2.6f;

        _nitrousSeconds = Mathf.Max(0f, _nitrousSeconds - dt);
        bool boosting = EndlessRoadMode.Instance?.IsBoostingFor(_kart) == true;
        float targetBoostFx = boosting ? 1f : Mathf.Clamp(_nitrousSeconds / .40f, 0f, 1f);
        if (AccessibilitySettings.ReducedMotion) targetBoostFx *= .50f;
        float boostRate = targetBoostFx > _boostFxSmoothed ? 12.0f : 3.5f;
        _boostFxSmoothed = AccessibilitySettings.ReducedMotion ? targetBoostFx : Mathf.MoveToward(_boostFxSmoothed, targetBoostFx, boostRate * dt);
        float boostFx = _boostFxSmoothed;
        bool showFlame = boosting || _nitrousSeconds > 0f || _boostFxSmoothed > 0.02f;

        // Ribbon: drift/skid contrast is visible at speed, but cruise stays restrained.
        bool brakingSkid = braking && grounded && speed > 6.0f && drift < 0.22f;
        float driftSkid = Mathf.Clamp((speed - 5.0f) / 11.0f, 0.0f, 1.0f) * Mathf.Lerp(0.08f, 1.0f, drift);
        float brakeSkid = brakingSkid ? Mathf.Clamp((speed - 6.0f) / 16.0f, 0.0f, 1.0f) * 0.58f : 0.0f;
        float boostSkid = showFlame ? Mathf.Clamp((speed - 4.0f) / 10.0f, 0.0f, 1.0f) * 0.62f * boostFx : 0.0f;
        float trailIntensity = Mathf.Max(driftSkid, Mathf.Max(brakeSkid, boostSkid * 0.55f));
        trailIntensity = Mathf.Clamp(trailIntensity + boostSkid * 0.45f, 0f, 1f);
        bool showStreaks = trailIntensity > .055f;
        if (showStreaks != _streaksVisible)
        {
            _streaksVisible = showStreaks;
            _streaks.Visible = showStreaks;
        }
        if (showStreaks)
        {
            // Quantize before comparing so a slowly fading trail writes the
            // material once per visible step instead of every frame.
            Color tint = drift > .45f
                ? _trailHotColor
                : brakingSkid
                    ? TrailBrakeColor.Lerp(_trailBaseColor, 0.25f)
                    : _trailBaseColor.Lerp(TrailWarmColor, Mathf.Snapped(boostFx, 1f / 16f) * .34f);
            float alpha = drift > .45f
                ? Mathf.Lerp(0.42f, 0.78f, trailIntensity)
                : brakingSkid
                    ? Mathf.Lerp(0.24f, 0.52f, trailIntensity)
                    : Mathf.Lerp(0.16f, 0.46f, trailIntensity);
            tint.A = Mathf.Snapped(alpha, 1f / 32f);
            if (tint != _lastStreakColor)
            {
                _lastStreakColor = tint;
                _streakMaterial.SetShaderParameter(TrailParam, tint);
            }
            _trailShape.X = trailIntensity;
            _trailShape.Y = boostFx;
            var quantizedShape = new Vector4(
                Mathf.Snapped(_trailShape.X, 1f / 32f),
                Mathf.Snapped(_trailShape.Y, 1f / 32f),
                _trailShape.Z,
                _trailShape.W);
            if (quantizedShape != _lastTrailShape)
            {
                _lastTrailShape = quantizedShape;
                _streakMaterial.SetShaderParameter(TrailShapeParam, quantizedShape);
            }
        }

        if (showFlame != _exhaustVisible)
        {
            _exhaustVisible = showFlame;
            _exhaust.Visible = showFlame;
        }
        if (showFlame)
        {
            float length = Mathf.Snapped(
                boosting ? 0.65f + 0.55f * speedRatio : Mathf.Min(1f, _nitrousSeconds * 5f),
                1f / 32f);
            if (!Mathf.IsEqualApprox(length, _lastExhaustLength))
            {
                _lastExhaustLength = length;
                _exhaust.Scale = new Vector3(1f, 1f, length);
            }
        }

        // Braking lamps
        _kart.StepWheels(dt, braking, showFlame);

        // Drift Sparks & Tire Friction Particles
        bool isDrifting = drift > 0.2f && speed > 5.0f && grounded;
        _sparkTimer = Mathf.PosMod(_sparkTimer + dt * 35.0f, SparkPhasePeriod);
        if (isDrifting)
        {
            float chargeRatio = _kart.DriftMaxChargeTime > 0.001f ? _kart.DriftCharge / _kart.DriftMaxChargeTime : 0.0f;
            int sparkTier = chargeRatio >= 0.75f ? 3 : chargeRatio >= 0.35f ? 2 : 1;
            if (sparkTier != _lastSparkTier)
            {
                _lastSparkTier = sparkTier;
                Color sparkColor = sparkTier switch
                {
                    3 => new Color(1.0f, 0.95f, 0.2f), // Tier 3 Gold/Yellow
                    2 => new Color(1.0f, 0.15f, 0.65f), // Tier 2 Hot Pink
                    _ => new Color(0.0f, 0.85f, 1.0f)   // Tier 1 Cyan
                };
                _driftSparkMaterial.AlbedoColor = new Color(sparkColor.R, sparkColor.G, sparkColor.B, 0.85f);
                _driftSparkMaterial.Emission = sparkColor * 2.5f;
            }
        }

        if (isDrifting != _sparksVisible)
        {
            _sparksVisible = isDrifting;
            for (int i = 0; i < _driftSparks.Length; i++)
                _driftSparks[i].Visible = isDrifting;
        }

        if (isDrifting)
        {
            for (int i = 0; i < _driftSparks.Length; i++)
            {
                float baseWheelX = (i % 2 == 0 ? -0.48f : 0.48f);
                if (AccessibilitySettings.ReducedMotion)
                {
                    _driftSparks[i].Position = new Vector3(baseWheelX, -0.12f, -0.92f);
                }
                else
                {
                    float jitterX = Mathf.Sin(_sparkTimer + i * 1.7f) * 0.12f;
                    float jitterY = Mathf.Abs(Mathf.Cos(_sparkTimer * 1.3f + i)) * 0.14f;
                    float jitterZ = -0.85f - Mathf.Abs(Mathf.Sin(_sparkTimer * 0.9f + i)) * 0.45f;
                    _driftSparks[i].Position = new Vector3(baseWheelX + jitterX, -.19f + jitterY, jitterZ);
                }
            }
        }

        // Grounded rear-wheel smoke/dust: drift, boost/speed, and short impact/landing puffs.
        float decel = (_lastKnownSpeed - speed) / Mathf.Max(dt, 0.0001f);
        bool airborneProxy = !grounded || _kart.GlobalPosition.Y > 2.0f;
        bool landing = _wasAirborneProxy && !airborneProxy && speed > 3.0f;
        bool impact = grounded && _lastKnownSpeed > 7.0f && decel > 16.0f;
        if (landing || impact)
            _puffTimer = Mathf.Max(_puffTimer, impact ? 0.24f : 0.18f);
        _puffTimer = Mathf.Max(0.0f, _puffTimer - dt);
        _wasAirborneProxy = airborneProxy;
        _lastKnownSpeed = speed;

        bool driftDust = isDrifting && !AccessibilitySettings.ReducedMotion;
        bool speedDust = grounded && speed > 12.5f && (showFlame || speedRatio > 0.72f);
        bool brakeDust = brakingSkid && speed > 10.0f;
        bool puff = _puffTimer > 0.0f && grounded && speed > 1.5f;
        bool wantDust = grounded && (driftDust || speedDust || brakeDust || puff);

        // Reduced motion: cut dust particle motion cleanly (no rapid/flying trails).
        // Static readability remains in the tire ribbon, brake/boost lamps, and sparks.
        if (AccessibilitySettings.ReducedMotion)
        {
            wantDust = false;
            driftDust = false;
            speedDust = false;
            brakeDust = false;
            puff = false;
        }

        if (wantDust != _dustVisible)
        {
            _dustVisible = wantDust;
            for (int i = 0; i < _dust.Length; i++)
            {
                _dust[i].Emitting = wantDust;
                // Keep visible so in-flight particles fade naturally; no new particles emitted when off.
                _dust[i].Visible = true;
            }
        }

        if (wantDust)
        {
            float dustIntensity = 0.0f;
            if (driftDust) dustIntensity = Mathf.Max(dustIntensity, Mathf.Lerp(0.35f, 0.78f, drift));
            if (speedDust) dustIntensity = Mathf.Max(dustIntensity, Mathf.Lerp(0.18f, 0.42f, speedRatio) + (showFlame ? 0.12f * boostFx : 0.0f));
            if (brakeDust) dustIntensity = Mathf.Max(dustIntensity, 0.28f + 0.10f * Mathf.Clamp((speed - 10.0f) / 12.0f, 0.0f, 1.0f));
            if (puff) dustIntensity = Mathf.Max(dustIntensity, impact ? 0.62f : 0.42f);
            dustIntensity = Mathf.Clamp(dustIntensity, 0.0f, 0.85f);

            float heat = (showFlame ? 0.45f * boostFx : 0.0f) + (drift > 0.45f ? 0.18f * drift : 0.0f);
            Color dustColor = new Color(0.72f, 0.74f, 0.77f, Mathf.Snapped(dustIntensity * 0.34f, 1f / 32f));
            float snappedHeat = Mathf.Snapped(heat, 1f / 16f);
            if (dustColor != _lastDustColor)
            {
                _lastDustColor = dustColor;
                _dustMaterial.SetShaderParameter(SmokeParam, dustColor);
            }
            if (!Mathf.IsEqualApprox(snappedHeat, _lastDustHeat))
            {
                _lastDustHeat = snappedHeat;
                _dustMaterial.SetShaderParameter(HeatParam, snappedHeat);
            }

            // Keep puffs grounded: low launch velocity, short rise, quick damping.
            float initialVel = Mathf.Lerp(0.55f, 1.45f, dustIntensity);
            float scaleMax = Mathf.Lerp(0.55f, 1.05f, dustIntensity);
            float damping = Mathf.Lerp(1.4f, 2.2f, 1.0f - dustIntensity * 0.35f);
            float gravityY = 0.45f + dustIntensity * 0.20f;
            if (AccessibilitySettings.ReducedMotion)
            {
                initialVel = 0.25f;
                scaleMax = 0.55f;
                damping = 2.4f;
                gravityY = 0.20f;
            }
            var emission = new Vector4(
                Mathf.Snapped(initialVel, 1f / 16f),
                Mathf.Snapped(scaleMax, 1f / 16f),
                Mathf.Snapped(damping, 1f / 16f),
                Mathf.Snapped(gravityY, 1f / 16f));
            if (emission != _lastDustEmission)
            {
                _lastDustEmission = emission;
                for (int i = 0; i < _dust.Length; i++)
                {
                    _dust[i].InitialVelocityMin = emission.X * 0.55f;
                    _dust[i].InitialVelocityMax = emission.X;
                    _dust[i].ScaleAmountMin = 0.24f;
                    _dust[i].ScaleAmountMax = emission.Y;
                    _dust[i].DampingMin = emission.Z * 0.65f;
                    _dust[i].DampingMax = emission.Z;
                    _dust[i].Gravity = new Vector3(0f, emission.W, 0f);
                }
            }
        }

        if (_realtimeLights && !_noGlow)
        {
            Color glowColor = _prismatic ? PrismaticColor() : _glowColor ??
                (drift > 0.35f ? new Color(1.0f, 0.05f, 0.6f) : new Color(0.0f, 0.9f, 1.0f));
            if (glowColor != _lastUnderglowColor)
            {
                _lastUnderglowColor = glowColor;
                _underglow.LightColor = glowColor;
            }
            // Boost brightens the underglow with the same reduced-motion damping
            // as the exhaust and streaks; quantize so the light is not written
            // for sub-perceptual changes.
            float energy = Mathf.Snapped(1.0f + speedRatio * 0.6f + boostFx * 0.85f, 0.05f);
            if (!Mathf.IsEqualApprox(energy, _lastUnderglowEnergy))
            {
                _lastUnderglowEnergy = energy;
                _underglow.LightEnergy = energy;
            }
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
