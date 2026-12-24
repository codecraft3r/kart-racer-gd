using System;

/// <summary>
/// Connects shared combat resolvers to the pooled VFX node. Kept separate from
/// CombatDirector so network replay can call the same Spawn* helpers without
/// running another raycast or applying damage on a client.
/// </summary>
public sealed class CombatFeedback : IDisposable
{
    private readonly CombatVfx _vfx;
    private ShotResolver _shots;
    private ProjectilePool _projectiles;

    /// <summary>Optional filter so only the local shooter's projectile/blast impacts trigger HUD confirmation.</summary>
    public Func<int, bool> IsLocalSourcePeer { get; set; }

    /// <summary>Set true only while a local player's hitscan shot is being resolved synchronously.</summary>
    public bool ConfirmHitscanImpacts { get; set; }

    /// <summary>Raised when an applied hit should be confirmed in the local HUD (arg: lethal).</summary>
    public Action<bool> LocalHitConfirmed;

    /// <summary>Optional hook for camera/HUD hit pulse wiring (lethal).</summary>
    public Action<bool> PulseHit;

    /// <summary>Optional hook for camera/HUD pulse wiring with screen position.</summary>
    public Action<Godot.Vector2, bool> PulseHitAt;

    /// <summary>Simple integration hook for HUD/camera systems.</summary>
    public void EmitPulseHit(Godot.Vector2 screenPosition, bool lethal)
    {
        PulseHitAt?.Invoke(screenPosition, lethal);
        PulseHit?.Invoke(lethal);
        LocalHitConfirmed?.Invoke(lethal);
    }

    public CombatFeedback(CombatVfx vfx)
    {
        _vfx = vfx;
    }

    public void Attach(ShotResolver shots, ProjectilePool projectiles)
    {
        Detach();
        _shots = shots;
        _projectiles = projectiles;
        if (_shots != null)
            _shots.ImpactResolved += OnShotImpact;
        if (_projectiles != null)
        {
            _projectiles.ProjectileImpact += OnProjectileImpact;
            _projectiles.BlastResolved += OnBlastResolved;
            _projectiles.ProjectileLaunched += OnProjectileLaunched;
        }
    }

    public void Detach()
    {
        if (_shots != null)
            _shots.ImpactResolved -= OnShotImpact;
        if (_projectiles != null)
        {
            _projectiles.ProjectileImpact -= OnProjectileImpact;
            _projectiles.BlastResolved -= OnBlastResolved;
            _projectiles.ProjectileLaunched -= OnProjectileLaunched;
        }
        _shots = null;
        _projectiles = null;
    }

    public void Dispose() => Detach();

    public void Clear() => _vfx?.Clear();

    /// <summary>Client-side replay of a server-confirmed hitscan volley, without damage.</summary>
    public void ReplayHitscan(Godot.Vector3 origin, Godot.Vector3 point, Godot.Vector3 normal, int pelletCount, CombatSurface surface, DamageType type)
    {
        if (_vfx == null)
            return;
        bool pellets = pelletCount > 1;
        Godot.Vector3 dir = point - origin;
        Godot.Color accent = pellets ? CombatVfx.AccentForWeapon(WeaponCatalog.SideFlak) : CombatVfx.AccentForWeapon(WeaponCatalog.RattleMg);
        _vfx.SpawnMuzzle(origin, dir, accent, pellets ? 0.95f : 1.0f);
        _vfx.SpawnTracer(origin, point, accent, pellets ? 0.034f : 0.06f);
        _vfx.SpawnImpact(point, normal, surface, StrengthFor(type), pellets ? 2 : -1);
    }

    public void ReplayProjectileImpact(Godot.Vector3 point, Godot.Vector3 direction, CombatSurface surface)
    {
        _vfx?.SpawnImpact(point, -direction, surface, 1.35f);
    }

    public void ReplayBlast(Godot.Vector3 origin)
    {
        _vfx?.SpawnBlast(origin, 5.5f);
    }

    /// <summary>
    /// Client-side replay of a server-confirmed projectile launch. Resolves flight
    /// parameters from authoritative weapon stats (no parallel weapon table).
    /// </summary>
    public void ReplayProjectile(Godot.Vector3 muzzle, Godot.Vector3 aimPoint, string weaponId, int shotId = 0)
    {
        if (_vfx == null)
            return;
        string canonical = WeaponCatalog.CanonicalId(weaponId ?? string.Empty);
        ResolvedWeaponStats stats = WeaponRules.Resolve(WeaponRules.CanonicalId(weaponId), 1);
        if (stats == null)
            return;
        bool lobbed = stats.FireMode == WeaponFireMode.Lobbed;
        float gravity = lobbed ? 18.0f : 0.0f;
        float speed = stats.ProjectileSpeed > 0.0f ? stats.ProjectileSpeed : 20.0f;
        float lifetime = stats.ProjectileLifetimeSeconds > 0.0f ? stats.ProjectileLifetimeSeconds : 3.0f;
        Godot.Vector3 dir = aimPoint - muzzle;
        _vfx.SpawnMuzzle(muzzle, dir, CombatVfx.AccentForWeapon(canonical), lobbed ? 1.15f : 1.25f);
        _vfx.SpawnProjectile(muzzle, aimPoint, speed, lobbed, gravity, lifetime, shotId);
    }

    public void DespawnProjectileByShot(int shotId) => _vfx?.DespawnProjectileByShotId(shotId);

    private void OnShotImpact(ShotResolver.ShotImpactEvent evt)
    {
        if (evt.Applied && ConfirmHitscanImpacts)
        {
            LocalHitConfirmed?.Invoke(evt.Destroyed);
            PulseHit?.Invoke(evt.Destroyed);
        }

        if (_vfx == null)
            return;
        bool pellets = evt.PelletCount > 1;
        Godot.Color accent = CombatVfx.AccentForWeapon(evt.WeaponId);
        if (evt.PelletIndex == 0)
            _vfx.SpawnMuzzle(evt.Origin, evt.Direction, accent, pellets ? 0.95f : 1.1f);
        _vfx.SpawnTracer(evt.Origin, evt.Point, accent, pellets ? 0.034f : 0.06f);
        if (!evt.DidHit)
            return;
        _vfx.SpawnImpact(evt.Point, evt.Normal, evt.Surface, StrengthFor(evt.DamageType), pellets ? 2 : -1);
    }

    private void OnProjectileImpact(ProjectilePool.ProjectileImpactEvent evt)
    {
        if (evt.DamageResult.Applied && (IsLocalSourcePeer == null || IsLocalSourcePeer(evt.SourcePeerId)))
        {
            LocalHitConfirmed?.Invoke(evt.DamageResult.Destroyed);
            PulseHit?.Invoke(evt.DamageResult.Destroyed);
        }
        ReplayProjectileImpact(evt.ImpactPoint, evt.Direction, evt.DamageResult.Surface);
    }

    private void OnBlastResolved(ProjectilePool.BlastResolvedEvent evt)
    {
        ReplayBlast(evt.Origin);
    }

    private void OnProjectileLaunched(ProjectilePool.ProjectileLaunchedEvent evt)
    {
        if (_vfx == null)
            return;
        _vfx.SpawnMuzzle(evt.MuzzleOrigin, evt.Direction, CombatVfx.AccentForWeapon(evt.WeaponId), 1.2f);
    }

    private static float StrengthFor(DamageType type) => type switch
    {
        DamageType.Explosive => 1.7f,
        DamageType.Pellet => 0.8f,
        DamageType.Crush => 1.4f,
        _ => 1.0f
    };
}
