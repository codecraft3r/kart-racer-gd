using Godot;

/// <summary>
/// Art Deco beach hotel kit piece. Single unshaded, double-sided, vertex-color
/// surface (no material) sized for MultiMesh reuse; caller applies the shared
/// signal material. Frontage faces local -Z at z = -5.
/// </summary>
internal static class DecoHotel
{
    private const float HalfW = 6.0f;   // 12m wide  (X: -6..6)
    private const float HalfD = 5.0f;   // 10m deep  (Z: -5..5)
    private const float H = 11.0f;       // 11m tall
    private const float GroundY = 0.0f;

    internal static ArrayMesh Build(int variant)
    {
        Palette p = Palette.For(variant);

        using var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // --- Main shell (all sides complete) ---
        // Front facade (faces -Z)
        AddWall(st,
            new Vector3(-HalfW, GroundY, -HalfD), new Vector3(HalfW, GroundY, -HalfD),
            new Vector3(HalfW, H, -HalfD), new Vector3(-HalfW, H, -HalfD),
            p.Wall, p.WallDark, p.WallLight, p.WallDark);
        // Back wall (faces +Z)
        AddWall(st,
            new Vector3(HalfW, GroundY, HalfD), new Vector3(-HalfW, GroundY, HalfD),
            new Vector3(-HalfW, H, HalfD), new Vector3(HalfW, H, HalfD),
            p.Wall, p.WallDark, p.WallLight, p.WallDark);
        // Left wall (faces -X)
        AddWall(st,
            new Vector3(-HalfW, GroundY, HalfD), new Vector3(-HalfW, GroundY, -HalfD),
            new Vector3(-HalfW, H, -HalfD), new Vector3(-HalfW, H, HalfD),
            p.WallShade, p.WallDark, p.Wall, p.WallShade);
        // Right wall (faces +X)
        AddWall(st,
            new Vector3(HalfW, GroundY, -HalfD), new Vector3(HalfW, GroundY, HalfD),
            new Vector3(HalfW, H, HalfD), new Vector3(HalfW, H, -HalfD),
            p.WallShade, p.WallDark, p.Wall, p.WallShade);
        // Roof
        AddQuad(st,
            new Vector3(-HalfW, H, -HalfD), new Vector3(HalfW, H, -HalfD),
            new Vector3(HalfW, H, HalfD), new Vector3(-HalfW, H, HalfD),
            p.Roof, p.Roof, p.RoofDark, p.RoofDark);

        // --- Stepped crown / parapet (Art Deco skyline) ---
        AddParapet(st, p);

        // --- Vertical fins / pylons (front corners + center) ---
        AddFin(st, new Vector3(-HalfW + 0.55f, 0.0f, -HalfD), 0.55f, 0.55f, H + 0.85f, p);
        AddFin(st, new Vector3(HalfW - 0.55f, 0.0f, -HalfD), 0.55f, 0.55f, H + 0.85f, p);
        AddFin(st, new Vector3(0.0f, 0.0f, -HalfD), 0.70f, 0.45f, H + 1.0f, p);

        // --- Front eyebrow balconies + upper windows (2 rows) ---
        float[] rowYs = { 4.2f, 7.1f };
        float[] winXs = { -3.6f, 0.0f, 3.6f };
        foreach (float ry in rowYs)
        {
            foreach (float wx in winXs)
                AddWindowWithEyebrow(st, wx, ry, p);
        }

        // --- Ground floor: shaded lobby doors + shop windows + awning ---
        AddLobby(st, p);
        AddShopWindow(st, -3.8f, p);
        AddShopWindow(st, 3.8f, p);
        AddAwning(st, p);

        // --- Marquee (front, over entrance) ---
        AddMarquee(st, p);

        // --- Front nameplate (destination read at speed) ---
        AddFrontNameplate(st, p);

        // --- Neon tube double trims (luminous) ---
        AddNeonTrims(st, p);

        // --- Coastal upgrade: sculptural crown, entrance canopy, lobby warmth, sunshades ---
        AddCrownAccent(st, p);
        AddEntranceCanopy(st, p);
        AddLobbyWarmth(st, p);
        AddSunshadeLayers(st, p);

        // --- Side details: slim windows + neon accents ---
        AddSideDetails(st, -1.0f, p, variant); // left
        AddSideDetails(st, 1.0f, p, variant);  // right

        // --- Back details: service door + small windows + stripe ---
        AddBackDetails(st, p);

        AddBlade(st, variant);
        st.Index();
        return st.Commit();
    }

    // Side-reading vertical blade, visible before the front of the hotel.
    private static Color Grade(Color c, Vector3 p)
    {
        if (p.Z < -6f) return c;
        float k = .64f + Mathf.Clamp(p.Y * .027f, 0f, .26f);
        return c * new Color(k, k * .96f, k + .08f);
    }

    private static void AddBlade(SurfaceTool st, int variant)
    {
        var ink = new Color("311739");
        var rim = new Color(variant switch { 0 => "ff3181", 1 => "00e7ff", _ => "ff8833" });
        AddBox(st, new Vector3(3.85f,3.94f,-6.63f), new Vector3(4.18f,10.3f,-4.94f), rim, ink, rim);
        // Five rows per letter, top to bottom. Reuse the same surface as the walls.
        int[] rows = {5,5,7,5,5, 7,5,5,5,7, 7,2,2,2,2, 7,4,7,4,7, 4,4,4,4,7};
        foreach (int sign in new[]{-1,1})
        {
            float x = sign < 0 ? 3.83f : 4.2f;
            void Panel(float z, float y, float w, float h, Color color, float inset)
            {
                float u = x + inset * sign;
                AddQuad(st, new Vector3(u,y,z), new Vector3(u,y,z+w),
                    new Vector3(u,y+h,z+w), new Vector3(u,y+h,z), color,color,color,color);
            }
            Panel(-6.57f,4.02f,1.54f,6.2f,ink,0);
            for (int i = 0; i < rows.Length; ++i)
            for (int j = 0; j < 3; ++j)
            {
                if ((rows[i] & (4 >> j)) == 0) continue;
                float z = -5.91f - (j - 1) * sign * .23f;
                float y = 9.80f - .20f * i - .20f * (i / 5);
                Panel(z-.04f,y-.03f,.31f,.27f,rim,.011f);
                Panel(z,y,.229f,.202f,new Color("fff4c2"),.028f);
            }
        }
    }

    private static void AddCrownAccent(SurfaceTool st, Palette p)
    {
        // Extra stepped Deco crown silhouette (kept within existing 12m height).
        AddBox(st, new Vector3(-2.0f, H + 0.65f, -HalfD - 0.18f), new Vector3(2.0f, H + 0.85f, -HalfD + 0.30f),
            p.Accent, p.AccentLight, p.AccentDark);
        AddBox(st, new Vector3(-0.75f, H + 0.85f, -HalfD - 0.16f), new Vector3(0.75f, H + 1.00f, -HalfD + 0.24f),
            p.Trim, p.TrimLight, p.TrimDark);
        AddBox(st, new Vector3(-0.28f, H + 0.85f, -HalfD - 0.12f), new Vector3(0.28f, H + 1.00f, -HalfD + 0.18f),
            p.Fin, p.FinLight, p.FinDark);
        // Neon cap on the new spire.
        AddBox(st, new Vector3(-0.32f, H + 0.96f, -HalfD - 0.16f), new Vector3(0.32f, H + 1.00f, -HalfD + 0.22f),
            p.NeonA, p.NeonA, p.NeonB);
        // Side shoulder caps.
        AddBox(st, new Vector3(-5.0f, H + 0.35f, -HalfD - 0.10f), new Vector3(-2.4f, H + 0.55f, -HalfD + 0.26f),
            p.Trim, p.TrimLight, p.TrimDark);
        AddBox(st, new Vector3(2.4f, H + 0.35f, -HalfD - 0.10f), new Vector3(5.0f, H + 0.55f, -HalfD + 0.26f),
            p.Trim, p.TrimLight, p.TrimDark);
    }

    private static void AddEntranceCanopy(SurfaceTool st, Palette p)
    {
        // Pilasters flanking the lobby (within existing door frame).
        AddBox(st, new Vector3(-1.15f, 0.0f, -HalfD - 0.12f), new Vector3(-0.95f, 3.25f, -HalfD + 0.08f),
            p.Trim, p.TrimLight, p.TrimDark);
        AddBox(st, new Vector3(0.95f, 0.0f, -HalfD - 0.12f), new Vector3(1.15f, 3.25f, -HalfD + 0.08f),
            p.Trim, p.TrimLight, p.TrimDark);
        // Warm canopy underside glow.
        AddQuad(st,
            new Vector3(-1.6f, 3.20f, -HalfD - 0.92f), new Vector3(1.6f, 3.20f, -HalfD - 0.92f),
            new Vector3(1.6f, 3.20f, -HalfD + 0.08f), new Vector3(-1.6f, 3.20f, -HalfD + 0.08f),
            p.Lobby, p.Lobby, p.LobbyDark, p.LobbyDark);
    }

    private static void AddLobbyWarmth(SurfaceTool st, Palette p)
    {
        const float doorW = 1.8f;
        const float doorH = 3.1f;
        const float recess = 0.45f;
        float x0 = -doorW * 0.5f;
        float x1 = doorW * 0.5f;
        float zBack = -HalfD + recess;
        // Bright warm transom above doors.
        AddQuad(st,
            new Vector3(x0 + 0.10f, doorH - 0.10f, zBack - 0.02f), new Vector3(x1 - 0.10f, doorH - 0.10f, zBack - 0.02f),
            new Vector3(x1 - 0.10f, doorH + 0.05f, zBack - 0.02f), new Vector3(x0 + 0.10f, doorH + 0.05f, zBack - 0.02f),
            p.Glass, p.Glass, p.GlassDark, p.GlassDark);
        // Warm interior back-glow panel.
        AddQuad(st,
            new Vector3(x0 + 0.08f, 0.10f, zBack - 0.03f), new Vector3(x1 - 0.08f, 0.10f, zBack - 0.03f),
            new Vector3(x1 - 0.08f, doorH - 0.18f, zBack - 0.03f), new Vector3(x0 + 0.08f, doorH - 0.18f, zBack - 0.03f),
            p.GlassDark, p.GlassDark, p.Glass, p.Glass);
        // Ceiling strip (amber spill).
        AddQuad(st,
            new Vector3(x0, doorH - 0.02f, -HalfD + 0.05f), new Vector3(x1, doorH - 0.02f, -HalfD + 0.05f),
            new Vector3(x1, doorH + 0.02f, zBack), new Vector3(x0, doorH + 0.02f, zBack),
            p.NeonB, p.NeonB, p.NeonB, p.NeonB);
    }

    private static void AddSunshadeLayers(SurfaceTool st, Palette p)
    {
        float[] rowYs = { 4.2f, 7.1f };
        foreach (float ry in rowYs)
        {
            float y0 = ry + 1.65f;
            float y1 = y0 + 0.10f;
            AddBox(st, new Vector3(-5.6f, y0, -HalfD - 0.32f), new Vector3(5.6f, y1, -HalfD + 0.06f),
                p.Trim, p.TrimLight, p.TrimDark);
            // Neon under-sunshade strip.
            AddQuad(st,
                new Vector3(-5.5f, y0 - 0.02f, -HalfD - 0.33f), new Vector3(5.5f, y0 - 0.02f, -HalfD - 0.33f),
                new Vector3(5.5f, y0 + 0.04f, -HalfD - 0.33f), new Vector3(-5.5f, y0 + 0.04f, -HalfD - 0.33f),
                p.NeonB, p.NeonB, p.NeonB, p.NeonB);
        }
    }

    private static void AddParapet(SurfaceTool st, Palette p)
    {
        // Stepped front parapet for iconic Deco silhouette.
        // Center step
        AddBox(st, new Vector3(-2.2f, H, -HalfD - 0.18f), new Vector3(2.2f, H + 0.65f, -HalfD + 0.35f),
            p.Accent, p.AccentLight, p.AccentDark);
        // Side steps
        AddBox(st, new Vector3(-5.2f, H, -HalfD - 0.12f), new Vector3(-2.4f, H + 0.35f, -HalfD + 0.30f),
            p.Accent, p.AccentLight, p.AccentDark);
        AddBox(st, new Vector3(2.4f, H, -HalfD - 0.12f), new Vector3(5.2f, H + 0.35f, -HalfD + 0.30f),
            p.Accent, p.AccentLight, p.AccentDark);
        // Low side parapet caps
        AddBox(st, new Vector3(-HalfW - 0.05f, H, -HalfD), new Vector3(-HalfW + 0.35f, H + 0.28f, HalfD),
            p.Trim, p.TrimLight, p.TrimDark);
        AddBox(st, new Vector3(HalfW - 0.35f, H, -HalfD), new Vector3(HalfW + 0.05f, H + 0.28f, HalfD),
            p.Trim, p.TrimLight, p.TrimDark);
        // Back parapet
        AddBox(st, new Vector3(-HalfW, H, HalfD - 0.30f), new Vector3(HalfW, H + 0.28f, HalfD + 0.05f),
            p.Trim, p.TrimLight, p.TrimDark);
    }

    private static void AddFin(SurfaceTool st, Vector3 baseCenter, float width, float depth, float topY, Palette p)
    {
        // Vertical fin/pylon projecting slightly forward of the facade.
        float hw = width * 0.5f;
        float hd = depth * 0.5f;
        float zFront = baseCenter.Z - hd - 0.10f; // slight forward overhang (within 1m)
        float zBack = baseCenter.Z + hd;
        float x0 = baseCenter.X - hw;
        float x1 = baseCenter.X + hw;
        AddBox(st, new Vector3(x0, baseCenter.Y, zFront), new Vector3(x1, topY, zBack),
            p.Fin, p.FinLight, p.FinDark);

        // Neon cap on fin top
        AddBox(st, new Vector3(x0 - 0.03f, topY - 0.12f, zFront - 0.03f),
            new Vector3(x1 + 0.03f, topY + 0.04f, zBack + 0.03f),
            p.NeonA, p.NeonA, p.NeonB);
    }

    private static void AddWindowWithEyebrow(SurfaceTool st, float cx, float sillY, Palette p)
    {
        const float ww = 1.25f;
        const float wh = 1.55f;
        const float z = -HalfD - 0.02f; // slightly in front of facade
        float x0 = cx - ww * 0.5f;
        float x1 = cx + ww * 0.5f;
        float y0 = sillY;
        float y1 = sillY + wh;

        // Window frame
        AddQuad(st,
            new Vector3(x0 - 0.08f, y0 - 0.08f, z), new Vector3(x1 + 0.08f, y0 - 0.08f, z),
            new Vector3(x1 + 0.08f, y1 + 0.08f, z), new Vector3(x0 - 0.08f, y1 + 0.08f, z),
            p.TrimDark, p.TrimDark, p.TrimLight, p.TrimLight);
        // Glass (lit, with fake AO: darker bottom)
        AddQuad(st,
            new Vector3(x0, y0, z - 0.01f), new Vector3(x1, y0, z - 0.01f),
            new Vector3(x1, y1, z - 0.01f), new Vector3(x0, y1, z - 0.01f),
            p.GlassDark, p.GlassDark, p.Glass, p.Glass);
        // Mullion
        AddQuad(st,
            new Vector3(cx - 0.03f, y0, z - 0.015f), new Vector3(cx + 0.03f, y0, z - 0.015f),
            new Vector3(cx + 0.03f, y1, z - 0.015f), new Vector3(cx - 0.03f, y1, z - 0.015f),
            p.Trim, p.Trim, p.TrimLight, p.TrimLight);

        // Eyebrow balcony ledge (slab projecting forward)
        float ledgeY = y1 + 0.10f;
        float ledgeZFront = -HalfD - 0.55f; // overhang
        AddBox(st,
            new Vector3(x0 - 0.25f, ledgeY, ledgeZFront),
            new Vector3(x1 + 0.25f, ledgeY + 0.12f, -HalfD + 0.05f),
            p.Accent, p.AccentLight, p.AccentDark);
        // Eyebrow front lip
        AddBox(st,
            new Vector3(x0 - 0.25f, ledgeY - 0.10f, ledgeZFront),
            new Vector3(x1 + 0.25f, ledgeY + 0.12f, ledgeZFront + 0.08f),
            p.AccentDark, p.Accent, p.AccentDark);
        // Neon strip under eyebrow
        AddQuad(st,
            new Vector3(x0 - 0.18f, ledgeY - 0.02f, ledgeZFront - 0.01f),
            new Vector3(x1 + 0.18f, ledgeY - 0.02f, ledgeZFront - 0.01f),
            new Vector3(x1 + 0.18f, ledgeY + 0.04f, ledgeZFront - 0.01f),
            new Vector3(x0 - 0.18f, ledgeY + 0.04f, ledgeZFront - 0.01f),
            p.NeonB, p.NeonB, p.NeonB, p.NeonB);
    }

    private static void AddLobby(SurfaceTool st, Palette p)
    {
        // Recessed lobby opening on front facade center-bottom.
        const float doorW = 1.8f;
        const float doorH = 3.1f;
        const float recess = 0.45f;
        float x0 = -doorW * 0.5f;
        float x1 = doorW * 0.5f;
        float zFront = -HalfD - 0.01f;
        float zBack = -HalfD + recess;

        // Dark recessed back wall
        AddQuad(st,
            new Vector3(x0, GroundY, zBack), new Vector3(x1, GroundY, zBack),
            new Vector3(x1, doorH, zBack), new Vector3(x0, doorH, zBack),
            p.LobbyDark, p.LobbyDark, p.Lobby, p.Lobby);
        // Side walls of recess
        AddQuad(st,
            new Vector3(x0, GroundY, zFront), new Vector3(x0, GroundY, zBack),
            new Vector3(x0, doorH, zBack), new Vector3(x0, doorH, zFront),
            p.LobbyDark, p.LobbyDark, p.Lobby, p.Lobby);
        AddQuad(st,
            new Vector3(x1, GroundY, zBack), new Vector3(x1, GroundY, zFront),
            new Vector3(x1, doorH, zFront), new Vector3(x1, doorH, zBack),
            p.LobbyDark, p.LobbyDark, p.Lobby, p.Lobby);
        // Ceiling of recess
        AddQuad(st,
            new Vector3(x0, doorH, zFront), new Vector3(x0, doorH, zBack),
            new Vector3(x1, doorH, zBack), new Vector3(x1, doorH, zFront),
            p.Lobby, p.LobbyDark, p.LobbyDark, p.Lobby);

        // Double doors (glassy, with frame)
        float gap = 0.04f;
        AddQuad(st,
            new Vector3(x0 + 0.10f, GroundY + 0.02f, zBack - 0.01f),
            new Vector3(-gap, GroundY + 0.02f, zBack - 0.01f),
            new Vector3(-gap, doorH - 0.12f, zBack - 0.01f),
            new Vector3(x0 + 0.10f, doorH - 0.12f, zBack - 0.01f),
            p.DoorDark, p.DoorDark, p.Door, p.Door);
        AddQuad(st,
            new Vector3(gap, GroundY + 0.02f, zBack - 0.01f),
            new Vector3(x1 - 0.10f, GroundY + 0.02f, zBack - 0.01f),
            new Vector3(x1 - 0.10f, doorH - 0.12f, zBack - 0.01f),
            new Vector3(gap, doorH - 0.12f, zBack - 0.01f),
            p.DoorDark, p.DoorDark, p.Door, p.Door);
        // Door frame surround on facade
        AddFrame(st, x0 - 0.12f, GroundY, x1 + 0.12f, doorH + 0.12f, zFront - 0.01f, 0.12f, p.TrimLight, p.Trim);
    }

    private static void AddShopWindow(SurfaceTool st, float cx, Palette p)
    {
        const float ww = 1.7f;
        const float wh = 1.8f;
        float y0 = 0.75f;
        float y1 = y0 + wh;
        float z = -HalfD - 0.02f;
        float x0 = cx - ww * 0.5f;
        float x1 = cx + ww * 0.5f;

        // Frame
        AddQuad(st,
            new Vector3(x0 - 0.08f, y0 - 0.08f, z), new Vector3(x1 + 0.08f, y0 - 0.08f, z),
            new Vector3(x1 + 0.08f, y1 + 0.08f, z), new Vector3(x0 - 0.08f, y1 + 0.08f, z),
            p.TrimDark, p.TrimDark, p.Trim, p.Trim);
        // Glass (slightly teal/lit shop window)
        AddQuad(st,
            new Vector3(x0, y0, z - 0.01f), new Vector3(x1, y0, z - 0.01f),
            new Vector3(x1, y1, z - 0.01f), new Vector3(x0, y1, z - 0.01f),
            new Color("cc5b58"), new Color("ff9863"), new Color("ffe187"), new Color("ffbd73"));
        // Horizontal mullion
        AddQuad(st,
            new Vector3(x0, y0 + wh * 0.5f - 0.03f, z - 0.015f), new Vector3(x1, y0 + wh * 0.5f - 0.03f, z - 0.015f),
            new Vector3(x1, y0 + wh * 0.5f + 0.03f, z - 0.015f), new Vector3(x0, y0 + wh * 0.5f + 0.03f, z - 0.015f),
            p.Trim, p.Trim, p.TrimLight, p.TrimLight);
        // Sill
        AddBox(st, new Vector3(x0 - 0.12f, y0 - 0.14f, -HalfD - 0.18f),
            new Vector3(x1 + 0.12f, y0 - 0.06f, -HalfD + 0.02f),
            p.AccentDark, p.Accent, p.AccentDark);
    }

    private static void AddAwning(SurfaceTool st, Palette p)
    {
        // Ground-floor awning spanning front, overhang within 1m.
        float y0 = 3.25f;
        float y1 = 3.42f;
        float zFront = -HalfD - 0.95f;
        float zBack = -HalfD + 0.10f;
        float x0 = -5.6f;
        float x1 = 5.6f;

        // Top surface
        AddQuad(st,
            new Vector3(x0, y1, zFront), new Vector3(x1, y1, zFront),
            new Vector3(x1, y1, zBack), new Vector3(x0, y1, zBack),
            p.Awning, p.Awning, p.AwningDark, p.AwningDark);
        // Underside (darker, shaded)
        AddQuad(st,
            new Vector3(x0, y0, zBack), new Vector3(x1, y0, zBack),
            new Vector3(x1, y0, zFront), new Vector3(x0, y0, zFront),
            p.AwningShade, p.AwningShade, p.AwningShade, p.AwningShade);
        // Front fascia
        AddQuad(st,
            new Vector3(x0, y0, zFront), new Vector3(x1, y0, zFront),
            new Vector3(x1, y1, zFront), new Vector3(x0, y1, zFront),
            p.AwningStripe, p.AwningStripe, p.Awning, p.Awning);
        // Scallop/stripe suggestion strips on fascia (broad rhythm, restrained neon).
        int stripes = 7;
        for (int i = 0; i < stripes; i++)
        {
            float sx0 = Mathf.Lerp(x0 + 0.15f, x1 - 0.35f, (float)i / stripes);
            float sx1 = sx0 + 0.20f;
            Color sc = (i % 2 == 0) ? p.AwningStripe : p.Accent;
            AddQuad(st,
                new Vector3(sx0, y0 + 0.03f, zFront - 0.01f), new Vector3(sx1, y0 + 0.03f, zFront - 0.01f),
                new Vector3(sx1, y1 - 0.03f, zFront - 0.01f), new Vector3(sx0, y1 - 0.03f, zFront - 0.01f),
                sc, sc, sc, sc);
        }

        // Support posts (two)
        AddSlimPost(st, new Vector3(-4.8f, GroundY, -HalfD - 0.80f), 3.25f, p.Trim, p.TrimDark);
        AddSlimPost(st, new Vector3(4.8f, GroundY, -HalfD - 0.80f), 3.25f, p.Trim, p.TrimDark);
    }

    private static void AddMarquee(SurfaceTool st, Palette p)
    {
        // Marquee canopy above lobby entrance (projects forward).
        float y0 = 3.35f;
        float y1 = 3.75f;
        float zFront = -HalfD - 0.90f;
        float zBack = -HalfD + 0.10f;
        float x0 = -1.55f;
        float x1 = 1.55f;

        // Canopy top
        AddQuad(st,
            new Vector3(x0, y1, zFront), new Vector3(x1, y1, zFront),
            new Vector3(x1, y1, zBack), new Vector3(x0, y1, zBack),
            p.Marquee, p.Marquee, p.MarqueeDark, p.MarqueeDark);
        // Underside
        AddQuad(st,
            new Vector3(x0, y0 + 0.15f, zBack), new Vector3(x1, y0 + 0.15f, zBack),
            new Vector3(x1, y0 + 0.15f, zFront), new Vector3(x0, y0 + 0.15f, zFront),
            p.AwningShade, p.AwningShade, p.AwningShade, p.AwningShade);
        // Front face (sign panel backing) - "I add sign text" later, give a clean panel.
        AddQuad(st,
            new Vector3(x0, y0, zFront), new Vector3(x1, y0, zFront),
            new Vector3(x1, y1, zFront), new Vector3(x0, y1, zFront),
            p.SignPanelDark, p.SignPanelDark, p.SignPanel, p.SignPanel);
        // Side faces
        AddQuad(st,
            new Vector3(x0, y0, zBack), new Vector3(x0, y0, zFront),
            new Vector3(x0, y1, zFront), new Vector3(x0, y1, zBack),
            p.MarqueeDark, p.Marquee, p.Marquee, p.MarqueeDark);
        AddQuad(st,
            new Vector3(x1, y0, zFront), new Vector3(x1, y0, zBack),
            new Vector3(x1, y1, zBack), new Vector3(x1, y1, zFront),
            p.MarqueeDark, p.Marquee, p.Marquee, p.MarqueeDark);

        // Neon border around sign panel (double trim)
        AddNeonBorder(st, x0, y0, x1, y1, zFront - 0.015f, p.NeonA, 0.035f);
        AddNeonBorder(st, x0 + 0.10f, y0 + 0.09f, x1 - 0.10f, y1 - 0.09f, zFront - 0.02f, p.NeonB, 0.025f);

        // Small side neon tubes running back along marquee edges
        AddQuad(st,
            new Vector3(x0 - 0.02f, y1 - 0.03f, zFront), new Vector3(x0 - 0.02f, y1 - 0.03f, zBack),
            new Vector3(x0 - 0.02f, y1 + 0.03f, zBack), new Vector3(x0 - 0.02f, y1 + 0.03f, zFront),
            p.NeonA, p.NeonA, p.NeonA, p.NeonA);
        AddQuad(st,
            new Vector3(x1 + 0.02f, y1 - 0.03f, zBack), new Vector3(x1 + 0.02f, y1 - 0.03f, zFront),
            new Vector3(x1 + 0.02f, y1 + 0.03f, zFront), new Vector3(x1 + 0.02f, y1 + 0.03f, zBack),
            p.NeonA, p.NeonA, p.NeonA, p.NeonA);
    }


    private static void AddFrontNameplate(SurfaceTool st, Palette p)
    {
        // Broad backlit nameplate on upper front facade: readable "HOTEL" wordmark.
        // Split around the center fin so the sign stays visible.
        const float z = -HalfD - 0.04f;
        const float y0 = 9.15f;
        const float y1 = 10.05f;
        const float gap = 0.48f; // clears center fin

        // Two backlit panels (warm sign face).
        AddQuad(st,
            new Vector3(-2.35f, y0, z), new Vector3(-gap, y0, z),
            new Vector3(-gap, y1, z), new Vector3(-2.35f, y1, z),
            p.SignPanelDark, p.SignPanelDark, p.SignPanel, p.SignPanel);
        AddQuad(st,
            new Vector3(gap, y0, z), new Vector3(2.35f, y0, z),
            new Vector3(2.35f, y1, z), new Vector3(gap, y1, z),
            p.SignPanelDark, p.SignPanelDark, p.SignPanel, p.SignPanel);

        // Frames.
        AddFrame(st, -2.45f, y0 - 0.08f, -gap + 0.06f, y1 + 0.08f, z - 0.005f, 0.10f, p.TrimLight, p.TrimDark);
        AddFrame(st, gap - 0.06f, y0 - 0.08f, 2.45f, y1 + 0.08f, z - 0.005f, 0.10f, p.TrimLight, p.TrimDark);
        // Neon border (restrained, single).
        AddNeonBorder(st, -2.45f, y0 - 0.08f, -gap + 0.06f, y1 + 0.08f, z - 0.015f, p.NeonA, 0.035f);
        AddNeonBorder(st, gap - 0.06f, y0 - 0.08f, 2.45f, y1 + 0.08f, z - 0.015f, p.NeonA, 0.035f);

        // "HOTEL" block wordmark (3x5 bitmap per letter), split around center fin.
        int[] rows = { 5, 5, 7, 5, 5,  7, 5, 5, 5, 7,  7, 2, 2, 2, 2,  7, 4, 7, 4, 7,  4, 4, 4, 4, 7 };
        const float cellW = 0.17f;
        const float cellH = 0.12f;
        const float gapX = 0.10f;
        const float topY = 9.90f;
        Color lit = new Color(1.00f, 0.96f, 0.84f);
        void DrawLetter(int letter, float startX)
        {
            for (int row = 0; row < 5; row++)
            {
                int bits = rows[letter * 5 + row];
                for (int col = 0; col < 3; col++)
                {
                    if ((bits & (4 >> col)) == 0) continue;
                    float px0 = startX + col * cellW;
                    float px1 = px0 + cellW - 0.02f;
                    float py1 = topY - row * cellH;
                    float py0 = py1 - cellH + 0.02f;
                    AddQuad(st,
                        new Vector3(px0, py0, z - 0.02f), new Vector3(px1, py0, z - 0.02f),
                        new Vector3(px1, py1, z - 0.02f), new Vector3(px0, py1, z - 0.02f),
                        lit, lit, lit, lit);
                }
            }
        }
        // Left: HO, Right: TEL (center fin forms a natural break).
        DrawLetter(0, -2.05f);
        DrawLetter(1, -2.05f + 3 * cellW + gapX);
        DrawLetter(2, 0.62f);
        DrawLetter(3, 0.62f + 3 * cellW + gapX);
        DrawLetter(4, 0.62f + 2 * (3 * cellW + gapX));
    }
    private static void AddNeonTrims(SurfaceTool st, Palette p)
    {
        float z = -HalfD - 0.03f;
        // Vertical neon tubes flanking the front facade (restrained).
        AddNeonStripV(st, -5.55f, 0.3f, H - 0.2f, z, p.NeonA, 0.05f);
        AddNeonStripV(st, 5.55f, 0.3f, H - 0.2f, z, p.NeonA, 0.05f);

        // Horizontal trim across top of ground floor
        AddNeonStripH(st, -5.5f, 5.5f, 3.55f, z, p.NeonB, 0.04f);

        // Horizontal trim under roofline
        AddNeonStripH(st, -5.8f, 5.8f, H - 0.18f, z, p.NeonA, 0.04f);

        // Corner wraps (short side strips) for a "tube" feel
        AddNeonStripV(st, -HalfW - 0.03f, 0.3f, H - 0.2f, -HalfD + 0.2f, p.NeonA, 0.04f, true);
        AddNeonStripV(st, HalfW + 0.03f, 0.3f, H - 0.2f, -HalfD + 0.2f, p.NeonA, 0.04f, true);
    }

    private static void AddSideDetails(SurfaceTool st, float sideSign, Palette p, int variant)
    {
        // sideSign: -1 left (-X face), +1 right (+X face)
        float x = sideSign * HalfW;
        float outward = sideSign;
        bool mural = variant == 0 || (variant == 2 && sideSign < 0);

        // Three small side windows per floor row
        float[] rowYs = { 4.4f, 7.3f };
        float[] zs = { -2.5f, 0.0f, 2.5f };
        if (mural) AddSideMural(st, sideSign);
        else foreach (float ry in rowYs)
        {
            foreach (float zz in zs)
            {
                float x0 = x + outward * 0.02f;
                // Window on side wall: plane is constant X, spans Z and Y
                Vector3 a = new(x0, ry, zz - 0.45f);
                Vector3 b = new(x0, ry, zz + 0.45f);
                Vector3 c = new(x0, ry + 1.0f, zz + 0.45f);
                Vector3 d = new(x0, ry + 1.0f, zz - 0.45f);
                // Ensure winding faces outward
                // Warm interior glow on both sides (readable at speed).
                if (sideSign > 0)
                    AddQuad(st, a, b, c, d, p.GlassDark, p.GlassDark, p.Glass, p.Glass);
                else
                    AddQuad(st, b, a, d, c, p.GlassDark, p.GlassDark, p.Glass, p.Glass);
            }
        }

        // Side neon horizontal accent
        float nx = x + outward * 0.03f;
        if (sideSign > 0)
        {
            AddQuad(st,
                new Vector3(nx, 3.55f, -HalfD + 0.4f), new Vector3(nx, 3.55f, HalfD - 0.4f),
                new Vector3(nx, 3.62f, HalfD - 0.4f), new Vector3(nx, 3.62f, -HalfD + 0.4f),
                p.NeonB, p.NeonB, p.NeonB, p.NeonB);
        }
        else
        {
            AddQuad(st,
                new Vector3(nx, 3.55f, HalfD - 0.4f), new Vector3(nx, 3.55f, -HalfD + 0.4f),
                new Vector3(nx, 3.62f, -HalfD + 0.4f), new Vector3(nx, 3.62f, HalfD - 0.4f),
                p.NeonB, p.NeonB, p.NeonB, p.NeonB);
        }

        // Ground floor side stripe (fake AO / base band)
        float bx = x + outward * 0.015f;
        if (sideSign > 0)
        {
            AddQuad(st,
                new Vector3(bx, 0.0f, -HalfD), new Vector3(bx, 0.0f, HalfD),
                new Vector3(bx, 0.35f, HalfD), new Vector3(bx, 0.35f, -HalfD),
                p.BaseBand, p.BaseBand, p.TrimDark, p.TrimDark);
        }
        else
        {
            AddQuad(st,
                new Vector3(bx, 0.0f, HalfD), new Vector3(bx, 0.0f, -HalfD),
                new Vector3(bx, 0.35f, -HalfD), new Vector3(bx, 0.35f, HalfD),
                p.BaseBand, p.BaseBand, p.TrimDark, p.TrimDark);
        }

        AddSideCafe(st, sideSign, p);
    }

    private static void AddSideQuad(SurfaceTool st, float sideSign, float x,
        float z0, float y0, float z1, float y1,
        Color bottomMinZ, Color bottomMaxZ, Color topMaxZ, Color topMinZ)
    {
        Vector3 a = new(x, y0, z0);
        Vector3 b = new(x, y0, z1);
        Vector3 c = new(x, y1, z1);
        Vector3 d = new(x, y1, z0);
        if (sideSign > 0)
            AddQuad(st, a, b, c, d, bottomMinZ, bottomMaxZ, topMaxZ, topMinZ);
        else
            AddQuad(st, b, a, d, c, bottomMaxZ, bottomMinZ, topMinZ, topMaxZ);
    }

    // Restrained street-level glazed cafe: warm interior bands, Deco trim,
    // pink/ivory valance. Kept within side ground-floor bounds (< 50 tris/side).
    private static void AddSideCafe(SurfaceTool st, float sideSign, Palette p)
    {
        float x = sideSign * (HalfW + 0.03f);
        float fx = sideSign * (HalfW + 0.05f); // trim/valance slightly proud
        const float z0 = -3.7f;
        const float z1 = 2.4f;
        float y0 = 0.82f;
        float y1 = 2.72f;
        const float t = 0.07f;

        // Warm shadowed interior bands (2 quads = 4 tris).
        Color shadow = new(0.16f, 0.09f, 0.08f);
        Color amber = new(0.58f, 0.32f, 0.16f);
        Color glow = new(0.40f, 0.22f, 0.13f);
        Color upper = new(0.24f, 0.14f, 0.11f);
        float ym = y0 + (y1 - y0) * 0.48f;
        AddSideQuad(st, sideSign, x, z0, y0, z1, ym, shadow, shadow, amber, amber);
        AddSideQuad(st, sideSign, x, z0, ym, z1, y1, amber, amber, upper, glow);

        // Art Deco trim frame (4 quads = 8 tris).
        Color tl = p.TrimLight;
        Color td = p.TrimDark;
        AddSideQuad(st, sideSign, fx, z0 - t, y0 - t, z1 + t, y0, td, td, tl, tl); // bottom
        AddSideQuad(st, sideSign, fx, z0 - t, y1, z1 + t, y1 + t, tl, tl, td, td); // top
        AddSideQuad(st, sideSign, fx, z0 - t, y0 - t, z0, y1 + t, td, tl, tl, td); // minZ
        AddSideQuad(st, sideSign, fx, z1, y0 - t, z1 + t, y1 + t, tl, td, td, tl); // maxZ

        // Sill (1 quad = 2 tris).
        AddSideQuad(st, sideSign, fx, z0 - t - 0.02f, y0 - t - 0.08f, z1 + t + 0.02f, y0 - t,
            p.AccentDark, p.AccentDark, p.Accent, p.Accent);

        for (int i = 1; i < 4; ++i)
        {
            float mullion = Mathf.Lerp(z0, z1, i * .25f);
            AddSideQuad(st, sideSign, fx, mullion - .04f, y0, mullion + .04f, y1, td, td, tl, tl);
        }

        // One strip of canvas per color, folding out of the wall and over the lip.
        float edge = sideSign * (HalfW + .36f);
        for (int i = 0; i < 7; i++)
        {
            float start = Mathf.Lerp(z0 - t, z1 + t, i / 7f);
            float end = Mathf.Lerp(z0 - t, z1 + t, (i + 1) / 7f);
            Color canvas = i % 2 == 0 ? p.Accent : new Color("fff0ca");
            Color fold = canvas.Darkened(.20f);
            AddQuad(st, new Vector3(fx, 3.35f, start), new Vector3(fx, 3.35f, end),
                new Vector3(edge, 2.99f, end), new Vector3(edge, 2.99f, start),
                canvas, canvas, fold, fold);
            AddSideQuad(st, sideSign, edge, start, 2.80f, end, 2.99f, fold, fold, canvas, canvas);
        }
    }

    private static void AddSideMural(SurfaceTool st, float side)
    {
        Vector3 At(float z, float y, float lift = .035f) => new(side * (HalfW + lift), y, z);
        const float r = 2.51f, cz = .84f, cy = 7.12f;
        Color coral = new("ff3288"), gold = new("ffdd72"), ink = new("371840");
        for (int i = 0; i < 12; i++)
        {
            float bottom = -r + (2 * r / 12) * i;
            float top = bottom + 2 * r / 12 - (i < 6 ? .108f : .014f);
            float left = Mathf.Sqrt(Mathf.Max(0, r * r - bottom * bottom));
            float right = Mathf.Sqrt(Mathf.Max(0, r * r - top * top));
            Color low = coral.Lerp(gold, i / 12f);
            Color high = coral.Lerp(gold, (i + 1) / 12f);
            AddQuad(st, At(cz - left, cy + bottom), At(cz + left, cy + bottom),
                At(cz + right, cy + top), At(cz - right, cy + top), low, low, high, high);
        }

        void Stroke(Vector2 start, Vector2 end, float width1, float width2)
        {
            Vector2 n = (end - start).Normalized().Orthogonal();
            Vector3 Point(Vector2 q) => At(q.X, q.Y, .063f);
            AddQuad(st, Point(start - n * width1), Point(start + n * width1),
                Point(end + n * width2), Point(end - n * width2), ink);
        }

        Vector2 heart = new(-1.37f, 8.35f);
        Vector2 foot = new(-2.88f, 3.65f), knee = new(-2.29f, 6.27f);
        Stroke(foot, knee, .24f, .16f);
        Stroke(knee, heart, .17f, .108f);
        for (int i = 0; i < 8; i++)
        {
            float sign = i % 2 == 0 ? -1 : 1;
            int tier = i / 2;
            var bend = heart + new Vector2(sign * (.51f + tier * .25f), 1.11f - tier * .475f);
            var tip = heart + new Vector2(sign * (1.07f + tier * .48f), 1.51f - tier * .94f);
            Stroke(heart, bend, .105f, .203f);
            Stroke(bend, tip, .2f, .01f);
        }
    }

    private static void AddBackDetails(SurfaceTool st, Palette p)
    {
        float z = HalfD + 0.02f;
        // Service door
        AddQuad(st,
            new Vector3(-0.8f, GroundY, z), new Vector3(0.8f, GroundY, z),
            new Vector3(0.8f, 2.6f, z), new Vector3(-0.8f, 2.6f, z),
            p.DoorDark, p.DoorDark, p.Lobby, p.Lobby);
        // Small back windows
        float[] xs = { -3.5f, 3.5f };
        float[] ys = { 4.5f, 7.2f };
        foreach (float wx in xs)
        {
            foreach (float wy in ys)
            {
                // Back face faces +Z, so outward is +Z
                AddQuad(st,
                    new Vector3(wx + 0.6f, wy, z), new Vector3(wx - 0.6f, wy, z),
                    new Vector3(wx - 0.6f, wy + 1.0f, z), new Vector3(wx + 0.6f, wy + 1.0f, z),
                    p.GlassDark, p.GlassDark, p.Glass, p.Glass);
            }
        }
        // Rear neon stripe
        AddQuad(st,
            new Vector3(-4.5f, 3.5f, z), new Vector3(4.5f, 3.5f, z),
            new Vector3(4.5f, 3.58f, z), new Vector3(-4.5f, 3.58f, z),
            p.NeonB, p.NeonB, p.NeonB, p.NeonB);
        // Base band
        AddQuad(st,
            new Vector3(-HalfW, 0.0f, z), new Vector3(HalfW, 0.0f, z),
            new Vector3(HalfW, 0.35f, z), new Vector3(-HalfW, 0.35f, z),
            p.BaseBand, p.BaseBand, p.TrimDark, p.TrimDark);
    }


    private static void AddSlimPost(SurfaceTool st, Vector3 basePos, float height, Color light, Color dark)
    {
        // Thin decorative post (only 3 faces visible is enough, but box is cheap here).
        const float r = 0.07f;
        AddBox(st,
            new Vector3(basePos.X - r, basePos.Y, basePos.Z - r),
            new Vector3(basePos.X + r, height, basePos.Z + r),
            dark, light, dark);
    }

    private static void AddNeonStripV(SurfaceTool st, float x, float y0, float y1, float z, Color c, float halfWidth, bool onSidePlane = false)
    {
        if (!onSidePlane)
        {
            AddQuad(st,
                new Vector3(x - halfWidth, y0, z), new Vector3(x + halfWidth, y0, z),
                new Vector3(x + halfWidth, y1, z), new Vector3(x - halfWidth, y1, z),
                c, c, c, c);
        }
        else
        {
            // Vertical strip on an X-constant plane facing outward.
            AddQuad(st,
                new Vector3(x, y0, z - halfWidth), new Vector3(x, y0, z + halfWidth),
                new Vector3(x, y1, z + halfWidth), new Vector3(x, y1, z - halfWidth),
                c, c, c, c);
        }
    }

    private static void AddNeonStripH(SurfaceTool st, float x0, float x1, float y, float z, Color c, float halfHeight)
    {
        AddQuad(st,
            new Vector3(x0, y - halfHeight, z), new Vector3(x1, y - halfHeight, z),
            new Vector3(x1, y + halfHeight, z), new Vector3(x0, y + halfHeight, z),
            c, c, c, c);
    }

    private static void AddNeonBorder(SurfaceTool st, float x0, float y0, float x1, float y1, float z, Color c, float t)
    {
        // Bottom
        AddQuad(st, new Vector3(x0, y0, z), new Vector3(x1, y0, z), new Vector3(x1, y0 + t, z), new Vector3(x0, y0 + t, z), c, c, c, c);
        // Top
        AddQuad(st, new Vector3(x0, y1 - t, z), new Vector3(x1, y1 - t, z), new Vector3(x1, y1, z), new Vector3(x0, y1, z), c, c, c, c);
        // Left
        AddQuad(st, new Vector3(x0, y0, z), new Vector3(x0 + t, y0, z), new Vector3(x0 + t, y1, z), new Vector3(x0, y1, z), c, c, c, c);
        // Right
        AddQuad(st, new Vector3(x1 - t, y0, z), new Vector3(x1, y0, z), new Vector3(x1, y1, z), new Vector3(x1 - t, y1, z), c, c, c, c);
    }

    private static void AddFrame(SurfaceTool st, float x0, float y0, float x1, float y1, float z, float t, Color light, Color dark)
    {
        // Top
        AddQuad(st, new Vector3(x0, y1 - t, z), new Vector3(x1, y1 - t, z), new Vector3(x1, y1, z), new Vector3(x0, y1, z), light, light, light, light);
        // Left
        AddQuad(st, new Vector3(x0, y0, z), new Vector3(x0 + t, y0, z), new Vector3(x0 + t, y1 - t, z), new Vector3(x0, y1 - t, z), dark, light, light, dark);
        // Right
        AddQuad(st, new Vector3(x1 - t, y0, z), new Vector3(x1, y0, z), new Vector3(x1, y1 - t, z), new Vector3(x1 - t, y1 - t, z), light, dark, dark, light);
    }

    private static void AddWall(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color ca, Color cb, Color cc, Color cd)
    {
        // Quad with per-vertex colors for fake ambient occlusion / gradient.
        AddQuad(st, a, b, c, d, ca, cb, cc, cd);
    }

    private static void AddBox(SurfaceTool st, Vector3 min, Vector3 max, Color cx, Color cy, Color cz)
    {
        // cx = side faces color, cy = top face, cz = front/back accent
        Vector3 p000 = new(min.X, min.Y, min.Z);
        Vector3 p100 = new(max.X, min.Y, min.Z);
        Vector3 p110 = new(max.X, max.Y, min.Z);
        Vector3 p010 = new(min.X, max.Y, min.Z);
        Vector3 p001 = new(min.X, min.Y, max.Z);
        Vector3 p101 = new(max.X, min.Y, max.Z);
        Vector3 p111 = new(max.X, max.Y, max.Z);
        Vector3 p011 = new(min.X, max.Y, max.Z);

        // +X
        AddQuad(st, p100, p101, p111, p110, cx, cx, cx, cx);
        // -X
        AddQuad(st, p001, p000, p010, p011, cx, cx, cx, cx);
        // +Y
        AddQuad(st, p010, p110, p111, p011, cy, cy, cy, cy);
        // -Y
        AddQuad(st, p001, p101, p100, p000, cz, cz, cz, cz);
        // +Z (back)
        AddQuad(st, p101, p001, p011, p111, cz, cz, cz, cz);
        // -Z (front)
        AddQuad(st, p000, p100, p110, p010, cz, cz, cz, cz);
    }

    private static void AddQuad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
    {
        AddQuad(st, a, b, c, d, color, color, color, color);
    }

    private static void AddQuad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
        Color ca, Color cb, Color cc, Color cd)
    {
        // Two triangles: a,b,c and a,c,d
        Vector3 n = (b - a).Cross(c - a);
        float len = n.Length();
        if (len > 0.0001f)
            n /= len;
        else
            n = Vector3.Up;

        st.SetNormal(n);
        st.SetColor(Grade(ca,a));
        st.AddVertex(a);
        st.SetNormal(n);
        st.SetColor(Grade(cb,b));
        st.AddVertex(b);
        st.SetNormal(n);
        st.SetColor(Grade(cc,c));
        st.AddVertex(c);

        st.SetNormal(n);
        st.SetColor(Grade(ca,a));
        st.AddVertex(a);
        st.SetNormal(n);
        st.SetColor(Grade(cc,c));
        st.AddVertex(c);
        st.SetNormal(n);
        st.SetColor(Grade(cd,d));
        st.AddVertex(d);
    }

    private readonly struct Palette
    {
        public readonly Color Wall;
        public readonly Color WallLight;
        public readonly Color WallDark;
        public readonly Color WallShade;
        public readonly Color Accent;
        public readonly Color AccentLight;
        public readonly Color AccentDark;
        public readonly Color Trim;
        public readonly Color TrimLight;
        public readonly Color TrimDark;
        public readonly Color Roof;
        public readonly Color RoofDark;
        public readonly Color Fin;
        public readonly Color FinLight;
        public readonly Color FinDark;
        public readonly Color NeonA;
        public readonly Color NeonB;
        public readonly Color Glass;
        public readonly Color GlassDark;
        public readonly Color ShopGlass;
        public readonly Color ShopGlassDark;
        public readonly Color Lobby;
        public readonly Color LobbyDark;
        public readonly Color Door;
        public readonly Color DoorDark;
        public readonly Color Awning;
        public readonly Color AwningDark;
        public readonly Color AwningShade;
        public readonly Color AwningStripe;
        public readonly Color Marquee;
        public readonly Color MarqueeDark;
        public readonly Color SignPanel;
        public readonly Color SignPanelDark;
        public readonly Color BaseBand;

        private Palette(
            Color wall, Color wallLight, Color wallDark, Color wallShade,
            Color accent, Color accentLight, Color accentDark,
            Color trim, Color trimLight, Color trimDark,
            Color roof, Color roofDark,
            Color fin, Color finLight, Color finDark,
            Color neonA, Color neonB,
            Color glass, Color glassDark,
            Color shopGlass, Color shopGlassDark,
            Color lobby, Color lobbyDark,
            Color door, Color doorDark,
            Color awning, Color awningDark, Color awningShade, Color awningStripe,
            Color marquee, Color marqueeDark,
            Color signPanel, Color signPanelDark,
            Color baseBand)
        {
            Wall = wall; WallLight = wallLight; WallDark = wallDark; WallShade = wallShade;
            Accent = accent; AccentLight = accentLight; AccentDark = accentDark;
            Trim = trim; TrimLight = trimLight; TrimDark = trimDark;
            Roof = roof; RoofDark = roofDark;
            Fin = fin; FinLight = finLight; FinDark = finDark;
            NeonA = neonA; NeonB = neonB;
            Glass = glass; GlassDark = glassDark;
            ShopGlass = shopGlass; ShopGlassDark = shopGlassDark;
            Lobby = lobby; LobbyDark = lobbyDark;
            Door = door; DoorDark = doorDark;
            Awning = awning; AwningDark = awningDark; AwningShade = awningShade; AwningStripe = awningStripe;
            Marquee = marquee; MarqueeDark = marqueeDark;
            SignPanel = signPanel; SignPanelDark = signPanelDark;
            BaseBand = baseBand;
        }

        public static Palette For(int variant)
        {
            return variant switch
            {
                1 => MintSurf(),
                2 => SunsetPeach(),
                _ => PinkFlamingo(),
            };
        }

        private static Palette PinkFlamingo()
        {
            // Variant 0: pink Flamingo - pastel pink walls, coral accents, cyan neon
            return new Palette(
                wall: new Color(0.96f, 0.72f, 0.78f),
                wallLight: new Color(1.00f, 0.82f, 0.86f),
                wallDark: new Color(0.78f, 0.52f, 0.60f),
                wallShade: new Color(0.86f, 0.62f, 0.69f),
                accent: new Color(0.93f, 0.52f, 0.58f),
                accentLight: new Color(0.98f, 0.66f, 0.68f),
                accentDark: new Color(0.72f, 0.36f, 0.44f),
                trim: new Color(0.98f, 0.93f, 0.86f),
                trimLight: new Color(1.00f, 0.97f, 0.92f),
                trimDark: new Color(0.82f, 0.74f, 0.68f),
                roof: new Color(0.74f, 0.50f, 0.58f),
                roofDark: new Color(0.58f, 0.38f, 0.46f),
                fin: new Color(0.98f, 0.80f, 0.84f),
                finLight: new Color(1.00f, 0.90f, 0.92f),
                finDark: new Color(0.82f, 0.58f, 0.66f),
                neonA: new Color(0.34f, 0.98f, 1.00f),   // cyan tube
                neonB: new Color(1.00f, 0.38f, 0.74f),   // pink tube
                glass: new Color(1.00f, 0.86f, 0.56f),
                glassDark: new Color(0.62f, 0.34f, 0.24f),
                shopGlass: new Color(0.98f, 0.78f, 0.50f),
                shopGlassDark: new Color(0.46f, 0.24f, 0.18f),
                lobby: new Color(0.28f, 0.14f, 0.22f),
                lobbyDark: new Color(0.14f, 0.07f, 0.12f),
                door: new Color(0.62f, 0.58f, 0.52f),
                doorDark: new Color(0.28f, 0.20f, 0.18f),
                awning: new Color(0.96f, 0.62f, 0.72f),
                awningDark: new Color(0.78f, 0.44f, 0.56f),
                awningShade: new Color(0.36f, 0.20f, 0.30f),
                awningStripe: new Color(1.00f, 0.94f, 0.90f),
                marquee: new Color(0.94f, 0.58f, 0.68f),
                marqueeDark: new Color(0.72f, 0.38f, 0.48f),
                signPanel: new Color(0.62f, 0.28f, 0.22f),
                signPanelDark: new Color(0.34f, 0.12f, 0.12f),
                baseBand: new Color(0.56f, 0.36f, 0.42f));
        }

        private static Palette MintSurf()
        {
            // Variant 1: icy mint Surf - mint/aqua walls, seafoam, pink neon
            return new Palette(
                wall: new Color(0.72f, 0.92f, 0.86f),
                wallLight: new Color(0.84f, 0.98f, 0.94f),
                wallDark: new Color(0.52f, 0.74f, 0.70f),
                wallShade: new Color(0.62f, 0.82f, 0.78f),
                accent: new Color(0.46f, 0.80f, 0.76f),
                accentLight: new Color(0.62f, 0.90f, 0.86f),
                accentDark: new Color(0.30f, 0.60f, 0.58f),
                trim: new Color(0.96f, 0.98f, 0.96f),
                trimLight: new Color(1.00f, 1.00f, 1.00f),
                trimDark: new Color(0.78f, 0.84f, 0.82f),
                roof: new Color(0.54f, 0.72f, 0.70f),
                roofDark: new Color(0.40f, 0.56f, 0.56f),
                fin: new Color(0.80f, 0.96f, 0.92f),
                finLight: new Color(0.90f, 1.00f, 0.98f),
                finDark: new Color(0.58f, 0.78f, 0.74f),
                neonA: new Color(1.00f, 0.42f, 0.78f),   // pink tube
                neonB: new Color(0.36f, 0.96f, 1.00f),   // cyan tube
                glass: new Color(0.98f, 0.88f, 0.62f),
                glassDark: new Color(0.54f, 0.34f, 0.26f),
                shopGlass: new Color(0.96f, 0.80f, 0.56f),
                shopGlassDark: new Color(0.40f, 0.24f, 0.20f),
                lobby: new Color(0.10f, 0.22f, 0.26f),
                lobbyDark: new Color(0.05f, 0.12f, 0.16f),
                door: new Color(0.64f, 0.62f, 0.54f),
                doorDark: new Color(0.28f, 0.22f, 0.18f),
                awning: new Color(0.56f, 0.84f, 0.80f),
                awningDark: new Color(0.38f, 0.64f, 0.62f),
                awningShade: new Color(0.16f, 0.30f, 0.32f),
                awningStripe: new Color(0.96f, 0.98f, 0.96f),
                marquee: new Color(0.50f, 0.78f, 0.74f),
                marqueeDark: new Color(0.34f, 0.58f, 0.56f),
                signPanel: new Color(0.52f, 0.28f, 0.20f),
                signPanelDark: new Color(0.28f, 0.12f, 0.10f),
                baseBand: new Color(0.36f, 0.54f, 0.54f));
        }

        private static Palette SunsetPeach()
        {
            // Variant 2: sunset peach - peach/apricot walls, terracotta, cyan neon
            return new Palette(
                wall: new Color(0.98f, 0.78f, 0.64f),
                wallLight: new Color(1.00f, 0.88f, 0.76f),
                wallDark: new Color(0.82f, 0.58f, 0.46f),
                wallShade: new Color(0.90f, 0.68f, 0.56f),
                accent: new Color(0.92f, 0.60f, 0.42f),
                accentLight: new Color(0.98f, 0.74f, 0.58f),
                accentDark: new Color(0.72f, 0.42f, 0.30f),
                trim: new Color(1.00f, 0.94f, 0.84f),
                trimLight: new Color(1.00f, 0.98f, 0.92f),
                trimDark: new Color(0.84f, 0.74f, 0.64f),
                roof: new Color(0.78f, 0.56f, 0.46f),
                roofDark: new Color(0.60f, 0.42f, 0.34f),
                fin: new Color(1.00f, 0.84f, 0.72f),
                finLight: new Color(1.00f, 0.92f, 0.84f),
                finDark: new Color(0.84f, 0.64f, 0.52f),
                neonA: new Color(0.30f, 0.94f, 1.00f),   // cyan tube
                neonB: new Color(1.00f, 0.56f, 0.28f),   // warm sunset tube
                glass: new Color(1.00f, 0.84f, 0.52f),
                glassDark: new Color(0.64f, 0.32f, 0.20f),
                shopGlass: new Color(0.98f, 0.76f, 0.46f),
                shopGlassDark: new Color(0.48f, 0.24f, 0.16f),
                lobby: new Color(0.28f, 0.16f, 0.12f),
                lobbyDark: new Color(0.14f, 0.08f, 0.06f),
                door: new Color(0.66f, 0.58f, 0.48f),
                doorDark: new Color(0.30f, 0.22f, 0.16f),
                awning: new Color(0.96f, 0.68f, 0.52f),
                awningDark: new Color(0.78f, 0.48f, 0.36f),
                awningShade: new Color(0.38f, 0.22f, 0.18f),
                awningStripe: new Color(1.00f, 0.94f, 0.84f),
                marquee: new Color(0.94f, 0.64f, 0.48f),
                marqueeDark: new Color(0.74f, 0.44f, 0.32f),
                signPanel: new Color(0.66f, 0.30f, 0.18f),
                signPanelDark: new Color(0.36f, 0.14f, 0.10f),
                baseBand: new Color(0.58f, 0.40f, 0.32f));
        }
    }
}
