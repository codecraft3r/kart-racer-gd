using Godot;
using System;
using System.Collections.Generic;
using Side = KitBrush.Side;

/// <summary>
/// Cached staged meshes for the original Vancouver city-block buildings. Stage 0 is the
/// existing detailed CityBlockKit mesh; stages 1-3 are compact authored damage looks
/// generated once per variant (stripped facade, breached/opened, low rubble).
/// </summary>
internal static class CityBlockStageKit
{
    internal const int StageCount = 4;
    private static readonly ArrayMesh[] Cache = new ArrayMesh[CityBlockKit.VariantCount * StageCount];
    private static readonly bool[] Built = new bool[CityBlockKit.VariantCount * StageCount];
    private static readonly object Lock = new();
    private static int _prewarmCursor;

    internal static ArrayMesh GetMesh(int variant, int stage)
    {
        variant = Mathf.Clamp(variant, 0, CityBlockKit.VariantCount - 1);
        stage = Mathf.Clamp(stage, 0, StageCount - 1);
        int key = variant * StageCount + stage;
        lock (Lock)
        {
            if (!Built[key])
            {
                Cache[key] = Build(variant, stage);
                Built[key] = true;
            }
            return Cache[key];
        }
    }

    /// <summary>
    /// Builds up to <paramref name="budget"/> uncached damage-stage meshes (stages 1-3 for
    /// all variants). Returns the number of meshes built this call. Call repeatedly (e.g. once
    /// per frame during setup) to avoid a single-frame stall; safe to call after full warm.
    /// </summary>
    internal static int PrewarmStep(int budget = 1)
    {
        int builtNow = 0;
        int total = CityBlockKit.VariantCount * (StageCount - 1);
        if (budget <= 0 || total <= 0)
            return 0;

        for (int scanned = 0; scanned < total && builtNow < budget; scanned++)
        {
            int cursor = _prewarmCursor % total;
            _prewarmCursor = (cursor + 1) % total;
            int variant = cursor / (StageCount - 1);
            int stage = 1 + (cursor % (StageCount - 1)); // stages 1-3 only
            int key = variant * StageCount + stage;

            bool needsBuild = false;
            lock (Lock)
                needsBuild = !Built[key];
            if (!needsBuild)
                continue;

            // Build outside lock? Build() is pure; store under lock.
            ArrayMesh mesh = Build(variant, stage);
            lock (Lock)
            {
                if (!Built[key])
                {
                    Cache[key] = mesh;
                    Built[key] = true;
                    builtNow++;
                }
            }
        }

        return builtNow;
    }

    internal static bool IsWarmed()
    {
        lock (Lock)
        {
            for (int variant = 0; variant < CityBlockKit.VariantCount; variant++)
                for (int stage = 1; stage < StageCount; stage++)
                    if (!Built[variant * StageCount + stage])
                        return false;
        }
        return true;
    }

    internal static int WarmedDamageStageCount
    {
        get
        {
            int count = 0;
            lock (Lock)
            {
                for (int variant = 0; variant < CityBlockKit.VariantCount; variant++)
                    for (int stage = 1; stage < StageCount; stage++)
                        if (Built[variant * StageCount + stage] && Cache[variant * StageCount + stage] != null)
                            count++;
            }
            return count;
        }
    }

    internal static int DamageStageMeshCount => CityBlockKit.VariantCount * (StageCount - 1);

    internal static void ReleaseCaches()
    {
        lock (Lock)
        {
            Array.Clear(Cache, 0, Cache.Length);
            Array.Clear(Built, 0, Built.Length);
            _prewarmCursor = 0;
        }
    }

    internal static int CachedMeshCount
    {
        get
        {
            int count = 0;
            lock (Lock)
            {
                for (int i = 0; i < Built.Length; i++)
                    if (Built[i] && Cache[i] != null) count++;
            }
            return count;
        }
    }

    private static ArrayMesh Build(int variant, int stage)
    {
        if (stage == 0)
            return CityBlockKit.Build(variant);

        Spec s = SpecFor(variant);
        var b = new KitBrush(s.Hw, s.Hd, s.Top + 3.2f);
        switch (stage)
        {
            case 1:
                BuildStripped(b, s);
                break;
            case 2:
                BuildBreached(b, s);
                break;
            default:
                BuildRubble(b, s);
                break;
        }
        return b.Commit($"CityBlock{variant:00}_Stage{stage}");
    }

    // Keep stage meshes compatible with CityBlockKit's sizing/scale model.
    private static Spec SpecFor(int variant) => SpecFromVariant(variant);

    // Mirror CityBlockKit specs we need (dimensions and palette).
    private readonly struct Spec
    {
        public readonly int Id;
        public readonly float Hw;
        public readonly float Hd;
        public readonly float Ground;
        public readonly float FloorH;
        public readonly int Floors;
        public readonly Palette Pal;
        public float Top => Ground + Floors * FloorH;
        public Spec(int id, float hw, float hd, float ground, float floorH, int floors, Palette pal)
        { Id = id; Hw = hw; Hd = hd; Ground = ground; FloorH = floorH; Floors = floors; Pal = pal; }
    }

    private sealed class Palette
    {
        public Color Wall, WallLight, WallDark, WallShade;
        public Color Accent, AccentDark;
        public Color Trim, TrimDark;
        public Color Roof, RoofDark;
        public Color Ink, InkLight, Base;
        public Color Rubble, RubbleDark, RubbleLight;
        public Color GlassDark;
    }

    private static Spec SpecFromVariant(int variant) => variant switch
    {
        0 => new Spec(0, 4.9f, 4.2f, 4.5f, 3.5f, 1, PalPink()),
        1 => new Spec(1, 4.5f, 4.4f, 4.3f, 3.35f, 2, PalMint()),
        2 => new Spec(2, 5.1f, 4.1f, 4.6f, 3.6f, 1, PalPeach()),
        3 => new Spec(3, 4.6f, 4.4f, 4.3f, 3.4f, 2, PalLilac()),
        4 => new Spec(4, 4.8f, 4.4f, 4.3f, 3.1f, 4, PalMint()),
        5 => new Spec(5, 5.0f, 4.3f, 4.2f, 3.1f, 4, PalPink()),
        6 => new Spec(6, 4.6f, 4.4f, 4.3f, 3.05f, 5, PalPeach()),
        7 => new Spec(7, 4.7f, 4.3f, 4.3f, 3.0f, 6, PalLilac()),
        8 => new Spec(8, 5.1f, 4.9f, 4.5f, 3.1f, 6, PalMint()),
        9 => new Spec(9, 4.8f, 4.6f, 4.4f, 3.1f, 6, PalPink()),
        10 => new Spec(10, 4.9f, 4.6f, 4.4f, 3.1f, 5, PalPeach()),
        11 => new Spec(11, 4.9f, 4.7f, 4.6f, 3.05f, 7, PalLilac()),
        _ => new Spec(0, 4.8f, 4.4f, 4.3f, 3.1f, 3, PalPink()),
    };

    // Damage palette: cream top, mid face, dark exposed core, subtle coral/cyan edge.
    private static readonly Color DmgCream = new(0.93f, 0.87f, 0.76f);
    private static readonly Color DmgMid = new(0.62f, 0.58f, 0.54f);
    private static readonly Color DmgDark = new(0.24f, 0.23f, 0.25f);
    private static readonly Color DmgCore = new(0.16f, 0.15f, 0.17f);
    private static readonly Color DmgEdgeCoral = new(0.95f, 0.52f, 0.46f);
    private static readonly Color DmgEdgeCyan = new(0.42f, 0.86f, 0.88f);

    // Stage 1: preserved silhouette with a visible wound (shell intact, darkened exposed interior hints).
    private static void BuildStripped(KitBrush b, Spec s)
    {
        Palette p = s.Pal;
        float h = s.Top;
        // Shell keeps full silhouette: cream top band, mid face, dark exposed core accents.
        b.Wall(Side.Front, -s.Hw, s.Hw, 0f, h, DmgMid, DmgCream);
        b.Wall(Side.Back, s.Hw, -s.Hw, 0f, h, DmgMid, DmgDark);
        b.Wall(Side.Left, -s.Hd, s.Hd, 0f, h, DmgDark, DmgMid);
        b.Wall(Side.Right, s.Hd, -s.Hd, 0f, h, DmgDark, DmgMid);
        b.QuadN(new Vector3(-s.Hw, h, -s.Hd), new Vector3(s.Hw, h, -s.Hd), new Vector3(s.Hw, h, s.Hd), new Vector3(-s.Hw, h, s.Hd), Vector3.Up, DmgCream, DmgCream, DmgMid, DmgMid);
        // Base
        b.Box(new Vector3(-s.Hw - 0.07f, 0f, -s.Hd - 0.07f), new Vector3(s.Hw + 0.07f, 0.52f, s.Hd + 0.07f), DmgDark, DmgDark, DmgMid);
        // Broken window voids / scorch marks on front and sides.
        AddWindowGrid(b, s, h - 0.35f, 0f);
        AddDamageMarks(b, s, 0.35f, 0.55f);
        AddDamageEdges(b, s, h, 0.45f);
        // Exposed floor slabs (cream/mid read)
        for (int f = 1; f <= s.Floors; f++)
        {
            float y = s.Ground + f * s.FloorH;
            b.Box(new Vector3(-s.Hw - 0.05f, y - 0.12f, -s.Hd - 0.05f), new Vector3(s.Hw + 0.05f, y + 0.02f, s.Hd + 0.05f), DmgDark, DmgMid, DmgCream);
        }
    }

    // Stage 2: breached - major silhouette mass broken, exposed interior, recognizable shell remains.
    private static void BuildBreached(KitBrush b, Spec s)
    {
        Palette p = s.Pal;
        float h = Mathf.Max(s.Ground + s.FloorH * 0.8f, s.Top * 0.62f);
        float frontOpenH = Mathf.Min(h * 0.75f, s.Ground + s.FloorH * 1.2f);
        // Back and side walls stand lower / uneven.
        b.Wall(Side.Back, s.Hw, -s.Hw, 0f, h, DmgMid, DmgDark);
        b.Wall(Side.Left, -s.Hd, s.Hd, 0f, h * 0.92f, DmgDark, DmgMid);
        b.Wall(Side.Right, s.Hd, -s.Hd, 0f, h * 0.88f, DmgDark, DmgMid);
        // Front wall only as pillars around a breach (broken mass).
        float gap = s.Hw * 0.45f;
        b.Wall(Side.Front, -s.Hw, -gap, 0f, h, DmgMid, DmgCream);
        b.Wall(Side.Front, gap, s.Hw, 0f, h * 0.85f, DmgMid, DmgCream);
        b.Wall(Side.Front, -gap, gap, frontOpenH, h * 0.78f, DmgMid, DmgCream);
        // Broken roof slab (cream edge reads as remaining top).
        b.QuadN(new Vector3(-s.Hw, h * 0.78f, -s.Hd), new Vector3(s.Hw, h * 0.78f, -s.Hd), new Vector3(s.Hw, h * 0.78f, s.Hd), new Vector3(-s.Hw, h * 0.78f, s.Hd), Vector3.Up, DmgCream, DmgCream, DmgMid, DmgMid);
        // Interior dark mass visible through breach
        b.Box(new Vector3(-gap * 0.85f, 0.05f, -s.Hd * 0.45f), new Vector3(gap * 0.85f, frontOpenH * 0.95f, s.Hd * 0.55f), DmgCore, DmgDark, DmgCore);
        // Rubble pile at front
        b.Box(new Vector3(-gap - 0.8f, 0f, -s.Hd - 0.9f), new Vector3(gap + 0.8f, 1.4f, -s.Hd + 0.5f), DmgDark, DmgMid, DmgCream);
        b.Box(new Vector3(-1.2f, 0f, -s.Hd - 0.3f), new Vector3(1.4f, 2.1f, s.Hd * 0.1f), DmgMid, DmgCream, DmgDark);
        AddWindowGrid(b, s, h * 0.82f, gap + 0.45f);
        AddDamageMarks(b, s, 0.55f, 0.7f);
        AddDamageEdges(b, s, h, 0.75f);
        b.Box(new Vector3(-s.Hw - 0.07f, 0f, -s.Hd - 0.07f), new Vector3(s.Hw + 0.07f, 0.52f, s.Hd + 0.07f), DmgDark, DmgDark, DmgMid);
    }

    // Stage 3: low rubble - 3-5 large recognizable pieces plus rubble.
    private static void BuildRubble(KitBrush b, Spec s)
    {
        Palette p = s.Pal;
        float hw = s.Hw * 0.95f;
        float hd = s.Hd * 0.95f;
        // Ground slab / broken floor (dark core exposed)
        b.Box(new Vector3(-hw, 0f, -hd), new Vector3(hw, 0.35f, hd), DmgDark, DmgCore, DmgMid);
        // Large recognizable pieces (3-5)
        b.Box(new Vector3(-hw * 0.8f, 0.2f, -hd * 0.7f), new Vector3(-hw * 0.05f, 1.35f, hd * 0.15f), DmgDark, DmgMid, DmgCream); // wall slab
        b.Box(new Vector3(hw * 0.05f, 0.2f, -hd * 0.25f), new Vector3(hw * 0.78f, 1.85f, hd * 0.75f), DmgMid, DmgCream, DmgDark); // corner mass
        b.Box(new Vector3(-hw * 0.25f, 0.2f, hd * 0.15f), new Vector3(hw * 0.30f, 0.95f, hd * 0.82f), DmgDark, DmgMid, DmgDark); // floor chunk
        // Broken wall stub
        b.Box(new Vector3(-hw, 0.2f, -hd), new Vector3(-hw + 0.6f, 1.9f, -hd + 0.6f), DmgDark, DmgMid, DmgCream);
        // Twisted beam/rebar hint with coral edge
        b.Box(new Vector3(-0.25f, 0.2f, -hd * 0.2f), new Vector3(0.25f, 2.2f, hd * 0.15f), DmgEdgeCoral, DmgEdgeCyan, DmgDark);
        // Small rubble scatter (bounded, few pieces)
        b.Box(new Vector3(hw * 0.35f, 0.0f, -hd * 0.75f), new Vector3(hw * 0.75f, 0.55f, -hd * 0.25f), DmgDark, DmgMid, DmgMid);
    }

    private static void AddDamageMarks(KitBrush b, Spec s, float density, float scorch)
    {
        Palette p = s.Pal;
        // A few dark breach panels - deterministic per model by using spec values.
        float y1 = Mathf.Max(1.0f, s.Ground * 0.35f);
        float h1 = Mathf.Min(s.Top - y1 - 0.5f, s.FloorH * 1.1f);
        if (h1 > 0.5f)
        {
            b.Panel(Side.Front, -s.Hw * 0.35f, y1, s.Hw * 0.55f * density + 0.8f, h1, 0.04f, DmgCore, DmgDark);
            b.Panel(Side.Front, s.Hw * 0.42f, y1 + s.FloorH * 0.4f, s.Hw * 0.35f, h1 * 0.8f, 0.04f, DmgCore, DmgDark);
            b.Panel(Side.Left, 0f, y1 + s.FloorH * 0.2f, s.Hd * 0.5f, h1 * 0.7f, 0.04f, DmgCore, DmgDark);
        }
        // Scorch strips
        b.Panel(Side.Front, 0f, 0.8f, s.Hw * 1.2f, 0.45f * scorch + 0.2f, 0.03f, DmgDark, DmgCore);
    }

    private static void AddDamageEdges(KitBrush b, Spec s, float h, float intensity)
    {
        // Thin bright broken edges (coral/cyan) around wound hints.
        float y = Mathf.Clamp(s.Ground * 0.5f + 1.0f, 1.0f, h - 1.0f);
        float w = s.Hw * 0.7f * intensity;
        b.Panel(Side.Front, -s.Hw * 0.25f, y, w, 0.10f, 0.05f, DmgEdgeCoral, DmgEdgeCyan);
        b.Panel(Side.Front, s.Hw * 0.35f, y + s.FloorH * 0.55f, w * 0.55f, 0.09f, 0.05f, DmgEdgeCyan, DmgEdgeCoral);
        b.Panel(Side.Left, 0.1f, y + s.FloorH * 0.25f, s.Hd * 0.45f * intensity, 0.09f, 0.05f, DmgEdgeCoral, DmgEdgeCoral);
    }

    /// <summary>
    /// Boards and exposed frames keep the staged shells reading as damaged
    /// architecture at street distance instead of blank boxes. Panels are
    /// vertex-coloured quads on the existing shared facade material.
    /// </summary>
    private static void AddWindowGrid(KitBrush b, Spec s, float maxHeight, float frontGap)
    {
        Palette p = s.Pal;
        int cols = 3;
        for (int floor = 0; floor < s.Floors; floor++)
        {
            float y = s.Ground + floor * s.FloorH + 0.85f;
            if (y + 1.5f > maxHeight)
                break;
            for (int col = 0; col < cols; col++)
            {
                float u = Mathf.Lerp(-s.Hw + 1.15f, s.Hw - 1.15f, col / (float)(cols - 1));
                if (Mathf.Abs(u) < frontGap)
                    continue;
                Color paneA = (floor + col) % 3 == 0 ? p.Ink : p.GlassDark;
                Color paneB = (floor + col) % 3 == 0 ? p.InkLight : p.AccentDark;
                b.Panel(Side.Front, u, y, 1.08f, 1.38f, 0.04f, paneA, paneB);
                b.Panel(Side.Front, u, y - 0.14f, 1.30f, 0.13f, 0.065f, p.TrimDark, p.Trim);
                b.Panel(Side.Front, u, y + 1.38f, 1.32f, 0.12f, 0.065f, p.AccentDark, p.Accent);
            }
            for (int col = 0; col < 2; col++)
            {
                float u = Mathf.Lerp(-s.Hd + 1.05f, s.Hd - 1.05f, col);
                b.Panel(Side.Left, u, y, 1.02f, 1.34f, 0.04f, p.Ink, p.GlassDark);
                b.Panel(Side.Left, u, y - 0.14f, 1.22f, 0.12f, 0.065f, p.TrimDark, p.Trim);
                b.Panel(Side.Right, u, y, 1.02f, 1.34f, 0.04f, p.Ink, p.GlassDark);
                b.Panel(Side.Right, u, y - 0.14f, 1.22f, 0.12f, 0.065f, p.TrimDark, p.Trim);
            }
        }
    }

    private static Palette PalPink() => MakePal(new Color(0.96f, 0.72f, 0.78f), new Color(1.00f, 0.82f, 0.86f), new Color(0.78f, 0.52f, 0.60f), new Color(0.86f, 0.62f, 0.69f), new Color(0.93f, 0.52f, 0.58f), new Color(0.72f, 0.36f, 0.44f), new Color(0.74f, 0.50f, 0.58f), new Color(0.58f, 0.38f, 0.46f), new Color(0.56f, 0.36f, 0.42f));
    private static Palette PalMint() => MakePal(new Color(0.72f, 0.92f, 0.86f), new Color(0.84f, 0.98f, 0.94f), new Color(0.52f, 0.74f, 0.70f), new Color(0.62f, 0.82f, 0.78f), new Color(0.46f, 0.80f, 0.76f), new Color(0.30f, 0.60f, 0.58f), new Color(0.54f, 0.72f, 0.70f), new Color(0.40f, 0.56f, 0.56f), new Color(0.36f, 0.54f, 0.54f));
    private static Palette PalPeach() => MakePal(new Color(0.98f, 0.78f, 0.64f), new Color(1.00f, 0.88f, 0.76f), new Color(0.82f, 0.58f, 0.46f), new Color(0.90f, 0.68f, 0.56f), new Color(0.92f, 0.60f, 0.42f), new Color(0.72f, 0.42f, 0.30f), new Color(0.78f, 0.56f, 0.46f), new Color(0.60f, 0.42f, 0.34f), new Color(0.58f, 0.40f, 0.32f));
    private static Palette PalLilac() => MakePal(new Color(0.80f, 0.74f, 0.96f), new Color(0.90f, 0.86f, 1.00f), new Color(0.58f, 0.52f, 0.78f), new Color(0.70f, 0.64f, 0.88f), new Color(0.62f, 0.52f, 0.92f), new Color(0.42f, 0.34f, 0.70f), new Color(0.62f, 0.56f, 0.82f), new Color(0.44f, 0.40f, 0.64f), new Color(0.40f, 0.34f, 0.56f));

    private static Palette MakePal(Color wall, Color wallLight, Color wallDark, Color wallShade, Color accent, Color accentDark, Color roof, Color roofDark, Color baseColor)
    {
        return new Palette
        {
            Wall = wall, WallLight = wallLight, WallDark = wallDark, WallShade = wallShade,
            Accent = accent, AccentDark = accentDark,
            Trim = new Color(0.96f, 0.94f, 0.90f), TrimDark = new Color(0.80f, 0.74f, 0.68f),
            Roof = roof, RoofDark = roofDark,
            Ink = new Color(0.10f, 0.08f, 0.12f), InkLight = new Color(0.22f, 0.18f, 0.24f),
            Base = baseColor,
            Rubble = new Color(0.56f, 0.49f, 0.45f), RubbleDark = new Color(0.36f, 0.31f, 0.29f), RubbleLight = new Color(0.74f, 0.66f, 0.59f),
            GlassDark = new Color(0.18f, 0.18f, 0.26f, 0.9f)
        };
    }
}
