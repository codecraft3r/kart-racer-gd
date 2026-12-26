using Godot;

internal partial class RideTag : Control
{
    private const float DesignW = 300f;
    private const float DesignH = 66f;
    private const float TextLeft = 74f;
    private const float TextRight = 276f;
    private const float TextWidth = TextRight - TextLeft;

    private const int TitleSize = 25;
    private const int TypeSize = 14;
    private const int FareSize = 18;
    private const int BaseSize = 12;
    private const string BaseLabel = "BASE";

    // Static geometry (no per-draw allocations).
    private static readonly Vector2[] CardPoly =
    {
        new Vector2(10f, 4f),
        new Vector2(296f, 4f),
        new Vector2(286f, 62f),
        new Vector2(0f, 62f)
    };

    private static readonly Vector2[] CardInnerPoly =
    {
        new Vector2(12f, 6f),
        new Vector2(294f, 6f),
        new Vector2(284.5f, 60f),
        new Vector2(2.5f, 60f)
    };

    private static readonly Vector2[] CardShadowPoly =
    {
        new Vector2(12f, 6f),
        new Vector2(298f, 6f),
        new Vector2(288f, 64f),
        new Vector2(2f, 64f)
    };

    private static readonly Vector2[] StripePoly =
    {
        new Vector2(6f, 8f),
        new Vector2(64f, 8f),
        new Vector2(58f, 58f),
        new Vector2(0f, 58f)
    };

    private static readonly Vector2[] StripeInnerPoly =
    {
        new Vector2(8f, 10f),
        new Vector2(62f, 10f),
        new Vector2(56.5f, 56f),
        new Vector2(2.5f, 56f)
    };

    // Portrait geometry (flat retro bust, designed to sit inside stripe).
    private static readonly Vector2[] HairPoly =
    {
        new Vector2(20f, 24f),
        new Vector2(24f, 16f),
        new Vector2(34f, 12f),
        new Vector2(46f, 14f),
        new Vector2(50f, 22f),
        new Vector2(48f, 28f),
        new Vector2(44f, 22f),
        new Vector2(34f, 20f),
        new Vector2(24f, 24f),
        new Vector2(22f, 30f)
    };

    private static readonly Vector2[] CollarPoly =
    {
        new Vector2(24f, 56f),
        new Vector2(30f, 46f),
        new Vector2(36f, 43f),
        new Vector2(42f, 46f),
        new Vector2(48f, 56f)
    };

    private static readonly Vector2[] JacketLeftPoly =
    {
        new Vector2(12f, 56f),
        new Vector2(20f, 48f),
        new Vector2(30f, 46f),
        new Vector2(24f, 56f)
    };

    private static readonly Vector2[] JacketRightPoly =
    {
        new Vector2(48f, 56f),
        new Vector2(42f, 46f),
        new Vector2(52f, 48f),
        new Vector2(58f, 56f)
    };

    private static readonly Color Ink = new Color(0.035f, 0.067f, 0.161f, 1.0f);
    private static readonly Color CardShadow = new Color(0.012f, 0.020f, 0.055f, 0.55f);
    private static readonly Color CardFace = new Color(0.043f, 0.082f, 0.188f, 0.97f);
    private static readonly Color CardEdge = new Color(0.071f, 0.125f, 0.239f, 0.98f);
    private static readonly Color Rim = new Color(0.161f, 0.239f, 0.400f, 0.95f);
    private static readonly Color RimSoft = new Color(0.161f, 0.239f, 0.400f, 0.55f);
    private static readonly Color Cream = new Color(1.0f, 0.973f, 0.898f, 1.0f);
    private static readonly Color CreamFaint = new Color(1.0f, 0.973f, 0.898f, 0.30f);
    private static readonly Color Cyan = new Color(0.475f, 0.961f, 0.980f, 1.0f);
    private static readonly Color CyanDim = new Color(0.475f, 0.961f, 0.980f, 0.62f);
    private static readonly Color Gold = new Color(1.0f, 0.796f, 0.259f, 1.0f);
    private static readonly Color StripeInner = new Color(0.027f, 0.051f, 0.118f, 0.97f);
    private static readonly Color Skin = new Color(0.96f, 0.78f, 0.62f, 1.0f);
    private static readonly Color SkinShadow = new Color(0.84f, 0.62f, 0.50f, 1.0f);
    private static readonly Color SkinShadeSoft = new Color(0.84f, 0.62f, 0.50f, 0.35f);
    private static readonly Color Hair = new Color(0.10f, 0.07f, 0.13f, 1.0f);
    private static readonly Color Shade = new Color(0.03f, 0.05f, 0.10f, 1.0f);
    private static readonly Color ShadeLens = new Color(0.12f, 0.22f, 0.34f, 1.0f);
    private static readonly Color LensGlint = new Color(0.80f, 0.95f, 1.0f, 0.65f);
    private static readonly Color Jacket = new Color(0.10f, 0.16f, 0.29f, 1.0f);
    private static readonly Color Collar = new Color(0.17f, 0.27f, 0.44f, 1.0f);
    private static readonly Color NoseShadow = new Color(0.62f, 0.42f, 0.34f, 0.85f);
    private static readonly Color Mouth = new Color(0.72f, 0.42f, 0.42f, 0.75f);

    private Font _titleFont, _bodyFont;
    private string _district = string.Empty, _kind = string.Empty;
    private string _baseFareText = string.Empty;
    private int _baseFare;
    private int _titleSize = TitleSize;
    private float _baseFareWidth;
    private bool _hasBase;
    private Color _trimColor = Cyan;

    public RideTag()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(DesignW, DesignH);
    }

    internal void WarmOpening(FontFile title, FontFile body)
    {
        if (DisplayServer.GetName() == "headless" || title == null || body == null) return;
        // The first passenger uses four sizes that the main menu never draws.
        static void Warm(FontFile font, int size, string text)
        {
            foreach (char ch in text)
                font.RenderGlyph(0, new Vector2I(size, 0), font.GetGlyphIndex(size, ch, 0));
        }
        Warm(title, TitleSize, "Harbour Centre");
        Warm(title, TypeSize, "MINA");
        Warm(body, FareSize, "$0123456789");
        Warm(body, BaseSize, "BASE");
        SetRide("Harbour Centre", "MINA", 220, title, body);
    }

    internal void SetRide(string district, string kind, int baseFare, Font title, Font body)
    {
        string nextDistrict = district ?? string.Empty;
        string nextKind = kind ?? string.Empty;
        if (nextDistrict == _district && nextKind == _kind && baseFare == _baseFare
            && title == _titleFont && body == _bodyFont)
            return;
        _district = nextDistrict;
        _kind = nextKind;
        _baseFare = baseFare;
        _titleFont = title;
        _bodyFont = body;
        _hasBase = baseFare > 0;
        _baseFareText = _hasBase ? $"${baseFare:N0}" : string.Empty;
        _trimColor = nextKind == "GOLD" ? Gold : Cyan;

        Font titleFont = title ?? ThemeDB.FallbackFont;
        Font bodyFont = body ?? ThemeDB.FallbackFont;
        _titleSize = FitTitleSize(titleFont);
        _baseFareWidth = _hasBase
            ? bodyFont.GetStringSize(_baseFareText, HorizontalAlignment.Left, -1, FareSize).X
            : 0f;
        QueueRedraw();
    }

    private int FitTitleSize(Font font)
    {
        if (font == null)
            return TitleSize;
        for (int size = TitleSize; size > 17; size -= 2)
        {
            if (font.GetStringSize(_district, HorizontalAlignment.Left, -1, size).X <= TextWidth)
                return size;
        }
        return 17;
    }

    public override void _Draw()
    {
        Vector2 size = Size;
        if (size.X < 8f || size.Y < 8f)
            return;

        float s = Mathf.Min(size.X / DesignW, size.Y / DesignH);
        Vector2 o = (size - new Vector2(DesignW * s, DesignH * s)) * 0.5f;
        DrawSetTransform(o, 0f, new Vector2(s, s));

        // Hard offset shadow and angled card body.
        DrawColoredPolygon(CardShadowPoly, CardShadow);
        DrawColoredPolygon(CardPoly, CardEdge);
        DrawColoredPolygon(CardInnerPoly, CardFace);
        DrawPolyline(CardPoly, Rim, 1.6f, true);
        DrawPolyline(CardInnerPoly, RimSoft, 1.0f, true);
        DrawLine(new Vector2(16f, 6.5f), new Vector2(291f, 6.5f), RimSoft, 1.0f, true);

        // Inset portrait stripe; its rim carries the fare-type accent.
        DrawColoredPolygon(StripePoly, _trimColor);
        DrawColoredPolygon(StripeInnerPoly, StripeInner);
        DrawPolyline(StripePoly, CreamFaint, 1.0f, true);
        DrawPortrait();
        DrawLine(new Vector2(69f, 8f), new Vector2(65f, 58f), RimSoft, 1.0f, true);

        Font title = _titleFont ?? ThemeDB.FallbackFont;
        Font body = _bodyFont ?? ThemeDB.FallbackFont;

        // Fare type eyebrow: small accent square, label, then a divided rule.
        DrawRect(new Rect2(TextLeft, 11f, 5f, 5f), _trimColor);
        DrawString(title, new Vector2(TextLeft + 11f, 18f), _kind,
            HorizontalAlignment.Left, TextWidth - 11f, TypeSize, _trimColor);
        DrawLine(new Vector2(TextLeft, 21.5f), new Vector2(TextLeft + 30f, 21.5f), _trimColor, 2.0f, true);
        DrawLine(new Vector2(TextLeft + 30f, 21.5f), new Vector2(TextRight, 21.5f), RimSoft, 1.0f, true);

        // Destination is the primary reading; the hard offset keeps it crisp at 720p.
        float titleY = _hasBase ? 41f : 45f;
        DrawString(title, new Vector2(TextLeft + 1.5f, titleY + 1.5f), _district,
            HorizontalAlignment.Left, TextWidth, _titleSize, Ink);
        DrawString(title, new Vector2(TextLeft, titleY), _district,
            HorizontalAlignment.Left, TextWidth, _titleSize, Cream);

        // Base fare is the warm secondary; BASE stays a quiet cool label.
        if (_hasBase)
        {
            DrawString(body, new Vector2(TextLeft, 58f), _baseFareText,
                HorizontalAlignment.Left, -1, FareSize, Gold);
            DrawString(body, new Vector2(TextLeft + _baseFareWidth + 7f, 58f), BaseLabel,
                HorizontalAlignment.Left, -1, BaseSize, CyanDim);
        }

        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    private void DrawPortrait()
    {
        // Shoulders / jacket.
        DrawColoredPolygon(JacketLeftPoly, Jacket);
        DrawColoredPolygon(JacketRightPoly, Jacket);
        DrawColoredPolygon(CollarPoly, Collar);

        // Neck.
        DrawRect(new Rect2(32f, 40f, 8f, 8f), SkinShadow);
        DrawRect(new Rect2(32f, 40f, 8f, 4f), Skin);

        // Head.
        DrawCircle(new Vector2(36f, 31f), 13f, Skin);
        DrawCircle(new Vector2(40f, 33f), 10f, SkinShadeSoft);

        // Hair (flat retro shape).
        DrawColoredPolygon(HairPoly, Hair);
        DrawRect(new Rect2(24f, 14f, 20f, 5f), Hair);

        // Sunglasses.
        DrawRect(new Rect2(24f, 27f, 10f, 6f), Shade);
        DrawRect(new Rect2(38f, 27f, 10f, 6f), Shade);
        DrawRect(new Rect2(34f, 29f, 4f, 2f), Shade);
        DrawRect(new Rect2(25f, 28f, 8f, 4f), ShadeLens);
        DrawRect(new Rect2(39f, 28f, 8f, 4f), ShadeLens);
        // Tiny lens glint.
        DrawLine(new Vector2(26f, 29f), new Vector2(29f, 29f), LensGlint, 1.0f, true);
        DrawLine(new Vector2(40f, 29f), new Vector2(43f, 29f), LensGlint, 1.0f, true);

        // Nose and mouth hints.
        DrawLine(new Vector2(36f, 33f), new Vector2(35f, 36f), NoseShadow, 1.0f, true);
        float smile = _trimColor == Gold ? 2.0f : 1.2f;
        DrawLine(new Vector2(33f, 38.5f), new Vector2(36f, 38.5f + smile), Mouth, 1.2f, true);
        DrawLine(new Vector2(36f, 38.5f + smile), new Vector2(39f, 38.5f), Mouth, 1.2f, true);

        // Fare-type lapel pin.
        DrawRect(new Rect2(36f, 49f, 3f, 3f), _trimColor);
    }
}
