using Godot;
using System.Collections.Generic;

/// <summary>
/// Cached four-stage visuals and simplified colliders for the T3 storefront and
/// building-facade breakables. Every placement shares the same ArrayMeshes, shapes
/// and one unshaded vertex-colour material per visual state, so breaking a facade
/// adds no per-instance mesh or material.
/// </summary>
public static class StorefrontDestructionKit
{
    public const int StageCount = 4;

    private static readonly Dictionary<(StreetBreakableKind Kind, int Stage), ArrayMesh> Meshes = new();
    private static readonly Dictionary<(StreetBreakableKind Kind, int Stage), Shape3D> Shapes = new();
    private static readonly Dictionary<int, StandardMaterial3D> Materials = new();

    public static int CachedMeshCount => Meshes.Count;
    public static int CachedShapeCount => Shapes.Count;
    public static int CachedMaterialCount => Materials.Count;

    private static readonly Color Facade = new(0.58f, 0.56f, 0.52f);
    private static readonly Color FacadeDark = new(0.36f, 0.35f, 0.33f);
    private static readonly Color FacadeLight = new(0.72f, 0.70f, 0.66f);
    private static readonly Color Glass = new(0.42f, 0.72f, 0.86f);
    private static readonly Color GlassDark = new(0.16f, 0.28f, 0.34f);
    private static readonly Color GlassCrack = new(0.88f, 0.95f, 1.00f);
    private static readonly Color Steel = new(0.44f, 0.47f, 0.50f);
    private static readonly Color SteelDark = new(0.25f, 0.27f, 0.29f);
    private static readonly Color Rust = new(0.48f, 0.29f, 0.16f);
    private static readonly Color SignRed = new(0.78f, 0.20f, 0.28f);
    private static readonly Color Neon = new(0.22f, 0.94f, 1.00f);
    private static readonly Color Interior = new(0.09f, 0.09f, 0.11f);
    private static readonly Color Rebar = new(0.38f, 0.24f, 0.14f);
    private static readonly Color Rubble = new(0.44f, 0.43f, 0.41f);
    private static readonly Color RubbleDark = new(0.31f, 0.30f, 0.29f);

    public static bool Handles(StreetBreakableKind kind) =>
        kind is StreetBreakableKind.Storefront or StreetBreakableKind.BuildingFacade;

    /// <summary>Drops every cached mesh, shape and material owned by this kit.</summary>
    public static void ReleaseCaches()
    {
        foreach (ArrayMesh mesh in Meshes.Values)
            mesh?.Dispose();
        foreach (Shape3D shape in Shapes.Values)
            shape?.Dispose();
        foreach (StandardMaterial3D material in Materials.Values)
            material?.Dispose();
        Meshes.Clear();
        Shapes.Clear();
        Materials.Clear();
    }

    public static ArrayMesh MeshFor(StreetBreakableKind kind, int stage)
    {
        int index = ClampStage(stage);
        var key = (kind, index);
        if (!Meshes.TryGetValue(key, out ArrayMesh mesh))
        {
            mesh = BuildStageMesh(kind, index);
            Meshes[key] = mesh;
        }
        return mesh;
    }

    public static Shape3D ShapeFor(StreetBreakableKind kind, int stage)
    {
        int index = ClampStage(stage);
        var key = (kind, index);
        if (!Shapes.TryGetValue(key, out Shape3D shape))
        {
            shape = BuildStageShape(kind, index);
            Shapes[key] = shape;
        }
        return shape;
    }

    public static Vector3 ShapeOffset(StreetBreakableKind kind, int stage)
    {
        int index = ClampStage(stage);
        return kind switch
        {
            StreetBreakableKind.Storefront => index switch
            {
                0 => new Vector3(0f, 1.50f, 0f),
                1 => new Vector3(0f, 1.40f, 0f),
                2 => new Vector3(0f, 0.90f, 0f),
                _ => new Vector3(0f, 0.40f, 0f)
            },
            StreetBreakableKind.BuildingFacade => index switch
            {
                0 => new Vector3(0f, 3.00f, 0f),
                1 => new Vector3(0f, 2.70f, 0f),
                2 => new Vector3(1.20f, 1.80f, 0f),
                _ => new Vector3(0f, 0.60f, 0f)
            },
            _ => Vector3.Zero
        };
    }

    public static StandardMaterial3D MaterialFor(int stage)
    {
        int index = ClampStage(stage);
        if (Materials.TryGetValue(index, out StandardMaterial3D material))
            return material;

        Color tint = index switch
        {
            0 => Colors.White,
            1 => new Color(0.84f, 0.82f, 0.79f),
            2 => new Color(0.70f, 0.68f, 0.65f),
            _ => new Color(0.54f, 0.53f, 0.51f)
        };
        material = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Roughness = 0.75f + index * 0.05f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            AlbedoColor = tint
        };
        Materials[index] = material;
        return material;
    }

    /// <summary>Registers one cached visual per stage through DestructibleProp.</summary>
    public static void BuildVisuals(DestructibleProp prop, StreetBreakableKind kind, DestructibleProfile profile)
    {
        if (prop == null)
            return;

        int stages = StageLimit(profile);
        for (int stage = 0; stage < stages; stage++)
        {
            var visual = new MeshInstance3D
            {
                Name = $"Stage{stage}Visual",
                Mesh = MeshFor(kind, stage),
                MaterialOverride = MaterialFor(stage),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            prop.AddStageVisual(stage, visual);
        }
    }

    /// <summary>Registers one collider per stage; later stages keep the last shape when broken.</summary>
    public static void BuildColliders(StaticBody3D body, DestructibleProp prop,
        StreetBreakableKind kind, DestructibleProfile profile)
    {
        if (body == null || prop == null)
            return;

        int stages = StageLimit(profile);
        for (int stage = 0; stage < stages; stage++)
        {
            var shape = new CollisionShape3D
            {
                Name = stage == 0 ? "MainShape" : $"Stage{stage}Shape",
                Shape = ShapeFor(kind, stage),
                Position = ShapeOffset(kind, stage)
            };
            body.AddChild(shape);

            if (stages == 1)
                prop.AddCollider(shape, 0, 0);
            else if (stage == stages - 1)
                prop.AddCollider(shape, stage, int.MaxValue, keepWhenBroken: true);
            else
                prop.AddCollider(shape, stage, stage);
        }
    }

    private static int StageLimit(DestructibleProfile profile) =>
        Mathf.Clamp(profile?.StageCount ?? StageCount, 1, StageCount);

    private static int ClampStage(int stage) => Mathf.Clamp(stage, 0, StageCount - 1);

    private static Shape3D BuildStageShape(StreetBreakableKind kind, int stage)
    {
        if (kind == StreetBreakableKind.BuildingFacade)
        {
            return stage switch
            {
                0 => new BoxShape3D { Size = new Vector3(8.5f, 6.0f, 1.2f) },
                1 => new BoxShape3D { Size = new Vector3(8.2f, 5.4f, 1.0f) },
                2 => new BoxShape3D { Size = new Vector3(5.8f, 3.6f, 0.9f) },
                _ => new BoxShape3D { Size = new Vector3(5.4f, 1.2f, 1.4f) }
            };
        }

        return stage switch
        {
            0 => new BoxShape3D { Size = new Vector3(4.6f, 3.0f, 0.5f) },
            1 => new BoxShape3D { Size = new Vector3(4.4f, 2.8f, 0.45f) },
            2 => new BoxShape3D { Size = new Vector3(4.0f, 1.8f, 0.4f) },
            _ => new BoxShape3D { Size = new Vector3(3.4f, 0.8f, 0.7f) }
        };
    }

    private static ArrayMesh BuildStageMesh(StreetBreakableKind kind, int stage)
    {
        using var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        if (kind == StreetBreakableKind.BuildingFacade)
            BuildFacadeStage(st, stage);
        else
            BuildStorefrontStage(st, stage);
        st.Index();
        return st.Commit();
    }

    /// <summary>Wide shop panel: intact, cracked shutter, breached opening, rubble.</summary>
    private static void BuildStorefrontStage(SurfaceTool st, int stage)
    {
        switch (stage)
        {
            case 0:
                StreetBreakableKit.AddBox(st, new Vector3(0f, 0.15f, 0f), new Vector3(4.6f, 0.30f, 0.50f), FacadeDark);
                StreetBreakableKit.AddBox(st, new Vector3(-2.15f, 1.60f, 0f), new Vector3(0.30f, 2.60f, 0.50f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(2.15f, 1.60f, 0f), new Vector3(0.30f, 2.60f, 0.50f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(0f, 2.88f, 0f), new Vector3(4.60f, 0.28f, 0.52f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(0.55f, 2.55f, 0.10f), new Vector3(2.50f, 0.34f, 0.14f), SignRed);
                StreetBreakableKit.AddBox(st, new Vector3(0.55f, 2.55f, 0.18f), new Vector3(2.00f, 0.10f, 0.04f), Neon);
                StreetBreakableKit.AddBox(st, new Vector3(-1.05f, 1.50f, 0.02f), new Vector3(1.75f, 1.95f, 0.06f), Glass);
                StreetBreakableKit.AddBox(st, new Vector3(-1.05f, 1.50f, 0.06f), new Vector3(0.05f, 1.95f, 0.05f), SteelDark);
                StreetBreakableKit.AddBox(st, new Vector3(-1.05f, 1.50f, 0.06f), new Vector3(1.75f, 0.05f, 0.05f), SteelDark);
                StreetBreakableKit.AddBox(st, new Vector3(1.25f, 1.55f, 0.04f), new Vector3(1.30f, 1.90f, 0.08f), Steel);
                for (int i = 0; i < 5; i++)
                    StreetBreakableKit.AddBox(st, new Vector3(1.25f, 0.72f + i * 0.38f, 0.10f), new Vector3(1.24f, 0.05f, 0.03f), Rust);
                StreetBreakableKit.AddBox(st, new Vector3(0.62f, 1.35f, 0.16f), new Vector3(0.12f, 0.20f, 0.06f), Neon);
                StreetBreakableKit.AddBox(st, new Vector3(1.25f, 0.05f, 0.35f), new Vector3(1.40f, 0.10f, 0.40f), FacadeDark);
                break;

            case 1:
                StreetBreakableKit.AddBox(st, new Vector3(0f, 0.12f, 0f), new Vector3(4.4f, 0.24f, 0.46f), FacadeDark);
                StreetBreakableKit.AddBox(st, new Vector3(-2.15f, 1.55f, 0f), new Vector3(0.28f, 2.50f, 0.46f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(2.15f, 1.45f, 0f), new Vector3(0.28f, 2.30f, 0.46f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(-1.15f, 2.80f, 0f), new Vector3(2.30f, 0.24f, 0.48f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(1.60f, 2.68f, 0f), new Vector3(1.10f, 0.20f, 0.46f), FacadeDark);
                StreetBreakableKit.AddBox(st, new Vector3(-1.05f, 1.45f, 0.02f), new Vector3(1.50f, 1.70f, 0.05f), GlassDark);
                StreetBreakableKit.AddBox(st, new Vector3(-1.45f, 1.85f, 0.06f), new Vector3(0.03f, 1.20f, 0.03f), GlassCrack);
                StreetBreakableKit.AddBox(st, new Vector3(-0.75f, 1.20f, 0.06f), new Vector3(0.80f, 0.03f, 0.03f), GlassCrack);
                StreetBreakableKit.AddBox(st, new Vector3(-1.05f, 1.55f, 0.06f), new Vector3(0.03f, 0.80f, 0.03f), GlassCrack);
                StreetBreakableKit.AddBox(st, new Vector3(-0.55f, 0.95f, 0.04f), new Vector3(0.55f, 0.55f, 0.04f), Interior);
                StreetBreakableKit.AddBox(st, new Vector3(1.10f, 1.65f, 0.06f), new Vector3(0.95f, 1.55f, 0.07f), Steel);
                StreetBreakableKit.AddBox(st, new Vector3(1.55f, 1.10f, 0.10f), new Vector3(0.75f, 0.65f, 0.06f), Rust);
                StreetBreakableKit.AddBox(st, new Vector3(1.18f, 0.68f, 0.08f), new Vector3(1.10f, 0.05f, 0.03f), SteelDark);
                StreetBreakableKit.AddBox(st, new Vector3(-0.35f, 2.48f, 0.10f), new Vector3(1.30f, 0.28f, 0.12f), SignRed);
                StreetBreakableKit.AddBox(st, new Vector3(-0.35f, 2.48f, 0.17f), new Vector3(1.00f, 0.07f, 0.03f), Neon);
                StreetBreakableKit.AddBox(st, new Vector3(-1.80f, 0.08f, 0.35f), new Vector3(0.60f, 0.16f, 0.30f), Rubble);
                StreetBreakableKit.AddBox(st, new Vector3(0.40f, 0.06f, 0.40f), new Vector3(0.45f, 0.12f, 0.25f), GlassDark);
                StreetBreakableKit.AddBox(st, new Vector3(1.90f, 0.05f, 0.30f), new Vector3(0.35f, 0.10f, 0.20f), RubbleDark);
                break;

            case 2:
                StreetBreakableKit.AddBox(st, new Vector3(0f, 0.10f, 0f), new Vector3(4.2f, 0.20f, 0.42f), FacadeDark);
                StreetBreakableKit.AddBox(st, new Vector3(-2.05f, 0.70f, 0f), new Vector3(0.34f, 1.20f, 0.42f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(2.05f, 0.85f, 0f), new Vector3(0.34f, 1.50f, 0.42f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(1.60f, 2.55f, 0f), new Vector3(1.20f, 0.30f, 0.44f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(0f, 2.30f, 0f), new Vector3(0.70f, 0.22f, 0.40f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(0f, 1.35f, -0.16f), new Vector3(3.50f, 2.20f, 0.16f), Interior);
                StreetBreakableKit.AddBox(st, new Vector3(-1.60f, 1.45f, 0f), new Vector3(0.35f, 0.50f, 0.36f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(-1.25f, 0.95f, 0f), new Vector3(0.30f, 0.35f, 0.34f), FacadeDark);
                StreetBreakableKit.AddBox(st, new Vector3(-0.70f, 2.05f, 0f), new Vector3(0.40f, 0.30f, 0.34f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(0.25f, 1.10f, 0f), new Vector3(0.45f, 0.40f, 0.34f), FacadeDark);
                StreetBreakableKit.AddBox(st, new Vector3(0.20f, 0.85f, -0.05f), new Vector3(2.10f, 0.12f, 0.30f), FacadeLight);
                StreetBreakableKit.AddCylinder(st, new Vector3(-1.05f, 1.30f, 0.05f), 0.035f, 0.035f, 0.75f, 4, Rebar, capTop: false);
                StreetBreakableKit.AddCylinder(st, new Vector3(-0.65f, 1.05f, -0.02f), 0.030f, 0.030f, 0.55f, 4, Rebar, capTop: false);
                StreetBreakableKit.AddBox(st, new Vector3(1.85f, 1.55f, 0.10f), new Vector3(0.45f, 0.85f, 0.06f), Rust);
                StreetBreakableKit.AddBox(st, new Vector3(-1.85f, 2.55f, 0.10f), new Vector3(0.55f, 0.30f, 0.10f), SignRed);
                StreetBreakableKit.AddBox(st, new Vector3(0.15f, 0.25f, 0.35f), new Vector3(1.30f, 0.35f, 0.40f), Rubble);
                StreetBreakableKit.AddBox(st, new Vector3(-1.20f, 0.18f, 0.30f), new Vector3(0.80f, 0.25f, 0.35f), RubbleDark);
                StreetBreakableKit.AddBox(st, new Vector3(1.45f, 0.12f, 0.30f), new Vector3(0.55f, 0.18f, 0.25f), GlassDark);
                break;

            default:
                StreetBreakableKit.AddBox(st, new Vector3(-1.55f, 0.55f, 0f), new Vector3(1.30f, 1.10f, 0.34f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(-1.80f, 1.15f, 0f), new Vector3(0.55f, 0.35f, 0.30f), FacadeDark);
                StreetBreakableKit.AddBox(st, new Vector3(-1.20f, 1.05f, 0f), new Vector3(0.45f, 0.25f, 0.30f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(0.10f, 0.25f, 0.15f), new Vector3(1.80f, 0.50f, 0.60f), Rubble);
                StreetBreakableKit.AddBox(st, new Vector3(1.30f, 0.18f, -0.10f), new Vector3(0.90f, 0.36f, 0.50f), RubbleDark);
                StreetBreakableKit.AddBox(st, new Vector3(-0.70f, 0.12f, 0.30f), new Vector3(0.80f, 0.24f, 0.40f), FacadeDark);
                StreetBreakableKit.AddBox(st, new Vector3(1.65f, 0.08f, 0.25f), new Vector3(0.50f, 0.16f, 0.30f), GlassDark);
                StreetBreakableKit.AddCylinder(st, new Vector3(-1.10f, 0.30f, 0.05f), 0.03f, 0.03f, 0.65f, 4, Rebar, capTop: false);
                StreetBreakableKit.AddCylinder(st, new Vector3(0.55f, 0.20f, -0.05f), 0.03f, 0.03f, 0.45f, 4, Rebar, capTop: false);
                StreetBreakableKit.AddBox(st, new Vector3(1.90f, 0.30f, 0.05f), new Vector3(0.40f, 0.60f, 0.25f), SignRed);
                break;
        }
    }

    /// <summary>Corner-building shell: intact, stripped, breached corner, rubble shell.</summary>
    private static void BuildFacadeStage(SurfaceTool st, int stage)
    {
        switch (stage)
        {
            case 0:
                StreetBreakableKit.AddBox(st, new Vector3(0f, 0.55f, 0f), new Vector3(8.5f, 1.10f, 0.80f), FacadeDark);
                StreetBreakableKit.AddBox(st, new Vector3(-2.60f, 0.65f, 0.43f), new Vector3(2.40f, 0.80f, 0.06f), Glass);
                StreetBreakableKit.AddBox(st, new Vector3(0.60f, 0.65f, 0.43f), new Vector3(3.20f, 0.80f, 0.06f), Glass);
                StreetBreakableKit.AddBox(st, new Vector3(-4.05f, 1.00f, 0.20f), new Vector3(0.40f, 2.00f, 0.90f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(4.05f, 1.00f, 0.20f), new Vector3(0.40f, 2.00f, 0.90f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(0f, 3.60f, 0f), new Vector3(8.5f, 4.40f, 0.70f), Facade);
                for (int col = -1; col <= 1; col++)
                {
                    float x = col * 2.60f;
                    for (int row = 0; row < 2; row++)
                    {
                        float y = 2.45f + row * 1.85f;
                        StreetBreakableKit.AddBox(st, new Vector3(x, y, 0.38f), new Vector3(1.70f, 1.25f, 0.06f), Glass);
                        StreetBreakableKit.AddBox(st, new Vector3(x, y - 0.70f, 0.42f), new Vector3(1.90f, 0.12f, 0.10f), FacadeLight);
                    }
                }
                StreetBreakableKit.AddBox(st, new Vector3(-4.05f, 3.00f, 0.45f), new Vector3(0.50f, 6.00f, 1.30f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(0f, 5.85f, 0f), new Vector3(8.70f, 0.35f, 0.95f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(0f, 1.35f, 0.45f), new Vector3(3.20f, 0.35f, 0.10f), SignRed);
                StreetBreakableKit.AddBox(st, new Vector3(0f, 1.35f, 0.52f), new Vector3(2.40f, 0.10f, 0.03f), Neon);
                break;

            case 1:
                StreetBreakableKit.AddBox(st, new Vector3(0f, 0.50f, 0f), new Vector3(8.3f, 1.00f, 0.72f), FacadeDark);
                StreetBreakableKit.AddBox(st, new Vector3(-2.70f, 0.60f, 0.40f), new Vector3(2.10f, 0.60f, 0.06f), Interior);
                StreetBreakableKit.AddBox(st, new Vector3(0.70f, 0.60f, 0.40f), new Vector3(2.60f, 0.60f, 0.06f), Interior);
                StreetBreakableKit.AddBox(st, new Vector3(-4.05f, 1.10f, 0.20f), new Vector3(0.40f, 2.20f, 0.86f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(4.05f, 1.10f, 0.20f), new Vector3(0.40f, 2.20f, 0.86f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(-3.50f, 3.50f, 0f), new Vector3(1.10f, 4.20f, 0.66f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(-0.90f, 3.80f, 0f), new Vector3(1.30f, 3.60f, 0.66f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(2.20f, 3.40f, 0f), new Vector3(1.80f, 4.40f, 0.66f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(3.70f, 2.20f, 0f), new Vector3(0.70f, 2.00f, 0.66f), FacadeDark);
                StreetBreakableKit.AddBox(st, new Vector3(-1.90f, 3.10f, -0.10f), new Vector3(1.60f, 2.60f, 0.25f), Interior);
                StreetBreakableKit.AddBox(st, new Vector3(0.80f, 2.80f, -0.10f), new Vector3(1.60f, 2.10f, 0.25f), Interior);
                StreetBreakableKit.AddBox(st, new Vector3(-2.20f, 4.40f, 0.34f), new Vector3(1.10f, 0.80f, 0.05f), GlassDark);
                StreetBreakableKit.AddBox(st, new Vector3(2.30f, 4.30f, 0.34f), new Vector3(1.20f, 0.90f, 0.05f), Glass);
                StreetBreakableKit.AddBox(st, new Vector3(2.30f, 4.30f, 0.37f), new Vector3(0.03f, 0.90f, 0.03f), GlassCrack);
                StreetBreakableKit.AddBox(st, new Vector3(-2.80f, 5.80f, 0f), new Vector3(2.90f, 0.30f, 0.90f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(1.20f, 5.72f, 0f), new Vector3(2.20f, 0.20f, 0.80f), FacadeDark);
                StreetBreakableKit.AddCylinder(st, new Vector3(-0.10f, 1.10f, 0.10f), 0.035f, 0.035f, 1.40f, 4, Rebar, capTop: false);
                StreetBreakableKit.AddBox(st, new Vector3(-1.60f, 1.35f, 0.44f), new Vector3(1.30f, 0.28f, 0.08f), SignRed);
                StreetBreakableKit.AddBox(st, new Vector3(2.10f, 0.20f, 0.30f), new Vector3(1.20f, 0.40f, 0.50f), Rubble);
                break;

            case 2:
                StreetBreakableKit.AddBox(st, new Vector3(2.40f, 0.45f, 0f), new Vector3(3.70f, 0.90f, 0.72f), FacadeDark);
                StreetBreakableKit.AddBox(st, new Vector3(2.40f, 2.80f, 0f), new Vector3(3.70f, 3.60f, 0.64f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(4.05f, 1.10f, 0.20f), new Vector3(0.40f, 2.20f, 0.86f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(-1.70f, 2.30f, -0.20f), new Vector3(5.70f, 4.20f, 0.22f), Interior);
                StreetBreakableKit.AddBox(st, new Vector3(-1.70f, 1.90f, 0.02f), new Vector3(5.60f, 0.16f, 0.55f), FacadeLight);
                StreetBreakableKit.AddBox(st, new Vector3(-1.70f, 3.55f, 0.02f), new Vector3(5.60f, 0.14f, 0.50f), FacadeLight);
                StreetBreakableKit.AddBox(st, new Vector3(-0.10f, 1.10f, 0f), new Vector3(0.35f, 1.60f, 0.60f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(-0.45f, 3.10f, 0f), new Vector3(0.40f, 1.10f, 0.58f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(-4.05f, 1.20f, 0.20f), new Vector3(0.55f, 2.40f, 0.90f), FacadeDark);
                StreetBreakableKit.AddBox(st, new Vector3(-3.70f, 4.10f, 0f), new Vector3(0.90f, 1.20f, 0.55f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(3.20f, 3.40f, 0.34f), new Vector3(1.10f, 1.10f, 0.05f), GlassDark);
                StreetBreakableKit.AddBox(st, new Vector3(1.60f, 2.20f, 0.34f), new Vector3(0.90f, 0.90f, 0.05f), Glass);
                StreetBreakableKit.AddCylinder(st, new Vector3(-0.60f, 2.10f, 0.10f), 0.04f, 0.04f, 1.20f, 4, Rebar, capTop: false);
                StreetBreakableKit.AddCylinder(st, new Vector3(-2.90f, 1.60f, 0.05f), 0.035f, 0.035f, 1.00f, 4, Rebar, capTop: false);
                StreetBreakableKit.AddBox(st, new Vector3(-2.40f, 0.35f, 0.25f), new Vector3(2.60f, 0.70f, 0.70f), Rubble);
                StreetBreakableKit.AddBox(st, new Vector3(-0.60f, 0.20f, 0.30f), new Vector3(1.60f, 0.40f, 0.55f), RubbleDark);
                StreetBreakableKit.AddBox(st, new Vector3(1.40f, 0.15f, 0.30f), new Vector3(1.20f, 0.30f, 0.45f), Rubble);
                break;

            default:
                StreetBreakableKit.AddBox(st, new Vector3(1.90f, 0.85f, 0f), new Vector3(2.30f, 1.70f, 0.50f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(1.30f, 1.60f, 0f), new Vector3(0.50f, 0.45f, 0.42f), FacadeDark);
                StreetBreakableKit.AddBox(st, new Vector3(2.60f, 1.55f, 0f), new Vector3(0.60f, 0.35f, 0.40f), Facade);
                StreetBreakableKit.AddBox(st, new Vector3(-1.40f, 0.40f, 0.15f), new Vector3(3.20f, 0.80f, 0.90f), Rubble);
                StreetBreakableKit.AddBox(st, new Vector3(-3.20f, 0.28f, 0f), new Vector3(1.30f, 0.56f, 0.60f), RubbleDark);
                StreetBreakableKit.AddBox(st, new Vector3(0.30f, 0.20f, -0.30f), new Vector3(1.80f, 0.40f, 0.70f), Rubble);
                StreetBreakableKit.AddBox(st, new Vector3(-0.30f, 0.72f, 0.20f), new Vector3(1.10f, 0.24f, 0.45f), FacadeLight);
                StreetBreakableKit.AddBox(st, new Vector3(0.60f, 0.10f, 0.45f), new Vector3(0.90f, 0.20f, 0.35f), GlassDark);
                StreetBreakableKit.AddCylinder(st, new Vector3(-0.10f, 0.30f, 0.10f), 0.035f, 0.035f, 1.10f, 4, Rebar, capTop: false);
                StreetBreakableKit.AddCylinder(st, new Vector3(2.30f, 0.20f, -0.10f), 0.03f, 0.03f, 0.70f, 4, Rebar, capTop: false);
                StreetBreakableKit.AddBox(st, new Vector3(-2.30f, 0.55f, 0.05f), new Vector3(0.50f, 0.90f, 0.30f), SignRed);
                break;
        }
    }
}
