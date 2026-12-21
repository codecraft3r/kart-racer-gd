using Godot;

internal static class HighwayToken
{
    private const float R = 0.53f;
    private const float BorderInner = 0.43f;
    private const float CoinZ = 0.055f;
    private const float IconZ = 0.095f;
    private const int Segments = 12;

    private static readonly Color Ink = new(0.10f, 0.08f, 0.22f);
    private static readonly Color InkDeep = new(0.06f, 0.04f, 0.15f);
    private static readonly Color Cream = new(1.0f, 0.96f, 0.86f);
    private static readonly Color BorderCream = new(0.96f, 0.92f, 0.82f);

    private static readonly ArrayMesh[] _meshes = new ArrayMesh[3];

    /// <summary>
    /// Lazy shared mesh per pickup kind. No material; caller supplies an unshaded
    /// vertex-color double-sided material. Local origin centered, radius .53m.
    /// </summary>
    public static ArrayMesh For(EndlessRoadPickup.PickupKind kind)
    {
        int index = (int)kind;
        return _meshes[index] ??= Build(kind);
    }

    private static ArrayMesh Build(EndlessRoadPickup.PickupKind kind)
    {
        Color accent = kind switch
        {
            EndlessRoadPickup.PickupKind.Boost => new Color(0.25f, 0.92f, 1.0f),
            EndlessRoadPickup.PickupKind.Repair => new Color(0.35f, 1.0f, 0.62f),
            _ => new Color(1.0f, 0.84f, 0.20f)
        };

        using var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        AddCoin(st, accent);
        AddIcon(st, kind, accent);

        st.Index();
        return st.Commit();
    }

    private static void AddCoin(SurfaceTool st, Color accent)
    {
        // Front/back inner discs (indigo face) and two-tone bevel border rings.
        for (int i = 0; i < Segments; i++)
        {
            int j = (i + 1) % Segments;
            Vector2 a0 = Dir(i) * BorderInner;
            Vector2 a1 = Dir(j) * BorderInner;
            Vector2 b0 = Dir(i) * R;
            Vector2 b1 = Dir(j) * R;

            // Front inner disc faces -Z.
            AddTri(st, V(a0, -CoinZ - 0.003f), V(a1, -CoinZ - 0.003f), V(Vector2.Zero, -CoinZ - 0.003f), Ink, Ink, Ink);
            // Back inner disc faces +Z.
            AddTri(st, V(a1, CoinZ + 0.003f), V(a0, CoinZ + 0.003f), V(Vector2.Zero, CoinZ + 0.003f), Ink, Ink, Ink);

            Color outer = BorderColor(accent, i);
            Color outerNext = BorderColor(accent, j);
            Color inner = BorderCream;

            // Front border ring.
            AddQuad(st,
                V(a0, -CoinZ - 0.003f), V(a1, -CoinZ - 0.003f), V(b1, -CoinZ - 0.003f), V(b0, -CoinZ - 0.003f),
                inner, inner, outerNext, outer);
            // Back border ring.
            AddQuad(st,
                V(a1, CoinZ + 0.003f), V(a0, CoinZ + 0.003f), V(b0, CoinZ + 0.003f), V(b1, CoinZ + 0.003f),
                inner, inner, outer, outerNext);

            // Rim: two-tone bevel (accent-tinted front edge, dark back edge).
            Color rimFront = outer;
            Color rimBack = InkDeep;
            AddQuad(st,
                V(b0, -CoinZ), V(b1, -CoinZ), V(b1, CoinZ), V(b0, CoinZ),
                rimFront, outerNext, rimBack, rimBack);
        }
    }

    private static Color BorderColor(Color accent, int segment)
    {
        // Two bright rim glints on opposite sides; rest alternates accent/cream for a two-tone bevel.
        if (segment == 1 || segment == 7)
            return Cream;
        return (segment % 2 == 0) ? accent : accent.Lerp(BorderCream, 0.35f);
    }

    private static void AddIcon(SurfaceTool st, EndlessRoadPickup.PickupKind kind, Color accent)
    {
        Vector2[] points = kind switch
        {
            EndlessRoadPickup.PickupKind.Boost => BoltPoints(),
            EndlessRoadPickup.PickupKind.Repair => CrossPoints(),
            _ => StarPoints()
        };

        Color face = accent.Lerp(Cream, 0.45f);
        Color side = accent.Darkened(0.55f);
        Color back = accent.Lerp(Cream, 0.25f);

        AddExtruded(st, points, face, back, side);
    }

    private static Vector2[] StarPoints()
    {
        var points = new Vector2[10];
        for (int i = 0; i < 10; i++)
        {
            float angle = Mathf.Pi * 0.5f + i * Mathf.Pi / 5.0f;
            float radius = (i % 2 == 0) ? 0.33f : 0.145f;
            points[i] = new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius);
        }
        return points;
    }

    private static Vector2[] CrossPoints()
    {
        const float arm = 0.11f;
        const float len = 0.33f;
        return new[]
        {
            new Vector2(-arm, len), new Vector2(arm, len),
            new Vector2(arm, arm), new Vector2(len, arm),
            new Vector2(len, -arm), new Vector2(arm, -arm),
            new Vector2(arm, -len), new Vector2(-arm, -len),
            new Vector2(-arm, -arm), new Vector2(-len, -arm),
            new Vector2(-len, arm), new Vector2(-arm, arm)
        };
    }

    private static Vector2[] BoltPoints()
    {
        return new[]
        {
            new Vector2(-0.10f, 0.34f),
            new Vector2(0.22f, 0.04f),
            new Vector2(0.02f, 0.04f),
            new Vector2(0.10f, -0.34f),
            new Vector2(-0.22f, -0.04f),
            new Vector2(-0.02f, -0.04f)
        };
    }

    private static void AddExtruded(SurfaceTool st, Vector2[] points, Color face, Color back, Color side)
    {
        int n = points.Length;
        Vector3 frontCenter = V(Vector2.Zero, -IconZ);
        Vector3 backCenter = V(Vector2.Zero, IconZ);

        // Front/back faces as center fans (all shapes are star-shaped from origin).
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            Vector2 a = points[i];
            Vector2 b = points[j];
            AddTri(st, frontCenter, V(a, -IconZ), V(b, -IconZ), face, face, face);
            AddTri(st, backCenter, V(b, IconZ), V(a, IconZ), back, back, back);
        }

        // Side extrusion.
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            Vector2 a = points[i];
            Vector2 b = points[j];
            AddQuad(st,
                V(a, -IconZ), V(b, -IconZ), V(b, IconZ), V(a, IconZ),
                side, side, side.Darkened(0.2f), side.Darkened(0.2f));
        }
    }

    private static Vector2 Dir(int segment)
    {
        float angle = segment * Mathf.Tau / Segments;
        return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
    }

    private static Vector3 V(Vector2 xy, float z) => new(xy.X, xy.Y, z);

    private static void AddQuad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
        Color ca, Color cb, Color cc, Color cd)
    {
        st.SetColor(ca); st.AddVertex(a);
        st.SetColor(cb); st.AddVertex(b);
        st.SetColor(cc); st.AddVertex(c);
        st.SetColor(ca); st.AddVertex(a);
        st.SetColor(cc); st.AddVertex(c);
        st.SetColor(cd); st.AddVertex(d);
    }

    private static void AddTri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c,
        Color ca, Color cb, Color cc)
    {
        st.SetColor(ca); st.AddVertex(a);
        st.SetColor(cb); st.AddVertex(b);
        st.SetColor(cc); st.AddVertex(c);
    }
}
