using Godot;

/// <summary>
/// Compact danger signal shown above a rival before a highway ram: paired red chevrons and an ivory exclamation mark.
/// </summary>
internal static class RamSignal
{
    private static ArrayMesh _mesh;

    internal static ArrayMesh Signal => _mesh ??= Build();

    private static ArrayMesh Build()
    {
        // Entire sign: 1.64m wide x 0.38m tall, centered, front along +/-Z.
        // Opaque vertex colors; caller supplies unshaded double-sided material.
        Color red = new(0.96f, 0.14f, 0.10f);
        Color dark = new(0.10f, 0.05f, 0.06f);
        Color ivory = new(1.0f, 0.96f, 0.86f);

        using var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Paired tapered inward chevrons. Left points right, right mirrors it.
        AddChevron(st, 1.0f, red, dark);
        AddChevron(st, -1.0f, red, dark);

        // Dark diamond keeps the symbol legible against the sun.
        AddQuad(st, V(new(-.26f,0), 0), V(new(0,.225f),0), V(new(.26f,0),0), V(new(0,-.225f),0),
            dark);
        // Centered exclamation mark: bar + dot.
        AddQuadBothSides(st, new Vector2(-0.038f, -0.02f), new Vector2(0.038f, -0.02f),
            new Vector2(0.038f, 0.155f), new Vector2(-0.038f, 0.155f), 0.012f, ivory);
        AddQuadBothSides(st, new Vector2(-0.038f, -0.16f), new Vector2(0.038f, -0.16f),
            new Vector2(0.038f, -0.085f), new Vector2(-0.038f, -0.085f), 0.012f, ivory);

        st.Index();
        return st.Commit();
    }

    private static void AddChevron(SurfaceTool st, float side, Color fill, Color outline)
    {
        // 6-point chevron polygon: outer edge, inner tip, notch. Mirrored by side.
        Vector2 a = P(side, -0.80f, 0.17f);
        Vector2 b = P(side, -0.60f, 0.17f);
        Vector2 c = P(side, -0.38f, 0.00f);
        Vector2 d = P(side, -0.60f, -0.17f);
        Vector2 e = P(side, -0.80f, -0.17f);
        Vector2 f = P(side, -0.60f, 0.00f);

        Vector2 oa = P(side, -0.82f, 0.19f);
        Vector2 ob = P(side, -0.58f, 0.19f);
        Vector2 oc = P(side, -0.35f, 0.00f);
        Vector2 od = P(side, -0.58f, -0.19f);
        Vector2 oe = P(side, -0.82f, -0.19f);
        Vector2 of = P(side, -0.59f, 0.00f);

        // Outline behind fill on both sides (correct offset).
        AddChevronFaces(st, oa, ob, oc, od, oe, of, 0.006f, outline);
        AddChevronFaces(st, a, b, c, d, e, f, 0.012f, fill);
    }

    private static void AddChevronFaces(SurfaceTool st,
        Vector2 a, Vector2 b, Vector2 c, Vector2 d, Vector2 e, Vector2 f,
        float z, Color color)
    {
        // Front (+Z) and back (-Z) faces with mirrored winding.
        AddTri(st, V(f, z), V(a, z), V(b, z), color);
        AddTri(st, V(f, z), V(b, z), V(c, z), color);
        AddTri(st, V(f, z), V(c, z), V(d, z), color);
        AddTri(st, V(f, z), V(d, z), V(e, z), color);

        AddTri(st, V(f, -z), V(b, -z), V(a, -z), color);
        AddTri(st, V(f, -z), V(c, -z), V(b, -z), color);
        AddTri(st, V(f, -z), V(d, -z), V(c, -z), color);
        AddTri(st, V(f, -z), V(e, -z), V(d, -z), color);
    }

    private static void AddQuadBothSides(SurfaceTool st, Vector2 a, Vector2 b, Vector2 c, Vector2 d, float z, Color color)
    {
        AddQuad(st, V(a, z), V(b, z), V(c, z), V(d, z), color);
        AddQuad(st, V(d, -z), V(c, -z), V(b, -z), V(a, -z), color);
    }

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

    private static Vector2 P(float side, float x, float y) => new(x * side, y);

    private static Vector3 V(Vector2 xy, float z) => new(xy.X, xy.Y, z);
}
