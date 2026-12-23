using Godot;

/// <summary>
/// Fixed-capacity combat feedback: short-lived tracer streaks and surface impact
/// sparks rendered through two shared MultiMeshes, plus a small pooled set of
/// visual-only network projectile ghosts. The node builds its pools lazily on the
/// first effect, so ordinary driving pays no node or draw-call cost. No nodes
/// or steady-state allocations are created per shot, per spark, or per ghost.
/// </summary>
public partial class CombatVfx : Node3D
{
    public const int MaxTracers = 24;
    public const int MaxSparks = 96;
    public const int MaxProjectiles = 16;

    private const float TracerSeconds = 0.095f;
    private const float SparkGravity = 12.0f;
    private const float SparkDrag = 2.4f;
    private const float ProjectileAimReachMeters = 0.45f;
    private const float ProjectileAimOvershootMeters = 0.75f;

    private struct Tracer
    {
        public Vector3 From;
        public Vector3 To;
        public float Remaining;
        public float Lifetime;
        public Color Color;
        public float Width;
    }

    private struct Spark
    {
        public Vector3 Position;
        public Vector3 Velocity;
        public float Remaining;
        public float Lifetime;
        public Color Color;
        public float Size;
    }

    private struct GhostProjectile
    {
        public Vector3 Position;
        public Vector3 Velocity;
        public Vector3 AimPoint;
        public float Remaining;
        public float AimDistance;
        public float Traveled;
        public int ShotId;
        public float Gravity;
        public bool Lobbed;
        public bool Active;
    }

    private readonly Tracer[] _tracers = new Tracer[MaxTracers];
    private readonly Spark[] _sparks = new Spark[MaxSparks];
    private readonly GhostProjectile[] _projectiles = new GhostProjectile[MaxProjectiles];
    private readonly RandomNumberGenerator _rng = new();
    private int _tracerCount;
    private int _sparkCount;
    private int _projectileCount;
    private int _tracerCursor;
    private int _sparkCursor;
    private int _projectileCursor;
    private MultiMeshInstance3D _tracerBatch;
    private MultiMeshInstance3D _sparkBatch;
    private MultiMeshInstance3D _projectileBatch;
    private MultiMesh _tracerMesh;
    private MultiMesh _sparkMesh;
    private MultiMesh _projectileMesh;
    private int _lastVisibleTracers;
    private int _lastVisibleSparks;
    private int _lastVisibleProjectiles;
    private bool _built;
    private bool _projectilePoolBuilt;

    private static readonly Color TracerWarm = new(1.0f, 0.78f, 0.34f, 0.95f);
    private static readonly Color TracerPellets = new(0.72f, 0.95f, 1.0f, 0.9f);
    private static readonly Color SparkHot = new(1.0f, 0.84f, 0.42f, 1.0f);
    private static readonly Color SparkMetal = new(0.86f, 0.97f, 1.0f, 1.0f);
    private static readonly Color SparkGlass = new(0.48f, 0.94f, 1.0f, 1.0f);
    private static readonly Color SparkWood = new(1.0f, 0.58f, 0.28f, 1.0f);
    private static readonly Color SparkConcrete = new(0.96f, 0.9f, 0.8f, 1.0f);
    private static readonly Color SparkRed = new(1.0f, 0.36f, 0.34f, 1.0f);
    private static readonly Color ProjectileCore = new(1.0f, 0.42f, 0.16f, 0.96f);
    private static readonly Color ProjectileLob = new(1.0f, 0.72f, 0.24f, 0.96f);

    public int ActiveTracerCount => _tracerCount;
    public int ActiveSparkCount => _sparkCount;
    public int ActiveProjectileCount => _projectileCount;
    public bool PoolsBuilt => _built;
    public bool ProjectilePoolBuilt => _projectilePoolBuilt;

    public override void _Ready()
    {
        _rng.Seed = 0x5041494Eu;
    }

    /// <summary>Starts a short tracer streak. Pellets use the cooler colour.</summary>
    public void SpawnTracer(Vector3 from, Vector3 to, bool pellets = false, float width = 0.045f)
    {
        EnsurePools();
        if (_tracerCount < MaxTracers)
            _tracerCount++;
        int slot = _tracerCount < MaxTracers ? _tracerCount - 1 : _tracerCursor;
        _tracerCursor = (_tracerCursor + 1) % MaxTracers;
        _tracers[slot] = new Tracer
        {
            From = from,
            To = to,
            Remaining = TracerSeconds,
            Lifetime = TracerSeconds,
            Color = pellets ? TracerPellets : TracerWarm,
            Width = Mathf.Clamp(width, 0.02f, 0.18f)
        };
    }

    /// <summary>Bursts a few pooled sparks away from an impact. Strength scales speed and count.</summary>
    public void SpawnImpact(Vector3 point, Vector3 normal, CombatSurface surface, float strength = 1.0f, int count = -1)
    {
        EnsurePools();
        if (normal.LengthSquared() < 0.0001f)
            normal = Vector3.Up;
        else
            normal = normal.Normalized();
        float scaled = Mathf.Clamp(strength, 0.35f, 3.0f);
        int amount = count > 0 ? count : Mathf.Clamp(Mathf.RoundToInt(4.0f * scaled), 3, 10);
        Color color = SurfaceColor(surface);
        Vector3 tangent = Mathf.Abs(normal.Dot(Vector3.Up)) > 0.92f ? Vector3.Right : Vector3.Up;
        Vector3 right = normal.Cross(tangent).Normalized();
        Vector3 up = right.Cross(normal).Normalized();
        for (int i = 0; i < amount; i++)
        {
            float angle = _rng.RandfRange(0.0f, Mathf.Tau);
            float radial = _rng.RandfRange(0.15f, 0.95f);
            Vector3 spread = right * Mathf.Cos(angle) * radial + up * Mathf.Sin(angle) * radial;
            Vector3 velocity = (normal * _rng.RandfRange(0.7f, 1.35f) + spread).Normalized()
                * _rng.RandfRange(3.2f, 7.8f) * scaled;
            float life = _rng.RandfRange(0.22f, 0.46f);
            AddSpark(point + normal * 0.04f + spread * 0.03f, velocity, life, color,
                _rng.RandfRange(0.045f, 0.085f) * Mathf.Lerp(0.8f, 1.35f, (scaled - 0.35f) / 2.65f));
        }
    }

    /// <summary>Outward radial sparks for blasts, plus a hot upward jet at the core.</summary>
    public void SpawnBlast(Vector3 origin, float radius = 5.5f)
    {
        EnsurePools();
        float scale = Mathf.Clamp(radius / 5.5f, 0.6f, 2.0f);
        int amount = Mathf.Clamp(Mathf.RoundToInt(16f * scale), 12, 24);
        for (int i = 0; i < amount; i++)
        {
            Vector3 dir;
            if (i < 4)
            {
                dir = (Vector3.Up + new Vector3(_rng.RandfRange(-0.45f, 0.45f), 0.0f, _rng.RandfRange(-0.45f, 0.45f))).Normalized();
            }
            else
            {
                float yaw = _rng.RandfRange(0.0f, Mathf.Tau);
                float lift = _rng.RandfRange(0.05f, 0.72f);
                dir = new Vector3(Mathf.Cos(yaw) * (1.0f - lift), lift, Mathf.Sin(yaw) * (1.0f - lift)).Normalized();
            }
            float life = _rng.RandfRange(0.34f, 0.68f);
            AddSpark(origin + dir * 0.22f, dir * _rng.RandfRange(8.0f, 14.5f) * scale,
                life, i % 3 == 0 ? SparkRed : SparkHot, _rng.RandfRange(0.075f, 0.13f));
        }
    }

    /// <summary>
    /// Spawns a visual-only network ghost projectile. The caller supplies authoritative
    /// launch direction (muzzle toward aim point) and weapon flight parameters.
    /// </summary>
    public void SpawnProjectile(Vector3 muzzle, Vector3 aimPoint, float speed, bool lobbed, float gravity, float lifetimeSeconds, int shotId = 0)
    {
        EnsureProjectilePool();
        Vector3 delta = aimPoint - muzzle;
        if (delta.LengthSquared() < 0.0001f)
            delta = Vector3.Forward;
        float aimDistance = delta.Length();
        Vector3 dir = delta / aimDistance;

        if (_projectileCount < MaxProjectiles)
            _projectileCount++;
        int slot = _projectileCount < MaxProjectiles ? _projectileCount - 1 : _projectileCursor;
        _projectileCursor = (_projectileCursor + 1) % MaxProjectiles;
        _projectiles[slot] = new GhostProjectile
        {
            Position = muzzle,
            Velocity = dir * Mathf.Max(0.1f, speed),
            AimPoint = aimPoint,
            Remaining = Mathf.Max(0.05f, lifetimeSeconds),
            AimDistance = aimDistance,
            Traveled = 0.0f,
            ShotId = shotId,
            Gravity = lobbed ? Mathf.Max(0.0f, gravity) : 0.0f,
            Lobbed = lobbed,
            Active = true
        };
    }

    /// <summary>Despawns any active ghost matching a server-confirmed shot id.</summary>
    public void DespawnProjectileByShotId(int shotId)
    {
        if (!_projectilePoolBuilt || shotId <= 0)
            return;
        for (int i = 0; i < _projectileCount; i++)
        {
            if (_projectiles[i].ShotId != shotId)
                continue;
            _projectileCount--;
            if (i != _projectileCount)
                _projectiles[i] = _projectiles[_projectileCount];
            _projectiles[_projectileCount] = default;
            i--;
        }
    }

    public bool TryGetProjectile(int index, out Vector3 position, out int shotId, out float remaining, out bool lobbed)
    {
        if (index < 0 || index >= _projectileCount)
        {
            position = Vector3.Zero;
            shotId = 0;
            remaining = 0.0f;
            lobbed = false;
            return false;
        }

        GhostProjectile p = _projectiles[index];
        position = p.Position;
        shotId = p.ShotId;
        remaining = p.Remaining;
        lobbed = p.Lobbed;
        return true;
    }

    public void Clear()
    {
        _tracerCount = 0;
        _sparkCount = 0;
        _projectileCount = 0;
        if (_built)
        {
            HideRange(_tracerBatch, _tracerMesh, _lastVisibleTracers, 0);
            HideRange(_sparkBatch, _sparkMesh, _lastVisibleSparks, 0);
            _lastVisibleTracers = 0;
            _lastVisibleSparks = 0;
            _tracerBatch.Visible = false;
            _sparkBatch.Visible = false;
        }
        if (_projectilePoolBuilt)
        {
            HideRange(_projectileBatch, _projectileMesh, _lastVisibleProjectiles, 0);
            _lastVisibleProjectiles = 0;
            _projectileBatch.Visible = false;
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        Step((float)delta);
    }

    /// <summary>Advances pools; public so gallery/probe scripts can step deterministically.</summary>
    public void Step(float dt)
    {
        if (dt <= 0.0f)
            return;

        if (_built)
        {
            for (int i = 0; i < _tracerCount; i++)
            {
                if (_tracers[i].Remaining > 0.0f)
                    _tracers[i].Remaining -= dt;
            }
            CompactTracers();

            for (int i = 0; i < _sparkCount; i++)
            {
                Spark spark = _sparks[i];
                spark.Remaining -= dt;
                if (spark.Remaining > 0.0f)
                {
                    spark.Velocity += Vector3.Down * SparkGravity * dt;
                    spark.Velocity *= Mathf.Max(0.0f, 1.0f - SparkDrag * dt);
                    spark.Position += spark.Velocity * dt;
                    if (spark.Position.Y < 0.035f && spark.Velocity.Y < 0.0f)
                    {
                        spark.Position.Y = 0.035f;
                        spark.Velocity = new Vector3(spark.Velocity.X * 0.45f, -spark.Velocity.Y * 0.32f, spark.Velocity.Z * 0.45f);
                        spark.Remaining = Mathf.Min(spark.Remaining, 0.12f);
                    }
                }
                _sparks[i] = spark;
            }
            CompactSparks();

            UploadTracers();
            UploadSparks();
        }

        if (_projectilePoolBuilt)
        {
            for (int i = 0; i < _projectileCount; i++)
            {
                GhostProjectile p = _projectiles[i];
                p.Remaining -= dt;
                if (p.Remaining > 0.0f)
                {
                    if (p.Lobbed && p.Gravity > 0.0f)
                        p.Velocity += Vector3.Down * p.Gravity * dt;
                    Vector3 step = p.Velocity * dt;
                    p.Position += step;
                    p.Traveled += step.Length();
                    bool reachedAim = p.Position.DistanceSquaredTo(p.AimPoint) <= ProjectileAimReachMeters * ProjectileAimReachMeters;
                    bool passedAim = p.AimDistance > 0.001f && p.Traveled >= p.AimDistance + ProjectileAimOvershootMeters;
                    if (reachedAim || passedAim)
                        p.Remaining = 0.0f;
                }
                _projectiles[i] = p;
            }
            CompactProjectiles();
            UploadProjectiles();
        }
    }

    private void AddSpark(Vector3 position, Vector3 velocity, float lifetime, Color color, float size)
    {
        if (_sparkCount < MaxSparks)
            _sparkCount++;
        int slot = _sparkCount < MaxSparks ? _sparkCount - 1 : _sparkCursor;
        _sparkCursor = (_sparkCursor + 1) % MaxSparks;
        _sparks[slot] = new Spark
        {
            Position = position,
            Velocity = velocity,
            Remaining = lifetime,
            Lifetime = lifetime,
            Color = color,
            Size = size
        };
    }

    private void CompactTracers()
    {
        int i = 0;
        while (i < _tracerCount)
        {
            if (_tracers[i].Remaining > 0.0f)
            {
                i++;
                continue;
            }
            _tracerCount--;
            if (i != _tracerCount)
                _tracers[i] = _tracers[_tracerCount];
        }
    }

    private void CompactSparks()
    {
        int i = 0;
        while (i < _sparkCount)
        {
            if (_sparks[i].Remaining > 0.0f)
            {
                i++;
                continue;
            }
            _sparkCount--;
            if (i != _sparkCount)
                _sparks[i] = _sparks[_sparkCount];
        }
    }

    private void CompactProjectiles()
    {
        int i = 0;
        while (i < _projectileCount)
        {
            if (_projectiles[i].Remaining > 0.0f)
            {
                i++;
                continue;
            }
            _projectileCount--;
            if (i != _projectileCount)
                _projectiles[i] = _projectiles[_projectileCount];
            _projectiles[_projectileCount] = default;
        }
    }

    private void UploadTracers()
    {
        _tracerBatch.Visible = _tracerCount > 0;
        for (int i = 0; i < _tracerCount; i++)
        {
            Tracer tracer = _tracers[i];
            Vector3 delta = tracer.To - tracer.From;
            float length = delta.Length();
            if (length < 0.01f)
            {
                _tracerMesh.SetInstanceTransform(i, HiddenTransform);
                continue;
            }
            Vector3 dir = delta / length;
            Vector3 up = Mathf.Abs(dir.Dot(Vector3.Up)) > 0.97f ? Vector3.Right : Vector3.Up;
            Vector3 right = dir.Cross(up).Normalized();
            Vector3 actualUp = right.Cross(dir).Normalized();
            float fade = Mathf.Clamp(tracer.Remaining / tracer.Lifetime, 0.0f, 1.0f);
            // BoxMesh runs along local Z. Keep a minimum length so a short hit is still readable.
            Vector3 scale = new(tracer.Width * Mathf.Lerp(0.35f, 1.0f, fade), tracer.Width * Mathf.Lerp(0.35f, 1.0f, fade), length);
            Basis basis = new Basis(right, actualUp, dir).Scaled(scale);
            Transform3D xform = new(basis, tracer.From + delta * 0.5f);
            _tracerMesh.SetInstanceTransform(i, xform);
            Color c = tracer.Color;
            c.A = fade;
            _tracerMesh.SetInstanceColor(i, c);
        }
        HideRange(_tracerBatch, _tracerMesh, _lastVisibleTracers, _tracerCount, _lastVisibleTracers > _tracerCount);
        _lastVisibleTracers = _tracerCount;
    }

    private void UploadSparks()
    {
        _sparkBatch.Visible = _sparkCount > 0;
        for (int i = 0; i < _sparkCount; i++)
        {
            Spark spark = _sparks[i];
            float fade = Mathf.Clamp(spark.Remaining / spark.Lifetime, 0.0f, 1.0f);
            float size = spark.Size * Mathf.Lerp(0.35f, 1.0f, fade);
            Basis basis = new Basis(Vector3.Up, i * 0.43f).Scaled(new Vector3(size, size * 0.75f, size * 1.8f));
            _sparkMesh.SetInstanceTransform(i, new Transform3D(basis, spark.Position));
            Color c = spark.Color;
            c.A = fade;
            _sparkMesh.SetInstanceColor(i, c);
        }
        HideRange(_sparkBatch, _sparkMesh, _lastVisibleSparks, _sparkCount, _lastVisibleSparks > _sparkCount);
        _lastVisibleSparks = _sparkCount;
    }

    private void UploadProjectiles()
    {
        _projectileBatch.Visible = _projectileCount > 0;
        for (int i = 0; i < _projectileCount; i++)
        {
            GhostProjectile p = _projectiles[i];
            Vector3 vel = p.Velocity.LengthSquared() > 0.0001f ? p.Velocity : Vector3.Forward;
            Vector3 dir = vel.Normalized();
            Vector3 up = Mathf.Abs(dir.Dot(Vector3.Up)) > 0.97f ? Vector3.Right : Vector3.Up;
            Vector3 right = dir.Cross(up).Normalized();
            Vector3 actualUp = right.Cross(dir).Normalized();
            float speedScale = Mathf.Clamp(vel.Length() / 24.0f, 0.65f, 1.6f);
            Vector3 scale = new(0.14f, 0.14f, 0.75f * speedScale);
            Basis basis = new Basis(right, actualUp, dir).Scaled(scale);
            _projectileMesh.SetInstanceTransform(i, new Transform3D(basis, p.Position));
            _projectileMesh.SetInstanceColor(i, p.Lobbed ? ProjectileLob : ProjectileCore);
        }
        HideRange(_projectileBatch, _projectileMesh, _lastVisibleProjectiles, _projectileCount, _lastVisibleProjectiles > _projectileCount);
        _lastVisibleProjectiles = _projectileCount;
    }

    private static readonly Transform3D HiddenTransform = new(Basis.FromScale(Vector3.One * 0.0001f), new Vector3(0.0f, -2000.0f, 0.0f));

    private static void HideRange(MultiMeshInstance3D batch, MultiMesh mesh, int from, int to, bool active = true)
    {
        if (batch == null || mesh == null || !active)
            return;
        for (int i = from; i < to; i++)
        {
            mesh.SetInstanceTransform(i, HiddenTransform);
            mesh.SetInstanceColor(i, new Color(1.0f, 1.0f, 1.0f, 0.0f));
        }
    }

    private void EnsurePools()
    {
        if (_built)
            return;
        _built = true;

        var tracerBox = new BoxMesh { Size = new Vector3(1.0f, 1.0f, 1.0f), Material = CreateMaterial() };
        _tracerMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = MaxTracers,
            Mesh = tracerBox,
            CustomAabb = new Aabb(new Vector3(-4000.0f, -100.0f, -4000.0f), new Vector3(8000.0f, 500.0f, 8000.0f))
        };
        _tracerBatch = new MultiMeshInstance3D
        {
            Name = "TracerBatch",
            Multimesh = _tracerMesh,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        AddChild(_tracerBatch);

        var sparkBox = new BoxMesh { Size = new Vector3(1.0f, 1.0f, 1.0f), Material = CreateMaterial() };
        _sparkMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = MaxSparks,
            Mesh = sparkBox,
            CustomAabb = new Aabb(new Vector3(-4000.0f, -100.0f, -4000.0f), new Vector3(8000.0f, 500.0f, 8000.0f))
        };
        _sparkBatch = new MultiMeshInstance3D
        {
            Name = "ImpactSparkBatch",
            Multimesh = _sparkMesh,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        AddChild(_sparkBatch);

        for (int i = 0; i < MaxTracers; i++)
        {
            _tracerMesh.SetInstanceTransform(i, HiddenTransform);
            _tracerMesh.SetInstanceColor(i, new Color(1.0f, 1.0f, 1.0f, 0.0f));
        }
        for (int i = 0; i < MaxSparks; i++)
        {
            _sparkMesh.SetInstanceTransform(i, HiddenTransform);
            _sparkMesh.SetInstanceColor(i, new Color(1.0f, 1.0f, 1.0f, 0.0f));
        }
    }

    private void EnsureProjectilePool()
    {
        if (_projectilePoolBuilt)
            return;
        _projectilePoolBuilt = true;

        var box = new BoxMesh { Size = new Vector3(1.0f, 1.0f, 1.0f), Material = CreateMaterial() };
        _projectileMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = MaxProjectiles,
            Mesh = box,
            CustomAabb = new Aabb(new Vector3(-4000.0f, -100.0f, -4000.0f), new Vector3(8000.0f, 500.0f, 8000.0f))
        };
        _projectileBatch = new MultiMeshInstance3D
        {
            Name = "ProjectileGhostBatch",
            Multimesh = _projectileMesh,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        AddChild(_projectileBatch);

        for (int i = 0; i < MaxProjectiles; i++)
        {
            _projectileMesh.SetInstanceTransform(i, HiddenTransform);
            _projectileMesh.SetInstanceColor(i, new Color(1.0f, 1.0f, 1.0f, 0.0f));
        }
    }

    private static StandardMaterial3D CreateMaterial() => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        VertexColorUseAsAlbedo = true,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        BlendMode = BaseMaterial3D.BlendModeEnum.Add,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        DisableReceiveShadows = true,
        NoDepthTest = false
    };

    public static Color SurfaceColor(CombatSurface surface) => surface switch
    {
        CombatSurface.SheetMetal or CombatSurface.Steel => SparkMetal,
        CombatSurface.Glass => SparkGlass,
        CombatSurface.Wood => SparkWood,
        CombatSurface.Concrete => SparkConcrete,
        CombatSurface.VehicleHull => SparkRed,
        CombatSurface.Electronics => SparkHot,
        CombatSurface.Flesh => SparkRed,
        _ => SparkHot
    };
}
