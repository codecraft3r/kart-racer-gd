using Godot;
using System.Collections.Generic;

/// <summary>Small readable street props the city can place as real breakables.</summary>
public enum StreetBreakableKind
{
    Hydrant,
    CafeTable,
    CafeChair,
    NeonSign,
    ShopWindow,
    Awning,
    StreetLamp,
    Planter,
    WeaponCrate,
    Storefront,
    BuildingFacade
}

/// <summary>
/// Builds low-poly destructible street props from shared primitive meshes and
/// materials. One prop owns one static body, one or two shapes and a few cached
/// mesh instances; no per-placement mesh or material is created.
/// </summary>
public static class StreetBreakableKit
{
    private static readonly Dictionary<StreetBreakableKind, ArrayMesh> IntactMeshes = new();
    private static readonly Dictionary<StreetBreakableKind, ArrayMesh> RubbleMeshes = new();
    private static readonly Dictionary<(StreetBreakableKind Kind, bool Broken), Shape3D> Shapes = new();

    private static StandardMaterial3D _intactMaterial;
    private static StandardMaterial3D _damagedMaterial;

    /// <summary>Drops cached meshes, shapes and materials when the owning scene exits.</summary>
    public static void ReleaseCaches()
    {
        foreach (ArrayMesh mesh in IntactMeshes.Values)
            mesh?.Dispose();
        foreach (ArrayMesh mesh in RubbleMeshes.Values)
            mesh?.Dispose();
        foreach (Shape3D shape in Shapes.Values)
            shape?.Dispose();
        IntactMeshes.Clear();
        RubbleMeshes.Clear();
        Shapes.Clear();
        _intactMaterial?.Dispose();
        _damagedMaterial?.Dispose();
        _intactMaterial = null;
        _damagedMaterial = null;
        StorefrontDestructionKit.ReleaseCaches();
    }

    private static readonly Color Wood = new(0.52f, 0.33f, 0.16f);
    private static readonly Color WoodDark = new(0.33f, 0.19f, 0.09f);
    private static readonly Color Iron = new(0.26f, 0.28f, 0.31f);
    private static readonly Color IronDark = new(0.14f, 0.15f, 0.18f);
    private static readonly Color HydrantRed = new(0.72f, 0.10f, 0.12f);
    private static readonly Color Brass = new(0.85f, 0.65f, 0.22f);
    private static readonly Color GlassBlue = new(0.46f, 0.80f, 0.94f);
    private static readonly Color NeonPink = new(1.00f, 0.20f, 0.62f);
    private static readonly Color NeonCyan = new(0.20f, 0.96f, 1.00f);
    private static readonly Color AwningRed = new(0.68f, 0.12f, 0.18f);
    private static readonly Color AwningTrim = new(0.95f, 0.78f, 0.20f);
    private static readonly Color Concrete = new(0.55f, 0.53f, 0.50f);
    private static readonly Color Soil = new(0.20f, 0.14f, 0.08f);
    private static readonly Color Leaf = new(0.16f, 0.45f, 0.20f);
    private static readonly Color CrateNavy = new(0.10f, 0.12f, 0.24f);
    private static readonly Color Ivory = new(1.00f, 0.96f, 0.86f);

    /// <summary>
    /// Builds one prop with its visuals, shapes and profile. The caller adds it to a
    /// parent; when a world is supplied the prop registers (or retries from _Ready).
    /// </summary>
    public static DestructibleProp Build(
        StreetBreakableKind kind,
        Vector3 position,
        Vector3 rotationDegrees = default,
        DestructibleProfile profile = null,
        DestructibleWorld world = null)
    {
        DestructibleProfile resolved = profile ?? ProfileFor(kind);
        var prop = new DestructibleProp
        {
            Name = kind.ToString(),
            Position = position,
            RotationDegrees = rotationDegrees
        };
        prop.Configure(resolved);

        var body = new StaticBody3D
        {
            Name = "Body",
            CollisionLayer = 1,
            CollisionMask = 0
        };
        prop.AddChild(body);

        if (StorefrontDestructionKit.Handles(kind))
        {
            StorefrontDestructionKit.BuildColliders(body, prop, kind, resolved);
            StorefrontDestructionKit.BuildVisuals(prop, kind, resolved);
            world?.Register(prop);
            return prop;
        }

        AddCollider(body, kind, resolved, prop);

        var intact = new MeshInstance3D
        {
            Name = "IntactVisual",
            Mesh = IntactMesh(kind),
            MaterialOverride = IntactMaterial(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        prop.AddStageVisual(0, intact);

        if (resolved.StageCount > 1)
        {
            var damaged = new MeshInstance3D
            {
                Name = "DamagedVisual",
                Mesh = IntactMesh(kind),
                MaterialOverride = DamagedMaterial(),
                Scale = Vector3.One * 0.96f,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            prop.AddStageVisual(1, damaged);
        }

        var rubble = new MeshInstance3D
        {
            Name = "RubbleVisual",
            Mesh = RubbleMesh(kind),
            MaterialOverride = DamagedMaterial(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        prop.AddStageVisual(resolved.StageCount, rubble);

        world?.Register(prop);
        return prop;
    }

    public static DestructibleProfile ProfileFor(StreetBreakableKind kind) => kind switch
    {
        StreetBreakableKind.Hydrant => DestructibleProfile.Hydrant,
        StreetBreakableKind.CafeTable => DestructibleProfile.CafeTable,
        StreetBreakableKind.CafeChair => DestructibleProfile.CafeChair,
        StreetBreakableKind.NeonSign => DestructibleProfile.NeonSign,
        StreetBreakableKind.ShopWindow => DestructibleProfile.ShopWindow,
        StreetBreakableKind.Awning => DestructibleProfile.Awning,
        StreetBreakableKind.StreetLamp => DestructibleProfile.StreetLamp,
        StreetBreakableKind.Planter => DestructibleProfile.Planter,
        StreetBreakableKind.Storefront => DestructibleProfile.Storefront,
        StreetBreakableKind.BuildingFacade => DestructibleProfile.BuildingFacade,
        _ => DestructibleProfile.PickupCase
    };

    private static void AddCollider(StaticBody3D body, StreetBreakableKind kind,
        DestructibleProfile profile, DestructibleProp prop)
    {
        var main = new CollisionShape3D
        {
            Name = "MainShape",
            Shape = ShapeFor(kind, false),
            Position = ShapeOffset(kind, false)
        };
        body.AddChild(main);

        if (profile.StageCount > 1)
        {
            prop.AddCollider(main, 0, 0);
            var broken = new CollisionShape3D
            {
                Name = "BrokenShape",
                Shape = ShapeFor(kind, true),
                Position = ShapeOffset(kind, true)
            };
            body.AddChild(broken);
            prop.AddCollider(broken, 1, int.MaxValue, keepWhenBroken: true);
        }
        else
        {
            prop.AddCollider(main);
        }
    }

    private static Shape3D ShapeFor(StreetBreakableKind kind, bool broken)
    {
        var key = (kind, broken);
        if (Shapes.TryGetValue(key, out Shape3D cached))
            return cached;

        Shape3D shape = kind switch
        {
            StreetBreakableKind.Hydrant => new CylinderShape3D { Radius = 0.28f, Height = 0.85f },
            StreetBreakableKind.CafeTable => new CylinderShape3D { Radius = 0.58f, Height = 0.78f },
            StreetBreakableKind.CafeChair => new BoxShape3D { Size = new Vector3(0.5f, 0.95f, 0.5f) },
            StreetBreakableKind.NeonSign => new BoxShape3D { Size = new Vector3(1.0f, 1.9f, 0.2f) },
            StreetBreakableKind.ShopWindow => new BoxShape3D { Size = new Vector3(1.9f, 1.5f, 0.15f) },
            StreetBreakableKind.Awning => new BoxShape3D
            {
                Size = broken ? new Vector3(1.4f, 0.12f, 0.6f) : new Vector3(2.2f, 0.3f, 1.2f)
            },
            StreetBreakableKind.StreetLamp => broken
                ? new CylinderShape3D { Radius = 0.14f, Height = 0.5f }
                : new CylinderShape3D { Radius = 0.14f, Height = 3.6f },
            StreetBreakableKind.Planter => new BoxShape3D { Size = new Vector3(1.0f, 0.55f, 0.65f) },
            _ => new BoxShape3D { Size = new Vector3(0.72f, 0.56f, 0.56f) }
        };

        Shapes[key] = shape;
        return shape;
    }

    private static Vector3 ShapeOffset(StreetBreakableKind kind, bool broken) => kind switch
    {
        StreetBreakableKind.Hydrant => new Vector3(0f, 0.425f, 0f),
        StreetBreakableKind.CafeTable => new Vector3(0f, 0.39f, 0f),
        StreetBreakableKind.CafeChair => new Vector3(0f, 0.475f, 0f),
        StreetBreakableKind.NeonSign => new Vector3(0f, 0.95f, 0f),
        StreetBreakableKind.ShopWindow => new Vector3(0f, 0.85f, 0f),
        StreetBreakableKind.Awning => new Vector3(0f, broken ? 2.10f : 2.15f, 0f),
        StreetBreakableKind.StreetLamp => broken ? new Vector3(0f, 0.25f, 0f) : new Vector3(0f, 1.8f, 0f),
        StreetBreakableKind.Planter => new Vector3(0f, 0.275f, 0f),
        _ => new Vector3(0f, 0.28f, 0f)
    };

    private static ArrayMesh IntactMesh(StreetBreakableKind kind)
    {
        if (!IntactMeshes.TryGetValue(kind, out ArrayMesh mesh))
        {
            mesh = BuildIntact(kind);
            IntactMeshes[kind] = mesh;
        }
        return mesh;
    }

    private static ArrayMesh RubbleMesh(StreetBreakableKind kind)
    {
        if (!RubbleMeshes.TryGetValue(kind, out ArrayMesh mesh))
        {
            mesh = BuildRubble(kind);
            RubbleMeshes[kind] = mesh;
        }
        return mesh;
    }

    private static ArrayMesh BuildIntact(StreetBreakableKind kind)
    {
        using var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        switch (kind)
        {
            case StreetBreakableKind.Hydrant:
                AddCylinder(st, Vector3.Zero, 0.16f, 0.20f, 0.12f, 8, IronDark, capTop: false);
                AddCylinder(st, new Vector3(0f, 0.12f, 0f), 0.18f, 0.18f, 0.50f, 8, HydrantRed);
                AddCylinder(st, new Vector3(0f, 0.62f, 0f), 0.18f, 0.09f, 0.16f, 8, HydrantRed);
                AddCylinder(st, new Vector3(0f, 0.78f, 0f), 0.05f, 0.05f, 0.05f, 6, Brass);
                AddBox(st, new Vector3(0.20f, 0.45f, 0f), new Vector3(0.14f, 0.12f, 0.12f), Brass);
                AddBox(st, new Vector3(-0.20f, 0.45f, 0f), new Vector3(0.14f, 0.12f, 0.12f), Brass);
                break;

            case StreetBreakableKind.CafeTable:
                AddCylinder(st, new Vector3(0f, 0.70f, 0f), 0.55f, 0.55f, 0.06f, 12, Wood, capTop: true, capBottom: true);
                AddCylinder(st, new Vector3(0f, 0.06f, 0f), 0.05f, 0.05f, 0.64f, 6, IronDark);
                AddCylinder(st, Vector3.Zero, 0.25f, 0.22f, 0.06f, 8, Iron, capTop: true);
                break;

            case StreetBreakableKind.CafeChair:
                AddBox(st, new Vector3(0f, 0.45f, 0f), new Vector3(0.46f, 0.06f, 0.46f), Wood);
                AddBox(st, new Vector3(0f, 0.70f, -0.20f), new Vector3(0.46f, 0.48f, 0.05f), WoodDark);
                AddBox(st, new Vector3(-0.19f, 0.22f, 0f), new Vector3(0.05f, 0.44f, 0.42f), IronDark);
                AddBox(st, new Vector3(0.19f, 0.22f, 0f), new Vector3(0.05f, 0.44f, 0.42f), IronDark);
                break;

            case StreetBreakableKind.NeonSign:
                AddCylinder(st, Vector3.Zero, 0.06f, 0.06f, 1.10f, 6, IronDark, capTop: false);
                AddBox(st, new Vector3(0f, 1.45f, 0f), new Vector3(0.90f, 0.60f, 0.12f), IronDark);
                AddBox(st, new Vector3(0f, 1.45f, 0.07f), new Vector3(0.72f, 0.42f, 0.03f), NeonPink);
                AddBox(st, new Vector3(0f, 1.45f, -0.07f), new Vector3(0.72f, 0.42f, 0.03f), NeonCyan);
                break;

            case StreetBreakableKind.ShopWindow:
                AddBox(st, new Vector3(0f, 0.85f, 0f), new Vector3(1.80f, 1.30f, 0.06f), GlassBlue);
                AddBox(st, new Vector3(0f, 0.18f, 0.05f), new Vector3(1.92f, 0.10f, 0.10f), IronDark);
                AddBox(st, new Vector3(0f, 1.52f, 0.05f), new Vector3(1.92f, 0.10f, 0.10f), IronDark);
                AddBox(st, new Vector3(-0.92f, 0.85f, 0.05f), new Vector3(0.08f, 1.44f, 0.10f), IronDark);
                AddBox(st, new Vector3(0.92f, 0.85f, 0.05f), new Vector3(0.08f, 1.44f, 0.10f), IronDark);
                AddBox(st, new Vector3(0f, 0.85f, 0.05f), new Vector3(0.05f, 1.30f, 0.08f), IronDark);
                break;

            case StreetBreakableKind.Awning:
                AddBox(st, new Vector3(0f, 2.20f, 0f), new Vector3(2.20f, 0.10f, 1.20f), AwningRed);
                AddBox(st, new Vector3(0f, 2.12f, -0.55f), new Vector3(2.20f, 0.08f, 0.08f), AwningTrim);
                AddBox(st, new Vector3(-1.00f, 1.10f, 0f), new Vector3(0.06f, 2.20f, 0.06f), AwningTrim);
                AddBox(st, new Vector3(1.00f, 1.10f, 0f), new Vector3(0.06f, 2.20f, 0.06f), AwningTrim);
                break;

            case StreetBreakableKind.StreetLamp:
                AddCylinder(st, Vector3.Zero, 0.12f, 0.08f, 3.40f, 8, Iron, capTop: false);
                AddBox(st, new Vector3(0.32f, 3.35f, 0f), new Vector3(0.55f, 0.12f, 0.18f), IronDark);
                AddBox(st, new Vector3(0.52f, 3.28f, 0f), new Vector3(0.16f, 0.08f, 0.14f), new Color(1f, 0.82f, 0.35f));
                break;

            case StreetBreakableKind.Planter:
                AddBox(st, new Vector3(0f, 0.25f, 0f), new Vector3(1.00f, 0.50f, 0.60f), Concrete);
                AddBox(st, new Vector3(0f, 0.52f, 0f), new Vector3(0.90f, 0.05f, 0.50f), Soil);
                AddBox(st, new Vector3(-0.20f, 0.65f, 0f), new Vector3(0.25f, 0.25f, 0.20f), Leaf);
                AddBox(st, new Vector3(0.18f, 0.62f, 0.06f), new Vector3(0.20f, 0.20f, 0.18f), Leaf);
                break;

            default:
                AddBox(st, new Vector3(0f, 0.28f, 0f), new Vector3(0.70f, 0.52f, 0.52f), CrateNavy);
                AddBox(st, new Vector3(0f, 0.28f, 0.27f), new Vector3(0.50f, 0.30f, 0.02f), NeonCyan);
                AddBox(st, new Vector3(0f, 0.28f, -0.27f), new Vector3(0.50f, 0.30f, 0.02f), NeonCyan);
                AddBox(st, new Vector3(0f, 0.56f, 0f), new Vector3(0.72f, 0.06f, 0.54f), Ivory);
                break;
        }

        st.Index();
        return st.Commit();
    }

    private static ArrayMesh BuildRubble(StreetBreakableKind kind)
    {
        using var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float radius = ProfileFor(kind).SizeRadius;
        Color color = kind switch
        {
            StreetBreakableKind.ShopWindow => new Color(0.38f, 0.62f, 0.72f),
            StreetBreakableKind.NeonSign => new Color(0.28f, 0.36f, 0.40f),
            StreetBreakableKind.CafeChair or StreetBreakableKind.CafeTable => WoodDark,
            StreetBreakableKind.Planter => new Color(0.42f, 0.40f, 0.38f),
            _ => new Color(0.30f, 0.30f, 0.32f)
        };

        AddBox(st, new Vector3(-radius * 0.35f, 0.06f, 0f),
            new Vector3(radius * 0.45f, 0.12f, radius * 0.40f), color);
        AddBox(st, new Vector3(radius * 0.25f, 0.04f, radius * 0.10f),
            new Vector3(radius * 0.35f, 0.08f, radius * 0.30f), color);
        AddBox(st, new Vector3(0f, 0.03f, -radius * 0.25f),
            new Vector3(radius * 0.30f, 0.06f, radius * 0.25f), color);

        st.Index();
        return st.Commit();
    }

    internal static void AddBox(SurfaceTool st, Vector3 center, Vector3 size, Color color)
    {
        Vector3 half = size * 0.5f;
        Vector3 min = center - half;
        Vector3 max = center + half;
        Vector3 p000 = new(min.X, min.Y, min.Z);
        Vector3 p100 = new(max.X, min.Y, min.Z);
        Vector3 p110 = new(max.X, max.Y, min.Z);
        Vector3 p010 = new(min.X, max.Y, min.Z);
        Vector3 p001 = new(min.X, min.Y, max.Z);
        Vector3 p101 = new(max.X, min.Y, max.Z);
        Vector3 p111 = new(max.X, max.Y, max.Z);
        Vector3 p011 = new(min.X, max.Y, max.Z);

        AddQuad(st, p100, p101, p111, p110, Vector3.Right, color);
        AddQuad(st, p001, p000, p010, p011, Vector3.Left, color);
        AddQuad(st, p010, p110, p111, p011, Vector3.Up, color);
        AddQuad(st, p001, p101, p100, p000, Vector3.Down, color);
        AddQuad(st, p101, p001, p011, p111, Vector3.Back, color);
        AddQuad(st, p000, p100, p110, p010, Vector3.Forward, color);
    }

    internal static void AddCylinder(SurfaceTool st, Vector3 baseCenter, float radiusBottom,
        float radiusTop, float height, int sides, Color color, bool capTop = true, bool capBottom = false)
    {
        for (int i = 0; i < sides; i++)
        {
            float a0 = Mathf.Tau * i / sides;
            float a1 = Mathf.Tau * (i + 1) / sides;
            Vector3 b0 = baseCenter + new Vector3(Mathf.Cos(a0) * radiusBottom, 0f, Mathf.Sin(a0) * radiusBottom);
            Vector3 b1 = baseCenter + new Vector3(Mathf.Cos(a1) * radiusBottom, 0f, Mathf.Sin(a1) * radiusBottom);
            Vector3 t0 = baseCenter + new Vector3(Mathf.Cos(a0) * radiusTop, height, Mathf.Sin(a0) * radiusTop);
            Vector3 t1 = baseCenter + new Vector3(Mathf.Cos(a1) * radiusTop, height, Mathf.Sin(a1) * radiusTop);
            float mid = (a0 + a1) * 0.5f;
            Vector3 normal = new(Mathf.Cos(mid), 0f, Mathf.Sin(mid));
            AddQuad(st, b0, b1, t1, t0, normal, color);

            if (capTop && radiusTop > 0.001f)
                AddTri(st, baseCenter + Vector3.Up * height, t0, t1, Vector3.Up, color);
            if (capBottom && radiusBottom > 0.001f)
                AddTri(st, baseCenter, b0, b1, Vector3.Down, color);
        }
    }

    private static void AddQuad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
        Vector3 normal, Color color)
    {
        AddVertex(st, a, normal, color);
        AddVertex(st, b, normal, color);
        AddVertex(st, c, normal, color);
        AddVertex(st, a, normal, color);
        AddVertex(st, c, normal, color);
        AddVertex(st, d, normal, color);
    }

    private static void AddTri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c,
        Vector3 normal, Color color)
    {
        AddVertex(st, a, normal, color);
        AddVertex(st, b, normal, color);
        AddVertex(st, c, normal, color);
    }

    private static void AddVertex(SurfaceTool st, Vector3 point, Vector3 normal, Color color)
    {
        st.SetNormal(normal);
        st.SetColor(color);
        st.AddVertex(point);
    }

    private static StandardMaterial3D IntactMaterial() => _intactMaterial ??= new StandardMaterial3D
    {
        VertexColorUseAsAlbedo = true,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Roughness = 0.7f,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled
    };

    private static StandardMaterial3D DamagedMaterial() => _damagedMaterial ??= new StandardMaterial3D
    {
        VertexColorUseAsAlbedo = true,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Roughness = 0.9f,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        AlbedoColor = new Color(0.55f, 0.55f, 0.55f)
    };
}
