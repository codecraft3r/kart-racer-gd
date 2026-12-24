using Godot;

/// <summary>Four authored vehicle destruction stages, shared by cab and Crown Victoria visuals.</summary>
public enum VehicleDestructionStage
{
    Intact = 0,
    Cracked = 1,
    Stripped = 2,
    Wrecked = 3
}

/// <summary>
/// Cab part bits, kept identical to CabDamage's mask (bits 1..11) so the same
/// event can drive the standard coachwork and be mapped onto Crown parts.
/// </summary>
[System.Flags]
public enum VehicleDamagePart
{
    None = 0,
    FrontBumper = 1 << 1,
    RearBumper = 1 << 2,
    Hood = 1 << 3,
    Trunk = 1 << 4,
    LeftDoor = 1 << 5,   // -X, driver side on the standard cab
    RightDoor = 1 << 6,  // +X
    RoofSign = 1 << 7,
    Windshield = 1 << 8,
    RearGlass = 1 << 9,
    LeftGlass = 1 << 10,
    RightGlass = 1 << 11,
    All = FrontBumper | RearBumper | Hood | Trunk | LeftDoor | RightDoor
        | RoofSign | Windshield | RearGlass | LeftGlass | RightGlass
}

/// <summary>Coarse kart-local region of a weapon impact.</summary>
public enum VehicleImpactZone
{
    Front,
    Rear,
    Left,
    Right,
    Roof
}

/// <summary>One candidate weapon hit. Hull values are optional (zero disables the hull term).</summary>
public struct VehicleDamageInput
{
    public Vector3 LocalImpactPoint;
    public DamageType Type;
    public int AppliedDamage;
    public int RemainingHull;
    public int MaxHull;
}

/// <summary>Deterministic result of one accepted hit. No nodes, no allocations.</summary>
public readonly struct VehicleDamageEvent
{
    public bool Accepted { get; init; }
    public bool StunnedOnly { get; init; }
    public VehicleDestructionStage PreviousStage { get; init; }
    public VehicleDestructionStage Stage { get; init; }
    public VehicleDamagePart NewParts { get; init; }
    public Vector4 DentDelta { get; init; }
    public int VisualDamage { get; init; }
    public VehicleImpactZone Zone { get; init; }

    public bool StageChanged => Stage != PreviousStage;
}

/// <summary>Read-only view exposed by Kart and the Crown visual for HUD and probes.</summary>
public readonly struct VehicleDestructionSnapshot
{
    public VehicleDestructionStage Stage { get; init; }
    public int CumulativeVisualDamage { get; init; }
    public VehicleDamagePart LostParts { get; init; }
    public Vector4 Dents { get; init; }

    public bool IsWrecked => Stage == VehicleDestructionStage.Wrecked;
}

/// <summary>
/// Pure staged vehicle damage state. It owns no nodes and never touches health:
/// callers pass only damage that the authoritative damage path actually applied,
/// and the helper decides which authored visual parts and dents advance.
/// </summary>
public sealed class VehicleDestruction
{
    public const int PartMask = 0xFFE;
    public const int MaxCumulativeVisualDamage = 999;
    public const int MaxVisualDamagePerHit = 160;

    /// <summary>Hull fractions at which stages 1, 2 and 3 begin.</summary>
    public static readonly float[] HullStageThresholds = { 0.75f, 0.45f, 0.15f };

    /// <summary>Cumulative visual damage at which stages 1, 2 and 3 begin.</summary>
    public static readonly int[] VisualStageThresholds = { 20, 55, 100 };

    // Index 0 unused. Glass breaks earliest, the roof sign is next, body panels last.
    private static readonly int[] PartStressThresholds = { 0, 100, 100, 100, 100, 100, 100, 80, 60, 60, 60, 60 };

    private readonly int[] _stress = new int[12];
    private VehicleDestructionStage _stage;
    private int _cumulativeVisualDamage;
    private VehicleDamagePart _lostParts;
    private Vector4 _dents;

    public VehicleDestructionStage Stage => _stage;
    public int CumulativeVisualDamage => _cumulativeVisualDamage;
    public VehicleDamagePart LostParts => _lostParts;
    public Vector4 Dents => _dents;
    public VehicleDamageEvent LastEvent { get; private set; }

    public VehicleDestructionSnapshot Snapshot => new()
    {
        Stage = _stage,
        CumulativeVisualDamage = _cumulativeVisualDamage,
        LostParts = _lostParts,
        Dents = _dents
    };

    public void Reset()
    {
        _stage = VehicleDestructionStage.Intact;
        _cumulativeVisualDamage = 0;
        _lostParts = VehicleDamagePart.None;
        _dents = default;
        LastEvent = default;
        System.Array.Clear(_stress);
    }

    /// <summary>
    /// Applies one already-applied weapon hit. Rejected hits (zero/negative damage or a
    /// non-finite point) mutate nothing. Shock is accepted but only reports a stun.
    /// </summary>
    public VehicleDamageEvent Apply(in VehicleDamageInput input)
    {
        VehicleDamageEvent blank = new()
        {
            PreviousStage = _stage,
            Stage = _stage,
            Zone = ClassifyLocalPoint(input.LocalImpactPoint)
        };
        if (input.AppliedDamage <= 0 || !input.LocalImpactPoint.IsFinite())
            return blank;

        if (input.Type == DamageType.Shock)
        {
            LastEvent = blank with { Accepted = true, StunnedOnly = true, VisualDamage = _cumulativeVisualDamage };
            return LastEvent;
        }

        Vector3 local = ClampLocalPoint(input.LocalImpactPoint);
        VehicleImpactZone zone = ClassifyLocalPoint(local);
        int visual = Mathf.Clamp(
            Mathf.RoundToInt(input.AppliedDamage * TypeVisualFactor(input.Type)),
            1, MaxVisualDamagePerHit);
        _cumulativeVisualDamage = Mathf.Min(MaxCumulativeVisualDamage, _cumulativeVisualDamage + visual);

        AccumulateStress(local, zone, visual, input.Type);
        Vector4 previousDents = _dents;
        _dents = AccumulateDents(_dents, zone, local, visual, input.Type);

        VehicleDestructionStage previousStage = _stage;
        int target = StageForVisualDamage(_cumulativeVisualDamage);
        if (input.MaxHull > 0)
            target = Mathf.Max(target, (int)StageForHull(input.RemainingHull, input.MaxHull));
        if (target > (int)_stage)
            _stage = (VehicleDestructionStage)target;

        int newPartBits = CollectParts((int)_lostParts);
        if ((int)_stage >= (int)VehicleDestructionStage.Stripped)
            newPartBits |= ForceStageParts(_stage);
        _lostParts |= (VehicleDamagePart)newPartBits;

        LastEvent = new VehicleDamageEvent
        {
            Accepted = true,
            StunnedOnly = false,
            PreviousStage = previousStage,
            Stage = _stage,
            NewParts = (VehicleDamagePart)newPartBits,
            DentDelta = new Vector4(
                _dents.X - previousDents.X, _dents.Y - previousDents.Y,
                _dents.Z - previousDents.Z, _dents.W - previousDents.W),
            VisualDamage = _cumulativeVisualDamage,
            Zone = zone
        };
        return LastEvent;
    }

    public static int StageForHull(int remainingHull, int maxHull)
    {
        if (maxHull <= 0)
            return 0;
        return StageForHullFraction(Mathf.Clamp(remainingHull / (float)maxHull, 0.0f, 1.0f));
    }

    public static int StageForHullFraction(float fraction)
    {
        if (!float.IsFinite(fraction))
            return 0;
        fraction = Mathf.Clamp(fraction, 0.0f, 1.0f);
        for (int i = HullStageThresholds.Length - 1; i >= 0; i--)
            if (fraction <= HullStageThresholds[i])
                return i + 1;
        return 0;
    }

    public static int StageForVisualDamage(int cumulativeVisualDamage)
    {
        int clamped = Mathf.Max(0, cumulativeVisualDamage);
        for (int i = VisualStageThresholds.Length - 1; i >= 0; i--)
            if (clamped >= VisualStageThresholds[i])
                return i + 1;
        return 0;
    }

    /// <summary>Kart-local region, matching the cab's existing impact conventions.</summary>
    public static VehicleImpactZone ClassifyLocalPoint(Vector3 local)
    {
        Vector3 point = ClampLocalPoint(local);
        float absX = Mathf.Abs(point.X);
        float absZ = Mathf.Abs(point.Z);
        if (point.Y >= 0.85f && absX <= 0.70f && absZ <= 1.05f)
            return VehicleImpactZone.Roof;
        if (absX > 0.45f && absZ < 0.95f && point.Y < 0.85f)
            return point.X < 0.0f ? VehicleImpactZone.Left : VehicleImpactZone.Right;
        return point.Z >= 0.0f ? VehicleImpactZone.Front : VehicleImpactZone.Rear;
    }

    /// <summary>Bounds a reported contact so a bad or extreme point cannot escape the cab.</summary>
    public static Vector3 ClampLocalPoint(Vector3 point)
    {
        if (!point.IsFinite())
            return Vector3.Zero;
        return new Vector3(
            Mathf.Clamp(point.X, -1.6f, 1.6f),
            Mathf.Clamp(point.Y, -0.6f, 1.8f),
            Mathf.Clamp(point.Z, -2.6f, 2.6f));
    }

    public static float TypeVisualFactor(DamageType type) => type switch
    {
        DamageType.Ballistic => 1.0f,
        DamageType.Pellet => 0.55f,
        DamageType.Explosive => 1.6f,
        DamageType.Crush => 0.8f,
        DamageType.Fall => 0.5f,
        _ => 0.0f
    };

    public static string StageName(VehicleDestructionStage stage) => stage switch
    {
        VehicleDestructionStage.Cracked => "CRACKED",
        VehicleDestructionStage.Stripped => "STRIPPED",
        VehicleDestructionStage.Wrecked => "WRECKED",
        _ => "INTACT"
    };

    private static float TypeStressFactor(DamageType type) => type switch
    {
        DamageType.Ballistic => 1.0f,
        DamageType.Pellet => 1.15f,
        DamageType.Explosive => 1.5f,
        DamageType.Crush => 0.9f,
        DamageType.Fall => 0.6f,
        _ => 0.0f
    };

    private void AccumulateStress(Vector3 local, VehicleImpactZone zone, int visual, DamageType type)
    {
        float stress = visual * TypeStressFactor(type);
        if (stress <= 0.0f)
            return;

        int primary;
        int secondary;
        int glass;
        switch (zone)
        {
            case VehicleImpactZone.Front:
                primary = 1; secondary = 3; glass = 8;
                break;
            case VehicleImpactZone.Rear:
                primary = 2; secondary = 4; glass = 9;
                break;
            case VehicleImpactZone.Left:
                primary = 5; secondary = 10; glass = 0;
                break;
            case VehicleImpactZone.Right:
                primary = 6; secondary = 11; glass = 0;
                break;
            default:
                primary = 7; secondary = local.Z >= 0.0f ? 8 : 9; glass = 0;
                break;
        }

        AddStress(primary, stress);
        AddStress(secondary, stress * (zone is VehicleImpactZone.Left or VehicleImpactZone.Right ? 0.9f : 0.55f));
        if (glass > 0)
            AddStress(glass, stress * 0.8f);
    }

    private void AddStress(int part, float amount)
    {
        if (part <= 0 || part > 11 || amount <= 0.0f)
            return;
        int add = Mathf.Max(1, Mathf.RoundToInt(amount));
        _stress[part] = Mathf.Min(1000, _stress[part] + add);
    }

    private int CollectParts(int alreadyLost)
    {
        int lost = 0;
        for (int part = 1; part <= 11; part++)
        {
            int bit = 1 << part;
            if ((alreadyLost & bit) != 0)
                continue;
            if (_stress[part] >= PartStressThresholds[part])
                lost |= bit;
        }
        return lost;
    }

    private int ForceStageParts(VehicleDestructionStage stage)
    {
        if (stage == VehicleDestructionStage.Wrecked)
            return PartMask;
        int forced = 0;
        // Stage 2 (Stripped) should read as a broken silhouette without erasing
        // hit-localization: force the roof sign (big top silhouette) and any
        // already-stressed shell/glass pieces, but keep front/rear/side choice
        // driven by the recorded impact stress.
        if (stage >= VehicleDestructionStage.Stripped)
            forced |= (int)VehicleDamagePart.RoofSign;
        if (stage >= VehicleDestructionStage.Cracked)
        {
            for (int part = 7; part <= 11; part++)
                if (_stress[part] >= 20)
                    forced |= 1 << part;
        }
        for (int part = 1; part <= 11; part++)
            if (_stress[part] >= 35)
                forced |= 1 << part;
        return forced;
    }

    private static Vector4 AccumulateDents(Vector4 dents, VehicleImpactZone zone, Vector3 local, int visual, DamageType type)
    {
        float amount = Mathf.Clamp(visual / 120.0f, 0.02f, 0.24f);
        amount *= type switch
        {
            DamageType.Explosive => 1.35f,
            DamageType.Pellet => 0.6f,
            DamageType.Crush => 0.8f,
            _ => 1.0f
        };

        switch (zone)
        {
            case VehicleImpactZone.Front: dents.X += amount; break;
            case VehicleImpactZone.Rear: dents.Y += amount; break;
            case VehicleImpactZone.Left: dents.Z += amount; break;
            case VehicleImpactZone.Right: dents.W += amount; break;
            default:
                if (local.Z >= 0.0f) dents.X += amount * 0.55f;
                else dents.Y += amount * 0.55f;
                break;
        }

        return new Vector4(
            Mathf.Clamp(dents.X, 0.0f, 1.0f),
            Mathf.Clamp(dents.Y, 0.0f, 1.0f),
            Mathf.Clamp(dents.Z, 0.0f, 1.0f),
            Mathf.Clamp(dents.W, 0.0f, 1.0f));
    }
}
