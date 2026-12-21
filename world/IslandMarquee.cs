using Godot;

internal static class IslandMarquee
{
    // "SUNSET" roadside marquee: turquoise retro frame, golden striped sunset disc,
    // curving palm silhouette, hot-pink heavy block letters. Centered at X=0/Z=0,
    // floor at Y=0, 7m wide x 7m high, two poles on mid-century fins. Faces -Z.
    // One unshaded, double-sided, vertex-color surface. Under 620 triangles.
    internal static ArrayMesh Build()
    {
        Color teal = new(0.10f, 0.78f, 0.80f);
        Color tealDark = new(0.04f, 0.50f, 0.56f);
        Color tealDeep = new(0.03f, 0.36f, 0.42f);
        Color tealLite = new(0.48f, 0.92f, 0.90f);
        Color cream = new(0.98f, 0.95f, 0.88f);
        Color creamDark = new(0.86f, 0.80f, 0.72f);
        Color pink = new(1.00f, 0.18f, 0.58f);
        Color pinkLite = new(1.00f, 0.42f, 0.72f);
        Color pinkDark = new(0.82f, 0.10f, 0.42f);
        Color gold = new(1.00f, 0.84f, 0.20f);
        Color goldOrange = new(1.00f, 0.58f, 0.14f);
        Color goldDeep = new(0.96f, 0.42f, 0.10f);
        Color palm = new(0.06f, 0.16f, 0.20f);
        Color palmLite = new(0.10f, 0.28f, 0.28f);

        using var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        static void Tri(SurfaceTool s, Vector3 a, Vector3 b, Vector3 c, Color ca, Color cb, Color cc)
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

        static void Quad1(SurfaceTool s, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col)
            => Quad(s, a, b, c, d, col, col, col, col);

        // Slight backward tilt: top of sign sits a bit more +Z than bottom.
        static float Bz(float y) => -0.18f + (y - 4.2f) * 0.05f;
        static Vector3 P(float x, float y, float zOff = 0f) => new(x, y, Bz(y) + zOff);

        // --- Mid-century fins / base (elevated on angled fins) ---
        void Leg(Vector3 a, Vector3 b, float hw, float hd, Color cSide, Color cFront)
        {
            Vector3 along = b - a;
            if (along.LengthSquared() < 0.0001f)
                return;
            Vector3 dir = along.Normalized();
            Vector3 right = dir.Cross(Vector3.Forward).Normalized();
            if (right.LengthSquared() < 0.0001f)
                right = Vector3.Right;
            Vector3 fwd = right.Cross(dir).Normalized() * hd;
            Vector3 rr = right * hw;
            Vector3 a0 = a - rr - fwd; Vector3 a1 = a + rr - fwd;
            Vector3 a2 = a + rr + fwd; Vector3 a3 = a - rr + fwd;
            Vector3 b0 = b - rr - fwd; Vector3 b1 = b + rr - fwd;
            Vector3 b2 = b + rr + fwd; Vector3 b3 = b - rr + fwd;
            Quad1(st, a0, b0, b1, a1, cFront); // front (-Z)
            Quad1(st, a2, b2, b3, a3, cSide);  // back (+Z)
            Quad1(st, a3, b3, b0, a0, cSide);  // left
            Quad1(st, a1, b1, b2, a2, cFront); // right
        }

        // Left fin pair (V)
        Leg(new Vector3(-2.85f, 0.00f, -0.55f), new Vector3(-2.25f, 1.15f, -0.10f), 0.10f, 0.05f, creamDark, cream);
        Leg(new Vector3(-1.55f, 0.00f, -0.55f), new Vector3(-2.15f, 1.15f, -0.10f), 0.10f, 0.05f, creamDark, cream);
        // Right fin pair (V)
        Leg(new Vector3(1.55f, 0.00f, -0.55f), new Vector3(2.15f, 1.15f, -0.10f), 0.10f, 0.05f, creamDark, cream);
        Leg(new Vector3(2.85f, 0.00f, -0.55f), new Vector3(2.25f, 1.15f, -0.10f), 0.10f, 0.05f, creamDark, cream);
        // Back braces for depth
        Leg(new Vector3(-2.85f, 0.00f, 0.45f), new Vector3(-2.25f, 1.15f, 0.10f), 0.08f, 0.04f, creamDark, creamDark);
        Leg(new Vector3(-1.55f, 0.00f, 0.45f), new Vector3(-2.15f, 1.15f, 0.10f), 0.08f, 0.04f, creamDark, creamDark);
        Leg(new Vector3(1.55f, 0.00f, 0.45f), new Vector3(2.15f, 1.15f, 0.10f), 0.08f, 0.04f, creamDark, creamDark);
        Leg(new Vector3(2.85f, 0.00f, 0.45f), new Vector3(2.25f, 1.15f, 0.10f), 0.08f, 0.04f, creamDark, creamDark);

        // Fin cross caps (turquoise)
        Quad1(st, new Vector3(-2.45f, 1.05f, -0.18f), new Vector3(-1.95f, 1.05f, -0.18f),
            new Vector3(-2.05f, 1.28f, -0.14f), new Vector3(-2.35f, 1.28f, -0.14f), teal);
        Quad1(st, new Vector3(1.95f, 1.05f, -0.18f), new Vector3(2.45f, 1.05f, -0.18f),
            new Vector3(2.35f, 1.28f, -0.14f), new Vector3(2.05f, 1.28f, -0.14f), teal);

        // --- Two poles ---
        void Pole(float cx)
        {
            float hw = 0.11f;
            float hd = 0.09f;
            float y0 = 1.10f;
            float y1 = 5.65f;
            float zc = -0.02f;
            Quad(st, new Vector3(cx - hw, y0, zc - hd), new Vector3(cx - hw, y1, zc - hd),
                new Vector3(cx + hw, y1, zc - hd), new Vector3(cx + hw, y0, zc - hd),
                tealDark, teal, teal, tealDark);
            Quad(st, new Vector3(cx + hw, y0, zc + hd), new Vector3(cx + hw, y1, zc + hd),
                new Vector3(cx - hw, y1, zc + hd), new Vector3(cx - hw, y0, zc + hd),
                tealDeep, tealDark, tealDark, tealDeep);
            Quad(st, new Vector3(cx - hw, y0, zc + hd), new Vector3(cx - hw, y1, zc + hd),
                new Vector3(cx - hw, y1, zc - hd), new Vector3(cx - hw, y0, zc - hd),
                tealDeep, tealDark, tealDark, tealDeep);
            Quad(st, new Vector3(cx + hw, y0, zc - hd), new Vector3(cx + hw, y1, zc - hd),
                new Vector3(cx + hw, y1, zc + hd), new Vector3(cx + hw, y0, zc + hd),
                tealDark, teal, teal, tealDark);
        }
        Pole(-2.20f);
        Pole(2.20f);

        // --- Signboard (angled, faces -Z) ---
        float bx0 = -3.45f, bx1 = 3.45f;
        float by0 = 2.95f, by1 = 5.55f;
        float frontOff = -0.10f;
        float backOff = 0.10f;

        // Front face (turquoise field)
        Quad(st, P(bx0, by0, frontOff), P(bx0, by1, frontOff),
            P(bx1, by1, frontOff), P(bx1, by0, frontOff),
            tealDark, teal, teal, tealDark);
        // Back face
        Quad(st, P(bx1, by0, backOff), P(bx1, by1, backOff),
            P(bx0, by1, backOff), P(bx0, by0, backOff),
            tealDeep, tealDeep, tealDark, tealDark);
        // Edges
        Quad1(st, P(bx0, by1, frontOff), P(bx0, by1, backOff), P(bx1, by1, backOff), P(bx1, by1, frontOff), tealLite);
        Quad1(st, P(bx0, by0, backOff), P(bx0, by0, frontOff), P(bx1, by0, frontOff), P(bx1, by0, backOff), tealDeep);
        Quad1(st, P(bx0, by0, backOff), P(bx0, by1, backOff), P(bx0, by1, frontOff), P(bx0, by0, frontOff), tealDark);
        Quad1(st, P(bx1, by0, frontOff), P(bx1, by1, frontOff), P(bx1, by1, backOff), P(bx1, by0, backOff), teal);

        // Dark enamel lets the letters and trim read as neon instead of
        // a solid white board in the shallow sunset light.
        float ix0 = -3.10f, ix1 = 3.10f, iy0 = 3.25f, iy1 = 5.20f;
        float pz = frontOff - 0.02f;
        Quad(st,
            P(ix0, iy0, pz), P(ix0, iy1, pz), P(ix1, iy1, pz), P(ix1, iy0, pz),
            new Color("251938"), new Color("352249"), new Color("44234c"), new Color("291c3e"));

        // Turquoise inner frame strips
        float fz = pz - 0.01f;
        void FrameStrip(float ax, float ay, float bxx, float byy, Color c)
        {
            Quad1(st, P(ax, ay, fz), P(ax, byy, fz), P(bxx, byy, fz), P(bxx, ay, fz), c);
        }
        FrameStrip(ix0, iy0, ix1, iy0 + 0.12f, tealDark);       // bottom
        FrameStrip(ix0, iy1 - 0.12f, ix1, iy1, tealLite);       // top
        FrameStrip(ix0, iy0, ix0 + 0.12f, iy1, tealDark);       // left
        FrameStrip(ix1 - 0.12f, iy0, ix1, iy1, teal);           // right

        // --- Sunset disc (golden striped) atop the frame ---
        float dcx = 0.0f;
        float dcy = 5.95f;
        float dr = 0.86f;
        float dz = frontOff - 0.03f;
        // Build disc as horizontal bands clipped to circle (6 bands = 12 tris).
        int bands = 6;
        for (int i = 0; i < bands; i++)
        {
            float t0 = -1.0f + 2.0f * i / bands;
            float t1 = -1.0f + 2.0f * (i + 1) / bands;
            float y0d = dcy + t0 * dr;
            float y1d = dcy + t1 * dr;
            // half-widths at band edges (circle equation)
            float w0 = dr * Mathf.Sqrt(Mathf.Max(0f, 1.0f - t0 * t0));
            float w1 = dr * Mathf.Sqrt(Mathf.Max(0f, 1.0f - t1 * t1));
            // Stripe colors: golden / orange alternating
            Color c0;
            Color c1;
            if (i == 0 || i == 5) { c0 = goldDeep; c1 = goldOrange; }
            else if (i == 1 || i == 4) { c0 = goldOrange; c1 = gold; }
            else { c0 = gold; c1 = gold; }
            // Slight horizontal gradient for warmth
            Color cl0 = c0;
            Color cr0 = c0 * new Color(1.0f, 0.95f, 0.90f);
            Color cl1 = c1;
            Color cr1 = c1 * new Color(1.0f, 0.95f, 0.90f);
            Quad(st,
                P(dcx - w0, y0d, dz), P(dcx - w1, y1d, dz),
                P(dcx + w1, y1d, dz), P(dcx + w0, y0d, dz),
                cl0, cl1, cr1, cr0);
        }

        // Horizon cut bar across lower third of disc (retro sunset stripe)
        Quad1(st,
            P(-0.72f, 5.62f, dz - 0.01f), P(-0.72f, 5.70f, dz - 0.01f),
            P(0.72f, 5.70f, dz - 0.01f), P(0.72f, 5.62f, dz - 0.01f),
            tealDeep);
        Quad1(st,
            P(-0.52f, 5.46f, dz - 0.01f), P(-0.52f, 5.52f, dz - 0.01f),
            P(0.52f, 5.52f, dz - 0.01f), P(0.52f, 5.46f, dz - 0.01f),
            tealDeep);

        // --- Curving palm silhouette atop frame (in front of disc) ---
        float pzPalm = dz - 0.015f;
        // Trunk
        Quad(st,
            P(-0.07f, 5.20f, pzPalm), P(-0.12f, 5.82f, pzPalm),
            P(0.02f, 5.84f, pzPalm), P(0.07f, 5.20f, pzPalm),
            palm, palmLite, palmLite, palm);
        // Trunk lean segment
        Quad(st,
            P(-0.02f, 5.78f, pzPalm), P(-0.18f, 6.18f, pzPalm),
            P(-0.06f, 6.22f, pzPalm), P(0.06f, 5.80f, pzPalm),
            palmLite, palm, palm, palmLite);

        // Fronds (5) - each a curved leaf made of 2 quads
        void Frond(float ox, float oy, float tx, float ty, float mx, float my, float hw0, Color cA, Color cB)
        {
            Vector3 o = P(ox, oy, pzPalm);
            Vector3 m = P(mx, my, pzPalm);
            Vector3 tip = P(tx, ty, pzPalm);
            Vector3 dir0 = m - o;
            float len0 = dir0.Length();
            if (len0 < 0.001f)
                return;
            dir0 /= len0;
            Vector3 perp0 = new(-dir0.Y, dir0.X, 0f);
            Quad(st,
                o - perp0 * (hw0 * 0.35f), m - perp0 * hw0,
                m + perp0 * hw0, o + perp0 * (hw0 * 0.35f),
                cA, cB, cB, cA);
            Tri(st, m - perp0 * hw0, tip, m + perp0 * hw0, cB, cB, cB);
        }

        // Crown point
        float cxp = -0.12f;
        float cyp = 6.18f;
        // Left drooping frond
        Frond(cxp, cyp, -1.15f, 5.78f, -0.72f, 6.18f, 0.09f, palm, palmLite);
        // Upper-left frond
        Frond(cxp, cyp, -0.78f, 6.68f, -0.52f, 6.48f, 0.08f, palmLite, palm);
        // Top frond
        Frond(cxp, cyp, -0.05f, 6.95f, -0.10f, 6.58f, 0.07f, palm, palmLite);
        // Upper-right frond
        Frond(cxp, cyp, 0.62f, 6.62f, 0.30f, 6.46f, 0.08f, palmLite, palm);
        // Right drooping frond
        Frond(cxp, cyp, 0.95f, 5.86f, 0.52f, 6.18f, 0.09f, palm, palmLite);

        // --- Hot pink heavy block letters: SUNSET ---
        float lz = fz - 0.015f;
        float letterTop = 4.95f;
        float letterBot = 3.70f;
        float lh = letterTop - letterBot; // 1.25
        float lw = 0.72f;
        float gap = 0.14f;
        float stroke = 0.20f;
        float totalW = 6 * lw + 5 * gap;
        float startX = -totalW * 0.5f;

        bool mirrorX = true; // this face is read from -Z, so its layout is mirrored
        void LR(float x, float y, float w, float h)
        {
            // Hot pink rect with slight vertical gradient for glam/legibility.
            float x0 = mirrorX ? -x - w : x;
            float x1 = x0 + w;
            float lowerLean = (y - letterBot) * (mirrorX ? -.09f : .09f);
            float upperLean = (y + h - letterBot) * (mirrorX ? -.09f : .09f);
            Color tube = mirrorX ? new Color("ff81bd") : new Color("e94894");
            Color glow = mirrorX ? new Color("fff1ce") : new Color("ff95bb");
            Quad(st,
                P(x0 + lowerLean, y, lz), P(x0 + upperLean, y + h, lz),
                P(x1 + upperLean, y + h, lz), P(x1 + lowerLean, y, lz),
                tube, glow, glow, tube);
        }

        void LetterS(float ox)
        {
            float x0 = ox;
            float x1 = ox + lw;
            float y0 = letterBot;
            float y1 = letterTop;
            float mid = y0 + lh * 0.5f;
            float t = stroke;
            LR(x0, y1 - t, lw, t);               // top
            LR(x0, mid - t * 0.5f, lw, t);       // middle
            LR(x0, y0, lw, t);                    // bottom
            LR(x0, mid - t * 0.5f, t, (y1 - t) - (mid - t * 0.5f)); // left upper
            LR(x1 - t, y0 + t, t, (mid - t * 0.5f) - (y0 + t));     // right lower
        }

        void LetterU(float ox)
        {
            float x0 = ox;
            float x1 = ox + lw;
            float y0 = letterBot;
            float y1 = letterTop;
            float t = stroke;
            LR(x0, y0 + t, t, (y1 - (y0 + t)));   // left
            LR(x0, y0, lw, t);                     // bottom
            LR(x1 - t, y0 + t, t, (y1 - (y0 + t))); // right
        }

        void LetterN(float ox)
        {
            float x0 = ox;
            float x1 = ox + lw;
            float y0 = letterBot;
            float y1 = letterTop;
            float t = stroke;
            LR(x0, y0, t, lh);                    // left
            LR(x1 - t, y0, t, lh);                // right
            // Diagonal: approximate with 3 stepped quads for a heavy block look
            float innerH = lh - t * 0.5f;
            float stepH = innerH / 3f;
            float innerW = (lw - 2f * t);
            for (int i = 0; i < 3; i++)
            {
                float sy = y1 - t * 0.25f - (i + 1) * stepH;
                float sx = x0 + t + i * (innerW / 3f);
                LR(sx, sy, innerW / 3f + 0.06f, stepH + 0.02f);
            }
        }

        void LetterE(float ox)
        {
            float x0 = ox;
            float y0 = letterBot;
            float y1 = letterTop;
            float mid = y0 + lh * 0.5f;
            float t = stroke;
            LR(x0, y0, t, lh);                    // spine
            LR(x0, y1 - t, lw, t);                // top
            LR(x0, mid - t * 0.5f, lw * 0.82f, t); // middle
            LR(x0, y0, lw, t);                    // bottom
        }

        void LetterT(float ox)
        {
            float x0 = ox;
            float y0 = letterBot;
            float y1 = letterTop;
            float t = stroke;
            LR(x0, y1 - t, lw, t);                // top
            LR(x0 + (lw - t) * 0.5f, y0, t, lh - t); // stem
        }

        void Word()
        {
            float cx = startX;
            LetterS(cx); cx += lw + gap;
            LetterU(cx); cx += lw + gap;
            LetterN(cx); cx += lw + gap;
            LetterS(cx); cx += lw + gap;
            LetterE(cx); cx += lw + gap;
            LetterT(cx);
        }
        Word();

        // --- Small star/spark accents on frame (glam detail, cheap) ---
        void Spark(float sx, float sy, float s)
        {
            Color sc = new(1.0f, 0.98f, 0.72f);
            Quad1(st, P(sx - s, sy, fz - 0.01f), P(sx, sy + s, fz - 0.01f),
                P(sx + s, sy, fz - 0.01f), P(sx, sy - s, fz - 0.01f), sc);
        }
        Spark(-2.75f, 5.00f, 0.07f);
        Spark(2.75f, 5.00f, 0.07f);
        Spark(-2.75f, 3.45f, 0.06f);
        Spark(2.75f, 3.45f, 0.06f);

        // --- Reverse face: opaque backing and correctly oriented lettering ---
        // Seen from +Z, X runs the other way; give that side its own cream
        // panel, frame and unmirrored word so it never reads as a mirror image.
        float bzPanel = backOff + 0.02f;
        float bzInner = bzPanel + 0.005f;
        float bzFrame = bzInner + 0.01f;
        float bzLetters = bzFrame + 0.015f;
        // Opaque backing across the whole board, then the cream inner panel.
        Quad1(st, P(bx1, by0, bzPanel), P(bx1, by1, bzPanel),
            P(bx0, by1, bzPanel), P(bx0, by0, bzPanel), tealDeep);
        Quad(st,
            P(ix1, iy0, bzInner), P(ix1, iy1, bzInner),
            P(ix0, iy1, bzInner), P(ix0, iy0, bzInner),
            new Color("251938"), new Color("352249"), new Color("44234c"), new Color("291c3e"));
        Quad1(st, P(ix0, iy0, bzFrame), P(ix0, iy0 + 0.12f, bzFrame),
            P(ix1, iy0 + 0.12f, bzFrame), P(ix1, iy0, bzFrame), tealDark);
        Quad1(st, P(ix0, iy1 - 0.12f, bzFrame), P(ix0, iy1, bzFrame),
            P(ix1, iy1, bzFrame), P(ix1, iy1 - 0.12f, bzFrame), tealLite);
        Quad1(st, P(ix0, iy0, bzFrame), P(ix0, iy1, bzFrame),
            P(ix0 + 0.12f, iy1, bzFrame), P(ix0 + 0.12f, iy0, bzFrame), tealDark);
        Quad1(st, P(ix1 - 0.12f, iy0, bzFrame), P(ix1 - 0.12f, iy1, bzFrame),
            P(ix1, iy1, bzFrame), P(ix1, iy0, bzFrame), teal);

        mirrorX = false;
        lz = bzLetters;
        Word();

        st.Index();
        return st.Commit();
    }
}
