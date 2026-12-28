using Godot;
using System.Collections.Generic;

/// <summary>
/// Optional marker for large/structure receivers so blast application can cap structure hits.
/// </summary>
public interface ICombatStructureReceiver : IDamageReceiver
{
    bool IsStructure { get; }
}

/// <summary>
/// Reusable blast resolver. Uses one sphere query per radius bucket and one ray query for cover.
/// </summary>
public partial class BlastResolver : Node
{
    public const int MaxCandidates = 32;
    public const int MaxAppliedRoots = 8;
    public const int MaxStructureHits = 8;
    private const int MaxRadiusBuckets = 4;

    public struct BlastResult
    {
        public int CandidatesConsidered;
        public int RootsApplied;
        public int StructureRootsApplied;
        public int TotalDamageApplied;
    }

    private readonly PhysicsShapeQueryParameters3D _shapeQuery = new();
    private readonly PhysicsRayQueryParameters3D _losQuery = new();
    private readonly Godot.Collections.Array<Rid> _excludeRids = new();
    private readonly SphereShape3D[] _bucketShapes = new SphereShape3D[MaxRadiusBuckets];
    private readonly float[] _bucketRadii = new float[MaxRadiusBuckets];
    private int _bucketCount;

    [Export] public NodePath DamageServicePath { get; set; } = default;

    public DamageService DamageService { get; set; }

    public override void _Ready()
    {
        Initialize();
        if (DamageService == null && DamageServicePath != default && !DamageServicePath.IsEmpty)
            DamageService = GetNodeOrNull<DamageService>(DamageServicePath);
    }

    public void Initialize()
    {
        _shapeQuery.CollideWithBodies = true;
        _shapeQuery.CollideWithAreas = false;
        _shapeQuery.CollisionMask = 1;
        _losQuery.CollideWithBodies = true;
        _losQuery.CollideWithAreas = false;
        _losQuery.CollisionMask = 1;
    }

    public override void _ExitTree()
    {
        _shapeQuery.Dispose();
        _losQuery.Dispose();
        for (int i = 0; i < _bucketCount; i++)
        {
            _bucketShapes[i]?.Dispose();
            _bucketShapes[i] = null;
            _bucketRadii[i] = 0.0f;
        }
        _bucketCount = 0;
    }

    /// <summary>
    /// Brief-compatible signature. Uses <see cref="DamageService"/> property.
    /// </summary>
    public int Explode(World3D world, Vector3 origin, ResolvedWeaponStats stats, FireRequest context, int armingShotAgeTicks = 999)
    {
        return Explode(world, origin, stats, context, DamageService, armingShotAgeTicks, -1).RootsApplied;
    }

    public BlastResult Explode(World3D world, Vector3 origin, ResolvedWeaponStats stats, FireRequest context, DamageService damageService, int armingShotAgeTicks = 999, int excludeRootId = -1)
    {
        using var perf = PerfProbe.Measure(PerfHotspot.BlastResolve);
        var result = new BlastResult();
        if (world == null || stats == null || damageService == null)
            return result;

        PhysicsDirectSpaceState3D spaceState = world.DirectSpaceState;
        if (spaceState == null)
            return result;

        float radius = Mathf.Max(0.1f, stats.BlastRadiusMeters);
        SphereShape3D sphere = GetOrCreateSphere(radius);

        _excludeRids.Clear();
        if (context.ShooterNode is CollisionObject3D shooterBody)
            _excludeRids.Add(shooterBody.GetRid());
        _shapeQuery.Exclude = _excludeRids;
        _losQuery.Exclude = _excludeRids;
        _shapeQuery.Shape = sphere;
        _shapeQuery.Transform = new Transform3D(Basis.Identity, origin);

        Godot.Collections.Array<Godot.Collections.Dictionary> hits = spaceState.IntersectShape(_shapeQuery, MaxCandidates);
        int considered = Mathf.Min(hits.Count, MaxCandidates);
        result.CandidatesConsidered = considered;

        int appliedRoots = 0;
        int structureHits = 0;
        int totalDamage = 0;
        int sourceRoot = context.IgnoreRootId >= 0 ? context.IgnoreRootId : context.ShooterActorId;
        bool armed = armingShotAgeTicks > 0;
        List<BlastTarget> collected = null;

        for (int i = 0; i < considered; i++)
        {
            if (appliedRoots >= MaxAppliedRoots)
                break;

            Godot.Collections.Dictionary hit = hits[i];
            if (!hit.TryGetValue("collider", out Variant colVar))
                continue;
            Node collider = colVar.AsGodotObject() as Node;
            if (collider == null || !GodotObject.IsInstanceValid(collider))
                continue;

            IDamageReceiver receiver = DamageService.ResolveReceiver(collider);
            if (receiver == null)
            {
                // Chunked collider (e.g. city structure body): collect all actual targets within radius.
                collected ??= new List<BlastTarget>(8);
                collected.Clear();
                int collectedCount = DamageService.CollectBlastTargets(collider, origin, radius, collected, MaxCandidates);
                for (int c = 0; c < collectedCount && appliedRoots < MaxAppliedRoots; c++)
                {
                    BlastTarget target = collected[c];
                    if (target.Receiver == null)
                        continue;
                    ApplyOneBlastTarget(spaceState, origin, radius, stats, context, damageService, excludeRootId, sourceRoot, armed,
                        collider, target.Receiver, target.Point, ref appliedRoots, ref structureHits, ref totalDamage);
                }
                continue;
            }

            Vector3 targetPoint = GetTargetPoint(collider, origin);
            ApplyOneBlastTarget(spaceState, origin, radius, stats, context, damageService, excludeRootId, sourceRoot, armed,
                collider, receiver, targetPoint, ref appliedRoots, ref structureHits, ref totalDamage);
        }

        result.RootsApplied = appliedRoots;
        result.StructureRootsApplied = structureHits;
        result.TotalDamageApplied = totalDamage;
        return result;
    }

    private void ApplyOneBlastTarget(PhysicsDirectSpaceState3D spaceState, Vector3 origin, float radius, ResolvedWeaponStats stats, FireRequest context,
        DamageService damageService, int excludeRootId, int sourceRoot, bool armed,
        Node collider, IDamageReceiver receiver, Vector3 targetPoint,
        ref int appliedRoots, ref int structureHits, ref int totalDamage)
    {
        if (appliedRoots >= MaxAppliedRoots || receiver == null)
            return;

        int rootId = receiver.DamageRootId;
        if (rootId == excludeRootId)
            return;
        if (!armed && rootId == sourceRoot)
            return;

        bool isStructure = receiver is ICombatStructureReceiver structureReceiver && structureReceiver.IsStructure;
        if (isStructure && structureHits >= MaxStructureHits)
            return;

        if (context.ShotId > 0 && damageService.HasMarkedShotRoot(context.ShotId, rootId))
            return;

        float distance = origin.DistanceTo(targetPoint);
        if (distance > radius)
            return;

        if (IsCovered(spaceState, origin, targetPoint, rootId, sourceRoot, armed))
            return;

        int baseDamage = BlastDamageAtDistance(stats.BlastCenterDamage, stats.BlastEdgeDamage, distance, radius);
        if (baseDamage <= 0)
            return;

        Vector3 dir = targetPoint - origin;
        if (dir.LengthSquared() < 0.000001f)
            dir = Vector3.Up;
        else
            dir = dir.Normalized();

        var hitInfo = new HitInfo
        {
            Origin = origin,
            ImpactPoint = targetPoint,
            Normal = -dir,
            Direction = dir,
            TargetVelocity = Vector3.Zero,
            Impulse = stats.Impulse * BlastFalloff(distance, radius),
            SelfDamageScale = stats.SelfDamageScale,
            Damage = baseDamage,
            Type = DamageType.Explosive,
            SourceActorId = context.ShooterActorId,
            SourcePeerId = context.ShooterPeerId,
            WeaponId = stats.Id ?? string.Empty,
            ShotId = context.ShotId,
            DamageRootId = rootId,
            PartId = -1,
            FromBlast = true
        };

        DamageResult applied = damageService.ApplyBlastHit(collider, in hitInfo, excludeRootId);
        if (applied.Applied)
        {
            appliedRoots++;
            totalDamage += applied.AppliedDamage;
            if (isStructure)
                structureHits++;
        }
    }

    public static float BlastFalloff(float distance, float radius)
    {
        if (radius <= 0.0001f)
            return 1.0f;
        float t = Mathf.Clamp(distance / radius, 0.0f, 1.0f);
        float curved = Mathf.Pow(t, 1.5f);
        return Mathf.Lerp(1.0f, 0.2f, curved);
    }

    public static int BlastDamageAtDistance(int centerDamage, int edgeDamage, float distance, float radius)
    {
        if (radius <= 0.0001f)
            return centerDamage;
        float t = Mathf.Clamp(distance / radius, 0.0f, 1.0f);
        float curved = Mathf.Pow(t, 1.5f);
        float damage = Mathf.Lerp(centerDamage, edgeDamage, curved);
        return Mathf.Max(0, Mathf.RoundToInt(damage));
    }

    private bool IsCovered(PhysicsDirectSpaceState3D spaceState, Vector3 origin, Vector3 targetPoint, int targetRootId, int sourceRootId, bool armed)
    {
        Vector3 delta = targetPoint - origin;
        float len = delta.Length();
        if (len <= 0.05f)
            return false;

        Vector3 dir = delta / len;
        _losQuery.From = origin + dir * 0.05f;
        _losQuery.To = targetPoint;

        Godot.Collections.Dictionary hit = spaceState.IntersectRay(_losQuery);
        if (hit.Count == 0)
            return false;

        Node collider = hit.TryGetValue("collider", out Variant colVar) ? colVar.AsGodotObject() as Node : null;
        if (collider == null)
            return false;

        Vector3 hitPoint = hit.TryGetValue("position", out Variant posVar) ? posVar.AsVector3() : targetPoint;
        IDamageReceiver blocker = DamageService.ResolveReceiver(collider, hitPoint);
        if (blocker == null)
            return true; // world cover

        int blockerRoot = blocker.DamageRootId;
        if (blockerRoot == targetRootId)
            return false;
        if (!armed && blockerRoot == sourceRootId)
            return false; // ignore early source root only for arming logic

        return true;
    }

    private static Vector3 GetTargetPoint(Node collider, Vector3 origin)
    {
        if (collider is Node3D node3D)
            return node3D.GlobalPosition;
        return origin;
    }

    private SphereShape3D GetOrCreateSphere(float radius)
    {
        float bucketed = Mathf.Max(0.1f, Mathf.Round(radius * 4.0f) / 4.0f); // 0.25m buckets
        for (int i = 0; i < _bucketCount; i++)
        {
            if (Mathf.IsEqualApprox(_bucketRadii[i], bucketed) && _bucketShapes[i] != null)
                return _bucketShapes[i];
        }

        if (_bucketCount < MaxRadiusBuckets)
        {
            var shape = new SphereShape3D { Radius = bucketed };
            _bucketShapes[_bucketCount] = shape;
            _bucketRadii[_bucketCount] = bucketed;
            _bucketCount++;
            return shape;
        }

        // Reuse last slot if bucket variety exceeds cache (rare).
        SphereShape3D reused = _bucketShapes[MaxRadiusBuckets - 1];
        reused.Radius = bucketed;
        _bucketRadii[MaxRadiusBuckets - 1] = bucketed;
        return reused;
    }
}


