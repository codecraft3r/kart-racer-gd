using Godot;

/// <summary>
/// Shared taxi-cockpit HUD look: chamfered ink panels, 2 px cream borders, role accents.
/// Static helpers only; no per-frame allocations.
/// </summary>
public static class VisualTheme
{
    // Palette (see docs/pain-taxi-visual-direction.md)
    public static readonly Color Ink = new Color("100b26");
    public static readonly Color InkPanel = new Color(0.063f, 0.043f, 0.149f, 0.88f); // #100B26 ~88%
    public static readonly Color InkPanelSoft = new Color(0.063f, 0.043f, 0.149f, 0.72f);
    public static readonly Color Cream = new Color("fff3d6");
    public static readonly Color CreamDim = new Color(1.0f, 0.953f, 0.839f, 0.62f);
    public static readonly Color CabYellow = new Color("ffc400");
    public static readonly Color Cyan = new Color("35e6ff");
    public static readonly Color Coral = new Color("ff4f64");
    public static readonly Color Lime = new Color("a7f432");
    public static readonly Color Magenta = new Color("ff3ea5");
    public static readonly Color WhiteHot = new Color("fffdf2");

    public const float BorderWidth = 2.0f;
    public const float Chamfer = 10.0f;

    // Reusable buffer for a chamfered octagon (8 points).
    private static readonly Vector2[] ChamferBuf = new Vector2[8];
    private static readonly Vector2[] LineBuf = new Vector2[2];

    /// <summary>Draws a chamfered panel (filled + border). No allocations.</summary>
    public static void DrawPanel(CanvasItem canvas, Rect2 rect, Color fill, Color border, float chamfer = Chamfer, float borderWidth = BorderWidth)
    {
        if (rect.Size.X < 4.0f || rect.Size.Y < 4.0f)
            return;
        float c = Mathf.Clamp(chamfer, 0.0f, Mathf.Min(rect.Size.X, rect.Size.Y) * 0.5f - 1.0f);
        float x = rect.Position.X;
        float y = rect.Position.Y;
        float r = rect.End.X;
        float b = rect.End.Y;
        ChamferBuf[0] = new Vector2(x + c, y);
        ChamferBuf[1] = new Vector2(r - c, y);
        ChamferBuf[2] = new Vector2(r, y + c);
        ChamferBuf[3] = new Vector2(r, b - c);
        ChamferBuf[4] = new Vector2(r - c, b);
        ChamferBuf[5] = new Vector2(x + c, b);
        ChamferBuf[6] = new Vector2(x, b - c);
        ChamferBuf[7] = new Vector2(x, y + c);
        canvas.DrawColoredPolygon(ChamferBuf, fill);
        DrawPolylineClosed(canvas, ChamferBuf, 8, border, borderWidth);
    }

    /// <summary>Draws a chamfered panel with a small accent tab on the top-left edge.</summary>
    public static void DrawPanelWithAccent(CanvasItem canvas, Rect2 rect, Color fill, Color border, Color accent, float chamfer = Chamfer)
    {
        DrawPanel(canvas, rect, fill, border, chamfer);
        float c = Mathf.Clamp(chamfer, 0.0f, Mathf.Min(rect.Size.X, rect.Size.Y) * 0.5f - 1.0f);
        float tabW = Mathf.Min(44.0f, rect.Size.X - c * 2.0f - 8.0f);
        if (tabW > 4.0f)
            canvas.DrawRect(new Rect2(rect.Position.X + c + 6.0f, rect.Position.Y + 2.0f, tabW, 3.0f), accent);
    }

    private static void DrawPolylineClosed(CanvasItem canvas, Vector2[] pts, int count, Color color, float width)
    {
        for (int i = 0; i < count; i++)
        {
            Vector2 a = pts[i];
            Vector2 b = pts[(i + 1) % count];
            LineBuf[0] = a;
            LineBuf[1] = b;
            canvas.DrawPolyline(LineBuf, color, width, true);
        }
    }

    /// <summary>StyleBox for UI panels (non-canvas-drawn Controls). Consistent 2px border, ink fill.</summary>
    public static StyleBoxFlat MakePanelStyle(Color? accent = null)
    {
        Color a = accent ?? Cream;
        var style = new StyleBoxFlat
        {
            BgColor = InkPanel,
            BorderColor = a * new Color(1, 1, 1, 0.55f),
            BorderWidthLeft = (int)BorderWidth,
            BorderWidthRight = (int)BorderWidth,
            BorderWidthTop = (int)BorderWidth,
            BorderWidthBottom = (int)BorderWidth,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomLeft = 2,
            CornerRadiusBottomRight = 2,
            ContentMarginLeft = 10,
            ContentMarginRight = 10,
            ContentMarginTop = 4,
            ContentMarginBottom = 4,
        };
        return style;
    }

    public static StyleBoxFlat MakeHudPillStyle(Color accent)
    {
        var style = new StyleBoxFlat
        {
            BgColor = InkPanel,
            BorderColor = accent * new Color(1, 1, 1, 0.70f),
            BorderWidthLeft = (int)BorderWidth,
            BorderWidthRight = (int)BorderWidth,
            BorderWidthTop = (int)BorderWidth,
            BorderWidthBottom = (int)BorderWidth,
            CornerRadiusTopLeft = 2,
            CornerRadiusTopRight = 2,
            CornerRadiusBottomLeft = 2,
            CornerRadiusBottomRight = 2,
            ContentMarginLeft = 12,
            ContentMarginRight = 12,
            ContentMarginTop = 4,
            ContentMarginBottom = 4,
        };
        return style;
    }
}
