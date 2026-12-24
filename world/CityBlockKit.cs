using Godot;
using System.Collections.Generic;
using Side = KitBrush.Side;

/// <summary>
/// PAIN TAXI's own block kit: twelve procedural Art Deco / Streamline Moderne
/// buildings for the interior city blocks, replacing the imported Kenney
/// industrial pack. Every variant is one unshaded, vertex-coloured ArrayMesh
/// surface shared through MultiMesh batches and graded by facade_finish; the
/// shop front faces local -Z. Dimensions are metres at native scale.
/// </summary>
internal static class CityBlockKit
{
    internal const int VariantCount = 12;

    internal readonly struct Roof
    {
        public readonly float Top;
        public readonly float HalfX;
        public readonly float HalfZ;

        internal Roof(float top, float halfX, float halfZ)
        {
            Top = top;
            HalfX = halfX;
            HalfZ = halfZ;
        }

        internal bool HoldsProps => HalfX > 1.2f && HalfZ > 1.2f;
    }

    private enum Crown { Slab, Stepped, Deck, Ziggurat, Spire, TwinPylon }
    private enum Sign { Marquee, RoofSign, Blade }

    private const float BaseHeight = 0.52f;
    private const float DoorWidth = 1.78f;
    private const float DoorHeight = 2.95f;

    // ---------------------------------------------------------------- specs

    private sealed class Spec
    {
        public int Id;
        public float Hw, Hd, Ground, FloorH;
        public int Floors, WinCols, SideCols;
        public float Top => Ground + Floors * FloorH;
        public Palette Pal;
        public string Word = "";
        public Crown Crown;
        public Sign Sign;
        public bool Eyebrows, Ribbon, Fins, CenterFin, Awning;
    }

    private readonly record struct Tier(float Hw, float Hd, int Floors);

    private static Spec SpecFor(int variant) => variant switch
    {
        0 => new Spec { Id = 0, Hw = 4.9f, Hd = 4.2f, Ground = 4.5f, Floors = 1, FloorH = 3.5f, WinCols = 3, SideCols = 2, Pal = Palettes.Pink(), Word = "TIKI", Crown = Crown.Slab, Sign = Sign.Marquee, Fins = true, Awning = true },
        1 => new Spec { Id = 1, Hw = 4.5f, Hd = 4.4f, Ground = 4.3f, Floors = 2, FloorH = 3.35f, WinCols = 3, SideCols = 2, Pal = Palettes.Mint(), Word = "SURF", Crown = Crown.Stepped, Sign = Sign.Blade, Fins = true, Awning = true },
        2 => new Spec { Id = 2, Hw = 5.1f, Hd = 4.1f, Ground = 4.6f, Floors = 1, FloorH = 3.6f, WinCols = 4, SideCols = 2, Pal = Palettes.Peach(), Word = "DECO", Crown = Crown.Deck, Sign = Sign.Marquee, Fins = true, CenterFin = true },
        3 => new Spec { Id = 3, Hw = 4.6f, Hd = 4.4f, Ground = 4.3f, Floors = 2, FloorH = 3.4f, WinCols = 3, SideCols = 2, Pal = Palettes.Lilac(), Word = "PALMS", Crown = Crown.Deck, Sign = Sign.RoofSign, Fins = true, CenterFin = true },
        4 => new Spec { Id = 4, Hw = 4.8f, Hd = 4.4f, Ground = 4.3f, Floors = 4, FloorH = 3.1f, WinCols = 3, SideCols = 2, Pal = Palettes.Mint(), Word = "CABANA", Crown = Crown.Stepped, Sign = Sign.Marquee, Eyebrows = true, Fins = true },
        5 => new Spec { Id = 5, Hw = 5.0f, Hd = 4.3f, Ground = 4.2f, Floors = 4, FloorH = 3.1f, WinCols = 4, SideCols = 3, Pal = Palettes.Pink(), Word = "CORAL", Crown = Crown.Slab, Sign = Sign.RoofSign, Eyebrows = true, Fins = true },
        6 => new Spec { Id = 6, Hw = 4.6f, Hd = 4.4f, Ground = 4.3f, Floors = 5, FloorH = 3.05f, WinCols = 3, SideCols = 2, Pal = Palettes.Peach(), Word = "OCEAN", Crown = Crown.Slab, Sign = Sign.Marquee, Eyebrows = true, CenterFin = true },
        7 => new Spec { Id = 7, Hw = 4.7f, Hd = 4.3f, Ground = 4.3f, Floors = 6, FloorH = 3.0f, WinCols = 3, SideCols = 2, Pal = Palettes.Lilac(), Word = "AVALON", Crown = Crown.Stepped, Sign = Sign.RoofSign, Eyebrows = true, Fins = true, CenterFin = true },
        8 => new Spec { Id = 8, Hw = 5.1f, Hd = 4.9f, Ground = 4.5f, Floors = 6, FloorH = 3.1f, WinCols = 4, SideCols = 3, Pal = Palettes.Mint(), Word = "NEPTUNE", Crown = Crown.Ziggurat, Sign = Sign.Blade, Eyebrows = true, Fins = true },
        9 => new Spec { Id = 9, Hw = 4.8f, Hd = 4.6f, Ground = 4.4f, Floors = 6, FloorH = 3.1f, WinCols = 3, SideCols = 3, Pal = Palettes.Pink(), Word = "BEACON", Crown = Crown.Spire, Sign = Sign.RoofSign, Eyebrows = true, CenterFin = true },
        10 => new Spec { Id = 10, Hw = 4.9f, Hd = 4.6f, Ground = 4.4f, Floors = 5, FloorH = 3.1f, WinCols = 3, SideCols = 2, Pal = Palettes.Peach(), Word = "COLONY", Crown = Crown.TwinPylon, Sign = Sign.Marquee, Eyebrows = true, Fins = true },
        11 => new Spec { Id = 11, Hw = 4.9f, Hd = 4.7f, Ground = 4.6f, Floors = 7, FloorH = 3.05f, WinCols = 4, SideCols = 2, Pal = Palettes.Lilac(), Word = "MARLIN", Crown = Crown.Deck, Sign = Sign.RoofSign, Eyebrows = true, Ribbon = true, Fins = true },
        _ => new Spec { Id = 0, Hw = 4.8f, Hd = 4.4f, Ground = 4.3f, Floors = 3, FloorH = 3.1f, WinCols = 3, SideCols = 2, Pal = Palettes.Pink(), Word = "DECO", Crown = Crown.Slab, Sign = Sign.Marquee, Eyebrows = true, Fins = true },
    };

    // Floor plates for each tier. Their widths add up to the original Spec
    // height, so the street rhythm and collision envelopes do not grow. A
    // revision adds a narrow upper shaft over a broad podium to the mid-rises
    // and towers; the low shopfronts retain their single-volume silhouette.
    private static Tier[] TiersFor(Spec s) => s.Id switch
    {
        4 => new[] { new Tier(4.80f, 4.40f, 2), new Tier(4.22f, 3.86f, 2) },
        6 => new[] { new Tier(4.60f, 4.40f, 3), new Tier(4.05f, 3.84f, 2) },
        7 => new[] { new Tier(4.70f, 4.30f, 3), new Tier(4.12f, 3.74f, 2), new Tier(3.62f, 3.34f, 1) },
        8 => new[] { new Tier(5.10f, 4.90f, 3), new Tier(4.38f, 4.18f, 2), new Tier(3.88f, 3.68f, 1) },
        9 => new[] { new Tier(4.80f, 4.60f, 3), new Tier(3.92f, 3.78f, 3) },
        10 => new[] { new Tier(4.90f, 4.60f, 2), new Tier(4.14f, 3.90f, 3) },
        11 => new[] { new Tier(4.90f, 4.70f, 3), new Tier(4.30f, 4.16f, 2), new Tier(3.80f, 3.68f, 2) },
        _ => new[] { new Tier(s.Hw, s.Hd, s.Floors) },
    };

    private static Spec TierSpec(Spec source, Tier tier, float ground) => new()
    {
        Id = source.Id, Hw = tier.Hw, Hd = tier.Hd, Ground = ground, FloorH = source.FloorH,
        Floors = tier.Floors, WinCols = source.WinCols, SideCols = source.SideCols, Pal = source.Pal,
        Word = source.Word, Crown = source.Crown, Sign = source.Sign,
        Eyebrows = source.Eyebrows, Ribbon = source.Ribbon, Fins = source.Fins,
        CenterFin = source.CenterFin, Awning = source.Awning,
    };

    internal static Roof RoofFor(int variant)
    {
        Spec s = SpecFor(variant);
        Tier topTier = TiersFor(s)[^1];
        bool open = s.Crown is Crown.Slab or Crown.Stepped or Crown.Deck;
        if (!open) return new Roof(s.Top, 0f, 0f);
        float frontReserve = s.Sign == Sign.RoofSign ? 1.30f : (s.Crown == Crown.Deck ? 0.72f : 1.02f);
        return new Roof(s.Top, topTier.Hw - 0.66f, topTier.Hd - frontReserve);
    }

    // ---------------------------------------------------------------- build

    internal static ArrayMesh Build(int variant)
    {
        Spec s = SpecFor(variant);
        var b = new KitBrush(s.Hw, s.Hd, s.Top + 3.2f);
        Tier[] tiers = TiersFor(s);
        Spec current = TierSpec(s, tiers[0], s.Ground);

        AddShell(b, current, 0f);
        AddBaseBand(b, s);
        AddStorefront(b, s);
        AddSideFrontage(b, s, Side.Left);
        AddSideFrontage(b, s, Side.Right);
        AddBackService(b, s);
        AddUpperFloors(b, current);
        AddFins(b, current, BaseHeight);

        for (int i = 1; i < tiers.Length; i++)
        {
            AddTerrace(b, current);
            float level = current.Top;
            current = TierSpec(s, tiers[i], level);
            b.SetExtents(current.Hw, current.Hd);
            AddShell(b, current, level);
            AddUpperFloors(b, current);
            AddFins(b, current, level);
        }

        AddRoofCrown(b, current);
        b.SetExtents(current.Hw, current.Hd);
        if (s.Sign == Sign.RoofSign) AddRoofSign(b, current);
        b.SetExtents(s.Hw, s.Hd);
        if (s.Sign == Sign.Blade) AddBladeSign(b, s);
        return b.Commit($"CityBlock{variant:00}");
    }

    private static void AddShell(KitBrush b, Spec s, float fromY = 0f)
    {
        Palette p = s.Pal;
        float h = s.Top;
        float mid = Mathf.Lerp(fromY, h, 0.58f);
        float cap = Mathf.Max(fromY + 0.8f, h - 1.15f);
        // Lower body darker, middle lighter, top cap darker again for a readable value stack.
        b.Wall(Side.Front, -s.Hw, s.Hw, fromY, mid, p.WallDark, p.WallShade);
        b.Wall(Side.Front, -s.Hw, s.Hw, mid, cap, p.WallShade, p.WallLight);
        b.Wall(Side.Front, -s.Hw, s.Hw, cap, h, p.WallShade * 0.92f, p.Wall * 0.88f);
        b.Wall(Side.Back, s.Hw, -s.Hw, fromY, mid, p.WallDark, p.WallShade * 0.96f);
        b.Wall(Side.Back, s.Hw, -s.Hw, mid, cap, p.WallShade, p.Wall);
        b.Wall(Side.Back, s.Hw, -s.Hw, cap, h, p.WallShade * 0.90f, p.Wall * 0.86f);
        b.Wall(Side.Left, -s.Hd, s.Hd, fromY, mid, p.WallShade * 0.90f, p.Wall * 0.94f);
        b.Wall(Side.Left, -s.Hd, s.Hd, mid, cap, p.Wall * 0.94f, p.WallLight * 0.94f);
        b.Wall(Side.Left, -s.Hd, s.Hd, cap, h, p.WallShade * 0.88f, p.Wall * 0.86f);
        b.Wall(Side.Right, s.Hd, -s.Hd, fromY, mid, p.WallShade * 0.90f, p.Wall * 0.94f);
        b.Wall(Side.Right, s.Hd, -s.Hd, mid, cap, p.Wall * 0.94f, p.WallLight * 0.94f);
        b.Wall(Side.Right, s.Hd, -s.Hd, cap, h, p.WallShade * 0.88f, p.Wall * 0.86f);
        // Roof deck inside the parapet.
        b.QuadN(new Vector3(-s.Hw, h, -s.Hd), new Vector3(s.Hw, h, -s.Hd),
            new Vector3(s.Hw, h, s.Hd), new Vector3(-s.Hw, h, s.Hd), Vector3.Up,
            p.RoofDark, p.RoofDark, p.Roof, p.Roof);
    }

    private static void AddBaseBand(KitBrush b, Spec s)
    {
        Palette p = s.Pal;
        b.Box(new Vector3(-s.Hw - 0.07f, 0f, -s.Hd - 0.07f), new Vector3(s.Hw + 0.07f, BaseHeight, s.Hd + 0.07f),
            p.Base, p.Base, p.Base);
        // String course between shopfront and upper floors, all four faces.
        float y0 = s.Ground - 0.30f, y1 = s.Ground - 0.10f;
        b.Box(new Vector3(-s.Hw - 0.05f, y0, -s.Hd - 0.05f), new Vector3(s.Hw + 0.05f, y1, s.Hd + 0.05f),
            p.AccentDark, p.Accent, p.Accent);
    }

    private static void AddStorefront(KitBrush b, Spec s)
    {
        Palette p = s.Pal;
        float span = s.Hw - 1.08f;
        float doorTop = BaseHeight + DoorHeight;
        float transomY = doorTop + 0.10f;

        // Entrance: frame, two leaves, glazed transom.
        b.Panel(Side.Front, 0f, BaseHeight - 0.03f, DoorWidth + 0.30f, DoorHeight + 0.08f, 0.02f, p.TrimDark, p.TrimLight);
        b.Panel(Side.Front, 0f, BaseHeight, DoorWidth, DoorHeight, 0.05f, p.DoorDark, p.Door);
        b.Panel(Side.Front, 0f, BaseHeight, 0.09f, DoorHeight, 0.065f, p.Ink, p.Ink);
        b.Panel(Side.Front, 0.42f, 1.55f, 0.09f, 0.46f, 0.075f, p.TrimLight, p.TrimLight);
        b.Panel(Side.Front, -0.42f, 1.55f, 0.09f, 0.46f, 0.075f, p.TrimLight, p.TrimLight);
        b.Panel(Side.Front, 0f, transomY, DoorWidth + 0.12f, 0.40f, 0.05f, p.GlassDark, p.Glass);

        // Display windows either side of the door.
        float winY = 0.95f, winH = 2.32f;
        float inner = DoorWidth * 0.5f + 0.42f;
        for (int sign = -1; sign <= 1; sign += 2)
        {
            float w = span - inner;
            if (w < 0.85f) continue;
            float u = sign * (inner + w * 0.5f);
            b.Panel(Side.Front, u, winY - 0.14f, w + 0.26f, winH + 0.28f, 0.02f, p.TrimDark, p.TrimLight);
            b.Panel(Side.Front, u, winY, w, winH, 0.045f, p.ShopGlassDark, p.ShopGlass);
            int panes = Mathf.Max(1, Mathf.RoundToInt(w / 1.45f));
            for (int i = 1; i < panes; i++)
                b.Panel(Side.Front, u - w * 0.5f + w * i / panes, winY, 0.09f, winH, 0.06f, p.Trim, p.TrimLight);
            b.Panel(Side.Front, u, BaseHeight, w + 0.2f, 0.34f, 0.035f, p.Base, p.Base);
            // Interior light strip under the head of the display window.
            b.Panel(Side.Front, u, winY + winH - 0.16f, w - 0.20f, 0.10f, 0.055f, p.Glass, p.Glass);
        }

        if (s.Sign == Sign.Marquee)
        {
            const float WordPx = 0.102f;
            float wordW = ((s.Word.Length * 6 - 1) * WordPx) + 1.3f * WordPx;
            float signHalf = wordW * 0.5f + 0.34f;
            float mw = Mathf.Clamp(signHalf + 0.25f, 2.2f, s.Hw - 1.0f);
            float slabY = Mathf.Min(s.Ground - 0.66f, 3.52f);
            float depth = 1.05f, thick = 0.26f;
            float zFront = -s.Hd - depth;
            // Slab: accent top, dark sides, warm lit soffit.
            b.Box(new Vector3(-mw, slabY, zFront), new Vector3(mw, slabY + thick, -s.Hd + 0.04f),
                p.AccentDark, p.Accent, p.AccentDark, p.Glass);
            // Fascia band with a centred ink sign panel and neon tube border.
            float fy0 = slabY + thick, fh = 0.98f;
            b.Box(new Vector3(-mw, fy0, zFront), new Vector3(mw, fy0 + fh, zFront + 0.18f),
                p.Ink, p.Accent, p.Ink);
            float frameOff = depth + 0.012f;
            b.Panel(Side.Front, 0f, fy0 + 0.10f, signHalf * 2f, fh - 0.20f, frameOff - 0.006f, p.Ink, p.InkLight);
            AddNeonFrame(b, Side.Front, -signHalf, signHalf, fy0 + 0.10f, fy0 + fh - 0.10f, frameOff, p.NeonA, 0.06f);
            AddHorizontalWord(b, s.Word, 0f, fy0 + fh * 0.5f, zFront - 0.014f, WordPx, p.SignLit, p.Ink);
            foreach (int sign in new[] { -1, 1 })
            {
                float px = sign * (mw - 0.30f);
                b.Box(new Vector3(px - 0.075f, 0f, zFront + 0.10f), new Vector3(px + 0.075f, slabY, zFront + 0.25f),
                    p.TrimDark, p.Trim, p.TrimDark);
            }
        }
        else if (s.Awning)
        {
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float a = sign > 0 ? inner - 0.02f : -(span + 0.12f);
                float c = sign > 0 ? span + 0.12f : -(inner - 0.02f);
                AddAwning(b, s, Side.Front, a, c, 3.38f, 2.92f, 0.92f);
            }
        }
    }

    private static void AddAwning(KitBrush b, Spec s, Side side, float u0, float u1, float yTop, float yLow, float depth)
    {
        Palette p = s.Pal;
        float len = u1 - u0;
        if (len < 0.4f) return;
        int n = Mathf.Max(1, Mathf.RoundToInt(len / 0.55f));
        float step = len / n;
        for (int i = 0; i < n; i++)
        {
            float a = u0 + step * i, c = a + step;
            Color col = i % 2 == 0 ? p.Awning : p.AwningStripe;
            b.Quad(b.Point(side, a, yTop), b.Point(side, c, yTop),
                b.Point(side, c, yLow, depth), b.Point(side, a, yLow, depth), col, col, col, col);
        }
        // Valance and wall rail.
        b.Wall(side, u0, u1, yLow - 0.26f, yLow, p.AwningDark, p.AwningDark, depth + 0.01f);
        b.Wall(side, u0, u1, yTop - 0.04f, yTop + 0.10f, p.Trim, p.TrimLight, 0.02f);
    }

    private static void AddSideFrontage(KitBrush b, Spec s, Side side)
    {
        Palette p = s.Pal;
        float half = s.Hd - 1.15f;
        float winY = 0.95f, winH = 2.15f;
        float doorTop = BaseHeight + 2.48f;

        // One door toward the back, two stepped display windows toward the street corner.
        float doorU = half * 0.58f;
        b.Panel(side, doorU, BaseHeight - 0.02f, 1.24f, 2.60f, 0.02f, p.TrimDark, p.TrimLight);
        b.Panel(side, doorU, BaseHeight, 1.04f, 2.48f, 0.045f, p.DoorDark, p.Door);
        b.Panel(side, doorU, BaseHeight, 0.07f, 2.48f, 0.06f, p.Ink, p.Ink);
        // Glazed transom and a warm lamp keep the side entrance reading as
        // architecture rather than a blank service door.
        b.Panel(side, doorU, doorTop + 0.06f, 1.10f, 0.30f, 0.05f, p.GlassDark, p.Glass);
        b.Panel(side, doorU, doorTop + 0.44f, 0.30f, 0.16f, 0.06f, p.GlassDark, p.Glass);

        float left = -half, right = doorU - 0.85f;
        float w = right - left;
        if (w < 1.0f) return;

        // Continuous shopfront frame: recessed fascia and trim head.
        float mid = (left + right) * 0.5f;
        b.Panel(side, mid, winY + winH + 0.16f, w + 0.18f, 0.34f, 0.015f, p.WallDark, p.WallShade);
        b.Panel(side, mid, winY + winH + 0.24f, w + 0.10f, 0.10f, 0.035f, p.TrimDark, p.Trim);

        int panes = Mathf.Max(1, Mathf.RoundToInt(w / 2.2f));
        float pw = w / panes;
        for (int i = 0; i < panes; i++)
        {
            float u = left + pw * (i + 0.5f);
            b.Panel(side, u, winY - 0.12f, pw - 0.20f, winH + 0.24f, 0.02f, p.TrimDark, p.TrimLight);
            b.Panel(side, u, winY, pw - 0.36f, winH, 0.045f, p.ShopGlassDark, p.ShopGlass);
            // Centre stile, transom bar and a lit strip under the head.
            b.Panel(side, u, winY, 0.085f, winH, 0.06f, p.Trim, p.TrimLight);
            b.Panel(side, u, winY + winH - 0.34f, pw - 0.36f, 0.075f, 0.06f, p.Trim, p.TrimDark);
            b.Panel(side, u, winY + winH - 0.14f, pw - 0.50f, 0.08f, 0.055f, p.Glass, p.Glass);
            b.Panel(side, u, BaseHeight, pw - 0.24f, 0.32f, 0.035f, p.Base, p.Base);
            // Shadow reveal just outside the street edge of every bay.
            b.Panel(side, u - (pw - 0.20f) * 0.5f - 0.05f, winY, 0.08f, winH, 0.012f, p.WallDark, p.WallDark);
        }

        // Narrow rear display bay fills the run behind the side door.
        float rear = half - doorU;
        if (rear > 0.9f)
        {
            float u = doorU + rear * 0.5f + 0.10f;
            float bw = rear - 0.30f;
            b.Panel(side, u, winY - 0.10f, bw + 0.18f, 1.55f, 0.02f, p.TrimDark, p.TrimLight);
            b.Panel(side, u, winY, bw, 1.42f, 0.045f, p.ShopGlassDark, p.ShopGlass);
            b.Panel(side, u, winY, 0.07f, 1.42f, 0.06f, p.Trim, p.TrimLight);
            b.Panel(side, u, winY + 1.10f, bw - 0.10f, 0.08f, 0.055f, p.Glass, p.Glass);
            b.Panel(side, u, BaseHeight, bw + 0.10f, 0.30f, 0.035f, p.Base, p.Base);
        }

        // Continuous fascia cornice over the whole flank.
        b.Panel(side, 0f, s.Ground - 0.60f, half * 2f, 0.16f, 0.02f, p.AccentDark, p.Accent);
        b.Panel(side, 0f, s.Ground - 0.44f, half * 2f, 0.06f, 0.03f, p.TrimDark, p.Trim);

        // Small sloped awning over the display run, echoing the main storefront.
        // Depth stays inside the existing fin/eyebrow envelope so the mesh AABB
        // (and therefore the auto-scaled footprint and roof anchors) is unchanged.
        if (w > 1.7f)
            AddAwning(b, s, side, left + 0.10f, right - 0.10f, 3.50f, 3.20f, 0.24f);

        // Corner board ties the shopfront into the upper-wall rhythm.
        b.Pier(side, -half - 0.45f, BaseHeight, s.Ground - 0.32f, 0.34f, 0.10f,
            p.AccentDark, p.Accent, p.AccentDark);
    }

    private static void AddBackService(KitBrush b, Spec s)
    {
        Palette p = s.Pal;
        float half = s.Hw - 1.15f;
        // Service door with a small hood.
        float du = -half * 0.55f;
        b.Panel(Side.Back, du, BaseHeight - 0.02f, 1.30f, 2.45f, 0.02f, p.TrimDark, p.TrimLight);
        b.Panel(Side.Back, du, BaseHeight, 1.10f, 2.35f, 0.045f, p.DoorDark, p.Door);
        b.Panel(Side.Back, du, 3.12f, 1.70f, 0.10f, 0.22f, p.Fin, p.FinLight);
        // Loading bay shutter beside it.
        b.Panel(Side.Back, half * 0.35f, BaseHeight, 2.30f, 2.45f, 0.02f, p.TrimDark, p.TrimLight);
        b.Panel(Side.Back, half * 0.35f, BaseHeight + 0.08f, 2.10f, 2.29f, 0.045f, p.Base, p.InkLight);
        for (int i = 1; i < 4; i++)
            b.Panel(Side.Back, half * 0.35f, BaseHeight + 0.08f + i * 0.57f, 2.10f, 0.05f, 0.055f, p.Ink, p.Ink);
        // Canopy over the loading bay and a corner downpipe.
        b.Pier(Side.Back, half * 0.35f, 3.16f, 3.28f, 2.48f, 0.20f, p.TrimDark, p.TrimLight, p.TrimDark);
        b.Pier(Side.Back, -half + 0.18f, BaseHeight, s.Ground - 0.34f, 0.16f, 0.08f, p.TrimDark, p.Trim, p.TrimDark);
    }

    private static void AddUpperFloors(KitBrush b, Spec s)
    {
        Palette p = s.Pal;
        // A thin accent string course marks every floor line on all four faces.
        for (int f = 1; f <= s.Floors; f++)
        {
            float y = s.Ground + f * s.FloorH;
            b.Box(new Vector3(-s.Hw - 0.05f, y - 0.15f, -s.Hd - 0.05f), new Vector3(s.Hw + 0.05f, y + 0.02f, s.Hd + 0.05f),
                p.AccentDark, p.Accent, p.Accent);
        }

        // Strong top cornice band: reads as a value cap and groups the silhouette.
        float topBandY = s.Top - 0.34f;
        b.Box(new Vector3(-s.Hw - 0.07f, topBandY, -s.Hd - 0.07f), new Vector3(s.Hw + 0.07f, topBandY + 0.22f, s.Hd + 0.07f),
            p.TrimDark, p.Trim, p.AccentDark);
        // Family-specific mid-face sign/awning band on the front for storefront/civic families.
        if (s.Id is 0 or 1 or 2 or 4 or 5)
        {
            float bandY = s.Ground + s.FloorH * 0.55f;
            float bandH = 0.34f;
            float bandW = s.Hw * 0.72f;
            Color band = (s.Id % 2 == 0) ? p.AwningDark : p.AccentDark;
            Color band2 = (s.Id % 2 == 0) ? p.Awning : p.Accent;
            b.Box(new Vector3(-bandW, bandY, -s.Hd - 0.10f), new Vector3(bandW, bandY + bandH, -s.Hd + 0.02f),
                band, band2, band);
        }
        Side[] faces = { Side.Front, Side.Back, Side.Left, Side.Right };
        for (int sideIndex = 0; sideIndex < faces.Length; sideIndex++)
        {
            Side side = faces[sideIndex];
            bool front = side == Side.Front;
            bool back = side == Side.Back;
            bool flank = !front && !back;
            float half = (side is Side.Front or Side.Back) ? s.Hw : s.Hd;
            int cols = front ? s.WinCols : (back ? Mathf.Max(2, s.WinCols - 1) : s.SideCols);
            float usable = Mathf.Max(1f, half - 1.18f);
            float ww = cols >= 4 ? 1.02f : 1.22f;
            float wh = 1.60f;

            for (int f = 0; f < s.Floors; f++)
            {
                float floorBase = s.Ground + f * s.FloorH;
                if (flank) AddSideFloorBand(b, s, side, floorBase, usable, f);
                if (s.Ribbon)
                {
                    AddRibbonBand(b, s, side, -usable, usable, floorBase + 0.92f, 1.70f, f, sideIndex);
                    continue;
                }
                float sill = floorBase + 0.98f;
                for (int c = 0; c < cols; c++)
                {
                    float u = cols == 1 ? 0f : -usable + 2f * usable * c / (cols - 1);
                    // Fins own the outer columns on narrow facades.
                    if (s.CenterFin && front && cols % 2 == 1 && c == cols / 2) continue;
                    // Grouped facade rhythm: some families use paired bays / solid piers.
                    bool groupedBlank = false;
                    if (s.Id is 5 or 7 or 9 or 11)
                        groupedBlank = (f % 2 == 0) && (c == 0 || c == cols - 1) && cols > 2;
                    else if (s.Id is 1 or 3)
                        groupedBlank = front && (f % 2 == 1) && (c % 2 == 1);
                    if (groupedBlank)
                    {
                        // Solid spandrel panel keeps value mass without a bright window.
                        b.Panel(side, u, sill - 0.06f, ww + 0.28f, wh + 0.18f, 0.03f, p.WallShade, p.WallDark);
                        b.Panel(side, u, sill + wh * 0.45f, ww * 0.55f, 0.10f, 0.04f, p.AccentDark, p.Accent);
                        continue;
                    }
                    bool lit = IsLit(s.Id, f, c, sideIndex);
                    AddWindow(b, s, side, u, sill, ww, wh, lit);
                    if (flank && !s.Eyebrows)
                        b.Panel(side, u, sill + wh + 0.02f, ww + 0.34f, 0.10f, 0.03f, p.TrimDark, p.Trim);
                    if (s.Eyebrows && !back)
                        AddEyebrow(b, s, side, u, sill + wh + 0.14f, ww + 0.62f, front ? 0.58f : 0.32f, lit && (c + f) % 2 == 0);
                }
            }
            if (flank) AddSideWallRhythm(b, s, side, usable, cols);
        }
    }

    /// <summary>
    /// Horizontal side-wall rhythm between window rows: a recessed spandrel,
    /// a trim course under the sills and an accent reveal on alternate floors.
    /// Kept flat so it reads at chase distance without adding draw cost.
    /// </summary>
    private static void AddSideFloorBand(KitBrush b, Spec s, Side side, float floorBase, float usable, int floor)
    {
        Palette p = s.Pal;
        b.Panel(side, 0f, floorBase + 0.26f, usable * 2f + 0.56f, 0.40f, 0.012f, p.WallDark, p.WallShade);
        b.Panel(side, 0f, floorBase + 0.66f, usable * 2f + 0.76f, 0.075f, 0.035f, p.TrimDark, p.Trim);
        if (floor % 2 == 0)
            b.Panel(side, 0f, floorBase + 0.80f, usable * 2f + 0.40f, 0.05f, 0.04f, p.AccentDark, p.Accent);
    }

    /// <summary>
    /// Vertical side-wall rhythm: a pilaster at every bay boundary with paired
    /// shadow reveals. On a few variants one boundary becomes a painted or neon
    /// mural column, so the long flank is not an empty slab at street level.
    /// </summary>
    private static void AddSideWallRhythm(KitBrush b, Spec s, Side side, float usable, int cols)
    {
        Palette p = s.Pal;
        float y0 = s.Ground + 0.08f, y1 = s.Top - 0.12f;
        if (y1 - y0 < 0.5f) return;
        bool groundTier = s.Ground < 6.5f;
        bool artSide = s.Id % 2 == 0 ? side == Side.Right : side == Side.Left;
        int mood = s.Id % 3;
        int artBay = Mathf.Max(1, cols / 2);
        for (int c = 1; c < cols; c++)
        {
            float u = -usable + 2f * usable * c / (cols - 1);
            if (groundTier && artSide && mood != 2 && c == artBay)
            {
                AddSideMuralColumn(b, s, side, u, y0, y1, mood);
                continue;
            }
            b.Pier(side, u, y0, y1, 0.30f, 0.13f, p.Accent, p.AccentLight, p.AccentDark);
            b.Panel(side, u + 0.20f, y0 + 0.10f, 0.06f, y1 - y0 - 0.20f, 0.012f, p.WallDark, p.WallDark);
            b.Panel(side, u - 0.20f, y0 + 0.10f, 0.06f, y1 - y0 - 0.20f, 0.012f, p.WallShade, p.WallShade);
            if (groundTier)
                b.Panel(side, u, y0 + 0.24f, 0.055f, y1 - y0 - 0.48f, 0.14f,
                    c % 2 == 0 ? p.NeonA : p.NeonB, c % 2 == 0 ? p.NeonA : p.NeonB);
        }
    }

    /// <summary>Small painted sunrise or neon ladder filling one bay boundary.</summary>
    private static void AddSideMuralColumn(KitBrush b, Spec s, Side side, float u, float y0, float y1, int mood)
    {
        Palette p = s.Pal;
        float h = Mathf.Min(y1 - y0 - 0.20f, s.FloorH * 2.2f);
        float start = y0 + 0.16f;
        if (h < 1.0f) return;
        if (mood == 0)
        {
            b.Panel(side, u, start, 0.48f, h, 0.015f, p.AccentDark, p.Accent);
            b.Panel(side, u, start + 0.07f, 0.36f, h - 0.14f, 0.024f, p.Ink, p.InkLight);
            int bars = Mathf.Max(3, Mathf.FloorToInt((h - 0.42f) / 0.25f));
            for (int i = 0; i < bars; i++)
            {
                float bw = 0.28f - 0.18f * i / Mathf.Max(1, bars - 1);
                Color c = i % 2 == 0 ? p.SignLit : p.NeonB;
                b.Panel(side, u, start + 0.18f + i * 0.23f, bw, 0.08f, 0.032f, c, c);
            }
            b.Panel(side, u, start + 0.10f, 0.32f, 0.05f, 0.032f, p.NeonA, p.NeonA);
        }
        else
        {
            int rungs = Mathf.Max(3, Mathf.FloorToInt(h / 0.44f));
            for (int i = 0; i < rungs; i++)
            {
                Color c = i % 2 == 0 ? p.NeonA : p.NeonB;
                b.Panel(side, u, start + i * 0.42f, i % 2 == 0 ? 0.16f : 0.10f, 0.30f, 0.03f, c, c);
            }
            b.Panel(side, u, start + rungs * 0.42f, 0.06f, 0.10f, 0.03f, p.SignLit, p.SignLit);
        }
    }

    private static bool IsLit(int id, int floor, int cell, int face)
    {
        // Cluster lights into a few occupied blocks per facade instead of a uniform grid.
        // The pattern is deterministic per building/face so batches stay stable.
        int seed = id * 131 + face * 37;
        int blockX = cell / 2;
        int blockY = floor / 2;
        int cluster = (seed >> 2) + blockX * 7 + blockY * 11;
        int h = (cluster ^ (cluster >> 3)) * 17 + (seed & 7);

        // Base: only some blocks are active.
        bool activeBlock = ((h >> 1) & 7) < 2;
        // Within an active block, light most windows to form a readable patch.
        bool inBlock = activeBlock && (((h + cell + floor) & 3) != 0);
        // One small anchor strip keeps very dark facades legible.
        bool anchor = !activeBlock && floor == 1 && blockX == ((seed >> 4) & 1) && (cell % 2 == 0) && ((id + face) % 2 == 0);

        // Upper floors are calmer and darker; top bands read as silhouette/value blocks.
        if (floor >= 4) inBlock = inBlock && ((h + floor) & 3) == 0;
        if (floor >= 6) inBlock = false;

        // Keep some family variation: office/lilac towers are sparser, storefronts warmer.
        if (id is 7 or 9 or 11) inBlock = inBlock && ((cell + floor + id) % 3 != 0);

        return inBlock || anchor;
    }

    private static void AddWindow(KitBrush b, Spec s, Side side, float u, float sill, float w, float h, bool lit)
    {
        Palette p = s.Pal;
        b.Panel(side, u, sill - 0.10f, w + 0.20f, h + 0.20f, 0.025f, p.TrimDark, p.TrimLight);
        if (lit) b.Panel(side, u, sill, w, h, 0.05f, p.GlassDark, p.Glass);
        else b.Panel(side, u, sill, w, h, 0.05f, p.GlassOffDark, p.GlassOff);
        b.Panel(side, u, sill, 0.075f, h, 0.062f, p.Trim, p.TrimLight);
        b.Panel(side, u, sill + h * 0.52f, w, 0.055f, 0.06f, p.Trim, p.Trim);
        b.Pier(side, u, sill - 0.14f, sill - 0.04f, w + 0.36f, 0.15f, p.TrimDark, p.TrimLight, p.TrimDark);
    }

    private static void AddEyebrow(KitBrush b, Spec s, Side side, float u, float y, float width, float depth, bool neon)
    {
        Palette p = s.Pal;
        b.Pier(side, u, y, y + 0.14f, width, depth, p.AccentDark, p.AccentLight, p.Accent);
        // Dark underside reads as the shadow under the ledge.
        b.Panel(side, u, y - 0.04f, width - 0.06f, 0.04f, depth - 0.03f, p.AccentDark, p.AccentDark);
        if (neon)
            b.Panel(side, u, y - 0.095f, width - 0.16f, 0.055f, depth - 0.055f, p.NeonB, p.NeonB);
    }

    private static void AddRibbonBand(KitBrush b, Spec s, Side side, float u0, float u1, float y, float h, int floor, int face)
    {
        Palette p = s.Pal;
        float w = u1 - u0;
        b.Panel(side, (u0 + u1) * 0.5f, y - 0.12f, w + 0.24f, h + 0.24f, 0.02f, p.TrimDark, p.Trim);
        int bays = Mathf.Max(2, Mathf.RoundToInt(w / 1.7f));
        for (int i = 0; i < bays; i++)
        {
            float a = u0 + w * i / bays;
            float c = u0 + w * (i + 1) / bays;
            bool lit = IsLit(s.Id, floor, i, face + 5);
            Color lo = lit ? p.GlassDark : p.GlassOffDark;
            Color hi = lit ? p.Glass : p.GlassOff;
            b.Wall(side, a + 0.05f, c - 0.05f, y, y + h, lo, hi, 0.05f);
        }
        for (int i = 1; i < bays; i++)
            b.Panel(side, u0 + w * i / bays, y, 0.12f, h, 0.062f, p.Trim, p.TrimLight);
        if (side != Side.Back)
            AddEyebrow(b, s, side, (u0 + u1) * 0.5f, y + h + 0.14f, w + 0.6f, side == Side.Front ? 0.62f : 0.34f, floor % 2 == 0);
    }

    private static void AddFins(KitBrush b, Spec s, float bottom)
    {
        Palette p = s.Pal;
        if (s.Fins)
        {
            float topY = s.Top + 0.52f;
            foreach (int sign in new[] { -1, 1 })
            {
                float fu = sign * (s.Hw - 0.42f);
                b.Pier(Side.Front, fu, bottom, topY, 0.62f, 0.28f, p.Fin, p.FinLight, p.Fin);
                b.Pier(Side.Front, fu, topY - 0.12f, topY + 0.07f, 0.70f, 0.33f, p.NeonA, p.NeonA, p.NeonB);
                b.Panel(Side.Front, fu, bottom + 0.40f, 0.075f, topY - bottom - 0.60f, 0.295f, p.NeonB, p.NeonB);

                Side side = sign < 0 ? Side.Left : Side.Right;
                float su = sign * (s.Hd - 0.42f);
                b.Pier(side, su, bottom, topY, 0.62f, 0.22f, p.Fin, p.FinLight, p.Fin);
                b.Pier(side, su, topY - 0.12f, topY + 0.07f, 0.70f, 0.27f, p.NeonA, p.NeonA, p.NeonB);
                // Slim companion fin closes the other end of the flank so both
                // side elevations terminate in a vertical accent.
                b.Pier(side, -su, bottom, topY - 0.06f, 0.44f, 0.16f, p.FinDark, p.Fin, p.FinDark);
                b.Panel(side, -su, topY - 0.30f, 0.50f, 0.085f, 0.17f, p.NeonB, p.NeonB);
                if (bottom < 2f)
                    b.Panel(side, -su, bottom + 0.40f, 0.065f, topY - bottom - 0.70f, 0.175f, p.NeonA, p.NeonA);
            }
        }
        if (s.CenterFin)
        {
            float y0 = bottom + 0.35f;
            b.Pier(Side.Front, 0f, y0, s.Top + 0.86f, 0.68f, 0.34f, p.Fin, p.FinLight, p.Fin);
            b.Pier(Side.Front, 0f, s.Top + 0.74f, s.Top + 0.96f, 0.76f, 0.39f, p.NeonA, p.NeonA, p.NeonB);
            b.Panel(Side.Front, 0f, y0 + 0.6f, 0.08f, s.Top - y0 - 0.9f, 0.355f, p.NeonA, p.NeonA);
        }
    }

    /// <summary>
    /// Low illuminated balustrade around an intermediate roof terrace. The
    /// next, narrower tier rises inside this parapet, leaving a visible strip
    /// of deck and a horizontal line of neon at every setback.
    /// </summary>
    private static void AddTerrace(KitBrush b, Spec s)
    {
        Palette p = s.Pal;
        float top = s.Top, hw = s.Hw, hd = s.Hd;
        const float capH = 0.28f, edge = 0.24f;

        b.Box(new Vector3(-hw, top, -hd), new Vector3(hw, top + capH, -hd + edge),
            p.AccentDark, p.AccentLight, p.AccentDark);
        b.Box(new Vector3(-hw, top, hd - edge), new Vector3(hw, top + capH, hd),
            p.AccentDark, p.AccentLight, p.AccentDark);
        b.Box(new Vector3(-hw, top, -hd + edge), new Vector3(-hw + edge, top + capH, hd - edge),
            p.AccentDark, p.AccentLight, p.AccentDark);
        b.Box(new Vector3(hw - edge, top, -hd + edge), new Vector3(hw, top + capH, hd - edge),
            p.AccentDark, p.AccentLight, p.AccentDark);

        // Continuous neon line on the outer terrace face. Alternating colours
        // on the long and short runs echo the ground-floor fin neon.
        const float tube = 0.065f, y0 = 0.085f;
        b.Box(new Vector3(-hw - 0.025f, top + y0, -hd - 0.025f),
            new Vector3(hw + 0.025f, top + y0 + tube, -hd + 0.015f), p.NeonB, p.NeonB, p.NeonB);
        b.Box(new Vector3(-hw - 0.025f, top + y0, hd - 0.015f),
            new Vector3(hw + 0.025f, top + y0 + tube, hd + 0.025f), p.NeonB, p.NeonB, p.NeonB);
        b.Box(new Vector3(-hw - 0.025f, top + y0, -hd),
            new Vector3(-hw + 0.015f, top + y0 + tube, hd), p.NeonA, p.NeonA, p.NeonA);
        b.Box(new Vector3(hw - 0.015f, top + y0, -hd),
            new Vector3(hw + 0.025f, top + y0 + tube, hd), p.NeonA, p.NeonA, p.NeonA);

        // Small corner blocks turn the slab into a Deco terrace cap.
        foreach (int sx in new[] { -1, 1 })
        foreach (int sz in new[] { -1, 1 })
        {
            float x = sx * (hw - 0.38f), z = sz * (hd - 0.38f);
            b.Box(new Vector3(x - 0.30f, top, z - 0.30f), new Vector3(x + 0.30f, top + 0.44f, z + 0.30f),
                p.Accent, p.AccentLight, p.Accent);
            b.Box(new Vector3(x - 0.34f, top + 0.44f, z - 0.34f), new Vector3(x + 0.34f, top + 0.50f, z + 0.34f),
                p.NeonA, p.NeonB, p.NeonB);
        }
    }

    private static void AddRoofCrown(KitBrush b, Spec s)
    {
        Palette p = s.Pal;
        float top = s.Top, hw = s.Hw, hd = s.Hd;
        const float ph = 0.42f, pw = 0.36f;

        // Parapet cap around the roof deck.
        b.Box(new Vector3(-hw, top, -hd), new Vector3(hw, top + ph, -hd + pw), p.Trim, p.TrimLight, p.TrimDark);
        b.Box(new Vector3(-hw, top, hd - pw), new Vector3(hw, top + ph, hd), p.Trim, p.TrimLight, p.TrimDark);
        b.Box(new Vector3(-hw, top, -hd + pw), new Vector3(-hw + pw, top + ph, hd - pw), p.Trim, p.TrimLight, p.TrimDark);
        b.Box(new Vector3(hw - pw, top, -hd + pw), new Vector3(hw, top + ph, hd - pw), p.Trim, p.TrimLight, p.TrimDark);

        // Neon rope outlining the parapet cap: a full ring on the open crowns
        // and the street edge only on the raised ones, which carry their own.
        const float tube = 0.09f;
        float ty = top + ph;
        b.Box(new Vector3(-hw - 0.02f, ty, -hd - 0.035f), new Vector3(hw + 0.02f, ty + tube, -hd + 0.06f), p.NeonA, p.NeonB, p.NeonB);
        if (s.Crown is Crown.Deck or Crown.TwinPylon)
        {
            b.Box(new Vector3(-hw - 0.02f, ty, hd - 0.06f), new Vector3(hw + 0.02f, ty + tube, hd + 0.035f), p.NeonA, p.NeonB, p.NeonB);
            b.Box(new Vector3(-hw - 0.035f, ty, -hd), new Vector3(-hw + 0.06f, ty + tube, hd), p.NeonA, p.NeonB, p.NeonB);
            b.Box(new Vector3(hw - 0.06f, ty, -hd), new Vector3(hw + 0.035f, ty + tube, hd), p.NeonA, p.NeonB, p.NeonB);
        }

        switch (s.Crown)
        {
            case Crown.Slab:
                // Raised accent parapet panel with a neon crest.
                b.Box(new Vector3(-hw + 0.55f, top + ph, -hd), new Vector3(hw - 0.55f, top + ph + 0.62f, -hd + 0.52f),
                    p.Accent, p.AccentLight, p.Accent);
                b.Box(new Vector3(-hw + 0.72f, top + ph + 0.62f, -hd - 0.02f), new Vector3(hw - 0.72f, top + ph + 0.76f, -hd + 0.14f),
                    p.NeonA, p.NeonA, p.NeonB);
                break;

            case Crown.Stepped:
                // Three-step deco parapet rising to a lit centre crest.
                b.Box(new Vector3(-2.35f, top + ph, -hd), new Vector3(2.35f, top + ph + 0.62f, -hd + 0.60f),
                    p.Accent, p.AccentLight, p.Accent);
                b.Box(new Vector3(-hw + 0.85f, top + ph, -hd), new Vector3(-2.50f, top + ph + 0.34f, -hd + 0.52f),
                    p.AccentDark, p.Accent, p.AccentDark);
                b.Box(new Vector3(2.50f, top + ph, -hd), new Vector3(hw - 0.85f, top + ph + 0.34f, -hd + 0.52f),
                    p.AccentDark, p.Accent, p.AccentDark);
                b.Box(new Vector3(-2.25f, top + ph + 0.62f, -hd - 0.02f), new Vector3(2.25f, top + ph + 0.74f, -hd + 0.10f),
                    p.NeonA, p.NeonA, p.NeonB);
                b.Box(new Vector3(-1.20f, top + ph + 0.62f, -hd + 0.06f), new Vector3(1.20f, top + ph + 1.20f, -hd + 0.46f),
                    p.Accent, p.AccentLight, p.Accent);
                b.Box(new Vector3(-1.05f, top + ph + 1.20f, -hd + 0.02f), new Vector3(1.05f, top + ph + 1.32f, -hd + 0.16f),
                    p.NeonA, p.NeonA, p.NeonB);
                break;

            case Crown.Deck:
                // Corner pylons on the streamline deck crown.
                foreach (int sign in new[] { -1, 1 })
                {
                    float x = sign * (hw - 0.92f);
                    b.Box(new Vector3(x - 0.46f, top, -hd), new Vector3(x + 0.46f, top + ph + 0.95f, -hd + 0.66f),
                        p.Accent, p.AccentLight, p.Accent);
                    b.Box(new Vector3(x - 0.52f, top + ph + 0.95f, -hd - 0.02f), new Vector3(x + 0.52f, top + ph + 1.07f, -hd + 0.16f),
                        p.NeonA, p.NeonA, p.NeonB);
                }
                break;

            case Crown.Ziggurat:
                {
                    // Three stepped setbacks plus a lit mast: the district landmark.
                    float t1 = top + 2.40f, t2 = top + 4.10f, t3 = top + 5.20f;
                    float hx1 = hw - 0.90f, hz1 = hd - 0.80f;
                    b.Box(new Vector3(-hx1, top, -hz1), new Vector3(hx1, t1, hz1), p.Wall, p.WallLight, p.WallShade);
                    b.Box(new Vector3(-hx1 - 0.04f, t1, -hz1 - 0.04f), new Vector3(hx1 + 0.04f, t1 + 0.16f, hz1 + 0.04f),
                        p.NeonA, p.NeonB, p.NeonB);
                    float hx2 = hx1 - 1.00f, hz2 = hz1 - 0.90f;
                    b.Box(new Vector3(-hx2, t1, -hz2), new Vector3(hx2, t2, hz2), p.Accent, p.AccentLight, p.Accent);
                    b.Box(new Vector3(-hx2 - 0.04f, t2, -hz2 - 0.04f), new Vector3(hx2 + 0.04f, t2 + 0.16f, hz2 + 0.04f),
                        p.NeonA, p.NeonB, p.NeonB);
                    float hx3 = Mathf.Max(1.0f, hx2 - 0.85f), hz3 = Mathf.Max(1.0f, hz2 - 0.75f);
                    b.Box(new Vector3(-hx3, t2, -hz3), new Vector3(hx3, t3, hz3), p.Fin, p.FinLight, p.Fin);
                    b.Box(new Vector3(-hx3 - 0.03f, t3, -hz3 - 0.03f), new Vector3(hx3 + 0.03f, t3 + 0.12f, hz3 + 0.03f),
                        p.NeonA, p.NeonB, p.NeonB);
                    b.Box(new Vector3(-0.12f, t3 + 0.12f, -0.12f), new Vector3(0.12f, t3 + 2.05f, 0.12f), p.FinDark, p.Fin, p.FinDark);
                    b.Box(new Vector3(-0.34f, t3 + 2.05f, -0.32f), new Vector3(0.34f, t3 + 2.62f, 0.32f), p.NeonA, p.NeonA, p.NeonA);
                    // Lit window slits on the first setback, front and sides.
                    float z1 = -hz1 - 0.045f;
                    for (int i = -2; i <= 2; i++)
                    {
                        float x = i * 1.45f;
                        b.Quad(new Vector3(x - 0.40f, top + 0.62f, z1), new Vector3(x + 0.40f, top + 0.62f, z1),
                            new Vector3(x + 0.40f, top + 1.78f, z1), new Vector3(x - 0.40f, top + 1.78f, z1),
                            p.GlassDark, p.GlassDark, p.Glass, p.Glass);
                    }
                    foreach (int sign in new[] { -1, 1 })
                    {
                        float x1 = sign * (hx1 + 0.045f);
                        for (int i = -1; i <= 1; i++)
                        {
                            float z = i * 2.0f;
                            b.Quad(new Vector3(x1, top + 0.62f, z - 0.42f), new Vector3(x1, top + 0.62f, z + 0.42f),
                                new Vector3(x1, top + 1.78f, z + 0.42f), new Vector3(x1, top + 1.78f, z - 0.42f),
                                p.GlassDark, p.GlassDark, p.Glass, p.Glass);
                        }
                    }
                    break;
                }

            case Crown.Spire:
                {
                    // Crown block with neon ribs, stepped cap and a tall lit mast.
                    const float ch = 2.80f;
                    b.Box(new Vector3(-1.55f, top, -1.30f), new Vector3(1.55f, top + ch, 1.30f), p.Accent, p.AccentLight, p.Accent);
                    b.Box(new Vector3(-1.68f, top + ch, -1.43f), new Vector3(1.68f, top + ch + 0.18f, 1.43f), p.NeonA, p.NeonB, p.NeonB);
                    b.Box(new Vector3(-0.95f, top + ch, -0.85f), new Vector3(0.95f, top + ch + 0.90f, 0.85f), p.Fin, p.FinLight, p.Fin);
                    b.Box(new Vector3(-1.05f, top + ch + 0.90f, -0.95f), new Vector3(1.05f, top + ch + 1.06f, 0.95f), p.NeonA, p.NeonB, p.NeonB);
                    b.Box(new Vector3(-0.13f, top + ch + 1.06f, -0.13f), new Vector3(0.13f, top + ch + 3.30f, 0.13f), p.FinDark, p.Fin, p.FinDark);
                    b.Box(new Vector3(-0.36f, top + ch + 3.30f, -0.32f), new Vector3(0.36f, top + ch + 3.90f, 0.32f), p.NeonA, p.NeonA, p.NeonA);
                    foreach (int sign in new[] { -1, 1 })
                    {
                        float x = sign * 1.28f;
                        b.Box(new Vector3(x - 0.07f, top + 0.30f, -1.38f), new Vector3(x + 0.07f, top + ch - 0.06f, -1.30f), p.NeonB, p.NeonB, p.NeonB);
                        float x2 = sign * 1.28f;
                        b.Box(new Vector3(x2 - 0.06f, top + 0.40f, 1.30f), new Vector3(x2 + 0.06f, top + ch - 0.10f, 1.37f), p.NeonB, p.NeonB, p.NeonB);
                    }
                    for (int i = -1; i <= 1; i++)
                    {
                        float x = i * 0.84f;
                        b.Quad(new Vector3(x - 0.22f, top + 0.46f, -1.34f), new Vector3(x + 0.22f, top + 0.46f, -1.34f),
                            new Vector3(x + 0.22f, top + 1.95f, -1.34f), new Vector3(x - 0.22f, top + 1.95f, -1.34f),
                            p.GlassDark, p.GlassDark, p.Glass, p.Glass);
                    }
                    break;
                }

            case Crown.TwinPylon:
                {
                    // Twin neon-ribbed pylons bridge a stepped centre.
                    foreach (int sign in new[] { -1, 1 })
                    {
                        float x = sign * (hw - 1.28f);
                        b.Box(new Vector3(x - 0.58f, top, -hd), new Vector3(x + 0.58f, top + ph + 3.30f, -hd + 0.82f),
                            p.Fin, p.FinLight, p.Fin);
                        b.Box(new Vector3(x - 0.66f, top + ph + 3.30f, -hd - 0.03f), new Vector3(x + 0.66f, top + ph + 3.58f, -hd + 0.16f),
                            p.NeonA, p.NeonA, p.NeonB);
                        b.Box(new Vector3(x - 0.08f, top + 0.20f, -hd - 0.05f), new Vector3(x + 0.08f, top + ph + 3.20f, -hd + 0.02f),
                            p.NeonB, p.NeonB, p.NeonB);
                    }
                    b.Box(new Vector3(-hw + 2.05f, top, -hd), new Vector3(hw - 2.05f, top + ph + 0.55f, -hd + 0.55f),
                        p.Accent, p.AccentLight, p.Accent);
                    b.Box(new Vector3(-hw + 2.35f, top + ph + 0.55f, -hd), new Vector3(hw - 2.35f, top + ph + 1.15f, -hd + 0.45f),
                        p.Accent, p.AccentLight, p.Accent);
                    b.Box(new Vector3(-hw + 2.5f, top + ph + 1.15f, -hd - 0.02f), new Vector3(hw - 2.5f, top + ph + 1.26f, -hd + 0.12f),
                        p.NeonA, p.NeonA, p.NeonB);
                    break;
                }
        }
    }

    // ---------------------------------------------------------------- signs

    private static void AddNeonFrame(KitBrush b, Side side, float u0, float u1, float y0, float y1, float offset, Color c, float t)
    {
        float uc = (u0 + u1) * 0.5f;
        b.Panel(side, uc, y0, u1 - u0, t, offset, c, c);
        b.Panel(side, uc, y1 - t, u1 - u0, t, offset, c, c);
        b.Panel(side, u0 + t * 0.5f, y0, t, y1 - y0, offset, c, c);
        b.Panel(side, u1 - t * 0.5f, y0, t, y1 - y0, offset, c, c);
    }

    private static void AddRoofSign(KitBrush b, Spec s)
    {
        Palette p = s.Pal;
        const float px = 0.175f;
        int n = s.Word.Length;
        float width = ((n * 6 - 1) * px) + 1.3f * px;
        float height = 9.2f * px;
        float baseY = s.Top + 0.42f + 0.42f;
        float z = -s.Hd + 0.80f;
        // Steel posts either side of the board, with a cross rail behind it.
        foreach (int sign in new[] { -1, 1 })
        {
            float x = sign * width * 0.36f;
            b.Box(new Vector3(x - 0.08f, s.Top, z + 0.16f), new Vector3(x + 0.08f, baseY + height * 0.5f, z + 0.32f),
                p.FinDark, p.Fin, p.FinDark);
        }
        b.Box(new Vector3(-width * 0.36f, baseY + height * 0.5f - 0.07f, z + 0.18f), new Vector3(width * 0.36f, baseY + height * 0.5f + 0.07f, z + 0.30f),
            p.FinDark, p.Fin, p.FinDark);
        AddHorizontalWord(b, s.Word, 0f, baseY + height * 0.5f, z, px, p.SignLit, p.Ink);
        float half = width * 0.5f + 0.12f;
        b.Box(new Vector3(-half, baseY + height + 0.08f, z), new Vector3(half, baseY + height + 0.19f, z + 0.10f),
            p.NeonA, p.NeonA, p.NeonB);
        b.Box(new Vector3(-half, baseY - 0.19f, z), new Vector3(half, baseY - 0.08f, z + 0.10f),
            p.NeonB, p.NeonB, p.NeonB);
    }

    private static void AddBladeSign(KitBrush b, Spec s)
    {
        Palette p = s.Pal;
        string word = s.Word;
        int n = word.Length;
        const float px = 0.155f;
        const int cell = 8;                       // 7 glyph rows + 1 gap row
        float boardH = n * cell * px + px * 1.4f;
        float boardW = px * 6.2f;
        float bx = s.Hw - 1.02f;
        float bz = -s.Hd - 0.22f;
        const float thick = 0.18f;
        float bottom = s.Ground + 0.42f;
        float top = bottom + boardH;

        b.Box(new Vector3(bx - thick * 0.5f, bottom, bz - boardW * 0.5f), new Vector3(bx + thick * 0.5f, top, bz + boardW * 0.5f),
            p.Accent, p.AccentDark, p.AccentDark);

        foreach (int face in new[] { -1, 1 })
        {
            float xInk = bx + face * (thick * 0.5f + 0.012f);
            b.Quad(new Vector3(xInk, bottom + 0.07f, bz - boardW * 0.5f + 0.07f),
                new Vector3(xInk, bottom + 0.07f, bz + boardW * 0.5f - 0.07f),
                new Vector3(xInk, top - 0.07f, bz + boardW * 0.5f - 0.07f),
                new Vector3(xInk, top - 0.07f, bz - boardW * 0.5f + 0.07f), p.Ink);
            float xLit = bx + face * (thick * 0.5f + 0.03f);
            float letterTop = top - px * 1.15f;
            float zStart = bz - px * 2.5f;
            for (int i = 0; i < n; i++)
            {
                byte[] glyph = Glyph(word[i]);
                if (glyph == null) continue;
                for (int r = 0; r < 7; r++)
                for (int c = 0; c < 5; c++)
                {
                    if ((glyph[r] & (16 >> c)) == 0) continue;
                    float y = letterTop - (i * cell + r + 1) * px;
                    float zz = zStart + c * px;
                    float w = px * 0.86f;
                    b.Quad(new Vector3(xLit, y, zz), new Vector3(xLit, y, zz + w),
                        new Vector3(xLit, y + w, zz + w), new Vector3(xLit, y + w, zz), p.SignLit);
                }
            }
        }
        // Neon tube cap on top of the blade and a lamp strip below it.
        const float capH = 0.10f;
        b.Box(new Vector3(bx - thick * 0.5f - 0.03f, top, bz - boardW * 0.5f - 0.03f), new Vector3(bx + thick * 0.5f + 0.03f, top + capH, bz + boardW * 0.5f + 0.03f),
            p.NeonA, p.NeonB, p.NeonB);
        b.Box(new Vector3(bx - thick * 0.5f - 0.03f, bottom - capH, bz - boardW * 0.5f - 0.03f), new Vector3(bx + thick * 0.5f + 0.03f, bottom, bz + boardW * 0.5f + 0.03f),
            p.NeonB, p.NeonB, p.NeonB);
        // Steel brackets tying the blade back to the facade.
        foreach (float by in new[] { bottom + 0.45f, top - 0.45f })
            b.Box(new Vector3(bx - 0.05f, by - 0.06f, -s.Hd - 0.04f), new Vector3(bx + 0.05f, by + 0.06f, -s.Hd + 0.06f), p.FinDark, p.Fin, p.FinDark);
    }

    private static void AddHorizontalWord(KitBrush b, string word, float centerU, float centerY, float z, float pixel, Color lit, Color ink)
    {
        int n = word.Length;
        if (n == 0) return;
        float width = ((n * 6 - 1) * pixel) + 1.3f * pixel;
        float height = 9.2f * pixel;
        b.Box(new Vector3(centerU - width * 0.5f, centerY - height * 0.5f, z + 0.02f),
            new Vector3(centerU + width * 0.5f, centerY + height * 0.5f, z + 0.16f), ink, ink, ink);
        float startX = centerU - (n * 6 - 1) * pixel * 0.5f;
        float topY = centerY + 3.5f * pixel;
        float w = pixel * 0.86f;
        for (int i = 0; i < n; i++)
        {
            byte[] glyph = Glyph(word[i]);
            if (glyph == null) continue;
            for (int r = 0; r < 7; r++)
            for (int c = 0; c < 5; c++)
            {
                if ((glyph[r] & (16 >> c)) == 0) continue;
                float x = startX + i * 6 * pixel + c * pixel;
                float y = topY - (r + 1) * pixel;
                b.Quad(new Vector3(x, y, z), new Vector3(x + w, y, z), new Vector3(x + w, y + w, z), new Vector3(x, y + w, z), lit);
            }
        }
    }

    // 5x7 pixel glyphs, five bits per row with the top bit on the left.
    private static readonly Dictionary<char, byte[]> Glyphs = new()
    {
        ['A'] = new byte[] { 14, 17, 17, 31, 17, 17, 17 },
        ['B'] = new byte[] { 30, 17, 17, 30, 17, 17, 30 },
        ['C'] = new byte[] { 14, 17, 16, 16, 16, 17, 14 },
        ['D'] = new byte[] { 30, 17, 17, 17, 17, 17, 30 },
        ['E'] = new byte[] { 31, 16, 16, 30, 16, 16, 31 },
        ['F'] = new byte[] { 31, 16, 16, 30, 16, 16, 16 },
        ['G'] = new byte[] { 14, 17, 16, 23, 17, 17, 14 },
        ['H'] = new byte[] { 17, 17, 17, 31, 17, 17, 17 },
        ['I'] = new byte[] { 14, 4, 4, 4, 4, 4, 14 },
        ['J'] = new byte[] { 7, 2, 2, 2, 2, 18, 12 },
        ['K'] = new byte[] { 17, 18, 20, 24, 20, 18, 17 },
        ['L'] = new byte[] { 16, 16, 16, 16, 16, 16, 31 },
        ['M'] = new byte[] { 17, 27, 21, 21, 17, 17, 17 },
        ['N'] = new byte[] { 17, 25, 21, 19, 17, 17, 17 },
        ['O'] = new byte[] { 14, 17, 17, 17, 17, 17, 14 },
        ['P'] = new byte[] { 30, 17, 17, 30, 16, 16, 16 },
        ['Q'] = new byte[] { 14, 17, 17, 17, 21, 18, 13 },
        ['R'] = new byte[] { 30, 17, 17, 30, 20, 18, 17 },
        ['S'] = new byte[] { 14, 17, 16, 14, 1, 17, 14 },
        ['T'] = new byte[] { 31, 4, 4, 4, 4, 4, 4 },
        ['U'] = new byte[] { 17, 17, 17, 17, 17, 17, 14 },
        ['V'] = new byte[] { 17, 17, 17, 17, 17, 10, 4 },
        ['W'] = new byte[] { 17, 17, 17, 21, 21, 27, 17 },
        ['X'] = new byte[] { 17, 17, 10, 4, 10, 17, 17 },
        ['Y'] = new byte[] { 17, 17, 10, 4, 4, 4, 4 },
        ['Z'] = new byte[] { 31, 1, 2, 4, 8, 16, 31 },
    };

    private static byte[] Glyph(char ch) => Glyphs.TryGetValue(char.ToUpperInvariant(ch), out byte[] glyph) ? glyph : null;

    // -------------------------------------------------------------- palettes

    private sealed class Palette
    {
        public Color Wall, WallLight, WallDark, WallShade;
        public Color Accent, AccentLight, AccentDark;
        public Color Trim, TrimLight, TrimDark;
        public Color Fin, FinLight, FinDark;
        public Color Roof, RoofDark;
        public Color NeonA, NeonB;
        public Color Glass, GlassDark, GlassOff, GlassOffDark;
        public Color ShopGlass, ShopGlassDark;
        public Color Door, DoorDark;
        public Color Awning, AwningDark, AwningStripe;
        public Color Ink, InkLight, Base;
        public Color SignLit;
    }

    private static class Palettes
    {
        public static Palette Pink() => new()
        {
            // Storefront family: dusty rose body, cream trim, warm shop windows.
            Wall = new Color(0.84f, 0.64f, 0.66f), WallLight = new Color(0.90f, 0.74f, 0.74f), WallDark = new Color(0.58f, 0.40f, 0.45f), WallShade = new Color(0.72f, 0.52f, 0.56f),
            Accent = new Color(0.74f, 0.42f, 0.48f), AccentLight = new Color(0.86f, 0.58f, 0.60f), AccentDark = new Color(0.50f, 0.28f, 0.34f),
            Trim = new Color(0.90f, 0.84f, 0.78f), TrimLight = new Color(0.96f, 0.92f, 0.86f), TrimDark = new Color(0.66f, 0.58f, 0.54f),
            Fin = new Color(0.86f, 0.70f, 0.72f), FinLight = new Color(0.94f, 0.82f, 0.82f), FinDark = new Color(0.62f, 0.44f, 0.50f),
            Roof = new Color(0.54f, 0.38f, 0.44f), RoofDark = new Color(0.40f, 0.27f, 0.33f),
            NeonA = new Color(0.30f, 0.78f, 0.82f), NeonB = new Color(0.86f, 0.40f, 0.60f),
            Glass = new Color(0.88f, 0.72f, 0.46f), GlassDark = new Color(0.46f, 0.28f, 0.20f, 0.22f),
            GlassOff = new Color(0.28f, 0.30f, 0.38f), GlassOffDark = new Color(0.16f, 0.16f, 0.24f),
            ShopGlass = new Color(0.90f, 0.68f, 0.42f), ShopGlassDark = new Color(0.38f, 0.22f, 0.16f, 0.28f),
            Door = new Color(0.56f, 0.52f, 0.46f), DoorDark = new Color(0.22f, 0.17f, 0.15f),
            Awning = new Color(0.78f, 0.46f, 0.52f), AwningDark = new Color(0.56f, 0.32f, 0.40f), AwningStripe = new Color(0.92f, 0.86f, 0.78f),
            Ink = new Color(0.10f, 0.06f, 0.13f), InkLight = new Color(0.20f, 0.13f, 0.24f), Base = new Color(0.40f, 0.28f, 0.32f),
            SignLit = new Color(0.96f, 0.82f, 0.54f),
        };

        public static Palette Mint() => new()
        {
            // Civic family: sea-glass body, pale trim, restrained cyan accents.
            Wall = new Color(0.60f, 0.74f, 0.72f), WallLight = new Color(0.72f, 0.84f, 0.82f), WallDark = new Color(0.40f, 0.54f, 0.54f), WallShade = new Color(0.50f, 0.64f, 0.64f),
            Accent = new Color(0.38f, 0.60f, 0.60f), AccentLight = new Color(0.54f, 0.74f, 0.72f), AccentDark = new Color(0.26f, 0.44f, 0.44f),
            Trim = new Color(0.86f, 0.88f, 0.86f), TrimLight = new Color(0.94f, 0.96f, 0.94f), TrimDark = new Color(0.62f, 0.68f, 0.66f),
            Fin = new Color(0.66f, 0.80f, 0.78f), FinLight = new Color(0.78f, 0.88f, 0.86f), FinDark = new Color(0.44f, 0.60f, 0.58f),
            Roof = new Color(0.40f, 0.54f, 0.54f), RoofDark = new Color(0.30f, 0.42f, 0.42f),
            NeonA = new Color(0.78f, 0.44f, 0.62f), NeonB = new Color(0.36f, 0.76f, 0.80f),
            Glass = new Color(0.86f, 0.74f, 0.52f), GlassDark = new Color(0.42f, 0.28f, 0.22f, 0.22f),
            GlassOff = new Color(0.24f, 0.32f, 0.40f), GlassOffDark = new Color(0.14f, 0.18f, 0.24f),
            ShopGlass = new Color(0.84f, 0.68f, 0.48f), ShopGlassDark = new Color(0.34f, 0.22f, 0.18f, 0.28f),
            Door = new Color(0.56f, 0.54f, 0.48f), DoorDark = new Color(0.22f, 0.18f, 0.15f),
            Awning = new Color(0.46f, 0.66f, 0.64f), AwningDark = new Color(0.30f, 0.48f, 0.48f), AwningStripe = new Color(0.90f, 0.92f, 0.90f),
            Ink = new Color(0.06f, 0.11f, 0.14f), InkLight = new Color(0.14f, 0.24f, 0.28f), Base = new Color(0.28f, 0.42f, 0.42f),
            SignLit = new Color(0.94f, 0.84f, 0.58f),
        };

        public static Palette Peach() => new()
        {
            // Hotel family: apricot plaster, terracotta accents, warm signage.
            Wall = new Color(0.86f, 0.70f, 0.58f), WallLight = new Color(0.94f, 0.80f, 0.68f), WallDark = new Color(0.64f, 0.46f, 0.38f), WallShade = new Color(0.76f, 0.58f, 0.48f),
            Accent = new Color(0.76f, 0.48f, 0.36f), AccentLight = new Color(0.88f, 0.64f, 0.50f), AccentDark = new Color(0.54f, 0.32f, 0.26f),
            Trim = new Color(0.92f, 0.86f, 0.76f), TrimLight = new Color(0.98f, 0.94f, 0.86f), TrimDark = new Color(0.70f, 0.60f, 0.52f),
            Fin = new Color(0.90f, 0.74f, 0.62f), FinLight = new Color(0.96f, 0.86f, 0.76f), FinDark = new Color(0.68f, 0.50f, 0.42f),
            Roof = new Color(0.60f, 0.42f, 0.36f), RoofDark = new Color(0.44f, 0.32f, 0.27f),
            NeonA = new Color(0.32f, 0.76f, 0.82f), NeonB = new Color(0.90f, 0.52f, 0.32f),
            Glass = new Color(0.88f, 0.72f, 0.46f), GlassDark = new Color(0.48f, 0.28f, 0.20f, 0.22f),
            GlassOff = new Color(0.30f, 0.28f, 0.36f), GlassOffDark = new Color(0.16f, 0.14f, 0.22f),
            ShopGlass = new Color(0.88f, 0.66f, 0.42f), ShopGlassDark = new Color(0.40f, 0.22f, 0.14f, 0.28f),
            Door = new Color(0.58f, 0.50f, 0.42f), DoorDark = new Color(0.26f, 0.18f, 0.13f),
            Awning = new Color(0.82f, 0.56f, 0.44f), AwningDark = new Color(0.60f, 0.38f, 0.30f), AwningStripe = new Color(0.94f, 0.88f, 0.78f),
            Ink = new Color(0.14f, 0.07f, 0.06f), InkLight = new Color(0.28f, 0.14f, 0.12f), Base = new Color(0.44f, 0.30f, 0.25f),
            SignLit = new Color(0.96f, 0.84f, 0.58f),
        };

        public static Palette Lilac() => new()
        {
            // Office family: muted lavender body, cool trim, sparse warm windows.
            Wall = new Color(0.66f, 0.64f, 0.76f), WallLight = new Color(0.76f, 0.74f, 0.84f), WallDark = new Color(0.44f, 0.42f, 0.58f), WallShade = new Color(0.56f, 0.54f, 0.68f),
            Accent = new Color(0.50f, 0.44f, 0.70f), AccentLight = new Color(0.64f, 0.58f, 0.82f), AccentDark = new Color(0.34f, 0.30f, 0.52f),
            Trim = new Color(0.86f, 0.84f, 0.90f), TrimLight = new Color(0.94f, 0.93f, 0.96f), TrimDark = new Color(0.64f, 0.62f, 0.72f),
            Fin = new Color(0.72f, 0.70f, 0.82f), FinLight = new Color(0.84f, 0.82f, 0.90f), FinDark = new Color(0.50f, 0.46f, 0.64f),
            Roof = new Color(0.46f, 0.42f, 0.60f), RoofDark = new Color(0.34f, 0.30f, 0.48f),
            NeonA = new Color(0.34f, 0.76f, 0.82f), NeonB = new Color(0.82f, 0.44f, 0.64f),
            Glass = new Color(0.86f, 0.74f, 0.52f), GlassDark = new Color(0.44f, 0.28f, 0.20f, 0.22f),
            GlassOff = new Color(0.26f, 0.28f, 0.40f), GlassOffDark = new Color(0.14f, 0.16f, 0.26f),
            ShopGlass = new Color(0.84f, 0.68f, 0.46f), ShopGlassDark = new Color(0.36f, 0.22f, 0.16f, 0.28f),
            Door = new Color(0.56f, 0.54f, 0.50f), DoorDark = new Color(0.22f, 0.18f, 0.17f),
            Awning = new Color(0.58f, 0.52f, 0.76f), AwningDark = new Color(0.40f, 0.34f, 0.58f), AwningStripe = new Color(0.92f, 0.90f, 0.94f),
            Ink = new Color(0.09f, 0.08f, 0.18f), InkLight = new Color(0.20f, 0.17f, 0.34f), Base = new Color(0.32f, 0.28f, 0.44f),
            SignLit = new Color(0.94f, 0.84f, 0.60f),
        };
    }
}
