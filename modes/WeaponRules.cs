using System;

/// <summary>
/// Pure weapon catalog/rules and per-holder runtime state for the PAIN TAXI weapon slice.
/// No Godot nodes, no physics queries, no damage side effects.
///
/// API for callers:
/// - Use <see cref="WeaponRules.CanonicalId"/> / <see cref="WeaponRules.IsKnown"/> to normalize saved/pickup IDs.
/// - Use <see cref="WeaponRules.Resolve"/> to get an immutable <see cref="ResolvedWeaponStats"/> snapshot for a weapon+tier.
/// - Create one <see cref="WeaponRuntime"/> per weapon holder (handheld slot or gadget slot), call <see cref="WeaponRuntime.Equip"/>,
///   then each frame/tick call <see cref="WeaponRuntime.Tick"/> and feed trigger state to <see cref="WeaponRuntime.TryConsumeShot"/>.
/// - Use <see cref="WeaponRules.DamageFalloffMultiplier"/> / <see cref="WeaponRules.BlastFalloffMultiplier"/> for distance-based damage.
/// </summary>
public static class WeaponRules
{
    public static string CanonicalId(string id) => WeaponCatalog.CanonicalId(id);

    public static bool IsKnown(string id) => WeaponCatalog.IsKnown(id);

    public static ResolvedWeaponStats Resolve(string id, int tier)
    {
        string canonical = CanonicalId(id);
        int clampedTier = tier >= 2 ? 2 : 1;
        bool mk2 = clampedTier == 2;

        return canonical switch
        {
            WeaponCatalog.RattleMg => new ResolvedWeaponStats
            {
                Id = WeaponCatalog.RattleMg,
                DisplayName = "RATTLE CAN",
                ShortLabel = "RATTLE CAN",
                WieldStyle = WeaponWieldStyle.Handheld,
                FireMode = WeaponFireMode.Hitscan,
                DamageType = DamageType.Ballistic,
                Automatic = true,
                FireIntervalSeconds = 0.1f, // 10 rounds/s
                ReloadSeconds = mk2 ? 1.5f : 1.65f, // full reload; Mk.II -0.15s
                MagazineSize = mk2 ? 48 : 36, // Mk.II +12 magazine
                ReserveAmmo = 72,
                RangeMeters = 55.0f,
                FalloffStartMeters = 28.0f,
                FalloffEndMeters = 55.0f,
                MinimumFalloff = 0.60f,
                DirectDamage = 6,
                PelletCount = 1,
                PelletDamage = 6,
                SpreadDegrees = 0.55f, // still/base; caller may use 1.25 moving
                BloomPerShotDegrees = 0.12f,
                MaxSpreadDegrees = 2.4f,
                SpreadRecoveryDegreesPerSecond = 7.0f,
                Impulse = 0.25f,
                Tier = clampedTier,
            },
            WeaponCatalog.ProblemRpg => new ResolvedWeaponStats
            {
                Id = WeaponCatalog.ProblemRpg,
                DisplayName = "PROBLEM SOLVER",
                ShortLabel = "PROBLEM SOLVER",
                WieldStyle = WeaponWieldStyle.Handheld,
                FireMode = WeaponFireMode.Projectile,
                DamageType = DamageType.Explosive,
                Automatic = false,
                FireIntervalSeconds = 1.75f,
                ReloadSeconds = 1.75f,
                MagazineSize = 1,
                ReserveAmmo = mk2 ? 3 : 2, // Mk.II +1 reserve
                RangeMeters = 120.0f,
                DirectDamage = 95,
                PelletCount = 1,
                PelletDamage = 95,
                BlastRadiusMeters = 5.5f,
                BlastCenterDamage = 55,
                BlastEdgeDamage = 20,
                SelfDamageScale = 0.35f,
                ProjectileSpeed = 34.0f,
                ProjectileLifetimeSeconds = 3.2f,
                ArmingSeconds = 0.12f,
                Impulse = 9.0f,
                Tier = clampedTier,
            },
            WeaponCatalog.SideFlak => new ResolvedWeaponStats
            {
                Id = WeaponCatalog.SideFlak,
                DisplayName = "CURBSIDE SPECIAL",
                ShortLabel = "CURBSIDE SPECIAL",
                WieldStyle = WeaponWieldStyle.Handheld,
                FireMode = WeaponFireMode.Hitscan,
                DamageType = DamageType.Pellet,
                Automatic = false,
                FireIntervalSeconds = 0.75f, // pump action
                ReloadSeconds = 0.38f, // per shell
                MagazineSize = mk2 ? 9 : 6, // Mk.II 9 magazine
                ReserveAmmo = 12,
                RangeMeters = 22.0f,
                FalloffStartMeters = 8.0f,
                FalloffEndMeters = 22.0f,
                MinimumFalloff = 0.25f,
                DirectDamage = 9,
                PelletCount = 8,
                PelletDamage = 9,
                SpreadDegrees = 3.8f, // stationary base; hip 5.0
                MaxSpreadDegrees = 5.0f,
                Impulse = 1.5f, // per pellet contribution; full blast up to ~12 m/s
                Tier = clampedTier,
            },
            WeaponCatalog.PinballGl => new ResolvedWeaponStats
            {
                Id = WeaponCatalog.PinballGl,
                DisplayName = "PINBALL",
                ShortLabel = "PINBALL",
                WieldStyle = WeaponWieldStyle.Handheld,
                FireMode = WeaponFireMode.Lobbed,
                DamageType = DamageType.Explosive,
                Automatic = false,
                FireIntervalSeconds = 0.95f,
                ReloadSeconds = 2.0f,
                MagazineSize = 4,
                ReserveAmmo = mk2 ? 5 : 4, // Mk.II +1 reserve
                RangeMeters = 40.0f,
                DirectDamage = 65,
                PelletCount = 1,
                PelletDamage = 65,
                BlastRadiusMeters = mk2 ? 5.0f : 4.5f, // Mk.II +0.5m blast radius
                BlastCenterDamage = 65,
                BlastEdgeDamage = 20,
                SelfDamageScale = 1.0f,
                ProjectileSpeed = 24.0f,
                ProjectileLifetimeSeconds = 1.5f, // fuse
                Tier = clampedTier,
            },
            WeaponCatalog.MagnetHarpoon => new ResolvedWeaponStats
            {
                Id = WeaponCatalog.MagnetHarpoon,
                DisplayName = "BOUNTY HOOK",
                ShortLabel = "HARPOON",
                WieldStyle = WeaponWieldStyle.Handheld,
                FireMode = WeaponFireMode.Projectile,
                DamageType = DamageType.Ballistic,
                Automatic = false,
                FireIntervalSeconds = 0.85f,
                ReloadSeconds = 1.6f,
                MagazineSize = mk2 ? 4 : 3,
                ReserveAmmo = 0,
                RangeMeters = 32.0f,
                DirectDamage = mk2 ? 35 : 25,
                PelletCount = 1,
                PelletDamage = mk2 ? 35 : 25,
                ProjectileSpeed = 60.0f,
                ProjectileLifetimeSeconds = 1.0f,
                Impulse = 2.0f,
                Tier = clampedTier,
            },
            WeaponCatalog.EmpHorn => new ResolvedWeaponStats
            {
                Id = WeaponCatalog.EmpHorn,
                DisplayName = "EMP HORN",
                ShortLabel = "EMP HORN",
                WieldStyle = WeaponWieldStyle.CabGadget,
                FireMode = WeaponFireMode.Pulse,
                DamageType = DamageType.Shock,
                Automatic = false,
                FireIntervalSeconds = 2.4f,
                ReloadSeconds = 0.0f,
                MagazineSize = mk2 ? 4 : 3,
                ReserveAmmo = 0,
                RangeMeters = mk2 ? 14.0f : 11.0f,
                DirectDamage = mk2 ? 35 : 30,
                PelletCount = 1,
                PelletDamage = mk2 ? 35 : 30,
                BlastRadiusMeters = mk2 ? 14.0f : 11.0f,
                BlastCenterDamage = mk2 ? 35 : 30,
                BlastEdgeDamage = mk2 ? 35 : 30,
                Tier = clampedTier,
            },
            WeaponCatalog.OilSlick => new ResolvedWeaponStats
            {
                Id = WeaponCatalog.OilSlick,
                DisplayName = "OIL SLICK DROPPER",
                ShortLabel = "OIL SLICK",
                WieldStyle = WeaponWieldStyle.CabGadget,
                FireMode = WeaponFireMode.Deployable,
                DamageType = DamageType.Crush,
                Automatic = false,
                FireIntervalSeconds = 0.75f,
                ReloadSeconds = 0.0f,
                MagazineSize = mk2 ? 6 : 4,
                ReserveAmmo = 0,
                RangeMeters = mk2 ? 4.4f : 3.2f,
                DirectDamage = mk2 ? 25 : 20,
                PelletCount = 1,
                PelletDamage = mk2 ? 25 : 20,
                BlastRadiusMeters = mk2 ? 4.4f : 3.2f,
                Tier = clampedTier,
            },
            WeaponCatalog.EmpShunt => new ResolvedWeaponStats
            {
                Id = WeaponCatalog.EmpShunt,
                DisplayName = "EMP SHUNT",
                ShortLabel = "EMP SHUNT",
                WieldStyle = WeaponWieldStyle.CabGadget,
                FireMode = WeaponFireMode.Pulse,
                DamageType = DamageType.Shock,
                Automatic = false,
                FireIntervalSeconds = 0.0f,
                ReloadSeconds = 0.0f,
                MagazineSize = 1,
                ReserveAmmo = 0,
                RangeMeters = 8.5f,
                DirectDamage = 25,
                PelletCount = 1,
                PelletDamage = 25,
                BlastRadiusMeters = 8.5f,
                BlastCenterDamage = 25,
                BlastEdgeDamage = 25,
                Tier = 1,
            },
            _ => null,
        };
    }

    /// <summary>
    /// Linear distance falloff. Returns 1 at/before start, MinimumFalloff at/after end.
    /// Used by Rattle Can (28-55m to 60%) and Curbside Special (8-22m to 25%).
    /// </summary>
    public static float DamageFalloffMultiplier(float distanceMeters, float startMeters, float endMeters, float minimumFalloff)
    {
        if (distanceMeters <= startMeters)
            return 1.0f;
        if (distanceMeters >= endMeters)
            return minimumFalloff;
        if (endMeters <= startMeters)
            return minimumFalloff;

        float t = (distanceMeters - startMeters) / (endMeters - startMeters);
        return 1.0f + (minimumFalloff - 1.0f) * t;
    }

    /// <summary>
    /// Blast falloff: 1.0 at center down to edgeRatio at edge, with a t^1.5 curve.
    /// edgeRatio is derived from BlastEdgeDamage/BlastCenterDamage when needed.
    /// </summary>
    public static float BlastFalloffMultiplier(float distanceMeters, float radiusMeters, float edgeRatio = 0.2f)
    {
        if (radiusMeters <= 0.0f)
            return distanceMeters <= 0.0f ? 1.0f : 0.0f;
        if (distanceMeters <= 0.0f)
            return 1.0f;
        if (distanceMeters >= radiusMeters)
            return 0.0f;

        float t = distanceMeters / radiusMeters;
        float curved = (float)Math.Pow(t, 1.5);
        return 1.0f + (edgeRatio - 1.0f) * curved;
    }

    public static int ComputeBlastDamage(ResolvedWeaponStats stats, float distanceMeters)
    {
        if (stats.BlastRadiusMeters <= 0.0f)
            return 0;
        if (distanceMeters > stats.BlastRadiusMeters)
            return 0;

        float edgeRatio = stats.BlastCenterDamage > 0
            ? (float)stats.BlastEdgeDamage / stats.BlastCenterDamage
            : 0.0f;
        float mult = BlastFalloffMultiplier(distanceMeters, stats.BlastRadiusMeters, edgeRatio);
        return (int)MathF.Round(stats.BlastCenterDamage * mult);
    }

    public static int ComputeDirectDamage(ResolvedWeaponStats stats, float distanceMeters)
    {
        float mult = DamageFalloffMultiplier(distanceMeters, stats.FalloffStartMeters, stats.FalloffEndMeters, stats.MinimumFalloff);
        return (int)MathF.Round(stats.DirectDamage * mult);
    }
}

/// <summary>
/// Per-holder mutable weapon state. Owns magazine/reserve/cooldown/reload/spread only.
/// Callers own input, timing source, and actual shot spawning.
/// </summary>
public sealed class WeaponRuntime
{
    private const float TimingEpsilon = 0.0001f;

    public ResolvedWeaponStats Stats { get; private set; } = new ResolvedWeaponStats();
    public int Magazine { get; private set; }
    public int Reserve { get; private set; }
    public float CooldownRemainingSeconds { get; private set; }
    public float ReloadRemainingSeconds { get; private set; }
    public bool IsReloading { get; private set; }
    public float BloomDegrees { get; private set; }
    public bool TriggerWasHeld { get; private set; }
    public bool TriggerIsHeld { get; private set; }

    public bool IsEquipped => !string.IsNullOrEmpty(Stats.Id);
    public bool IsEmpty => Magazine <= 0 && Reserve <= 0;
    public bool IsMagazineEmpty => Magazine <= 0;
    public bool CanFireNow => IsEquipped && !IsReloading && CooldownRemainingSeconds <= TimingEpsilon && Magazine > 0;

    public void Equip(ResolvedWeaponStats stats)
    {
        Stats = stats ?? new ResolvedWeaponStats();
        Magazine = Math.Max(0, Stats.MagazineSize);
        Reserve = Math.Max(0, Stats.ReserveAmmo);
        CooldownRemainingSeconds = 0.0f;
        ReloadRemainingSeconds = 0.0f;
        IsReloading = false;
        BloomDegrees = 0.0f;
        TriggerWasHeld = false;
        TriggerIsHeld = false;
    }

    /// <summary>Mirrors an authority-side refill/purchase or network packet into the runtime.</summary>
    public void SyncAmmoState(int magazine, int reserve)
    {
        if (!IsEquipped)
            return;
        Magazine = Math.Clamp(magazine, 0, Math.Max(0, Stats.MagazineSize));
        Reserve = Math.Max(0, reserve);
        if (IsReloading && Magazine >= Stats.MagazineSize)
        {
            IsReloading = false;
            ReloadRemainingSeconds = 0.0f;
        }
    }

    /// <summary>Advances cooldown, reload, and spread recovery. Call once per frame/tick.</summary>
    public void Tick(float deltaSeconds)
    {
        if (deltaSeconds <= 0.0f || !IsEquipped)
            return;

        if (CooldownRemainingSeconds > 0.0f)
            CooldownRemainingSeconds = Math.Max(0.0f, CooldownRemainingSeconds - deltaSeconds);

        // Spread recovers after the trigger is released; firing itself should not
        // erase the bloom it just accumulated.
        if (!TriggerIsHeld && BloomDegrees > 0.0f && Stats.SpreadRecoveryDegreesPerSecond > 0.0f)
            BloomDegrees = Math.Max(0.0f, BloomDegrees - Stats.SpreadRecoveryDegreesPerSecond * deltaSeconds);

        if (IsReloading)
        {
            ReloadRemainingSeconds -= deltaSeconds;
            if (ReloadRemainingSeconds <= TimingEpsilon)
                CompleteReloadStep();
            return;
        }

        // Auto-reload on empty magazine when reserve is available.
        if (Magazine <= 0 && Reserve > 0)
            TryStartReload(manual: false);
    }

    /// <summary>
    /// Consumes one trigger attempt. Returns true when a shot/launch/use should be emitted.
    /// Handles edge detection (semi-auto), automatic hold fire, cooldown, empty auto-reload,
    /// and shell-by-shell reload interruption.
    /// </summary>
    public bool TryConsumeShot(bool triggerPressed, bool triggerHeld)
    {
        if (!IsEquipped)
        {
            TriggerWasHeld = triggerHeld;
            TriggerIsHeld = false;
            return false;
        }

        // Callers pass raw pressed state plus their held-fire signal. A held-only
        // signal can continue automatic fire, while a fresh down/release pair is
        // required for semi-auto. This also lets a shell reload be interrupted by
        // a new trigger pull without an OS repeat being mistaken for a fresh edge.
        bool triggerEdge = triggerPressed && (!TriggerWasHeld || !triggerHeld);
        TriggerWasHeld = triggerPressed && triggerHeld;

        bool wantsFire = Stats.Automatic ? (triggerHeld || triggerPressed) : triggerEdge;
        TriggerIsHeld = Stats.Automatic ? (triggerHeld || triggerPressed) : (triggerPressed && triggerHeld);

        if (!wantsFire)
        {
            // Auto-reload when magazine is empty and player isn't actively trying to fire a blocked shell reload.
            if (Magazine <= 0 && Reserve > 0 && !IsReloading)
                TryStartReload(manual: false);
            return false;
        }

        // Firing interrupts shell-by-shell reload if we still have a round chambered.
        bool interruptedShellReload = false;
        if (IsReloading && UsesShellByShellReload() && Magazine > 0)
        {
            InterruptReload();
            interruptedShellReload = true;
        }

        if (IsReloading || CooldownRemainingSeconds > TimingEpsilon)
            return false;

        if (Magazine <= 0)
        {
            if (Reserve > 0)
                TryStartReload(manual: false);
            return false;
        }

        Magazine -= 1;
        CooldownRemainingSeconds = Math.Max(0.0f, Stats.FireIntervalSeconds);
        BloomDegrees = Math.Min(MaxBloomDegrees(), BloomDegrees + Math.Max(0.0f, Stats.BloomPerShotDegrees));

        // Auto-reload after firing the last round/chamber where appropriate.
        if (Magazine <= 0 && Reserve > 0 && !interruptedShellReload)
            TryStartReload(manual: false);

        return true;
    }

    /// <summary>
    /// Updates held-fire presentation between explicit trigger requests without
    /// consuming a round. CombatDirector calls this each tick so automatic bloom
    /// holds while the trigger is down and the next StanceController request is
    /// treated as a fresh edge.
    /// </summary>
    public void UpdateHeldState(bool held)
    {
        TriggerWasHeld = false;
        TriggerIsHeld = held;
        if (!held && Magazine <= 0 && Reserve > 0 && !IsReloading)
            TryStartReload(manual: false);
    }

    /// <summary>Starts a reload if possible. Manual reload is allowed when magazine is not full.</summary>
    public bool TryStartReload(bool manual = true)
    {
        if (!IsEquipped || IsReloading)
            return false;
        if (Reserve <= 0 || Magazine >= Stats.MagazineSize)
            return false;
        if (Stats.ReloadSeconds <= 0.0f)
        {
            // Gadgets/instant-reload weapons: refill immediately.
            int needed = Stats.MagazineSize - Magazine;
            int move = Math.Min(needed, Reserve);
            Magazine += move;
            Reserve -= move;
            return move > 0;
        }

        IsReloading = true;
        ReloadRemainingSeconds = Stats.ReloadSeconds;
        return true;
    }

    /// <summary>Interrupts an in-progress reload. Shell-by-shell reload keeps rounds already loaded.</summary>
    public void InterruptReload()
    {
        if (!IsReloading)
            return;
        IsReloading = false;
        ReloadRemainingSeconds = 0.0f;
    }

    /// <summary>Current spread including bloom. Caller passes the base spread (e.g. still/moving stance).</summary>
    public float CurrentSpreadDegrees(float baseSpreadDegrees)
    {
        float max = Stats.MaxSpreadDegrees > 0.0f ? Stats.MaxSpreadDegrees : baseSpreadDegrees;
        float spread = baseSpreadDegrees + BloomDegrees;
        if (spread < baseSpreadDegrees) spread = baseSpreadDegrees;
        if (spread > max) spread = max;
        return spread;
    }

    public float DamageFalloffMultiplier(float distanceMeters)
        => WeaponRules.DamageFalloffMultiplier(distanceMeters, Stats.FalloffStartMeters, Stats.FalloffEndMeters, Stats.MinimumFalloff);

    public int ComputeDirectDamage(float distanceMeters)
        => WeaponRules.ComputeDirectDamage(Stats, distanceMeters);

    public int ComputeBlastDamage(float distanceMeters)
        => WeaponRules.ComputeBlastDamage(Stats, distanceMeters);

    private void CompleteReloadStep()
    {
        if (Reserve <= 0)
        {
            IsReloading = false;
            ReloadRemainingSeconds = 0.0f;
            return;
        }

        if (UsesShellByShellReload())
        {
            Magazine += 1;
            Reserve -= 1;
            if (Magazine < Stats.MagazineSize && Reserve > 0)
            {
                ReloadRemainingSeconds = Stats.ReloadSeconds;
                return;
            }

            IsReloading = false;
            ReloadRemainingSeconds = 0.0f;
            return;
        }

        int needed = Math.Max(0, Stats.MagazineSize - Magazine);
        int move = Math.Min(needed, Reserve);
        Magazine += move;
        Reserve -= move;
        IsReloading = false;
        ReloadRemainingSeconds = 0.0f;
    }

    private bool UsesShellByShellReload()
        => string.Equals(Stats.Id, WeaponCatalog.SideFlak, StringComparison.Ordinal);

    private float MaxBloomDegrees()
    {
        if (Stats.MaxSpreadDegrees <= 0.0f)
            return float.MaxValue;
        // Bloom is the extra spread above base; cap by max-base.
        float baseSpread = Stats.SpreadDegrees;
        float maxExtra = Stats.MaxSpreadDegrees - baseSpread;
        return maxExtra < 0.0f ? 0.0f : maxExtra;
    }
}
