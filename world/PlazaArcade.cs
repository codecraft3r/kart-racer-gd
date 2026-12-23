using Godot;

/// <summary>
/// Vintage Miami arcade and record shop landmark. Single unshaded, double-sided,
/// vertex-colour SurfaceTool surface with no material; the caller applies the
/// shared signal material. Stepped Art Deco crown carries a giant vinyl disc,
/// sunset label and a beamed note. Frontage faces local -Z, origin at floor centre.
/// </summary>
internal static class PlazaArcade
{
    private const float HalfW = 6.0f;
    private const float HalfD = 5.0f;
    private const float H = 7.0f;

    // Deep-blue / plum stucco body with warm trim for long-range contrast.
    private static readonly Color Stucco = new(0.16f, 0.18f, 0.44f);
    private static readonly Color StuccoLight = new(0.28f, 0.24f, 0.56f);
    private static readonly Color StuccoDark = new(0.10f, 0.10f, 0.28f);
    private static readonly Color Plum = new(0.34f, 0.12f, 0.36f);
    private static readonly Color PlumDark = new(0.20f, 0.07f, 0.22f);
    private static readonly Color Trim = new(0.98f, 0.92f, 0.78f);
    private static readonly Color Coral = new(0.96f, 0.44f, 0.48f);
    private static readonly Color Rose = new(0.82f, 0.26f, 0.46f);
    private static readonly Color Ink = new(0.10f, 0.05f, 0.16f);
    private static readonly Color Cyan = new(0.34f, 0.97f, 1.00f);
    private static readonly Color Pink = new(1.00f, 0.36f, 0.74f);
    private static readonly Color Amber = new(1.00f, 0.72f, 0.30f);
    private static readonly Color Sunset = new(1.00f, 0.42f, 0.26f);
    private static readonly Color Vinyl = new(0.08f, 0.06f, 0.12f);
    // Glowing window tones (read as lit glass at driving distance).
    private static readonly Color GlassLow = new(0.18f, 0.92f, 0.98f);
    private static readonly Color GlassHigh = new(0.78f, 1.00f, 0.96f);
    private static readonly Color GlassWarmLow = new(1.00f, 0.42f, 0.62f);
    private static readonly Color GlassWarmHigh = new(1.00f, 0.86f, 0.62f);

    internal static ArrayMesh Build()
    {
        using var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        AddShell(st);
        AddCrown(st);
        AddVinyl(st);
        AddNote(st);
        AddStorefront(st);
        AddAwnings(st);
        AddSides(st);
        AddBack(st);
        AddNeon(st);
        // Coastal upgrade: entrance framing, lobby warmth, sunshades, crown accent.
        AddEntranceFrame(st);
        AddLobbyWarmth(st);
        AddSunshadeLayers(st);
        AddCrownAccent(st);
        return st.Commit();
    }

    private static void AddShell(SurfaceTool st)
    {
        // Fully enclosed box: deep-blue/plum stucco with a lighter crown lift.
        AddQuad(st, new(-HalfW, 0, -HalfD), new(HalfW, 0, -HalfD),
            new(HalfW, H, -HalfD), new(-HalfW, H, -HalfD), StuccoDark, StuccoDark, StuccoLight, Plum);
        AddQuad(st, new(HalfW, 0, HalfD), new(-HalfW, 0, HalfD),
            new(-HalfW, H, HalfD), new(HalfW, H, HalfD), PlumDark, StuccoDark, Stucco, StuccoDark);
        AddQuad(st, new(-HalfW, 0, HalfD), new(-HalfW, 0, -HalfD),
            new(-HalfW, H, -HalfD), new(-HalfW, H, HalfD), PlumDark, StuccoDark, StuccoLight, Stucco);
        AddQuad(st, new(HalfW, 0, -HalfD), new(HalfW, 0, HalfD),
            new(HalfW, H, HalfD), new(HalfW, H, -HalfD), PlumDark, StuccoDark, StuccoLight, Stucco);
        AddQuad(st, new(-HalfW, H, -HalfD), new(HalfW, H, -HalfD),
            new(HalfW, H, HalfD), new(-HalfW, H, HalfD), StuccoLight, StuccoLight, Plum, Plum);
        // Chunky retro base course (texture cue) around the front.
        for (int i = 0; i < 6; i++)
        {
            float x0 = -HalfW + i * 2.0f;
            float x1 = x0 + 1.85f;
            Color block = i % 2 == 0 ? PlumDark : new Color(0.12f, 0.14f, 0.34f);
            AddQuad(st, new(x0, 0.0f, -HalfD - 0.02f), new(x1, 0.0f, -HalfD - 0.02f),
                new(x1, 0.34f, -HalfD - 0.02f), new(x0, 0.34f, -HalfD - 0.02f), block);
        }
    }

    private static void AddCrown(SurfaceTool st)
    {
        // Stepped Art Deco parapet: broad base, shoulders, pylon and corner fins.
        // Warm trim against deep stucco so the silhouette reads at distance.
        AddBox(st, new(-5.70f, H, -5.30f), new(5.70f, H + 0.42f, -4.55f), Trim, Coral, Rose);
        AddBox(st, new(-4.20f, H + 0.42f, -5.35f), new(4.20f, H + 0.86f, -4.60f), Trim, Coral, Rose);
        AddBox(st, new(-2.10f, H + 0.86f, -5.40f), new(2.10f, H + 1.30f, -4.65f), Trim, Coral, Rose);
        AddBox(st, new(-0.55f, H + 1.30f, -5.40f), new(0.55f, H + 1.95f, -4.70f), Trim, Coral, Rose);
        AddBox(st, new(-6.15f, 0, -5.22f), new(-5.55f, H + 0.55f, -4.62f), Trim, Coral, Plum);
        AddBox(st, new(5.55f, 0, -5.22f), new(6.15f, H + 0.55f, -4.62f), Trim, Coral, Plum);
        AddBox(st, new(-2.45f, 0, -5.12f), new(-2.05f, H + 0.20f, -4.72f), Trim, Coral, Plum);
        AddBox(st, new(2.05f, 0, -5.12f), new(2.45f, H + 0.20f, -4.72f), Trim, Coral, Plum);
        AddBox(st, new(-HalfW, H, 4.55f), new(HalfW, H + 0.42f, HalfD), Trim, Coral, Rose);
        // Chunky vertical rib cues on pilasters (retro facade texture).
        for (int s = -1; s <= 1; s += 2)
        {
            float x = s * 5.85f;
            for (int i = 0; i < 2; i++)
            {
                float y = 1.8f + i * 2.2f;
                AddQuad(st, new(x - 0.18f, y, -5.24f), new(x + 0.18f, y, -5.24f),
                    new(x + 0.18f, y + 0.24f, -5.24f), new(x - 0.18f, y + 0.24f, -5.24f),
                    (i % 2 == 0) ? Cyan : Pink);
            }
        }
    }

    private static void AddVinyl(SurfaceTool st)
    {
        Vector3 c = new(0, 8.05f, -5.46f);
        // Dark backplate makes the sign read as a single icon at distance.
        AddQuad(st, new(-1.95f, 6.35f, -5.43f), new(1.95f, 6.35f, -5.43f),
            new(1.95f, 9.95f, -5.43f), new(-1.95f, 9.95f, -5.43f), PlumDark, PlumDark, StuccoDark, StuccoDark);
        AddFan(st, c, 1.60f, 18, Vinyl, new Color(0.18f, 0.10f, 0.24f));
        AddRing(st, c + new Vector3(0, 0, -0.02f), 1.22f, 1.40f, 18, new Color(0.42f, 0.24f, 0.52f));
        AddFan(st, c + new Vector3(0, 0, -0.04f), 0.66f, 12, Amber, Sunset);
        AddRing(st, c + new Vector3(0, 0, -0.05f), 0.52f, 0.62f, 12, Trim);
        AddFan(st, c + new Vector3(0, 0, -0.06f), 0.12f, 8, Ink, Ink);
    }

    private static void AddNote(SurfaceTool st)
    {
        Color glow = new(1.00f, 0.92f, 0.56f);
        const float z = -5.48f;
        // Beamed pair of eighth notes on the crown.
        AddQuad(st, new(2.26f, 8.00f, z), new(2.72f, 8.00f, z),
            new(2.72f, 8.20f, z), new(2.26f, 8.20f, z), glow);
        AddQuad(st, new(3.16f, 8.36f, z), new(3.62f, 8.36f, z),
            new(3.62f, 8.56f, z), new(3.16f, 8.56f, z), glow);
        AddQuad(st, new(2.64f, 8.10f, z), new(2.74f, 8.10f, z),
            new(2.74f, 9.42f, z), new(2.64f, 9.42f, z), glow);
        AddQuad(st, new(3.54f, 8.46f, z), new(3.64f, 8.46f, z),
            new(3.64f, 9.66f, z), new(3.54f, 9.66f, z), glow);
        AddQuad(st, new(2.64f, 9.28f, z), new(3.64f, 9.52f, z),
            new(3.64f, 9.68f, z), new(2.64f, 9.44f, z), glow, glow, Pink, Pink);
    }

    private static void AddStorefront(SurfaceTool st)
    {
        // Central entry and two glowing record-shop window bays, all recessed.
        AddBay(st, 0, 1.30f, 0.05f, 2.95f, 0.45f, GlassWarmLow, GlassWarmHigh);
        AddBay(st, -3.55f, 1.05f, 0.80f, 2.55f, 0.36f, GlassLow, GlassHigh);
        AddBay(st, 3.55f, 1.05f, 0.80f, 2.55f, 0.36f, GlassLow, GlassHigh);
        // Interior glow panes (extra contrast at distance).
        AddGlowPane(st, -3.55f, 1.05f, 0.80f, 2.55f);
        AddGlowPane(st, 3.55f, 1.05f, 0.80f, 2.55f);
        AddGlowPane(st, 0, 1.30f, 0.05f, 2.95f);
        // Mullions and door split.
        AddQuad(st, new(-0.04f, 0.10f, -5.07f), new(0.04f, 0.10f, -5.07f),
            new(0.04f, 2.90f, -5.07f), new(-0.04f, 2.90f, -5.07f), Ink);
        for (int s = -1; s <= 1; s += 2)
            AddQuad(st, new(s * 3.55f - 0.03f, 0.86f, -5.07f), new(s * 3.55f + 0.03f, 0.86f, -5.07f),
                new(s * 3.55f + 0.03f, 2.49f, -5.07f), new(s * 3.55f - 0.03f, 2.49f, -5.07f), Ink);
        // Chunky retro tile band above the awnings.
        for (int i = 0; i < 10; i++)
        for (int j = 0; j < 2; j++)
        {
            float x = -5.0f + i;
            float y = 4.05f + j * 0.42f;
            Color tile = ((i + j) % 3 == 0) ? Trim : ((i + j) % 3 == 1 ? Coral : Plum);
            AddQuad(st, new(x, y, -5.02f), new(x + 0.92f, y, -5.02f),
                new(x + 0.92f, y + 0.36f, -5.02f), new(x, y + 0.36f, -5.02f), tile);
        }
    }

    private static void AddGlowPane(SurfaceTool st, float cx, float halfW, float y0, float y1)
    {
        // Bright inner pane gives the "lit from inside" read without extra geometry depth.
        float x0 = cx - halfW * 0.55f, x1 = cx + halfW * 0.55f;
        float ya = Mathf.Lerp(y0, y1, 0.18f);
        float yb = Mathf.Lerp(y0, y1, 0.82f);
        float z = -HalfD + 0.18f;
        AddQuad(st, new(x0, ya, z), new(x1, ya, z), new(x1, yb, z), new(x0, yb, z),
            new Color(1.0f, 0.98f, 0.92f, 1.0f), new Color(1.0f, 0.98f, 0.92f, 1.0f),
            GlassHigh, GlassHigh);
    }

    private static void AddBay(SurfaceTool st, float cx, float halfW, float y0, float y1,
        float depth, Color low, Color high)
    {
        float x0 = cx - halfW, x1 = cx + halfW;
        float zo = -HalfD - 0.02f;      // opening at facade plane
        float zi = -HalfD + depth;       // glowing glass recessed into the building
        // Recessed glowing glass.
        AddQuad(st, new(x0, y0, zi), new(x1, y0, zi), new(x1, y1, zi), new(x0, y1, zi), low, low, high, high);
        // Side reveals.
        AddQuad(st, new(x0, y0, zo), new(x0, y0, zi), new(x0, y1, zi), new(x0, y1, zo), PlumDark, PlumDark, high, high);
        AddQuad(st, new(x1, y0, zi), new(x1, y0, zo), new(x1, y1, zo), new(x1, y1, zi), PlumDark, PlumDark, high, high);
        // Top and bottom reveals.
        AddQuad(st, new(x0, y1, zi), new(x1, y1, zi), new(x1, y1, zo), new(x0, y1, zo), high, high, StuccoLight, StuccoLight);
        AddQuad(st, new(x0, y0, zo), new(x1, y0, zo), new(x1, y0, zi), new(x0, y0, zi), Coral, Coral, low, low);
    }

    private static void AddAwnings(SurfaceTool st)
    {
        const float x0 = -5.40f, x1 = 5.40f, y0 = 3.08f, y1 = 3.32f;
        const float zf = -5.55f, zb = -HalfD + 0.10f;
        AddQuad(st, new(x0, y1, zb), new(x1, y1, zb), new(x1, y1, zf), new(x0, y1, zf), Trim, Trim, Coral, Coral);
        AddQuad(st, new(x0, y0, zf), new(x1, y0, zf), new(x1, y0, zb), new(x0, y0, zb), Ink, Ink, PlumDark, PlumDark);
        AddQuad(st, new(x0, y0, zf), new(x1, y0, zf), new(x1, y1, zf), new(x0, y1, zf), Coral, Coral, Trim, Trim);
        for (int i = 0; i < 9; i++)
        {
            float sx = Mathf.Lerp(x0 + 0.20f, x1 - 0.30f, i / 8.0f);
            Color stripe = i % 2 == 0 ? Cyan : Pink;
            AddQuad(st, new(sx, y0 + 0.03f, zf - 0.01f), new(sx + 0.18f, y0 + 0.03f, zf - 0.01f),
                new(sx + 0.18f, y1 - 0.03f, zf - 0.01f), new(sx, y1 - 0.03f, zf - 0.01f), stripe);
        }
        // Slim awning posts.
        AddBox(st, new(-5.25f, 0, -5.48f), new(-5.10f, y0, -5.33f), Trim, Coral, Plum);
        AddBox(st, new(5.10f, 0, -5.48f), new(5.25f, y0, -5.33f), Trim, Coral, Plum);
    }

    private static void AddSides(SurfaceTool st)
    {
        for (int s = -1; s <= 1; s += 2)
        {
            float x = s * (HalfW + 0.02f);
            float xo = s * 0.16f; // inset toward interior
            // Two glowing inset side windows.
            foreach (float z in new[] { -2.4f, 1.4f })
            {
                AddInsetWindow(st, x, xo, z - 0.62f, z + 0.62f, 4.15f, 5.60f,
                    GlassWarmLow, GlassWarmHigh);
            }
            // Chunky base band.
            AddQuad(st, new(x, 0.0f, HalfD), new(x, 0.0f, -HalfD),
                new(x, 0.42f, -HalfD), new(x, 0.42f, HalfD), PlumDark, Ink, Ink, PlumDark);
        }
    }

    private static void AddInsetWindow(SurfaceTool st, float x, float xo, float z0, float z1,
        float y0, float y1, Color low, Color high)
    {
        float xi = x - xo;
        // Glowing pane recessed inward; reveals sell the inset.
        AddQuad(st, new(xi, y0 + 0.10f, z0 + 0.10f), new(xi, y0 + 0.10f, z1 - 0.10f),
            new(xi, y1 - 0.10f, z1 - 0.10f), new(xi, y1 - 0.10f, z0 + 0.10f),
            low, high, GlassHigh, low);
        AddQuad(st, new(x, y1, z0), new(x, y1, z1), new(xi, y1, z1), new(xi, y1, z0), StuccoLight, StuccoLight, high, high);
        AddQuad(st, new(x, y0, z1), new(x, y0, z0), new(xi, y0, z0), new(xi, y0, z1), PlumDark, PlumDark, low, low);
        AddQuad(st, new(x, y0, z0), new(xi, y0, z0), new(xi, y1, z0), new(x, y1, z0), PlumDark, PlumDark, StuccoLight, StuccoLight);
        AddQuad(st, new(x, y0, z1), new(x, y1, z1), new(xi, y1, z1), new(xi, y0, z1), PlumDark, PlumDark, StuccoLight, StuccoLight);
    }

    private static void AddBack(SurfaceTool st)
    {
        float z = HalfD + 0.02f;
        AddQuad(st, new(-0.9f, 0, z), new(0.9f, 0, z), new(0.9f, 2.6f, z), new(-0.9f, 2.6f, z), Ink, Ink, PlumDark, PlumDark);
        foreach (float x in new[] { -3.5f, 3.5f })
            AddQuad(st, new(x + 0.7f, 4.4f, z), new(x - 0.7f, 4.4f, z),
                new(x - 0.7f, 5.6f, z), new(x + 0.7f, 5.6f, z), GlassWarmLow, GlassWarmHigh, GlassHigh, GlassWarmLow);
        AddQuad(st, new(-4.6f, 3.6f, z), new(4.6f, 3.6f, z), new(4.6f, 3.70f, z), new(-4.6f, 3.70f, z), Pink);
    }

    private static void AddNeon(SurfaceTool st)
    {
        const float z = -5.56f;
        for (int s = -1; s <= 1; s += 2)
        {
            NeonV(st, s * 5.70f, 0.45f, 7.05f, z, Cyan, 0.055f);
            NeonV(st, s * 5.56f, 0.45f, 6.95f, z, Pink, 0.040f);
            NeonH(st, s * HalfW, s * 5.20f, 3.74f, z, Cyan, 0.045f);
        }
        NeonH(st, -5.5f, 5.5f, 3.74f, z, Cyan, 0.045f);
        NeonH(st, -5.5f, 5.5f, 3.86f, z, Pink, 0.032f);
        NeonH(st, -5.8f, 5.8f, 6.72f, z, Pink, 0.040f);
        NeonH(st, -5.8f, 5.8f, 6.84f, z, Cyan, 0.030f);
        NeonH(st, -4.6f, 4.6f, 2.98f, z, Pink, 0.035f);
        // Neon halo around the vinyl crown.
        AddRing(st, new Vector3(0, 8.05f, -5.54f), 1.68f, 1.74f, 18, Cyan);
        AddRing(st, new Vector3(0, 8.05f, -5.56f), 1.76f, 1.80f, 18, Pink);
    }

    private static void NeonV(SurfaceTool st, float x, float y0, float y1, float z, Color c, float w)
        => AddQuad(st, new(x - w, y0, z), new(x + w, y0, z), new(x + w, y1, z), new(x - w, y1, z), c);
    private static void NeonH(SurfaceTool st, float x0, float x1, float y, float z, Color c, float t)
        => AddQuad(st, new(x0, y - t, z), new(x1, y - t, z), new(x1, y + t, z), new(x0, y + t, z), c);

    private static void AddFan(SurfaceTool st, Vector3 c, float r, int n, Color inner, Color outer)
    {
        for (int i = 0; i < n; i++)
        {
            float a0 = i * Mathf.Tau / n;
            float a1 = (i + 1) * Mathf.Tau / n;
            AddTriangle(st, c,
                c + new Vector3(Mathf.Cos(a0) * r, Mathf.Sin(a0) * r, 0),
                c + new Vector3(Mathf.Cos(a1) * r, Mathf.Sin(a1) * r, 0),
                inner, outer, outer);
        }
    }

    private static void AddRing(SurfaceTool st, Vector3 c, float r0, float r1, int n, Color color)
    {
        for (int i = 0; i < n; i++)
        {
            float a0 = i * Mathf.Tau / n;
            float a1 = (i + 1) * Mathf.Tau / n;
            Vector3 d0 = new(Mathf.Cos(a0), Mathf.Sin(a0), 0);
            Vector3 d1 = new(Mathf.Cos(a1), Mathf.Sin(a1), 0);
            AddQuad(st, c + d0 * r0, c + d1 * r0, c + d1 * r1, c + d0 * r1,
                color, color, color.Lightened(0.15f), color.Lightened(0.15f));
        }
    }

    private static void AddQuad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
        => AddQuad(st, a, b, c, d, color, color, color, color);
    private static void AddQuad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
        Color ca, Color cb, Color cc, Color cd)
    {
        st.SetColor(Grade(ca, a)); st.AddVertex(a);
        st.SetColor(Grade(cb, b)); st.AddVertex(b);
        st.SetColor(Grade(cc, c)); st.AddVertex(c);
        st.SetColor(Grade(ca, a)); st.AddVertex(a);
        st.SetColor(Grade(cc, c)); st.AddVertex(c);
        st.SetColor(Grade(cd, d)); st.AddVertex(d);
    }
    private static void AddTriangle(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c,
        Color ca, Color cb, Color cc)
    {
        st.SetColor(Grade(ca, a)); st.AddVertex(a);
        st.SetColor(Grade(cb, b)); st.AddVertex(b);
        st.SetColor(Grade(cc, c)); st.AddVertex(c);
    }
    private static void AddEntranceFrame(SurfaceTool st)
    {
        // Pilasters around the central entry bay.
        AddBox(st, new(-0.35f, 0, -5.12f), new(-0.15f, 3.0f, -4.88f), Trim, Coral, Plum);
        AddBox(st, new(0.15f, 0, -5.12f), new(0.35f, 3.0f, -4.88f), Trim, Coral, Plum);
        // Side bays get lighter jambs.
        foreach (float cx in new[] { -3.55f, 3.55f })
        {
            AddBox(st, new(cx - 0.95f, 0, -5.10f), new(cx - 0.80f, 2.65f, -4.90f), Trim, Coral, Plum);
            AddBox(st, new(cx + 0.80f, 0, -5.10f), new(cx + 0.95f, 2.65f, -4.90f), Trim, Coral, Plum);
        }
        // Warm transom over central entry.
        AddQuad(st, new(-0.95f, 2.95f, -5.08f), new(0.95f, 2.95f, -5.08f),
            new(0.95f, 3.18f, -5.08f), new(-0.95f, 3.18f, -5.08f), GlassWarmLow, GlassWarmLow, GlassWarmHigh, GlassWarmHigh);
    }

    private static void AddLobbyWarmth(SurfaceTool st)
    {
        // Brighter interior glow behind the central bay.
        AddQuad(st, new(-0.90f, 0.20f, -4.95f), new(0.90f, 0.20f, -4.95f),
            new(0.90f, 2.85f, -4.95f), new(-0.90f, 2.85f, -4.95f), GlassWarmLow, GlassWarmLow, GlassWarmHigh, GlassWarmHigh);
        // Side bays warm spill strip at ground.
        foreach (float cx in new[] { -3.55f, 3.55f })
        {
            AddQuad(st, new(cx - 0.75f, 0.10f, -4.96f), new(cx + 0.75f, 0.10f, -4.96f),
                new(cx + 0.75f, 0.28f, -4.96f), new(cx - 0.75f, 0.28f, -4.96f), Amber, Amber, Amber, Amber);
        }
    }

    private static void AddSunshadeLayers(SurfaceTool st)
    {
        // Eyebrow sunshades above storefront awnings.
        AddBox(st, new(-5.45f, 3.34f, -5.58f), new(5.45f, 3.46f, -4.95f), Trim, Coral, Rose);
        // Smaller upper sunshade over side bays.
        foreach (float cx in new[] { -3.55f, 3.55f })
        {
            AddBox(st, new(cx - 0.95f, 4.05f, -5.30f), new(cx + 0.95f, 4.18f, -4.95f), Trim, Coral, Rose);
        }
    }

    private static void AddCrownAccent(SurfaceTool st)
    {
        // Extra stepped crown cap and finials (within existing height).
        AddBox(st, new(-2.0f, H + 1.30f, -5.42f), new(2.0f, H + 1.50f, -4.68f), Trim, Coral, Rose);
        AddBox(st, new(-0.45f, H + 1.50f, -5.38f), new(0.45f, H + 1.90f, -4.72f), Trim, Coral, Rose);
        // Side finial caps.
        AddBox(st, new(-6.10f, H + 0.55f, -5.18f), new(-5.60f, H + 0.90f, -4.66f), Trim, Coral, Plum);
        AddBox(st, new(5.60f, H + 0.55f, -5.18f), new(6.10f, H + 0.90f, -4.66f), Trim, Coral, Plum);
    }

    private static void AddBox(SurfaceTool st, Vector3 min, Vector3 max, Color side, Color top, Color front)
    {
        Vector3 p000 = new(min.X, min.Y, min.Z), p100 = new(max.X, min.Y, min.Z);
        Vector3 p110 = new(max.X, max.Y, min.Z), p010 = new(min.X, max.Y, min.Z);
        Vector3 p001 = new(min.X, min.Y, max.Z), p101 = new(max.X, min.Y, max.Z);
        Vector3 p111 = new(max.X, max.Y, max.Z), p011 = new(min.X, max.Y, max.Z);
        AddQuad(st, p100, p101, p111, p110, side);
        AddQuad(st, p001, p000, p010, p011, side);
        AddQuad(st, p010, p110, p111, p011, top);
        AddQuad(st, p001, p101, p100, p000, front);
        AddQuad(st, p101, p001, p011, p111, front);
        AddQuad(st, p000, p100, p110, p010, front);
    }
    private static Color Grade(Color c, Vector3 p)
    {
        // Baked sun from the front and a soft vertical AO ramp.
        float k = 0.70f + Mathf.Clamp(p.Y / 10.0f, 0f, 1f) * 0.26f;
        if (p.Z > 4.0f) k *= 0.88f;
        return c * new Color(k, k * 0.98f, k * 0.95f);
    }
}
