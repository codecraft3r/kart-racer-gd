using Godot;

/// <summary>
/// Iconic South Beach surf-rescue stand: a pastel pink cabin under a turquoise
/// hip roof, raised on braced stilts with stairs down the front (-Z), a tall
/// pennant and a white lifeguard cross. Centered on X/Z with the sand at y=0,
/// inside a 3.8 x 5.9 x 6.8 m envelope (224 triangles). One indexed
/// vertex-color surface; the pennant alone uses half alpha as a fabric tag.
/// </summary>
internal static class LifeguardTower
{
    internal static ArrayMesh Build()
    {
        // Miami pastels: flamingo pink cabin, turquoise trim/roof, cream timber.
        Color pink = new(0.99f, 0.55f, 0.69f);
        Color pinkLite = new(1.00f, 0.74f, 0.83f);
        Color pinkDeep = new(0.88f, 0.32f, 0.52f);
        Color turq = new(0.22f, 0.86f, 0.82f);
        Color turqLite = new(0.56f, 0.97f, 0.93f);
        Color turqDeep = new(0.05f, 0.47f, 0.52f);
        Color cream = new(0.98f, 0.95f, 0.86f);
        Color white = new(0.98f, 0.98f, 0.96f);
        Color glass = new(0.06f, 0.20f, 0.28f);
        Color glassLite = new(0.16f, 0.46f, 0.54f);
        Color coral = new(0.98f, 0.30f, 0.34f, .5f);
        Color ink = new(0.10f, 0.09f, 0.18f);

        using var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Unshaded material: bake a sun-from-front-right shading into vertex colors.
        static Color Tone(Color c, float k) => new(
            Mathf.Min(1f, c.R * k),
            Mathf.Min(1f, c.G * k),
            Mathf.Min(1f, c.B * k), c.A);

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

        static void Quad1(SurfaceTool s, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col)
            => Quad(s, a, b, c, d, col, col, col, col);

        // Flat ribbon between two points in a vertical XY plane (z fixed).
        static void BraceXY(SurfaceTool s, float x0, float y0, float x1, float y1,
            float z, float width, Color col)
        {
            Vector2 dir = new Vector2(x1 - x0, y1 - y0).Normalized();
            Vector2 off = new Vector2(-dir.Y, dir.X) * (width * 0.5f);
            Quad1(s,
                new Vector3(x0 - off.X, y0 - off.Y, z), new Vector3(x1 - off.X, y1 - off.Y, z),
                new Vector3(x1 + off.X, y1 + off.Y, z), new Vector3(x0 + off.X, y0 + off.Y, z),
                col);
        }

        // Same, in the ZY plane (x fixed).
        static void BraceZY(SurfaceTool s, float z0, float y0, float z1, float y1,
            float x, float width, Color col)
        {
            Vector2 dir = new Vector2(z1 - z0, y1 - y0).Normalized();
            Vector2 off = new Vector2(-dir.Y, dir.X) * (width * 0.5f);
            Quad1(s,
                new Vector3(x, y0 - off.Y, z0 - off.X), new Vector3(x, y1 - off.Y, z1 - off.X),
                new Vector3(x, y1 + off.Y, z1 + off.X), new Vector3(x, y0 + off.Y, z0 + off.X),
                col);
        }

        // --- Stilts: four turquoise posts from the sand to the deck ---
        const float stiltX = 1.55f;
        const float stiltZ = 1.20f;
        const float stiltHalf = 0.10f;
        const float deckY0 = 2.30f;
        const float deckY1 = 2.46f;

        for (int ix = -1; ix <= 1; ix += 2)
        for (int iz = -1; iz <= 1; iz += 2)
        {
            float px = ix * stiltX;
            float pz = iz * stiltZ;
            float l = px - stiltHalf, r = px + stiltHalf;
            float f = pz - stiltHalf, b = pz + stiltHalf;
            // No caps: the deck hides the tops, the sand hides the feet.
            Quad1(st, new Vector3(l, 0f, f), new Vector3(l, deckY0, f),
                new Vector3(r, deckY0, f), new Vector3(r, 0f, f), Tone(turq, 0.95f));
            Quad1(st, new Vector3(r, 0f, b), new Vector3(r, deckY0, b),
                new Vector3(l, deckY0, b), new Vector3(l, 0f, b), Tone(turqDeep, 0.90f));
            Quad1(st, new Vector3(l, 0f, b), new Vector3(l, deckY0, b),
                new Vector3(l, deckY0, f), new Vector3(l, 0f, f), Tone(turq, 0.70f));
            Quad1(st, new Vector3(r, 0f, f), new Vector3(r, deckY0, f),
                new Vector3(r, deckY0, b), new Vector3(r, 0f, b), Tone(turq, 0.82f));
        }

        // --- Diagonal cross braces between the stilts ---
        float braceFrontZ = -stiltZ - stiltHalf - 0.015f;
        float braceBackZ = stiltZ + stiltHalf + 0.015f;
        float braceX = stiltX + stiltHalf + 0.015f;
        BraceXY(st, -1.42f, 0.22f, 1.42f, 2.08f, braceFrontZ, 0.10f, Tone(cream, 1.00f));
        BraceXY(st, 1.42f, 0.22f, -1.42f, 2.08f, braceFrontZ, 0.10f, Tone(cream, 0.88f));
        BraceXY(st, -1.42f, 0.22f, 1.42f, 2.08f, braceBackZ, 0.10f, Tone(cream, 0.70f));
        BraceXY(st, 1.42f, 0.22f, -1.42f, 2.08f, braceBackZ, 0.10f, Tone(cream, 0.62f));
        BraceZY(st, -1.08f, 0.22f, 1.08f, 2.08f, braceX, 0.10f, Tone(cream, 0.80f));
        BraceZY(st, 1.08f, 0.22f, -1.08f, 2.08f, braceX, 0.10f, Tone(cream, 0.72f));
        BraceZY(st, -1.08f, 0.22f, 1.08f, 2.08f, -braceX, 0.10f, Tone(cream, 0.72f));
        BraceZY(st, 1.08f, 0.22f, -1.08f, 2.08f, -braceX, 0.10f, Tone(cream, 0.64f));

        // --- Deck slab with a turquoise fascia band ---
        const float deckX = 1.95f;
        const float deckZ = 1.55f;
        Color deckTop = Tone(cream, 1.02f);
        // Top (+Y)
        Quad1(st, new Vector3(-deckX, deckY1, -deckZ), new Vector3(-deckX, deckY1, deckZ),
            new Vector3(deckX, deckY1, deckZ), new Vector3(deckX, deckY1, -deckZ), deckTop);
        // Bottom (-Y)
        Quad1(st, new Vector3(-deckX, deckY0, -deckZ), new Vector3(deckX, deckY0, -deckZ),
            new Vector3(deckX, deckY0, deckZ), new Vector3(-deckX, deckY0, deckZ), Tone(ink, 0.85f));
        // Front (-Z)
        Quad1(st, new Vector3(-deckX, deckY0, -deckZ), new Vector3(-deckX, deckY1, -deckZ),
            new Vector3(deckX, deckY1, -deckZ), new Vector3(deckX, deckY0, -deckZ), Tone(pink, 0.95f));
        // Back (+Z)
        Quad1(st, new Vector3(deckX, deckY0, deckZ), new Vector3(deckX, deckY1, deckZ),
            new Vector3(-deckX, deckY1, deckZ), new Vector3(-deckX, deckY0, deckZ), Tone(pink, 0.68f));
        // Left (-X)
        Quad1(st, new Vector3(-deckX, deckY0, deckZ), new Vector3(-deckX, deckY1, deckZ),
            new Vector3(-deckX, deckY1, -deckZ), new Vector3(-deckX, deckY0, -deckZ), Tone(pink, 0.76f));
        // Right (+X)
        Quad1(st, new Vector3(deckX, deckY0, -deckZ), new Vector3(deckX, deckY1, -deckZ),
            new Vector3(deckX, deckY1, deckZ), new Vector3(deckX, deckY0, deckZ), Tone(pink, 0.86f));

        float fx = deckX + 0.012f, fz = deckZ + 0.012f;
        Quad1(st, new Vector3(-fx, deckY0, -fz), new Vector3(-fx, deckY0 + 0.12f, -fz),
            new Vector3(fx, deckY0 + 0.12f, -fz), new Vector3(fx, deckY0, -fz), Tone(turq, 0.92f));
        Quad1(st, new Vector3(fx, deckY0, fz), new Vector3(fx, deckY0 + 0.12f, fz),
            new Vector3(-fx, deckY0 + 0.12f, fz), new Vector3(-fx, deckY0, fz), Tone(turq, 0.66f));
        Quad1(st, new Vector3(-fx, deckY0, fz), new Vector3(-fx, deckY0 + 0.12f, fz),
            new Vector3(-fx, deckY0 + 0.12f, -fz), new Vector3(-fx, deckY0, -fz), Tone(turq, 0.74f));
        Quad1(st, new Vector3(fx, deckY0, -fz), new Vector3(fx, deckY0 + 0.12f, -fz),
            new Vector3(fx, deckY0 + 0.12f, fz), new Vector3(fx, deckY0, fz), Tone(turq, 0.84f));

        // --- Cabin walls ---
        const float wallX = 1.50f;
        const float wallZ = 1.25f;
        const float wallY0 = deckY1;
        const float wallY1 = 4.30f;

        Quad1(st, new Vector3(-wallX, wallY0, -wallZ), new Vector3(-wallX, wallY1, -wallZ),
            new Vector3(wallX, wallY1, -wallZ), new Vector3(wallX, wallY0, -wallZ), Tone(pinkLite, 0.98f));
        Quad1(st, new Vector3(wallX, wallY0, -wallZ), new Vector3(wallX, wallY1, -wallZ),
            new Vector3(wallX, wallY1, wallZ), new Vector3(wallX, wallY0, wallZ), Tone(pink, 0.88f));
        Quad1(st, new Vector3(wallX, wallY0, wallZ), new Vector3(wallX, wallY1, wallZ),
            new Vector3(-wallX, wallY1, wallZ), new Vector3(-wallX, wallY0, wallZ), Tone(pinkDeep, 0.72f));
        Quad1(st, new Vector3(-wallX, wallY0, wallZ), new Vector3(-wallX, wallY1, wallZ),
            new Vector3(-wallX, wallY1, -wallZ), new Vector3(-wallX, wallY0, -wallZ), Tone(pink, 0.72f));

        // Turquoise sill and eave bands wrap the cabin.
        float bx = wallX + 0.012f, bz = wallZ + 0.012f;
        for (int band = 0; band < 2; band++)
        {
            float y0 = band == 0 ? wallY0 : wallY1 - 0.16f;
            float y1 = y0 + 0.16f;
            Color c = band == 0 ? Tone(turq, 0.92f) : Tone(turq, 0.86f);
            Quad1(st, new Vector3(-bx, y0, -bz), new Vector3(-bx, y1, -bz),
                new Vector3(bx, y1, -bz), new Vector3(bx, y0, -bz), c);
            Quad1(st, new Vector3(bx, y0, bz), new Vector3(bx, y1, bz),
                new Vector3(-bx, y1, bz), new Vector3(-bx, y0, bz), Tone(c, 0.68f));
            Quad1(st, new Vector3(-bx, y0, bz), new Vector3(-bx, y1, bz),
                new Vector3(-bx, y1, -bz), new Vector3(-bx, y0, -bz), Tone(c, 0.76f));
            Quad1(st, new Vector3(bx, y0, -bz), new Vector3(bx, y1, -bz),
                new Vector3(bx, y1, bz), new Vector3(bx, y0, bz), Tone(c, 0.86f));
        }

        // --- Front window: turquoise frame, mullions, shaded glass ---
        float wz = -bz - 0.006f;
        const float winX = 0.80f;
        const float winY0 = 2.86f;
        const float winY1 = 3.72f;
        const float frame = 0.10f;
        Color frameCol = Tone(turq, 0.96f);
        Quad1(st, new Vector3(-winX, winY0, wz), new Vector3(-winX, winY0 + frame, wz),
            new Vector3(winX, winY0 + frame, wz), new Vector3(winX, winY0, wz), frameCol);
        Quad1(st, new Vector3(-winX, winY1 - frame, wz), new Vector3(-winX, winY1, wz),
            new Vector3(winX, winY1, wz), new Vector3(winX, winY1 - frame, wz), Tone(turqLite, 0.95f));
        Quad1(st, new Vector3(-winX, winY0, wz), new Vector3(-winX, winY1, wz),
            new Vector3(-winX + frame, winY1, wz), new Vector3(-winX + frame, winY0, wz), frameCol);
        Quad1(st, new Vector3(winX - frame, winY0, wz), new Vector3(winX - frame, winY1, wz),
            new Vector3(winX, winY1, wz), new Vector3(winX, winY0, wz), Tone(turq, 0.82f));

        float gx = winX - frame, gy0 = winY0 + frame, gy1 = winY1 - frame;
        Quad(st, new Vector3(-gx, gy0, wz), new Vector3(-gx, gy1, wz),
            new Vector3(gx, gy1, wz), new Vector3(gx, gy0, wz),
            glass, glassLite, glassLite, glass);
        Color mull = Tone(cream, 0.92f);
        Quad1(st, new Vector3(-0.025f, gy0, wz - 0.004f), new Vector3(-0.025f, gy1, wz - 0.004f),
            new Vector3(0.025f, gy1, wz - 0.004f), new Vector3(0.025f, gy0, wz - 0.004f), mull);
        Quad1(st, new Vector3(-gx, 3.32f - 0.025f, wz - 0.004f), new Vector3(-gx, 3.32f + 0.025f, wz - 0.004f),
            new Vector3(gx, 3.32f + 0.025f, wz - 0.004f), new Vector3(gx, 3.32f - 0.025f, wz - 0.004f), mull);

        // --- White lifeguard cross above the window ---
        float cz = -bz - 0.012f;
        Quad1(st, new Vector3(-0.065f, 3.80f, cz), new Vector3(-0.065f, 4.14f, cz),
            new Vector3(0.065f, 4.14f, cz), new Vector3(0.065f, 3.80f, cz), Tone(white, 1.00f));
        Quad1(st, new Vector3(-0.22f, 3.93f, cz), new Vector3(-0.22f, 4.05f, cz),
            new Vector3(0.22f, 4.05f, cz), new Vector3(0.22f, 3.93f, cz), Tone(white, 0.92f));

        // --- Side window (-X) and cabin door (+X) ---
        float sx = -bx - 0.006f;
        Quad1(st, new Vector3(sx, 2.88f, -0.14f), new Vector3(sx, 3.66f, -0.14f),
            new Vector3(sx, 3.66f, 0.70f), new Vector3(sx, 2.88f, 0.70f), Tone(turq, 0.90f));
        Quad(st, new Vector3(sx - 0.004f, 2.94f, -0.08f), new Vector3(sx - 0.004f, 3.60f, -0.08f),
            new Vector3(sx - 0.004f, 3.60f, 0.64f), new Vector3(sx - 0.004f, 2.94f, 0.64f),
            glass, glassLite, glassLite, glass);

        float dx = bx + 0.006f;
        Quad1(st, new Vector3(dx, wallY0, 0.30f), new Vector3(dx, 3.58f, 0.30f),
            new Vector3(dx, 3.58f, 1.10f), new Vector3(dx, wallY0, 1.10f), Tone(turq, 0.86f));
        Quad1(st, new Vector3(dx + 0.004f, wallY0, 0.37f), new Vector3(dx + 0.004f, 3.48f, 0.37f),
            new Vector3(dx + 0.004f, 3.48f, 1.03f), new Vector3(dx + 0.004f, wallY0, 1.03f), Tone(pinkDeep, 0.88f));
        Quad1(st, new Vector3(dx + 0.008f, 2.92f, 0.92f), new Vector3(dx + 0.008f, 2.98f, 0.92f),
            new Vector3(dx + 0.008f, 2.98f, 0.98f), new Vector3(dx + 0.008f, 2.92f, 0.98f), Tone(cream, 1.00f));

        // --- Hip roof with wide pastel eaves ---
        const float roofX = 1.88f;
        const float roofZ = 1.60f;
        const float ridgeY = 5.06f;
        const float ridgeX = 0.58f;
        Vector3 rf0 = new(-roofX, wallY1, -roofZ);
        Vector3 rf1 = new(roofX, wallY1, -roofZ);
        Vector3 rb1 = new(roofX, wallY1, roofZ);
        Vector3 rb0 = new(-roofX, wallY1, roofZ);
        Vector3 rr0 = new(-ridgeX, ridgeY, 0f);
        Vector3 rr1 = new(ridgeX, ridgeY, 0f);

        Quad(st, rf0, rf1, rr1, rr0,
            Tone(turq, 0.92f), Tone(turq, 0.92f), Tone(turqLite, 0.98f), Tone(turqLite, 0.98f));
        Quad(st, rb1, rb0, rr0, rr1,
            Tone(turqDeep, 0.90f), Tone(turqDeep, 0.90f), Tone(turq, 0.72f), Tone(turq, 0.72f));
        Tri(st, rf1, rb1, rr1, Tone(turq, 0.88f), Tone(turq, 0.72f), Tone(turqLite, 0.92f));
        Tri(st, rb0, rf0, rr0, Tone(turq, 0.70f), Tone(turq, 0.82f), Tone(turqLite, 0.90f));

        // Ceiling closes the cabin under the roof shell.
        Quad1(st, new Vector3(-roofX, wallY1, -roofZ), new Vector3(roofX, wallY1, -roofZ),
            new Vector3(roofX, wallY1, roofZ), new Vector3(-roofX, wallY1, roofZ), Tone(pinkDeep, 0.62f));

        // Fascia lip hanging below the eaves.
        const float lip = 0.13f;
        Quad1(st, new Vector3(-roofX, wallY1 - lip, -roofZ - 0.02f), new Vector3(-roofX, wallY1, -roofZ - 0.02f),
            new Vector3(roofX, wallY1, -roofZ - 0.02f), new Vector3(roofX, wallY1 - lip, -roofZ - 0.02f), Tone(cream, 0.96f));
        Quad1(st, new Vector3(roofX, wallY1 - lip, roofZ + 0.02f), new Vector3(roofX, wallY1, roofZ + 0.02f),
            new Vector3(-roofX, wallY1, roofZ + 0.02f), new Vector3(-roofX, wallY1 - lip, roofZ + 0.02f), Tone(cream, 0.66f));
        Quad1(st, new Vector3(-roofX - 0.02f, wallY1 - lip, roofZ), new Vector3(-roofX - 0.02f, wallY1, roofZ),
            new Vector3(-roofX - 0.02f, wallY1, -roofZ), new Vector3(-roofX - 0.02f, wallY1 - lip, -roofZ), Tone(cream, 0.74f));
        Quad1(st, new Vector3(roofX + 0.02f, wallY1 - lip, -roofZ), new Vector3(roofX + 0.02f, wallY1, -roofZ),
            new Vector3(roofX + 0.02f, wallY1, roofZ), new Vector3(roofX + 0.02f, wallY1 - lip, roofZ), Tone(cream, 0.84f));

        // --- Flag pole and coral pennant ---
        const float poleTop = 6.72f;
        const float poleHalf = 0.035f;
        const float poleBase = 4.70f;
        Quad1(st, new Vector3(-poleHalf, poleBase, -poleHalf), new Vector3(-poleHalf, poleTop, -poleHalf),
            new Vector3(poleHalf, poleTop, -poleHalf), new Vector3(poleHalf, poleBase, -poleHalf), Tone(cream, 0.96f));
        Quad1(st, new Vector3(poleHalf, poleBase, poleHalf), new Vector3(poleHalf, poleTop, poleHalf),
            new Vector3(-poleHalf, poleTop, poleHalf), new Vector3(-poleHalf, poleBase, poleHalf), Tone(cream, 0.68f));
        Quad1(st, new Vector3(-poleHalf, poleBase, poleHalf), new Vector3(-poleHalf, poleTop, poleHalf),
            new Vector3(-poleHalf, poleTop, -poleHalf), new Vector3(-poleHalf, poleBase, -poleHalf), Tone(cream, 0.76f));
        Quad1(st, new Vector3(poleHalf, poleBase, -poleHalf), new Vector3(poleHalf, poleTop, -poleHalf),
            new Vector3(poleHalf, poleTop, poleHalf), new Vector3(poleHalf, poleBase, poleHalf), Tone(cream, 0.86f));

        Vector3 f0 = new(poleHalf, 6.66f, 0f);
        Vector3 f1 = new(0.52f, 6.58f, -0.07f);
        Vector3 f2 = new(1.00f, 6.63f, 0.03f);
        Vector3 g0 = new(poleHalf, 6.12f, 0f);
        Vector3 g1 = new(0.52f, 6.16f, -0.07f);
        Vector3 g2 = new(1.00f, 6.21f, 0.03f);
        Quad(st, f0, f1, g1, g0, Tone(coral, 1.00f), Tone(coral, 0.96f), Tone(coral, 0.80f), Tone(coral, 0.86f));
        Quad(st, f1, f2, g2, g1, Tone(coral, 0.96f), Tone(coral, 1.00f), Tone(coral, 0.84f), Tone(coral, 0.80f));

        // --- Stairs down the front (-Z), sloped stringers and rails ---
        const int stepCount = 8;
        const float stairHalfW = 0.64f;
        const float stairRun = 0.34f;
        const float stairRise = deckY1 / stepCount;
        float stairFrontZ = -deckZ - stepCount * stairRun;

        float StairY(float z) => Mathf.Clamp(
            deckY1 * (z - stairFrontZ) / (-deckZ - stairFrontZ), 0f, deckY1);

        for (int i = 0; i < stepCount; i++)
        {
            float zBack = -deckZ - i * stairRun;
            float zFront = zBack - stairRun;
            float yTop = deckY1 - i * stairRise;
            float yBot = yTop - stairRise;
            // Tread (+Y)
            Quad1(st, new Vector3(-stairHalfW, yTop, zFront), new Vector3(-stairHalfW, yTop, zBack),
                new Vector3(stairHalfW, yTop, zBack), new Vector3(stairHalfW, yTop, zFront),
                Tone(cream, 1.00f - i * 0.012f));
            // Riser (-Z)
            Quad1(st, new Vector3(-stairHalfW, yBot, zFront), new Vector3(-stairHalfW, yTop, zFront),
                new Vector3(stairHalfW, yTop, zFront), new Vector3(stairHalfW, yBot, zFront),
                Tone(pink, 0.94f - i * 0.015f));
        }

        // Sloped side stringers.
        for (int s = -1; s <= 1; s += 2)
        {
            float x = s * (stairHalfW + 0.03f);
            Color sc = s < 0 ? Tone(turq, 0.76f) : Tone(turq, 0.90f);
            Quad1(st, new Vector3(x, 0.14f, stairFrontZ), new Vector3(x, deckY1, -deckZ),
                new Vector3(x, deckY1 - 0.14f, -deckZ), new Vector3(x, 0f, stairFrontZ), sc);
        }

        // Railing posts and handrails.
        const float railH = 0.86f;
        float[] railZ = { -deckZ - 0.12f, -deckZ - 1.36f, -deckZ - 2.60f };
        for (int s = -1; s <= 1; s += 2)
        {
            float x = s * (stairHalfW + 0.10f);
            Color postCol = s < 0 ? Tone(turq, 0.74f) : Tone(turq, 0.90f);
            for (int p = 0; p < railZ.Length; p++)
            {
                float z = railZ[p];
                float ground = StairY(z);
                Quad1(st, new Vector3(x, ground, z - 0.035f), new Vector3(x, ground + railH, z - 0.035f),
                    new Vector3(x, ground + railH, z + 0.035f), new Vector3(x, ground, z + 0.035f), postCol);
            }
            BraceZY(st, railZ[0], StairY(railZ[0]) + railH, railZ[^1], StairY(railZ[^1]) + railH,
                x, 0.08f, s < 0 ? Tone(turq, 0.80f) : Tone(turqLite, 0.95f));
        }

        // --- Deck guard rails beside the stair opening ---
        float railTop = deckY1 + 0.90f;
        for (int s = -1; s <= 1; s += 2)
        {
            float x0 = s * 0.86f;
            float x1 = s * 1.93f;
            float z = -deckZ - 0.02f;
            Color railCol = s < 0 ? Tone(turq, 0.80f) : Tone(turqLite, 0.95f);
            Quad1(st, new Vector3(x0, railTop, z), new Vector3(x0, railTop + 0.07f, z),
                new Vector3(x1, railTop + 0.07f, z), new Vector3(x1, railTop, z), railCol);
            for (int p = 0; p < 2; p++)
            {
                float x = p == 0 ? x0 : x1;
                Quad1(st, new Vector3(x - 0.035f, deckY1, z), new Vector3(x - 0.035f, railTop, z),
                    new Vector3(x + 0.035f, railTop, z), new Vector3(x + 0.035f, deckY1, z), Tone(railCol, 0.90f));
            }
        }
        for (int s = -1; s <= 1; s += 2)
        {
            float x = s * (deckX + 0.02f);
            Color railCol = s < 0 ? Tone(turq, 0.78f) : Tone(turqLite, 0.92f);
            Quad1(st, new Vector3(x, railTop, -deckZ), new Vector3(x, railTop + 0.07f, -deckZ),
                new Vector3(x, railTop + 0.07f, deckZ), new Vector3(x, railTop, deckZ), railCol);
            for (int p = 0; p < 2; p++)
            {
                float z = p == 0 ? -deckZ : deckZ;
                Quad1(st, new Vector3(x, deckY1, z - 0.035f), new Vector3(x, railTop, z - 0.035f),
                    new Vector3(x, railTop, z + 0.035f), new Vector3(x, deckY1, z + 0.035f), Tone(railCol, 0.90f));
            }
        }

        st.Index();
        return st.Commit();
    }
}
