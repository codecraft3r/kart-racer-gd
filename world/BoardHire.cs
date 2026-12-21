using Godot;

internal static class BoardHire
{
    internal static ArrayMesh Build()
    {
        using var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        Color wood = new(0.62f, 0.42f, 0.24f);
        Color woodDark = new(0.45f, 0.30f, 0.17f);
        Color aqua = new(0.30f, 0.86f, 0.82f);
        Color aquaDeep = new(0.16f, 0.58f, 0.62f);
        Color butter = new(0.98f, 0.93f, 0.72f);
        Color ink = new(0.14f, 0.34f, 0.38f);

        // Stand: two side supports + two cross rails (double-sided quads). Overall: 2m wide x 0.7 deep.
        Quad(st, new(-0.92f, 0f, -0.35f), new(-0.92f, 0f, 0.35f), new(-0.92f, 1.05f, 0.35f), new(-0.92f, 1.05f, -0.35f), woodDark);
        Quad(st, new(0.92f, 0f, -0.35f), new(0.92f, 0f, 0.35f), new(0.92f, 1.05f, 0.35f), new(0.92f, 1.05f, -0.35f), woodDark);
        Quad(st, new(-1.0f, 0.95f, 0.28f), new(1.0f, 0.95f, 0.28f), new(1.0f, 1.10f, 0.28f), new(-1.0f, 1.10f, 0.28f), wood);
        Quad(st, new(-1.0f, 0.28f, -0.28f), new(1.0f, 0.28f, -0.28f), new(1.0f, 0.42f, -0.28f), new(-1.0f, 0.42f, -0.28f), wood);

        // Storefront sign on the front rail: aqua/buttercream pattern with bold HIRE lettering.
        Sign(st, aqua, aquaDeep, butter, ink);

        // Three tropical surfboards leaning on the stand, facing local -Z.
        Board(st, -0.62f, new(0.22f, 0.82f, 0.78f), new(0.98f, 0.93f, 0.72f)); // aqua + buttercream stripe
        Board(st,  0.00f, new(0.98f, 0.50f, 0.40f), new(0.98f, 0.94f, 0.78f)); // coral + buttercream stripe
        Board(st,  0.62f, new(0.98f, 0.86f, 0.34f), new(0.30f, 0.82f, 0.78f)); // buttercream + aqua stripe

        st.Index();
        return st.Commit();
    }

    // Double-sided storefront sign: buttercream face, aqua frame/stripes, deep-teal block letters.
    private static void Sign(SurfaceTool st, Color aqua, Color aquaDeep, Color butter, Color ink)
    {
        const float y0 = 1.10f;
        const float y1 = 1.52f;
        const float x0 = -0.84f;
        const float x1 = 0.84f;
        const float zf = 0.305f; // front face (toward -Z street/read direction)
        const float zb = 0.255f; // back face

        // Opaque core so the sign reads as one solid prop from any angle.
        Quad(st, new(x0, y0, zb), new(x1, y0, zb), new(x1, y1, zb), new(x0, y1, zb), aquaDeep);
        Quad(st, new(x0, y0, zf), new(x1, y0, zf), new(x1, y1, zf), new(x0, y1, zf), aquaDeep);

        // Front buttercream panel with aqua border bands (two-layer storefront look).
        Quad1(st, new(x0, y0, zf + 0.002f), new(x1, y0, zf + 0.002f), new(x1, y1, zf + 0.002f), new(x0, y1, zf + 0.002f), aqua);
        Quad1(st, new(x0 + 0.06f, y0 + 0.05f, zf + 0.004f), new(x1 - 0.06f, y0 + 0.05f, zf + 0.004f),
            new(x1 - 0.06f, y1 - 0.05f, zf + 0.004f), new(x0 + 0.06f, y1 - 0.05f, zf + 0.004f), butter);
        // Aqua accent stripes for a distinctive aqua/buttercream pattern.
        Quad1(st, new(x0 + 0.10f, y1 - 0.095f, zf + 0.006f), new(x1 - 0.10f, y1 - 0.095f, zf + 0.006f),
            new(x1 - 0.10f, y1 - 0.065f, zf + 0.006f), new(x0 + 0.10f, y1 - 0.065f, zf + 0.006f), aqua);
        Quad1(st, new(x0 + 0.10f, y0 + 0.065f, zf + 0.006f), new(x1 - 0.10f, y0 + 0.065f, zf + 0.006f),
            new(x1 - 0.10f, y0 + 0.095f, zf + 0.006f), new(x0 + 0.10f, y0 + 0.095f, zf + 0.006f), aqua);

        // Back panel (mirrored layout) so lettering reads correctly from both sides.
        Quad1(st, new(x1, y0, zb - 0.002f), new(x0, y0, zb - 0.002f), new(x0, y1, zb - 0.002f), new(x1, y1, zb - 0.002f), aqua);
        Quad1(st, new(x1 - 0.06f, y0 + 0.05f, zb - 0.004f), new(x0 + 0.06f, y0 + 0.05f, zb - 0.004f),
            new(x0 + 0.06f, y1 - 0.05f, zb - 0.004f), new(x1 - 0.06f, y1 - 0.05f, zb - 0.004f), butter);
        Quad1(st, new(x1 - 0.10f, y1 - 0.095f, zb - 0.006f), new(x0 + 0.10f, y1 - 0.095f, zb - 0.006f),
            new(x0 + 0.10f, y1 - 0.065f, zb - 0.006f), new(x1 - 0.10f, y1 - 0.065f, zb - 0.006f), aqua);
        Quad1(st, new(x1 - 0.10f, y0 + 0.065f, zb - 0.006f), new(x0 + 0.10f, y0 + 0.065f, zb - 0.006f),
            new(x0 + 0.10f, y0 + 0.095f, zb - 0.006f), new(x1 - 0.10f, y0 + 0.095f, zb - 0.006f), aqua);

        // Bold block letters "HIRE" (front) and mirrored "HIRE" (back).
        WordHire(st, zf + 0.008f, ink, false);
        WordHire(st, zb - 0.008f, ink, true);
    }

    private static void WordHire(SurfaceTool st, float z, Color c, bool mirror)
    {
        const float y0 = 1.185f;
        const float y1 = 1.435f;
        const float h = y1 - y0;
        const float w = 0.16f;
        const float t = 0.045f;
        const float gap = 0.085f;
        float total = 4 * w + 3 * gap;
        float start = -total * 0.5f;

        void Rect(float ax, float ay, float bx, float by)
        {
            if (mirror)
                Quad1(st, new(-ax, ay, z), new(-bx, ay, z), new(-bx, by, z), new(-ax, by, z), c);
            else
                Quad1(st, new(ax, ay, z), new(bx, ay, z), new(bx, by, z), new(ax, by, z), c);
        }

        float x = start;
        // H
        Rect(x, y0, x + t, y1);
        Rect(x + w - t, y0, x + w, y1);
        Rect(x, y0 + h * 0.5f - t * 0.5f, x + w, y0 + h * 0.5f + t * 0.5f);
        x += w + gap;
        // I
        Rect(x + (w - t) * 0.5f, y0, x + (w + t) * 0.5f, y1);
        Rect(x, y0, x + w, y0 + t);
        Rect(x, y1 - t, x + w, y1);
        x += w + gap;
        // R
        Rect(x, y0, x + t, y1);
        Rect(x, y1 - t, x + w - 0.02f, y1);
        Rect(x + w - t, y0 + h * 0.52f, x + w, y1 - t);
        Rect(x, y0 + h * 0.48f, x + w - t, y0 + h * 0.48f + t);
        Rect(x + w - t, y0, x + w, y0 + h * 0.48f);
        x += w + gap;
        // E
        Rect(x, y0, x + t, y1);
        Rect(x, y1 - t, x + w, y1);
        Rect(x, y0 + h * 0.5f - t * 0.5f, x + w - 0.03f, y0 + h * 0.5f + t * 0.5f);
        Rect(x, y0, x + w, y0 + t);
    }

    // One board: 3 height levels (tail, mid, nose) x 3 width slices (left, stripe, right), double-sided.
    private static void Board(SurfaceTool st, float bx, Color body, Color stripe)
    {
        float[] y = { 0.42f, 1.30f, 2.20f };
        float[] z = { -0.18f, 0.04f, 0.26f };
        float[] hw = { 0.16f, 0.24f, 0.04f };
        const float sw = 0.032f;

        for (int i = 0; i < 2; i++)
        {
            float s0 = Mathf.Min(sw, hw[i] - 0.01f);
            float s1 = Mathf.Min(sw, hw[i + 1] - 0.01f);
            Panel(st, bx, y[i], z[i], -hw[i], -s0, y[i + 1], z[i + 1], -hw[i + 1], -s1, body);
            Panel(st, bx, y[i], z[i], -s0, s0, y[i + 1], z[i + 1], -s1, s1, stripe);
            Panel(st, bx, y[i], z[i], s0, hw[i], y[i + 1], z[i + 1], s1, hw[i + 1], body);
        }
    }

    // Double-sided quad panel between two vertical levels, spanning x offsets [x0..x1] at each level.
    private static void Panel(SurfaceTool st, float bx, float y0, float z0, float x0a, float x0b, float y1, float z1, float x1a, float x1b, Color c)
    {
        Vector3 a = new(bx + x0a, y0, z0);
        Vector3 b = new(bx + x0b, y0, z0);
        Vector3 d = new(bx + x1b, y1, z1);
        Vector3 e = new(bx + x1a, y1, z1);
        // Front (+Z-facing winding) and back (-Z-facing winding) for double-sided unshaded mesh.
        Tri(st, a, b, d, c); Tri(st, a, d, e, c);
        Tri(st, a, d, b, c); Tri(st, a, e, d, c);
    }

    private static void Quad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col)
    {
        Tri(st, a, b, c, col); Tri(st, a, c, d, col);
        Tri(st, a, c, b, col); Tri(st, a, d, c, col);
    }

    // One-sided quad (single winding) for controlled front/back text faces.
    private static void Quad1(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col)
    {
        Tri(st, a, b, c, col); Tri(st, a, c, d, col);
    }

    private static void Tri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Color col)
    {
        st.SetColor(col);
        st.AddVertex(a);
        st.SetColor(col);
        st.AddVertex(b);
        st.SetColor(col);
        st.AddVertex(c);
    }
}
