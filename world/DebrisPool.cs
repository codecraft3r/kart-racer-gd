using Godot;

/// <summary>
/// Fixed-capacity cosmetic debris and impact marks. Everything is drawn through two
/// shared MultiMeshes: no per-fragment nodes, no physics bodies, and the steady-state
/// simulation writes only transforms and colours into pre-allocated slots.
/// </summary>
public partial class DebrisPool : Node3D
{
    public const int MaxFragments = 192;
    public const int MaxImpactMarks = 64;

    private const float Gravity = 22.0f;
    private static readonly Aabb WorldBounds = new(new Vector3(-4000f, -600f, -4000f), new Vector3(8000f, 1200f, 8000f));

    private struct Fragment
    {
        public Vector3 Position;
        public Vector3 Velocity;
        public Vector3 SpinAxis;
        public Basis Basis;
        public Color Color;
        public float Scale;
        public float Radius;
        public float GroundY;
        public float Age;
        public float Life;
        public float GravityScale;
        public float Drag;
        public float Restitution;
        public float SpinSpeed;
        public int Serial;
        public bool Active;
    }

    private struct ImpactMark
    {
        public Transform3D Transform;
        public Color Color;
        public float Age;
        public float Life;
        public bool Active;
    }

    private readonly struct SurfaceStyle
    {
        public readonly Color Color;
        public readonly float Life;
        public readonly float Scale;
        public readonly float Radius;
        public readonly float GravityScale;
        public readonly float Drag;
        public readonly float Restitution;

        public SurfaceStyle(Color color, float life, float scale, float radius,
            float gravityScale, float drag, float restitution)
        {
            Color = color;
            Life = life;
            Scale = scale;
            Radius = radius;
            GravityScale = gravityScale;
            Drag = drag;
            Restitution = restitution;
        }
    }

    private readonly Fragment[] _fragments = new Fragment[MaxFragments];
    private readonly ImpactMark[] _marks = new ImpactMark[MaxImpactMarks];
    private readonly RandomNumberGenerator _random = new();

    private MultiMesh _fragmentBatch;
    private MultiMesh _markBatch;
    private int _fragmentCursor;
    private int _markCursor;
    private int _activeFragments;
    private int _activeMarks;
    private int _nextSerial = 1;
    private bool _initialized;

    public override void _ExitTree()
    {
        Clear();
        _fragmentBatch = null;
        _markBatch = null;
    }

    /// <summary>Live fragment count in the pool (hard-capped at 192).</summary>
    public int ActiveCount => _activeFragments;
    /// <summary>Live impact-mark count (hard-capped at 64).</summary>
    public int ActiveMarkCount => _activeMarks;
    public int Capacity => MaxFragments;

    public override void _Ready()
    {
        EnsureInitialized();
        SetProcess(false);
    }

    public override void _Process(double delta)
    {
        Step((float)delta);
    }

    /// <summary>
    /// Bounded destruction dust/chunks for structure stage transitions.
    /// Reuses existing fragment and mark pools (no new nodes/allocations in steady state).
    /// </summary>
    public void EmitDestructionDust(Vector3 position, Vector3 normal, float radius, int stage)
    {
        EnsureInitialized();
        Vector3 dir = normal.LengthSquared() > 0.0001f ? normal.Normalized() : Vector3.Up;
        int chunks = Mathf.Clamp(3 + stage * 2, 3, 8);
        Burst(position, dir, CombatSurface.Concrete, 1.2f + stage * 0.4f, chunks);
        int puffs = Mathf.Clamp(2 + stage, 2, 5);
        for (int i = 0; i < puffs; i++)
        {
            Vector3 offset = new Vector3((_random.Randf() - 0.5f) * radius * 0.5f,
                _random.Randf() * radius * 0.25f,
                (_random.Randf() - 0.5f) * radius * 0.5f);
            AddDustMark(position + offset + dir * 0.1f, dir, radius, stage, i == 0);
        }
        SetProcess(true);
    }

    private void AddDustMark(Vector3 position, Vector3 normal, float radius, int stage, bool ring)
    {
        int slot = _markCursor;
        _markCursor = (_markCursor + 1) % MaxImpactMarks;
        if (!_marks[slot].Active)
            _activeMarks++;

        float s = ring
            ? Mathf.Clamp(radius * 0.45f + stage * 0.2f, 0.8f, 2.8f)
            : Mathf.Clamp(radius * 0.25f + _random.Randf() * 0.35f, 0.45f, 1.8f);
        Basis b = BasisFromNormal(normal).Scaled(new Vector3(s, s, s));
        Color color = ring
            ? new Color(0.62f, 0.58f, 0.54f, 0.22f)
            : new Color(0.74f, 0.70f, 0.64f, 0.20f);
        _marks[slot] = new ImpactMark
        {
            Transform = new Transform3D(b, position + normal * 0.02f),
            Color = color,
            Age = 0f,
            Life = ring ? (0.9f + stage * 0.15f) : (1.1f + stage * 0.2f),
            Active = true
        };
    }

    /// <summary>
    /// Launches a burst of pooled fragments and leaves one impact mark.
    /// Safe to call from a physics callback: it never creates nodes or bodies.
    /// </summary>
    public void Burst(Vector3 position, Vector3 normal, CombatSurface surface, float strength, int count)
    {
        EnsureInitialized();
        if (count <= 0)
            return;

        Vector3 direction = normal.LengthSquared() > 0.0001f ? normal.Normalized() : Vector3.Up;
        float power = Mathf.Clamp(strength, 0.1f, 8f);
        int spawn = Mathf.Min(count, MaxFragments);
        for (int i = 0; i < spawn; i++)
            SpawnFragment(position, direction, surface, power);

        AddImpactMark(position, direction, surface);
        SetProcess(true);
    }

    /// <summary>Advances the cosmetic simulation; public so headless probes can step it.</summary>
    public void Step(float delta)
    {
        using var perf = PerfProbe.Measure(PerfHotspot.DebrisTick);
        if (!_initialized || delta <= 0f)
            return;

        int visible = 0;
        for (int i = 0; i < MaxFragments; i++)
        {
            ref Fragment fragment = ref _fragments[i];
            if (!fragment.Active)
                continue;

            fragment.Age += delta;
            if (fragment.Age >= fragment.Life)
            {
                fragment.Active = false;
                continue;
            }

            fragment.Velocity.Y -= Gravity * fragment.GravityScale * delta;
            fragment.Velocity -= fragment.Velocity * (fragment.Drag * delta);
            fragment.Position += fragment.Velocity * delta;

            float floor = fragment.GroundY + fragment.Radius;
            if (fragment.Position.Y <= floor)
            {
                fragment.Position.Y = floor;
                if (fragment.Velocity.Y < 0f)
                {
                    float impact = -fragment.Velocity.Y;
                    fragment.Velocity.Y = impact * fragment.Restitution;
                    fragment.Velocity.X *= 0.68f;
                    fragment.Velocity.Z *= 0.68f;
                    fragment.SpinSpeed *= 0.72f;
                    if (fragment.Velocity.Y < 0.55f)
                        fragment.Velocity.Y = 0f;
                }
                else if (fragment.Velocity.Y <= 0.05f)
                {
                    fragment.Velocity.Y = 0f;
                    float decel = 8f * delta;
                    fragment.Velocity.X = Mathf.MoveToward(fragment.Velocity.X, 0f, decel);
                    fragment.Velocity.Z = Mathf.MoveToward(fragment.Velocity.Z, 0f, decel);
                    fragment.SpinSpeed = Mathf.MoveToward(fragment.SpinSpeed, 0f, 9f * delta);
                }
            }

            if (fragment.SpinSpeed > 0.01f)
            {
                fragment.Basis = fragment.Basis.Rotated(fragment.SpinAxis, fragment.SpinSpeed * delta);
                fragment.SpinSpeed = Mathf.MoveToward(fragment.SpinSpeed, 0f, 2f * delta);
            }

            float remain = 1f - fragment.Age / fragment.Life;
            float shrink = remain * remain * (3f - 2f * remain);
            Transform3D transform = new(
                fragment.Basis.Scaled(Vector3.One * (fragment.Scale * shrink)),
                fragment.Position);
            _fragmentBatch.SetInstanceTransform(visible, transform);
            _fragmentBatch.SetInstanceColor(visible, fragment.Color);
            visible++;
        }

        _activeFragments = visible;
        _fragmentBatch.VisibleInstanceCount = visible;
        StepMarks(delta);

        if (visible == 0 && _activeMarks == 0)
            SetProcess(false);
    }

    /// <summary>Stops every fragment and mark. Call on shift reset or teardown.</summary>
    public void Clear()
    {
        for (int i = 0; i < MaxFragments; i++)
            _fragments[i].Active = false;
        for (int i = 0; i < MaxImpactMarks; i++)
            _marks[i].Active = false;

        _fragmentCursor = 0;
        _markCursor = 0;
        _activeFragments = 0;
        _activeMarks = 0;
        _nextSerial = 1;

        if (_fragmentBatch != null)
            _fragmentBatch.VisibleInstanceCount = 0;
        if (_markBatch != null)
            _markBatch.VisibleInstanceCount = 0;
        SetProcess(false);
    }

    /// <summary>Diagnostic serial of a storage slot; proves oldest-first reuse in tests.</summary>
    public int SlotSerial(int slot) =>
        slot >= 0 && slot < MaxFragments ? _fragments[slot].Serial : -1;

    public bool SlotActive(int slot) =>
        slot >= 0 && slot < MaxFragments && _fragments[slot].Active;

    private void SpawnFragment(Vector3 position, Vector3 direction, CombatSurface surface, float power)
    {
        int slot = _fragmentCursor;
        _fragmentCursor = (_fragmentCursor + 1) % MaxFragments;
        if (!_fragments[slot].Active)
            _activeFragments++;

        SurfaceStyle style = StyleFor(surface);
        Vector3 jitter = new Vector3(
            _random.Randf() - 0.5f,
            _random.Randf() * 0.6f,
            _random.Randf() - 0.5f) * 1.4f;
        Vector3 axis = new(
            _random.Randf() - 0.5f,
            _random.Randf() - 0.5f,
            _random.Randf() - 0.5f);

        _fragments[slot] = new Fragment
        {
            Position = position + direction * 0.08f,
            Velocity = direction * (1.2f + power * 1.9f)
                + Vector3.Up * (1.1f + _random.Randf() * 1.6f)
                + jitter,
            SpinAxis = axis.LengthSquared() > 0.0001f ? axis.Normalized() : Vector3.Right,
            Basis = Basis.Identity,
            Color = Tint(style.Color, 0.75f + _random.Randf() * 0.5f),
            Scale = style.Scale * (0.6f + _random.Randf() * 0.8f),
            Radius = style.Radius,
            GroundY = position.Y - 0.02f,
            Age = 0f,
            Life = style.Life * (0.75f + _random.Randf() * 0.5f),
            GravityScale = style.GravityScale,
            Drag = style.Drag,
            Restitution = style.Restitution,
            SpinSpeed = 3f + _random.Randf() * 12f,
            Serial = _nextSerial++,
            Active = true
        };
    }

    private void AddImpactMark(Vector3 position, Vector3 normal, CombatSurface surface)
    {
        int slot = _markCursor;
        _markCursor = (_markCursor + 1) % MaxImpactMarks;
        if (!_marks[slot].Active)
            _activeMarks++;

        _marks[slot] = new ImpactMark
        {
            Transform = new Transform3D(BasisFromNormal(normal), position + normal * 0.012f),
            Color = MarkColor(surface),
            Age = 0f,
            Life = 6f,
            Active = true
        };
    }

    private void StepMarks(float delta)
    {
        int visible = 0;
        for (int i = 0; i < MaxImpactMarks; i++)
        {
            ref ImpactMark mark = ref _marks[i];
            if (!mark.Active)
                continue;

            mark.Age += delta;
            if (mark.Age >= mark.Life)
            {
                mark.Active = false;
                continue;
            }

            float fade = 1f - mark.Age / mark.Life;
            Color color = mark.Color;
            color.A = mark.Color.A * fade;
            _markBatch.SetInstanceTransform(visible, mark.Transform);
            _markBatch.SetInstanceColor(visible, color);
            visible++;
        }

        _activeMarks = visible;
        _markBatch.VisibleInstanceCount = visible;
    }

    private void EnsureInitialized()
    {
        if (_initialized)
            return;
        _initialized = true;
        _random.Randomize();

        var shard = new PrismMesh { Size = new Vector3(0.18f, 0.22f, 0.14f) };
        _fragmentBatch = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = shard,
            UseColors = true
        };
        _fragmentBatch.InstanceCount = MaxFragments;
        _fragmentBatch.VisibleInstanceCount = 0;
        _fragmentBatch.CustomAabb = WorldBounds;
        AddChild(new MultiMeshInstance3D
        {
            Name = "DebrisFragmentBatch",
            Multimesh = _fragmentBatch,
            MaterialOverride = FragmentMaterial(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off
        });

        _markBatch = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = new QuadMesh { Size = new Vector2(0.42f, 0.42f) },
            UseColors = true
        };
        _markBatch.InstanceCount = MaxImpactMarks;
        _markBatch.VisibleInstanceCount = 0;
        _markBatch.CustomAabb = WorldBounds;
        AddChild(new MultiMeshInstance3D
        {
            Name = "DebrisImpactBatch",
            Multimesh = _markBatch,
            MaterialOverride = MarkMaterial(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off
        });
    }

    private static StandardMaterial3D FragmentMaterial() => new()
    {
        VertexColorUseAsAlbedo = true,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Roughness = 0.85f
    };

    private static StandardMaterial3D MarkMaterial() => new()
    {
        VertexColorUseAsAlbedo = true,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled
    };

    private static SurfaceStyle StyleFor(CombatSurface surface) => surface switch
    {
        CombatSurface.Glass => new SurfaceStyle(new Color(0.62f, 0.90f, 1.00f), 1.6f, 0.90f, 0.05f, 0.55f, 0.85f, 0.30f),
        CombatSurface.Wood => new SurfaceStyle(new Color(0.55f, 0.35f, 0.18f), 2.0f, 1.00f, 0.10f, 1.00f, 0.20f, 0.20f),
        CombatSurface.SheetMetal => new SurfaceStyle(new Color(0.70f, 0.72f, 0.75f), 2.0f, 0.85f, 0.10f, 1.00f, 0.12f, 0.25f),
        CombatSurface.Steel => new SurfaceStyle(new Color(0.55f, 0.58f, 0.62f), 2.0f, 0.85f, 0.10f, 1.00f, 0.12f, 0.25f),
        CombatSurface.Concrete => new SurfaceStyle(new Color(0.60f, 0.58f, 0.55f), 1.8f, 1.10f, 0.12f, 1.00f, 0.30f, 0.15f),
        CombatSurface.VehicleHull => new SurfaceStyle(new Color(0.62f, 0.22f, 0.24f), 2.0f, 0.85f, 0.10f, 1.00f, 0.15f, 0.22f),
        CombatSurface.Electronics => new SurfaceStyle(new Color(0.40f, 1.00f, 1.00f), 0.7f, 0.60f, 0.05f, 0.40f, 1.20f, 0.10f),
        CombatSurface.Flesh => new SurfaceStyle(new Color(0.72f, 0.22f, 0.22f), 1.2f, 0.80f, 0.08f, 1.00f, 0.50f, 0.10f),
        _ => new SurfaceStyle(new Color(0.80f, 0.80f, 0.80f), 1.8f, 0.90f, 0.10f, 1.00f, 0.25f, 0.20f)
    };

    private static Color MarkColor(CombatSurface surface) => surface switch
    {
        CombatSurface.Glass => new Color(0.55f, 0.85f, 0.95f, 0.45f),
        CombatSurface.Wood => new Color(0.20f, 0.12f, 0.05f, 0.55f),
        CombatSurface.Concrete => new Color(0.12f, 0.12f, 0.12f, 0.50f),
        CombatSurface.Electronics => new Color(0.20f, 0.90f, 0.90f, 0.60f),
        _ => new Color(0.08f, 0.08f, 0.08f, 0.55f)
    };

    private static Color Tint(Color color, float factor) =>
        new(color.R * factor, color.G * factor, color.B * factor, color.A);

    private static Basis BasisFromNormal(Vector3 normal)
    {
        Vector3 n = normal.LengthSquared() > 0.0001f ? normal.Normalized() : Vector3.Up;
        Vector3 up = Mathf.Abs(n.Y) > 0.98f ? Vector3.Forward : Vector3.Up;
        Vector3 right = up.Cross(n);
        if (right.LengthSquared() < 0.0001f)
            right = Vector3.Right;
        right = right.Normalized();
        Vector3 realUp = n.Cross(right).Normalized();
        return new Basis(right, realUp, n);
    }
}
