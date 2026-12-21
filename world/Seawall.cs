using Godot;

internal static class Seawall
{
    // 8m reusable maritime barrier section, centered on X (origin), bottom at y=0.
    // Faces toward -Z; caller supplies unshaded vertex-color double-sided material.
    internal static ArrayMesh Build()
    {
        const float halfW = 4.0f;
        const float depth = 0.28f;
        const float baseH = 0.60f;
        const float railH = 0.74f;
        const float postH = 0.93f;
        const float railZ = 0.12f;

        // Palette: low ink / deep purple brushed concrete, pale cyan neon rail,
        // warm cream frieze, coral reveal, amber post lanterns.
        Color ink = new(0.11f, 0.09f, 0.18f);
        Color inkDeep = new(0.07f, 0.06f, 0.12f);
        Color concrete = new(0.23f, 0.18f, 0.30f);
        Color concreteLite = new(0.31f, 0.24f, 0.38f);
        Color concreteWarm = new(0.28f, 0.20f, 0.32f);
        Color capInk = new(0.16f, 0.13f, 0.24f);
        Color cream = new(0.92f, 0.93f, 0.90f);
        Color creamDim = new(0.66f, 0.68f, 0.68f);
        Color coral = new(0.95f, 0.42f, 0.38f);
        Color coralDim = new(0.55f, 0.22f, 0.26f);
        Color cyan = new(0.62f, 0.92f, 0.95f);
        Color cyanHot = new(0.88f, 1.0f, 1.0f);
        Color cyanDim = new(0.30f, 0.58f, 0.66f);
        Color amber = new(1.0f, 0.74f, 0.30f);
        Color amberDim = new(0.78f, 0.48f, 0.18f);

        using var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        static void Quad(SurfaceTool s, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Color ca, Color cb, Color cc, Color cd)
        {
            // Two tris: a,b,c and a,c,d (winding defines the face normal).
            s.SetColor(ca); s.AddVertex(a);
            s.SetColor(cb); s.AddVertex(b);
            s.SetColor(cc); s.AddVertex(c);
            s.SetColor(ca); s.AddVertex(a);
            s.SetColor(cc); s.AddVertex(c);
            s.SetColor(cd); s.AddVertex(d);
        }

        static void Quad1(SurfaceTool s, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col)
            => Quad(s, a, b, c, d, col, col, col, col);

        // One tier of a stepped pylon: front, back, top and both sides.
        static void Tier(SurfaceTool s, float px, float y0, float y1, float hw, float z1,
            Color frontA, Color frontB, Color top, Color side, Color back)
        {
            float l = px - hw;
            float r = px + hw;
            // Front (-Z).
            Quad(s,
                new Vector3(l, y0, 0f), new Vector3(l, y1, 0f),
                new Vector3(r, y1, 0f), new Vector3(r, y0, 0f),
                frontA, frontB, frontB, frontA);
            // Back (+Z).
            Quad1(s,
                new Vector3(r, y0, z1), new Vector3(r, y1, z1),
                new Vector3(l, y1, z1), new Vector3(l, y0, z1),
                back);
            // Top (+Y).
            Quad1(s,
                new Vector3(l, y1, 0f), new Vector3(l, y1, z1),
                new Vector3(r, y1, z1), new Vector3(r, y1, 0f),
                top);
            // Left (-X).
            Quad1(s,
                new Vector3(l, y0, z1), new Vector3(l, y1, z1),
                new Vector3(l, y1, 0f), new Vector3(l, y0, 0f),
                side);
            // Right (+X).
            Quad1(s,
                new Vector3(r, y0, 0f), new Vector3(r, y1, 0f),
                new Vector3(r, y1, z1), new Vector3(r, y0, z1),
                side);
        }

        // --- Concrete base body: calm horizontal Art Deco bands, 0..baseH ---
        // Plinth.
        Quad(st,
            new Vector3(-halfW, 0f, 0f), new Vector3(-halfW, 0.10f, 0f),
            new Vector3(halfW, 0.10f, 0f), new Vector3(halfW, 0f, 0f),
            inkDeep, concreteWarm, concreteWarm, inkDeep);
        // Coral reveal.
        Quad(st,
            new Vector3(-halfW, 0.10f, 0f), new Vector3(-halfW, 0.14f, 0f),
            new Vector3(halfW, 0.14f, 0f), new Vector3(halfW, 0.10f, 0f),
            coralDim, coral, coral, coralDim);
        // Main field: one broad gradient instead of many thin grain bands.
        Quad(st,
            new Vector3(-halfW, 0.14f, 0f), new Vector3(-halfW, 0.46f, 0f),
            new Vector3(halfW, 0.46f, 0f), new Vector3(halfW, 0.14f, 0f),
            concrete, concreteLite, concreteLite, concrete);
        // Cream frieze.
        Quad(st,
            new Vector3(-halfW, 0.46f, 0f), new Vector3(-halfW, 0.52f, 0f),
            new Vector3(halfW, 0.52f, 0f), new Vector3(halfW, 0.46f, 0f),
            creamDim, cream, cream, creamDim);
        // Shadow reveal under the rail.
        Quad(st,
            new Vector3(-halfW, 0.52f, 0f), new Vector3(-halfW, baseH, 0f),
            new Vector3(halfW, baseH, 0f), new Vector3(halfW, 0.52f, 0f),
            capInk, ink, ink, capInk);

        // Back face (+Z normal, at z=depth).
        Quad(st,
            new Vector3(halfW, 0f, depth), new Vector3(halfW, baseH, depth),
            new Vector3(-halfW, baseH, depth), new Vector3(-halfW, 0f, depth),
            inkDeep, ink, ink, inkDeep);

        // Top face exposed strip behind rail (+Y normal, y=baseH, z from railZ..depth).
        Quad1(st,
            new Vector3(-halfW, baseH, railZ), new Vector3(-halfW, baseH, depth),
            new Vector3(halfW, baseH, depth), new Vector3(halfW, baseH, railZ),
            capInk);

        // --- Stepped rail cap with a beveled neon crest ---
        // Dark reveal directly under the neon: dark at the body seam,
        // warming slightly toward the light above.
        Quad(st,
            new Vector3(-halfW, baseH, 0f), new Vector3(-halfW, 0.63f, 0f),
            new Vector3(halfW, 0.63f, 0f), new Vector3(halfW, baseH, 0f),
            ink, capInk, capInk, ink);
        // Neon body.
        Quad(st,
            new Vector3(-halfW, 0.63f, 0f), new Vector3(-halfW, 0.72f, 0f),
            new Vector3(halfW, 0.72f, 0f), new Vector3(halfW, 0.63f, 0f),
            cyanDim, cyan, cyan, cyanDim);
        // Beveled hot crest.
        Quad(st,
            new Vector3(-halfW, 0.72f, 0f), new Vector3(-halfW, railH, 0.03f),
            new Vector3(halfW, railH, 0.03f), new Vector3(halfW, 0.72f, 0f),
            cyan, cyanHot, cyanHot, cyan);
        // Top ledge, cooling toward the back.
        Quad(st,
            new Vector3(-halfW, railH, 0.03f), new Vector3(-halfW, railH, railZ),
            new Vector3(halfW, railH, railZ), new Vector3(halfW, railH, 0.03f),
            cyanHot, cyanDim, cyanDim, cyanHot);
        // Rail back (+Z, at z=railZ).
        Quad1(st,
            new Vector3(halfW, baseH, railZ), new Vector3(halfW, railH, railZ),
            new Vector3(-halfW, railH, railZ), new Vector3(-halfW, baseH, railZ),
            capInk);

        // --- Tiered Art Deco pylons (two), rising above the rail at x = -2 and +2 ---
        float[] postCenters = { -2.0f, 2.0f };
        foreach (float px in postCenters)
        {
            // Foot, shaft, coral collar and cream crown: a small stepped silhouette.
            Tier(st, px, railH, 0.78f, 0.12f, railZ,
                capInk, concreteLite, concreteLite, concreteWarm, ink);
            Tier(st, px, 0.78f, 0.86f, 0.085f, 0.10f,
                concrete, concreteLite, concreteLite, concreteWarm, ink);
            Tier(st, px, 0.86f, 0.89f, 0.105f, 0.11f,
                coralDim, coral, coral, coralDim, ink);
            Tier(st, px, 0.89f, postH, 0.065f, 0.085f,
                creamDim, cream, cream, creamDim, ink);

            // Warm lantern slit on the shaft, sized to survive distance.
            float ly0 = 0.795f;
            float ly1 = 0.85f;
            float lx0 = px - 0.022f;
            float lx1 = px + 0.022f;
            const float lz = -0.006f;
            Quad(st,
                new Vector3(lx0, ly0, lz), new Vector3(lx0, ly1, lz),
                new Vector3(lx1, ly1, lz), new Vector3(lx1, ly0, lz),
                amberDim, amber, amber, amberDim);
        }

        st.Index();
        return st.Commit();
    }
}
