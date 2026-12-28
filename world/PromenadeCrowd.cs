using Godot;

/// <summary>
/// One unshaded, two-sided vertex-color ArrayMesh: a stylish pair of low-poly
/// adult beach tourists strolling together along local +Z (centered origin, y up).
/// UV.x tags height and UV.y the pair phase for <see cref="SharedMaterial"/>;
/// HighwayBeacons.SignalMaterial remains a static colour fallback. Alpha tags woven garments.
/// </summary>
internal static class PromenadeCrowd
{
    private static readonly Color Skin = new(0.86f, 0.67f, 0.52f);
    private static readonly Color SkinTan = new(0.78f, 0.58f, 0.42f);
    private static readonly Color HairDark = new(0.18f, 0.12f, 0.10f);
    private static readonly Color HairSun = new(0.72f, 0.56f, 0.28f);
    private static readonly Color HairBlack = new(0.10f, 0.09f, 0.10f);
    private static readonly Color Shades = new(0.08f, 0.08f, 0.10f);
    private static readonly Color ShadesLens = new(0.18f, 0.12f, 0.28f);
    private static readonly Color Teal = new(0.18f, 0.78f, 0.74f);
    private static readonly Color TealDark = new(0.12f, 0.56f, 0.58f);
    private static readonly Color Coral = new(1.0f, 0.45f, 0.38f);
    private static readonly Color CoralDark = new(0.82f, 0.32f, 0.30f);
    private static readonly Color Sundress = new(1.0f, 0.78f, 0.24f);
    private static readonly Color SundressHem = new(1.0f, 0.58f, 0.22f);
    private static readonly Color White = new(0.96f, 0.94f, 0.90f);
    private static readonly Color Sandal = new(0.42f, 0.30f, 0.22f);
    private static readonly Color Shadow = new(0.10f, 0.08f, 0.12f);
    private static readonly Color Navy = new(0.16f, 0.22f, 0.42f);
    private static readonly Color NavyDark = new(0.10f, 0.14f, 0.30f);
    private static readonly Color Mint = new(0.52f, 0.90f, 0.72f);
    private static readonly Color MintDark = new(0.34f, 0.72f, 0.58f);
    private static readonly Color HotPink = new(0.96f, 0.34f, 0.58f);
    private static readonly Color HotPinkDark = new(0.76f, 0.22f, 0.42f);
    private static readonly Color SunHat = new(0.96f, 0.90f, 0.78f);
    private static readonly Color SunHatBand = new(0.90f, 0.42f, 0.34f);
    private static readonly Color CapRed = new(0.88f, 0.28f, 0.24f);
    private static readonly Color CapRedDark = new(0.68f, 0.20f, 0.18f);
    private static readonly Color BucketTan = new(0.84f, 0.74f, 0.56f);
    private static readonly Color BucketTanDark = new(0.66f, 0.56f, 0.40f);
    private static readonly Color Aqua = new(0.22f, 0.84f, 0.92f);
    private static readonly Color AquaDark = new(0.14f, 0.62f, 0.74f);
    private static readonly Color Linen = new(0.94f, 0.92f, 0.84f);
    private static readonly Color LinenDark = new(0.82f, 0.80f, 0.72f);

    private const string ShaderPath = "res://assets/shader/promenade_crowd.gdshader";

    private static ShaderMaterial _material;
    private static bool _motionSet;
    private static bool _reducedMotion;

    // Captured while one tourist is emitted: UV.x is the height fraction (0 at
    // the soles) and UV.y separates the pair's breathing phase.
    private static float _tagHeight = 1.75f;
    private static float _tagPhase;

    /// <summary>
    /// Shared breathing/sway material for all promenade batches. Callers that
    /// keep the old unshaded signal material still render the same colours.
    /// </summary>
    internal static ShaderMaterial SharedMaterial => EnsureMaterial();

    /// <summary>Reduced-motion hook; safe to call before the material exists.</summary>
    internal static void SetMotion(bool reduced)
    {
        CrowdBody.SetMotion(reduced);
        _motionSet = true;
        _reducedMotion = reduced;
        _material?.SetShaderParameter("motion", reduced ? 0f : 1f);
    }

    private static ShaderMaterial EnsureMaterial()
    {
        if (_material != null)
            return _material;
        bool reduced = _motionSet ? _reducedMotion : AccessibilitySettings.ReducedMotion;
        _material = new ShaderMaterial { Shader = GD.Load<Shader>(ShaderPath) };
        SurfaceDetail.Canvas.Bind(_material);
        _material.SetShaderParameter("motion", reduced ? 0f : 1f);
        return _material;
    }

    internal static ArrayMesh Build() => BuildVariant(0);

    /// <summary>
    /// Optional variant builder for silhouette/outfit variety (same mesh budget/surface count).
    /// Variant is wrapped, so any integer is valid.
    /// </summary>
    internal static ArrayMesh BuildVariant(int variant)
    {
        using var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        int v = ((variant % 3) + 3) % 3;
        switch (v)
        {
            case 1:
                BuildVariantOne(st);
                break;
            case 2:
                BuildVariantTwo(st);
                break;
            default:
                BuildVariantZero(st);
                break;
        }

        st.Index();
        return st.Commit();
    }

    private static void BuildVariantZero(SurfaceTool st)
    {
        // Left: taller/broader "Miami dad" in teal tank + coral shorts, baseball cap.
        AddTourist(st,
            center: new Vector3(-0.40f, 0.0f, 0.08f),
            facingZ: 1.0f,
            skin: SkinTan,
            hair: HairDark,
            top: Teal,
            topDark: TealDark,
            bottom: Coral,
            bottomDark: CoralDark,
            accent: White,
            dress: false,
            stride: 0.24f,
            armSwing: 0.28f,
            lean: 0.03f,
            height: 1.80f,
            build: 1.06f,
            armInward: 0.0f,
            headAccessory: HeadAccessory.Cap,
            accessoryColor: CapRed,
            accessorySecondary: CapRedDark,
            shadowHalfW: 0.26f,
            shadowHalfD: 0.23f);

        // Right: sundress with wide sun hat, stronger A-line read.
        AddTourist(st,
            center: new Vector3(0.42f, 0.0f, -0.07f),
            facingZ: 1.0f,
            skin: Skin,
            hair: HairSun,
            top: Sundress,
            topDark: SundressHem,
            bottom: Sundress,
            bottomDark: SundressHem,
            accent: White,
            dress: true,
            stride: -0.22f,
            armSwing: -0.20f,
            lean: -0.02f,
            height: 1.64f,
            build: 0.90f,
            armInward: -0.10f,
            headAccessory: HeadAccessory.SunHat,
            accessoryColor: SunHat,
            accessorySecondary: SunHatBand,
            shadowHalfW: 0.22f,
            shadowHalfD: 0.25f);
    }

    private static void BuildVariantOne(SurfaceTool st)
    {
        // Left: linen shirt + mint shorts, bucket hat, relaxed vacation silhouette.
        AddTourist(st,
            center: new Vector3(-0.40f, 0.0f, 0.06f),
            facingZ: 1.0f,
            skin: Skin,
            hair: HairBlack,
            top: Linen,
            topDark: LinenDark,
            bottom: Mint,
            bottomDark: MintDark,
            accent: White,
            dress: false,
            stride: 0.20f,
            armSwing: 0.22f,
            lean: 0.02f,
            height: 1.76f,
            build: 1.0f,
            armInward: 0.0f,
            headAccessory: HeadAccessory.BucketHat,
            accessoryColor: BucketTan,
            accessorySecondary: BucketTanDark,
            shadowHalfW: 0.24f,
            shadowHalfD: 0.22f);

        // Right: hot-pink sundress, cap for sporty contrast (different pairing).
        AddTourist(st,
            center: new Vector3(0.42f, 0.0f, -0.08f),
            facingZ: 1.0f,
            skin: SkinTan,
            hair: HairDark,
            top: HotPink,
            topDark: HotPinkDark,
            bottom: HotPink,
            bottomDark: HotPinkDark,
            accent: White,
            dress: true,
            stride: -0.24f,
            armSwing: -0.24f,
            lean: -0.03f,
            height: 1.70f,
            build: 0.94f,
            armInward: -0.10f,
            headAccessory: HeadAccessory.Cap,
            accessoryColor: Navy,
            accessorySecondary: NavyDark,
            shadowHalfW: 0.23f,
            shadowHalfD: 0.24f);
    }

    private static void BuildVariantTwo(SurfaceTool st)
    {
        // Left: navy tank + white shorts, sun hat (beachgoer shade).
        AddTourist(st,
            center: new Vector3(-0.40f, 0.0f, 0.09f),
            facingZ: 1.0f,
            skin: SkinTan,
            hair: HairBlack,
            top: Navy,
            topDark: NavyDark,
            bottom: White,
            bottomDark: LinenDark,
            accent: Coral,
            dress: false,
            stride: 0.26f,
            armSwing: 0.30f,
            lean: 0.04f,
            height: 1.82f,
            build: 1.02f,
            armInward: 0.0f,
            headAccessory: HeadAccessory.SunHat,
            accessoryColor: BucketTan,
            accessorySecondary: TealDark,
            shadowHalfW: 0.25f,
            shadowHalfD: 0.23f);

        // Right: aqua sundress, bucket hat, compact silhouette.
        AddTourist(st,
            center: new Vector3(0.42f, 0.0f, -0.06f),
            facingZ: 1.0f,
            skin: Skin,
            hair: HairSun,
            top: Aqua,
            topDark: AquaDark,
            bottom: Aqua,
            bottomDark: AquaDark,
            accent: White,
            dress: true,
            stride: -0.20f,
            armSwing: -0.18f,
            lean: -0.01f,
            height: 1.62f,
            build: 0.88f,
            armInward: -0.08f,
            headAccessory: HeadAccessory.BucketHat,
            accessoryColor: White,
            accessorySecondary: Coral,
            shadowHalfW: 0.21f,
            shadowHalfD: 0.24f);
    }

    private enum HeadAccessory
    {
        Cap = 0,
        SunHat = 1,
        BucketHat = 2,
    }

    private static void AddTourist(SurfaceTool st, Vector3 center, float facingZ,
        Color skin, Color hair, Color top, Color topDark, Color bottom, Color bottomDark,
        Color accent, bool dress, float stride, float armSwing, float lean,
        float height, float build, float armInward,
        HeadAccessory headAccessory, Color accessoryColor, Color accessorySecondary,
        float shadowHalfW, float shadowHalfD)
    {
        // UV tags for the crowd shader: height keeps the feet planted, and the
        // left/right offset gives each half of the pair its own phase.
        // Preserve skin, leather and accessories in the shared opaque batch.
        top.A = topDark.A = bottom.A = bottomDark.A = .5f;
        _tagHeight = Mathf.Max(0.5f, height);
        _tagPhase = center.X < 0f ? 0f : 0.5f;

        float s = build;
        float hipY = 0.96f * height / 1.75f;
        float torsoH = 0.43f * s;
        float shoulderY = hipY + torsoH;
        float neckY = shoulderY + 0.05f * s;
        float headH = 0.26f * s;
        float headW = 0.11f * s;
        float headD = 0.12f * s;
        float hipW = 0.16f * s;
        float shoulderW = (dress ? 0.17f : 0.19f) * s;
        float torsoD = 0.10f * s;
        float limbW = 0.055f * s;

        // Legs (stylized tapered). Left/right based on stride phase.
        Vector3 hipL = center + new Vector3(-hipW * 0.55f, hipY, 0.0f);
        Vector3 hipR = center + new Vector3(hipW * 0.55f, hipY, 0.0f);
        Vector3 footL = center + new Vector3(-hipW * 0.60f, 0.0f, stride * 0.45f);
        Vector3 footR = center + new Vector3(hipW * 0.60f, 0.0f, -stride * 0.45f);
        // Knees bend slightly forward.
        Vector3 kneeL = (hipL + footL) * 0.5f + new Vector3(0.0f, 0.03f, 0.05f + stride * 0.05f);
        Vector3 kneeR = (hipR + footR) * 0.5f + new Vector3(0.0f, 0.03f, 0.05f - stride * 0.05f);

        Color legColor = dress ? skin : bottom;
        Color legDark = dress ? Darken(skin, 0.88f) : bottomDark;
        AddLimb(st, hipL, kneeL, limbW * 1.05f, limbW * 0.85f, legColor, legDark);
        AddLimb(st, kneeL, footL + new Vector3(0.0f, 0.04f, 0.0f), limbW * 0.85f, limbW * 0.70f, skin, Darken(skin, 0.86f));
        AddLimb(st, hipR, kneeR, limbW * 1.05f, limbW * 0.85f, legColor, legDark);
        AddLimb(st, kneeR, footR + new Vector3(0.0f, 0.04f, 0.0f), limbW * 0.85f, limbW * 0.70f, skin, Darken(skin, 0.86f));

        // Sandals / feet.
        Color sandalColor = dress ? LinenDark : Sandal;
        AddFoot(st, footL + new Vector3(0.0f, 0.02f, 0.02f), limbW * 1.1f, 0.02f, 0.095f, sandalColor);
        AddFoot(st, footR + new Vector3(0.0f, 0.02f, 0.02f), limbW * 1.1f, 0.02f, 0.095f, sandalColor);

        // Shorts or sundress skirt.
        if (dress)
        {
            // Wider hem for a readable A-line summer silhouette.
            AddDress(st, center + new Vector3(lean, hipY + 0.02f, 0.0f), hipW * 0.95f, hipW * 1.55f, torsoD * 0.95f, torsoD * 1.45f, 0.48f * s, top, topDark);
            // small belt/accent
            AddBox(st, center + new Vector3(lean, hipY + 0.01f, 0.0f), new Vector3(hipW * 0.98f, 0.025f, torsoD * 1.0f), accent, accent);
        }
        else
        {
            AddBox(st, center + new Vector3(0.0f, hipY - 0.06f, 0.0f), new Vector3(hipW * 1.02f, 0.17f * s, torsoD * 1.08f), bottom, bottomDark);
            // Simple waistband / summer shorts read.
            AddBox(st, center + new Vector3(0.0f, hipY + 0.015f, 0.0f), new Vector3(hipW * 1.04f, 0.02f, torsoD * 1.1f), accent, accent);
        }

        // Torso.
        float torsoTopW = dress ? shoulderW * 0.92f : shoulderW;
        AddTaperedBox(st, center + new Vector3(lean * 0.5f, hipY + torsoH * 0.5f, 0.0f),
            new Vector3(hipW * 0.92f, torsoH * 0.5f, torsoD * 0.9f),
            new Vector3(torsoTopW, torsoH * 0.5f, torsoD), topDark, top);

        // Neck: overlaps the torso below and the head above so no gap shows at eye level.
        AddBox(st, center + new Vector3(lean * 0.8f, neckY - 0.015f, 0.0f), new Vector3(0.045f * s, 0.045f * s, 0.045f * s), skin, Darken(skin, 0.86f));

        // Head.
        Vector3 headCenter = center + new Vector3(lean, neckY + headH * 0.5f + 0.02f, 0.0f);
        AddBox(st, headCenter, new Vector3(headW, headH * 0.5f, headD), skin, Darken(skin, 0.86f));

        // Hair (keep volume under hats so no gaps; long hair only for sun-hat variant read).
        bool longHair = dress && headAccessory == HeadAccessory.SunHat;
        AddHair(st, headCenter, headW, headH, headD, hair, longHair);

        // Head accessory for strong Miami beach silhouette.
        switch (headAccessory)
        {
            case HeadAccessory.SunHat:
                AddSunHat(st, headCenter, headW, headH, headD, accessoryColor, accessorySecondary);
                break;
            case HeadAccessory.BucketHat:
                AddBucketHat(st, headCenter, headW, headH, headD, accessoryColor, accessorySecondary);
                break;
            default:
                AddCap(st, headCenter, headW, headH, headD, accessoryColor, accessorySecondary);
                break;
        }

        // Sunglasses (front band) - facing +Z.
        Vector3 specsCenter = headCenter + new Vector3(0.0f, 0.02f * s, headD + 0.005f);
        AddQuad(st,
            specsCenter + new Vector3(-headW * 0.95f, -0.025f * s, 0.0f),
            specsCenter + new Vector3(headW * 0.95f, -0.025f * s, 0.0f),
            specsCenter + new Vector3(headW * 0.95f, 0.03f * s, 0.0f),
            specsCenter + new Vector3(-headW * 0.95f, 0.03f * s, 0.0f),
            Shades, Shades, ShadesLens, ShadesLens);

        // Arms, swinging opposite to legs.
        Vector3 shoulderL = center + new Vector3(-shoulderW - 0.02f * s, shoulderY - 0.04f * s, 0.0f);
        Vector3 shoulderR = center + new Vector3(shoulderW + 0.02f * s, shoulderY - 0.04f * s, 0.0f);
        float armLen = 0.34f * s;
        Vector3 handL = shoulderL + new Vector3(-0.04f + armInward * 0.3f, -armLen + Mathf.Abs(armSwing) * 0.05f, -armSwing * 0.35f);
        Vector3 handR = shoulderR + new Vector3(0.04f + armInward, -armLen + Mathf.Abs(armSwing) * 0.05f, armSwing * 0.35f);
        Vector3 elbowL = (shoulderL + handL) * 0.5f + new Vector3(-0.02f, -0.02f, -0.02f + armSwing * 0.05f);
        Vector3 elbowR = (shoulderR + handR) * 0.5f + new Vector3(0.02f + armInward * 0.3f, -0.02f, -0.02f - armSwing * 0.05f);

        // Sleeves/top of arm then skin forearm.
        AddLimb(st, shoulderL, elbowL, limbW * 0.9f, limbW * 0.75f, top, topDark);
        AddLimb(st, elbowL, handL, limbW * 0.72f, limbW * 0.58f, skin, Darken(skin, 0.86f));
        AddLimb(st, shoulderR, elbowR, limbW * 0.9f, limbW * 0.75f, top, topDark);
        AddLimb(st, elbowR, handR, limbW * 0.72f, limbW * 0.58f, skin, Darken(skin, 0.86f));

        // Small hands.
        AddBox(st, handL + new Vector3(0.0f, -0.015f, 0.0f), new Vector3(limbW * 0.65f, 0.03f * s, limbW * 0.65f), skin, Darken(skin, 0.86f));
        AddBox(st, handR + new Vector3(0.0f, -0.015f, 0.0f), new Vector3(limbW * 0.65f, 0.03f * s, limbW * 0.65f), skin, Darken(skin, 0.86f));

        // Small flat contact shadow (grounded at y=0).
        AddShadow(st, center + new Vector3(0.0f, 0.005f, 0.02f), shadowHalfW, shadowHalfD);
    }

    private static void AddHair(SurfaceTool st, Vector3 headCenter, float headW, float headH, float headD, Color hair, bool longHair)
    {
        // Cap on top/back of head. Its rim sits just above the skull so the skin
        // top cannot poke through the hair from chase or first-person angles.
        float topY = headCenter.Y + headH * 0.5f;
        float capY = topY + 0.001f;
        Vector3 topA = new Vector3(headCenter.X - headW - 0.01f, capY, headCenter.Z - headD - 0.01f);
        Vector3 topB = new Vector3(headCenter.X + headW + 0.01f, capY, headCenter.Z - headD - 0.01f);
        Vector3 topC = new Vector3(headCenter.X + headW + 0.01f, capY, headCenter.Z + headD * 0.35f);
        Vector3 topD = new Vector3(headCenter.X - headW - 0.01f, capY, headCenter.Z + headD * 0.35f);
        Vector3 topPeak = headCenter + new Vector3(0.0f, headH * 0.62f, -headD * 0.1f);
        // top surface
        AddQuad(st, topD, topC, topB, topA, hair, hair, hair, hair);
        // front fringe
        AddQuad(st,
            new Vector3(headCenter.X - headW - 0.01f, topY - 0.01f, headCenter.Z + headD * 0.35f),
            new Vector3(headCenter.X + headW + 0.01f, topY - 0.01f, headCenter.Z + headD * 0.35f),
            new Vector3(headCenter.X + headW * 0.6f, topY + 0.03f, headCenter.Z + headD * 0.15f),
            new Vector3(headCenter.X - headW * 0.6f, topY + 0.03f, headCenter.Z + headD * 0.15f),
            hair, hair, hair, hair);
        // small volume bump
        AddTriangle(st, topA, topB, topPeak, hair, hair, hair);
        AddTriangle(st, topB, topC, topPeak, hair, hair, hair);
        AddTriangle(st, topC, topD, topPeak, hair, hair, hair);
        AddTriangle(st, topD, topA, topPeak, hair, hair, hair);

        if (longHair)
        {
            // Back hair panel (sun-hat sundress tourist).
            AddQuad(st,
                new Vector3(headCenter.X - headW * 0.9f, topY - 0.02f, headCenter.Z - headD - 0.015f),
                new Vector3(headCenter.X + headW * 0.9f, topY - 0.02f, headCenter.Z - headD - 0.015f),
                new Vector3(headCenter.X + headW * 0.7f, headCenter.Y - 0.10f, headCenter.Z - headD - 0.03f),
                new Vector3(headCenter.X - headW * 0.7f, headCenter.Y - 0.10f, headCenter.Z - headD - 0.03f),
                hair, hair, hair, hair);
        }
    }

    private static void AddCap(SurfaceTool st, Vector3 headCenter, float headW, float headH, float headD, Color capColor, Color capDark)
    {
        // Baseball cap: crown sits above hair, brim projects forward (+Z).
        float crownY = headCenter.Y + headH * 0.52f;
        AddBox(st, new Vector3(headCenter.X, crownY + 0.035f, headCenter.Z - headD * 0.05f),
            new Vector3(headW * 1.05f, 0.04f, headD * 1.0f), capColor, capDark);
        AddQuad(st,
            new Vector3(headCenter.X - headW * 0.95f, crownY + 0.01f, headCenter.Z + headD * 0.55f),
            new Vector3(headCenter.X + headW * 0.95f, crownY + 0.01f, headCenter.Z + headD * 0.55f),
            new Vector3(headCenter.X + headW * 0.85f, crownY + 0.015f, headCenter.Z + headD * 1.55f),
            new Vector3(headCenter.X - headW * 0.85f, crownY + 0.015f, headCenter.Z + headD * 1.55f),
            capDark, capDark, capDark, capDark);
    }

    private static void AddSunHat(SurfaceTool st, Vector3 headCenter, float headW, float headH, float headD, Color hatColor, Color bandColor)
    {
        // Wide-brim sun hat: big readable Miami silhouette.
        float brimY = headCenter.Y + headH * 0.56f;
        AddBox(st, new Vector3(headCenter.X, brimY, headCenter.Z),
            new Vector3(headW * 1.95f, 0.012f, headD * 1.95f), hatColor, hatColor);
        AddBox(st, new Vector3(headCenter.X, brimY + 0.055f, headCenter.Z - headD * 0.05f),
            new Vector3(headW * 1.0f, 0.055f, headD * 1.0f), hatColor, bandColor);
    }

    private static void AddBucketHat(SurfaceTool st, Vector3 headCenter, float headW, float headH, float headD, Color hatColor, Color hatDark)
    {
        // Bucket hat: softer brim than cap, distinct vacation silhouette.
        float brimY = headCenter.Y + headH * 0.54f;
        AddBox(st, new Vector3(headCenter.X, brimY, headCenter.Z),
            new Vector3(headW * 1.45f, 0.012f, headD * 1.45f), hatColor, hatDark);
        AddBox(st, new Vector3(headCenter.X, brimY + 0.055f, headCenter.Z - headD * 0.02f),
            new Vector3(headW * 0.98f, 0.055f, headD * 0.98f), hatColor, hatDark);
    }

    private static void AddDress(SurfaceTool st, Vector3 waistCenter, float topW, float bottomW, float topD, float bottomD, float length, Color topColor, Color hemColor)
    {
        float yTop = waistCenter.Y;
        float yBot = waistCenter.Y - length;
        Vector3 t0 = waistCenter + new Vector3(-topW, 0.0f, -topD);
        Vector3 t1 = waistCenter + new Vector3(topW, 0.0f, -topD);
        Vector3 t2 = waistCenter + new Vector3(topW, 0.0f, topD);
        Vector3 t3 = waistCenter + new Vector3(-topW, 0.0f, topD);
        Vector3 b0 = new Vector3(waistCenter.X - bottomW, yBot, waistCenter.Z - bottomD);
        Vector3 b1 = new Vector3(waistCenter.X + bottomW, yBot, waistCenter.Z - bottomD);
        Vector3 b2 = new Vector3(waistCenter.X + bottomW, yBot, waistCenter.Z + bottomD);
        Vector3 b3 = new Vector3(waistCenter.X - bottomW, yBot, waistCenter.Z + bottomD);
        // sides
        AddQuad(st, t0, t1, b1, b0, topColor, topColor, hemColor, hemColor); // back
        AddQuad(st, t1, t2, b2, b1, topColor, topColor, hemColor, hemColor); // right
        AddQuad(st, t2, t3, b3, b2, topColor, topColor, hemColor, hemColor); // front
        AddQuad(st, t3, t0, b0, b3, topColor, topColor, hemColor, hemColor); // left
        // hem cap (bottom)
        AddQuad(st, b0, b1, b2, b3, hemColor, hemColor, hemColor, hemColor);
    }

    private static void AddFoot(SurfaceTool st, Vector3 center, float halfW, float halfH, float halfD, Color color)
    {
        AddBox(st, center, new Vector3(halfW, halfH, halfD), color, color);
    }

    private static void AddShadow(SurfaceTool st, Vector3 center, float halfW, float halfD)
    {
        // Flat diamond-ish shadow on ground.
        AddQuad(st,
            center + new Vector3(-halfW, 0.0f, 0.0f),
            center + new Vector3(0.0f, 0.0f, -halfD),
            center + new Vector3(halfW, 0.0f, 0.0f),
            center + new Vector3(0.0f, 0.0f, halfD),
            Shadow, Shadow, Shadow, Shadow);
    }

    private static void AddLimb(SurfaceTool st, Vector3 top, Vector3 bottom, float topR, float botR, Color topColor, Color botColor)
    {
        // Tapered 4-sided prism (no caps) for a stylized limb.
        Vector3 dir = bottom - top;
        if (dir.LengthSquared() < 0.0001f) return;
        // Build a local frame.
        Vector3 up = dir.Normalized();
        Vector3 refAxis = Mathf.Abs(up.Dot(Vector3.Forward)) < 0.95f ? Vector3.Forward : Vector3.Right;
        Vector3 right = up.Cross(refAxis).Normalized();
        Vector3 forward = right.Cross(up).Normalized();

        Vector3 t0 = top + (-right - forward) * topR;
        Vector3 t1 = top + (right - forward) * topR;
        Vector3 t2 = top + (right + forward) * topR;
        Vector3 t3 = top + (-right + forward) * topR;
        Vector3 b0 = bottom + (-right - forward) * botR;
        Vector3 b1 = bottom + (right - forward) * botR;
        Vector3 b2 = bottom + (right + forward) * botR;
        Vector3 b3 = bottom + (-right + forward) * botR;

        AddQuad(st, t0, t1, b1, b0, topColor, topColor, botColor, botColor); // back (-Z local)
        AddQuad(st, t1, t2, b2, b1, topColor, topColor, botColor, botColor); // right
        AddQuad(st, t2, t3, b3, b2, topColor, topColor, botColor, botColor); // front (+Z local)
        AddQuad(st, t3, t0, b0, b3, topColor, topColor, botColor, botColor); // left
    }

    private static void AddBox(SurfaceTool st, Vector3 center, Vector3 halfExtents, Color topColor, Color bottomColor)
    {
        Vector3 c = center;
        Vector3 h = halfExtents;
        Vector3 p000 = c + new Vector3(-h.X, -h.Y, -h.Z);
        Vector3 p100 = c + new Vector3(h.X, -h.Y, -h.Z);
        Vector3 p110 = c + new Vector3(h.X, h.Y, -h.Z);
        Vector3 p010 = c + new Vector3(-h.X, h.Y, -h.Z);
        Vector3 p001 = c + new Vector3(-h.X, -h.Y, h.Z);
        Vector3 p101 = c + new Vector3(h.X, -h.Y, h.Z);
        Vector3 p111 = c + new Vector3(h.X, h.Y, h.Z);
        Vector3 p011 = c + new Vector3(-h.X, h.Y, h.Z);

        // front (+Z)
        AddQuad(st, p001, p101, p111, p011, bottomColor, bottomColor, topColor, topColor);
        // back (-Z)
        AddQuad(st, p100, p000, p010, p110, bottomColor, bottomColor, topColor, topColor);
        // right (+X)
        AddQuad(st, p101, p100, p110, p111, bottomColor, bottomColor, topColor, topColor);
        // left (-X)
        AddQuad(st, p000, p001, p011, p010, bottomColor, bottomColor, topColor, topColor);
        // top (+Y)
        AddQuad(st, p011, p111, p110, p010, topColor, topColor, topColor, topColor);
        // bottom (-Y)
        AddQuad(st, p000, p100, p101, p001, bottomColor, bottomColor, bottomColor, bottomColor);
    }

    private static void AddTaperedBox(SurfaceTool st, Vector3 center, Vector3 bottomHalf, Vector3 topHalf, Color bottomColor, Color topColor)
    {
        // A box that transitions from bottomHalf at bottom to topHalf at top.
        Vector3 c = center;
        float y0 = c.Y - bottomHalf.Y;
        float y1 = c.Y + bottomHalf.Y; // use bottomHalf.Y as half-height
        // bottom corners
        Vector3 b000 = new Vector3(c.X - bottomHalf.X, y0, c.Z - bottomHalf.Z);
        Vector3 b100 = new Vector3(c.X + bottomHalf.X, y0, c.Z - bottomHalf.Z);
        Vector3 b101 = new Vector3(c.X + bottomHalf.X, y0, c.Z + bottomHalf.Z);
        Vector3 b001 = new Vector3(c.X - bottomHalf.X, y0, c.Z + bottomHalf.Z);
        // top corners
        Vector3 t010 = new Vector3(c.X - topHalf.X, y1, c.Z - topHalf.Z);
        Vector3 t110 = new Vector3(c.X + topHalf.X, y1, c.Z - topHalf.Z);
        Vector3 t111 = new Vector3(c.X + topHalf.X, y1, c.Z + topHalf.Z);
        Vector3 t011 = new Vector3(c.X - topHalf.X, y1, c.Z + topHalf.Z);

        // front (+Z)
        AddQuad(st, b001, b101, t111, t011, bottomColor, bottomColor, topColor, topColor);
        // back (-Z)
        AddQuad(st, b100, b000, t010, t110, bottomColor, bottomColor, topColor, topColor);
        // right (+X)
        AddQuad(st, b101, b100, t110, t111, bottomColor, bottomColor, topColor, topColor);
        // left (-X)
        AddQuad(st, b000, b001, t011, t010, bottomColor, bottomColor, topColor, topColor);
        // top
        AddQuad(st, t011, t111, t110, t010, topColor, topColor, topColor, topColor);
        // bottom
        AddQuad(st, b000, b100, b101, b001, bottomColor, bottomColor, bottomColor, bottomColor);
    }

    private static void AddQuad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
        Color ca, Color cb, Color cc, Color cd)
    {
        AddTaggedVertex(st, a, ca);
        AddTaggedVertex(st, b, cb);
        AddTaggedVertex(st, c, cc);
        AddTaggedVertex(st, a, ca);
        AddTaggedVertex(st, c, cc);
        AddTaggedVertex(st, d, cd);
    }

    private static void AddTriangle(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c,
        Color ca, Color cb, Color cc)
    {
        AddTaggedVertex(st, a, ca);
        AddTaggedVertex(st, b, cb);
        AddTaggedVertex(st, c, cc);
    }

    private static void AddTaggedVertex(SurfaceTool st, Vector3 point, Color color)
    {
        st.SetUV(new Vector2(Mathf.Clamp(point.Y / _tagHeight, 0f, 1f), _tagPhase));
        st.SetColor(color);
        st.AddVertex(point);
    }

    private static Color Darken(Color c, float factor)
    {
        return new Color(c.R * factor, c.G * factor, c.B * factor, c.A);
    }
}
