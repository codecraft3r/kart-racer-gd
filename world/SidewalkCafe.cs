using Godot;

/// <summary>
/// Original Art Deco sidewalk café terrace: a stepped ivory dais with two
/// bistro tables, four chairs and a striped umbrella backed by a fluted deco
/// screen. One unshaded vertex-color surface; the caller supplies a
/// double-sided material. Centered on X/Z, floor at y=0, 2.1 x 3.1 m footprint,
/// 2.66 m tall; the deco screen is on the +Z side. Variant 0 is rose/ivory,
/// variant 1 teal/ivory.
/// </summary>
internal static class SidewalkCafe
{
    private const float DaisHalfW = 1.05f;
    private const float DaisHalfD = 1.55f;
    private const float DaisTop = 0.07f;

    internal static ArrayMesh Build(int variant)
    {
        var p = new CafePalette((variant & 1) == 1);

        using var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        AddDais(st, p);
        AddDecoScreen(st, p);
        AddCrownAccent(st, p);
        AddSunshade(st, p);
        AddWarmth(st, p);
        AddUmbrella(st, p);

        AddTable(st, new Vector3(0f, DaisTop, -0.72f), p);
        AddTable(st, new Vector3(0f, DaisTop, 0.72f), p);

        AddChair(st, new Vector3(-0.54f, DaisTop, -0.72f), -Mathf.Pi * 0.5f, p);
        AddChair(st, new Vector3(0.54f, DaisTop, -0.72f), Mathf.Pi * 0.5f, p);
        AddChair(st, new Vector3(-0.54f, DaisTop, 0.72f), -Mathf.Pi * 0.5f, p);
        AddChair(st, new Vector3(0.54f, DaisTop, 0.72f), Mathf.Pi * 0.5f, p);

        st.Index();
        return st.Commit();
    }

    private static void AddDais(SurfaceTool st, CafePalette p)
    {
        Box(st, new Vector3(-DaisHalfW, 0f, -DaisHalfD), new Vector3(DaisHalfW, DaisTop, DaisHalfD),
            Tone(p.IvoryShade, 0.84f), p.Floor, Tone(p.IvoryShade, 0.74f));

        float y = DaisTop + 0.002f;
        const float inset = 0.07f, band = 0.055f;
        float x0 = -DaisHalfW + inset, x1 = DaisHalfW - inset;
        float z0 = -DaisHalfD + inset, z1 = DaisHalfD - inset;

        // Outer deco border.
        Quad(st, new Vector3(x0, y, z0), new Vector3(x1, y, z0), new Vector3(x1, y, z0 + band), new Vector3(x0, y, z0 + band), p.Accent);
        Quad(st, new Vector3(x0, y, z1 - band), new Vector3(x1, y, z1 - band), new Vector3(x1, y, z1), new Vector3(x0, y, z1), p.Accent);
        Quad(st, new Vector3(x0, y, z0 + band), new Vector3(x0 + band, y, z0 + band), new Vector3(x0 + band, y, z1 - band), new Vector3(x0, y, z1 - band), p.Accent);
        Quad(st, new Vector3(x1 - band, y, z0 + band), new Vector3(x1, y, z0 + band), new Vector3(x1, y, z1 - band), new Vector3(x1 - band, y, z1 - band), p.Accent);

        // Inner brass hairline.
        float y2 = y + 0.001f;
        float i0 = inset + band + 0.025f;
        float jx0 = -DaisHalfW + i0, jx1 = DaisHalfW - i0;
        float jz0 = -DaisHalfD + i0, jz1 = DaisHalfD - i0;
        const float hair = 0.018f;
        Quad(st, new Vector3(jx0, y2, jz0), new Vector3(jx1, y2, jz0), new Vector3(jx1, y2, jz0 + hair), new Vector3(jx0, y2, jz0 + hair), p.BrassDark);
        Quad(st, new Vector3(jx0, y2, jz1 - hair), new Vector3(jx1, y2, jz1 - hair), new Vector3(jx1, y2, jz1), new Vector3(jx0, y2, jz1), p.BrassDark);
        Quad(st, new Vector3(jx0, y2, jz0 + hair), new Vector3(jx0 + hair, y2, jz0 + hair), new Vector3(jx0 + hair, y2, jz1 - hair), new Vector3(jx0, y2, jz1 - hair), p.BrassDark);
        Quad(st, new Vector3(jx1 - hair, y2, jz0 + hair), new Vector3(jx1, y2, jz0 + hair), new Vector3(jx1, y2, jz1 - hair), new Vector3(jx1 - hair, y2, jz1 - hair), p.BrassDark);

        foreach (float sx in new[] { -1f, 1f })
        foreach (float sz in new[] { -1f, 1f })
            DiamondH(st, new Vector3(sx * (x0 + 0.09f), y2, sz * (z0 + 0.09f)), 0.05f, 0.05f, p.Brass, p.BrassDark);

        // Medallion under the parasol pole.
        Ring(st, new Vector3(0f, 0f, 0f), y2, 0.26f, 0.34f, 8, p.Accent, p.AccentLight);
        Ring(st, new Vector3(0f, 0f, 0f), y2 + 0.001f, 0.36f, 0.39f, 8, p.BrassDark, p.Brass);

        // Front fascia frieze.
        float zf = -DaisHalfD - 0.002f;
        Quad(st, new Vector3(-1.0f, 0.012f, zf), new Vector3(1.0f, 0.012f, zf), new Vector3(1.0f, 0.045f, zf), new Vector3(-1.0f, 0.045f, zf), p.AccentDeep, p.AccentDeep, p.Accent, p.Accent);
        for (int i = -2; i <= 2; i++)
        {
            float x = i * 0.30f;
            float h = i == 0 ? 0.055f : 0.035f;
            Quad(st, new Vector3(x - 0.025f, 0.008f, zf - 0.001f), new Vector3(x + 0.025f, 0.008f, zf - 0.001f),
                new Vector3(x + 0.025f, h, zf - 0.001f), new Vector3(x - 0.025f, h, zf - 0.001f),
                p.Brass, p.Brass, p.BrassDark, p.BrassDark);
        }

        foreach (int s in new[] { -1, 1 })
        {
            float xf = s * (DaisHalfW + 0.002f);
            Quad(st, new Vector3(xf, 0.012f, -1.30f), new Vector3(xf, 0.012f, 1.30f),
                new Vector3(xf, 0.045f, 1.30f), new Vector3(xf, 0.045f, -1.30f),
                p.AccentDeep, p.AccentDeep, p.Accent, p.Accent);
        }
    }

    private static void AddDecoScreen(SurfaceTool st, CafePalette p)
    {
        const float zBack = 1.50f;

        // Planter body and dark soil.
        Box(st, new Vector3(-0.92f, DaisTop, 1.30f), new Vector3(0.92f, 0.32f, zBack), p.AccentDeep, p.Ivory, p.Accent);
        Quad(st, new Vector3(-0.86f, 0.321f, 1.34f), new Vector3(0.86f, 0.321f, 1.34f),
            new Vector3(0.86f, 0.321f, 1.48f), new Vector3(-0.86f, 0.321f, 1.48f), p.Green);

        // Stepped screen: wings, shoulders, center pylon.
        Box(st, new Vector3(-0.92f, 0.32f, 1.44f), new Vector3(0.92f, 0.52f, zBack), p.IvoryShade, p.Ivory, p.IvoryShade);
        Box(st, new Vector3(-0.58f, 0.32f, 1.42f), new Vector3(0.58f, 0.70f, zBack), p.Accent, p.Ivory, p.AccentDeep);
        Box(st, new Vector3(-0.26f, 0.32f, 1.40f), new Vector3(0.26f, 0.90f, zBack), p.Ivory, p.Ivory, p.IvoryShade);

        // Fluted center panel.
        for (int i = -2; i <= 2; i++)
        {
            float x = i * 0.08f;
            float top = 0.70f - Mathf.Abs(i) * 0.03f;
            Quad(st, new Vector3(x - 0.018f, 0.38f, 1.398f), new Vector3(x + 0.018f, 0.38f, 1.398f),
                new Vector3(x + 0.018f, top, 1.398f), new Vector3(x - 0.018f, top, 1.398f),
                p.BrassDark, p.BrassDark, p.Brass, p.Brass);
        }

        // Sunburst above the flutes.
        Vector3 fc = new(0f, 0.77f, 1.397f);
        const int rays = 7;
        for (int i = 0; i < rays; i++)
        {
            float a0 = Mathf.Pi * i / rays;
            float a1 = Mathf.Pi * (i + 1) / rays;
            Vector3 d0 = new(Mathf.Cos(a0) * 0.13f, Mathf.Sin(a0) * 0.13f, 0f);
            Vector3 d1 = new(Mathf.Cos(a1) * 0.13f, Mathf.Sin(a1) * 0.13f, 0f);
            Color ray = (i & 1) == 0 ? p.Brass : p.BrassDark;
            Tri(st, fc, fc + d0, fc + d1, p.Brass, ray, ray);
        }

        // Crown cap and finial.
        Box(st, new Vector3(-0.10f, 0.90f, 1.40f), new Vector3(0.10f, 0.96f, zBack), p.Brass, p.Brass, p.BrassDark);
        DiamondV(st, new Vector3(0f, 1.00f, 1.45f), new Vector3(0.05f, 0f, 0f), new Vector3(0f, 0.05f, 0f), p.Brass, p.BrassDark);

        // Fan palms in the planter.
        AddFanPalm(st, new Vector3(-0.68f, 0.321f, 1.36f), 1.0f, p);
        AddFanPalm(st, new Vector3(0.68f, 0.321f, 1.36f), 0.9f, p);
    }

    private static void AddFanPalm(SurfaceTool st, Vector3 b, float s, CafePalette p)
    {
        Vector3 top = b + new Vector3(0f, 0.10f * s, 0f);
        Quad(st, b + new Vector3(-0.015f * s, 0f, 0f), b + new Vector3(0.015f * s, 0f, 0f),
            top + new Vector3(0.010f * s, 0f, 0f), top + new Vector3(-0.010f * s, 0f, 0f),
            p.Green, p.Green, p.GreenLight, p.GreenLight);

        for (int i = -2; i <= 2; i++)
        {
            float a = Mathf.Pi * 0.5f + i * 0.34f;
            Vector3 dir = new(Mathf.Cos(a), Mathf.Sin(a), 0f);
            Vector3 side = new Vector3(-dir.Y, dir.X, 0f) * (0.035f * s);
            Vector3 tip = top + dir * (0.22f * s) + new Vector3(0f, 0f, 0.01f * (i & 1));
            Color baseCol = i == 0 ? p.GreenLight : p.Green;
            Tri(st, top - side, top + side, tip, baseCol, baseCol, p.GreenLight);
        }
    }

    private static void AddUmbrella(SurfaceTool st, CafePalette p)
    {
        Vector3 c = new(0f, 0f, 0f);
        const float poleTop = 2.42f;

        // Base plate, pole and brass collars.
        Disc(st, c, DaisTop + 0.006f, 0.15f, 8, p.BrassDark, p.Brass);
        Prism(st, c, 0.14f, 0.10f, DaisTop + 0.006f, DaisTop + 0.05f, 8, p.Brass, p.BrassDark);
        Prism(st, c, 0.035f, 0.030f, DaisTop + 0.05f, poleTop, 6, p.Iron, p.IronLight);
        Prism(st, c, 0.045f, 0.045f, DaisTop + 0.10f, DaisTop + 0.16f, 6, p.Brass, p.BrassDark);
        Prism(st, c, 0.043f, 0.043f, 1.05f, 1.10f, 6, p.Brass, p.BrassDark);
        Prism(st, c, 0.050f, 0.055f, 2.32f, 2.38f, 6, p.Brass, p.BrassDark);

        const int seg = 8;
        const float hubY = 2.40f, hubR = 0.07f;
        const float midY = 2.31f, midR = 0.56f;
        const float edgeY = 2.14f, edgeR = 1.02f;

        for (int i = 0; i < seg; i++)
        {
            float a0 = i * Mathf.Tau / seg;
            float a1 = (i + 1) * Mathf.Tau / seg;
            float am = (a0 + a1) * 0.5f;

            Vector3 h0 = new(Mathf.Cos(a0) * hubR, hubY, Mathf.Sin(a0) * hubR);
            Vector3 h1 = new(Mathf.Cos(a1) * hubR, hubY, Mathf.Sin(a1) * hubR);
            Vector3 m0 = new(Mathf.Cos(a0) * midR, midY, Mathf.Sin(a0) * midR);
            Vector3 m1 = new(Mathf.Cos(a1) * midR, midY, Mathf.Sin(a1) * midR);
            Vector3 e0 = new(Mathf.Cos(a0) * edgeR, edgeY, Mathf.Sin(a0) * edgeR);
            Vector3 e1 = new(Mathf.Cos(a1) * edgeR, edgeY, Mathf.Sin(a1) * edgeR);

            bool even = (i & 1) == 0;
            Color main = even ? p.Ivory : p.Accent;
            Color light = even ? p.Ivory : p.AccentLight;
            Color deep = even ? p.IvoryShade : p.AccentDeep;

            Quad(st, h0, h1, m1, m0, light, light, main, main);
            Quad(st, m0, m1, e1, e0, main, main, deep, deep);

            // Scalloped valance.
            float vr = edgeR - 0.012f;
            Vector3 d0 = new(Mathf.Cos(a0) * vr, edgeY - 0.13f, Mathf.Sin(a0) * vr);
            Vector3 d1 = new(Mathf.Cos(a1) * vr, edgeY - 0.13f, Mathf.Sin(a1) * vr);
            Vector3 dip = new(Mathf.Cos(am) * vr, edgeY - 0.18f, Mathf.Sin(am) * vr);
            Quad(st, e0, e1, d1, d0, deep, deep, main, main);
            Tri(st, d0, d1, dip, main, main, deep);
        }

        // Brass edge trim and finial.
        Ring(st, c, edgeY + 0.004f, edgeR - 0.025f, edgeR + 0.004f, seg, p.Brass, p.BrassDark);
        Prism(st, c, 0.055f, 0.010f, hubY, 2.58f, 6, p.Brass, p.BrassDark);
        Disc(st, c, 2.58f, 0.010f, 6, p.Brass, p.BrassDark);
        Prism(st, c, 0.026f, 0.004f, 2.58f, 2.66f, 6, p.Brass, p.BrassDark);
        Disc(st, c, 2.66f, 0.004f, 6, p.Brass, p.BrassDark);
    }

    private static void AddTable(SurfaceTool st, Vector3 b, CafePalette p)
    {
        Vector3 c = new(b.X, 0f, b.Z);
        float y = b.Y;

        // Foot and splayed toes.
        Disc(st, c, y + 0.006f, 0.17f, 8, p.BrassDark, p.Brass);
        Prism(st, c, 0.17f, 0.13f, y + 0.006f, y + 0.035f, 8, p.Brass, p.BrassDark);
        for (int i = 0; i < 4; i++)
        {
            float a = i * Mathf.Pi * 0.5f + Mathf.Pi * 0.25f;
            Vector3 d = new(Mathf.Cos(a), 0f, Mathf.Sin(a));
            Vector3 s = new(-d.Z, 0f, d.X);
            Vector3 inner = new(c.X + d.X * 0.05f, y + 0.012f, c.Z + d.Z * 0.05f);
            Vector3 outer = new(c.X + d.X * 0.24f, y + 0.008f, c.Z + d.Z * 0.24f);
            Vector3 side = s * 0.03f;
            Quad(st, inner - side, inner + side, outer + side * 0.4f, outer - side * 0.4f,
                p.IronLight, p.IronLight, p.Iron, p.Iron);
        }

        // Stem, collars and flared top support.
        Prism(st, c, 0.032f, 0.024f, y + 0.035f, y + 0.60f, 6, p.Iron, p.IronLight);
        Prism(st, c, 0.045f, 0.045f, y + 0.14f, y + 0.18f, 6, p.Brass, p.BrassDark);
        Prism(st, c, 0.040f, 0.040f, y + 0.50f, y + 0.54f, 6, p.Brass, p.BrassDark);
        Prism(st, c, 0.07f, 0.16f, y + 0.56f, y + 0.60f, 8, p.BrassDark, p.Brass);

        // Octagonal top with an inlaid ivory center.
        Prism(st, c, 0.26f, 0.24f, y + 0.60f, y + 0.635f, 8, p.AccentDeep, p.Accent);
        Disc(st, c, y + 0.635f, 0.24f, 8, p.Accent, p.AccentLight);
        Disc(st, c, y + 0.637f, 0.16f, 8, p.Ivory, p.IvoryShade);
        Disc(st, c, y + 0.639f, 0.045f, 8, p.Brass, p.BrassDark);

        // Bud vase and bloom.
        Vector3 v = new(c.X + 0.10f, y + 0.639f, c.Z + 0.06f);
        Prism(st, v, 0.020f, 0.010f, v.Y, v.Y + 0.065f, 6, p.Brass, p.BrassDark);
        Disc(st, v, v.Y + 0.065f, 0.010f, 6, p.Brass, p.BrassDark);
        Vector3 bloom = v + new Vector3(0f, 0.11f, 0f);
        DiamondV(st, bloom, new Vector3(0.040f, 0f, 0f), new Vector3(0f, 0.045f, 0f), p.Accent, p.AccentLight);
        DiamondV(st, bloom, new Vector3(0f, 0f, 0.040f), new Vector3(0f, 0.045f, 0f), p.AccentLight, p.Accent);
    }

    private static void AddChair(SurfaceTool st, Vector3 b, float yaw, CafePalette p)
    {
        float ca = Mathf.Cos(yaw), sa = Mathf.Sin(yaw);
        Vector3 P(float x, float y, float z) => b + new Vector3(x * ca + z * sa, y, -x * sa + z * ca);
        Vector3 ex = new(ca, 0f, -sa), ez = new(sa, 0f, ca);
        Color iron = p.Iron, ironHi = p.IronLight;

        void Leg(float x, float z0, float z1, float top)
        {
            Vector3 a = P(x, 0f, z0), d = P(x * 1.08f, top, z1);
            Strut(st, a, d, ex, 0.013f, iron, ironHi);
            Strut(st, a, d, ez, 0.013f, ironHi, iron);
        }
        Leg(-0.13f, -0.11f, -0.13f, 0.38f);
        Leg(0.13f, -0.11f, -0.13f, 0.38f);
        Leg(-0.13f, 0.10f, 0.10f, 0.42f);
        Leg(0.13f, 0.10f, 0.10f, 0.42f);

        // Seat and its front/rear lips.
        Vector3 sfl = P(-0.15f, 0.44f, -0.13f), sfr = P(0.15f, 0.44f, -0.13f);
        Vector3 srr = P(0.14f, 0.44f, 0.11f), srl = P(-0.14f, 0.44f, 0.11f);
        Quad(st, sfl, sfr, srr, srl, p.AccentLight, p.AccentLight, p.Accent, p.Accent);
        Quad(st, P(-0.15f, 0.38f, -0.13f), P(0.15f, 0.38f, -0.13f), sfr, sfl,
            p.AccentDeep, p.AccentDeep, p.AccentLight, p.AccentLight);
        Quad(st, P(-0.14f, 0.38f, 0.11f), srl, srr, P(0.14f, 0.38f, 0.11f),
            p.AccentDeep, p.Accent, p.Accent, p.AccentDeep);

        // Back stiles.
        Vector3 bl = P(-0.13f, 0.42f, 0.10f), br = P(0.13f, 0.42f, 0.10f);
        Vector3 tl = P(-0.15f, 0.80f, 0.16f), tr = P(0.15f, 0.80f, 0.16f);
        Strut(st, bl, tl, ex, 0.014f, iron, ironHi);
        Strut(st, br, tr, ex, 0.014f, iron, ironHi);
        Strut(st, bl, tl, ez, 0.011f, ironHi, iron);
        Strut(st, br, tr, ez, 0.011f, ironHi, iron);

        // Top crest and three deco slats.
        Quad(st, P(-0.17f, 0.79f, 0.16f), P(0.17f, 0.79f, 0.16f),
            P(0.14f, 0.87f, 0.18f), P(-0.14f, 0.87f, 0.18f),
            p.Accent, p.Accent, p.AccentLight, p.AccentLight);
        for (int i = 0; i < 3; i++)
        {
            float y = 0.52f + i * 0.09f;
            Color col = i == 1 ? p.Ivory : p.Accent;
            Quad(st, P(-0.12f, y, 0.145f), P(0.12f, y, 0.145f),
                P(0.12f, y + 0.028f, 0.15f), P(-0.12f, y + 0.028f, 0.15f),
                col, col, Tone(col, 0.90f), Tone(col, 0.90f));
        }

        // Crest medallion and stretchers.
        DiamondV(st, P(0f, 0.83f, 0.185f), ex * 0.035f, Vector3.Up * 0.035f, p.Brass, p.BrassDark);
        Strut(st, P(-0.13f, 0.18f, -0.11f), P(-0.13f, 0.18f, 0.10f), Vector3.Up, 0.009f, iron, ironHi);
        Strut(st, P(0.13f, 0.18f, -0.11f), P(0.13f, 0.18f, 0.10f), Vector3.Up, 0.009f, ironHi, iron);
        Strut(st, P(-0.13f, 0.20f, -0.12f), P(0.13f, 0.20f, -0.12f), Vector3.Up, 0.009f, iron, ironHi);
    }

    private static void Quad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color ca, Color cb, Color cc, Color cd)
    {
        st.SetColor(ca); st.AddVertex(a);
        st.SetColor(cb); st.AddVertex(b);
        st.SetColor(cc); st.AddVertex(c);
        st.SetColor(ca); st.AddVertex(a);
        st.SetColor(cc); st.AddVertex(c);
        st.SetColor(cd); st.AddVertex(d);
    }

    private static void Quad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col)
        => Quad(st, a, b, c, d, col, col, col, col);

    private static void Tri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Color ca, Color cb, Color cc)
    {
        st.SetColor(ca); st.AddVertex(a);
        st.SetColor(cb); st.AddVertex(b);
        st.SetColor(cc); st.AddVertex(c);
    }

    private static void Strut(SurfaceTool st, Vector3 a, Vector3 b, Vector3 side, float halfW, Color ca, Color cb)
    {
        Vector3 s = side.Normalized() * halfW;
        Quad(st, a - s, a + s, b + s, b - s, ca, ca, cb, cb);
    }

    private static void AddCrownAccent(SurfaceTool st, CafePalette p)
    {
        // Reinforced Deco crown on the screen.
        Box(st, new Vector3(-0.16f, 0.90f, 1.40f), new Vector3(0.16f, 1.02f, 1.50f), p.Brass, p.Brass, p.BrassDark);
        Quad(st, new Vector3(-0.22f, 0.96f, 1.398f), new Vector3(0.22f, 0.96f, 1.398f),
            new Vector3(0.22f, 1.00f, 1.398f), new Vector3(-0.22f, 1.00f, 1.398f), p.Accent, p.Accent, p.AccentLight, p.AccentLight);
        // Small finial.
        DiamondV(st, new Vector3(0f, 1.08f, 1.45f), new Vector3(0.06f, 0f, 0f), new Vector3(0f, 0.06f, 0f), p.Brass, p.BrassDark);
    }

    private static void AddSunshade(SurfaceTool st, CafePalette p)
    {
        // Front sunshade/awning strip over the dais edge.
        Box(st, new Vector3(-0.95f, 0.92f, -1.55f), new Vector3(0.95f, 0.98f, -1.25f), p.Accent, p.AccentLight, p.AccentDeep);
        Quad(st, new Vector3(-0.95f, 0.86f, -1.56f), new Vector3(0.95f, 0.86f, -1.56f),
            new Vector3(0.95f, 0.92f, -1.56f), new Vector3(-0.95f, 0.92f, -1.56f), p.AccentDeep, p.AccentDeep, p.Accent, p.Accent);
    }

    private static void AddWarmth(SurfaceTool st, CafePalette p)
    {
        // Warm interior glow on the screen back.
        Quad(st, new Vector3(-0.82f, 0.34f, 1.498f), new Vector3(0.82f, 0.34f, 1.498f),
            new Vector3(0.82f, 0.88f, 1.498f), new Vector3(-0.82f, 0.88f, 1.498f), p.AccentLight, p.AccentLight, p.Ivory, p.Ivory);
    }

    private static void Box(SurfaceTool st, Vector3 min, Vector3 max, Color side, Color top, Color front)
    {
        Vector3 p000 = new(min.X, min.Y, min.Z), p100 = new(max.X, min.Y, min.Z);
        Vector3 p110 = new(max.X, max.Y, min.Z), p010 = new(min.X, max.Y, min.Z);
        Vector3 p001 = new(min.X, min.Y, max.Z), p101 = new(max.X, min.Y, max.Z);
        Vector3 p111 = new(max.X, max.Y, max.Z), p011 = new(min.X, max.Y, max.Z);
        Quad(st, p100, p101, p111, p110, Tone(side, 0.92f));
        Quad(st, p001, p000, p010, p011, Tone(side, 0.84f));
        Quad(st, p010, p110, p111, p011, top);
        Quad(st, p001, p101, p100, p000, Tone(front, 0.68f));
        Quad(st, p101, p001, p011, p111, front);
        Quad(st, p000, p100, p110, p010, Tone(front, 0.88f));
    }

    private static void Prism(SurfaceTool st, Vector3 c, float r0, float r1, float y0, float y1, int n, Color a, Color b)
    {
        for (int i = 0; i < n; i++)
        {
            float a0 = i * Mathf.Tau / n;
            float a1 = (i + 1) * Mathf.Tau / n;
            Vector3 d0 = new(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
            Vector3 d1 = new(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
            Vector3 p0 = new(c.X + d0.X * r0, y0, c.Z + d0.Z * r0);
            Vector3 p1 = new(c.X + d1.X * r0, y0, c.Z + d1.Z * r0);
            Vector3 q1 = new(c.X + d1.X * r1, y1, c.Z + d1.Z * r1);
            Vector3 q0 = new(c.X + d0.X * r1, y1, c.Z + d0.Z * r1);
            Color ca = (i & 1) == 0 ? a : b;
            Color cb = (i & 1) == 0 ? b : a;
            Quad(st, p0, p1, q1, q0, ca, ca, cb, cb);
        }
    }

    private static void Disc(SurfaceTool st, Vector3 c, float y, float r, int n, Color center, Color edge)
    {
        Vector3 ctr = new(c.X, y, c.Z);
        for (int i = 0; i < n; i++)
        {
            float a0 = i * Mathf.Tau / n, a1 = (i + 1) * Mathf.Tau / n;
            Vector3 p0 = ctr + new Vector3(Mathf.Cos(a0) * r, 0f, Mathf.Sin(a0) * r);
            Vector3 p1 = ctr + new Vector3(Mathf.Cos(a1) * r, 0f, Mathf.Sin(a1) * r);
            Tri(st, ctr, p0, p1, center, edge, edge);
        }
    }

    private static void Ring(SurfaceTool st, Vector3 c, float y, float r0, float r1, int n, Color a, Color b)
    {
        for (int i = 0; i < n; i++)
        {
            float a0 = i * Mathf.Tau / n, a1 = (i + 1) * Mathf.Tau / n;
            Vector3 d0 = new(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
            Vector3 d1 = new(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
            Vector3 p0 = new(c.X + d0.X * r0, y, c.Z + d0.Z * r0);
            Vector3 p1 = new(c.X + d1.X * r0, y, c.Z + d1.Z * r0);
            Vector3 q1 = new(c.X + d1.X * r1, y, c.Z + d1.Z * r1);
            Vector3 q0 = new(c.X + d0.X * r1, y, c.Z + d0.Z * r1);
            Quad(st, p0, p1, q1, q0, a, a, b, b);
        }
    }

    private static void DiamondH(SurfaceTool st, Vector3 c, float ax, float az, Color edge, Color center)
    {
        Vector3 p0 = c + new Vector3(-ax, 0f, 0f);
        Vector3 p1 = c + new Vector3(0f, 0f, az);
        Vector3 p2 = c + new Vector3(ax, 0f, 0f);
        Vector3 p3 = c + new Vector3(0f, 0f, -az);
        Tri(st, p0, p1, c, edge, edge, center);
        Tri(st, p1, p2, c, edge, edge, center);
        Tri(st, p2, p3, c, edge, edge, center);
        Tri(st, p3, p0, c, edge, edge, center);
    }

    private static void DiamondV(SurfaceTool st, Vector3 c, Vector3 ax, Vector3 ay, Color edge, Color center)
    {
        Vector3 p0 = c - ax, p1 = c + ay, p2 = c + ax, p3 = c - ay;
        Tri(st, p0, p1, c, edge, edge, center);
        Tri(st, p1, p2, c, edge, edge, center);
        Tri(st, p2, p3, c, edge, edge, center);
        Tri(st, p3, p0, c, edge, edge, center);
    }

    private static Color Tone(Color c, float k)
        => new(Mathf.Min(1f, c.R * k), Mathf.Min(1f, c.G * k), Mathf.Min(1f, c.B * k));

    private sealed class CafePalette
    {
        internal readonly Color Accent, AccentDeep, AccentLight;
        internal readonly Color Ivory, IvoryShade;
        internal readonly Color Brass, BrassDark;
        internal readonly Color Iron, IronLight;
        internal readonly Color Floor, Green, GreenLight;

        internal CafePalette(bool teal)
        {
            if (teal)
            {
                Accent = new(0.13f, 0.62f, 0.64f);
                AccentDeep = new(0.05f, 0.34f, 0.40f);
                AccentLight = new(0.48f, 0.88f, 0.84f);
                Green = new(0.14f, 0.38f, 0.20f);
                GreenLight = new(0.42f, 0.66f, 0.30f);
            }
            else
            {
                Accent = new(0.91f, 0.32f, 0.49f);
                AccentDeep = new(0.62f, 0.14f, 0.33f);
                AccentLight = new(1.00f, 0.62f, 0.72f);
                Green = new(0.12f, 0.36f, 0.27f);
                GreenLight = new(0.38f, 0.64f, 0.40f);
            }
            Ivory = new(0.98f, 0.94f, 0.85f);
            IvoryShade = new(0.86f, 0.81f, 0.71f);
            Brass = new(0.92f, 0.73f, 0.34f);
            BrassDark = new(0.58f, 0.42f, 0.17f);
            Iron = new(0.14f, 0.13f, 0.16f);
            IronLight = new(0.31f, 0.29f, 0.33f);
            Floor = new(0.94f, 0.90f, 0.81f);
        }
    }
}