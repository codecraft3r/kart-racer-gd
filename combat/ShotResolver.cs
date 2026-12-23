using Godot;
using System;

/// <summary>
/// Reused hitscan resolver for pellet weapons. No per-shot allocations beyond Godot ray-hit dictionaries.
/// </summary>
public sealed class ShotResolver : IDisposable
{
    public const int MaxPelletsPerShot = 8;
    public const int MaxHitsPerShot = 8;

    public struct ShotResolveResult
    {
        public int PelletsFired;
        public int RootsHit;
        public int DamageApplied;
    }

    /// <summary>Value-type hit report emitted after each pellet's damage pass.</summary>
    public struct ShotImpactEvent
    {
        public Vector3 Origin;
        public Vector3 Point;
        public Vector3 Normal;
        public Vector3 Direction;
        public int ShotId;
        public int PelletIndex;
        public int PelletCount;
        public bool DidHit;
        public bool Applied;
        public int AppliedDamage;
        public bool Destroyed;
        public DamageType DamageType;
        public CombatSurface Surface;
        public string WeaponId;
    }

    private readonly PhysicsRayQueryParameters3D _rayQuery = new();
    private readonly RandomNumberGenerator _rng = new();
    private readonly Godot.Collections.Array<Rid> _excludeRids = new();

    public event Action<Vector3, Vector3, bool> TracerResolved;
    public event Action<ShotImpactEvent> ImpactResolved;

    public ShotResolver()
    {
        _rayQuery.CollideWithBodies = true;
        _rayQuery.CollideWithAreas = false;
        _rayQuery.CollisionMask = 1;
    }

    public ShotResolveResult ResolveHitscan(World3D world, in FireRequest request, DamageService damageService)
    {
        var result = new ShotResolveResult();
        if (world == null || damageService == null || request.Stats == null)
            return result;

        PhysicsDirectSpaceState3D spaceState = world.DirectSpaceState;
        if (spaceState == null)
            return result;

        int pellets = Mathf.Clamp(request.Stats.PelletCount > 0 ? request.Stats.PelletCount : 1, 1, MaxPelletsPerShot);
        float range = Mathf.Max(0.1f, request.Stats.RangeMeters);
        float spreadDegrees = Mathf.Max(0.0f, request.SpreadDegrees);
        Vector3 origin = request.MuzzleOrigin;
        Vector3 baseDirection = request.Direction.LengthSquared() > 0.000001f
            ? request.Direction.Normalized()
            : Vector3.Forward;
        uint seed = request.Seed != 0 ? request.Seed : (uint)Mathf.Max(1, request.ShotId);
        _rng.Seed = seed;

        _excludeRids.Clear();
        if (request.ShooterNode is CollisionObject3D shooterBody)
            _excludeRids.Add(shooterBody.GetRid());
        _rayQuery.Exclude = _excludeRids;

        result.PelletsFired = pellets;
        int rootsHit = 0;
        int damageApplied = 0;

        for (int i = 0; i < pellets; i++)
        {
            if (rootsHit >= MaxHitsPerShot)
                break;

            Vector3 direction = ApplySpread(baseDirection, spreadDegrees, pellets);
            Vector3 end = origin + direction * range;
            _rayQuery.From = origin;
            _rayQuery.To = end;

            Godot.Collections.Dictionary hit = spaceState.IntersectRay(_rayQuery);
            bool didHit = hit.Count > 0;
            Vector3 hitPoint = didHit && hit.TryGetValue("position", out Variant posVar) ? posVar.AsVector3() : end;
            Vector3 normal = didHit && hit.TryGetValue("normal", out Variant normalVar) ? normalVar.AsVector3() : -direction;
            Node collider = didHit && hit.TryGetValue("collider", out Variant colVar) ? colVar.AsGodotObject() as Node : null;

            TracerResolved?.Invoke(origin, hitPoint, didHit);

            if (!didHit || collider == null)
            {
                ImpactResolved?.Invoke(new ShotImpactEvent
                {
                    Origin = origin,
                    Point = hitPoint,
                    Normal = normal,
                    Direction = direction,
                    ShotId = request.ShotId,
                    PelletIndex = i,
                    PelletCount = pellets,
                    DidHit = didHit,
                    DamageType = request.Stats.PelletCount > 1 ? DamageType.Pellet : request.Stats.DamageType,
                    Surface = CombatSurface.Generic,
                    WeaponId = request.Stats.Id ?? string.Empty
                });
                continue;
            }

            if (request.IgnoreRootId >= 0)
            {
                IDamageReceiver candidate = DamageService.ResolveReceiver(collider);
                if (candidate != null && candidate.DamageRootId == request.IgnoreRootId)
                    continue;
            }

            float distance = origin.DistanceTo(hitPoint);
            int baseDamage = request.Stats.PelletCount > 1 ? request.Stats.PelletDamage : request.Stats.DirectDamage;
            if (baseDamage <= 0)
                baseDamage = request.Stats.DirectDamage;
            int damage = DamageAtDistance(baseDamage, distance, request.Stats.FalloffStartMeters, request.Stats.FalloffEndMeters, request.Stats.MinimumFalloff);
            if (damage <= 0)
                continue;

            var hitInfo = new HitInfo
            {
                Origin = origin,
                ImpactPoint = hitPoint,
                Normal = normal,
                Direction = direction,
                TargetVelocity = Vector3.Zero,
                Impulse = request.Stats.Impulse,
                SelfDamageScale = request.Stats.SelfDamageScale,
                Damage = damage,
                Type = request.Stats.PelletCount > 1 ? DamageType.Pellet : request.Stats.DamageType,
                SourceActorId = request.ShooterActorId,
                SourcePeerId = request.ShooterPeerId,
                WeaponId = request.Stats.Id ?? string.Empty,
                ShotId = request.ShotId,
                PartId = -1,
                FromBlast = false
            };

            // Pellet count is already bounded by MaxPelletsPerShot. Multiple pellets from
            // one shell must be allowed to stack on the same root; per-root dedupe is for
            // direct-plus-blast pairs, not a shotgun spread.
            DamageResult applied = damageService.ApplyHit(collider, in hitInfo, request.IgnoreRootId, dedupe: false);
            ImpactResolved?.Invoke(new ShotImpactEvent
            {
                Origin = origin,
                Point = hitPoint,
                Normal = normal,
                Direction = direction,
                ShotId = request.ShotId,
                PelletIndex = i,
                PelletCount = pellets,
                DidHit = true,
                Applied = applied.Applied,
                AppliedDamage = applied.AppliedDamage,
                Destroyed = applied.Destroyed,
                DamageType = hitInfo.Type,
                Surface = applied.Applied ? applied.Surface : CombatSurface.Generic,
                WeaponId = request.Stats.Id ?? string.Empty
            });
            if (applied.Applied || (applied.Blocked && applied.DamageRootId >= 0))
            {
                // One shell has at most eight pellets; blocked receivers still consumed aim.
                rootsHit++;
                if (applied.Applied)
                    damageApplied += applied.AppliedDamage;
            }
        }

        result.RootsHit = rootsHit;
        result.DamageApplied = damageApplied;
        return result;
    }

    public static int DamageAtDistance(int baseDamage, float distance, float falloffStart, float falloffEnd, float minimumFalloff)
    {
        if (baseDamage <= 0)
            return 0;
        if (falloffEnd <= falloffStart)
            return distance <= falloffStart ? baseDamage : Mathf.Max(0, Mathf.RoundToInt(baseDamage * Mathf.Clamp(minimumFalloff, 0.0f, 1.0f)));
        if (distance <= falloffStart)
            return baseDamage;
        if (distance >= falloffEnd)
            return Mathf.Max(0, Mathf.RoundToInt(baseDamage * Mathf.Clamp(minimumFalloff, 0.0f, 1.0f)));

        float t = Mathf.Clamp((distance - falloffStart) / (falloffEnd - falloffStart), 0.0f, 1.0f);
        float min = Mathf.Clamp(minimumFalloff, 0.0f, 1.0f);
        float scale = Mathf.Lerp(1.0f, min, t);
        return Mathf.Max(0, Mathf.RoundToInt(baseDamage * scale));
    }

    private Vector3 ApplySpread(Vector3 direction, float spreadDegrees, int pelletCount)
    {
        if (spreadDegrees <= 0.0001f)
            return direction;

        float u = _rng.Randf();
        float v = _rng.Randf();
        float yaw = (u * 2.0f - 1.0f) * spreadDegrees;
        float pitch = (v * 2.0f - 1.0f) * spreadDegrees;

        float max = spreadDegrees;
        float mag = Mathf.Sqrt(yaw * yaw + pitch * pitch);
        if (mag > max && mag > 0.0001f)
        {
            float s = max / mag;
            yaw *= s;
            pitch *= s;
        }

        Vector3 forward = direction.Normalized();
        Vector3 up = Mathf.Abs(forward.Dot(Vector3.Up)) > 0.98f ? Vector3.Right : Vector3.Up;
        Vector3 right = forward.Cross(up).Normalized();
        up = right.Cross(forward).Normalized();

        Quaternion q = new Quaternion(up, Mathf.DegToRad(yaw)) * new Quaternion(right, Mathf.DegToRad(pitch));
        Vector3 spreadDir = q * forward;
        if (spreadDir.LengthSquared() < 0.000001f)
            return forward;
        return spreadDir.Normalized();
    }

    public void Dispose()
    {
        _rayQuery.Dispose();
    }
}

