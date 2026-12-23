using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Owns the registered breakables, their shape lookup and the pooled debris for one
/// world/chunk scope. Visual stage swaps are queued and applied at most four per
/// physics tick; health and collision state never wait for that queue.
/// </summary>
public partial class DestructibleWorld : Node3D
{
    public const int MaxBreakApplicationsPerTick = 4;
    private const int VisualQueueCapacity = 128;

    private readonly List<DestructibleProp> _props = new();
    private readonly Dictionary<ShapeKey, DestructibleProp> _shapeLookup = new();
    private readonly Dictionary<DestructibleProp, List<ShapeKey>> _propShapes = new();
    private readonly DestructibleProp[] _visualQueue = new DestructibleProp[VisualQueueCapacity];

    private int _visualHead;
    private int _visualCount;
    private int _nextRootId = 1;
    private DebrisPool _debris;

    /// <summary>Raised when a prop joins the world registry (bridge snapshot hook).</summary>
    public event Action<DestructibleProp> PropRegistered;

    /// <summary>Raised when a registered prop's stage/broken state changes from damage or respawn.</summary>
    public event Action<DestructibleProp> PropStateChanged;

    /// <summary>
    /// Optional transform/point lookup for chunk-backed breakables that are not
    /// individually registered as nodes yet.
    /// </summary>
    public Func<Vector3, DestructibleProp> ChunkLookup { get; set; }

    public int RegisteredPropCount => _props.Count;
    public IReadOnlyList<DestructibleProp> RegisteredProps => _props;
    public int BrokenPropCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _props.Count; i++)
            {
                if (_props[i] != null && GodotObject.IsInstanceValid(_props[i]) && _props[i].IsBroken)
                    count++;
            }
            return count;
        }
    }
    public int PendingVisualCount => _visualCount;
    public int LastProcessedVisuals { get; private set; }
    public DebrisPool Debris => _debris;
    public int ActiveDebrisCount =>
        _debris != null && GodotObject.IsInstanceValid(_debris) ? _debris.ActiveCount : 0;

    public override void _Ready() => SetPhysicsProcess(false);

    public override void _PhysicsProcess(double delta)
    {
        using var perf = PerfProbe.Measure(PerfHotspot.DestructionTick);
        if (_visualCount == 0)
        {
            SetPhysicsProcess(false);
            return;
        }
        ProcessPending(MaxBreakApplicationsPerTick);
    }

    public override void _ExitTree()
    {
        ClearPendingVisuals();
        if (_debris != null && GodotObject.IsInstanceValid(_debris))
            _debris.Clear();
    }

    /// <summary>Registers a prop and returns its assigned damage root id.</summary>
    public int Register(DestructibleProp prop)
    {
        if (prop == null)
            return -1;

        if (_props.Contains(prop))
            return prop.DamageRootId;

        DamageRootPolicy policy = prop.Profile?.RootPolicy ?? DamageRootPolicy.UniquePerProp;
        int rootId;
        if (policy == DamageRootPolicy.Explicit && prop.DamageRootId >= 0)
        {
            rootId = prop.DamageRootId;
            _nextRootId = Mathf.Max(_nextRootId, rootId + 1);
        }
        else
        {
            rootId = _nextRootId++;
        }

        prop.AssignDamageRootId(rootId);
        prop.BindWorld(this);
        _props.Add(prop);
        prop.StateApplied += OnPropStateApplied;
        BindPropColliders(prop);
        PropRegistered?.Invoke(prop);
        return rootId;
    }

    public bool Unregister(DestructibleProp prop)
    {
        if (prop == null || !_props.Remove(prop))
            return false;

        if (GodotObject.IsInstanceValid(prop))
            prop.StateApplied -= OnPropStateApplied;

        if (_propShapes.TryGetValue(prop, out List<ShapeKey> keys))
        {
            foreach (ShapeKey key in keys)
                _shapeLookup.Remove(key);
            _propShapes.Remove(prop);
        }

        prop.BindWorld(null);
        return true;
    }

    private void OnPropStateApplied(DestructibleProp prop, int stage, bool broken)
    {
        _ = stage;
        _ = broken;
        PropStateChanged?.Invoke(prop);
    }

    /// <summary>Stable registry index used by sparse break deltas.</summary>
    public DestructibleProp GetRegisteredProp(int index)
        => index >= 0 && index < _props.Count && GodotObject.IsInstanceValid(_props[index]) ? _props[index] : null;

    public int IndexOfProp(DestructibleProp prop) => prop == null ? -1 : _props.IndexOf(prop);

    /// <summary>
    /// Applies an authoritative break state to one registered prop without running
    /// damage. Returns true only when the replica actually changed.
    /// </summary>
    public bool ApplyReplicaState(int index, int stage, bool broken, int healthBucket)
    {
        DestructibleProp prop = GetRegisteredProp(index);
        if (prop == null)
            return false;
        int health = broken ? 0 : CombatStateClamp.HealthFromBucket(healthBucket, prop.MaxHealth);
        return prop.ApplyReplicaState(stage, broken, health);
    }

    /// <summary>
    /// Maps a collision shape to its prop. Returns false when the body is not in the
    /// physics server yet; the prop retries from _Ready, and ancestor lookup still works.
    /// </summary>
    public bool RegisterCollider(CollisionObject3D body, CollisionShape3D shape, DestructibleProp prop)
    {
        if (body == null || shape == null || prop == null || shape.Shape == null)
            return false;

        int shapeIndex = FindShapeIndex(body, shape);
        if (shapeIndex < 0)
            return false;

        return RegisterShapeLookup(body.GetRid().Id, shapeIndex, prop);
    }

    /// <summary>Direct chunk registration: (body RID, shape index) to prop.</summary>
    public bool RegisterShapeLookup(ulong bodyId, int shapeIndex, DestructibleProp prop)
    {
        if (shapeIndex < 0)
            return false;

        var key = new ShapeKey(bodyId, shapeIndex);
        if (prop == null)
        {
            _shapeLookup.Remove(key);
            return false;
        }

        _shapeLookup[key] = prop;
        if (!_propShapes.TryGetValue(prop, out List<ShapeKey> keys))
        {
            keys = new List<ShapeKey>();
            _propShapes[prop] = keys;
        }
        if (!keys.Contains(key))
            keys.Add(key);
        return true;
    }

    /// <summary>Constant-time shape lookup; no scene-tree scan on the hit path.</summary>
    public DestructibleProp Resolve(ulong bodyId, int shapeIndex) =>
        _shapeLookup.TryGetValue(new ShapeKey(bodyId, shapeIndex), out DestructibleProp prop) ? prop : null;

    public DestructibleProp Resolve(Rid bodyRid, int shapeIndex) =>
        Resolve(bodyRid.Id, shapeIndex);

    /// <summary>
    /// Shape lookup first, then an ancestor walk as the migration fallback, then the
    /// optional chunk callback.
    /// </summary>
    public DestructibleProp Resolve(Node collider, int shapeIndex = -1)
    {
        if (collider == null)
            return null;

        if (shapeIndex >= 0 && collider is CollisionObject3D body)
        {
            DestructibleProp shaped = Resolve(body.GetRid().Id, shapeIndex);
            if (shaped != null)
                return shaped;
        }

        for (Node node = collider; node != null; node = node.GetParent())
        {
            if (node is DestructibleProp prop)
                return prop;
        }

        if (ChunkLookup != null && collider is Node3D spatial)
            return ChunkLookup(spatial.GlobalPosition);
        return null;
    }

    public DestructibleProp ResolveAt(Vector3 worldPoint) => ChunkLookup?.Invoke(worldPoint);

    /// <summary>Spawns pooled cosmetic debris for a break or stage change.</summary>
    public void SpawnDebris(Vector3 position, Vector3 normal, CombatSurface surface, float strength, int count)
    {
        if (count <= 0)
            return;
        DebrisPool pool = EnsureDebrisPool();
        pool.Burst(position, normal, surface, strength, count);
    }

    /// <summary>Queues one visual stage application; duplicate requests collapse.</summary>
    public void RequestVisualUpdate(DestructibleProp prop)
    {
        if (prop == null || prop.HasPendingVisual)
            return;

        if (_visualCount == VisualQueueCapacity)
            ProcessPending(1);

        int tail = (_visualHead + _visualCount) % VisualQueueCapacity;
        _visualQueue[tail] = prop;
        _visualCount++;
        prop.MarkVisualPending();

        if (IsInsideTree())
            SetPhysicsProcess(true);
    }

    /// <summary>Applies up to <paramref name="budget"/> queued visuals; returns the count.</summary>
    public int ProcessPending(int budget)
    {
        int applied = 0;
        while (applied < budget && _visualCount > 0)
        {
            DestructibleProp prop = _visualQueue[_visualHead];
            _visualQueue[_visualHead] = null;
            _visualHead = (_visualHead + 1) % VisualQueueCapacity;
            _visualCount--;

            if (prop == null || !GodotObject.IsInstanceValid(prop))
                continue;

            prop.ApplyQueuedVisual();
            applied++;
        }

        LastProcessedVisuals = applied;
        if (_visualCount == 0)
            SetPhysicsProcess(false);
        return applied;
    }

    public void ClearPendingVisuals()
    {
        for (int i = 0; i < _visualCount; i++)
        {
            int index = (_visualHead + i) % VisualQueueCapacity;
            DestructibleProp prop = _visualQueue[index];
            if (prop != null && GodotObject.IsInstanceValid(prop))
                prop.ClearVisualPending();
            _visualQueue[index] = null;
        }
        _visualHead = 0;
        _visualCount = 0;
        SetPhysicsProcess(false);
    }

    /// <summary>Revives every broken prop, clears its visuals and empties the debris pool.</summary>
    public void RespawnAll()
    {
        ClearPendingVisuals();
        if (_debris != null && GodotObject.IsInstanceValid(_debris))
            _debris.Clear();

        for (int i = 0; i < _props.Count; i++)
        {
            DestructibleProp prop = _props[i];
            if (prop != null && GodotObject.IsInstanceValid(prop) && prop.IsBroken)
                prop.Respawn();
        }
    }

    /// <summary>Restores every prop to intact and clears all world state.</summary>
    public void ResetAll()
    {
        ClearPendingVisuals();
        if (_debris != null && GodotObject.IsInstanceValid(_debris))
            _debris.Clear();

        for (int i = 0; i < _props.Count; i++)
        {
            DestructibleProp prop = _props[i];
            if (prop != null && GodotObject.IsInstanceValid(prop))
                prop.ResetProp();
        }
    }

    internal void BindPropColliders(DestructibleProp prop)
    {
        prop?.BindColliders(this);
    }

    private DebrisPool EnsureDebrisPool()
    {
        if (_debris != null && GodotObject.IsInstanceValid(_debris))
            return _debris;

        _debris = new DebrisPool { Name = "DebrisPool" };
        AddChild(_debris);
        return _debris;
    }

    private static int FindShapeIndex(CollisionObject3D body, CollisionShape3D shape)
    {
        foreach (int ownerId in body.GetShapeOwners())
        {
            uint id = (uint)ownerId;
            int count = body.ShapeOwnerGetShapeCount(id);
            for (int i = 0; i < count; i++)
            {
                if (body.ShapeOwnerGetShape(id, i) == shape.Shape)
                    return body.ShapeOwnerGetShapeIndex(id, i);
            }
        }
        return -1;
    }

    private readonly struct ShapeKey : IEquatable<ShapeKey>
    {
        private readonly ulong _bodyId;
        private readonly int _shapeIndex;

        public ShapeKey(ulong bodyId, int shapeIndex)
        {
            _bodyId = bodyId;
            _shapeIndex = shapeIndex;
        }

        public bool Equals(ShapeKey other) =>
            _bodyId == other._bodyId && _shapeIndex == other._shapeIndex;

        public override bool Equals(object obj) => obj is ShapeKey other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(_bodyId, _shapeIndex);
    }
}
