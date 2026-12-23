using Godot;
using System;

/// <summary>
/// Shared data contracts for weapon, aiming, stance, and destruction code.
/// Keep this file free of scene lookups and gameplay side effects: every subsystem
/// in combat/ builds against these value types so the orchestrator can wire the
/// live Kart, camera, and UI without parallel damage paths.
/// </summary>
public enum WeaponWieldStyle
{
    Handheld,
    CabGadget
}

public enum WeaponFireMode
{
    Hitscan,
    Projectile,
    Lobbed,
    Pulse,
    Deployable
}

public enum DamageType
{
    Ballistic,
    Pellet,
    Explosive,
    Shock,
    Crush,
    Fall
}

public enum CombatSurface
{
    Generic,
    Glass,
    Wood,
    SheetMetal,
    Steel,
    Concrete,
    VehicleHull,
    Electronics,
    Flesh
}

public enum CombatStance
{
    Driving,
    GunOut,
    BrakingToExit,
    StreetStance,
    ReturnDash,
    KnockedDown
}

public enum ReticleState
{
    None,
    FreeAim,
    Hostile,
    BreakPoint,
    Blocked
}

/// <summary>
/// Fully resolved stats for one owned weapon at its current tier. Runtime code
/// must treat these as immutable snapshots; catalog/tier logic belongs in WeaponRules.
/// </summary>
public sealed class ResolvedWeaponStats
{
    public string Id { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string ShortLabel { get; init; } = string.Empty;
    public WeaponWieldStyle WieldStyle { get; init; }
    public WeaponFireMode FireMode { get; init; }
    public DamageType DamageType { get; init; }
    public bool Automatic { get; init; }
    public float FireIntervalSeconds { get; init; } = 0.12f;
    public float ReloadSeconds { get; init; } = 1.5f;
    public int MagazineSize { get; init; } = 1;
    public int ReserveAmmo { get; init; }
    public float RangeMeters { get; init; } = 60.0f;
    public float FalloffStartMeters { get; init; } = 28.0f;
    public float FalloffEndMeters { get; init; } = 55.0f;
    public float MinimumFalloff { get; init; } = 0.6f;
    public int DirectDamage { get; init; }
    public int PelletCount { get; init; } = 1;
    public int PelletDamage { get; init; }
    public float SpreadDegrees { get; init; }
    public float BloomPerShotDegrees { get; init; }
    public float MaxSpreadDegrees { get; init; }
    public float SpreadRecoveryDegreesPerSecond { get; init; }
    public float BlastRadiusMeters { get; init; }
    public int BlastCenterDamage { get; init; }
    public int BlastEdgeDamage { get; init; }
    public float SelfDamageScale { get; init; } = 1.0f;
    public float ProjectileSpeed { get; init; }
    public float ProjectileLifetimeSeconds { get; init; } = 3.0f;
    public float ArmingSeconds { get; init; } = 0.12f;
    public float Impulse { get; init; }
    public int Tier { get; init; } = 1;
}

/// <summary>
/// Reusable last-value cache for immutable weapon stat snapshots. Store one per
/// holder as a field: repeated ticks for the same weapon+tier return the same
/// instance without rebuilding catalog objects or strings.
/// </summary>
public struct WeaponStatsCache
{
    private string _rawId;
    private string _canonicalId;
    private int _tier;
    private ResolvedWeaponStats _stats;
    private bool _valid;

    public ResolvedWeaponStats Resolve(string rawId, int tier, out string canonicalId)
    {
        string key = rawId ?? string.Empty;
        if (_valid && tier == _tier && string.Equals(key, _rawId, StringComparison.Ordinal))
        {
            canonicalId = _canonicalId;
            return _stats;
        }

        canonicalId = WeaponCatalog.CanonicalId(key);
        _stats = WeaponRules.Resolve(canonicalId, tier);
        _rawId = key;
        _canonicalId = canonicalId;
        _tier = tier;
        _valid = true;
        return _stats;
    }
}

/// <summary>World-space result of the player's aim solve.</summary>
public struct AimSolution
{
    public bool HasTarget;
    public bool IsBlocked;
    public bool MuzzleBlocked;
    public bool IsLead;
    public ReticleState Reticle;
    public Vector3 EyeOrigin;
    public Vector3 MuzzleOrigin;
    public Vector3 AimPoint;
    public Vector3 TargetPoint;
    public Vector3 TargetVelocity;
    public float Distance;
    public Node3D Target;
    public int TargetRootId;
    public int TargetPartId;

    public static AimSolution Blocked(Vector3 eye, Vector3 muzzle, Vector3 aimPoint)
    {
        return new AimSolution
        {
            IsBlocked = true,
            MuzzleBlocked = true,
            Reticle = ReticleState.Blocked,
            EyeOrigin = eye,
            MuzzleOrigin = muzzle,
            AimPoint = aimPoint,
            TargetPoint = aimPoint,
            TargetRootId = -1,
            TargetPartId = -1,
        };
    }
}

/// <summary>Validated request handed to ShotResolver or ProjectilePool.</summary>
public struct FireRequest
{
    public ResolvedWeaponStats Stats;
    public int ShooterActorId;
    public int ShooterPeerId;
    public Vector3 MuzzleOrigin;
    public Vector3 AimPoint;
    public Vector3 Direction;
    public float SpreadDegrees;
    public int ShotId;
    public uint Seed;
    public Node3D ShooterNode;
    public int IgnoreRootId;
}

/// <summary>One damage application. Blast falloff and resistances are already resolved.</summary>
public struct HitInfo
{
    public Vector3 Origin;
    public Vector3 ImpactPoint;
    public Vector3 Normal;
    public Vector3 Direction;
    public Vector3 TargetVelocity;
    public float Impulse;
    public float SelfDamageScale;
    public int Damage;
    public DamageType Type;
    public int SourceActorId;
    public int SourcePeerId;
    public string WeaponId;
    public int ShotId;
    public int DamageRootId;
    public int PartId;
    public bool FromBlast;
}

public readonly record struct DamageResult(
    bool Applied,
    bool Blocked,
    bool Destroyed,
    int AppliedDamage,
    int RemainingHealth,
    int DamageRootId,
    int PartId,
    CombatSurface Surface)
{
    public static DamageResult Ignored(int rootId = -1, int partId = -1, CombatSurface surface = CombatSurface.Generic)
        => new(false, false, false, 0, 0, rootId, partId, surface);

    public static DamageResult Rejected(int rootId = -1, int partId = -1, CombatSurface surface = CombatSurface.Generic)
        => new(false, true, false, 0, 0, rootId, partId, surface);
}

/// <summary>
/// Implemented by Kart, DriverActor, pooled destructibles, and other damage owners.
/// DamageService is the only caller; receivers must not query other receivers.
/// </summary>
public interface IDamageReceiver
{
    int DamageRootId { get; }
    DamageResult ApplyDamage(in HitInfo hit);
}
