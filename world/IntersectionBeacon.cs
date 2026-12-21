using Godot;

internal static class IntersectionBeacon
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
        static void Quad1(SurfaceTool s, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col)
            => Quad(s, a, b, c, d, col, col, col, col);

        // Swept pole segment: ring around a center that can shift in XZ (Art Deco sweep toward road +Z).
        void Ring(int n, Vector3 c0, float r0, Vector3 c1, float r1, Color colA, Color colB, bool flute)
        {
            for (int i = 0; i < n; i++)
            {
                float a0 = Mathf.Tau * i / n;
                float a1 = Mathf.Tau * (i + 1) / n;
                Vector3 o00 = new(Mathf.Cos(a0) * r0, 0f, Mathf.Sin(a0) * r0);
                Vector3 o01 = new(Mathf.Cos(a1) * r0, 0f, Mathf.Sin(a1) * r0);
                Vector3 o10 = new(Mathf.Cos(a0) * r1, 0f, Mathf.Sin(a0) * r1);
                Vector3 o11 = new(Mathf.Cos(a1) * r1, 0f, Mathf.Sin(a1) * r1);
                Vector3 p00 = c0 + o00;
                Vector3 p01 = c0 + o01;
                Vector3 p11 = c1 + o11;
                Vector3 p10 = c1 + o10;
                float sh = flute ? (i % 2 == 0 ? 1.0f : 0.74f) : 0.86f + 0.14f * Mathf.Cos((a0 + a1) * 0.5f);
                // Slight front (+Z) highlight to read at distance.
                sh *= 0.96f + 0.08f * Mathf.Clamp(Mathf.Sin((a0 + a1) * 0.5f), 0f, 1f);
                Quad(st, p00, p10, p11, p01, T(colA, sh), T(colB, sh), T(colB, sh * 0.96f), T(colA, sh * 0.96f));
            }
        }

        void Cap(int n, Vector3 center, float r, Color c, bool up)
        {
            for (int i = 0; i < n; i++)
            {
                float a0 = Mathf.Tau * i / n;
                float a1 = Mathf.Tau * (i + 1) / n;
                Vector3 p0 = center + new Vector3(Mathf.Cos(a0) * r, 0f, Mathf.Sin(a0) * r);
                Vector3 p1 = center + new Vector3(Mathf.Cos(a1) * r, 0f, Mathf.Sin(a1) * r);
                float sh = 0.9f + 0.1f * Mathf.Cos((a0 + a1) * 0.5f);
                if (up) Tri(st, center, p0, p1, T(c, 1.02f), T(c, sh), T(c, sh));
                else Tri(st, center, p1, p0, T(c, 0.72f), T(c, sh), T(c, sh));
            }
        }

        void Box(Vector3 center, Vector3 half, Color c, bool frontBright = true)
        {
            // Axis-aligned box. Front is +Z.
            Vector3 p000 = center + new Vector3(-half.X, -half.Y, -half.Z);
            Vector3 p100 = center + new Vector3(half.X, -half.Y, -half.Z);
            Vector3 p110 = center + new Vector3(half.X, half.Y, -half.Z);
            Vector3 p010 = center + new Vector3(-half.X, half.Y, -half.Z);
            Vector3 p001 = center + new Vector3(-half.X, -half.Y, half.Z);
            Vector3 p101 = center + new Vector3(half.X, -half.Y, half.Z);
            Vector3 p111 = center + new Vector3(half.X, half.Y, half.Z);
            Vector3 p011 = center + new Vector3(-half.X, half.Y, half.Z);
            Color front = frontBright ? T(c, 1.05f) : T(c, 0.82f);
            Color back = T(c, 0.62f);
            Color sideL = T(c, 0.78f);
            Color sideR = T(c, 0.90f);
            Color top = T(c, 1.0f);
            Color bot = T(c, 0.58f);
            Quad(st, p001, p101, p111, p011, front, front, front, front); // front +Z
            Quad(st, p100, p000, p010, p110, back, back, back, back);     // back -Z
            Quad(st, p000, p001, p011, p010, sideL, sideL, sideL, sideL);  // left -X
            Quad(st, p101, p100, p110, p111, sideR, sideR, sideR, sideR);  // right +X
            Quad(st, p011, p111, p110, p010, top, top, top, top);          // top +Y
            Quad(st, p000, p100, p101, p001, bot, bot, bot, bot);          // bottom -Y
        }

        // Palette: Art Deco bronze/ink with a warm amber lamp and a cool pedestrian accent.
        Color ink = new(0.10f, 0.11f, 0.14f);
        Color ink2 = new(0.16f, 0.17f, 0.20f);
        Color bronze = new(0.42f, 0.32f, 0.20f);
        Color bronzeLite = new(0.62f, 0.50f, 0.30f);
        Color brass = new(0.86f, 0.72f, 0.34f);
        Color brassDim = new(0.62f, 0.50f, 0.24f);
        Color housing = new(0.12f, 0.13f, 0.15f);
        Color housingLite = new(0.20f, 0.22f, 0.25f);
        Color visor = new(0.08f, 0.09f, 0.11f);
        Color lensOff = new(0.24f, 0.20f, 0.16f);      // dark/smoky, not a functional signal color
        Color lensOff2 = new(0.22f, 0.19f, 0.17f);
        Color amber = new(1.00f, 0.74f, 0.28f);         // steady amber intersection lamp
        Color amberHot = new(1.00f, 0.86f, 0.46f);
        Color signCool = new(0.28f, 0.78f, 0.84f);
        Color signCoolDark = new(0.10f, 0.28f, 0.34f);
        Color signFig = new(0.86f, 0.96f, 0.98f);

        // --- Base (stepped, Art Deco) ---
        Ring(6, new Vector3(0f, 0.00f, 0f), 0.34f, new Vector3(0f, 0.10f, 0f), 0.34f, ink, ink2, false);
        Ring(6, new Vector3(0f, 0.10f, 0f), 0.34f, new Vector3(0f, 0.18f, 0f), 0.26f, ink2, ink, false);
        Ring(6, new Vector3(0f, 0.18f, 0f), 0.26f, new Vector3(0f, 0.30f, 0f), 0.20f, ink, ink2, false);
        Ring(6, new Vector3(0f, 0.30f, 0f), 0.22f, new Vector3(0f, 0.38f, 0f), 0.16f, bronze, bronzeLite, false);
        Ring(6, new Vector3(0f, 0.38f, 0f), 0.16f, new Vector3(0f, 0.46f, 0f), 0.13f, brassDim, brass, false);

        // --- Main pole (slight fluted column) ---
        Ring(6, new Vector3(0f, 0.46f, 0f), 0.13f, new Vector3(0f, 2.20f, 0.02f), 0.10f, ink, ink2, true);
        Ring(6, new Vector3(0f, 1.25f, 0.01f), 0.125f, new Vector3(0f, 1.31f, 0.01f), 0.125f, brass, brassDim, false); // deco ring
        Ring(6, new Vector3(0f, 2.20f, 0.02f), 0.10f, new Vector3(0f, 2.28f, 0.02f), 0.115f, brassDim, brass, false); // collar

        // --- Swept arm toward road (+Z), limited so max Z stays <= 1.3m ---
        // The sweep gives the Art Deco "swan neck" silhouette without a separate node.
        Ring(6, new Vector3(0f, 2.28f, 0.02f), 0.105f, new Vector3(0f, 2.90f, 0.10f), 0.095f, ink2, ink, true);
        Ring(6, new Vector3(0f, 2.90f, 0.10f), 0.095f, new Vector3(0f, 3.45f, 0.34f), 0.088f, ink, ink2, true);
        Ring(6, new Vector3(0f, 3.45f, 0.34f), 0.090f, new Vector3(0f, 3.90f, 0.68f), 0.082f, bronze, bronzeLite, false);
        Ring(6, new Vector3(0f, 3.90f, 0.68f), 0.082f, new Vector3(0f, 4.12f, 0.92f), 0.076f, ink2, ink, false);
        Ring(6, new Vector3(0f, 4.12f, 0.92f), 0.078f, new Vector3(0f, 4.22f, 1.00f), 0.070f, brassDim, brass, false);
        Cap(6, new Vector3(0f, 4.22f, 1.00f), 0.070f, brass, true);

        // --- Mounting bracket from swept arm to signal head ---
        // Short horizontal stub toward road, keeping within Z limit.
        Box(new Vector3(0f, 3.78f, 0.86f), new Vector3(0.07f, 0.06f, 0.16f), bronzeLite);
        Box(new Vector3(0f, 3.72f, 0.98f), new Vector3(0.05f, 0.16f, 0.05f), bronze);

        // --- Signal head: sculptural three stacked visors with clear dark housings ---
        // Mounted near arm end; front faces +Z (toward road). Max Z = 1.0 (center) + 0.20 (visor lip) = 1.20m.
        float headZ = 1.00f;
        float headX = 0f;
        float housingW = 0.24f;
        float housingD = 0.18f;
        float housingH = 0.30f;

        // Backplate (unifies the three housings, Art Deco slab).
        // Kept slightly behind housing backs to avoid z-fighting.
        Box(new Vector3(headX, 3.72f, headZ - 0.14f), new Vector3(0.33f, 0.62f, 0.04f), ink2);
        // Deco top crown on backplate.
        Box(new Vector3(headX, 4.40f, headZ - 0.14f), new Vector3(0.22f, 0.05f, 0.05f), brassDim);
        Box(new Vector3(headX, 4.48f, headZ - 0.14f), new Vector3(0.10f, 0.04f, 0.04f), brass);

        // Three housings stacked top-to-bottom. Middle is the steady amber intersection lamp.
        float[] centersY = { 4.16f, 3.72f, 3.28f };
        Color[] lensColors = { lensOff, amber, lensOff2 };
        Color[] lensHot = { new Color(0.34f, 0.28f, 0.22f), amberHot, new Color(0.30f, 0.24f, 0.20f) };
        for (int i = 0; i < 3; i++)
        {
            float cy = centersY[i];
            // Dark housing body.
            Box(new Vector3(headX, cy, headZ), new Vector3(housingW, housingH * 0.5f, housingD * 0.5f), housing);
            // Thin brass frame around front face (slightly proud to avoid z-fighting).
            Box(new Vector3(headX, cy, headZ + housingD * 0.5f + 0.015f), new Vector3(housingW + 0.02f, housingH * 0.5f + 0.02f, 0.012f), brassDim);

            // Lens (clear dark housing feel: inset glowing/colored panel).
            float lensW = housingW * 0.62f;
            float lensH = housingH * 0.36f;
            float lensZ = headZ + housingD * 0.5f + 0.035f;
            // Outer lens ring
            Quad(st,
                new Vector3(headX - lensW - 0.02f, cy - lensH - 0.02f, lensZ),
                new Vector3(headX - lensW - 0.02f, cy + lensH + 0.02f, lensZ),
                new Vector3(headX + lensW + 0.02f, cy + lensH + 0.02f, lensZ),
                new Vector3(headX + lensW + 0.02f, cy - lensH - 0.02f, lensZ),
                housingLite, housingLite, housingLite, housingLite);
            // Lens face with a mild vertical gradient so it reads as a lamp.
            Color lc = lensColors[i];
            Color lh = lensHot[i];
            Quad(st,
                new Vector3(headX - lensW, cy - lensH, lensZ + 0.005f),
                new Vector3(headX - lensW, cy + lensH, lensZ + 0.005f),
                new Vector3(headX + lensW, cy + lensH, lensZ + 0.005f),
                new Vector3(headX + lensW, cy - lensH, lensZ + 0.005f),
                lc, lh, lh, lc);

            // Visor hood: top shade projecting forward over lens (sculptural, not a functional claim).
            float visorTop = cy + housingH * 0.5f + 0.02f;
            float visorBot = cy + lensH * 0.15f;
            float visorBackZ = headZ + housingD * 0.5f + 0.028f;
            float visorFrontZ = headZ + housingD * 0.5f + 0.20f; // max reach contributes to ~1.29m total (within 1.3m limit)
            float vw = housingW + 0.06f;
            // visor top plate
            Quad1(st,
                new Vector3(headX - vw, visorTop, visorBackZ),
                new Vector3(headX - vw, visorTop, visorFrontZ),
                new Vector3(headX + vw, visorTop, visorFrontZ),
                new Vector3(headX + vw, visorTop, visorBackZ), visor);
            // visor underside
            Quad1(st,
                new Vector3(headX - vw, visorBot, visorFrontZ),
                new Vector3(headX - vw, visorBot, visorBackZ),
                new Vector3(headX + vw, visorBot, visorBackZ),
                new Vector3(headX + vw, visorBot, visorFrontZ), T(visor, 0.75f));
            // visor front lip
            Quad1(st,
                new Vector3(headX - vw, visorBot, visorFrontZ),
                new Vector3(headX + vw, visorBot, visorFrontZ),
                new Vector3(headX + vw, visorTop, visorFrontZ),
                new Vector3(headX - vw, visorTop, visorFrontZ), T(visor, 1.1f));
            // visor sides
            Quad1(st,
                new Vector3(headX - vw, visorBot, visorBackZ),
                new Vector3(headX - vw, visorBot, visorFrontZ),
                new Vector3(headX - vw, visorTop, visorFrontZ),
                new Vector3(headX - vw, visorTop, visorBackZ), T(visor, 0.85f));
            Quad1(st,
                new Vector3(headX + vw, visorBot, visorFrontZ),
                new Vector3(headX + vw, visorBot, visorBackZ),
                new Vector3(headX + vw, visorTop, visorBackZ),
                new Vector3(headX + vw, visorTop, visorFrontZ), T(visor, 0.95f));

            // Small side bolts / deco studs (cheap readability at distance).
            float boltZ = headZ + housingD * 0.5f - 0.02f;
            Quad1(st,
                new Vector3(headX - housingW - 0.035f, cy - 0.03f, boltZ),
                new Vector3(headX - housingW - 0.035f, cy + 0.03f, boltZ),
                new Vector3(headX - housingW - 0.005f, cy + 0.03f, boltZ),
                new Vector3(headX - housingW - 0.005f, cy - 0.03f, boltZ), brass);
            Quad1(st,
                new Vector3(headX + housingW + 0.005f, cy - 0.03f, boltZ),
                new Vector3(headX + housingW + 0.005f, cy + 0.03f, boltZ),
                new Vector3(headX + housingW + 0.035f, cy + 0.03f, boltZ),
                new Vector3(headX + housingW + 0.035f, cy - 0.03f, boltZ), brass);
        }

        // --- Cool small pedestrian sign (decorative, not a functional signal) ---
        // Mounted on the pole facing +Z, small and below the main head.
        float signY = 2.05f;
        float signZ = 0.18f; // on the pole/front of pole area
        float signW = 0.16f;
        float signH = 0.22f;
        // sign plate
        Quad(st,
            new Vector3(-signW, signY - signH, signZ),
            new Vector3(-signW, signY + signH, signZ),
            new Vector3(signW, signY + signH, signZ),
            new Vector3(signW, signY - signH, signZ),
            signCoolDark, T(signCoolDark, 1.15f), T(signCoolDark, 1.15f), signCoolDark);
        // cool border
        Quad(st,
            new Vector3(-signW - 0.02f, signY - signH - 0.02f, signZ - 0.01f),
            new Vector3(-signW - 0.02f, signY + signH + 0.02f, signZ - 0.01f),
            new Vector3(signW + 0.02f, signY + signH + 0.02f, signZ - 0.01f),
            new Vector3(signW + 0.02f, signY - signH - 0.02f, signZ - 0.01f),
            T(signCool, 0.55f), signCool, signCool, T(signCool, 0.55f));
        // abstract pedestrian symbol: head + body + leg stride (simple blocks, readable at distance)
        Quad1(st,
            new Vector3(-0.03f, signY + 0.09f, signZ + 0.005f),
            new Vector3(-0.03f, signY + 0.15f, signZ + 0.005f),
            new Vector3(0.03f, signY + 0.15f, signZ + 0.005f),
            new Vector3(0.03f, signY + 0.09f, signZ + 0.005f), signFig); // head
        Quad1(st,
            new Vector3(-0.04f, signY - 0.03f, signZ + 0.005f),
            new Vector3(-0.04f, signY + 0.08f, signZ + 0.005f),
            new Vector3(0.04f, signY + 0.08f, signZ + 0.005f),
            new Vector3(0.04f, signY - 0.03f, signZ + 0.005f), signFig); // torso
        Quad1(st,
            new Vector3(-0.09f, signY - 0.17f, signZ + 0.005f),
            new Vector3(-0.02f, signY - 0.02f, signZ + 0.005f),
            new Vector3(0.02f, signY - 0.02f, signZ + 0.005f),
            new Vector3(-0.04f, signY - 0.17f, signZ + 0.005f), signFig); // left leg
        Quad1(st,
            new Vector3(0.04f, signY - 0.17f, signZ + 0.005f),
            new Vector3(-0.02f, signY - 0.02f, signZ + 0.005f),
            new Vector3(0.02f, signY - 0.02f, signZ + 0.005f),
            new Vector3(0.09f, signY - 0.17f, signZ + 0.005f), signFig); // right leg
        // small sign bracket
        Box(new Vector3(0f, signY, 0.11f), new Vector3(0.025f, 0.025f, 0.07f), bronze);

        st.Index();
        return st.Commit();
    }
}
