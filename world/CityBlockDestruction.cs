using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Compact runtime owner for the original Vancouver city-block buildings. Keeps flat per-building
/// damage state, swaps staged MultiMesh instances, and patches the shared city collision shape.
/// No per-building nodes.
/// </summary>
public partial class CityBlockDestruction : Node, IDamageReceiverAtPoint, IBlastTargetCollector
{
    private const int MaxQueuedVisualUpdatesPerTick = 4;
    private const float RubbleCollisionHeight = 0.6f;
    private const float BoundsPadding = 0.35f;
    private const int MaxHitMasks = 2;

    private sealed class BuildingRecord : IDamageReceiver, ICombatStructureReceiver
    {
        public CityBlockDestruction Owner;
        public int Index;
        public int Model;
        public Vector3 Position;
        public float Yaw;
        public float FullHeight;
        public int MaxHealth;
        public int Health;
        public int Stage;
        public int DamageRootId { get; set; }
        public int CollisionVertexStart;
        public int CollisionVertexCount;
        public Aabb Bounds;
        public bool CollisionDirty;
        public bool VisualDirty;

        // Visual binding
        public MultiMesh DetailedMultiMesh;
        public int DetailedInstanceIndex = -1;
        public Transform3D OriginalDetailedTransform;
        public MultiMesh ProxyMultiMesh;
        public int ProxyInstanceIndex = -1;
        public Transform3D OriginalProxyTransform;
        public Color OriginalProxyColor;

        public int StageVisualSlot = -1; // index in global stage instance arrays
        public int CurrentStageBatch = -1; // encoded (model*10 + stage) or -1

        public Vector3 HitLocal0;
        public float HitRadius0;
        public Vector3 HitLocal1;
        public float HitRadius1;
        public int HitMaskCount;
        public float HitSeed;

        public bool IsStructure => true;
        public bool IsDestroyed => Stage >= 3 && Health <= 0;
        public bool IsDamaged => Health < MaxHealth || Stage > 0;

        public DamageResult ApplyDamage(in HitInfo hit)
        {
            if (Owner == null)
                return DamageResult.Ignored(DamageRootId, hit.PartId);
            return Owner.ApplyDamageToBuilding(this, hit);
        }
    }

    private sealed class StageBatch
    {
        public int Model;
        public int Stage;
        public MultiMeshInstance3D Node;
        public MultiMesh MultiMesh;
        public readonly List<int> BuildingIndices = new(); // building index per instance slot
    }

    private readonly List<BuildingRecord> _buildings = new();
    private readonly Dictionary<int, StageBatch> _stageBatches = new(); // key = model*10+stage
    private readonly Queue<int> _visualQueue = new();
    private readonly HashSet<int> _queuedVisual = new();
    private readonly List<BlastTarget> _blastScratch = new();

    /// <summary>Raised once per authoritative stage change (building index, new stage).</summary>
    public event Action<int, int> StageChanged;

    private StaticBody3D _collisionBody;
    private ConcavePolygonShape3D _collisionShape;
    private Vector3[] _collisionFaces = Array.Empty<Vector3>();
    private Vector3[] _originalCollisionFaces = Array.Empty<Vector3>();
    private bool _collisionShapeDirty;
    private Node _batchParent;

    public int BuildingCount => _buildings.Count;
    public int DamagedCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _buildings.Count; i++)
                if (_buildings[i].IsDamaged) count++;
            return count;
        }
    }
    public int DestroyedCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _buildings.Count; i++)
                if (_buildings[i].Stage >= 3) count++;
            return count;
        }
    }
    public int PendingVisualCount => _visualQueue.Count;

    // HP table (T3 core, ~180-600 by model). Stages at 75/50/25%.
    private static readonly int[] MaxHealthByModel = { 220, 260, 220, 260, 340, 340, 380, 420, 460, 460, 420, 560 };
    private static readonly float[] StageThresholds = { 0.75f, 0.50f, 0.25f };

    public override void _Ready()
    {
        DamageService.RegisterPointResolver(this);
    }

    public override void _ExitTree()
    {
        DamageService.UnregisterPointResolver(this);
        ReleaseBatches();
    }

    public override void _PhysicsProcess(double delta)
    {
        using var perf = PerfProbe.Measure(PerfHotspot.DestructionTick);
        int processed = 0;
        while (processed < MaxQueuedVisualUpdatesPerTick && _visualQueue.Count > 0)
        {
            int index = _visualQueue.Dequeue();
            _queuedVisual.Remove(index);
            if (index < 0 || index >= _buildings.Count)
                continue;
            BuildingRecord b = _buildings[index];
            if (!b.VisualDirty)
                continue;
            ApplyVisualState(b);
            b.VisualDirty = false;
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

    internal void Configure(StaticBody3D collisionBody, ConcavePolygonShape3D collisionShape, Vector3[] faces,
        IReadOnlyList<VancouverMap.BuildingCollisionInfo> collisionInfos, IReadOnlyList<VancouverMap.Building> buildings,
        Node batchParent = null)
    {
        _collisionBody = collisionBody;
        _collisionShape = collisionShape;
        _collisionFaces = faces ?? Array.Empty<Vector3>();
        _originalCollisionFaces = (Vector3[])_collisionFaces.Clone();
        _batchParent = batchParent ?? this;
        _buildings.Clear();
        _visualQueue.Clear();
        _queuedVisual.Clear();
        ReleaseBatches();

        int count = buildings?.Count ?? 0;
        for (int i = 0; i < count; i++)
        {
            VancouverMap.Building src = buildings[i];
            VancouverMap.BuildingCollisionInfo info = i < collisionInfos.Count ? collisionInfos[i] : default;
            int model = Mathf.Clamp(src.Model, 0, CityBlockKit.VariantCount - 1);
            int maxHealth = MaxHealthByModel[model];
            var rec = new BuildingRecord
            {
                Owner = this,
                Index = i,
                Model = model,
                Position = new Vector3(src.Position.X, 0f, src.Position.Y),
                Yaw = src.Yaw,
                FullHeight = info.FullHeight > 0f ? info.FullHeight : VancouverMap.BuildingHeights[model],
                MaxHealth = maxHealth,
                Health = maxHealth,
                Stage = 0,
                CollisionVertexStart = info.FaceVertexStart,
                CollisionVertexCount = info.FaceVertexCount > 0 ? info.FaceVertexCount : VancouverMap.BuildingCollisionVertexCount,
                Bounds = ComputeBounds(src, model)
            };
            _buildings.Add(rec);
        }
    }

    public void RegisterDetailedGroup(int model, MultiMeshInstance3D node, IReadOnlyList<int> buildingIndices)
    {
        RegisterDetailedGroup(node?.Multimesh, buildingIndices);
    }

    public void RegisterDetailedGroup(MultiMesh mm, IReadOnlyList<int> buildingIndices)
    {
        if (mm == null || buildingIndices == null)
            return;
        int limit = Mathf.Min(buildingIndices.Count, mm.InstanceCount);
        for (int i = 0; i < limit; i++)
        {
            int bi = buildingIndices[i];
            if (bi < 0 || bi >= _buildings.Count) continue;
            BuildingRecord b = _buildings[bi];
            b.DetailedMultiMesh = mm;
            b.DetailedInstanceIndex = i;
            b.OriginalDetailedTransform = mm.GetInstanceTransform(i);
        }
    }

    public void RegisterProxyGroup(MultiMeshInstance3D node, IReadOnlyList<int> buildingIndices)
    {
        RegisterProxyGroup(node?.Multimesh, buildingIndices);
    }

    public void RegisterProxyGroup(MultiMesh mm, IReadOnlyList<int> buildingIndices)
    {
        if (mm == null || buildingIndices == null)
            return;
        int limit = Mathf.Min(buildingIndices.Count, mm.InstanceCount);
        for (int i = 0; i < limit; i++)
        {
            int bi = buildingIndices[i];
            if (bi < 0 || bi >= _buildings.Count) continue;
            BuildingRecord b = _buildings[bi];
            b.ProxyMultiMesh = mm;
            b.ProxyInstanceIndex = i;
            b.OriginalProxyTransform = mm.GetInstanceTransform(i);
            b.OriginalProxyColor = mm.GetInstanceColor(i);
        }
    }

    public void AssignDamageRootIds(Func<int> nextId)
    {
        if (nextId == null) return;
        for (int i = 0; i < _buildings.Count; i++)
        {
            if (_buildings[i].DamageRootId <= 0)
                _buildings[i].DamageRootId = nextId();
        }
    }

    public void AssignDamageRootIds(int startId)
    {
        int id = startId;
        for (int i = 0; i < _buildings.Count; i++)
            _buildings[i].DamageRootId = id++;
    }

    public int NextDamageRootIdAfterAssigned()
    {
        int max = 0;
        for (int i = 0; i < _buildings.Count; i++)
            if (_buildings[i].DamageRootId > max) max = _buildings[i].DamageRootId;
        return max + 1;
    }

    public IDamageReceiver ResolveReceiverAtPoint(Node collider, Vector3 worldPoint)
    {
        if (_collisionBody == null || collider == null)
            return null;
        if (collider != _collisionBody)
            return null;
        return ResolveBuildingRecordAtPoint(worldPoint);
    }

    public int CollectBlastTargets(Node collider, Vector3 origin, float radius, List<BlastTarget> results, int maxResults)
    {
        if (_collisionBody == null || results == null)
            return 0;
        if (collider != _collisionBody)
            return 0;

        int before = results.Count;
        float maxDistSq = radius * radius + 0.25f;
        for (int i = 0; i < _buildings.Count && results.Count < maxResults; i++)
        {
            BuildingRecord b = _buildings[i];
            if (b.Health <= 0)
                continue;
            Vector3 closest = ClosestPointOnBuildingBounds(b, origin);
            float distSq = closest.DistanceSquaredTo(origin);
            if (distSq > maxDistSq)
                continue;
            results.Add(new BlastTarget { Receiver = b, Point = closest });
        }
        int added = results.Count - before;
        // Short insertion sort avoids allocating a capturing comparer/delegate per blast.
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
        return added;
    }

    private BuildingRecord ResolveBuildingRecordAtPoint(Vector3 worldPoint)
    {
        BuildingRecord best = null;
        float bestDist = float.MaxValue;
        for (int i = 0; i < _buildings.Count; i++)
        {
            BuildingRecord b = _buildings[i];
            float dist = DistanceToBuilding(b, worldPoint);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = b;
            }
        }
        if (best == null)
            return null;
        if (bestDist > 1.5f && !IsPointNearBuilding(best, worldPoint, 2.5f))
            return null;
        return best;
    }

    public int ResolveBuildingIndexAtPoint(Vector3 worldPoint)
    {
        BuildingRecord rec = ResolveBuildingRecordAtPoint(worldPoint);
        return rec?.Index ?? -1;
    }

    public IDamageReceiver ResolveDamageReceiverAtPoint(Vector3 worldPoint) => ResolveBuildingRecordAtPoint(worldPoint);

    public int GetStageForIndex(int index)
    {
        if (index < 0 || index >= _buildings.Count) return -1;
        return _buildings[index].Stage;
    }

    public int GetHealthForIndex(int index)
    {
        if (index < 0 || index >= _buildings.Count) return -1;
        return _buildings[index].Health;
    }

    public int GetMaxHealthForIndex(int index)
    {
        if (index < 0 || index >= _buildings.Count) return -1;
        return _buildings[index].MaxHealth;
    }

    public int GetHealthBucketForIndex(int index)
    {
        if (index < 0 || index >= _buildings.Count) return 0;
        BuildingRecord b = _buildings[index];
        if (b.MaxHealth <= 0) return 0;
        return Mathf.Clamp(Mathf.RoundToInt(b.Health * 255.0f / b.MaxHealth), 0, 255);
    }

    /// <summary>
    /// Applies an authority-confirmed stage/health bucket to this peer without running
    /// damage, material multipliers or dedupe. Used by NetworkCombatBridge clients.
    /// Returns true when authoritative state changed.
    /// </summary>
    public bool ApplyReplicaStage(int index, int stage, int healthBucket)
    {
        if (index < 0 || index >= _buildings.Count) return false;
        BuildingRecord b = _buildings[index];
        int clampedStage = Mathf.Clamp(stage, 0, 3);
        int bucket = Mathf.Clamp(healthBucket, 0, 255);
        int health = Mathf.Clamp(Mathf.RoundToInt(b.MaxHealth * bucket / 255.0f), 0, b.MaxHealth);
        if (clampedStage >= 3 && health <= 0) health = 1; // rubble keeps a nonzero visual threshold
        if (b.Stage == clampedStage && b.Health == health) return false;
        bool stageChanged = b.Stage != clampedStage;
        b.Stage = clampedStage;
        b.Health = health;
        if (stageChanged)
        {
            b.VisualDirty = true;
            QueueVisual(b.Index);
            UpdateCollisionForBuilding(b);
            _collisionShapeDirty = true;
            SetPhysicsProcess(true);
            EmitStageDust(b, b.Position + Vector3.Up * Mathf.Max(1.0f, b.FullHeight * 0.35f), Vector3.Up);
        }
        return true;
    }

    public int GetDamageRootIdForIndex(int index)
    {
        if (index < 0 || index >= _buildings.Count) return -1;
        return _buildings[index].DamageRootId;
    }

    public DamageResult ApplyDamageToIndexForTest(int index, int damage, DamageType type = DamageType.Ballistic, int shotId = 1)
    {
        if (index < 0 || index >= _buildings.Count)
            return DamageResult.Ignored();
        var hit = new HitInfo
        {
            Damage = damage,
            Type = type,
            DamageRootId = _buildings[index].DamageRootId,
            ImpactPoint = _buildings[index].Position + Vector3.Up * 2f,
            Normal = Vector3.Back,
            Direction = Vector3.Forward,
            ShotId = shotId,
            SelfDamageScale = 1f,
            WeaponId = "test"
        };
        return _buildings[index].ApplyDamage(hit);
    }

    /// <summary>Godot-callable int wrapper for smoke scripts (enum/default args are not exported).</summary>
    public int DamageForTest(int index, int damage, int damageType, int shotId)
        => ApplyDamageToIndexForTest(index, damage, (DamageType)Mathf.Clamp(damageType, 0, (int)DamageType.Fall), shotId).AppliedDamage;

    public Vector3 GetBuildingPosition(int index)
    {
        if (index < 0 || index >= _buildings.Count) return Vector3.Zero;
        return _buildings[index].Position;
    }

    public float GetBuildingYaw(int index) => index >= 0 && index < _buildings.Count ? _buildings[index].Yaw : 0.0f;

    public float GetBuildingHeight(int index) => index >= 0 && index < _buildings.Count ? _buildings[index].FullHeight : 0.0f;

    /// <summary>
    /// Prewarms up to <paramref name="budget"/> damage-stage city block meshes (stages 1-3,
    /// all variants) into the shared static cache. Returns meshes built this call.
    /// Recommended parent call site: after city destruction is configured/registered during
    /// track setup, call repeatedly across setup frames/ticks (budget 1-4) until
    /// <see cref="IsStageMeshCacheWarmed"/> is true. Do not call from damage resolution.
    /// </summary>
    public int PrewarmStageMeshes(int budget = 1) => CityBlockStageKit.PrewarmStep(budget);

    /// <summary>True when all damage-stage city meshes (stages 1-3, all variants) are cached.</summary>
    public bool IsStageMeshCacheWarmed() => CityBlockStageKit.IsWarmed();

    /// <summary>Number of cached damage-stage city meshes (stages 1-3, all variants).</summary>
    public int WarmedDamageStageMeshCount() => CityBlockStageKit.WarmedDamageStageCount;

    /// <summary>Total damage-stage city meshes targeted by prewarm (stages 1-3, all variants).</summary>
    public int DamageStageMeshTargetCount() => CityBlockStageKit.DamageStageMeshCount;

    /// <summary>Total cached city stage meshes including stage 0 entries built on demand.</summary>
    public int CachedStageMeshCount() => CityBlockStageKit.CachedMeshCount;

    public int FindNearestBuildingIndex(Vector3 point)
    {
        int best = -1;
        float bestSq = float.MaxValue;
        for (int i = 0; i < _buildings.Count; i++)
        {
            BuildingRecord b = _buildings[i];
            float dx = b.Position.X - point.X;
            float dz = b.Position.Z - point.Z;
            float sq = dx * dx + dz * dz;
            if (sq < bestSq)
            {
                bestSq = sq;
                best = i;
            }
        }
        return best;
    }

    public bool IsRegisteredCollisionBody(Node node) => node != null && node == _collisionBody;

    private DebrisPool _debrisPool;
    public void SetDebrisPool(DebrisPool pool) => _debrisPool = pool;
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

    private void EmitStageDust(BuildingRecord b, Vector3 worldPoint, Vector3 normal)
    {
        DebrisPool pool = ResolveDebrisPool();
        if (pool == null) return;
        Vector3 n = normal.LengthSquared() > 0.0001f ? normal.Normalized() : Vector3.Up;
        float radius = b.HitRadius0 > 0.1f ? b.HitRadius0 : 2.0f;
        pool.EmitDestructionDust(worldPoint, n, radius, b.Stage);
    }

    private DamageResult ApplyDamageToBuilding(BuildingRecord b, in HitInfo hit)
    {
        if (b.Health <= 0)
            return DamageResult.Ignored(b.DamageRootId, hit.PartId, CombatSurface.Concrete);

        // Structure material: concrete with rebar (steel secondary) per brief.
        float mult = DestructibleProfile.MaterialMultiplier(CombatSurface.Concrete, hit.Type);
        float steel = DestructibleProfile.MaterialMultiplier(CombatSurface.Steel, hit.Type);
        if (steel > mult) mult = steel;
        // Shock/EMP: no health damage but still report blocked.
        if (hit.Type == DamageType.Shock || mult <= 0f || hit.Damage <= 0)
            return DamageResult.Rejected(b.DamageRootId, hit.PartId, CombatSurface.Concrete);

        // Self-damage scaling is for a shooter catching its own blast. DamageService
        // already applies it when root == source; a city building must never discount
        // an incoming rocket by the shooter's 0.35 self-damage factor.
        bool selfHit = hit.SourceActorId > 0 && hit.SourceActorId == b.DamageRootId;
        float scale = selfHit && hit.SelfDamageScale > 0f ? Mathf.Clamp(hit.SelfDamageScale, 0f, 2f) : 1f;
        int applied = Mathf.Max(1, Mathf.RoundToInt(hit.Damage * mult * scale));
        b.Health = Mathf.Max(0, b.Health - applied);
        RecordHitMask(b, hit.ImpactPoint, hit.Type, applied);
        int newStage = ComputeStage(b.Health, b.MaxHealth);
        bool stageChanged = newStage != b.Stage;
        bool destroyed = b.Health <= 0;
        if (destroyed)
            newStage = 3;
        b.Stage = newStage;

        // Update wound mask on current stage batch even when stage doesn't change.
        if (!stageChanged && b.CurrentStageBatch >= 0)
            RefreshStageBatchInstance(b);

        if (stageChanged)
        {
            b.VisualDirty = true;
            QueueVisual(b.Index);
            UpdateCollisionForBuilding(b);
            _collisionShapeDirty = true;
            SetPhysicsProcess(true);
            StageChanged?.Invoke(b.Index, b.Stage);
            EmitStageDust(b, hit.ImpactPoint, hit.Normal);
        }

        return new DamageResult(true, false, destroyed, applied, b.Health, b.DamageRootId, hit.PartId, CombatSurface.Concrete);
    }

    private void RecordHitMask(BuildingRecord b, Vector3 worldPoint, DamageType type, int appliedDamage)
    {
        Vector3 local = WorldToBuildingLocal(b, worldPoint);
        local = new Vector3(
            Mathf.Clamp(local.X, -VancouverMap.BuildingCollisionHalfX - 0.5f, VancouverMap.BuildingCollisionHalfX + 0.5f),
            Mathf.Clamp(local.Y, 0f, b.FullHeight),
            Mathf.Clamp(local.Z, -VancouverMap.BuildingCollisionHalfZ - 0.5f, VancouverMap.BuildingCollisionHalfZ + 0.5f));
        float radius = type == DamageType.Explosive ? 3.0f : (type == DamageType.Pellet ? 1.0f : 1.8f);
        radius += Mathf.Clamp(appliedDamage / 160f, 0f, 1.0f);
        if (b.HitMaskCount <= 0 || radius >= b.HitRadius0 * 0.85f)
        {
            b.HitLocal1 = b.HitLocal0; b.HitRadius1 = b.HitRadius0;
            b.HitLocal0 = local; b.HitRadius0 = radius;
        }
        else
        {
            b.HitLocal1 = local; b.HitRadius1 = radius;
        }
        b.HitMaskCount = Mathf.Clamp(b.HitMaskCount + 1, 1, MaxHitMasks);
        if (b.HitSeed == 0f) b.HitSeed = (b.Index * 1.37f) % 19.0f + 1.0f;
    }

    private static void ApplyBatchHitMask(StageBatch batch, BuildingRecord single)
    {
        if (batch?.Node == null || batch.Node.MaterialOverride is not ShaderMaterial material)
            return;
        bool active = single != null && batch.BuildingIndices.Count == 1 && single.HitRadius0 > 0.001f;
        material.SetShaderParameter("hit_local_0", active
            ? new Vector4(single.HitLocal0.X, single.HitLocal0.Y, single.HitLocal0.Z, single.HitRadius0)
            : Vector4.Zero);
        material.SetShaderParameter("hit_local_1", active && single.HitRadius1 > 0.001f
            ? new Vector4(single.HitLocal1.X, single.HitLocal1.Y, single.HitLocal1.Z, single.HitRadius1)
            : Vector4.Zero);
        material.SetShaderParameter("damage_seed", active ? single.HitSeed : 0f);
    }

    private void RefreshStageBatchInstance(BuildingRecord b)
    {
        if (b.CurrentStageBatch < 0 || b.StageVisualSlot < 0) return;
        if (!_stageBatches.TryGetValue(b.CurrentStageBatch, out StageBatch batch) || batch?.MultiMesh == null) return;
        if (b.StageVisualSlot >= batch.MultiMesh.InstanceCount) return;
        ApplyBatchHitMask(batch, b);
    }

    private static int ComputeStage(int health, int maxHealth)
    {
        if (health <= 0) return 3;
        float frac = health / (float)maxHealth;
        int stage = 0;
        for (int i = 0; i < StageThresholds.Length; i++)
        {
            if (frac > StageThresholds[i]) break;
            stage = i + 1;
        }
        return Mathf.Clamp(stage, 0, 3);
    }

    private void QueueVisual(int buildingIndex)
    {
        if (_queuedVisual.Add(buildingIndex))
            _visualQueue.Enqueue(buildingIndex);
    }

    private void ApplyVisualState(BuildingRecord b)
    {
        // Hide/show detailed instance.
        if (b.DetailedMultiMesh != null && b.DetailedInstanceIndex >= 0 && b.DetailedInstanceIndex < b.DetailedMultiMesh.InstanceCount)
        {
            if (b.Stage == 0)
                b.DetailedMultiMesh.SetInstanceTransform(b.DetailedInstanceIndex, b.OriginalDetailedTransform);
            else
                b.DetailedMultiMesh.SetInstanceTransform(b.DetailedInstanceIndex, new Transform3D(Basis.Identity.Scaled(Vector3.Zero), new Vector3(0f, -10000f, 0f)));
        }

        // Hide/show proxy.
        if (b.ProxyMultiMesh != null && b.ProxyInstanceIndex >= 0 && b.ProxyInstanceIndex < b.ProxyMultiMesh.InstanceCount)
        {
            if (b.Stage == 0)
            {
                b.ProxyMultiMesh.SetInstanceTransform(b.ProxyInstanceIndex, b.OriginalProxyTransform);
                b.ProxyMultiMesh.SetInstanceColor(b.ProxyInstanceIndex, b.OriginalProxyColor);
            }
            else
            {
                // Broken proxy becomes low dark rubble silhouette (or hidden when fully gone).
                if (b.Stage >= 3)
                {
                    b.ProxyMultiMesh.SetInstanceTransform(b.ProxyInstanceIndex, new Transform3D(Basis.Identity.Scaled(Vector3.Zero), new Vector3(0f, -10000f, 0f)));
                }
                else
                {
                    float h = b.Stage == 1 ? b.FullHeight * 0.55f : b.FullHeight * 0.30f;
                    Basis basis = new Basis(Vector3.Up, b.Yaw) * Basis.FromScale(new Vector3(10.0f, h, 9.2f));
                    b.ProxyMultiMesh.SetInstanceTransform(b.ProxyInstanceIndex, new Transform3D(basis, b.Position + Vector3.Up * (h * 0.5f)));
                    b.ProxyMultiMesh.SetInstanceColor(b.ProxyInstanceIndex, new Color(0.24f, 0.22f, 0.22f));
                }
            }
        }

        // Remove from old stage batch.
        if (b.CurrentStageBatch >= 0)
        {
            RemoveFromStageBatch(b);
            b.CurrentStageBatch = -1;
            b.StageVisualSlot = -1;
        }

        // Add to new stage batch (stages 1-3).
        if (b.Stage > 0)
        {
            AddToStageBatch(b, b.Model, b.Stage);
        }
    }

    private void AddToStageBatch(BuildingRecord b, int model, int stage)
    {
        int key = model * 10 + stage;
        if (!_stageBatches.TryGetValue(key, out StageBatch batch))
        {
            batch = CreateStageBatch(model, stage);
            _stageBatches[key] = batch;
        }
        int slot = batch.BuildingIndices.Count;
        batch.BuildingIndices.Add(b.Index);
        b.StageVisualSlot = slot;
        b.CurrentStageBatch = key;
        RebuildStageBatch(batch);
    }

    private void RemoveFromStageBatch(BuildingRecord b)
    {
        if (b.CurrentStageBatch < 0) return;
        if (!_stageBatches.TryGetValue(b.CurrentStageBatch, out StageBatch batch)) return;
        int slot = b.StageVisualSlot;
        if (slot < 0 || slot >= batch.BuildingIndices.Count) return;
        int last = batch.BuildingIndices.Count - 1;
        if (slot != last)
        {
            int movedBuildingIndex = batch.BuildingIndices[last];
            batch.BuildingIndices[slot] = movedBuildingIndex;
            if (movedBuildingIndex >= 0 && movedBuildingIndex < _buildings.Count)
                _buildings[movedBuildingIndex].StageVisualSlot = slot;
        }
        batch.BuildingIndices.RemoveAt(last);
        if (batch.BuildingIndices.Count == 0)
        {
            batch.MultiMesh.InstanceCount = 0;
            batch.Node.Visible = false;
        }
        else
        {
            RebuildStageBatch(batch);
        }
    }

    private StageBatch CreateStageBatch(int model, int stage)
    {
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            InstanceCount = 0,
            Mesh = CityBlockStageKit.GetMesh(model, stage)
        };
        var node = new MultiMeshInstance3D
        {
            Name = $"CityDamageStage_{model:00}_S{stage}",
            Multimesh = mm,
            MaterialOverride = CreateBatchMaterial(_pendingStageMaterial),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        _batchParent.AddChild(node);
        return new StageBatch { Model = model, Stage = stage, Node = node, MultiMesh = mm };
    }

    private void RebuildStageBatch(StageBatch batch)
    {
        if (batch == null) return;
        int count = batch.BuildingIndices.Count;
        batch.MultiMesh.InstanceCount = count;
        for (int i = 0; i < count; i++)
        {
            int bi = batch.BuildingIndices[i];
            if (bi < 0 || bi >= _buildings.Count)
                continue;
            BuildingRecord b = _buildings[bi];
            batch.MultiMesh.SetInstanceTransform(i, b.OriginalDetailedTransform);
        }
        BuildingRecord single = count == 1 && batch.BuildingIndices[0] >= 0 && batch.BuildingIndices[0] < _buildings.Count
            ? _buildings[batch.BuildingIndices[0]]
            : null;
        ApplyBatchHitMask(batch, single);
        batch.Node.Visible = count > 0;
    }

    private static Material CreateBatchMaterial(Material source)
        => source is ShaderMaterial shaderMat ? (ShaderMaterial)shaderMat.Duplicate() : source;

    public void SetStageBatchMaterial(Material material)
    {
        foreach (StageBatch batch in _stageBatches.Values)
        {
            if (batch?.Node != null)
                batch.Node.MaterialOverride = CreateBatchMaterial(material);
        }
        _pendingStageMaterial = material;
    }

    private Material _pendingStageMaterial;

    private void EnsureStageBatchMaterial(StageBatch batch)
    {
        if (batch?.Node != null && _pendingStageMaterial != null)
            batch.Node.MaterialOverride = CreateBatchMaterial(_pendingStageMaterial);
    }

    private void UpdateCollisionForBuilding(BuildingRecord b)
    {
        if (_collisionFaces.Length == 0 || b.CollisionVertexStart < 0) return;
        int start = b.CollisionVertexStart;
        int count = Mathf.Min(b.CollisionVertexCount, VancouverMap.BuildingCollisionVertexCount);
        if (start + count > _collisionFaces.Length) return;

        float height;
        if (b.Stage <= 0) height = b.FullHeight;
        else if (b.Stage == 1) height = Mathf.Max(RubbleCollisionHeight, b.FullHeight * 0.70f);
        else if (b.Stage == 2) height = Mathf.Max(RubbleCollisionHeight, b.FullHeight * 0.35f);
        else height = RubbleCollisionHeight;

        // Rebuild the 4 wall quads for this building at the new height.
        BuildBoxWalls(_collisionFaces, start, b.Position, b.Yaw, VancouverMap.BuildingCollisionHalfX, VancouverMap.BuildingCollisionHalfZ, height);
        b.CollisionDirty = false;
    }

    private static void BuildBoxWalls(Vector3[] faces, int start, Vector3 pos, float yaw, float hx, float hz, float height)
    {
        float c = Mathf.Cos(yaw), s = Mathf.Sin(yaw);
        Vector3 P(float x, float z) => new(pos.X + c * x + s * z, 0f, pos.Z - s * x + c * z);
        Vector3 a = P(-hx, -hz);
        Vector3 bb = P(hx, -hz);
        Vector3 cc = P(hx, hz);
        Vector3 d = P(-hx, hz);
        int i = start;
        WriteWall(faces, ref i, a, bb, height);
        WriteWall(faces, ref i, bb, cc, height);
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
        for (int i = 0; i < _buildings.Count; i++)
        {
            BuildingRecord b = _buildings[i];
            if (!b.IsDamaged && b.Stage == 0)
                continue;
            b.Health = b.MaxHealth;
            b.Stage = 0;
            b.VisualDirty = false;
            b.HitMaskCount = 0;
            b.HitRadius0 = 0f;
            b.HitRadius1 = 0f;
            b.HitLocal0 = Vector3.Zero;
            b.HitLocal1 = Vector3.Zero;
            b.HitSeed = 0f;
            RestoreVisual(b);
            RestoreCollision(b);
            any = true;
        }
        // Clear stage batches.
        foreach (StageBatch batch in _stageBatches.Values)
        {
            batch.BuildingIndices.Clear();
            if (batch.MultiMesh != null) batch.MultiMesh.InstanceCount = 0;
            if (batch.Node != null) batch.Node.Visible = false;
        }
        if (any)
            ApplyCollisionShape();
        _collisionShapeDirty = false;
        SetPhysicsProcess(false);
    }

    private void RestoreVisual(BuildingRecord b)
    {
        if (b.DetailedMultiMesh != null && b.DetailedInstanceIndex >= 0 && b.DetailedInstanceIndex < b.DetailedMultiMesh.InstanceCount)
            b.DetailedMultiMesh.SetInstanceTransform(b.DetailedInstanceIndex, b.OriginalDetailedTransform);
        if (b.ProxyMultiMesh != null && b.ProxyInstanceIndex >= 0 && b.ProxyInstanceIndex < b.ProxyMultiMesh.InstanceCount)
        {
            b.ProxyMultiMesh.SetInstanceTransform(b.ProxyInstanceIndex, b.OriginalProxyTransform);
            b.ProxyMultiMesh.SetInstanceColor(b.ProxyInstanceIndex, b.OriginalProxyColor);
        }
        b.CurrentStageBatch = -1;
        b.StageVisualSlot = -1;
    }

    private void RestoreCollision(BuildingRecord b)
    {
        int start = b.CollisionVertexStart;
        int count = Mathf.Min(b.CollisionVertexCount, VancouverMap.BuildingCollisionVertexCount);
        if (start < 0 || start + count > _collisionFaces.Length || start + count > _originalCollisionFaces.Length)
            return;
        Array.Copy(_originalCollisionFaces, start, _collisionFaces, start, count);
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

    private static Aabb ComputeBounds(VancouverMap.Building b, int model)
    {
        float h = VancouverMap.BuildingHeights[Mathf.Clamp(model, 0, VancouverMap.BuildingHeights.Length - 1)];
        // Conservative AABB around rotated box.
        float hx = VancouverMap.BuildingCollisionHalfX;
        float hz = VancouverMap.BuildingCollisionHalfZ;
        float c = Mathf.Abs(Mathf.Cos(b.Yaw));
        float s = Mathf.Abs(Mathf.Sin(b.Yaw));
        float ex = c * hx + s * hz + BoundsPadding;
        float ez = s * hx + c * hz + BoundsPadding;
        Vector3 pos = new Vector3(b.Position.X, 0f, b.Position.Y);
        return new Aabb(pos + new Vector3(-ex, 0f, -ez), new Vector3(ex * 2f, h + BoundsPadding, ez * 2f));
    }

    private static float DistanceToBuilding(BuildingRecord b, Vector3 worldPoint)
    {
        Vector3 local = WorldToBuildingLocal(b, worldPoint);
        float dx = Mathf.Max(Mathf.Abs(local.X) - VancouverMap.BuildingCollisionHalfX, 0f);
        float dz = Mathf.Max(Mathf.Abs(local.Z) - VancouverMap.BuildingCollisionHalfZ, 0f);
        float dy = 0f;
        if (worldPoint.Y < 0f) dy = -worldPoint.Y;
        else if (worldPoint.Y > b.FullHeight) dy = worldPoint.Y - b.FullHeight;
        return Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    private static bool IsPointNearBuilding(BuildingRecord b, Vector3 worldPoint, float tolerance)
    {
        Vector3 local = WorldToBuildingLocal(b, worldPoint);
        return Mathf.Abs(local.X) <= VancouverMap.BuildingCollisionHalfX + tolerance
            && Mathf.Abs(local.Z) <= VancouverMap.BuildingCollisionHalfZ + tolerance
            && worldPoint.Y >= -1f && worldPoint.Y <= b.FullHeight + tolerance;
    }

    private static Vector3 ClosestPointOnBuildingBounds(BuildingRecord b, Vector3 origin)
    {
        Vector3 local = WorldToBuildingLocal(b, origin);
        float hx = VancouverMap.BuildingCollisionHalfX;
        float hz = VancouverMap.BuildingCollisionHalfZ;
        float clampedX = Mathf.Clamp(local.X, -hx, hx);
        float clampedZ = Mathf.Clamp(local.Z, -hz, hz);
        float clampedY = Mathf.Clamp(origin.Y, 0f, Mathf.Max(0.5f, b.Stage >= 3 ? RubbleCollisionHeight : b.FullHeight));
        // Convert local back to world.
        float c = Mathf.Cos(b.Yaw);
        float s = Mathf.Sin(b.Yaw);
        return new Vector3(b.Position.X + c * clampedX + s * clampedZ, clampedY, b.Position.Z - s * clampedX + c * clampedZ);
    }

    private static Vector3 WorldToBuildingLocal(BuildingRecord b, Vector3 worldPoint)
    {
        float dx = worldPoint.X - b.Position.X;
        float dz = worldPoint.Z - b.Position.Z;
        float c = Mathf.Cos(b.Yaw);
        float s = Mathf.Sin(b.Yaw);
        // Inverse of P(x,z)=pos + (c*x+s*z, -s*x+c*z)
        float localX = c * dx - s * dz;
        float localZ = s * dx + c * dz;
        return new Vector3(localX, worldPoint.Y, localZ);
    }

    public void DebugForceProcessVisualQueue(int max = MaxQueuedVisualUpdatesPerTick)
    {
        int processed = 0;
        while (processed < max && _visualQueue.Count > 0)
        {
            int index = _visualQueue.Dequeue();
            _queuedVisual.Remove(index);
            if (index < 0 || index >= _buildings.Count) continue;
            BuildingRecord b = _buildings[index];
            if (!b.VisualDirty) continue;
            ApplyVisualState(b);
            b.VisualDirty = false;
            processed++;
        }
        if (_collisionShapeDirty)
        {
            ApplyCollisionShape();
            _collisionShapeDirty = false;
        }
    }
    public bool DebugHasDetailedBinding(int index)
    {
        if (index < 0 || index >= _buildings.Count) return false;
        return _buildings[index].DetailedMultiMesh != null;
    }

    public bool DebugHasProxyBinding(int index)
    {
        if (index < 0 || index >= _buildings.Count) return false;
        return _buildings[index].ProxyMultiMesh != null;
    }

    public int DebugDetailedInstanceIndex(int index)
    {
        if (index < 0 || index >= _buildings.Count) return -99;
        return _buildings[index].DetailedInstanceIndex;
    }
}
