using Godot;

/// <summary>
/// Miami beach juice stand: pink and white striped awning, mint counter with
/// juice bottles, fruit and a blender. Centered on X/Z with the floor at y=0,
/// facing -Z inside a 3.5 x 2.4 x 3 m envelope. One unshaded vertex-color
/// surface; the caller supplies a double-sided material.
/// </summary>
internal static class JuiceHut
{
    internal static ArrayMesh Build()
    {
        // Miami palette: candy pink, cream, mint, teal glass and tropical fruit.
        Color pink = new(1.00f, 0.45f, 0.62f);
        Color white = new(0.98f, 0.96f, 0.92f);
        Color mint = new(0.45f, 0.94f, 0.78f);
        Color mintDeep = new(0.20f, 0.68f, 0.58f);
        Color wood = new(0.86f, 0.66f, 0.44f);
        Color ink = new(0.12f, 0.12f, 0.20f);
        Color orange = new(1.00f, 0.62f, 0.16f);
        Color lime = new(0.72f, 0.90f, 0.28f);
        Color melon = new(1.00f, 0.35f, 0.42f);
        Color glass = new(0.55f, 0.90f, 0.86f);

        using var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        static Color Tone(Color c, float k) => new(
            Mathf.Min(1f, c.R * k), Mathf.Min(1f, c.G * k), Mathf.Min(1f, c.B * k));

        static void Tri(SurfaceTool s, Vector3 a, Vector3 b, Vector3 c,
            Color ca, Color cb, Color cc)
        {
            s.SetColor(ca); s.AddVertex(a);
            s.SetColor(cb); s.AddVertex(b);
            s.SetColor(cc); s.AddVertex(c);
        }

        static void Quad(SurfaceTool s, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Color ca, Color cb, Color cc, Color cd)
        {
            Tri(s, a, b, c, ca, cb, cc);
            Tri(s, a, c, d, ca, cc, cd);
        }

        static void Q(SurfaceTool s, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col)
            => Quad(s, a, b, c, d, col, col, col, col);

        const float W = 1.75f, D = 1.20f;

        // Deck slab and the back wall tucked under the awning.
        Q(st, new(-W, 0.01f, -D), new(-W, 0.01f, D), new(W, 0.01f, D), new(W, 0.01f, -D), Tone(wood, 0.96f));
        Q(st, new(-W, 0f, D - 0.05f), new(-W, 2.92f, D - 0.05f), new(W, 2.92f, D - 0.05f), new(W, 0f, D - 0.05f), Tone(white, 0.86f));
        for (int s = -1; s <= 1; s += 2)
        {
            float x = s * W;
            Q(st, new(x, 0f, -0.20f), new(x, 2.42f, -0.20f), new(x, 2.42f, D - 0.05f), new(x, 0f, D - 0.05f), Tone(white, s < 0 ? 0.76f : 0.88f));
        }

        // Striped awning sloping to the front, with a scalloped valance.
        for (int i = 0; i < 7; i++)
        {
            float x0 = -W + i * 0.5f, x1 = x0 + 0.5f;
            Color c = (i & 1) == 0 ? pink : white;
            Quad(st, new(x0, 2.42f, -D), new(x1, 2.42f, -D), new(x1, 2.92f, D), new(x0, 2.92f, D),
                Tone(c, 0.98f), Tone(c, 0.98f), Tone(c, 0.86f), Tone(c, 0.86f));
            Q(st, new(x0, 2.14f, -D), new(x1, 2.14f, -D),
                new(x1, 2.42f, -D), new(x0, 2.42f, -D), Tone(c, 0.92f));
            Tri(st, new(x0, 2.14f, -D), new(x1, 2.14f, -D),
                new((x0 + x1) * 0.5f, 1.98f, -D), Tone(c, 0.92f), Tone(c, 0.92f), Tone(c, 0.78f));
        }

        // Front posts holding the awning edge.
        for (int s = -1; s <= 1; s += 2)
        {
            float x = s * (W - 0.10f);
            Q(st, new(x - 0.05f, 0f, -D + 0.05f), new(x - 0.05f, 2.42f, -D + 0.05f), new(x + 0.05f, 2.42f, -D + 0.05f), new(x + 0.05f, 0f, -D + 0.05f), Tone(white, 0.92f));
            Q(st, new(x + 0.05f, 0f, -D + 0.05f), new(x + 0.05f, 2.42f, -D + 0.05f), new(x + 0.05f, 2.42f, -D + 0.15f), new(x + 0.05f, 0f, -D + 0.15f), Tone(white, s < 0 ? 0.68f : 0.82f));
        }

        // Mint counter with a deep-mint trim band.
        const float CX = 1.50f, CZ0 = -0.45f, CZ1 = 0.35f, CY = 1.02f;
        Q(st, new(-CX, 0f, CZ0), new(-CX, CY, CZ0), new(CX, CY, CZ0), new(CX, 0f, CZ0), Tone(mint, 0.92f));
        Q(st, new(-CX, CY, CZ0), new(-CX, CY, CZ1), new(CX, CY, CZ1), new(CX, CY, CZ0), Tone(white, 1f));
        for (int s = -1; s <= 1; s += 2)
            Q(st, new(s * CX, 0f, CZ1), new(s * CX, CY, CZ1), new(s * CX, CY, CZ0), new(s * CX, 0f, CZ0), Tone(mint, 0.78f));
        Q(st, new(-CX, CY - 0.18f, CZ0 - 0.012f), new(-CX, CY - 0.02f, CZ0 - 0.012f), new(CX, CY - 0.02f, CZ0 - 0.012f), new(CX, CY - 0.18f, CZ0 - 0.012f), Tone(mintDeep, 0.92f));

        // Chalk menu board on the back wall.
        Q(st, new(-0.75f, 1.55f, D - 0.09f), new(-0.75f, 2.25f, D - 0.09f), new(0.75f, 2.25f, D - 0.09f), new(0.75f, 1.55f, D - 0.09f), Tone(ink, 0.92f));
        Q(st, new(-0.62f, 1.66f, D - 0.10f), new(-0.62f, 1.72f, D - 0.10f), new(0.62f, 1.72f, D - 0.10f), new(0.62f, 1.66f, D - 0.10f), Tone(mint, 1f));
        Q(st, new(-0.62f, 1.84f, D - 0.10f), new(-0.62f, 1.90f, D - 0.10f), new(0.40f, 1.90f, D - 0.10f), new(0.40f, 1.84f, D - 0.10f), Tone(pink, 1f));
        Q(st, new(-0.62f, 2.02f, D - 0.10f), new(-0.62f, 2.08f, D - 0.10f), new(0.52f, 2.08f, D - 0.10f), new(0.52f, 2.02f, D - 0.10f), Tone(white, 0.90f));

        // Juice bottles lined up on the counter.
        Color[] juice = { orange, lime, melon, pink };
        for (int i = 0; i < 4; i++)
        {
            float x = -1.05f + i * 0.5f;
            Color c = juice[i];
            Q(st, new(x - 0.10f, CY, CZ0 + 0.18f), new(x - 0.10f, CY + 0.30f, CZ0 + 0.18f), new(x + 0.10f, CY + 0.30f, CZ0 + 0.18f), new(x + 0.10f, CY, CZ0 + 0.18f), Tone(c, 0.96f));
            Q(st, new(x - 0.04f, CY + 0.30f, CZ0 + 0.18f), new(x - 0.04f, CY + 0.42f, CZ0 + 0.18f), new(x + 0.04f, CY + 0.42f, CZ0 + 0.18f), new(x + 0.04f, CY + 0.30f, CZ0 + 0.18f), Tone(white, 1f));
        }

        // Fruit bowl: crossed billboards read as round fruit from every side.
        Color[] fruit = { orange, melon, lime };
        for (int i = 0; i < 3; i++)
        {
            float x = -0.55f + i * 0.55f, z = CZ0 + 0.60f;
            Color c = fruit[i];
            Q(st, new(x - 0.13f, CY + 0.02f, z), new(x - 0.13f, CY + 0.26f, z), new(x + 0.13f, CY + 0.26f, z), new(x + 0.13f, CY + 0.02f, z), Tone(c, 0.98f));
            Q(st, new(x, CY + 0.02f, z - 0.13f), new(x, CY + 0.26f, z - 0.13f), new(x, CY + 0.26f, z + 0.13f), new(x, CY + 0.02f, z + 0.13f), Tone(c, 0.82f));
        }

        // Blender at the end of the counter.
        Q(st, new(1.05f, CY, CZ0 + 0.55f), new(1.05f, CY + 0.34f, CZ0 + 0.55f), new(1.32f, CY + 0.34f, CZ0 + 0.55f), new(1.32f, CY, CZ0 + 0.55f), Tone(glass, 0.95f));
        Q(st, new(1.05f, CY + 0.34f, CZ0 + 0.55f), new(1.05f, CY + 0.44f, CZ0 + 0.55f), new(1.32f, CY + 0.44f, CZ0 + 0.55f), new(1.32f, CY + 0.34f, CZ0 + 0.55f), Tone(mintDeep, 1f));

        st.Index();
        return st.Commit();
    }
}
