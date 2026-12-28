using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Cached staged meshes for the original Vancouver landmarks. Stage 0 is the original
/// landmark mesh (kept by TrackBuilder); stages 1-3 are compact authored damage looks
/// generated lazily once per kind (stripped, breached, rubble).
/// </summary>
internal static class LandmarkStageKit
{
    internal const int StageCount = 4;
    private static readonly Dictionary<string, ArrayMesh[]> Cache = new(StringComparer.Ordinal);
    private static readonly object Lock = new();

    internal static ArrayMesh GetMesh(string kind, int stage, Aabb sourceBounds)
    {
        stage = Mathf.Clamp(stage, 0, StageCount - 1);
        kind ??= string.Empty;
        lock (Lock)
        {
            if (!Cache.TryGetValue(kind, out ArrayMesh[] stages))
            {
                stages = new ArrayMesh[StageCount];
                Cache[kind] = stages;
            }
            if (stages[stage] == null)
                stages[stage] = Build(kind, stage, sourceBounds);
            return stages[stage];
        }
    }

    /// <summary>
    /// Builds up to <paramref name="budget"/> uncached damage-stage meshes (stages 1-3) for
    /// <paramref name="kind"/>. Returns meshes built this call. Bounded so callers can spread
    /// warmup across frames/setup steps without a single-frame stall.
    /// </summary>
    internal static int PrewarmKind(string kind, Aabb sourceBounds, int budget = 1)
    {
        kind ??= string.Empty;
        int builtNow = 0;
        if (budget <= 0)
            return 0;

        for (int stage = 1; stage < StageCount && builtNow < budget; stage++)
        {
            bool needsBuild = false;
            lock (Lock)
            {
                if (!Cache.TryGetValue(kind, out ArrayMesh[] stages))
                {
                    stages = new ArrayMesh[StageCount];
                    Cache[kind] = stages;
                }
                needsBuild = stages[stage] == null;
            }
            if (!needsBuild)
                continue;

            ArrayMesh mesh = Build(kind, stage, sourceBounds);
            lock (Lock)
            {
                if (!Cache.TryGetValue(kind, out ArrayMesh[] stages))
                {
                    stages = new ArrayMesh[StageCount];
                    Cache[kind] = stages;
                }
                if (stages[stage] == null)
                {
                    stages[stage] = mesh;
                    builtNow++;
                }
            }
        }

        return builtNow;
    }

    internal static bool HasAllDamageStages(string kind)
    {
        kind ??= string.Empty;
        lock (Lock)
        {
            if (!Cache.TryGetValue(kind, out ArrayMesh[] stages))
                return false;
            for (int stage = 1; stage < StageCount; stage++)
                if (stages[stage] == null)
                    return false;
            return true;
        }
    }

    internal static int WarmedDamageStageCount
    {
        get
        {
            int count = 0;
            lock (Lock)
            {
                foreach (ArrayMesh[] stages in Cache.Values)
                    for (int stage = 1; stage < stages.Length; stage++)
                        if (stages[stage] != null) count++;
            }
            return count;
        }
    }

    internal static void ReleaseCaches()
    {
        lock (Lock)
        {
            Cache.Clear();
        }
    }

    internal static int CachedMeshCount
    {
        get
        {
            int count = 0;
            lock (Lock)
            {
                foreach (ArrayMesh[] stages in Cache.Values)
                    for (int i = 0; i < stages.Length; i++)
                        if (stages[i] != null) count++;
            }
            return count;
        }
    }

    private static ArrayMesh Build(string kind, int stage, Aabb b)
    {
        if (stage == 0)
            return VancouverLandmarks.Build(kind);

        Vector3 c = b.Position + b.Size * 0.5f;
        float hw = Mathf.Max(0.8f, b.Size.X * 0.5f);
        float hd = Mathf.Max(0.8f, b.Size.Z * 0.5f);
        float h = Mathf.Max(1.5f, b.Size.Y);
        float baseY = b.Position.Y;
        var brush = new KitBrush(hw, hd, h + 3f);
        switch (stage)
        {
            case 1:
                BuildStripped(kind, brush, c, hw, hd, h, baseY);
                break;
            case 2:
                BuildBreached(kind, brush, c, hw, hd, h, baseY);
                break;
            default:
                BuildRubble(kind, brush, c, hw, hd, h, baseY);
                break;
        }
        return brush.Commit($"Landmark_{kind}_Stage{stage}");
    }

    // Three-tone damage palette: cream top, mid face, dark exposed core + subtle coral/cyan edge.
    private static readonly Color Concrete = new(0.62f, 0.58f, 0.54f);
    private static readonly Color ConcreteDark = new(0.28f, 0.26f, 0.28f);
    private static readonly Color ConcreteLight = new(0.93f, 0.87f, 0.76f);
    private static readonly Color Rubble = new(0.58f, 0.54f, 0.50f);
    private static readonly Color RubbleDark = new(0.24f, 0.23f, 0.25f);
    private static readonly Color RubbleLight = new(0.90f, 0.84f, 0.74f);
    private static readonly Color Scorch = new(0.16f, 0.15f, 0.17f);
    private static readonly Color Steel = new(0.46f, 0.50f, 0.56f);
    private static readonly Color SteelDark = new(0.22f, 0.24f, 0.30f);
    private static readonly Color GlassDark = new(0.10f, 0.16f, 0.24f);
    private static readonly Color White = new(0.93f, 0.87f, 0.76f);
    private static readonly Color Cream = new(0.90f, 0.84f, 0.74f);
    private static readonly Color EdgeCoral = new(0.95f, 0.52f, 0.46f);
    private static readonly Color EdgeCyan = new(0.42f, 0.86f, 0.88f);

    private static void BuildStripped(string kind, KitBrush b, Vector3 c, float hw, float hd, float h, float baseY)
    {
        float top = baseY + h * 0.92f;
        switch (kind)
        {
            case "canada_place":
                BoxCenter(b, c, hw, hd * 0.92f, baseY, baseY + 2.2f, SteelDark, Steel, ConcreteDark);
                BoxCenter(b, c, hw * 0.92f, hd * 0.82f, baseY + 2.2f, baseY + 3.3f, White, ConcreteLight, Concrete);
                for (int i = 0; i < 5; i++)
                {
                    float cx = c.X - 20f + i * 10f;
                    float sailH = baseY + 10.5f - (i % 2) * 1.0f;
                    Prism(b, new Vector3(cx, 0, c.Z), baseY + 3.2f, sailH, 4.6f, 2.2f, 4, ConcreteLight, White, ConcreteDark, true);
                    b.Box(new Vector3(cx - 2.2f, baseY + 3.2f, c.Z - 0.2f), new Vector3(cx + 2.2f, sailH + 0.2f, c.Z + 0.2f), SteelDark, Steel, SteelDark);
                    b.Box(new Vector3(cx - 0.12f, baseY + 3.2f, c.Z - 4.6f), new Vector3(cx + 0.12f, sailH - 0.8f, c.Z + 0.12f), SteelDark, Steel, Scorch);
                }
                AddScorchBands(b, c, hw, hd, baseY, top);
                break;
            case "harbour_centre":
                BoxCenter(b, c, hw * 0.96f, hd * 0.90f, baseY, baseY + 10f, SteelDark, Concrete, ConcreteDark);
                Prism(b, c, baseY + 10f, baseY + 54f, 9.0f, 7.2f, 8, Concrete, ConcreteLight, ConcreteDark, true);
                Prism(b, c, baseY + 54f, baseY + 58f, 11.0f, 13.0f, 12, ConcreteDark, Concrete, SteelDark, false, true);
                Prism(b, c, baseY + 58f, baseY + 61f, 13.0f, 9.0f, 12, Concrete, ConcreteLight, ConcreteDark, true);
                Prism(b, c, baseY + 61f, baseY + 68f, 4.2f, 2.5f, 8, SteelDark, Steel, ConcreteDark, true);
                Prism(b, c, baseY + 68f, baseY + 78f, 1.2f, 0.25f, 6, Steel, SteelDark, SteelDark, false);
                AddScorchBands(b, c, hw, hd, baseY, top);
                break;
            case "marine_building":
                BoxCenter(b, c, hw * 0.95f, hd * 0.95f, baseY, baseY + 22f, ConcreteDark, Cream, Concrete);
                BoxCenter(b, c, hw * 0.74f, hd * 0.76f, baseY + 22f, baseY + 37f, Concrete, Cream, ConcreteDark);
                BoxCenter(b, c, hw * 0.54f, hd * 0.58f, baseY + 37f, baseY + 48f, ConcreteDark, Cream, Concrete);
                BoxCenter(b, c, hw * 0.38f, hd * 0.40f, baseY + 48f, baseY + 52f, SteelDark, Steel, ConcreteDark);
                Prism(b, c, baseY + 52f, baseY + 58f, 3.0f, 0.6f, 4, SteelDark, Concrete, SteelDark, false);
                AddWindowVoids(b, c, hw * 0.9f, hd * 0.92f, baseY + 3f, baseY + 46f, 4);
                AddScorchBands(b, c, hw, hd, baseY, top);
                break;
            case "bc_place":
                Prism(b, c, baseY, baseY + 11.5f, hw * 0.96f, hw * 0.92f, 16, SteelDark, Concrete, ConcreteDark, false);
                Prism(b, c, baseY + 11.5f, baseY + 16f, hw * 0.92f, hw * 0.68f, 16, ConcreteDark, Concrete, SteelDark, false);
                Prism(b, c, baseY + 16f, baseY + 17.5f, hw * 0.66f, hw * 0.58f, 16, SteelDark, Steel, ConcreteDark, false);
                for (int i = 0; i < 6; i++)
                {
                    float a = Mathf.Tau * i / 6f;
                    float x = c.X + Mathf.Cos(a) * hw * 0.62f;
                    float z = c.Z + Mathf.Sin(a) * hw * 0.62f;
                    b.Box(new Vector3(x - 0.22f, baseY + 16f, z - 0.22f), new Vector3(x + 0.22f, baseY + 24f, z + 0.22f), SteelDark, Steel, SteelDark);
                }
                AddScorchBands(b, c, hw, hd, baseY, top);
                break;
            case "rogers_arena":
                Prism(b, c, baseY, baseY + 11.5f, hw * 0.96f, hw * 0.92f, 16, ConcreteDark, Concrete, SteelDark, false);
                Prism(b, c, baseY + 11.5f, baseY + 16f, hw * 0.92f, hw * 0.70f, 16, Concrete, ConcreteLight, ConcreteDark, false);
                BoxCenter(b, c, hw * 0.42f, hd * 0.30f, baseY + 16f, baseY + 19f, SteelDark, Steel, ConcreteDark);
                AddScorchBands(b, c, hw, hd, baseY, top);
                break;
            case "central_library":
                BoxCenter(b, c, hw, hd * 0.92f, baseY, baseY + 3f, ConcreteDark, Cream, Concrete);
                Prism(b, c, baseY + 3f, baseY + 17f, hw * 0.85f, hw * 0.95f, 16, Cream, ConcreteLight, ConcreteDark, false);
                Prism(b, c, baseY + 17f, baseY + 21f, hw * 0.96f, hw * 0.80f, 16, ConcreteLight, White, Concrete, false);
                Prism(b, c, baseY + 21f, baseY + 24f, hw * 0.48f, hw * 0.20f, 10, ConcreteDark, Concrete, SteelDark, false);
                AddWindowVoids(b, c, hw * 0.82f, hd * 0.82f, baseY + 7f, baseY + 13f, 6);
                break;
            case "art_gallery":
                BoxCenter(b, c, hw * 0.92f, hd * 0.82f, baseY, baseY + 14f, ConcreteDark, Cream, Concrete);
                BoxCenter(b, c, hw * 0.98f, hd * 0.90f, baseY + 14f, baseY + 15.2f, Cream, ConcreteLight, Concrete);
                Prism(b, c, baseY + 15.2f, baseY + 16.8f, hw * 0.38f, hw * 0.24f, 10, SteelDark, Concrete, GlassDark, false);
                AddScorchBands(b, c, hw, hd, baseY, top);
                break;
            case "steam_clock":
                Prism(b, c, baseY, baseY + 0.8f, 0.9f, 0.75f, 8, SteelDark, Concrete, SteelDark, true);
                Prism(b, c, baseY + 0.8f, baseY + 4.0f, 0.36f, 0.30f, 8, SteelDark, Steel, SteelDark, true);
                BoxCenter(b, c, 0.84f, 0.68f, baseY + 4.0f, baseY + 5.8f, SteelDark, Concrete, SteelDark);
                Prism(b, c, baseY + 5.8f, baseY + 6.8f, 0.9f, 0.2f, 6, SteelDark, Steel, SteelDark, false);
                break;
            case "science_world":
                BoxCenter(b, c, hw * 0.58f, hd * 0.48f, baseY, baseY + 4.2f, SteelDark, Concrete, ConcreteDark);
                Prism(b, c, baseY + 4.2f, baseY + 13f, hw * 0.92f, hw * 0.95f, 16, SteelDark, Concrete, SteelDark, false);
                Prism(b, c, baseY + 13f, baseY + 26f, hw * 0.95f, hw * 0.58f, 16, Concrete, ConcreteLight, ConcreteDark, false);
                Prism(b, c, baseY + 26f, baseY + 31f, hw * 0.56f, hw * 0.18f, 12, SteelDark, Steel, ConcreteDark, false);
                AddWindowVoids(b, c, hw * 0.8f, hd * 0.8f, baseY + 6f, baseY + 24f, 5);
                break;
            default:
                BoxCenter(b, c, hw * 0.9f, hd * 0.9f, baseY, top, ConcreteDark, Concrete, ConcreteDark);
                AddScorchBands(b, c, hw, hd, baseY, top);
                break;
        }
    }

    private static void BuildBreached(string kind, KitBrush b, Vector3 c, float hw, float hd, float h, float baseY)
    {
        float top = baseY + h * 0.58f;
        switch (kind)
        {
            case "canada_place":
                BoxCenter(b, c, hw * 0.98f, hd * 0.90f, baseY, baseY + 2.2f, SteelDark, Steel, ConcreteDark);
                BoxCenter(b, c, hw * 0.75f, hd * 0.74f, baseY + 2.2f, baseY + 3.0f, ConcreteDark, Concrete, ConcreteDark);
                for (int i = 0; i < 5; i++)
                {
                    float cx = c.X - 20f + i * 10f;
                    float sailH = baseY + 5.5f - (i % 2) * 0.6f;
                    // torn stump frames only
                    b.Box(new Vector3(cx - 0.18f, baseY + 2.8f, c.Z - 4.2f), new Vector3(cx + 0.18f, sailH, c.Z + 0.18f), SteelDark, Steel, Scorch);
                    b.Box(new Vector3(cx - 2.0f, baseY + 2.8f, c.Z - 0.18f), new Vector3(cx + 2.0f, baseY + 3.2f, c.Z + 0.18f), SteelDark, SteelDark, SteelDark);
                    if (i % 2 == 0)
                        BoxCenter(b, new Vector3(cx, 0, c.Z), 3.2f, 2.6f, baseY + 2.8f, sailH - 1.2f, ConcreteDark, Concrete, Scorch);
                }
                AddRubblePile(b, c, hw * 0.8f, hd * 0.7f, baseY, 2.2f);
                break;
            case "harbour_centre":
                BoxCenter(b, c, hw * 0.92f, hd * 0.86f, baseY, baseY + 9f, SteelDark, Concrete, ConcreteDark);
                Prism(b, c, baseY + 9f, baseY + 40f, 8.6f, 6.6f, 8, ConcreteDark, Concrete, Scorch, true);
                // broken saucer remnant
                Prism(b, c, baseY + 40f, baseY + 43f, 8.0f, 10.0f, 10, ConcreteDark, SteelDark, Scorch, false, true);
                BoxCenter(b, c, 2.0f, 2.0f, baseY + 9f, baseY + 18f, Scorch, GlassDark, Scorch); // exposed core
                AddRubblePile(b, c, hw * 0.6f, hd * 0.6f, baseY, 3.5f);
                break;
            case "marine_building":
                BoxCenter(b, c, hw * 0.95f, hd * 0.95f, baseY, baseY + 20f, ConcreteDark, Cream, Concrete);
                // breached front opening
                BoxCenter(b, new Vector3(c.X - hw * 0.55f, 0, c.Z), hw * 0.35f, hd * 0.96f, baseY, baseY + 30f, ConcreteDark, Concrete, ConcreteDark);
                BoxCenter(b, new Vector3(c.X + hw * 0.55f, 0, c.Z), hw * 0.35f, hd * 0.96f, baseY, baseY + 24f, ConcreteDark, Concrete, ConcreteDark);
                BoxCenter(b, c, hw * 0.20f, hd * 0.45f, baseY + 20f, baseY + 30f, Concrete, Cream, ConcreteDark);
                BoxCenter(b, c, 2.0f, 1.6f, baseY + 1f, baseY + 16f, Scorch, GlassDark, Scorch);
                AddRubblePile(b, c, hw * 0.7f, hd * 0.7f, baseY, 3.0f);
                break;
            case "bc_place":
                Prism(b, c, baseY, baseY + 10.5f, hw * 0.94f, hw * 0.90f, 16, SteelDark, Concrete, ConcreteDark, false);
                Prism(b, c, baseY + 10.5f, baseY + 13.5f, hw * 0.86f, hw * 0.72f, 16, ConcreteDark, Concrete, Scorch, false);
                for (int i = 0; i < 4; i++)
                {
                    float a = Mathf.Tau * i / 4f;
                    float x = c.X + Mathf.Cos(a) * hw * 0.55f;
                    float z = c.Z + Mathf.Sin(a) * hw * 0.55f;
                    b.Box(new Vector3(x - 0.3f, baseY + 10f, z - 0.3f), new Vector3(x + 0.3f, baseY + 16f, z + 0.3f), SteelDark, Steel, SteelDark);
                }
                AddRubblePile(b, c, hw * 0.55f, hd * 0.55f, baseY, 2.8f);
                break;
            case "rogers_arena":
                Prism(b, c, baseY, baseY + 10f, hw * 0.94f, hw * 0.90f, 16, ConcreteDark, Concrete, SteelDark, false);
                Prism(b, c, baseY + 10f, baseY + 13.5f, hw * 0.88f, hw * 0.74f, 16, ConcreteDark, ConcreteLight, Scorch, false);
                BoxCenter(b, c, hw * 0.28f, hd * 0.20f, baseY + 13f, baseY + 15f, SteelDark, Steel, ConcreteDark);
                AddRubblePile(b, c, hw * 0.5f, hd * 0.45f, baseY, 2.5f);
                break;
            case "central_library":
                BoxCenter(b, c, hw * 0.96f, hd * 0.90f, baseY, baseY + 3f, ConcreteDark, Cream, Concrete);
                Prism(b, c, baseY + 3f, baseY + 15f, hw * 0.82f, hw * 0.92f, 16, Cream, ConcreteLight, ConcreteDark, false);
                Prism(b, c, baseY + 15f, baseY + 17.5f, hw * 0.88f, hw * 0.74f, 12, ConcreteDark, Concrete, Scorch, false);
                BoxCenter(b, c, hw * 0.30f, hd * 0.30f, baseY + 3f, baseY + 11f, Scorch, GlassDark, Scorch);
                AddRubblePile(b, c, hw * 0.55f, hd * 0.55f, baseY, 2.4f);
                break;
            case "art_gallery":
                BoxCenter(b, c, hw * 0.90f, hd * 0.80f, baseY, baseY + 11f, ConcreteDark, Cream, Concrete);
                BoxCenter(b, c, hw * 0.94f, hd * 0.86f, baseY + 11f, baseY + 12.2f, Cream, ConcreteLight, Concrete);
                BoxCenter(b, c, hw * 0.25f, hd * 0.25f, baseY + 1f, baseY + 8f, Scorch, GlassDark, Scorch);
                AddRubblePile(b, c, hw * 0.6f, hd * 0.55f, baseY, 2.0f);
                break;
            case "steam_clock":
                Prism(b, c, baseY, baseY + 0.8f, 0.9f, 0.75f, 8, SteelDark, Concrete, SteelDark, true);
                BoxCenter(b, c, 0.34f, 0.30f, baseY + 0.8f, baseY + 3.4f, SteelDark, Steel, SteelDark);
                BoxCenter(b, c, 0.65f, 0.55f, baseY + 3.4f, baseY + 4.2f, Scorch, ConcreteDark, SteelDark);
                AddRubblePile(b, c, 0.9f, 0.9f, baseY, 0.8f);
                break;
            case "science_world":
                BoxCenter(b, c, hw * 0.56f, hd * 0.46f, baseY, baseY + 4.0f, SteelDark, Concrete, ConcreteDark);
                Prism(b, c, baseY + 4.0f, baseY + 12f, hw * 0.88f, hw * 0.90f, 16, SteelDark, Concrete, Scorch, false);
                Prism(b, c, baseY + 12f, baseY + 18f, hw * 0.82f, hw * 0.55f, 12, ConcreteDark, Concrete, Scorch, false);
                BoxCenter(b, c, hw * 0.25f, hd * 0.25f, baseY + 4.0f, baseY + 12f, Scorch, GlassDark, Scorch);
                AddRubblePile(b, c, hw * 0.6f, hd * 0.55f, baseY, 3.0f);
                break;
            default:
                BoxCenter(b, c, hw * 0.85f, hd * 0.85f, baseY, top, ConcreteDark, Concrete, Scorch);
                AddRubblePile(b, c, hw * 0.7f, hd * 0.7f, baseY, 2.5f);
                break;
        }
    }

    private static void BuildRubble(string kind, KitBrush b, Vector3 c, float hw, float hd, float h, float baseY)
    {
        // Low rubble footprint keeps passable obstacle.
        float rx = hw * 0.85f;
        float rz = hd * 0.85f;
        float rh = Mathf.Clamp(h * 0.08f, 0.8f, 3.2f);
        BoxCenter(b, c, rx, rz, baseY, baseY + 0.35f, RubbleDark, Rubble, ConcreteDark);
        AddRubblePile(b, c, rx * 0.95f, rz * 0.95f, baseY, rh);

        // A few broken stubs hint at the original kind.
        switch (kind)
        {
            case "canada_place":
                for (int i = 0; i < 3; i++)
                {
                    float cx = c.X - 14f + i * 14f;
                    b.Box(new Vector3(cx - 0.3f, baseY, c.Z - 1.8f), new Vector3(cx + 0.3f, baseY + 2.0f, c.Z + 1.8f), SteelDark, Steel, Scorch);
                }
                break;
            case "harbour_centre":
                Prism(b, c, baseY, baseY + Mathf.Min(5.5f, h * 0.1f), 4.0f, 2.5f, 6, ConcreteDark, Rubble, Scorch, false);
                break;
            case "marine_building":
                BoxCenter(b, c, hw * 0.25f, hd * 0.25f, baseY, baseY + 3.2f, ConcreteDark, Cream, Scorch);
                break;
            case "bc_place":
            case "rogers_arena":
                Prism(b, c, baseY, baseY + 2.2f, hw * 0.55f, hw * 0.48f, 12, ConcreteDark, Rubble, Scorch, false);
                break;
            case "central_library":
                Prism(b, c, baseY, baseY + 2.4f, hw * 0.45f, hw * 0.35f, 10, Cream, RubbleLight, ConcreteDark, false);
                break;
            case "science_world":
                Prism(b, c, baseY, baseY + 2.8f, hw * 0.45f, hw * 0.25f, 10, SteelDark, Rubble, Scorch, false);
                break;
            case "art_gallery":
                BoxCenter(b, c, hw * 0.35f, hd * 0.3f, baseY, baseY + 1.8f, ConcreteDark, Cream, Rubble);
                break;
            case "steam_clock":
                b.Box(new Vector3(c.X - 0.25f, baseY, c.Z - 0.25f), new Vector3(c.X + 0.25f, baseY + 1.2f, c.Z + 0.25f), SteelDark, Steel, Scorch);
                break;
        }
    }

    private static void BoxCenter(KitBrush b, Vector3 center, float hx, float hz, float y0, float y1, Color side, Color top, Color front)
    {
        b.Box(new Vector3(center.X - hx, y0, center.Z - hz), new Vector3(center.X + hx, y1, center.Z + hz), side, top, front);
    }

    private static void Prism(KitBrush b, Vector3 center, float y0, float y1, float radius, float topRadius, int sides,
        Color side, Color top, Color shade, bool capTop, bool capBottom = false)
    {
        // KitBrush.Prism adds y0/y1 to center.Y; stage builder supplies absolute
        // ground-relative heights, so keep only the horizontal center here.
        b.Prism(new Vector3(center.X, 0f, center.Z), y0, y1, radius, topRadius, sides, side, top, shade, capTop, capBottom);
    }

    private static void AddScorchBands(KitBrush b, Vector3 c, float hw, float hd, float baseY, float top)
    {
        float y = baseY + (top - baseY) * 0.35f;
        b.Box(new Vector3(c.X - hw * 0.65f, y, c.Z - hd - 0.05f), new Vector3(c.X + hw * 0.15f, y + (top - baseY) * 0.18f, c.Z - hd + 0.05f), Scorch, Scorch, Scorch);
        b.Box(new Vector3(c.X - hw - 0.05f, y * 0.9f, c.Z - hd * 0.2f), new Vector3(c.X - hw + 0.05f, y * 0.9f + (top - baseY) * 0.22f, c.Z + hd * 0.55f), Scorch, Scorch, Scorch);
    }

    private static void AddWindowVoids(KitBrush b, Vector3 c, float hw, float hd, float y0, float y1, int count)
    {
        float step = (y1 - y0) / Mathf.Max(1, count);
        for (int i = 0; i < count; i++)
        {
            float y = y0 + i * step + step * 0.2f;
            float h = step * 0.45f;
            float x = Mathf.Lerp(c.X - hw * 0.55f, c.X + hw * 0.55f, (i % 3) / 2f);
            b.Box(new Vector3(x - hw * 0.08f, y, c.Z - hd - 0.06f), new Vector3(x + hw * 0.08f, y + h, c.Z - hd + 0.06f), GlassDark, Scorch, GlassDark);
        }
    }

    private static void AddRubblePile(KitBrush b, Vector3 c, float hx, float hz, float baseY, float height)
    {
        b.Box(new Vector3(c.X - hx * 0.55f, baseY, c.Z - hz * 0.45f), new Vector3(c.X - hx * 0.05f, baseY + height * 0.65f, c.Z + hz * 0.20f), RubbleDark, Rubble, RubbleLight);
        b.Box(new Vector3(c.X + hx * 0.05f, baseY, c.Z - hz * 0.15f), new Vector3(c.X + hx * 0.60f, baseY + height, c.Z + hz * 0.65f), Rubble, RubbleLight, RubbleDark);
        b.Box(new Vector3(c.X - hx * 0.20f, baseY, c.Z + hz * 0.05f), new Vector3(c.X + hx * 0.25f, baseY + height * 0.45f, c.Z + hz * 0.70f), RubbleDark, Rubble, RubbleDark);
        b.Box(new Vector3(c.X - hx * 0.10f, baseY, c.Z - hz * 0.60f), new Vector3(c.X + hx * 0.18f, baseY + height * 0.35f, c.Z - hz * 0.10f), ConcreteDark, RubbleLight, Rubble);
        // Subtle broken edge accent.
        b.Box(new Vector3(c.X - hx * 0.15f, baseY + height * 0.45f, c.Z - hz * 0.05f), new Vector3(c.X + hx * 0.15f, baseY + height * 0.45f + 0.10f, c.Z + hz * 0.25f), EdgeCoral, EdgeCyan, EdgeCoral);
    }
}

