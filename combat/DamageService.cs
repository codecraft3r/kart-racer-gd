using Godot;
using System.Collections.Generic;

/// <summary>
/// Optional point-aware resolver for chunked/world colliders that represent many damage roots.
/// </summary>
public interface IDamageReceiverAtPoint
{
    IDamageReceiver ResolveReceiverAtPoint(Node collider, Vector3 worldPoint);
}

/// <summary>
/// Optional blast-target resolver for chunked colliders where collider origin is not a useful point.
/// </summary>
public interface IBlastTargetPointResolver
{
    bool TryResolveBlastTargetPoint(Node collider, Vector3 origin, float radius, out IDamageReceiver receiver, out Vector3 targetPoint);
}

public struct BlastTarget
{
    public IDamageReceiver Receiver;
    public Vector3 Point;
}

/// <summary>
/// Collects multiple blast targets from a chunked collider (e.g. many buildings in one body).
/// </summary>
public interface IBlastTargetCollector
{
    int CollectBlastTargets(Node collider, Vector3 origin, float radius, List<BlastTarget> results, int maxResults);
}

/// <summary>
/// Canonical damage application service. Resolves IDamageReceiver from a collider or its
/// ancestors, applies optional self-damage scaling and per-shot dedupe, then forwards the hit.
/// No scene-tree scans, no group lookups, no UI/economy side effects.
/// </summary>
public partial class DamageService : Node
{
    private static readonly List<IDamageReceiverAtPoint> PointResolvers = new();
    private const int MaxTrackedShots = 32;
    private const int MaxRootsPerShot = 16;

    private struct ShotDedupeEntry
    {
        public int ShotId;
        public int Count;
        public int[] Roots;

        public void EnsureStorage()
        {
            Roots ??= new int[MaxRootsPerShot];
        }

        public void Reset(int shotId)
        {
            ShotId = shotId;
            Count = 0;
        }

        public bool Contains(int rootId)
        {
            if (Roots == null)
                return false;
            for (int i = 0; i < Count; i++)
            {
                if (Roots[i] == rootId)
                    return true;
            }
            return false;
        }

        public bool TryAdd(int rootId)
        {
            EnsureStorage();
            if (Contains(rootId))
                return false;
            if (Count >= MaxRootsPerShot)
                return false; // bounded; treat as already handled to avoid over-application
            Roots[Count++] = rootId;
            return true;
        }
    }

    private readonly ShotDedupeEntry[] _dedupe = new ShotDedupeEntry[MaxTrackedShots];
    private int _dedupeCursor;
    private bool _storageReady;

    public override void _Ready()
    {
        EnsureStorage();
    }

    public void Initialize()
    {
        EnsureStorage();
    }

    /// <summary>
    /// Registers a point-aware resolver (for chunked colliders). Safe to call multiple times.
    /// </summary>
    public static void RegisterPointResolver(IDamageReceiverAtPoint resolver)
    {
        if (resolver != null && !PointResolvers.Contains(resolver))
            PointResolvers.Add(resolver);
    }

    public static void UnregisterPointResolver(IDamageReceiverAtPoint resolver)
    {
        if (resolver != null)
            PointResolvers.Remove(resolver);
    }

    public static bool TryResolveBlastTarget(Node collider, Vector3 origin, float radius, out IDamageReceiver receiver, out Vector3 targetPoint)
    {
        for (int i = 0; i < PointResolvers.Count; i++)
        {
            IDamageReceiverAtPoint resolver = PointResolvers[i];
            if (resolver is GodotObject godot && !GodotObject.IsInstanceValid(godot))
                continue;
            if (resolver is IBlastTargetPointResolver blastResolver
                && blastResolver.TryResolveBlastTargetPoint(collider, origin, radius, out receiver, out targetPoint))
            {
                return true;
            }
        }
        receiver = null;
        targetPoint = default;
        return false;
    }

    public static int CollectBlastTargets(Node collider, Vector3 origin, float radius, List<BlastTarget> results, int maxResults)
    {
        for (int i = 0; i < PointResolvers.Count; i++)
        {
            IDamageReceiverAtPoint resolver = PointResolvers[i];
            if (resolver is GodotObject godot && !GodotObject.IsInstanceValid(godot))
                continue;
            if (resolver is IBlastTargetCollector collector)
            {
                int count = collector.CollectBlastTargets(collider, origin, radius, results, maxResults);
                if (count > 0)
                    return count;
            }
        }
        return 0;
    }

    /// <summary>
    /// Applies a hit to the first <see cref="IDamageReceiver"/> found on <paramref name="collider"/>
    /// or its ancestors. Returns <see cref="DamageResult.Ignored"/> when there is no receiver or the
    /// target is invalid/deduped/excluded.
    /// </summary>
    public DamageResult ApplyHit(Node collider, in HitInfo hit, int excludeRootId = -1, bool dedupe = true)
    {
        using var perf = PerfProbe.Measure(PerfHotspot.DamageApply);
        IDamageReceiver receiver = ResolveReceiver(collider, hit.ImpactPoint);
        if (receiver == null)
            return DamageResult.Ignored();

        int rootId = receiver.DamageRootId;
        if (rootId == excludeRootId)
            return DamageResult.Ignored(rootId, hit.PartId);

        if (dedupe && hit.ShotId > 0 && !TryMarkShotRoot(hit.ShotId, rootId))
            return DamageResult.Ignored(rootId, hit.PartId);

        HitInfo resolved = hit;
        resolved.DamageRootId = rootId;
        if (rootId == hit.SourceActorId && hit.SelfDamageScale > 0.0f && hit.SelfDamageScale != 1.0f)
        {
            resolved.Damage = ScaleDamage(hit.Damage, hit.SelfDamageScale);
            resolved.Impulse *= hit.SelfDamageScale;
        }

        if (resolved.Damage <= 0)
            return DamageResult.Ignored(rootId, hit.PartId);

        return receiver.ApplyDamage(resolved);
    }

    /// <summary>
    /// Blast convenience wrapper. Uses the same dedupe store as direct hits so a direct+blast pair
    /// sharing a shot id cannot double-apply when <paramref name="excludeRootId"/> is also provided.
    /// </summary>
    public DamageResult ApplyBlastHit(Node collider, in HitInfo hit, int excludeRootId = -1)
    {
        HitInfo blast = hit;
        blast.FromBlast = true;
        return ApplyHit(collider, in blast, excludeRootId);
    }

    /// <summary>
    /// Marks a (shotId, rootId) pair as consumed. Returns false when it was already consumed.
    /// Exposed so BlastResolver can pre-dedupe before expensive work.
    /// </summary>
    public bool TryMarkShotRoot(int shotId, int rootId)
    {
        if (shotId <= 0 || rootId < 0)
            return true;

        EnsureStorage();
        int slot = FindOrCreateShotSlot(shotId);
        return _dedupe[slot].TryAdd(rootId);
    }

    public bool HasMarkedShotRoot(int shotId, int rootId)
    {
        if (shotId <= 0 || rootId < 0)
            return false;

        for (int i = 0; i < _dedupe.Length; i++)
        {
            if (_dedupe[i].ShotId == shotId)
                return _dedupe[i].Contains(rootId);
        }
        return false;
    }

    public void ClearDedupe()
    {
        for (int i = 0; i < _dedupe.Length; i++)
            _dedupe[i].Reset(0);
        _dedupeCursor = 0;
    }

    public static IDamageReceiver ResolveReceiver(Node collider)
    {
        Node current = collider;
        while (current != null)
        {
            if (!GodotObject.IsInstanceValid(current))
                return null;
            if (current is IDamageReceiver receiver)
            {
                if (current is Node node && !GodotObject.IsInstanceValid(node))
                    return null;
                return receiver;
            }
            current = current.GetParent();
        }
        return null;
    }

    /// <summary>
    /// Resolves a receiver, falling back to registered point-aware resolvers for chunked colliders.
    /// </summary>
    public static IDamageReceiver ResolveReceiver(Node collider, Vector3 worldPoint)
    {
        IDamageReceiver direct = ResolveReceiver(collider);
        if (direct != null)
            return direct;

        for (int i = 0; i < PointResolvers.Count; i++)
        {
            IDamageReceiverAtPoint resolver = PointResolvers[i];
            if (resolver is GodotObject godot && !GodotObject.IsInstanceValid(godot))
                continue;
            IDamageReceiver resolved = resolver.ResolveReceiverAtPoint(collider, worldPoint);
            if (resolved != null)
                return resolved;
        }
        return null;
    }

    private int FindOrCreateShotSlot(int shotId)
    {
        for (int i = 0; i < _dedupe.Length; i++)
        {
            if (_dedupe[i].ShotId == shotId)
                return i;
        }

        int slot = _dedupeCursor;
        _dedupe[slot].Reset(shotId);
        _dedupeCursor = (_dedupeCursor + 1) % _dedupe.Length;
        return slot;
    }

    private void EnsureStorage()
    {
        if (_storageReady)
            return;
        for (int i = 0; i < _dedupe.Length; i++)
            _dedupe[i].EnsureStorage();
        _storageReady = true;
    }

    public static int ScaleDamage(int damage, float scale)
    {
        if (damage <= 0 || scale <= 0.0f)
            return 0;
        return Mathf.Max(1, Mathf.RoundToInt(damage * scale));
    }
}

