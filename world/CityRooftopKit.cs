using Godot;
using Side = KitBrush.Side;

/// <summary>
/// Original rooftop props for the PAIN TAXI block kit: the replacement for the
/// imported chimneys and tank. Five vertex-coloured ArrayMesh variants sized
/// around a 3 m footprint, scattered on the flat roofs of the city blocks.
/// </summary>
internal static class CityRooftopKit
{
    internal const int VariantCount = 6;

    private static readonly Color MetalDark = new(0.22f, 0.25f, 0.36f);
    private static readonly Color MetalMid = new(0.42f, 0.46f, 0.58f);
    private static readonly Color MetalLight = new(0.62f, 0.66f, 0.78f);
    private static readonly Color Wood = new(0.84f, 0.62f, 0.42f);
    private static readonly Color WoodDark = new(0.60f, 0.42f, 0.28f);
    private static readonly Color WoodBand = new(0.46f, 0.32f, 0.24f);
    private static readonly Color Teal = new(0.30f, 0.66f, 0.68f);
    private static readonly Color TealDark = new(0.16f, 0.42f, 0.48f);
    private static readonly Color Cream = new(0.94f, 0.88f, 0.76f);
    private static readonly Color CreamDark = new(0.74f, 0.66f, 0.58f);
    private static readonly Color Ink = new(0.10f, 0.08f, 0.16f);
    private static readonly Color NeonPink = new(1.00f, 0.40f, 0.74f);
    private static readonly Color NeonCyan = new(0.34f, 0.98f, 1.00f);
    private static readonly Color Amber = new(1.00f, 0.80f, 0.36f);
    private static readonly Color LampWarm = new(1.00f, 0.90f, 0.58f);

    internal static ArrayMesh Build(int variant) => variant switch
    {
        1 => Billboard(),
        2 => VentPlant(),
        3 => Mast(),
        4 => Penthouse(),
        5 => Skylight(),
        _ => WaterTower(),
    };

    private static ArrayMesh WaterTower()
    {
        var b = new KitBrush(0f, 0f, 5.5f);
        // Footings and legs.
        foreach (int sx in new[] { -1, 1 })
        foreach (int sz in new[] { -1, 1 })
        {
            b.Box(new Vector3(sx * 1.18f - 0.24f, 0f, sz * 1.18f - 0.24f), new Vector3(sx * 1.18f + 0.24f, 0.22f, sz * 1.18f + 0.24f), MetalDark, MetalMid, MetalDark);
            b.Box(new Vector3(sx * 1.05f - 0.09f, 0.22f, sz * 1.05f - 0.09f), new Vector3(sx * 1.05f + 0.09f, 2.52f, sz * 1.05f + 0.09f), MetalDark, MetalMid, MetalMid);
        }
        // Cross bracing.
        foreach (float y in new[] { 1.05f, 1.95f })
        {
            b.Box(new Vector3(-1.05f, y, -1.09f), new Vector3(1.05f, y + 0.08f, -1.01f), MetalMid, MetalLight, MetalMid);
            b.Box(new Vector3(-1.05f, y, 1.01f), new Vector3(1.05f, y + 0.08f, 1.09f), MetalMid, MetalLight, MetalMid);
            b.Box(new Vector3(-1.09f, y, -1.05f), new Vector3(-1.01f, y + 0.08f, 1.05f), MetalMid, MetalLight, MetalMid);
            b.Box(new Vector3(1.01f, y, -1.05f), new Vector3(1.09f, y + 0.08f, 1.05f), MetalMid, MetalLight, MetalMid);
        }
        // Platform, banded tank and conical cap.
        b.Box(new Vector3(-1.32f, 2.48f, -1.32f), new Vector3(1.32f, 2.64f, 1.32f), MetalDark, MetalMid, MetalDark);
        b.Prism(Vector3.Zero, 2.64f, 4.52f, 1.22f, 1.22f, 10, Wood, Wood, WoodDark, capTop: false);
        b.Prism(Vector3.Zero, 3.12f, 3.26f, 1.26f, 1.26f, 10, WoodBand, WoodBand, WoodBand, capTop: false);
        b.Prism(Vector3.Zero, 3.92f, 4.06f, 1.26f, 1.26f, 10, WoodBand, WoodBand, WoodBand, capTop: false);
        b.Prism(Vector3.Zero, 4.52f, 5.18f, 1.38f, 0.07f, 10, Teal, Teal, TealDark, capTop: true);
        b.Box(new Vector3(-0.16f, 5.18f, -0.16f), new Vector3(0.16f, 5.48f, 0.16f), TealDark, Teal, TealDark);
        return b.Commit("RoofWaterTower");
    }

    private static ArrayMesh Billboard()
    {
        var b = new KitBrush(0f, 0f, 4.0f);
        foreach (int sx in new[] { -1, 1 })
        {
            b.Box(new Vector3(sx * 1.38f - 0.08f, 0f, -0.08f), new Vector3(sx * 1.38f + 0.08f, 3.40f, 0.08f), MetalDark, MetalMid, MetalMid);
            b.Box(new Vector3(sx * 1.12f - 0.06f, 0f, 0.72f), new Vector3(sx * 1.12f + 0.06f, 2.70f, 0.84f), MetalDark, MetalMid, MetalDark);
            b.Box(new Vector3(sx * 1.30f - 0.10f, 3.30f, -0.14f), new Vector3(sx * 1.30f + 0.10f, 3.52f, 0.02f), Amber, Amber, NeonPink);
        }
        // Brace between the board and its rear support.
        b.Box(new Vector3(-1.10f, 2.30f, 0.0f), new Vector3(1.10f, 2.42f, 0.80f), MetalDark, MetalMid, MetalDark);
        // Board and neon border.
        b.Box(new Vector3(-1.72f, 1.86f, -0.10f), new Vector3(1.72f, 3.52f, 0.08f), Ink, MetalDark, Ink);
        float z = -0.125f;
        b.Box(new Vector3(-1.66f, 3.44f, z - 0.03f), new Vector3(1.66f, 3.50f, z + 0.04f), NeonCyan, NeonCyan, NeonCyan);
        b.Box(new Vector3(-1.66f, 1.88f, z - 0.03f), new Vector3(1.66f, 1.94f, z + 0.04f), NeonPink, NeonPink, NeonPink);
        b.Box(new Vector3(-1.66f, 1.88f, z - 0.03f), new Vector3(-1.60f, 3.50f, z + 0.04f), NeonPink, NeonPink, NeonPink);
        b.Box(new Vector3(1.60f, 1.88f, z - 0.03f), new Vector3(1.66f, 3.50f, z + 0.04f), NeonPink, NeonPink, NeonPink);
        // Sunset disc and horizon bars.
        Disc(b, new Vector3(0.60f, 2.86f, z), 0.44f, Amber, 10);
        b.Box(new Vector3(0.10f, 2.30f, z - 0.02f), new Vector3(1.10f, 2.40f, z + 0.03f), NeonPink, NeonPink, NeonPink);
        b.Box(new Vector3(0.18f, 2.14f, z - 0.02f), new Vector3(1.02f, 2.24f, z + 0.03f), NeonPink, NeonPink, NeonPink);
        foreach (float y in new[] { 2.44f, 2.62f, 2.80f })
            b.Box(new Vector3(-1.46f, y, z - 0.02f), new Vector3(-0.42f, y + 0.10f, z + 0.03f), LampWarm, Cream, LampWarm);
        return b.Commit("RoofBillboard");
    }

    private static ArrayMesh VentPlant()
    {
        var b = new KitBrush(0f, 0f, 2.0f);
        b.Box(new Vector3(-1.60f, 0f, -1.15f), new Vector3(1.60f, 0.20f, 1.15f), MetalDark, MetalMid, MetalDark);
        // Two chiller cabinets with louvres.
        b.Box(new Vector3(-1.40f, 0.20f, -0.85f), new Vector3(-0.22f, 1.24f, 0.80f), MetalMid, MetalLight, MetalMid);
        b.Box(new Vector3(0.14f, 0.20f, -0.85f), new Vector3(1.30f, 1.10f, 0.80f), Cream, Cream, CreamDark);
        foreach (float y in new[] { 0.40f, 0.62f, 0.84f })
            b.Box(new Vector3(-1.30f, y, -0.89f), new Vector3(-0.32f, y + 0.10f, -0.83f), MetalDark, MetalDark, Ink);
        foreach (float y in new[] { 0.42f, 0.66f, 0.90f })
            b.Box(new Vector3(0.24f, y, -0.89f), new Vector3(1.20f, y + 0.10f, -0.83f), CreamDark, CreamDark, MetalDark);
        // Extractor stacks.
        b.Prism(new Vector3(-0.80f, 0f, 0.10f), 1.24f, 1.98f, 0.40f, 0.34f, 8, MetalDark, MetalDark, MetalMid);
        b.Prism(new Vector3(-0.80f, 0f, 0.10f), 1.98f, 2.06f, 0.34f, 0.34f, 8, Ink, Ink, Ink);
        b.Prism(new Vector3(0.72f, 0f, 0.10f), 1.10f, 1.62f, 0.28f, 0.24f, 8, MetalDark, Ink, MetalMid);
        // Pipe run and a warning lamp.
        b.Box(new Vector3(1.42f, 0f, -0.95f), new Vector3(1.58f, 2.30f, -0.79f), MetalDark, MetalMid, MetalMid);
        b.Box(new Vector3(1.42f, 1.35f, -0.95f), new Vector3(1.58f, 1.51f, 0.30f), MetalDark, MetalMid, MetalMid);
        b.Box(new Vector3(1.42f, 2.30f, -0.96f), new Vector3(1.58f, 2.48f, -0.80f), Amber, Amber, Amber);
        return b.Commit("RoofVentPlant");
    }

    private static ArrayMesh Mast()
    {
        var b = new KitBrush(0f, 0f, 6.0f);
        b.Box(new Vector3(-0.80f, 0f, -0.80f), new Vector3(0.80f, 0.36f, 0.80f), MetalDark, MetalMid, MetalDark);
        b.Box(new Vector3(-0.72f, 0.36f, -0.62f), new Vector3(-0.02f, 1.16f, -0.08f), Cream, Cream, CreamDark);
        b.Box(new Vector3(-0.58f, 0.36f, -0.64f), new Vector3(-0.16f, 0.86f, -0.60f), Ink, MetalDark, Ink);
        // Tapered lattice mast with crossbars.
        b.Box(new Vector3(-0.10f, 0.36f, -0.10f), new Vector3(0.10f, 3.70f, 0.10f), MetalMid, MetalLight, MetalMid);
        b.Box(new Vector3(-0.06f, 3.70f, -0.06f), new Vector3(0.06f, 5.40f, 0.06f), MetalMid, MetalLight, MetalMid);
        foreach ((float y, float half) in new[] { (2.55f, 0.78f), (3.45f, 0.58f), (4.35f, 0.40f), (5.10f, 0.26f) })
        {
            b.Box(new Vector3(-half, y, -0.04f), new Vector3(half, y + 0.08f, 0.04f), MetalMid, MetalLight, MetalMid);
            b.Box(new Vector3(-0.04f, y, -half * 0.7f), new Vector3(0.04f, y + 0.08f, half * 0.7f), MetalMid, MetalLight, MetalMid);
        }
        // Dish and beacon.
        b.Box(new Vector3(0.36f, 2.92f, -0.10f), new Vector3(0.62f, 3.44f, 0.42f), Cream, Cream, CreamDark);
        b.Box(new Vector3(-0.17f, 5.40f, -0.17f), new Vector3(0.17f, 5.76f, 0.17f), Amber, NeonPink, Amber);
        b.Box(new Vector3(-0.42f, 1.16f, -0.38f), new Vector3(0.42f, 1.30f, 0.38f), MetalDark, MetalLight, MetalDark);
        return b.Commit("RoofMast");
    }

    private static ArrayMesh Penthouse()
    {
        var b = new KitBrush(0f, 0f, 3.0f);
        b.Box(new Vector3(-1.46f, 0f, -1.18f), new Vector3(1.46f, 2.30f, 1.18f), Cream, Cream, CreamDark);
        b.Box(new Vector3(-1.58f, 2.30f, -1.30f), new Vector3(1.58f, 2.50f, 1.30f), CreamDark, MetalMid, CreamDark);
        // Door and a lit window on the front, one window on the side.
        b.Box(new Vector3(-0.92f, 0.04f, -1.22f), new Vector3(-0.06f, 1.98f, -1.16f), Ink, MetalDark, Ink);
        b.Box(new Vector3(-0.84f, 0.10f, -1.26f), new Vector3(-0.14f, 1.88f, -1.20f), TealDark, Teal, TealDark);
        b.Box(new Vector3(0.30f, 1.18f, -1.24f), new Vector3(1.16f, 2.02f, -1.16f), CreamDark, Cream, CreamDark);
        b.Box(new Vector3(0.38f, 1.26f, -1.27f), new Vector3(1.08f, 1.94f, -1.20f), TealDark, LampWarm, LampWarm);
        b.Box(new Vector3(1.44f, 1.18f, -0.52f), new Vector3(1.52f, 1.96f, 0.34f), CreamDark, LampWarm, CreamDark);
        // Roof vent stack and a wall lamp over the door.
        b.Box(new Vector3(0.66f, 2.50f, -0.36f), new Vector3(0.90f, 3.22f, -0.12f), MetalDark, MetalMid, MetalDark);
        b.Box(new Vector3(0.60f, 3.22f, -0.42f), new Vector3(0.96f, 3.34f, -0.06f), MetalMid, MetalLight, MetalMid);
        b.Box(new Vector3(-0.66f, 2.06f, -1.30f), new Vector3(-0.32f, 2.18f, -1.20f), Amber, LampWarm, Amber);
        return b.Commit("RoofPenthouse");
    }

    /// <summary>
    /// Low Art Deco glass lantern: a warm, pitched amber skylight in a dark
    /// bronze curb. It gives mid-distance roofs a readable amber accent while
    /// keeping the same 3 m prop footprint and single unshaded surface.
    /// </summary>
    private static ArrayMesh Skylight()
    {
        var b = new KitBrush(0f, 0f, 2.0f);
        Color warmDark = new(0.58f, 0.29f, 0.18f);
        Color warmMid = new(0.88f, 0.51f, 0.25f);
        Color warmBright = LampWarm;

        // Raised bronze curb and cream sill catch the roof edge.
        b.Box(new Vector3(-1.52f, 0f, -1.12f), new Vector3(1.52f, 0.23f, 1.12f), MetalDark, CreamDark, MetalDark);
        b.Box(new Vector3(-1.44f, 0.23f, -1.04f), new Vector3(1.44f, 0.34f, 1.04f), MetalMid, Cream, MetalMid);

        // Front and back glazed roof slopes. Three bays give the glass a
        // graduated amber temperature rather than a flat white slab.
        const float ridgeY = 1.34f;
        for (int i = 0; i < 3; i++)
        {
            float x0 = -1.30f + i * 0.86f;
            float x1 = x0 + 0.82f;
            Color low = i == 1 ? warmMid : warmDark;
            Color high = i == 1 ? warmBright : warmMid;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 a = new(x0, 0.38f, side * 0.94f);
                Vector3 c = new(x1, 0.38f, side * 0.94f);
                Vector3 d = new(x1, ridgeY, 0f);
                Vector3 e = new(x0, ridgeY, 0f);
                Vector3 normal = new(0f, 0.95f, side * 0.31f);
                b.QuadN(a, c, d, e, normal, low, low, high, high);
            }
        }
        // Glazed triangular ends under the ridge.
        foreach (int sx in new[] { -1, 1 })
        {
            Vector3 normal = Vector3.Right * sx;
            Vector3 a = new(sx * 1.30f, 0.38f, -0.94f);
            Vector3 c = new(sx * 1.30f, 0.38f, 0.94f);
            Vector3 apex = new(sx * 1.30f, ridgeY, 0f);
            b.TriN(a, c, apex, normal, warmDark);
        }

        // Bronze glazing bars along the eave, ridge and end bays.
        foreach (float x in new[] { -1.34f, -0.46f, 0.44f, 1.34f })
        {
            b.Box(new Vector3(x - 0.055f, 0.34f, -0.98f), new Vector3(x + 0.055f, 1.38f, -0.88f), MetalDark, MetalMid, MetalDark);
            b.Box(new Vector3(x - 0.055f, 0.34f, 0.88f), new Vector3(x + 0.055f, 1.38f, 0.98f), MetalDark, MetalMid, MetalDark);
        }
        b.Box(new Vector3(-1.44f, ridgeY - 0.06f, -0.10f), new Vector3(1.44f, ridgeY + 0.08f, 0.10f), MetalDark, Cream, MetalDark);
        b.Box(new Vector3(-1.44f, 0.34f, -1.02f), new Vector3(1.44f, 0.42f, -0.88f), MetalDark, MetalMid, MetalDark);
        b.Box(new Vector3(-1.44f, 0.34f, 0.88f), new Vector3(1.44f, 0.42f, 1.02f), MetalDark, MetalMid, MetalDark);

        // Small ridge finials echo the street-lamp brass.
        foreach (int sx in new[] { -1, 1 })
            b.Box(new Vector3(sx * 1.30f - 0.10f, ridgeY + 0.05f, -0.12f), new Vector3(sx * 1.30f + 0.10f, ridgeY + 0.24f, 0.12f), Amber, LampWarm, Amber);
        return b.Commit("RoofSkylight");
    }

    private static void Disc(KitBrush b, Vector3 center, float radius, Color color, int sides)
    {
        for (int i = 0; i < sides; i++)
        {
            float a0 = Mathf.Tau * i / sides, a1 = Mathf.Tau * (i + 1) / sides;
            Vector3 p0 = center + new Vector3(Mathf.Cos(a0) * radius, Mathf.Sin(a0) * radius, 0f);
            Vector3 p1 = center + new Vector3(Mathf.Cos(a1) * radius, Mathf.Sin(a1) * radius, 0f);
            b.Tri(center, p0, p1, color);
        }
    }
}
