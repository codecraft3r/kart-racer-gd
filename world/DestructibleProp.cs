using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Runtime breakable prop. Health and stage change immediately in <see cref="ApplyDamage"/>;
/// only visual swaps may be queued by <see cref="DestructibleWorld"/> to keep a blast inside
/// the four-break-per-tick budget. Collision changes are deferred only when the call really
/// originates inside a physics callback.
/// </summary>
public partial class DestructibleProp : Node3D, IDamageReceiver
{
    [Signal]
    public delegate void DamagedEventHandler(int appliedDamage, int remainingHealth, int stage);

    [Signal]
    public delegate void StageChangedEventHandler(int stage);

    [Signal]
    public delegate void BrokenEventHandler();

    private readonly struct ColliderEntry
    {
        public readonly CollisionShape3D Shape;
        public readonly int MinStage;
        public readonly int MaxStage;
        public readonly bool KeepWhenBroken;

        public ColliderEntry(CollisionShape3D shape, int minStage, int maxStage, bool keepWhenBroken)
        {
            Shape = shape;
            MinStage = minStage;
            MaxStage = maxStage;
            KeepWhenBroken = keepWhenBroken;
        }
    }

    private static readonly Dictionary<CombatSurface, StandardMaterial3D> FallbackMaterials = new();

    public static void ReleaseFallbackCache()
    {
        foreach (StandardMaterial3D material in FallbackMaterials.Values)
            material?.Dispose();
        FallbackMaterials.Clear();
    }

    private readonly List<ColliderEntry> _colliders = new();
    private readonly List<Node3D> _stageVisuals = new();

    /// <summary>
    /// Raised after this prop's stage/broken state changes from damage or respawn.
    /// DestructibleWorld forwards it to the network bridge; replica applies do not echo.
    /// </summary>
    public event System.Action<DestructibleProp, int, bool> StateApplied;

    private DestructibleProfile _profile;
    private DestructibleWorld _world;
    private MeshInstance3D _fallbackVisual;
    private int _health;
    private int _stage;
    private int _damageRootId = -1;
    private int _lastShotId = -1;
    private int _appliedVisualCount;
    private float _respawnTimer;
    private bool _broken;
    private bool _initialized;
    private bool _hasPendingVisual;
    private bool _colliderUpdateDeferred;

    public DestructibleProfile Profile => _profile;
    public int Health => _health;
    public int MaxHealth => _profile?.MaxHealth ?? 0;
    public int Stage => _stage;
    public int StageCount => _profile?.StageCount ?? 1;
    public bool IsBroken => _broken;
    public int DamageRootId => _damageRootId;
    public DestructibleWorld World => _world;
    public bool HasPendingVisual => _hasPendingVisual;
    public int AppliedVisualCount => _appliedVisualCount;
    public float RespawnSecondsRemaining => _respawnTimer;
    public int ColliderCount => _colliders.Count;

    /// <summary>Assigns the authored profile and resets runtime state.</summary>
    public void Configure(DestructibleProfile profile)
    {
        _profile = profile ?? throw new ArgumentNullException(nameof(profile));
        _initialized = true;
        ResetProp();
    }

    public override void _Ready()
    {
        EnsureInitialized();
        if (_world != null)
            _world.BindPropColliders(this);
    }

    public override void _Process(double delta)
    {
        if (!_broken || _profile == null || _profile.RespawnSeconds <= 0f)
        {
            SetProcess(false);
            return;
        }

        _respawnTimer -= (float)delta;
        if (_respawnTimer <= 0f)
            Respawn();
    }

    /// <summary>Registers a collision shape that is active only inside a stage window.</summary>
    public void AddCollider(CollisionShape3D shape, int minStage = 0, int maxStage = int.MaxValue,
        bool keepWhenBroken = false)
    {
        if (shape == null)
            return;

        EnsureInitialized(allowFallback: false);
        _colliders.Add(new ColliderEntry(shape, minStage, maxStage, keepWhenBroken));
        ApplyColliderStage();

        CollisionObject3D body = shape.GetParent() as CollisionObject3D;
        if (_world != null && body != null)
            _world.RegisterCollider(body, shape, this);
    }

    /// <summary>Registers a visual root shown while the prop is at <paramref name="stage"/>.</summary>
    public void AddStageVisual(int stage, Node3D visual)
    {
        if (visual == null)
            return;

        EnsureInitialized(allowFallback: false);
        if (visual.GetParent() != this)
            AddChild(visual);
        while (_stageVisuals.Count <= stage)
            _stageVisuals.Add(null);

        Node3D previous = _stageVisuals[stage];
        if (previous != null && previous != visual)
            previous.Visible = false;

        _stageVisuals[stage] = visual;
        if (_fallbackVisual != null)
            _fallbackVisual.Visible = false;
        ApplyStageVisual();
    }

    public DamageResult ApplyDamage(in HitInfo hit)
    {
        if (_profile == null)
            return DamageResult.Ignored(_damageRootId, hit.PartId);

        if (_broken)
            return DamageResult.Ignored(_damageRootId, hit.PartId, _profile.Surface);

        // DamageService normally dedupes; this guard keeps repeated shape results
        // from the same shot from double-dipping one root.
        if (hit.ShotId > 0 && hit.ShotId == _lastShotId)
            return DamageResult.Ignored(_damageRootId, hit.PartId, _profile.Surface);
        _lastShotId = hit.ShotId;

        float multiplier = _profile.EffectiveMultiplier(hit.Type);
        if (multiplier <= 0f || hit.Damage <= 0)
            return DamageResult.Rejected(_damageRootId, hit.PartId, _profile.Surface);

        float selfScale = hit.SelfDamageScale > 0f ? Mathf.Clamp(hit.SelfDamageScale, 0f, 2f) : 1f;
        int applied = Mathf.Max(1, Mathf.RoundToInt(hit.Damage * multiplier * selfScale));

        int previousStage = _stage;
        bool wasBroken = _broken;
        _health = Mathf.Max(0, _health - applied);
        _stage = _profile.ComputeStage(_health);
        if (_health <= 0)
        {
            _stage = _profile.StageCount - 1;
            _broken = true;
        }

        EmitSignal(SignalName.Damaged, applied, _health, _stage);

        bool stageChanged = _stage != previousStage;
        bool becameBroken = _broken && !wasBroken;
        if (stageChanged)
            EmitSignal(SignalName.StageChanged, _stage);
        if (becameBroken)
            EmitSignal(SignalName.Broken);

        if (stageChanged || becameBroken)
        {
            UpdateColliders();
            RequestVisualUpdate();
            SpawnBreakDebris(hit, becameBroken);
        }

        if (becameBroken)
            StartRespawnTimer();

        if (stageChanged || becameBroken)
            StateApplied?.Invoke(this, _stage, _broken);

        return new DamageResult(true, false, _broken, applied, _health,
            _damageRootId, hit.PartId, _profile.Surface);
    }

    /// <summary>Restores health, stage, visuals and colliders immediately.</summary>
    public void Respawn()
    {
        if (_profile == null)
            return;

        int previousStage = _stage;
        bool wasBroken = _broken;
        _health = _profile.MaxHealth;
        _stage = 0;
        _broken = false;
        _lastShotId = -1;
        _respawnTimer = 0f;
        SetProcess(false);
        ApplyColliderStage();
        ApplyStageVisual();
        if (previousStage != _stage || wasBroken != _broken)
            StateApplied?.Invoke(this, _stage, _broken);
    }

    /// <summary>
    /// Applies an authoritative stage/health without running damage, debris or reward
    /// rules. Returns true only when the visible/gameplay state actually changed, so
    /// duplicate network deltas stay idempotent.
    /// </summary>
    public bool ApplyReplicaState(int stage, bool broken, int health)
    {
        if (_profile == null)
            return false;
        int clampedStage = Mathf.Clamp(stage, 0, StageCount - 1);
        int clampedHealth = Mathf.Clamp(health, 0, MaxHealth);
        bool changed = clampedStage != _stage || broken != _broken || clampedHealth != _health;
        if (!changed)
            return false;
        _stage = clampedStage;
        _broken = broken;
        _health = clampedHealth;
        _lastShotId = -1;
        _respawnTimer = 0f;
        SetProcess(false);
        UpdateColliders();
        ApplyStageVisual();
        return true;
    }

    /// <summary>Alias used by world resets; the world clears its queue and debris first.</summary>
    public void ResetProp() => Respawn();

    internal void BindWorld(DestructibleWorld world) => _world = world;

    internal void AssignDamageRootId(int rootId) => _damageRootId = rootId;

    internal void BindColliders(DestructibleWorld world)
    {
        if (world == null)
            return;

        foreach (ColliderEntry entry in _colliders)
        {
            CollisionObject3D body = entry.Shape?.GetParent() as CollisionObject3D;
            if (body != null)
                world.RegisterCollider(body, entry.Shape, this);
        }
    }

    internal void MarkVisualPending() => _hasPendingVisual = true;

    internal void ClearVisualPending() => _hasPendingVisual = false;

    internal void ApplyQueuedVisual()
    {
        _hasPendingVisual = false;
        ApplyStageVisual();
    }

    private void RequestVisualUpdate()
    {
        if (_world != null)
            _world.RequestVisualUpdate(this);
        else
            ApplyQueuedVisual();
    }

    private void UpdateColliders()
    {
        if (Engine.IsInPhysicsFrame() && IsInsideTree())
        {
            if (_colliderUpdateDeferred)
                return;
            _colliderUpdateDeferred = true;
            Callable.From(ApplyDeferredColliderStage).CallDeferred();
            return;
        }
        ApplyColliderStage();
    }

    private void ApplyDeferredColliderStage()
    {
        _colliderUpdateDeferred = false;
        ApplyColliderStage();
    }

    private void ApplyColliderStage()
    {
        foreach (ColliderEntry entry in _colliders)
        {
            CollisionShape3D shape = entry.Shape;
            if (shape == null || !GodotObject.IsInstanceValid(shape))
                continue;
            shape.Disabled = (!entry.KeepWhenBroken && _broken)
                || _stage < entry.MinStage || _stage > entry.MaxStage;
        }
    }

    private void ApplyStageVisual()
    {
        EnsureInitialized();
        int shown = _broken ? StageCount : _stage;

        int best = -1;
        for (int i = 0; i <= shown && i < _stageVisuals.Count; i++)
        {
            if (_stageVisuals[i] != null)
                best = i;
        }

        for (int i = 0; i < _stageVisuals.Count; i++)
        {
            Node3D visual = _stageVisuals[i];
            if (visual != null && GodotObject.IsInstanceValid(visual))
                visual.Visible = i == best;
        }

        if (_fallbackVisual != null && GodotObject.IsInstanceValid(_fallbackVisual))
        {
            bool visible = _stageVisuals.Count == 0 && !_broken;
            _fallbackVisual.Visible = visible;
            _fallbackVisual.Scale = Vector3.One * Mathf.Max(0.35f, 1f - 0.12f * _stage);
        }

        _appliedVisualCount++;
    }

    private void StartRespawnTimer()
    {
        if (_profile == null || _profile.RespawnSeconds <= 0f)
            return;
        _respawnTimer = _profile.RespawnSeconds;
        SetProcess(true);
    }

    private void SpawnBreakDebris(in HitInfo hit, bool broke)
    {
        if (_world == null || !IsInsideTree())
            return;

        int count = broke ? _profile.FragmentCount : Mathf.Max(1, _profile.FragmentCount / 2);
        if (count <= 0)
            return;

        Vector3 point = hit.ImpactPoint.LengthSquared() > 0.0001f ? hit.ImpactPoint : GlobalPosition;
        float strength = 1f + Mathf.Clamp(hit.Impulse, 0f, 20f) * 0.08f;
        _world.SpawnDebris(point, hit.Normal, _profile.DebrisSurface, strength, count);
    }

    private void EnsureInitialized(bool allowFallback = true)
    {
        _initialized = true;
        if (allowFallback && _profile != null && _stageVisuals.Count == 0 && _fallbackVisual == null)
            EnsureFallbackVisual();
    }

    private void EnsureFallbackVisual()
    {
        if (_profile == null)
            return;

        float size = _profile.SizeRadius * 2f;
        var mesh = new BoxMesh { Size = new Vector3(size, size, size) };

        if (_fallbackVisual == null)
        {
            _fallbackVisual = new MeshInstance3D
            {
                Name = "FallbackVisual",
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            AddChild(_fallbackVisual);
        }

        _fallbackVisual.Mesh = mesh;
        _fallbackVisual.MaterialOverride = FallbackMaterial(_profile.Surface);
        _fallbackVisual.Position = Vector3.Up * _profile.SizeRadius;
    }

    private static StandardMaterial3D FallbackMaterial(CombatSurface surface)
    {
        if (FallbackMaterials.TryGetValue(surface, out StandardMaterial3D cached))
            return cached;

        Color color = surface switch
        {
            CombatSurface.Glass => new Color(0.55f, 0.85f, 0.95f, 0.75f),
            CombatSurface.Wood => new Color(0.52f, 0.33f, 0.16f),
            CombatSurface.SheetMetal => new Color(0.62f, 0.66f, 0.70f),
            CombatSurface.Steel => new Color(0.46f, 0.50f, 0.55f),
            CombatSurface.Concrete => new Color(0.55f, 0.53f, 0.50f),
            CombatSurface.VehicleHull => new Color(0.55f, 0.18f, 0.20f),
            CombatSurface.Electronics => new Color(0.20f, 0.90f, 0.92f),
            CombatSurface.Flesh => new Color(0.72f, 0.28f, 0.28f),
            _ => new Color(0.70f, 0.70f, 0.70f)
        };

        var material = new StandardMaterial3D
        {
            AlbedoColor = color,
            Roughness = 0.8f,
            Metallic = 0.1f
        };
        FallbackMaterials[surface] = material;
        return material;
    }
}
