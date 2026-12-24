using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Compact runtime owner for the nine original Vancouver landmarks. Flat per-landmark
/// damage state, staged MultiMesh visuals, and a separate landmark collision shape.
/// No per-landmark or per-hit nodes.
/// </summary>
public partial class LandmarkDestruction : Node, IDamageReceiverAtPoint, IBlastTargetCollector
{
    private const int MaxQueuedVisualUpdatesPerTick = 4;
    private const float RubbleCollisionHeight = 0.6f;
    private const float BoundsPadding = 0.35f;
    internal const int CollisionVertexCount = 24; // 4 walls * 2 tris * 3 verts

    private sealed class LandmarkRecord : IDamageReceiver, ICombatStructureReceiver
    {
        public LandmarkDestruction Owner;
        public int Index;
        public string Kind = string.Empty;
        public Vector3 WorldPosition; // placement origin (mesh local origin in world)
        public Vector3 LocalCenter;   // AABB center in local mesh space
        public float Yaw;
        public float HalfX;
        public float HalfZ;
        public float FullHeight;
        public int MaxHealth;
        public int Health;
        public int Stage;
        public int DamageRootId { get; set; }
        public int CollisionVertexStart;
        public Aabb SourceBounds;
        public bool VisualDirty;

        public MeshInstance3D OriginalNode;
        public Transform3D OriginalTransform;
        public bool OriginalVisible = true;

        public int StageVisualSlot = -1;
        public string CurrentStageBatchKey = string.Empty;

        public Vector3 HitLocal0;
        public float HitRadius0;
        public Vector3 HitLocal1;
        public float HitRadius1;
        public int HitMaskCount;
        public float HitSeed;

        public bool IsStructure => true;
        public bool IsDestroyed => Stage >= 3 && Health <= 0;
        public bool IsDamaged => Health < MaxHealth || Stage > 0;

        public Vector3 WorldCenter => LandmarkDestruction.LocalToWorld(WorldPosition, Yaw, LocalCenter);

        public DamageResult ApplyDamage(in HitInfo hit)
        {
            if (Owner == null)
                return DamageResult.Ignored(DamageRootId, hit.PartId);
            return Owner.ApplyDamageToLandmark(this, hit);
        }
    }

    private sealed class StageBatch
    {
        public string Kind = string.Empty;
        public int Stage;
        public MultiMeshInstance3D Node;
        public MultiMesh MultiMesh;
        public readonly List<int> LandmarkIndices = new();
    }

    private readonly List<LandmarkRecord> _landmarks = new();

    /// <summary>Raised once per authoritative stage change (landmark index, new stage).</summary>
    public event Action<int, int> StageChanged;
    private readonly Dictionary<string, StageBatch> _stageBatches = new(StringComparer.Ordinal); // key Kind|Stage
    private readonly Queue<int> _visualQueue = new();
    private readonly HashSet<int> _queuedVisual = new();
    private readonly List<BlastTarget> _blastScratch = new();

    private StaticBody3D _collisionBody;
    private ConcavePolygonShape3D _collisionShape;
    private Vector3[] _collisionFaces = Array.Empty<Vector3>();
    private Vector3[] _originalCollisionFaces = Array.Empty<Vector3>();
    private bool _collisionShapeDirty;
    private Node _batchParent;
    private Material _pendingStageMaterial;
    private Material _batchMaterial;
    private ShaderMaterial _landmarkDamageMaterial;
    private DebrisPool _debrisPool;
    private bool _hiddenByPresentation;
    private int _prewarmCursor;
    private const int MaxHitMasks = 2;

    public int LandmarkCount => _landmarks.Count;
    public int DamagedCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _landmarks.Count; i++)
                if (_landmarks[i].IsDamaged) count++;
            return count;
        }
    }
    public int DestroyedCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _landmarks.Count; i++)
                if (_landmarks[i].Stage >= 3) count++;
            return count;
        }
    }
    public int PendingVisualCount => _visualQueue.Count;
    public int ActiveStageBatchCount => _stageBatches.Count;
    public int ActiveStageBatchNodeCount
    {
        get
        {
            int count = 0;
            foreach (StageBatch batch in _stageBatches.Values)
                if (batch?.Node != null) count++;
            return count;
        }
    }

    public override void _Ready()
    {
        DamageService.RegisterPointResolver(this);
    }

    public override void _ExitTree()
    {
        DamageService.UnregisterPointResolver(this);
        ReleaseBatches();
        LandmarkStageKit.ReleaseCaches();
    }

    public override void _PhysicsProcess(double delta)
    {
        using var perf = PerfProbe.Measure(PerfHotspot.DestructionTick);
        int processed = 0;
        while (processed < MaxQueuedVisualUpdatesPerTick && _visualQueue.Count > 0)
        {
            int index = _visualQueue.Dequeue();
            _queuedVisual.Remove(index);
            if (index < 0 || index >= _landmarks.Count)
                continue;
            LandmarkRecord l = _landmarks[index];
            if (!l.VisualDirty)
                continue;
            ApplyVisualState(l);
            l.VisualDirty = false;
            processed++;
        }

        if (_collisionShapeDirty)
        {
            ApplyCollisionShape();
            _collisionShapeDirty = false;
        }

        if (_visualQueue.Count == 0 && !_collisionShapeDirty)
            SetPhysicsProcess(false);
    }

    internal void Configure(StaticBody3D collisionBody, ConcavePolygonShape3D collisionShape, Vector3[] faces, Node batchParent = null)
    {
        _collisionBody = collisionBody;
        _collisionShape = collisionShape;
        _collisionFaces = faces ?? Array.Empty<Vector3>();
        _originalCollisionFaces = (Vector3[])_collisionFaces.Clone();
        _batchParent = batchParent ?? this;
        _landmarks.Clear();
        _visualQueue.Clear();
        _queuedVisual.Clear();
        _prewarmCursor = 0;
        ReleaseBatches();
        _collisionShapeDirty = false;
        SetPhysicsProcess(false);
    }

    internal void AddLandmark(int index, string kind, Vector3 worldPosition, float yaw, Aabb localBounds, MeshInstance3D originalNode)
    {
        Vector3 size = localBounds.Size;
        Vector3 center = localBounds.Position + size * 0.5f;
        float halfX = Mathf.Max(0.5f, size.X * 0.5f + 0.15f);
        float halfZ = Mathf.Max(0.5f, size.Z * 0.5f + 0.15f);
        float fullHeight = Mathf.Max(1.0f, localBounds.Position.Y + size.Y);
        int maxHealth = MaxHealthForKind(kind);
        var rec = new LandmarkRecord
        {
            Owner = this,
            Index = index,
            Kind = kind ?? string.Empty,
            WorldPosition = worldPosition,
            LocalCenter = center,
            Yaw = yaw,
            HalfX = halfX,
            HalfZ = halfZ,
            FullHeight = fullHeight,
            MaxHealth = maxHealth,
            Health = maxHealth,
            Stage = 0,
            CollisionVertexStart = index * CollisionVertexCount,
            SourceBounds = localBounds,
            OriginalNode = originalNode,
            OriginalTransform = originalNode != null ? originalNode.Transform : default,
            OriginalVisible = originalNode?.Visible ?? true,
        };
        _landmarks.Add(rec);
    }

    public void AssignDamageRootIds(int startId)
    {
        int id = startId;
        for (int i = 0; i < _landmarks.Count; i++)
            _landmarks[i].DamageRootId = id++;
    }

    public int NextDamageRootIdAfterAssigned()
    {
        int max = 0;
        for (int i = 0; i < _landmarks.Count; i++)
            if (_landmarks[i].DamageRootId > max) max = _landmarks[i].DamageRootId;
        return max + 1;
    }

    public void SetStageBatchMaterial(Material material)
    {
        _pendingStageMaterial = material;
        _batchMaterial = EnsureLandmarkDamageMaterial() ?? material;
        foreach (StageBatch batch in _stageBatches.Values)
        {
            if (batch?.Node != null)
            {
                Material batchMat = _batchMaterial;
                if (batchMat is ShaderMaterial shaderMat)
                    batchMat = (ShaderMaterial)shaderMat.Duplicate();
                batch.Node.MaterialOverride = batchMat;
            }
        }
    }

    public void SetEndlessPresentation(bool active)
    {
        _hiddenByPresentation = active;
        for (int i = 0; i < _landmarks.Count; i++)
            ApplyPresentationVisibility(_landmarks[i]);
        foreach (StageBatch batch in _stageBatches.Values)
        {
            if (batch?.Node != null)
                batch.Node.Visible = !active && batch.LandmarkIndices.Count > 0;
        }
    }

    public IDamageReceiver ResolveReceiverAtPoint(Node collider, Vector3 worldPoint)
    {
        if (_collisionBody == null || collider == null)
            return null;
        if (collider != _collisionBody)
            return null;
        return ResolveLandmarkRecordAtPoint(worldPoint);
    }

    public int CollectBlastTargets(Node collider, Vector3 origin, float radius, List<BlastTarget> results, int maxResults)
    {
        if (_collisionBody == null || results == null)
            return 0;
        if (collider != _collisionBody)
            return 0;

        int before = results.Count;
        float maxDistSq = radius * radius + 0.25f;
        for (int i = 0; i < _landmarks.Count && results.Count < maxResults; i++)
        {
            LandmarkRecord l = _landmarks[i];
            if (l.Health <= 0)
                continue;
            Vector3 closest = ClosestPointOnLandmarkBounds(l, origin);
            float distSq = closest.DistanceSquaredTo(origin);
            if (distSq > maxDistSq)
                continue;
            results.Add(new BlastTarget { Receiver = l, Point = closest });
        }
        for (int i = before + 1; i < results.Count; i++)
        {
            BlastTarget key = results[i];
            float keyDist = key.Point.DistanceSquaredTo(origin);
            int j = i - 1;
            while (j >= before && results[j].Point.DistanceSquaredTo(origin) > keyDist)
            {
                results[j + 1] = results[j];
                j--;
            }
            results[j + 1] = key;
        }
        return results.Count - before;
    }

    public int ResolveLandmarkIndexAtPoint(Vector3 worldPoint)
    {
        LandmarkRecord rec = ResolveLandmarkRecordAtPoint(worldPoint);
        return rec?.Index ?? -1;
    }

    public void SetDebrisPool(DebrisPool pool) => _debrisPool = pool;

    private ShaderMaterial EnsureLandmarkDamageMaterial()
    {
        if (_landmarkDamageMaterial != null && GodotObject.IsInstanceValid(_landmarkDamageMaterial))
            return _landmarkDamageMaterial;
        var shader = GD.Load<Shader>("res://assets/shader/facade_finish.gdshader");
        _landmarkDamageMaterial = new ShaderMaterial { Shader = shader };
        _landmarkDamageMaterial.SetShaderParameter("atmosphere", 0);
        _landmarkDamageMaterial.SetShaderParameter("preserve_vertex_color", true);
        _landmarkDamageMaterial.SetShaderParameter("damage_visual", 0.0f);
        return _landmarkDamageMaterial;
    }

    private DebrisPool ResolveDebrisPool()
    {
        if (_debrisPool != null && GodotObject.IsInstanceValid(_debrisPool)) return _debrisPool;
        _debrisPool = GetNodeOrNull<DebrisPool>("../DebrisPool");
        if (_debrisPool == null)
        {
            var world = GetNodeOrNull<DestructibleWorld>("../DestructibleWorld");
            _debrisPool = world?.Debris;
        }
        return _debrisPool;
    }

    private void EmitStageDust(LandmarkRecord l, Vector3 worldPoint, Vector3 normal)
    {
        DebrisPool pool = ResolveDebrisPool();
        if (pool == null) return;
        Vector3 n = normal.LengthSquared() > 0.0001f ? normal.Normalized() : Vector3.Up;
        float radius = l.HitRadius0 > 0.1f ? l.HitRadius0 : 2.5f;
        pool.EmitDestructionDust(worldPoint, n, radius, l.Stage);
    }

    public IDamageReceiver ResolveDamageReceiverAtPoint(Vector3 worldPoint) => ResolveLandmarkRecordAtPoint(worldPoint);

    public int GetStageForIndex(int index) => index >= 0 && index < _landmarks.Count ? _landmarks[index].Stage : -1;
    public int GetHealthForIndex(int index) => index >= 0 && index < _landmarks.Count ? _landmarks[index].Health : -1;
    public int GetMaxHealthForIndex(int index) => index >= 0 && index < _landmarks.Count ? _landmarks[index].MaxHealth : -1;
    public int GetDamageRootIdForIndex(int index) => index >= 0 && index < _landmarks.Count ? _landmarks[index].DamageRootId : -1;
    public Vector3 GetLandmarkPosition(int index) => index >= 0 && index < _landmarks.Count ? _landmarks[index].WorldPosition : Vector3.Zero;
    public string GetKindForIndex(int index) => index >= 0 && index < _landmarks.Count ? _landmarks[index].Kind : string.Empty;
    public bool IsRegisteredCollisionBody(Node node) => node != null && node == _collisionBody;

    /// <summary>
    /// Prewarms up to <paramref name="budget"/> damage-stage landmark meshes (stages 1-3)
    /// for configured landmark kinds into the shared static cache. Returns meshes built.
    /// Recommended parent call site: after landmarks are configured/added during track setup,
    /// call repeatedly across setup frames/ticks (budget 1-2) until
    /// <see cref="IsStageMeshCacheWarmed"/> is true. Do not call from damage resolution.
    /// </summary>
    public int PrewarmStageMeshes(int budget = 1)
    {
        if (budget <= 0 || _landmarks.Count == 0)
            return 0;

        int builtNow = 0;
        int scanned = 0;
        while (scanned < _landmarks.Count && builtNow < budget)
        {
            int idx = _prewarmCursor % _landmarks.Count;
            _prewarmCursor = (_prewarmCursor + 1) % _landmarks.Count;
            scanned++;
            LandmarkRecord l = _landmarks[idx];
            if (string.IsNullOrEmpty(l.Kind) || LandmarkStageKit.HasAllDamageStages(l.Kind))
                continue;
            // Match CreateStageBatch, which keys the shared mesh by kind and uses the
            // first landmark of that kind's bounds. Using the cursor landmark's bounds
            // would bake a wrong-size mesh when duplicate kinds have different AABBs.
            Aabb bounds = l.SourceBounds;
            for (int i = 0; i < _landmarks.Count; i++)
            {
                if (string.Equals(_landmarks[i].Kind, l.Kind, StringComparison.Ordinal))
                {
                    bounds = _landmarks[i].SourceBounds;
                    break;
                }
            }
            builtNow += LandmarkStageKit.PrewarmKind(l.Kind, bounds, budget - builtNow);
        }

        return builtNow;
    }

    /// <summary>True when all damage-stage meshes for configured landmark kinds are cached.</summary>
    public bool IsStageMeshCacheWarmed()
    {
        for (int i = 0; i < _landmarks.Count; i++)
        {
            string kind = _landmarks[i].Kind;
            if (!string.IsNullOrEmpty(kind) && !LandmarkStageKit.HasAllDamageStages(kind))
                return false;
        }
        return true;
    }

    /// <summary>Number of cached landmark damage-stage meshes (stages 1-3).</summary>
    public int WarmedDamageStageMeshCount() => LandmarkStageKit.WarmedDamageStageCount;

    /// <summary>Total landmark damage-stage meshes targeted by prewarm (unique kinds * 3).</summary>
    public int DamageStageMeshTargetCount()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < _landmarks.Count; i++)
            if (!string.IsNullOrEmpty(_landmarks[i].Kind))
                seen.Add(_landmarks[i].Kind);
        return seen.Count * (LandmarkStageKit.StageCount - 1);
    }

    /// <summary>Total cached landmark stage meshes including stage 0 entries built on demand.</summary>
    public int CachedStageMeshCount() => LandmarkStageKit.CachedMeshCount;

    public DamageResult ApplyDamageToIndexForTest(int index, int damage, DamageType type = DamageType.Ballistic, int shotId = 1)
    {
        if (index < 0 || index >= _landmarks.Count)
            return DamageResult.Ignored();
        var hit = new HitInfo
        {
            Damage = damage,
            Type = type,
            DamageRootId = _landmarks[index].DamageRootId,
            ImpactPoint = _landmarks[index].WorldCenter + Vector3.Up * 2f,
            Normal = Vector3.Back,
            Direction = Vector3.Forward,
            ShotId = shotId,
            SelfDamageScale = 1f,
            WeaponId = "test"
        };
        return _landmarks[index].ApplyDamage(hit);
    }

    /// <summary>Godot-callable int wrapper for smoke scripts.</summary>
    public int DamageForTest(int index, int damage, int damageType, int shotId)
        => ApplyDamageToIndexForTest(index, damage, (DamageType)Mathf.Clamp(damageType, 0, (int)DamageType.Fall), shotId).AppliedDamage;

    public int GetHealthBucketForIndex(int index)
    {
        if (index < 0 || index >= _landmarks.Count) return 0;
        LandmarkRecord l = _landmarks[index];
        if (l.MaxHealth <= 0) return 0;
        return Mathf.Clamp(Mathf.RoundToInt(l.Health * 255.0f / l.MaxHealth), 0, 255);
    }

    public bool ApplyReplicaStage(int index, int stage, int healthBucket)
    {
        if (index < 0 || index >= _landmarks.Count) return false;
        LandmarkRecord l = _landmarks[index];
        int clampedStage = Mathf.Clamp(stage, 0, 3);
        int bucket = Mathf.Clamp(healthBucket, 0, 255);
        int health = Mathf.Clamp(Mathf.RoundToInt(l.MaxHealth * bucket / 255.0f), 0, l.MaxHealth);
        if (clampedStage >= 3 && health <= 0) health = 1;
        if (l.Stage == clampedStage && l.Health == health) return false;
        bool stageChanged = l.Stage != clampedStage;
        l.Stage = clampedStage;
        l.Health = health;
        if (stageChanged)
        {
            l.VisualDirty = true;
            QueueVisual(l.Index);
            UpdateCollisionForLandmark(l);
            _collisionShapeDirty = true;
            SetPhysicsProcess(true);
            EmitStageDust(l, l.WorldCenter, Vector3.Up);
        }
        return true;
    }

    public void DebugForceProcessVisualQueue(int max = MaxQueuedVisualUpdatesPerTick)
    {
        int processed = 0;
        while (processed < max && _visualQueue.Count > 0)
        {
            int index = _visualQueue.Dequeue();
            _queuedVisual.Remove(index);
            if (index < 0 || index >= _landmarks.Count) continue;
            LandmarkRecord l = _landmarks[index];
            if (!l.VisualDirty) continue;
            ApplyVisualState(l);
            l.VisualDirty = false;
            processed++;
        }
        if (_collisionShapeDirty)
        {
            ApplyCollisionShape();
            _collisionShapeDirty = false;
        }
    }

    private static void ApplyBatchHitMask(StageBatch batch, LandmarkRecord single)
    {
        if (batch?.Node == null || batch.Node.MaterialOverride is not ShaderMaterial material)
            return;
        bool active = single != null && batch.LandmarkIndices.Count == 1 && single.HitRadius0 > 0.001f;
        material.SetShaderParameter("hit_local_0", active
            ? new Vector4(single.HitLocal0.X, single.HitLocal0.Y, single.HitLocal0.Z, single.HitRadius0)
            : Vector4.Zero);
        material.SetShaderParameter("hit_local_1", active && single.HitRadius1 > 0.001f
            ? new Vector4(single.HitLocal1.X, single.HitLocal1.Y, single.HitLocal1.Z, single.HitRadius1)
            : Vector4.Zero);
        material.SetShaderParameter("damage_seed", active ? single.HitSeed : 0f);
    }

    private void RefreshStageBatchInstance(LandmarkRecord l)
    {
        if (string.IsNullOrEmpty(l.CurrentStageBatchKey) || l.StageVisualSlot < 0) return;
        if (!_stageBatches.TryGetValue(l.CurrentStageBatchKey, out StageBatch batch) || batch?.MultiMesh == null) return;
        if (l.StageVisualSlot >= batch.MultiMesh.InstanceCount) return;
        ApplyBatchHitMask(batch, l);
    }

    private static void RecordHitMask(LandmarkRecord l, Vector3 worldPoint, DamageType type, int appliedDamage)
    {
        float c = Mathf.Cos(l.Yaw);
        float s = Mathf.Sin(l.Yaw);
        float dx = worldPoint.X - l.WorldPosition.X;
        float dz = worldPoint.Z - l.WorldPosition.Z;
        Vector3 local = new Vector3(c * dx - s * dz, worldPoint.Y - l.WorldPosition.Y, s * dx + c * dz);
        float radius = type == DamageType.Explosive ? 4.2f : (type == DamageType.Pellet ? 1.4f : 2.6f);
        radius += Mathf.Clamp(appliedDamage / 140f, 0f, 1.4f);
        if (l.HitMaskCount <= 0 || radius >= l.HitRadius0 * 0.85f)
        {
            l.HitLocal1 = l.HitLocal0; l.HitRadius1 = l.HitRadius0;
            l.HitLocal0 = local; l.HitRadius0 = radius;
        }
        else
        {
            l.HitLocal1 = local; l.HitRadius1 = radius;
        }
        l.HitMaskCount = Mathf.Clamp(l.HitMaskCount + 1, 1, MaxHitMasks);
        if (l.HitSeed == 0f) l.HitSeed = (l.Index * 1.91f) % 17.0f + 1.0f;
    }

    private DamageResult ApplyDamageToLandmark(LandmarkRecord l, in HitInfo hit)
    {
        if (l.Health <= 0)
            return DamageResult.Ignored(l.DamageRootId, hit.PartId, CombatSurface.Concrete);

        // Landmarks are concrete/steel civic structures. Use the stronger of concrete/steel
        // for the same reason city blocks do. Shock/EMP has no defensible electronics
        // gameplay profile on these static landmarks, so report rejected with no health loss.
        float mult = DestructibleProfile.MaterialMultiplier(CombatSurface.Concrete, hit.Type);
        float steel = DestructibleProfile.MaterialMultiplier(CombatSurface.Steel, hit.Type);
        if (steel > mult) mult = steel;
        if (hit.Type == DamageType.Shock || mult <= 0f || hit.Damage <= 0)
            return DamageResult.Rejected(l.DamageRootId, hit.PartId, CombatSurface.Concrete);

        // Self-damage scaling is for a shooter catching its own blast; a landmark must not
        // discount incoming damage by the shooter's self-damage factor.
        bool selfHit = hit.SourceActorId > 0 && hit.SourceActorId == l.DamageRootId;
        float scale = selfHit && hit.SelfDamageScale > 0f ? Mathf.Clamp(hit.SelfDamageScale, 0f, 2f) : 1f;
        int applied = Mathf.Max(1, Mathf.RoundToInt(hit.Damage * mult * scale));
        l.Health = Mathf.Max(0, l.Health - applied);
        RecordHitMask(l, hit.ImpactPoint, hit.Type, applied);
        int newStage = ComputeStage(l.Health, l.MaxHealth);
        bool stageChanged = newStage != l.Stage;
        bool destroyed = l.Health <= 0;
        if (destroyed)
            newStage = 3;
        l.Stage = newStage;

        if (!stageChanged && !string.IsNullOrEmpty(l.CurrentStageBatchKey))
            RefreshStageBatchInstance(l);

        if (stageChanged)
        {
            l.VisualDirty = true;
            QueueVisual(l.Index);
            UpdateCollisionForLandmark(l);
            _collisionShapeDirty = true;
            SetPhysicsProcess(true);
            StageChanged?.Invoke(l.Index, l.Stage);
            EmitStageDust(l, hit.ImpactPoint, hit.Normal);
        }

        return new DamageResult(true, false, destroyed, applied, l.Health, l.DamageRootId, hit.PartId, CombatSurface.Concrete);
    }

    private static int ComputeStage(int health, int maxHealth)
    {
        if (health <= 0) return 3;
        float frac = health / (float)maxHealth;
        if (frac > 0.75f) return 0;
        if (frac > 0.50f) return 1;
        if (frac > 0.25f) return 2;
        return 3;
    }

    private void QueueVisual(int index)
    {
        if (_queuedVisual.Add(index))
            _visualQueue.Enqueue(index);
    }

    private void ApplyVisualState(LandmarkRecord l)
    {
        if (l.OriginalNode != null && GodotObject.IsInstanceValid(l.OriginalNode))
            l.OriginalNode.Visible = !_hiddenByPresentation && l.Stage == 0;

        if (!string.IsNullOrEmpty(l.CurrentStageBatchKey))
        {
            RemoveFromStageBatch(l);
            l.CurrentStageBatchKey = string.Empty;
            l.StageVisualSlot = -1;
        }

        if (l.Stage > 0)
            AddToStageBatch(l, l.Kind, l.Stage);
    }

    private void ApplyPresentationVisibility(LandmarkRecord l)
    {
        if (l.OriginalNode != null && GodotObject.IsInstanceValid(l.OriginalNode))
            l.OriginalNode.Visible = !_hiddenByPresentation && l.Stage == 0;
    }

    private static string BatchKey(string kind, int stage) => kind + "|" + stage;

    private void AddToStageBatch(LandmarkRecord l, string kind, int stage)
    {
        string key = BatchKey(kind, stage);
        if (!_stageBatches.TryGetValue(key, out StageBatch batch))
        {
            batch = CreateStageBatch(kind, stage);
            _stageBatches[key] = batch;
        }
        int slot = batch.LandmarkIndices.Count;
        batch.LandmarkIndices.Add(l.Index);
        l.StageVisualSlot = slot;
        l.CurrentStageBatchKey = key;
        RebuildStageBatch(batch);
    }

    private void RemoveFromStageBatch(LandmarkRecord l)
    {
        if (string.IsNullOrEmpty(l.CurrentStageBatchKey)) return;
        if (!_stageBatches.TryGetValue(l.CurrentStageBatchKey, out StageBatch batch)) return;
        int slot = l.StageVisualSlot;
        if (slot < 0 || slot >= batch.LandmarkIndices.Count) return;
        int last = batch.LandmarkIndices.Count - 1;
        if (slot != last)
        {
            int moved = batch.LandmarkIndices[last];
            batch.LandmarkIndices[slot] = moved;
            if (moved >= 0 && moved < _landmarks.Count)
                _landmarks[moved].StageVisualSlot = slot;
        }
        batch.LandmarkIndices.RemoveAt(last);
        if (batch.LandmarkIndices.Count == 0)
        {
            batch.MultiMesh.InstanceCount = 0;
            if (batch.Node != null) batch.Node.Visible = false;
        }
        else
        {
            RebuildStageBatch(batch);
        }
    }

    private StageBatch CreateStageBatch(string kind, int stage)
    {
        Aabb bounds = default;
        for (int i = 0; i < _landmarks.Count; i++)
        {
            if (string.Equals(_landmarks[i].Kind, kind, StringComparison.Ordinal))
            {
                bounds = _landmarks[i].SourceBounds;
                break;
            }
        }
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            InstanceCount = 0,
            Mesh = LandmarkStageKit.GetMesh(kind, stage, bounds)
        };
        var node = new MultiMeshInstance3D
        {
            Name = $"LandmarkDamageStage_{SanitizeName(kind)}_S{stage}",
            Multimesh = mm,
            MaterialOverride = CreateBatchMaterial(_batchMaterial ?? _pendingStageMaterial),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = !_hiddenByPresentation
        };
        _batchParent.AddChild(node);
        return new StageBatch { Kind = kind, Stage = stage, Node = node, MultiMesh = mm };
    }

    private void RebuildStageBatch(StageBatch batch)
    {
        if (batch == null) return;
        int count = batch.LandmarkIndices.Count;
        batch.MultiMesh.InstanceCount = count;
        for (int i = 0; i < count; i++)
        {
            int li = batch.LandmarkIndices[i];
            if (li < 0 || li >= _landmarks.Count)
                continue;
            LandmarkRecord l = _landmarks[li];
            Transform3D t = l.OriginalNode != null && GodotObject.IsInstanceValid(l.OriginalNode)
                ? l.OriginalNode.Transform
                : new Transform3D(new Basis(Vector3.Up, l.Yaw), l.WorldPosition);
            batch.MultiMesh.SetInstanceTransform(i, t);
        }
        LandmarkRecord single = count == 1 && batch.LandmarkIndices[0] >= 0 && batch.LandmarkIndices[0] < _landmarks.Count
            ? _landmarks[batch.LandmarkIndices[0]]
            : null;
        ApplyBatchHitMask(batch, single);
        if (batch.Node != null)
            batch.Node.Visible = !_hiddenByPresentation && count > 0;
    }

    private static Material CreateBatchMaterial(Material source)
        => source is ShaderMaterial shaderMat ? (ShaderMaterial)shaderMat.Duplicate() : source;

    private void UpdateCollisionForLandmark(LandmarkRecord l)
    {
        if (_collisionFaces.Length == 0) return;
        int start = l.CollisionVertexStart;
        if (start < 0 || start + CollisionVertexCount > _collisionFaces.Length) return;

        float height;
        if (l.Stage <= 0) height = l.FullHeight;
        else if (l.Stage == 1) height = Mathf.Max(RubbleCollisionHeight, l.FullHeight * 0.70f);
        else if (l.Stage == 2) height = Mathf.Max(RubbleCollisionHeight, l.FullHeight * 0.35f);
        else height = RubbleCollisionHeight;

        BuildBoxWalls(_collisionFaces, start, l.WorldCenter, l.Yaw, l.HalfX, l.HalfZ, height);
    }

    internal static void BuildBoxWalls(Vector3[] faces, int start, Vector3 center, float yaw, float hx, float hz, float height)
    {
        float c = Mathf.Cos(yaw);
        float s = Mathf.Sin(yaw);
        Vector3 P(float x, float z) => new(center.X + c * x + s * z, 0f, center.Z - s * x + c * z);
        Vector3 a = P(-hx, -hz);
        Vector3 b = P(hx, -hz);
        Vector3 cc = P(hx, hz);
        Vector3 d = P(-hx, hz);
        int i = start;
        WriteWall(faces, ref i, a, b, height);
        WriteWall(faces, ref i, b, cc, height);
        WriteWall(faces, ref i, cc, d, height);
        WriteWall(faces, ref i, d, a, height);
    }

    private static void WriteWall(Vector3[] faces, ref int i, Vector3 a, Vector3 b, float height)
    {
        Vector3 up = Vector3.Up * height;
        faces[i++] = a; faces[i++] = b; faces[i++] = b + up;
        faces[i++] = a; faces[i++] = b + up; faces[i++] = a + up;
    }

    private void ApplyCollisionShape()
    {
        if (_collisionShape == null || _collisionFaces.Length == 0)
            return;
        _collisionShape.SetFaces(_collisionFaces);
    }

    public void ResetAll()
    {
        _visualQueue.Clear();
        _queuedVisual.Clear();
        bool any = false;
        for (int i = 0; i < _landmarks.Count; i++)
        {
            LandmarkRecord l = _landmarks[i];
            if (!l.IsDamaged && l.Stage == 0)
                continue;
            l.Health = l.MaxHealth;
            l.Stage = 0;
            l.VisualDirty = false;
            l.HitMaskCount = 0;
            l.HitRadius0 = 0f;
            l.HitRadius1 = 0f;
            l.HitLocal0 = Vector3.Zero;
            l.HitLocal1 = Vector3.Zero;
            l.HitSeed = 0f;
            RestoreVisual(l);
            RestoreCollision(l);
            any = true;
        }
        foreach (StageBatch batch in _stageBatches.Values)
        {
            batch.LandmarkIndices.Clear();
            if (batch.MultiMesh != null) batch.MultiMesh.InstanceCount = 0;
            if (batch.Node != null) batch.Node.Visible = false;
        }
        if (any)
            ApplyCollisionShape();
        _collisionShapeDirty = false;
        SetPhysicsProcess(false);
    }

    private void RestoreVisual(LandmarkRecord l)
    {
        if (l.OriginalNode != null && GodotObject.IsInstanceValid(l.OriginalNode))
        {
            l.OriginalNode.Visible = !_hiddenByPresentation && l.OriginalVisible;
            l.OriginalNode.Transform = l.OriginalTransform;
        }
        l.CurrentStageBatchKey = string.Empty;
        l.StageVisualSlot = -1;
    }

    private void RestoreCollision(LandmarkRecord l)
    {
        int start = l.CollisionVertexStart;
        if (start < 0 || start + CollisionVertexCount > _collisionFaces.Length || start + CollisionVertexCount > _originalCollisionFaces.Length)
            return;
        Array.Copy(_originalCollisionFaces, start, _collisionFaces, start, CollisionVertexCount);
    }

    private void ReleaseBatches()
    {
        foreach (StageBatch batch in _stageBatches.Values)
        {
            if (batch?.Node != null && GodotObject.IsInstanceValid(batch.Node))
                batch.Node.QueueFree();
        }
        _stageBatches.Clear();
    }

    private LandmarkRecord ResolveLandmarkRecordAtPoint(Vector3 worldPoint)
    {
        LandmarkRecord best = null;
        float bestDist = float.MaxValue;
        for (int i = 0; i < _landmarks.Count; i++)
        {
            LandmarkRecord l = _landmarks[i];
            float dist = DistanceToLandmark(l, worldPoint);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = l;
            }
        }
        if (best == null)
            return null;
        // Ignore misses far from a landmark and never steal city building hits.
        if (bestDist > 2.0f)
            return null;
        return best;
    }

    private static float DistanceToLandmark(LandmarkRecord l, Vector3 worldPoint)
    {
        Vector3 local = WorldToLandmarkLocal(l, worldPoint);
        float dx = Mathf.Max(Mathf.Abs(local.X) - l.HalfX, 0f);
        float dz = Mathf.Max(Mathf.Abs(local.Z) - l.HalfZ, 0f);
        float dy = 0f;
        if (worldPoint.Y < 0f) dy = -worldPoint.Y;
        else if (worldPoint.Y > l.FullHeight) dy = worldPoint.Y - l.FullHeight;
        return Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    private static Vector3 ClosestPointOnLandmarkBounds(LandmarkRecord l, Vector3 origin)
    {
        Vector3 local = WorldToLandmarkLocal(l, origin);
        float clampedX = Mathf.Clamp(local.X, -l.HalfX, l.HalfX);
        float clampedZ = Mathf.Clamp(local.Z, -l.HalfZ, l.HalfZ);
        float clampedY = Mathf.Clamp(origin.Y, 0f, Mathf.Max(0.5f, l.Stage >= 3 ? RubbleCollisionHeight : l.FullHeight));
        float c = Mathf.Cos(l.Yaw);
        float s = Mathf.Sin(l.Yaw);
        Vector3 worldCenter = l.WorldCenter;
        return new Vector3(worldCenter.X + c * clampedX + s * clampedZ, clampedY, worldCenter.Z - s * clampedX + c * clampedZ);
    }

    private static Vector3 WorldToLandmarkLocal(LandmarkRecord l, Vector3 worldPoint)
    {
        Vector3 worldCenter = l.WorldCenter;
        float dx = worldPoint.X - worldCenter.X;
        float dz = worldPoint.Z - worldCenter.Z;
        float c = Mathf.Cos(l.Yaw);
        float s = Mathf.Sin(l.Yaw);
        float localX = c * dx - s * dz;
        float localZ = s * dx + c * dz;
        return new Vector3(localX, worldPoint.Y, localZ);
    }

    internal static Vector3 LocalToWorld(Vector3 worldPosition, float yaw, Vector3 localPoint)
    {
        float c = Mathf.Cos(yaw);
        float s = Mathf.Sin(yaw);
        return new Vector3(worldPosition.X + c * localPoint.X + s * localPoint.Z, worldPosition.Y + localPoint.Y, worldPosition.Z - s * localPoint.X + c * localPoint.Z);
    }

    internal static int MaxHealthForKind(string kind) => kind switch
    {
        "canada_place" => 520,
        "harbour_centre" => 560,
        "marine_building" => 420,
        "bc_place" => 600,
        "rogers_arena" => 480,
        "central_library" => 380,
        "art_gallery" => 260,
        "steam_clock" => 180,
        "science_world" => 440,
        _ => 300
    };

    private static string SanitizeName(string value)
    {
        if (string.IsNullOrEmpty(value)) return "Unknown";
        return value.Replace(' ', '_').Replace('/', '_');
    }

    internal static Vector3[] BuildCollisionFaces(IReadOnlyList<LandmarkRecordData> landmarks)
    {
        var faces = new Vector3[landmarks.Count * CollisionVertexCount];
        for (int i = 0; i < landmarks.Count; i++)
        {
            LandmarkRecordData l = landmarks[i];
            BuildBoxWalls(faces, i * CollisionVertexCount, l.WorldCenter, l.Yaw, l.HalfX, l.HalfZ, l.FullHeight);
        }
        return faces;
    }

    internal readonly struct LandmarkRecordData
    {
        public readonly Vector3 WorldCenter;
        public readonly float Yaw;
        public readonly float HalfX;
        public readonly float HalfZ;
        public readonly float FullHeight;
        public LandmarkRecordData(Vector3 worldCenter, float yaw, float halfX, float halfZ, float fullHeight)
        {
            WorldCenter = worldCenter; Yaw = yaw; HalfX = halfX; HalfZ = halfZ; FullHeight = fullHeight;
        }
    }
}

