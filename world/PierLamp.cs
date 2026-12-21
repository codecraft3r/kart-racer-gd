using Godot;

internal static class PierLamp
{
    internal static ArrayMesh Build()
    {
        using SurfaceTool st = new();
        st.Begin(Mesh.PrimitiveType.Triangles);
        static Color T(Color c, float k) => new(Mathf.Min(1f, c.R * k), Mathf.Min(1f, c.G * k), Mathf.Min(1f, c.B * k));
        static void Tri(SurfaceTool s, Vector3 a, Vector3 b, Vector3 c, Color ca, Color cb, Color cc)
        { s.SetColor(ca); s.AddVertex(a); s.SetColor(cb); s.AddVertex(b); s.SetColor(cc); s.AddVertex(c); }
        static void Quad(SurfaceTool s, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color ca, Color cb, Color cc, Color cd)
        { Tri(s, a, b, c, ca, cb, cc); Tri(s, a, c, d, ca, cc, cd); }
        void Ring(int n, float y0, float r0, float y1, float r1, Color cA, Color cB, bool flute)
        {
            for (int i = 0; i < n; i++)
            {
                float a0 = Mathf.Tau * i / n; float a1 = Mathf.Tau * (i + 1) / n;
                Vector3 p00 = new(Mathf.Cos(a0) * r0, y0, Mathf.Sin(a0) * r0);
                Vector3 p01 = new(Mathf.Cos(a1) * r0, y0, Mathf.Sin(a1) * r0);
                Vector3 p11 = new(Mathf.Cos(a1) * r1, y1, Mathf.Sin(a1) * r1);
                Vector3 p10 = new(Mathf.Cos(a0) * r1, y1, Mathf.Sin(a0) * r1);
                float sh = flute ? (i % 2 == 0 ? 1f : 0.72f) : 0.86f + 0.14f * Mathf.Cos((a0 + a1) * 0.5f);
                Quad(st, p00, p10, p11, p01, T(cA, sh), T(cB, sh), T(cB, sh * 0.96f), T(cA, sh * 0.96f));
            }
        }
        void Cap(int n, float y, float r, Color c, bool up)
        {
            Vector3 ctr = new(0f, y, 0f);
            for (int i = 0; i < n; i++)
            {
                float a0 = Mathf.Tau * i / n; float a1 = Mathf.Tau * (i + 1) / n;
                Vector3 p0 = new(Mathf.Cos(a0) * r, y, Mathf.Sin(a0) * r);
                Vector3 p1 = new(Mathf.Cos(a1) * r, y, Mathf.Sin(a1) * r);
                float sh = 0.9f + 0.1f * Mathf.Cos((a0 + a1) * 0.5f);
                if (up) Tri(st, ctr, p0, p1, T(c, 1.02f), T(c, sh), T(c, sh)); else Tri(st, ctr, p1, p0, T(c, 0.7f), T(c, sh), T(c, sh));
            }
        }
        void Step(int n, float y, float rOut, float rIn, Color c)
        {
            for (int i = 0; i < n; i++)
            {
                float a0 = Mathf.Tau * i / n; float a1 = Mathf.Tau * (i + 1) / n;
                Vector3 o0 = new(Mathf.Cos(a0) * rOut, y, Mathf.Sin(a0) * rOut);
                Vector3 o1 = new(Mathf.Cos(a1) * rOut, y, Mathf.Sin(a1) * rOut);
                Vector3 i0 = new(Mathf.Cos(a0) * rIn, y, Mathf.Sin(a0) * rIn);
                Vector3 i1 = new(Mathf.Cos(a1) * rIn, y, Mathf.Sin(a1) * rIn);
                float sh = 0.88f + 0.12f * Mathf.Cos((a0 + a1) * 0.5f);
                Quad(st, o0, o1, i1, i0, T(c, sh), T(c, sh), T(c, sh * 1.05f), T(c, sh * 1.05f));
            }
        }

        Color navy = new(0.10f, 0.15f, 0.30f), navy2 = new(0.14f, 0.20f, 0.38f);
        Color gold = new(0.96f, 0.78f, 0.28f), goldDim = new(0.72f, 0.54f, 0.18f);
        Color glass = new(1.00f, 0.90f, 0.52f), glassHot = new(1.00f, 0.96f, 0.74f), glassWarm = new(1.00f, 0.78f, 0.36f);
        Color bronze = new(0.30f, 0.22f, 0.14f);

        Ring(4, 0.00f, 0.34f, 0.18f, 0.34f, navy, navy2, false);         // stepped base
        Step(4, 0.18f, 0.34f, 0.24f, new Color(0.16f, 0.22f, 0.40f));
        Ring(4, 0.18f, 0.24f, 0.34f, 0.24f, navy2, navy, false);
        Step(4, 0.34f, 0.24f, 0.16f, new Color(0.18f, 0.24f, 0.42f));
        Ring(4, 0.34f, 0.16f, 0.46f, 0.16f, navy, navy2, false);
        Ring(6, 0.46f, 0.17f, 0.54f, 0.13f, gold, goldDim, false);        // gold collar
        Ring(6, 0.54f, 0.13f, 0.60f, 0.12f, goldDim, gold, false);
        Ring(6, 0.60f, 0.12f, 3.32f, 0.09f, navy, navy2, true);           // fluted dark blue post
        Ring(6, 1.78f, 0.125f, 1.84f, 0.125f, gold, goldDim, false);      // mid gold ring
        Ring(6, 3.24f, 0.105f, 3.34f, 0.115f, goldDim, gold, false);      // upper gold rings
        Ring(6, 3.34f, 0.115f, 3.44f, 0.105f, gold, goldDim, false);
        Ring(6, 3.44f, 0.10f, 3.62f, 0.20f, bronze, new Color(0.38f, 0.28f, 0.16f), false); // neck
        Ring(6, 3.62f, 0.14f, 3.94f, 0.27f, glassWarm, glass, false);     // faceted warm lantern
        Ring(6, 3.92f, 0.27f, 3.96f, 0.27f, goldDim, gold, false);        // waist ornament
        Ring(6, 3.94f, 0.27f, 4.24f, 0.15f, glassHot, glassWarm, false);
        Ring(6, 4.24f, 0.18f, 4.42f, 0.07f, bronze, new Color(0.44f, 0.32f, 0.18f), false); // roof
        Cap(6, 4.42f, 0.07f, gold, true);
        Ring(4, 4.42f, 0.04f, 4.60f, 0.012f, goldDim, gold, false);       // finial
        st.Index();
        return st.Commit();
    }
}
