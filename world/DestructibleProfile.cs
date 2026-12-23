using Godot;
using System;
using System.Collections.Generic;

/// <summary>How a destructible claims its <see cref="IDamageReceiver.DamageRootId"/>.</summary>
public enum DamageRootPolicy
{
    /// <summary>The owning world assigns one fresh root per placement.</summary>
    UniquePerProp,
    /// <summary>A T3 structure part: fresh root, but counted against the structure-part blast cap.</summary>
    StructurePart,
    /// <summary>The parent supplies the root (for example a shared building chunk root).</summary>
    Explicit
}

/// <summary>
/// Immutable authored description of one breakable object type: material response,
/// tier, health, stage thresholds, respawn and debris budget. Instances are shared
/// by every placement of the same prop; runtime state lives in DestructibleProp.
/// </summary>
public sealed class DestructibleProfile
{
    private static readonly Dictionary<string, DestructibleProfile> Registry = new(StringComparer.Ordinal);
    private readonly float[] _stageThresholds;

    public string Id { get; }
    public CombatSurface Surface { get; }
    /// <summary>Optional second material for compound props (glass in a metal frame).</summary>
    public CombatSurface SecondarySurface { get; }
    public CombatSurface DebrisSurface { get; }
    public int Tier { get; }
    public int MaxHealth { get; }
    public float RespawnSeconds { get; }
    public int FragmentCount { get; }
    public float SizeRadius { get; }
    public string LootTag { get; }
    public DamageRootPolicy RootPolicy { get; }

    public bool HasLoot => !string.IsNullOrEmpty(LootTag);
    public bool IsStructurePart => RootPolicy == DamageRootPolicy.StructurePart || Tier >= 3;
    /// <summary>One intact stage plus one stage per threshold, capped at four.</summary>
    public int StageCount => _stageThresholds.Length + 1;
    /// <summary>Descending health fractions at which the next stage begins.</summary>
    public ReadOnlySpan<float> StageThresholds => _stageThresholds;

    public DestructibleProfile(
        string id,
        CombatSurface surface,
        int tier,
        int maxHealth,
        float[] stageThresholds = null,
        float respawnSeconds = 0f,
        int fragmentCount = 4,
        CombatSurface secondarySurface = CombatSurface.Generic,
        float sizeRadius = 0.5f,
        string lootTag = "",
        DamageRootPolicy rootPolicy = DamageRootPolicy.UniquePerProp,
        CombatSurface? debrisSurface = null)
    {
        Id = string.IsNullOrWhiteSpace(id) ? "generic" : id.Trim();
        Surface = surface;
        SecondarySurface = secondarySurface;
        DebrisSurface = debrisSurface ?? surface;
        Tier = Mathf.Clamp(tier, 1, 3);
        MaxHealth = Mathf.Max(1, maxHealth);
        RespawnSeconds = Mathf.Max(0f, respawnSeconds);
        FragmentCount = Mathf.Clamp(fragmentCount, 0, 12);
        SizeRadius = Mathf.Max(0.05f, sizeRadius);
        LootTag = lootTag ?? string.Empty;
        RootPolicy = rootPolicy;
        _stageThresholds = NormalizeThresholds(stageThresholds);
    }

    /// <summary>Stage index for a health value; the last stage is also the broken look.</summary>
    public int ComputeStage(int health)
    {
        if (health <= 0)
            return StageCount - 1;

        float fraction = Mathf.Clamp(health / (float)MaxHealth, 0f, 1f);
        int stage = 0;
        for (int i = 0; i < _stageThresholds.Length; i++)
        {
            if (fraction > _stageThresholds[i])
                break;
            stage = i + 1;
        }
        return Mathf.Min(stage, StageCount - 1);
    }

    /// <summary>Material response for this prop, taking the stronger of both surfaces.</summary>
    public float EffectiveMultiplier(DamageType type)
    {
        float primary = MaterialMultiplier(Surface, type);
        if (SecondarySurface == CombatSurface.Generic || SecondarySurface == Surface)
            return primary;
        return Mathf.Max(primary, MaterialMultiplier(SecondarySurface, type));
    }

    /// <summary>
    /// Pure material table from the weapon design: ballistic/pellet share a row,
    /// explosive, crush/ram and shock each have their own. Fall uses the crush row.
    /// </summary>
    public static float MaterialMultiplier(CombatSurface surface, DamageType type)
    {
        float ballistic;
        float explosive;
        float crush;
        float shock;
        switch (surface)
        {
            case CombatSurface.Glass:
                ballistic = 1.50f; explosive = 2.50f; crush = 2.00f; shock = 0.00f; break;
            case CombatSurface.Wood:
                ballistic = 1.00f; explosive = 1.50f; crush = 1.00f; shock = 0.00f; break;
            case CombatSurface.SheetMetal:
                ballistic = 0.60f; explosive = 1.25f; crush = 1.00f; shock = 0.00f; break;
            case CombatSurface.Steel:
                ballistic = 0.50f; explosive = 1.20f; crush = 0.80f; shock = 0.00f; break;
            case CombatSurface.Concrete:
                ballistic = 0.35f; explosive = 1.00f; crush = 0.60f; shock = 0.00f; break;
            case CombatSurface.VehicleHull:
                ballistic = 1.00f; explosive = 1.00f; crush = 0.75f; shock = 0.00f; break;
            case CombatSurface.Electronics:
                ballistic = 0.70f; explosive = 1.50f; crush = 0.50f; shock = 2.00f; break;
            case CombatSurface.Flesh:
                ballistic = 1.00f; explosive = 1.00f; crush = 1.00f; shock = 0.00f; break;
            default:
                ballistic = 1.00f; explosive = 1.00f; crush = 1.00f; shock = 1.00f; break;
        }

        return type switch
        {
            DamageType.Ballistic or DamageType.Pellet => ballistic,
            DamageType.Explosive => explosive,
            DamageType.Crush or DamageType.Fall => crush,
            DamageType.Shock => shock,
            _ => 1.0f
        };
    }

    public static DestructibleProfile Get(string id) =>
        !string.IsNullOrEmpty(id) && Registry.TryGetValue(id, out DestructibleProfile profile) ? profile : null;

    public static bool TryGet(string id, out DestructibleProfile profile)
    {
        profile = null;
        return !string.IsNullOrEmpty(id) && Registry.TryGetValue(id, out profile);
    }

    public static IReadOnlyCollection<DestructibleProfile> All => Registry.Values;

    private static DestructibleProfile Register(DestructibleProfile profile)
    {
        Registry[profile.Id] = profile;
        return profile;
    }

    private static float[] NormalizeThresholds(float[] thresholds)
    {
        if (thresholds == null || thresholds.Length == 0)
            return Array.Empty<float>();

        var kept = new List<float>(thresholds.Length);
        foreach (float threshold in thresholds)
        {
            if (threshold > 0f && threshold < 1f)
                kept.Add(threshold);
        }
        kept.Sort();
        kept.Reverse();
        if (kept.Count > 3)
            kept.RemoveRange(3, kept.Count - 3);
        return kept.ToArray();
    }

    // Authored street set. T1 props are cheap and respawn on a timer; T2 fixtures
    // change shape; T3 structure parts reset with their chunk.
    public static DestructibleProfile Hydrant { get; } = Register(new DestructibleProfile(
        "hydrant", CombatSurface.SheetMetal, 1, 20, respawnSeconds: 30f, fragmentCount: 5, sizeRadius: 0.30f));

    public static DestructibleProfile CafeTable { get; } = Register(new DestructibleProfile(
        "cafe_table", CombatSurface.Wood, 2, 60, new[] { 0.5f }, respawnSeconds: 40f, fragmentCount: 6, sizeRadius: 0.60f));

    public static DestructibleProfile CafeChair { get; } = Register(new DestructibleProfile(
        "cafe_chair", CombatSurface.Wood, 1, 14, respawnSeconds: 30f, fragmentCount: 4, sizeRadius: 0.30f));

    public static DestructibleProfile ShopWindow { get; } = Register(new DestructibleProfile(
        "shop_window", CombatSurface.Glass, 1, 18, respawnSeconds: 35f, fragmentCount: 6,
        secondarySurface: CombatSurface.SheetMetal, sizeRadius: 0.90f));

    public static DestructibleProfile NeonSign { get; } = Register(new DestructibleProfile(
        "neon_sign", CombatSurface.SheetMetal, 2, 55, new[] { 0.5f }, respawnSeconds: 40f, fragmentCount: 6,
        secondarySurface: CombatSurface.Electronics, sizeRadius: 0.70f, debrisSurface: CombatSurface.Electronics));

    public static DestructibleProfile Crate { get; } = Register(new DestructibleProfile(
        "crate", CombatSurface.Wood, 1, 24, respawnSeconds: 25f, fragmentCount: 5, sizeRadius: 0.40f,
        lootTag: "weapon_crate"));

    public static DestructibleProfile PickupCase { get; } = Register(new DestructibleProfile(
        "pickup_case", CombatSurface.SheetMetal, 1, 20, respawnSeconds: 25f, fragmentCount: 5, sizeRadius: 0.35f,
        lootTag: "pickup"));

    public static DestructibleProfile StreetLamp { get; } = Register(new DestructibleProfile(
        "street_lamp", CombatSurface.Steel, 2, 90, new[] { 0.66f, 0.33f }, respawnSeconds: 45f, fragmentCount: 7,
        secondarySurface: CombatSurface.Electronics, sizeRadius: 0.50f));

    public static DestructibleProfile Planter { get; } = Register(new DestructibleProfile(
        "planter", CombatSurface.Concrete, 1, 26, respawnSeconds: 35f, fragmentCount: 4, sizeRadius: 0.50f));

    public static DestructibleProfile Awning { get; } = Register(new DestructibleProfile(
        "awning", CombatSurface.SheetMetal, 2, 70, new[] { 0.5f }, respawnSeconds: 40f, fragmentCount: 6, sizeRadius: 1.20f));

    public static DestructibleProfile ParkedCar { get; } = Register(new DestructibleProfile(
        "parked_car", CombatSurface.VehicleHull, 2, 120, new[] { 0.5f }, fragmentCount: 8, sizeRadius: 2.20f));

    public static DestructibleProfile Storefront { get; } = Register(new DestructibleProfile(
        "storefront", CombatSurface.Concrete, 3, 300, new[] { 0.75f, 0.5f, 0.25f }, fragmentCount: 10,
        secondarySurface: CombatSurface.Glass, sizeRadius: 4.00f, rootPolicy: DamageRootPolicy.StructurePart));

    public static DestructibleProfile BuildingFacade { get; } = Register(new DestructibleProfile(
        "building_facade", CombatSurface.Concrete, 3, 520, new[] { 0.75f, 0.5f, 0.25f }, fragmentCount: 12,
        secondarySurface: CombatSurface.Steel, sizeRadius: 5.00f, rootPolicy: DamageRootPolicy.StructurePart));

    public static DestructibleProfile NewsBox { get; } = Register(new DestructibleProfile(
        "news_box", CombatSurface.SheetMetal, 1, 16, respawnSeconds: 30f, fragmentCount: 4, sizeRadius: 0.30f));

    public static DestructibleProfile GlassPane { get; } = Register(new DestructibleProfile(
        "glass_pane", CombatSurface.Glass, 1, 12, respawnSeconds: 35f, fragmentCount: 6, sizeRadius: 0.80f));

    public static DestructibleProfile TestTarget { get; } = Register(new DestructibleProfile(
        "test_target", CombatSurface.Wood, 1, 10, fragmentCount: 3, sizeRadius: 0.40f));
}
