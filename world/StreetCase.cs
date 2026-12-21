using Godot;

internal static class StreetCase
{
    private const float H = 0.50f;
    private const float W = 0.48f;
    private const float C = 0.15f;
    private const float FaceD = 0.486f;

    private static readonly Color Navy = new(0.07f, 0.09f, 0.20f);
    private static readonly Color NavyDark = new(0.04f, 0.05f, 0.14f);
    private static readonly Color NavyLite = new(0.10f, 0.12f, 0.26f);
    private static readonly Color Cyan = new(0.20f, 0.96f, 1.00f);
    private static readonly Color HotPink = new(1.00f, 0.20f, 0.62f);
    private static readonly Color Ivory = new(1.00f, 0.96f, 0.86f);

    private static readonly ArrayMesh[] _meshes = new ArrayMesh[3];

    /// <summary>
    /// Shared retro case mesh for WeaponPickup. 0 = nudge/bumper crate, 1 = rocket, 2 = assault.
    /// Color-only indexed surface; caller supplies HighwayBeacons.SignalMaterial and rotates around Y.
    /// </summary>
    internal static ArrayMesh For(int type)
    {
        int i = Mathf.Clamp(type, 0, 2);
        return _meshes[i] ??= Build(i);
    }

    private static ArrayMesh Build(int type)
    {
        Color accent = type == 1 ? HotPink : Cyan;
        using var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        AddBody(st);

        for (int face = 0; face < 4; face++)
        {
            AddBorder(st, face, accent);
            AddIcon(st, face, type, accent);
        }

        st.Index();
        return st.Commit();
    }

    private static void AddBody(SurfaceTool st)
    {
        // Octagonal prism (vertical corners clipped). 8 top + 8 bottom vertices.
        // Order around Y: +Z-right, +X+Z chamfer, +X-front, +X-Z chamfer, -Z-right, -X-Z, -X-front, -X+Z.
        Vector3[] t =
        {
            new( W - C,  H,  W),
            new( W,      H,  W - C),
            new( W,      H, -W + C),
            new( W - C,  H, -W),
            new(-W + C,  H, -W),
            new(-W,      H, -W + C),
            new(-W,      H,  W - C),
            new(-W + C,  H,  W),
        };
        Vector3[] b = new Vector3[8];
        for (int i = 0; i < 8; i++)
            b[i] = new Vector3(t[i].X, -H, t[i].Z);

        // Main side faces (navy) and chamfer faces (darker navy) alternating.
        // Edge (t[i]->t[j]): 0 +X+Z chamfer, 1 +X, 2 +X-Z chamfer, 3 -Z, 4 -X-Z, 5 -X, 6 -X+Z, 7 +Z.
        Color[] sideColors = { NavyDark, Navy, NavyDark, Navy, NavyDark, Navy, NavyDark, Navy };
        for (int i = 0; i < 8; i++)
        {
            int j = (i + 1) & 7;
            AddQuad(st, b[i], b[j], t[j], t[i], sideColors[i]);
        }

        // Top cap (octagon fan).
        for (int i = 1; i < 7; i++)
            AddTri(st, t[0], t[i], t[i + 1], NavyLite);

        // Bottom cap (octagon fan, wound outward = downward).
        for (int i = 1; i < 7; i++)
            AddTri(st, b[0], b[i + 1], b[i], NavyDark);
    }

    private static void AddBorder(SurfaceTool st, int face, Color accent)
    {
        // Luminous border frame inset from face edges, sitting slightly proud of body.
        const float ox = 0.27f;
        const float oy = 0.40f;
        const float ix = 0.21f;
        const float iy = 0.34f;
        const float d = FaceD;

        // Four strips forming a rectangular frame.
        // Bottom
        AddQuad(st, P(face, -ox, -oy, d), P(face, ox, -oy, d), P(face, ix, -iy, d), P(face, -ix, -iy, d), accent);
        // Top
        AddQuad(st, P(face, -ix, iy, d), P(face, ix, iy, d), P(face, ox, oy, d), P(face, -ox, oy, d), accent);
        // Left
        AddQuad(st, P(face, -ox, -oy, d), P(face, -ix, -iy, d), P(face, -ix, iy, d), P(face, -ox, oy, d), accent);
        // Right
        AddQuad(st, P(face, ix, -iy, d), P(face, ox, -oy, d), P(face, ox, oy, d), P(face, ix, iy, d), accent);

        // Ivory pips at the four frame corners.
        AddPip(st, face, -ix, -iy, d);
        AddPip(st, face, ix, -iy, d);
        AddPip(st, face, ix, iy, d);
        AddPip(st, face, -ix, iy, d);
    }

    private static void AddPip(SurfaceTool st, int face, float cx, float cy, float d)
    {
        // Small ivory diamond pip centered at an inner corner, slightly forward to avoid z-fight with border.
        const float s = 0.025f;
        float z = d + 0.004f;
        Color c = Ivory;
        AddQuad(st, P(face, cx - s, cy, z), P(face, cx, cy - s, z), P(face, cx + s, cy, z), P(face, cx, cy + s, z), c);
    }

    private static void AddIcon(SurfaceTool st, int face, int type, Color accent)
    {
        float d = FaceD + 0.004f;
        switch (type)
        {
            case 0:
                AddChevron(st, face, 0.14f, d, accent);
                AddChevron(st, face, -0.10f, d, accent);
                break;
            case 1:
                AddRocket(st, face, d, accent);
                break;
            default:
                AddSlugs(st, face, d, accent);
                break;
        }
    }

    private static void AddChevron(SurfaceTool st, int face, float cy, float d, Color color)
    {
        // Bold upward chevron (6-point polygon) = 4 tris.
        Vector3 p0 = P(face,  0.00f, cy + 0.12f, d);
        Vector3 p1 = P(face,  0.18f, cy - 0.06f, d);
        Vector3 p2 = P(face,  0.11f, cy - 0.10f, d);
        Vector3 p3 = P(face,  0.00f, cy + 0.02f, d);
        Vector3 p4 = P(face, -0.11f, cy - 0.10f, d);
        Vector3 p5 = P(face, -0.18f, cy - 0.06f, d);

        AddTri(st, p5, p0, p4, color);
        AddTri(st, p4, p0, p3, color);
        AddTri(st, p3, p0, p2, color);
        AddTri(st, p2, p0, p1, color);
    }

    private static void AddRocket(SurfaceTool st, int face, float d, Color accent)
    {
        // Nose
        AddTri(st, P(face, -0.09f, 0.10f, d), P(face, 0.09f, 0.10f, d), P(face, 0.00f, 0.28f, d), accent);
        // Body
        AddQuad(st, P(face, -0.09f, -0.10f, d), P(face, 0.09f, -0.10f, d), P(face, 0.09f, 0.10f, d), P(face, -0.09f, 0.10f, d), accent);
        // Fins
        AddTri(st, P(face, -0.09f, -0.02f, d), P(face, -0.09f, -0.14f, d), P(face, -0.20f, -0.18f, d), accent);
        AddTri(st, P(face, 0.09f, -0.14f, d), P(face, 0.09f, -0.02f, d), P(face, 0.20f, -0.18f, d), accent);
        // Nozzle
        AddQuad(st, P(face, -0.05f, -0.16f, d), P(face, 0.05f, -0.16f, d), P(face, 0.05f, -0.10f, d), P(face, -0.05f, -0.10f, d), Ivory);
        // Flame
        AddTri(st, P(face, -0.05f, -0.16f, d), P(face, 0.00f, -0.28f, d), P(face, 0.05f, -0.16f, d), Ivory);
        // Offset the porthole from the painted body.
        d += .008f;
        AddQuad(st, P(face, -0.035f, 0.03f, d), P(face, 0.00f, -0.01f, d), P(face, 0.035f, 0.03f, d), P(face, 0.00f, 0.07f, d), Ivory);
    }

    private static void AddSlugs(SurfaceTool st, int face, float d, Color accent)
    {
        // Three vertical slugs (ammo) side by side.
        AddSlug(st, face, -0.14f, d, accent);
        AddSlug(st, face, 0.00f, d, accent);
        AddSlug(st, face, 0.14f, d, accent);
    }

    private static void AddSlug(SurfaceTool st, int face, float cx, float d, Color accent)
    {
        const float w = 0.045f;
        const float bottom = -0.18f;
        const float shoulder = 0.08f;
        const float tip = 0.20f;
        // Body
        AddQuad(st, P(face, cx - w, bottom + .04f, d), P(face, cx + w, bottom + .04f, d), P(face, cx + w, shoulder, d), P(face, cx - w, shoulder, d), accent);
        // Tip
        AddTri(st, P(face, cx - w, shoulder, d), P(face, cx + w, shoulder, d), P(face, cx, tip, d), accent);
        // Ivory base band
        AddQuad(st, P(face, cx - w, bottom, d), P(face, cx + w, bottom, d), P(face, cx + w, bottom + 0.04f, d), P(face, cx - w, bottom + 0.04f, d), Ivory);
    }

    // Maps face-local (u=right, v=up, d=outward depth) to world position.
    // 0=+Z, 1=-Z, 2=+X, 3=-X. Mirrored mapping is fine (icons are symmetric).
    private static Vector3 P(int face, float u, float v, float d) => face switch
    {
        0 => new Vector3(u, v, d),
        1 => new Vector3(-u, v, -d),
        2 => new Vector3(d, v, -u),
        _ => new Vector3(-d, v, u),
    };

    private static void AddQuad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
    {
        st.SetColor(color); st.AddVertex(a);
        st.SetColor(color); st.AddVertex(b);
        st.SetColor(color); st.AddVertex(c);
        st.SetColor(color); st.AddVertex(a);
        st.SetColor(color); st.AddVertex(c);
        st.SetColor(color); st.AddVertex(d);
    }

    private static void AddTri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Color color)
    {
        st.SetColor(color); st.AddVertex(a);
        st.SetColor(color); st.AddVertex(b);
        st.SetColor(color); st.AddVertex(c);
    }
}
