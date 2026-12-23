using Godot;
using System;

public enum AimInputMode
{
    Mouse,
    Gamepad,
    Touch
}

/// <summary>
/// One aimable candidate. Keep this a plain value type so callers can fill a
/// fixed array without per-frame allocations.
/// </summary>
public struct AimTarget
{
    public Node3D Node;
    public Vector3 WorldAimPoint;
    public Vector3 Velocity;
    public int DamageRootId;
    public int PartId;
    public bool Hostile;
    public bool Breakable;
    public bool Friendly;
    public float Radius;
    public bool AimingAtPlayer;
    public float ThreatBonus;

    public AimTarget(
        Node3D node,
        Vector3 worldAimPoint,
        Vector3 velocity,
        int damageRootId,
        int partId,
        bool hostile,
        bool breakable,
        bool friendly,
        float radius,
        bool aimingAtPlayer = false,
        float threatBonus = 0.0f)
    {
        Node = node;
        WorldAimPoint = worldAimPoint;
        Velocity = velocity;
        DamageRootId = damageRootId;
        PartId = partId;
        Hostile = hostile;
        Breakable = breakable;
        Friendly = friendly;
        Radius = radius;
        AimingAtPlayer = aimingAtPlayer;
        ThreatBonus = threatBonus;
    }
}

/// <summary>
/// Camera/muzzle snapshot for one solve. Targets/TargetCount is a fixed buffer;
/// only the first TargetCount entries are considered (capped at 32).
/// </summary>
public struct AimQuery
{
    public Vector3 EyeOrigin;
    public Vector3 Forward;
    public Vector3 MuzzleOrigin;
    public AimInputMode InputMode;
    public bool AssistEnabled;
    public AimTarget[] Targets;
    public int TargetCount;
    public int OwnRootId;
    public Node3D IgnoreNode;

    public AimQuery(
        Vector3 eyeOrigin,
        Vector3 forward,
        Vector3 muzzleOrigin,
        AimInputMode inputMode,
        bool assistEnabled,
        AimTarget[] targets,
        int targetCount,
        int ownRootId = -1,
        Node3D ignoreNode = null)
    {
        EyeOrigin = eyeOrigin;
        Forward = forward;
        MuzzleOrigin = muzzleOrigin;
        InputMode = inputMode;
        AssistEnabled = assistEnabled;
        Targets = targets;
        TargetCount = targetCount;
        OwnRootId = ownRootId;
        IgnoreNode = ignoreNode;
    }
}

public partial class AimSolver : Node
{
    public const int MaxCandidates = 32;
    public const float StickyReleaseMultiplier = 1.25f;
    public const float BreakableConeScale = 0.5f;
    public const float DefaultMinFalloffDistance = 20.0f;
    public const float DefaultMaxFalloffDistance = 40.0f;

    private readonly PhysicsRayQueryParameters3D _eyeRayQuery = new PhysicsRayQueryParameters3D();
    private readonly PhysicsRayQueryParameters3D _muzzleRayQuery = new PhysicsRayQueryParameters3D();
    private readonly Godot.Collections.Array<Rid> _excludeRids = new();

    [Export] public uint WorldCollisionMask { get; set; } = 1u;
    [Export] public bool DebugEnabled { get; set; }

    public static float GetAssistConeDegrees(AimInputMode mode)
    {
        switch (mode)
        {
            case AimInputMode.Mouse:
                return 4.0f;
            case AimInputMode.Gamepad:
                return 8.0f;
            case AimInputMode.Touch:
                return 10.0f;
            default:
                return 8.0f;
        }
    }

    public static float GetStickyConeDegrees(AimInputMode mode)
    {
        return GetAssistConeDegrees(mode) * StickyReleaseMultiplier;
    }

    public static float GetBulletCorrectionDegrees(AimInputMode mode, float distanceMeters)
    {
        float near;
        float far;
        switch (mode)
        {
            case AimInputMode.Mouse:
                near = 2.5f;
                far = 0.6f;
                break;
            case AimInputMode.Gamepad:
                near = 4.5f;
                far = 1.0f;
                break;
            case AimInputMode.Touch:
                near = 5.0f;
                far = 1.2f;
                break;
            default:
                near = 4.5f;
                far = 1.0f;
                break;
        }

        float t = Mathf.InverseLerp(DefaultMinFalloffDistance, DefaultMaxFalloffDistance, distanceMeters);
        return Mathf.Lerp(near, far, Mathf.Clamp(t, 0.0f, 1.0f));
    }

    public static float ComputeThreatBonus(bool aimingAtPlayer, Vector3 targetVelocity, Vector3 directionToTarget)
    {
        float bonus = 0.0f;
        if (aimingAtPlayer)
            bonus += 0.10f;

        float closingSpeed = -targetVelocity.Dot(directionToTarget);
        if (closingSpeed > 4.0f)
            bonus += 0.05f;

        return bonus;
    }

    public static float ComputeScore(
        float angleDot,
        float angleWeight,
        bool isCurrentTarget,
        float threatBonus,
        float normalizedDistancePenalty,
        float leadError)
    {
        float currentTargetBonus = isCurrentTarget ? 0.22f : 0.0f;
        return (angleDot * angleWeight) + currentTargetBonus + threatBonus - normalizedDistancePenalty - leadError;
    }

    public static bool IsWithinCone(float angleDot, float coneDegrees)
    {
        return angleDot >= Mathf.Cos(Mathf.DegToRad(coneDegrees));
    }

    public static float ComputeLeadTime(float distanceMeters, float projectileSpeed)
    {
        if (projectileSpeed <= 0.001f)
            return 0.0f;

        return distanceMeters / projectileSpeed;
    }

    public AimSolution Solve(
        ResolvedWeaponStats stats,
        in AimQuery query,
        float distanceToCurrent,
        bool hasCurrentTarget,
        int currentTargetRootId = -1,
        int currentTargetPartId = -1)
    {
        using var perf = PerfProbe.Measure(PerfHotspot.AimSolve);
        Vector3 forward = query.Forward;
        float forwardLenSq = forward.LengthSquared();
        if (forwardLenSq < 0.000001f)
            forward = Vector3.Forward;
        else
            forward /= Mathf.Sqrt(forwardLenSq);

        float weaponRange = stats != null ? Mathf.Max(0.1f, stats.RangeMeters) : 60.0f;
        Vector3 fallbackAimPoint = query.EyeOrigin + (forward * weaponRange);
        AimSolution solution = new AimSolution
        {
            HasTarget = false,
            IsBlocked = false,
            MuzzleBlocked = false,
            IsLead = false,
            Reticle = ReticleState.FreeAim,
            EyeOrigin = query.EyeOrigin,
            MuzzleOrigin = query.MuzzleOrigin,
            AimPoint = fallbackAimPoint,
            TargetPoint = fallbackAimPoint,
            TargetVelocity = Vector3.Zero,
            Distance = weaponRange,
            Target = null,
            TargetRootId = -1,
            TargetPartId = -1
        };

        PhysicsDirectSpaceState3D spaceState = GetViewport()?.World3D?.DirectSpaceState;
        // The chase camera sits behind the shooter's cab and the Gun-Out muzzle
        // is beside/inside that cab in mesh space. Never let the shooter's own
        // collision body steal line-of-sight or muzzle validation from a target.
        _excludeRids.Clear();
        if (query.IgnoreNode is CollisionObject3D ignoreBody && GodotObject.IsInstanceValid(ignoreBody))
            _excludeRids.Add(ignoreBody.GetRid());
        _eyeRayQuery.Exclude = _excludeRids;
        _muzzleRayQuery.Exclude = _excludeRids;

        bool hasForbiddenInCursor = false;
        int bestIndex = -1;
        float bestScore = float.NegativeInfinity;
        float bestDistance = 0.0f;
        Vector3 bestAimPoint = fallbackAimPoint;
        Vector3 bestTargetVelocity = Vector3.Zero;
        bool bestLead = false;
        ReticleState bestReticle = ReticleState.FreeAim;

        int count = query.Targets == null ? 0 : query.TargetCount;
        if (count < 0)
            count = 0;
        if (count > query.Targets.Length)
            count = query.Targets.Length;
        if (count > MaxCandidates)
            count = MaxCandidates;

        float assistCone = GetAssistConeDegrees(query.InputMode);
        float stickyCone = GetStickyConeDegrees(query.InputMode);
        float stickyConeCos = Mathf.Cos(Mathf.DegToRad(stickyCone));
        float assistConeCos = Mathf.Cos(Mathf.DegToRad(assistCone));
        float breakableConeCos = Mathf.Cos(Mathf.DegToRad(assistCone * BreakableConeScale));

        if (query.AssistEnabled)
        for (int i = 0; i < count; i++)
        {
            AimTarget target = query.Targets[i];
            if (target.Node == null || !GodotObject.IsInstanceValid(target.Node))
                continue;
            if (target.Friendly)
                continue;
            if (query.OwnRootId >= 0 && target.DamageRootId == query.OwnRootId)
                continue;

            Vector3 toTarget = target.WorldAimPoint - query.EyeOrigin;
            float distance = toTarget.Length();
            if (distance <= 0.001f)
                continue;
            if (distance > weaponRange)
                continue;

            Vector3 dir = toTarget / distance;
            float angleDot = forward.Dot(dir);
            if (angleDot <= 0.0f)
                continue;

            bool isCurrent = hasCurrentTarget && target.DamageRootId == currentTargetRootId && (currentTargetPartId < 0 || target.PartId == currentTargetPartId);
            float coneCos = assistConeCos;
            if (target.Breakable && !target.Hostile)
                coneCos = breakableConeCos;
            if (isCurrent)
                coneCos = Mathf.Min(coneCos, stickyConeCos);

            if (angleDot < coneCos)
                continue;

            if (!target.Hostile && !target.Breakable)
            {
                // Forbidden/noncombat target in cursor: only mark blocked if it's very central.
                if (angleDot >= assistConeCos)
                    hasForbiddenInCursor = true;
                continue;
            }

            if (spaceState != null && !IsRayClear(spaceState, _eyeRayQuery, query.EyeOrigin, target.WorldAimPoint, target.Node))
                continue;

            bool leadApplied = false;
            Vector3 aimPoint = target.WorldAimPoint;
            if (stats != null && stats.FireMode == WeaponFireMode.Projectile && stats.ProjectileSpeed > 0.001f)
            {
                float flightTime = ComputeLeadTime(distance, stats.ProjectileSpeed);
                if (flightTime > 0.0f)
                {
                    aimPoint = target.WorldAimPoint + (target.Velocity * flightTime);
                    if (target.Velocity.Length() > 0.05f)
                        leadApplied = true;
                }
            }

            // Re-evaluate range/angle against the solved aim point for lead shots.
            Vector3 toAim = aimPoint - query.EyeOrigin;
            float aimDistance = toAim.Length();
            if (aimDistance <= 0.001f || aimDistance > weaponRange)
                continue;
            Vector3 aimDir = toAim / aimDistance;
            float aimAngleDot = forward.Dot(aimDir);
            if (aimAngleDot < coneCos)
                continue;

            float threatBonus = target.ThreatBonus > 0.0f
                ? target.ThreatBonus
                : ComputeThreatBonus(target.AimingAtPlayer, target.Velocity, dir);
            float normalizedDistancePenalty = Mathf.Clamp(distance / weaponRange, 0.0f, 1.0f) * 0.35f;
            float leadError = leadApplied ? Mathf.Clamp((aimPoint - target.WorldAimPoint).Length() / Mathf.Max(1.0f, weaponRange), 0.0f, 0.2f) : 0.0f;
            float score = ComputeScore(aimAngleDot, 1.0f, isCurrent, threatBonus, normalizedDistancePenalty, leadError);

            // Slight preference for hostile over breakable when scores are close.
            if (target.Hostile)
                score += 0.03f;

            if (score > bestScore)
            {
                bestScore = score;
                bestIndex = i;
                bestDistance = aimDistance;
                bestAimPoint = aimPoint;
                bestTargetVelocity = target.Velocity;
                bestLead = leadApplied;
                bestReticle = target.Breakable && !target.Hostile ? ReticleState.BreakPoint : ReticleState.Hostile;
            }
        }

        if (bestIndex >= 0)
        {
            AimTarget chosen = query.Targets[bestIndex];
            bool muzzleBlocked = false;
            if (spaceState != null)
                muzzleBlocked = IsMuzzleBlocked(spaceState, query.MuzzleOrigin, bestAimPoint, chosen.Node);

            if (muzzleBlocked)
            {
                solution.IsBlocked = true;
                solution.MuzzleBlocked = true;
                solution.Reticle = ReticleState.Blocked;
                solution.HasTarget = false;
                solution.AimPoint = bestAimPoint;
                solution.TargetPoint = bestAimPoint;
                solution.Distance = bestDistance;
                solution.TargetRootId = -1;
                solution.TargetPartId = -1;
                return solution;
            }

            solution.HasTarget = true;
            solution.IsBlocked = false;
            solution.MuzzleBlocked = false;
            solution.IsLead = bestLead;
            solution.Reticle = bestReticle;
            solution.AimPoint = bestAimPoint;
            solution.TargetPoint = bestAimPoint;
            solution.TargetVelocity = bestTargetVelocity;
            solution.Distance = bestDistance;
            solution.Target = chosen.Node;
            solution.TargetRootId = chosen.DamageRootId;
            solution.TargetPartId = chosen.PartId;
            return solution;
        }

        // No valid target selected. If we only saw forbidden targets in cursor, report blocked.
        if (hasForbiddenInCursor)
        {
            solution.Reticle = ReticleState.Blocked;
            solution.IsBlocked = true;
        }

        // A free-aim shot traces its full weapon range in ShotResolver. Only a
        // blocker immediately in front of the muzzle should lower the weapon here;
        // testing the whole 55m ray against the first wall would block every shot.
        Vector3 immediateMuzzleProbe = query.MuzzleOrigin + forward * Mathf.Min(weaponRange, 1.5f);
        if (spaceState != null && IsMuzzleBlocked(spaceState, query.MuzzleOrigin, immediateMuzzleProbe, null))
        {
            solution.IsBlocked = true;
            solution.MuzzleBlocked = true;
            solution.Reticle = ReticleState.Blocked;
            solution.AimPoint = query.MuzzleOrigin + (forward * 0.5f);
            solution.TargetPoint = solution.AimPoint;
            solution.Distance = 0.5f;
        }

        // distanceToCurrent is accepted for API compatibility/future stickiness tuning.
        _ = distanceToCurrent;

        return solution;
    }

    private bool IsMuzzleBlocked(PhysicsDirectSpaceState3D spaceState, Vector3 from, Vector3 to, Node3D allowedTarget)
    {
        Vector3 delta = to - from;
        float lenSq = delta.LengthSquared();
        if (lenSq < 0.000001f)
            return false;

        _muzzleRayQuery.From = from;
        _muzzleRayQuery.To = to;
        _muzzleRayQuery.CollisionMask = WorldCollisionMask;
        _muzzleRayQuery.CollideWithAreas = false;
        _muzzleRayQuery.CollideWithBodies = true;

        Godot.Collections.Dictionary hit = spaceState.IntersectRay(_muzzleRayQuery);
        if (hit.Count == 0)
            return false;

        if (allowedTarget != null && HitIsTargetOrDescendant(hit, allowedTarget))
            return false;

        return true;
    }

    private bool IsRayClear(PhysicsDirectSpaceState3D spaceState, PhysicsRayQueryParameters3D query, Vector3 from, Vector3 to, Node3D targetNode)
    {
        Vector3 delta = to - from;
        if (delta.LengthSquared() < 0.000001f)
            return true;

        query.From = from;
        query.To = to;
        query.CollisionMask = WorldCollisionMask;
        query.CollideWithAreas = false;
        query.CollideWithBodies = true;

        Godot.Collections.Dictionary hit = spaceState.IntersectRay(query);
        if (hit.Count == 0)
            return true;

        return HitIsTargetOrDescendant(hit, targetNode);
    }

    private static bool HitIsTargetOrDescendant(Godot.Collections.Dictionary hit, Node3D targetNode)
    {
        if (targetNode == null || !GodotObject.IsInstanceValid(targetNode))
            return false;

        if (!hit.TryGetValue("collider", out Variant colliderVariant))
            return false;

        GodotObject collider = colliderVariant.AsGodotObject();
        if (collider == null)
            return false;

        if (collider == targetNode)
            return true;

        if (collider is Node node)
        {
            Node current = node;
            int depth = 0;
            while (current != null && depth < 8)
            {
                if (current == targetNode)
                    return true;
                current = current.GetParent();
                depth++;
            }
        }

        return false;
    }
}


