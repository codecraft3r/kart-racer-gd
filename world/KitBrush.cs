using Godot;

/// <summary>
/// Vertex-colour mesh brush shared by PAIN TAXI's procedural city kit.
/// Writes unshaded, double-sided geometry that the facade_finish shader grades,
/// with a gentle bottom-to-top falloff baked into the vertex colours for fake
/// ambient occlusion. Wall helpers address a face by side and run a horizontal
/// coordinate "u" (X on the front/back faces, Z on the left/right faces).
/// </summary>
internal sealed class KitBrush
{
    internal enum Side { Front, Back, Left, Right }

    private readonly SurfaceTool _st = new();
    private readonly float _hw;
    private readonly float _hd;
    private readonly float _top;

    internal KitBrush(float halfWidth, float halfDepth, float gradeTop)
    {
        _hw = halfWidth;
        _hd = halfDepth;
        _top = Mathf.Max(2f, gradeTop);
        _st.Begin(Mesh.PrimitiveType.Triangles);
    }

    internal Vector3 Point(Side side, float u, float y, float offset = 0f) => side switch
    {
        Side.Front => new Vector3(u, y, -_hd - offset),
        Side.Back => new Vector3(u, y, _hd + offset),
        Side.Left => new Vector3(-_hw - offset, y, u),
        _ => new Vector3(_hw + offset, y, u),
    };

    private Color Graded(Color c, Vector3 p)
    {
        float k = 0.82f + 0.24f * Mathf.Clamp(p.Y / _top, 0f, 1f);
        return new Color(c.R * k, c.G * k, c.B * k, 1f);
    }

    private void Vertex(Vector3 p, Vector3 n, Color c)
    {
        _st.SetNormal(n);
        _st.SetColor(Graded(c, p));
        _st.AddVertex(p);
    }

    internal void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color ca, Color cb, Color cc, Color cd)
    {
        Vector3 n = (b - a).Cross(c - a);
        n = n.LengthSquared() > 1e-9f ? n.Normalized() : Vector3.Up;
        Vertex(a, n, ca);
        Vertex(b, n, cb);
        Vertex(c, n, cc);
        Vertex(a, n, ca);
        Vertex(c, n, cc);
        Vertex(d, n, cd);
    }

    internal void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color) =>
        Quad(a, b, c, d, color, color, color, color);

    internal void Tri(Vector3 a, Vector3 b, Vector3 c, Color color)
    {
        Vector3 n = (b - a).Cross(c - a);
        n = n.LengthSquared() > 1e-9f ? n.Normalized() : Vector3.Up;
        Vertex(a, n, color);
        Vertex(b, n, color);
        Vertex(c, n, color);
    }

    internal void Box(Vector3 min, Vector3 max, Color side, Color top, Color? front = null, Color? bottom = null)
    {
        Color end = front ?? side;
        Color under = bottom ?? end;
        Vector3 p000 = new(min.X, min.Y, min.Z);
        Vector3 p100 = new(max.X, min.Y, min.Z);
        Vector3 p110 = new(max.X, max.Y, min.Z);
        Vector3 p010 = new(min.X, max.Y, min.Z);
        Vector3 p001 = new(min.X, min.Y, max.Z);
        Vector3 p101 = new(max.X, min.Y, max.Z);
        Vector3 p111 = new(max.X, max.Y, max.Z);
        Vector3 p011 = new(min.X, max.Y, max.Z);

        Quad(p100, p101, p111, p110, side);   // +X
        Quad(p001, p000, p010, p011, side);   // -X
        Quad(p010, p110, p111, p011, top);    // +Y
        Quad(p001, p101, p100, p000, under);  // -Y
        Quad(p101, p001, p011, p111, end);    // +Z
        Quad(p000, p100, p110, p010, end);    // -Z
    }

    internal void Wall(Side side, float u0, float u1, float y0, float y1, Color lo, Color hi, float offset = 0f) =>
        Quad(Point(side, u0, y0, offset), Point(side, u1, y0, offset),
            Point(side, u1, y1, offset), Point(side, u0, y1, offset), lo, lo, hi, hi);

    internal void Panel(Side side, float u, float y, float w, float h, float offset, Color lo, Color hi) =>
        Wall(side, u - w * 0.5f, u + w * 0.5f, y, y + h, lo, hi, offset);

    /// <summary>Box that starts flush on a wall face and protrudes outward.</summary>
    internal void Pier(Side side, float u, float y0, float y1, float width, float depth,
        Color sideColor, Color topColor, Color frontColor, Color? bottom = null)
    {
        (float x0, float z0) = Plan(side, u - width * 0.5f);
        (float x1, float z1) = Plan(side, u + width * 0.5f);
        float minX = Mathf.Min(x0, x1), maxX = Mathf.Max(x0, x1);
        float minZ = Mathf.Min(z0, z1), maxZ = Mathf.Max(z0, z1);
        switch (side)
        {
            case Side.Front: minZ -= depth; break;
            case Side.Back: maxZ += depth; break;
            case Side.Left: minX -= depth; break;
            default: maxX += depth; break;
        }
        Box(new Vector3(minX, y0, minZ), new Vector3(maxX, y1, maxZ), sideColor, topColor, frontColor, bottom);
    }

    private (float X, float Z) Plan(Side side, float u) => side switch
    {
        Side.Front => (u, -_hd),
        Side.Back => (u, _hd),
        Side.Left => (-_hw, u),
        _ => (_hw, u),
    };

    /// <summary>Vertical prism / frustum, optionally capped on top.</summary>
    internal void Prism(Vector3 center, float y0, float y1, float radius, float topRadius, int sides,
        Color side, Color top, Color shade, bool capTop = true, bool capBottom = false)
    {
        for (int i = 0; i < sides; i++)
        {
            float a0 = Mathf.Tau * i / sides;
            float a1 = Mathf.Tau * (i + 1) / sides;
            Vector3 b0 = center + new Vector3(Mathf.Cos(a0) * radius, y0, Mathf.Sin(a0) * radius);
            Vector3 b1 = center + new Vector3(Mathf.Cos(a1) * radius, y0, Mathf.Sin(a1) * radius);
            Vector3 t0 = center + new Vector3(Mathf.Cos(a0) * topRadius, y1, Mathf.Sin(a0) * topRadius);
            Vector3 t1 = center + new Vector3(Mathf.Cos(a1) * topRadius, y1, Mathf.Sin(a1) * topRadius);
            Quad(b0, b1, t1, t0, side, side, shade, shade);
            if (capTop && topRadius > 0.001f)
                Tri(center + Vector3.Up * y1, t0, t1, top);
            if (capBottom)
                Tri(center + Vector3.Up * y0, b1, b0, side);
        }
    }

    internal ArrayMesh Commit(string name)
    {
        _st.Index();
        ArrayMesh mesh = _st.Commit();
        mesh.ResourceName = name;
        return mesh;
    }
}
