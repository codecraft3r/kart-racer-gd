using Godot;

internal static class BeachClub
{
    // South Beach parasol + pair of sling chairs on sand, centered at (0,0,0).
    // Footprint ~4.8m (X) x 4.0m (Z), height ~2.6m, chairs face local -Z.
    // Single unshaded vertex-color double-sided surface (caller supplies material).
    internal static ArrayMesh Build()
    {
        // Palette: warm sand, ocean-tinted shadows, white pole, hot pink / peach canopy,
        // citrus and deep-blue chair fabrics for readable chase-camera color blocks.
        Color sand = new(0.94f, 0.84f, 0.66f);
        Color sandWarm = new(0.90f, 0.76f, 0.58f);
        Color shadow = new(0.30f, 0.34f, 0.46f);
        Color shadowSoft = new(0.40f, 0.44f, 0.52f);
        Color pole = new(0.96f, 0.94f, 0.92f);
        Color poleShade = new(0.82f, 0.78f, 0.80f);
        Color pink = new(0.98f, 0.28f, 0.56f);
        Color pinkLight = new(1.0f, 0.52f, 0.72f);
        Color peach = new(1.0f, 0.78f, 0.62f);
        Color peachLight = new(1.0f, 0.90f, 0.80f);
        Color finial = new(1.0f, 0.92f, 0.45f);
        Color wood = new(0.72f, 0.52f, 0.36f);
        Color woodDark = new(0.46f, 0.32f, 0.24f);
        // Citrus chair (lemon/lime punch) + ocean chair (deep blue / aqua).
        Color citrus = new(0.96f, 0.86f, 0.24f);
        Color citrusLight = new(1.0f, 0.96f, 0.62f);
        Color citrusStripe = new(0.72f, 0.90f, 0.34f);
        Color deepBlue = new(0.12f, 0.34f, 0.78f);
        Color deepBlueLight = new(0.28f, 0.56f, 0.92f);
        Color aquaStripe = new(0.52f, 0.90f, 0.92f);
        Color towelCitrus = new(1.0f, 0.90f, 0.30f);
        Color towelCitrusFold = new(0.92f, 0.78f, 0.18f);

        using var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        static void Quad(SurfaceTool s, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Color ca, Color cb, Color cc, Color cd)
        {
            s.SetColor(ca); s.AddVertex(a);
            s.SetColor(cb); s.AddVertex(b);
            s.SetColor(cc); s.AddVertex(c);
            s.SetColor(ca); s.AddVertex(a);
            s.SetColor(cc); s.AddVertex(c);
            s.SetColor(cd); s.AddVertex(d);
        }

        static void Quad1(SurfaceTool s, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col)
            => Quad(s, a, b, c, d, col, col, col, col);

        static void Tri(SurfaceTool s, Vector3 a, Vector3 b, Vector3 c, Color ca, Color cb, Color cc)
        {
            s.SetColor(ca); s.AddVertex(a);
            s.SetColor(cb); s.AddVertex(b);
            s.SetColor(cc); s.AddVertex(c);
        }

        // --- Sand base (slight gradient) ---
        Quad(st,
            new Vector3(-2.4f, 0.01f, -2.0f), new Vector3(-2.4f, 0.01f, 2.0f),
            new Vector3(2.4f, 0.01f, 2.0f), new Vector3(2.4f, 0.01f, -2.0f),
            sandWarm, sand, sand, sandWarm);

        // --- Fake shadows (slightly above sand, cool to match ocean light) ---
        // Umbrella shadow (under canopy center, offset a bit for sun angle).
        Quad(st,
            new Vector3(-0.95f, 0.015f, -0.15f), new Vector3(-0.75f, 0.015f, 1.35f),
            new Vector3(1.05f, 0.015f, 1.15f), new Vector3(0.85f, 0.015f, -0.35f),
            shadowSoft, shadow, shadow, shadowSoft);
        // Chair shadows.
        Quad1(st,
            new Vector3(-1.45f, 0.015f, -1.05f), new Vector3(-1.55f, 0.015f, 0.25f),
            new Vector3(-0.35f, 0.015f, 0.35f), new Vector3(-0.25f, 0.015f, -0.95f),
            shadow);
        Quad1(st,
            new Vector3(0.25f, 0.015f, -0.95f), new Vector3(0.35f, 0.015f, 0.35f),
            new Vector3(1.55f, 0.015f, 0.25f), new Vector3(1.45f, 0.015f, -1.05f),
            shadow);

        // --- Parasol pole (tapered 4-sided) ---
        Vector3 poleBase = new(0f, 0.02f, 0.55f);
        const float poleTopY = 2.35f;
        const float poleR0 = 0.055f;
        const float poleR1 = 0.032f;
        // Four sides as quads (front/back/left/right around pole center).
        // Front (-Z)
        Quad(st,
            poleBase + new Vector3(-poleR0, 0f, -poleR0), poleBase + new Vector3(-poleR1, poleTopY - 0.02f, -poleR1),
            poleBase + new Vector3(poleR1, poleTopY - 0.02f, -poleR1), poleBase + new Vector3(poleR0, 0f, -poleR0),
            poleShade, pole, pole, poleShade);
        // Back (+Z)
        Quad(st,
            poleBase + new Vector3(poleR0, 0f, poleR0), poleBase + new Vector3(poleR1, poleTopY - 0.02f, poleR1),
            poleBase + new Vector3(-poleR1, poleTopY - 0.02f, poleR1), poleBase + new Vector3(-poleR0, 0f, poleR0),
            poleShade, pole, pole, poleShade);
        // Left (-X)
        Quad(st,
            poleBase + new Vector3(-poleR0, 0f, poleR0), poleBase + new Vector3(-poleR1, poleTopY - 0.02f, poleR1),
            poleBase + new Vector3(-poleR1, poleTopY - 0.02f, -poleR1), poleBase + new Vector3(-poleR0, 0f, -poleR0),
            poleShade, pole, pole, poleShade);
        // Right (+X)
        Quad(st,
            poleBase + new Vector3(poleR0, 0f, -poleR0), poleBase + new Vector3(poleR1, poleTopY - 0.02f, -poleR1),
            poleBase + new Vector3(poleR1, poleTopY - 0.02f, poleR1), poleBase + new Vector3(poleR0, 0f, poleR0),
            poleShade, pole, pole, poleShade);

        // --- Parasol canopy (8 faceted segments, pink/peach stripes) ---
        Vector3 canopyCenter = new(0f, 0f, 0.55f);
        const int segments = 8;
        const float hubY = 2.34f;
        const float hubR = 0.10f;
        const float midY = 2.10f;
        const float midR = 0.82f;
        const float edgeY = 1.84f;
        const float edgeR = 1.32f;
        const float tipY = 2.56f; // finial tip height

        for (int i = 0; i < segments; i++)
        {
            float a0 = i * Mathf.Tau / segments;
            float a1 = (i + 1) * Mathf.Tau / segments;
            float c0 = Mathf.Cos(a0);
            float s0 = Mathf.Sin(a0);
            float c1 = Mathf.Cos(a1);
            float s1 = Mathf.Sin(a1);

            Vector3 hub0 = canopyCenter + new Vector3(c0 * hubR, hubY, s0 * hubR);
            Vector3 hub1 = canopyCenter + new Vector3(c1 * hubR, hubY, s1 * hubR);
            Vector3 mid0 = canopyCenter + new Vector3(c0 * midR, midY, s0 * midR);
            Vector3 mid1 = canopyCenter + new Vector3(c1 * midR, midY, s1 * midR);
            Vector3 edge0 = canopyCenter + new Vector3(c0 * edgeR, edgeY, s0 * edgeR);
            Vector3 edge1 = canopyCenter + new Vector3(c1 * edgeR, edgeY, s1 * edgeR);

            bool isPink = (i % 2) == 0;
            Color main = isPink ? pink : peach;
            Color light = isPink ? pinkLight : peachLight;
            Color edgeCol = isPink ? pink : peachLight;

            // Inner panel (hub to mid)
            Quad(st, hub0, hub1, mid1, mid0, light, light, main, main);
            // Outer panel (mid to edge)
            Quad(st, mid0, mid1, edge1, edge0, main, main, edgeCol, edgeCol);

            // Scalloped valance hanging from outer edge (trapezoid skirt).
            float midA = (a0 + a1) * 0.5f;
            float cm = Mathf.Cos(midA);
            float sm = Mathf.Sin(midA);
            Vector3 droop = canopyCenter + new Vector3(cm * (edgeR - 0.06f), edgeY - 0.16f, sm * (edgeR - 0.06f));
            // Two-tri quad: edge0, edge1, droop1, droop0 for a small skirt panel.
            Vector3 droop0 = canopyCenter + new Vector3(c0 * (edgeR - 0.02f), edgeY - 0.12f, s0 * (edgeR - 0.02f));
            Vector3 droop1 = canopyCenter + new Vector3(c1 * (edgeR - 0.02f), edgeY - 0.12f, s1 * (edgeR - 0.02f));
            Color val = isPink ? pinkLight : peach;
            Quad(st, edge0, edge1, droop1, droop0, edgeCol, edgeCol, val, val);
            // Small center scallop triangle for the classic parasol edge.
            Tri(st, droop0, droop1, droop, val, val, isPink ? pink : peachLight);
        }

        // Finial (small crossed quads at top).
        Vector3 tip = canopyCenter + new Vector3(0f, tipY, 0f);
        Vector3 tipBase = canopyCenter + new Vector3(0f, hubY + 0.02f, 0f);
        Quad(st,
            tipBase + new Vector3(-0.04f, 0f, 0f), tip + new Vector3(-0.015f, 0f, 0f),
            tip + new Vector3(0.015f, 0f, 0f), tipBase + new Vector3(0.04f, 0f, 0f),
            finial, finial, finial, finial);
        Quad(st,
            tipBase + new Vector3(0f, 0f, -0.04f), tip + new Vector3(0f, 0f, -0.015f),
            tip + new Vector3(0f, 0f, 0.015f), tipBase + new Vector3(0f, 0f, 0.04f),
            finial, finial, finial, finial);

        // --- Sling beach chairs (face local -Z) ---
        // Left: citrus fabric (high-contrast warm block). Right: deep-ocean blue with aqua stripe.
        AddChair(st, -0.90f, -0.35f, wood, woodDark, citrus, citrusLight, citrusStripe);
        AddChair(st, 0.90f, -0.35f, wood, woodDark, deepBlue, deepBlueLight, aquaStripe);

        // Small folded citrus towel draped over the right chair's backrest (few folded edges).
        // Top flap folds over the backrest toward -Z; hang drops behind toward +Z.
        AddFoldedTowel(st, 0.90f, -0.35f, towelCitrus, towelCitrusFold);

        st.Index();
        return st.Commit();
    }

    private static void AddChair(SurfaceTool st, float cx, float cz,
        Color wood, Color woodDark, Color fabric, Color fabricLight, Color fabricStripe)
    {
        static void Quad(SurfaceTool s, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Color ca, Color cb, Color cc, Color cd)
        {
            s.SetColor(ca); s.AddVertex(a);
            s.SetColor(cb); s.AddVertex(b);
            s.SetColor(cc); s.AddVertex(c);
            s.SetColor(ca); s.AddVertex(a);
            s.SetColor(cc); s.AddVertex(c);
            s.SetColor(cd); s.AddVertex(d);
        }

        static void Quad1(SurfaceTool s, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col)
            => Quad(s, a, b, c, d, col, col, col, col);

        const float hw = 0.30f; // half width
        // Seat: front edge lower/further -Z, rear edge higher/further +Z.
        // Facing -Z means occupant looks toward decreasing Z.
        Vector3 seatFL = new(cx - hw, 0.34f, cz - 0.42f);
        Vector3 seatFR = new(cx + hw, 0.34f, cz - 0.42f);
        Vector3 seatRR = new(cx + hw, 0.28f, cz + 0.18f);
        Vector3 seatRL = new(cx - hw, 0.28f, cz + 0.18f);
        // Fabric top face (upward facing quad) with a light front / darker rear split for contrast.
        Quad(st, seatFL, seatFR, seatRR, seatRL, fabricLight, fabricLight, fabric, fabric);

        // Backrest: rises from rear of seat toward +Z.
        Vector3 backBottomL = seatRL;
        Vector3 backBottomR = seatRR;
        Vector3 backTopR = new(cx + hw, 0.86f, cz + 0.42f);
        Vector3 backTopL = new(cx - hw, 0.86f, cz + 0.42f);
        Quad(st, backBottomL, backBottomR, backTopR, backTopL, fabric, fabric, fabricStripe, fabricStripe);

        // Side frames (flat quads, double-sided material makes them visible both ways).
        // Left rear post/leg: ground up to backrest top.
        Quad(st,
            new Vector3(cx - hw, 0.0f, cz + 0.24f), new Vector3(cx - hw, 0.0f, cz + 0.34f),
            new Vector3(cx - hw, 0.88f, cz + 0.46f), new Vector3(cx - hw, 0.86f, cz + 0.36f),
            woodDark, woodDark, wood, wood);
        // Left front leg: ground up to seat front.
        Quad(st,
            new Vector3(cx - hw, 0.0f, cz - 0.46f), new Vector3(cx - hw, 0.0f, cz - 0.36f),
            new Vector3(cx - hw, 0.36f, cz - 0.38f), new Vector3(cx - hw, 0.34f, cz - 0.48f),
            woodDark, woodDark, wood, wood);
        // Left seat side rail connecting front leg top to rear post.
        Quad(st,
            new Vector3(cx - hw, 0.32f, cz - 0.44f), new Vector3(cx - hw, 0.36f, cz - 0.40f),
            new Vector3(cx - hw, 0.30f, cz + 0.20f), new Vector3(cx - hw, 0.26f, cz + 0.16f),
            wood, wood, woodDark, woodDark);

        // Right rear post/leg.
        Quad(st,
            new Vector3(cx + hw, 0.0f, cz + 0.34f), new Vector3(cx + hw, 0.0f, cz + 0.24f),
            new Vector3(cx + hw, 0.86f, cz + 0.36f), new Vector3(cx + hw, 0.88f, cz + 0.46f),
            woodDark, woodDark, wood, wood);
        // Right front leg.
        Quad(st,
            new Vector3(cx + hw, 0.0f, cz - 0.36f), new Vector3(cx + hw, 0.0f, cz - 0.46f),
            new Vector3(cx + hw, 0.34f, cz - 0.48f), new Vector3(cx + hw, 0.36f, cz - 0.38f),
            woodDark, woodDark, wood, wood);
        // Right seat side rail.
        Quad(st,
            new Vector3(cx + hw, 0.36f, cz - 0.40f), new Vector3(cx + hw, 0.32f, cz - 0.44f),
            new Vector3(cx + hw, 0.26f, cz + 0.16f), new Vector3(cx + hw, 0.30f, cz + 0.20f),
            wood, wood, woodDark, woodDark);

        // Front cross bar (between front legs, near seat front).
        Quad1(st,
            new Vector3(cx - hw, 0.30f, cz - 0.44f), new Vector3(cx - hw, 0.34f, cz - 0.44f),
            new Vector3(cx + hw, 0.34f, cz - 0.44f), new Vector3(cx + hw, 0.30f, cz - 0.44f),
            woodDark);
        // Back cross bar (between rear posts, behind backrest).
        Quad1(st,
            new Vector3(cx - hw, 0.60f, cz + 0.40f), new Vector3(cx - hw, 0.64f, cz + 0.41f),
            new Vector3(cx + hw, 0.64f, cz + 0.41f), new Vector3(cx + hw, 0.60f, cz + 0.40f),
            woodDark);
    }

    // Small towel draped over the top of a chair backrest: one flap over the front and
    // one hanging behind, with a visible fold edge at the crest (few folded edges).
    private static void AddFoldedTowel(SurfaceTool st, float cx, float cz, Color top, Color underside)
    {
        static void Quad(SurfaceTool s, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Color ca, Color cb, Color cc, Color cd)
        {
            s.SetColor(ca); s.AddVertex(a);
            s.SetColor(cb); s.AddVertex(b);
            s.SetColor(cc); s.AddVertex(c);
            s.SetColor(ca); s.AddVertex(a);
            s.SetColor(cc); s.AddVertex(c);
            s.SetColor(cd); s.AddVertex(d);
        }

        // Anchor along the backrest crest (backTop line is around y=0.86, z=cz+0.42).
        // Slight offset so the towel sits over the fabric instead of z-fighting the backrest.
        float yTop = 0.885f;
        float zCrest = cz + 0.43f;
        float xL = cx - 0.18f;
        float xR = cx + 0.10f;

        Vector3 crestL = new(xL, yTop, zCrest);
        Vector3 crestR = new(xR, yTop, zCrest);
        // Front flap hangs down the front face of the backrest (-Z, slightly down).
        Vector3 frontL = new(xL - 0.01f, 0.70f, zCrest - 0.12f);
        Vector3 frontR = new(xR + 0.01f, 0.69f, zCrest - 0.12f);
        // Back hang drops behind the backrest (+Z, slightly lower) with a darker underside.
        Vector3 backL = new(xL - 0.01f, 0.62f, zCrest + 0.12f);
        Vector3 backR = new(xR + 0.01f, 0.60f, zCrest + 0.12f);

        // Front flap (bright citrus).
        Quad(st, frontL, frontR, crestR, crestL, top, top, top, top);
        // Back hang (darker fold/underside) gives a readable folded edge at the crest.
        Quad(st, crestL, crestR, backR, backL, underside, underside, underside, underside);
    }
}
