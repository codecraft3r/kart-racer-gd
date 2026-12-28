using Godot;

internal sealed class CabDamage
{
    public int Missing { get; private set; }
    public int LooseDoors { get; private set; }
    private const int DoorBits = (1 << 5) | (1 << 6);
    private const int BreakStress = 100;
    public Vector4 Dents { get; private set; } // X front, Y back, Z negative-X, W positive-X

    /// <summary>
    /// Weapon-driven staged state. It is reset with the panels so RestoreCab,
    /// repair, respawn and shift reset all return to the intact stage.
    /// </summary>
    public VehicleDestruction Destruction { get; } = new();

    /// <summary>
    /// Increments whenever the cab is restored. Kart uses it to discard a weapon
    /// event that raced a wreck respawn inside the same damage call.
    /// </summary>
    public int Generation { get; private set; }

    // Stress accumulators per part id (1..11). Index 0 unused.
    private readonly byte[] _stress = new byte[12];

    public void Reset()
    {
        Missing = LooseDoors = 0;
        Dents = default;
        System.Array.Clear(_stress);
        Destruction.Reset();
        Generation++;
    }

    /// <summary>
    /// Applies a destruction event's part/dent deltas to the existing panel mask.
    /// Returns only the parts that were actually newly lost.
    /// </summary>
    public int ApplyWeaponDamage(int lostMask, Vector4 dentDelta)
    {
        int before = Missing;
        Missing = (Missing | lostMask) & 0xFFE;
        Dents = new Vector4(
            Clamp01(Dents.X + dentDelta.X),
            Clamp01(Dents.Y + dentDelta.Y),
            Clamp01(Dents.Z + dentDelta.Z),
            Clamp01(Dents.W + dentDelta.W));
        return Missing & ~before;
    }

    internal void Restore(int missing, Vector4 dents, int looseDoors)
    {
        // Keep only known part bits (1..11).
        Missing = missing & 0xFFE;
        LooseDoors = looseDoors & DoorBits & ~Missing;
        Dents = new Vector4(Clamp01(dents.X), Clamp01(dents.Y), Clamp01(dents.Z), Clamp01(dents.W));
        System.Array.Clear(_stress);
        // A repair sync restores the visual to clean; the staged readout follows.
        if (Missing == 0 && Dents == Vector4.Zero)
            Destruction.Reset();
    }

    public int Hit(Vector3 localContact, float speed, bool roofFitted = true)
    {
        if (!float.IsFinite(speed) || speed <= 0.0f)
            return 0;
        if (!localContact.IsFinite())
            return 0;
        // Ignore low-speed brushes below the floor. Real impacts can arrive at a lower corner.
        if (localContact.Y <= -0.21f && speed < 8f)
            return 0;

        bool front = localContact.Z >= 0.0f;
        float absX = localContact.X < 0.0f ? -localContact.X : localContact.X;
        float absZ = localContact.Z < 0.0f ? -localContact.Z : localContact.Z;
        bool sideHit = absX > 0.45f && absZ < 0.95f;
        bool roofHit = !sideHit && localContact.Y >= 0.85f && localContact.Y <= 1.35f
            && absX < 0.70f && absZ < 0.95f;

        ApplyDent(localContact, speed, front, sideHit, roofHit);

        // Ordinary rubs are cosmetic.
        if (speed < 8.0f)
            return 0;

        int newly = 0;

        // Roof TAXI sign can be ripped by hard high impacts from any direction.
        if (roofFitted && ((localContact.Y >= 0.85f && speed >= 12.0f) || speed >= 26.0f))
            newly |= DamagePart(7, speed, 12.0f, 34.0f);

        if (roofHit)
        {
            // High centered impact mostly threatens roof sign / top glass.
            if (front)
                newly |= DamagePart(8, speed, 14.0f, 42.0f);
            else
                newly |= DamagePart(9, speed, 14.0f, 42.0f);
            return newly;
        }

        if (sideHit)
        {
            int door = localContact.X < 0.0f ? 5 : 6;
            int glass = localContact.X < 0.0f ? 10 : 11;
            newly |= DamagePart(glass, speed, 8.0f, 30.0f);  // side glass smashes earlier
            newly |= DamagePart(door, speed, 12.0f, 30.0f);  // doors take harder/repeated hits
            return newly;
        }

        if (front)
        {
            newly |= DamagePart(1, speed, 10.0f, 34.0f);  // front bumper & headlights
            newly |= DamagePart(8, speed, 11.0f, 34.0f);  // windscreen
            newly |= DamagePart(3, speed, 16.0f, 30.0f);  // hood
        }
        else
        {
            newly |= DamagePart(2, speed, 10.0f, 34.0f);  // rear bumper & taillights
            newly |= DamagePart(9, speed, 11.0f, 34.0f);  // back glass
            newly |= DamagePart(4, speed, 14.0f, 32.0f);  // trunk
        }

        return newly;
    }

    private void ApplyDent(Vector3 localContact, float speed, bool front, bool sideHit, bool roofHit)
    {
        float amount = speed <= 2.0f ? 0.0f : (speed - 2.0f) / 55.0f;
        if (amount > 0.0f)
        {
            if (amount < 0.02f) amount = 0.02f;
            if (amount > 0.34f) amount = 0.34f;
        }
        if (amount <= 0.0f)
            return;

        if (roofHit)
        {
            // Roof impacts register as a lighter fore/aft dent.
            amount *= 0.55f;
            if (front)
                Dents = new Vector4(Clamp01(Dents.X + amount), Dents.Y, Dents.Z, Dents.W);
            else
                Dents = new Vector4(Dents.X, Clamp01(Dents.Y + amount), Dents.Z, Dents.W);
            return;
        }

        if (sideHit)
        {
            if (localContact.X < 0.0f)
                Dents = new Vector4(Dents.X, Dents.Y, Clamp01(Dents.Z + amount), Dents.W);
            else
                Dents = new Vector4(Dents.X, Dents.Y, Dents.Z, Clamp01(Dents.W + amount));
            return;
        }

        if (front)
            Dents = new Vector4(Clamp01(Dents.X + amount), Dents.Y, Dents.Z, Dents.W);
        else
            Dents = new Vector4(Dents.X, Clamp01(Dents.Y + amount), Dents.Z, Dents.W);
    }

    private int DamagePart(int partId, float speed, float startSpeed, float factor)
    {
        int bit = 1 << partId;
        if ((Missing & bit) != 0)
            return 0;
        if (speed < startSpeed)
            return 0;

        float raw = (speed - startSpeed) * factor;
        int add = raw >= BreakStress ? BreakStress : (int)raw;
        if (add < 1)
            add = 1;
        int stress = _stress[partId] + add;
        // Go3D's two-stage door failure, using accumulated impact stress.
        // One severe blow can shear the hinge without an intermediate frame.
        if (stress >= BreakStress)
        {
            _stress[partId] = 255;
            LooseDoors &= ~bit;
            Missing |= bit;
            return bit;
        }

        if ((bit & DoorBits) != 0 && stress >= BreakStress / 2)
            LooseDoors |= bit;
        _stress[partId] = (byte)stress;
        return 0;
    }

    private static float Clamp01(float value)
    {
        if (!float.IsFinite(value))
            return 0.0f;
        if (value < 0.0f) return 0.0f;
        if (value > 1.0f) return 1.0f;
        return value;
    }
}
