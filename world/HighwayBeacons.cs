using Godot;

/// <summary>
/// Sparse roadside wayfinding for the endless highway. Each chunk adds one draw:
/// a swept twin-fin mast with two angled notches, plus a paired gantry on odd
/// parity. The ArrayMesh and unshaded vertex-colour material are cached per road
/// size, and all geometry is authored around the chunk-local origin, outside the
/// road clear space. No lights, shadows, animation or scripts.
/// </summary>
internal static class HighwayBeacons
{
    // Roadside furniture sits on the embankment, which can read below the road deck.
    private const float Ground = -1.0f;

    private static readonly Color Ink = new(0.10f, 0.05f, 0.19f);
    private static readonly Color InkWarm = new(0.45f, 0.13f, 0.35f);
    private static readonly Color Sunset = new(1.0f, 0.52f, 0.20f);
    private static readonly Color Cream = new(1.0f, 0.90f, 0.66f);
    private static readonly Color Cyan = new(0.30f, 0.97f, 1.0f);
    private static readonly Color Magenta = new(1.0f, 0.30f, 0.72f);

    private static readonly ArrayMesh[] _meshes = new ArrayMesh[2];
    private static float _meshRoadWidth = float.NaN;
    private static float _meshLength = float.NaN;
    private static StandardMaterial3D _material;

    /// <summary>
    /// Returns a single-surface beacon rooted at the chunk origin. The caller only
    /// adds it as a child; parity alternates the side, accent colour and gantry.
    /// </summary>
    internal static MeshInstance3D Create(int parity, float roadWidth, float length)
    {
        int phase = Mathf.PosMod(parity, 2);
        if (!Mathf.IsEqualApprox(_meshRoadWidth, roadWidth) || !Mathf.IsEqualApprox(_meshLength, length))
        {
            _meshes[0] = null;
            _meshes[1] = null;
            _meshRoadWidth = roadWidth;
            _meshLength = length;
        }

        ArrayMesh mesh = _meshes[phase] ??= Build(phase, roadWidth, length);
        return new MeshInstance3D
        {
            Name = phase == 0 ? "HighwayBeaconCyan" : "HighwayBeaconMagenta",
            Mesh = mesh,
            Layers = 2,
            MaterialOverride = SignalMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
    }

    internal static StandardMaterial3D SignalMaterial => _material ??= new StandardMaterial3D
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        VertexColorUseAsAlbedo = true,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        AlbedoColor = Colors.White
    };

    private static ArrayMesh Build(int phase, float roadWidth, float length)
    {
        float halfRoad = roadWidth * 0.5f;
        float side = phase == 0 ? -1.0f : 1.0f;
        Color accent = phase == 0 ? Cyan : Magenta;

        using var builder = new SurfaceTool();
        builder.Begin(Mesh.PrimitiveType.Triangles);

        float mastZ = Mathf.Min(14.0f, length * 0.22f);
        AddMast(builder, new Vector3(side * (halfRoad + 2.90f), Ground, mastZ), side, accent);

        if (phase == 1)
            AddGantry(builder, halfRoad, length * 0.62f, accent);

        return builder.Commit();
    }

    private static void AddMast(SurfaceTool st, Vector3 root, float side, Color accent)
    {
        // Yaw the blade toward the road so it keeps a readable face in the chase view.
        var basis = new Basis(Vector3.Up, side * 0.30f);
        AddFin(st, root, basis, side, 5.55f, 0.55f, 0.55f, 0.58f, 0.16f, 0.58f, accent);
        AddFin(st, root + new Vector3(side * 0.62f, 0.0f, 0.72f), basis, side,
            4.55f, 0.95f, 0.30f, 0.42f, 0.13f, 0.48f, accent);
    }

    private static void AddFin(SurfaceTool st, Vector3 root, Basis basis, float side,
        float height, float lean, float sweep, float baseWidth, float topWidth,
        float notchT, Color accent)
    {
        Vector3 P(Vector3 local) => root + basis * local;

        Vector3 b0 = P(new Vector3(-side * baseWidth * 0.5f, 0.0f, 0.0f));
        Vector3 b1 = P(new Vector3(side * baseWidth * 0.5f, 0.0f, 0.0f));
        Vector3 t0 = P(new Vector3(-side * topWidth * 0.5f + side * lean, height, -sweep));
        Vector3 t1 = P(new Vector3(side * topWidth * 0.5f + side * lean, height, -sweep));
        Vector3 m0 = b0.Lerp(t0, 0.58f);
        Vector3 m1 = b1.Lerp(t1, 0.58f);

        AddQuad(st, b0, b1, m1, m0, Ink, Ink, InkWarm, InkWarm);
        AddQuad(st, m0, m1, t1, t0, InkWarm, InkWarm, Sunset, Sunset);

        Vector3 u0 = t0 + Vector3.Up * 0.09f;
        Vector3 u1 = t1 + Vector3.Up * 0.09f;
        AddQuad(st, t0, t1, u1, u0, Sunset, Sunset, Cream, Cream);

        // Angled notch, lifted slightly toward the viewer so it reads as an inlay.
        Vector3 center = ((b0 + b1) * 0.5f).Lerp((t0 + t1) * 0.5f, notchT);
        Vector3 dir = (basis * new Vector3(side * 0.82f, 0.57f, 0.0f)).Normalized();
        Vector3 perp = (basis * new Vector3(-0.57f, side * 0.82f, 0.0f)).Normalized() * 0.13f;
        Vector3 lift = basis * new Vector3(0.0f, 0.0f, -0.025f);
        Vector3 a = center - dir * 0.34f + lift;
        Vector3 b = center + dir * 0.34f + lift;
        AddQuad(st, a, b, b + perp, a + perp,
            accent.Lightened(0.25f), accent, accent, accent.Lightened(0.25f));
    }

    private static void AddGantry(SurfaceTool st, float halfRoad, float z, Color accent)
    {
        const float postTop = 6.15f;
        const float peak = 6.70f;
        float postX = halfRoad + 2.60f;

        for (int s = -1; s <= 1; s += 2)
        {
            float x = s * postX;
            float topX = x + s * 0.30f;
            AddQuad(st, new Vector3(x - 0.14f, Ground, z), new Vector3(x + 0.14f, Ground, z),
                new Vector3(topX + 0.09f, postTop, z), new Vector3(topX - 0.09f, postTop, z),
                Ink, Ink, Cream, Cream);

            AddRibbonXY(st, new Vector3(x + s * 0.04f, 4.30f, z + 0.02f),
                new Vector3(s * (halfRoad + 0.55f), postTop, z + 0.02f),
                0.10f, InkWarm, Sunset);

            AddRibbonXY(st, new Vector3(topX, postTop - 0.06f, z),
                new Vector3(0.0f, peak - 0.06f, z), 0.22f, Ink, InkWarm);
            AddRibbonXY(st, new Vector3(topX, postTop - 0.19f, z + 0.01f),
                new Vector3(0.0f, peak - 0.19f, z + 0.01f), 0.055f, accent, accent);
        }

        AddSignBoard(st, z, accent);
    }

    /// <summary>
    /// Overhead expressway sign board: a wide, high-contrast panel hung from the
    /// gantry span with a forward chevron. The graphic reads at speed without text
    /// or HUD duplication; it stays on the same mesh/material as the rest of the
    /// beacon and remains above the road clear space.
    /// </summary>
    private static void AddSignBoard(SurfaceTool st, float z, Color accent)
    {
        const float top = 6.18f;
        const float bottom = 4.92f;
        const float halfW = 1.72f;
        const float faceZ = -0.04f; // toward the approaching player (-Z).
        float panelZ = z + faceZ;

        // Dark field with a warm top edge so the board silhouette pops against sky.
        AddQuad(st,
            new Vector3(-halfW, bottom, panelZ), new Vector3(halfW, bottom, panelZ),
            new Vector3(halfW, top, panelZ), new Vector3(-halfW, top, panelZ),
            Ink, Ink, InkWarm, InkWarm);

        // Accent frame: top/bottom rails and side caps for legibility at distance.
        const float rail = 0.11f;
        AddQuad(st,
            new Vector3(-halfW, top - rail, panelZ - 0.01f), new Vector3(halfW, top - rail, panelZ - 0.01f),
            new Vector3(halfW, top, panelZ - 0.01f), new Vector3(-halfW, top, panelZ - 0.01f),
            accent, accent, accent.Lightened(0.18f), accent.Lightened(0.18f));
        AddQuad(st,
            new Vector3(-halfW, bottom, panelZ - 0.01f), new Vector3(halfW, bottom, panelZ - 0.01f),
            new Vector3(halfW, bottom + rail, panelZ - 0.01f), new Vector3(-halfW, bottom + rail, panelZ - 0.01f),
            accent.Lightened(0.18f), accent.Lightened(0.18f), accent, accent);

        float sideX = halfW - 0.12f;
        float innerBottom = bottom + rail;
        float innerTop = top - rail;
        AddQuad(st,
            new Vector3(-halfW, innerBottom, panelZ - 0.01f), new Vector3(-sideX, innerBottom, panelZ - 0.01f),
            new Vector3(-sideX, innerTop, panelZ - 0.01f), new Vector3(-halfW, innerTop, panelZ - 0.01f),
            accent, accent, accent, accent);
        AddQuad(st,
            new Vector3(sideX, innerBottom, panelZ - 0.01f), new Vector3(halfW, innerBottom, panelZ - 0.01f),
            new Vector3(halfW, innerTop, panelZ - 0.01f), new Vector3(sideX, innerTop, panelZ - 0.01f),
            accent, accent, accent, accent);

        // Forward chevron: two thick strokes forming a down-pointing V, a universal
        // "through lane / gate" cue that remains readable as a silhouette at speed.
        Color chevron = Cream;
        Color chevronHot = accent.Lightened(0.35f);
        AddChevronStroke(st, new Vector3(0.0f, 5.08f, panelZ - 0.02f),
            new Vector3(-0.78f, 5.86f, panelZ - 0.02f), 0.13f, chevron, chevronHot);
        AddChevronStroke(st, new Vector3(0.0f, 5.08f, panelZ - 0.02f),
            new Vector3(0.78f, 5.86f, panelZ - 0.02f), 0.13f, chevron, chevronHot);

    }

    private static void AddChevronStroke(SurfaceTool st, Vector3 tip, Vector3 tail, float halfWidth,
        Color tipColor, Color tailColor)
    {
        Vector3 dir = tail - tip;
        if (dir.LengthSquared() < 0.0001f)
            return;
        dir = dir.Normalized();
        Vector3 perp = new Vector3(-dir.Y, dir.X, 0.0f) * halfWidth;
        // Taper slightly toward the tip so the V reads crisp, not blocky.
        Vector3 tipPerp = perp * 0.55f;
        AddQuad(st,
            tip - tipPerp, tip + tipPerp,
            tail + perp, tail - perp,
            tipColor, tipColor, tailColor, tailColor);
    }

    private static void AddRibbonXY(SurfaceTool st, Vector3 a, Vector3 b, float width,
        Color start, Color end)
    {
        Vector3 direction = b - a;
        if (direction.LengthSquared() < 0.0001f)
            return;
        direction = direction.Normalized();
        Vector3 offset = new Vector3(-direction.Y, direction.X, 0.0f) * (width * 0.5f);
        AddQuad(st, a - offset, a + offset, b + offset, b - offset, start, start, end, end);
    }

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

    private static void AddTriangle(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c,
        Color ca, Color cb, Color cc)
    {
        st.SetColor(ca); st.AddVertex(a);
        st.SetColor(cb); st.AddVertex(b);
        st.SetColor(cc); st.AddVertex(c);
    }
}
