using Godot;
using System.Collections.Generic;

public static class CurbFurniture
{
    // Vaporwave teal-chrome + magenta lightbox, unshaded vertex colors (no textures).
    public static ArrayMesh BuildShelter()
    {
        var verts = new List<Vector3>(256);
        var norms = new List<Vector3>(256);
        var cols = new List<Color>(256);
        var idx = new List<int>(768);

        // Palette
        Color chrome = new(0.34f, 0.80f, 0.78f);
        Color chromeDark = new(0.18f, 0.46f, 0.50f);
        Color chromeHi = new(0.62f, 0.93f, 0.90f);
        // Night indigo-teal glass: dark enough to read as a backdrop behind the lit poster.
        Color glass = new(0.10f, 0.18f, 0.27f);
        Color glassShade = new(0.05f, 0.10f, 0.16f);
        Color glassStreak = new(0.55f, 0.74f, 0.78f);
        Color glassStreakDim = new(0.30f, 0.45f, 0.50f);
        Color signYellow = new(0.96f, 0.74f, 0.08f);
        Color cabGold = new(0.98f, 0.84f, 0.28f);
        Color cabBlack = new(0.035f, 0.035f, 0.045f);
        Color magenta = new(0.96f, 0.22f, 0.72f);
        Color magentaDark = new(0.58f, 0.10f, 0.42f);
        Color seat = new(0.95f, 0.86f, 0.28f);
        Color seatShade = new(0.78f, 0.66f, 0.18f);
        Color frame = new(0.20f, 0.24f, 0.28f);

        // Dimensions (shelter body max 2.85w x 1.25d x 2.35h; roof sign tops out at 2.86), ground origin at center base.
        const float hw = 1.40f;      // half width  (2.80)
        const float hd = 0.60f;      // half depth  (1.20)
        const float hRoof0 = 2.20f;  // roof underside
        const float hRoof1 = 2.32f;  // roof top
        const float post = 0.07f;    // post thickness
        const float wallZ0 = 0.48f;  // back wall inner face z
        const float wallZ1 = 0.56f;  // back wall outer face z
        const float sideX0 = hw - post; // inner edge of side posts/walls
        const float sideZBack = wallZ0;  // side walls meet back wall

        // Helpers
        void AddTri(Vector3 a, Vector3 b, Vector3 c, Color ca, Color cb, Color cc)
        {
            Vector3 n = (b - a).Cross(c - a);
            float len = n.Length();
            n = len > 0.00001f ? n / len : Vector3.Up;
            int i0 = verts.Count;
            verts.Add(a); norms.Add(n); cols.Add(ca);
            verts.Add(b); norms.Add(n); cols.Add(cb);
            verts.Add(c); norms.Add(n); cols.Add(cc);
            idx.Add(i0); idx.Add(i0 + 1); idx.Add(i0 + 2);
        }

        void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
        {
            // Quad a-b-c-d (two tris a,b,c and a,c,d)
            AddTri(a, b, c, color, color, color);
            AddTri(a, c, d, color, color, color);
        }

        void AddQuadV(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color ca, Color cb, Color cc, Color cd)
        {
            AddTri(a, b, c, ca, cb, cc);
            AddTri(a, c, d, ca, cc, cd);
        }

        // Box with selective faces. Faces: +X,-X,+Y,-Y,+Z,-Z
        void AddBox(Vector3 min, Vector3 max, Color cx, Color cy, Color cz, bool px, bool nx, bool py, bool ny, bool pz, bool nz)
        {
            Vector3 p000 = new(min.X, min.Y, min.Z);
            Vector3 p100 = new(max.X, min.Y, min.Z);
            Vector3 p110 = new(max.X, max.Y, min.Z);
            Vector3 p010 = new(min.X, max.Y, min.Z);
            Vector3 p001 = new(min.X, min.Y, max.Z);
            Vector3 p101 = new(max.X, min.Y, max.Z);
            Vector3 p111 = new(max.X, max.Y, max.Z);
            Vector3 p011 = new(min.X, max.Y, max.Z);
            if (px) AddQuad(p100, p101, p111, p110, cx); // +X
            if (nx) AddQuad(p001, p000, p010, p011, cx); // -X
            if (py) AddQuad(p010, p110, p111, p011, cy); // +Y
            if (ny) AddQuad(p001, p101, p100, p000, cy); // -Y
            if (pz) AddQuad(p101, p001, p011, p111, cz); // +Z
            if (nz) AddQuad(p000, p100, p110, p010, cz); // -Z
        }

        // --- Roof slab (teal chrome) ---
        // Full slab. No bottom face needed? Bottom is visible from under shelter; include it.
        AddBox(new Vector3(-hw, hRoof0, -hd), new Vector3(hw, hRoof1, hd), chromeDark, chromeHi, chrome,
               px: true, nx: true, py: true, ny: true, pz: true, nz: true);

        // Small front lip (hangs from roof underside at front edge; between posts to avoid overlap).
        AddBox(new Vector3(-sideX0, hRoof0 - 0.06f, -hd), new Vector3(sideX0, hRoof0, -hd + 0.06f),
               chromeDark, chrome, chromeDark, px: false, nx: false, py: false, ny: true, pz: true, nz: true);

        // --- Taxi-stand roof sign ---
        // Iconic yellow cab sign above the roof center: two-row black/gold checker,
        // black cab silhouette with yellow cut-in windows, and a dark double-sided backing.
        float signHW = 0.80f;
        float signY0 = hRoof0 + 0.10f;   // embedded in the roof slab (no coplanar bottom face)
        float signY1 = signY0 + 0.56f;
        float signZ0 = -0.05f;
        float signZ1 = 0.05f;

        AddBox(new Vector3(-signHW, signY0, signZ0), new Vector3(signHW, signY1, signZ1),
               cabBlack, cabBlack, cabBlack, px: true, nx: true, py: true, ny: false, pz: true, nz: true);

        float signL = -0.75f;
        float signR = 0.75f;
        float signB = signY0 + 0.055f;
        float signT = signY1 - 0.045f;
        float signZF = signZ0 - 0.006f;
        float signZB = signZ1 + 0.006f;

        // Yellow faces sit slightly proud of the dark backing (front faces the road at -Z).
        AddQuad(new Vector3(signL, signB, signZF), new Vector3(signL, signT, signZF),
                new Vector3(signR, signT, signZF), new Vector3(signR, signB, signZF), signYellow);
        AddQuad(new Vector3(signR, signB, signZB), new Vector3(signR, signT, signZB),
                new Vector3(signL, signT, signZB), new Vector3(signL, signB, signZB), signYellow);

        void AddSignGraphics(float z)
        {
            float cutZ = z + (z < 0f ? -0.0015f : 0.0015f);

            // Two rows of alternating black/gold cab checker (square cab tiles).
            const int checkerCols = 20;
            float checkerW = (signR - signL) / checkerCols;
            const float checkerH = 0.075f;
            float checkerY = signB + 0.01f;
            for (int row = 0; row < 2; row++)
            for (int i = 0; i < checkerCols; i++)
            {
                float x0 = signL + i * checkerW;
                float x1 = x0 + checkerW;
                float y0 = checkerY + row * checkerH;
                float y1 = y0 + checkerH;
                Color c = ((i + row) & 1) == 0 ? cabBlack : cabGold;
                AddQuad(new Vector3(x0, y0, z), new Vector3(x0, y1, z),
                        new Vector3(x1, y1, z), new Vector3(x1, y0, z), c);
            }

            // Bold cab silhouette: chunky body, wide cabin, big roof lamp.
            // Designed for chase-scale read (no tiny wheel/window cut-ins).
            float bodyY0 = checkerY + 2f * checkerH + 0.018f;
            float bodyY1 = bodyY0 + 0.125f;
            // Stepped lower body/fender band + upper body (non-overlapping, no z-fight).
            float fenderY0 = bodyY0 - 0.012f;
            float fenderY1 = bodyY0 + 0.028f;
            AddQuad(new Vector3(-0.42f, fenderY0, z), new Vector3(-0.42f, fenderY1, z),
                    new Vector3(0.42f, fenderY1, z), new Vector3(0.42f, fenderY0, z), cabBlack);
            AddQuad(new Vector3(-0.38f, fenderY1, z), new Vector3(-0.38f, bodyY1, z),
                    new Vector3(0.38f, bodyY1, z), new Vector3(0.38f, fenderY1, z), cabBlack);

            float cabinY0 = bodyY1;
            float cabinY1 = cabinY0 + 0.105f;
            AddQuad(new Vector3(-0.24f, cabinY0, z), new Vector3(-0.15f, cabinY1, z),
                    new Vector3(0.15f, cabinY1, z), new Vector3(0.24f, cabinY0, z), cabBlack);

            // Prominent roof lamp: the taxi icon's key read at distance.
            float lampY0 = cabinY1;
            float lampY1 = lampY0 + 0.052f;
            AddQuad(new Vector3(-0.10f, lampY0, z), new Vector3(-0.10f, lampY1, z),
                    new Vector3(0.10f, lampY1, z), new Vector3(0.10f, lampY0, z), cabBlack);
            AddQuad(new Vector3(-0.072f, lampY0 + 0.008f, cutZ), new Vector3(-0.072f, lampY1 - 0.008f, cutZ),
                    new Vector3(0.072f, lampY1 - 0.008f, cutZ), new Vector3(0.072f, lampY0 + 0.008f, cutZ), signYellow);
        }

        AddSignGraphics(signZF - 0.006f);
        AddSignGraphics(signZB + 0.006f);

        // --- Posts (4 corners) ---
        // Front-left
        AddBox(new Vector3(-hw, 0f, -hd), new Vector3(-sideX0, hRoof0, -hd + post), chromeDark, chromeDark, chrome,
               px: true, nx: true, py: false, ny: true, pz: true, nz: true);
        // Front-right
        AddBox(new Vector3(sideX0, 0f, -hd), new Vector3(hw, hRoof0, -hd + post), chromeDark, chromeDark, chrome,
               px: true, nx: true, py: false, ny: true, pz: true, nz: true);
        // Back-left
        AddBox(new Vector3(-hw, 0f, wallZ0), new Vector3(-sideX0, hRoof0, wallZ1), chromeDark, chromeDark, chrome,
               px: true, nx: true, py: false, ny: true, pz: true, nz: true);
        // Back-right
        AddBox(new Vector3(sideX0, 0f, wallZ0), new Vector3(hw, hRoof0, wallZ1), chromeDark, chromeDark, chrome,
               px: true, nx: true, py: false, ny: true, pz: true, nz: true);

        // --- Back wall (between back posts) ---
        // Lower metal kick panel: y 0.05..0.90
        float backInnerZ = wallZ0;
        float backOuterZ = wallZ1;
        float kickTop = 0.90f;
        AddBox(new Vector3(-sideX0, 0.05f, backInnerZ), new Vector3(sideX0, kickTop, backOuterZ),
               chromeDark, chrome, chromeDark, px: false, nx: false, py: true, ny: true, pz: true, nz: true);

        // Upper back: split into left glass, center lightbox, right glass (y 0.90..2.20)
        float upY0 = kickTop;
        float upY1 = 2.20f;
        float lbL = -0.55f; // lightbox left
        float lbR = 0.55f;  // lightbox right

        // Left glass panel (px closes the seam against the lightbox frame)
        AddBox(new Vector3(-sideX0, upY0, backInnerZ), new Vector3(lbL, upY1, backOuterZ),
               glassShade, glassShade, glass, px: true, nx: false, py: true, ny: false, pz: true, nz: true);
        // Right glass panel
        AddBox(new Vector3(lbR, upY0, backInnerZ), new Vector3(sideX0, upY1, backOuterZ),
               glassShade, glassShade, glass, px: false, nx: true, py: true, ny: false, pz: true, nz: true);

        // Narrow pale reflection streaks near the outer edges of the night glass.
        float streakZ = backInnerZ - 0.003f;
        float streakY0 = upY0 + 0.12f;
        float streakY1 = upY1 - 0.10f;
        AddQuadV(new Vector3(-sideX0 + 0.025f, streakY0, streakZ),
                 new Vector3(-sideX0 + 0.025f, streakY1, streakZ),
                 new Vector3(-sideX0 + 0.049f, streakY1, streakZ),
                 new Vector3(-sideX0 + 0.049f, streakY0, streakZ),
                 glassStreakDim, glassStreak, glassStreak, glassStreakDim);
        AddQuadV(new Vector3(sideX0 - 0.049f, streakY0, streakZ),
                 new Vector3(sideX0 - 0.049f, streakY1, streakZ),
                 new Vector3(sideX0 - 0.025f, streakY1, streakZ),
                 new Vector3(sideX0 - 0.025f, streakY0, streakZ),
                 glassStreakDim, glassStreak, glassStreak, glassStreakDim);

        // --- Lightbox (center, protrudes toward inside/road -Z) ---
        float lbZ0 = 0.38f;     // front face of lightbox (toward road)
        float lbZ1 = backInnerZ; // back of lightbox sits flush with wall inner plane (no gap behind: wall has no center section)
        float lbY0 = upY0;
        float lbY1 = upY1;
        // Frame (magenta border)
        AddBox(new Vector3(lbL, lbY0, lbZ0), new Vector3(lbR, lbY1, lbZ1),
               magentaDark, magentaDark, magentaDark, px: true, nx: true, py: true, ny: false, pz: false, nz: true);

        // Graphic panel (slightly in front of frame face, centered) - sunset over wave
        // Panel background sits at z = lbZ0 - 0.01f to avoid coplanar with frame front? frame front is at lbZ0.
        // Instead we inset the graphic on the frame's front face by making the frame a border and graphic a separate quad at same z? that would be coplanar.
        // Better: make graphic be the front face of a slightly thinner inner panel that sits forward.
        float gL = lbL + 0.07f;
        float gR = lbR - 0.07f;
        float gB = lbY0 + 0.07f;
        float gT = lbY1 - 0.07f;
        float gZ = lbZ0 - 0.005f; // slightly proud of frame front

        // Sunset sky gradient background (two quads), wound to face -Z (toward road).
        Color skyTop = new(0.36f, 0.10f, 0.58f);    // purple
        Color skyMid = new(0.98f, 0.32f, 0.58f);    // hot pink
        Color skyBot = new(0.98f, 0.58f, 0.22f);    // orange
        float gMid = gB + (gT - gB) * 0.45f;
        // Lower sky (orange to pink)
        AddQuadV(
            new Vector3(gL, gB, gZ), new Vector3(gL, gMid, gZ),
            new Vector3(gR, gMid, gZ), new Vector3(gR, gB, gZ),
            skyBot, skyMid, skyMid, skyBot);
        // Upper sky (pink to purple)
        AddQuadV(
            new Vector3(gL, gMid, gZ), new Vector3(gL, gT, gZ),
            new Vector3(gR, gT, gZ), new Vector3(gR, gMid, gZ),
            skyMid, skyTop, skyTop, skyMid);

        // Sun (simple octagon made of triangles) - original geometric graphic
        Color sun = new(1.0f, 0.95f, 0.35f);
        Color sunEdge = new(1.0f, 0.62f, 0.20f);
        Vector3 sunC = new(0.0f, gB + (gT - gB) * 0.58f, gZ - 0.003f);
        float sr = (gT - gB) * 0.22f;
        int segs = 8;
        for (int i = 0; i < segs; i++)
        {
            float a0 = Mathf.Tau * i / segs;
            float a1 = Mathf.Tau * (i + 1) / segs;
            Vector3 p0 = sunC + new Vector3(Mathf.Cos(a0) * sr, Mathf.Sin(a0) * sr * 0.85f, 0f);
            Vector3 p1 = sunC + new Vector3(Mathf.Cos(a1) * sr, Mathf.Sin(a1) * sr * 0.85f, 0f);
            // Wound to face -Z (toward road).
            AddTri(p1, p0, sunC, sunEdge, sunEdge, sun);
        }

        // Wave lines (3 stylized wave bands) over lower part
        Color wave = new(0.18f, 0.92f, 0.95f);
        Color waveDark = new(0.08f, 0.45f, 0.70f);
        for (int w = 0; w < 3; w++)
        {
            float wy = gB + 0.07f + w * 0.11f;
            float thickness = 0.025f - w * 0.003f;
            // zig-zag wave as a strip of quads
            int steps = 6;
            for (int s = 0; s < steps; s++)
            {
                float t0 = (float)s / steps;
                float t1 = (float)(s + 1) / steps;
                float x0 = gL + 0.03f + t0 * (gR - gL - 0.06f);
                float x1 = gL + 0.03f + t1 * (gR - gL - 0.06f);
                float yOff0 = (s % 2 == 0 ? 0.03f : -0.015f) * (1.0f - w * 0.15f);
                float yOff1 = ((s + 1) % 2 == 0 ? 0.03f : -0.015f) * (1.0f - w * 0.15f);
                Vector3 wa = new(x0, wy + yOff0, gZ - 0.004f);
                Vector3 wb = new(x1, wy + yOff1, gZ - 0.004f);
                Vector3 wc = new(x1, wy + yOff1 + thickness, gZ - 0.004f);
                Vector3 wd = new(x0, wy + yOff0 + thickness, gZ - 0.004f);
                Color wc0 = w == 0 ? wave : waveDark;
                // Wound to face -Z (toward road).
                AddQuadV(wa, wd, wc, wb, wc0, wave, wave, wc0);
            }
        }

        // Luminous poster trim + two iconic sunset palms (vintage beach-mural poster).
        float trimZ = gZ - 0.002f;
        float trimT = 0.018f;
        Color trimGlow = new(1.0f, 0.84f, 0.46f);    // warm backlit trim
        Color trimGlowHot = new(1.0f, 0.62f, 0.28f); // sunset-hot corner tone
        // Top / bottom strips
        AddQuadV(new Vector3(gL, gT - trimT, trimZ), new Vector3(gL, gT, trimZ),
                 new Vector3(gR, gT, trimZ), new Vector3(gR, gT - trimT, trimZ),
                 trimGlowHot, trimGlow, trimGlow, trimGlowHot);
        AddQuadV(new Vector3(gL, gB, trimZ), new Vector3(gL, gB + trimT, trimZ),
                 new Vector3(gR, gB + trimT, trimZ), new Vector3(gR, gB, trimZ),
                 trimGlowHot, trimGlow, trimGlow, trimGlowHot);
        // Left / right strips (between top/bottom)
        AddQuadV(new Vector3(gL, gB + trimT, trimZ), new Vector3(gL, gT - trimT, trimZ),
                 new Vector3(gL + trimT, gT - trimT, trimZ), new Vector3(gL + trimT, gB + trimT, trimZ),
                 trimGlow, trimGlowHot, trimGlowHot, trimGlow);
        AddQuadV(new Vector3(gR - trimT, gB + trimT, trimZ), new Vector3(gR - trimT, gT - trimT, trimZ),
                 new Vector3(gR, gT - trimT, trimZ), new Vector3(gR, gB + trimT, trimZ),
                 trimGlow, trimGlowHot, trimGlowHot, trimGlow);

        void AddPalm(float cx, float sign)
        {
            // sign: -1 for left-leaning silhouette, +1 for right-leaning (mirrored).
            float palmZ = gZ - 0.003f;
            Color trunk = new(0.16f, 0.07f, 0.18f);
            Color frond = new(0.14f, 0.08f, 0.22f);
            Color frondTip = new(0.28f, 0.12f, 0.30f);
            float baseY = gB + 0.04f;
            float topY = gB + 0.62f;
            // Trunk (slim quad, slight lean).
            float lean = sign * 0.035f;
            AddQuadV(new Vector3(cx - 0.018f, baseY, palmZ), new Vector3(cx - 0.012f + lean, topY, palmZ),
                     new Vector3(cx + 0.012f + lean, topY, palmZ), new Vector3(cx + 0.018f, baseY, palmZ),
                     trunk, trunk, trunk, trunk);
            // Crown fronds (5 triangles) radiating from top.
            Vector3 crown = new(cx + lean, topY + 0.01f, palmZ);
            Vector3[] tips =
            {
                new(cx + sign * -0.16f, topY + 0.10f, palmZ),
                new(cx + sign * -0.07f, topY + 0.17f, palmZ),
                new(cx + sign * 0.02f,  topY + 0.19f, palmZ),
                new(cx + sign * 0.11f,  topY + 0.14f, palmZ),
                new(cx + sign * 0.17f,  topY + 0.06f, palmZ),
            };
            for (int i = 0; i < tips.Length; i++)
            {
                Vector3 tip = tips[i];
                Vector3 mid = (crown + tip) * 0.5f;
                // Droop the midrib a bit for a natural palm silhouette.
                Vector3 droop = new(mid.X, mid.Y - 0.045f, palmZ);
                // Wound to face -Z (toward road).
                if (sign < 0f)
                    AddTri(tip, droop, crown, frondTip, frond, frond);
                else
                    AddTri(crown, droop, tip, frond, frond, frondTip);
            }
        }

        AddPalm(gL + 0.11f, -1f);
        AddPalm(gR - 0.11f, 1f);

        // --- Side panels (glass, back half only, open front) ---
        // Left side: at x from -hw to -sideX0, z from sidePanelZ0 to sideZBack
        float sidePanelZ0 = -0.05f; // starts mid-shelter, leaves front open
        float sideRailY0 = 0.70f;
        float sideRailY1 = 0.76f;
        float sidePanelY1 = 2.20f;
        // Small side rails (chrome) under side glass for structure
        AddBox(new Vector3(-hw, sideRailY0, sidePanelZ0), new Vector3(-sideX0, sideRailY1, sideZBack),
               chromeDark, chrome, chromeDark, px: false, nx: true, py: true, ny: true, pz: false, nz: true);
        AddBox(new Vector3(sideX0, sideRailY0, sidePanelZ0), new Vector3(hw, sideRailY1, sideZBack),
               chromeDark, chrome, chromeDark, px: true, nx: false, py: true, ny: true, pz: false, nz: true);
        // Glass sits on rails (ny omitted to avoid coplanar face with rail py)
        AddBox(new Vector3(-hw, sideRailY1, sidePanelZ0), new Vector3(-sideX0, sidePanelY1, sideZBack),
               glassShade, glassShade, glass, px: false, nx: true, py: true, ny: false, pz: false, nz: true);
        AddBox(new Vector3(sideX0, sideRailY1, sidePanelZ0), new Vector3(hw, sidePanelY1, sideZBack),
               glassShade, glassShade, glass, px: true, nx: false, py: true, ny: false, pz: false, nz: true);

        // Matching pale edge streaks on the outside faces of the side glass.
        float sideStreakZ0 = sidePanelZ0 + 0.018f;
        float sideStreakZ1 = sidePanelZ0 + 0.042f;
        float sideStreakY0 = sideRailY1 + 0.15f;
        float sideStreakY1 = sidePanelY1 - 0.10f;
        AddQuadV(new Vector3(-hw - 0.003f, sideStreakY0, sideStreakZ0),
                 new Vector3(-hw - 0.003f, sideStreakY0, sideStreakZ1),
                 new Vector3(-hw - 0.003f, sideStreakY1, sideStreakZ1),
                 new Vector3(-hw - 0.003f, sideStreakY1, sideStreakZ0),
                 glassStreakDim, glassStreakDim, glassStreak, glassStreak);
        AddQuadV(new Vector3(hw + 0.003f, sideStreakY0, sideStreakZ1),
                 new Vector3(hw + 0.003f, sideStreakY0, sideStreakZ0),
                 new Vector3(hw + 0.003f, sideStreakY1, sideStreakZ0),
                 new Vector3(hw + 0.003f, sideStreakY1, sideStreakZ1),
                 glassStreakDim, glassStreakDim, glassStreak, glassStreak);

        // --- Bench (subtle yellow seat) ---
        float benchL = -0.78f;
        float benchR = 0.78f;
        float seatZ0 = 0.10f;
        float seatZ1 = 0.40f;
        float seatY0 = 0.42f;
        float seatY1 = 0.47f;
        // Seat slab
        AddBox(new Vector3(benchL, seatY0, seatZ0), new Vector3(benchR, seatY1, seatZ1),
               seatShade, seat, seatShade, px: true, nx: true, py: true, ny: true, pz: true, nz: true);

        // Backrest
        float backY0 = seatY1;
        float backY1 = 0.92f;
        float backZ0r = 0.34f;
        float backZ1r = 0.40f;
        AddBox(new Vector3(benchL, backY0, backZ0r), new Vector3(benchR, backY1, backZ1r),
               seatShade, seatShade, seat, px: true, nx: true, py: true, ny: false, pz: true, nz: true);

        // Bench legs/supports (2) - metal
        AddBox(new Vector3(benchL + 0.08f, 0.05f, seatZ0 + 0.03f), new Vector3(benchL + 0.16f, seatY0, seatZ1 - 0.03f),
               frame, frame, frame, px: true, nx: true, py: false, ny: true, pz: true, nz: true);
        AddBox(new Vector3(benchR - 0.16f, 0.05f, seatZ0 + 0.03f), new Vector3(benchR - 0.08f, seatY0, seatZ1 - 0.03f),
               frame, frame, frame, px: true, nx: true, py: false, ny: true, pz: true, nz: true);

        // --- Floor strip / base frame (chrome) for grounded look ---
        // Front and back strips span between posts to avoid coplanar overlap with post volumes.
        AddBox(new Vector3(-sideX0, 0.0f, -hd), new Vector3(sideX0, 0.05f, -hd + 0.06f),
               chromeDark, chrome, chromeDark, px: false, nx: false, py: true, ny: false, pz: true, nz: true);
        AddBox(new Vector3(-sideX0, 0.0f, wallZ0), new Vector3(sideX0, 0.05f, wallZ1),
               chromeDark, chrome, chromeDark, px: false, nx: false, py: true, ny: false, pz: true, nz: true);
        // Side base rails (between front/back post z-ranges)
        AddBox(new Vector3(-hw, 0.0f, -hd + post), new Vector3(-sideX0, 0.05f, wallZ0),
               chromeDark, chrome, chromeDark, px: false, nx: true, py: true, ny: false, pz: false, nz: false);
        AddBox(new Vector3(sideX0, 0.0f, -hd + post), new Vector3(hw, 0.05f, wallZ0),
               chromeDark, chrome, chromeDark, px: true, nx: false, py: true, ny: false, pz: false, nz: false);

        // Assemble mesh
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = norms.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = cols.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = idx.ToArray();

        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);

        var mat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            Roughness = 0.6f,
            Metallic = 0.15f
        };
        mesh.SurfaceSetMaterial(0, mat);
        return mesh;
    }
}
