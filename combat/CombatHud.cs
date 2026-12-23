using Godot;
using System;

public partial class CombatHud : CanvasLayer
{
    private CombatHudDraw _draw;

    public override void _Ready()
    {
        Layer = 10;
        _draw = new CombatHudDraw();
        _draw.Name = "CombatHudDraw";
        _draw.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _draw.MouseFilter = Control.MouseFilterEnum.Ignore;
        AddChild(_draw);
    }

    public void ShowCombat(
        in AimSolution solution,
        ResolvedWeaponStats stats,
        int magazine,
        int reserve,
        int gadgetCharges,
        float gadgetCooldown01,
        CombatStance stance,
        bool reloading,
        float spreadDegrees)
    {
        if (_draw == null)
            return;

        _draw.Visible = true;
        _draw.UpdateState(solution, stats, magazine, reserve, gadgetCharges, gadgetCooldown01, stance, reloading, spreadDegrees);
    }

    public void HideCombat()
    {
        if (_draw == null)
            return;

        _draw.Visible = false;
        _draw.ResetState();
    }
}

public partial class CombatHudDraw : Control
{
    private static readonly Color Ivory = new Color(0.97f, 0.95f, 0.88f, 0.96f);
    private static readonly Color IvoryDim = new Color(0.97f, 0.95f, 0.88f, 0.42f);
    private static readonly Color Coral = new Color(1.0f, 0.42f, 0.36f, 0.98f);
    private static readonly Color CoralDim = new Color(1.0f, 0.42f, 0.36f, 0.35f);
    private static readonly Color Cyan = new Color(0.35f, 0.92f, 1.0f, 0.98f);
    private static readonly Color CyanDim = new Color(0.35f, 0.92f, 1.0f, 0.30f);
    private static readonly Color Amber = new Color(1.0f, 0.74f, 0.24f, 0.98f);
    private static readonly Color AmberDim = new Color(1.0f, 0.74f, 0.24f, 0.30f);
    private static readonly Color PanelBg = new Color(0.06f, 0.05f, 0.10f, 0.58f);
    private static readonly Color PanelEdge = new Color(0.96f, 0.90f, 0.72f, 0.52f);
    private static readonly Color TextMain = new Color(0.97f, 0.95f, 0.88f, 0.96f);
    private static readonly Color TextDim = new Color(0.97f, 0.95f, 0.88f, 0.62f);

    private Font _font;
    private AimSolution _solution;
    private ResolvedWeaponStats _stats;
    private int _magazine;
    private int _reserve;
    private int _gadgetCharges;
    private float _gadgetCooldown01;
    private CombatStance _stance;
    private bool _reloading;
    private float _spreadDegrees;
    private float _breathTime;

    // Cached strings/state to avoid per-frame allocations.
    private int _cachedMag = int.MinValue;
    private int _cachedReserve = int.MinValue;
    private bool _cachedReloading;
    private string _ammoText = string.Empty;
    private string _weaponLabel = string.Empty;
    private string _cachedWeaponId = string.Empty;
    private int _cachedGadgetCharges = int.MinValue;
    private int _cachedGadgetCooldownPct = int.MinValue;
    private string _gadgetText = string.Empty;
    private CombatStance _cachedStance = (CombatStance)(-1);
    private string _stanceText = string.Empty;

    // Cached draw buffers.
    private readonly Vector2[] _lineBuf = new Vector2[2];
    private readonly Vector2[] _arcBuf = new Vector2[24];

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetProcess(true);
        _font = ThemeDB.FallbackFont;
    }

    public override void _Process(double delta)
    {
        if (!Visible)
            return;

        bool reducedMotion = AccessibilitySettings.ReducedMotion;
        if (!reducedMotion)
        {
            _breathTime += (float)delta;
            if (_breathTime > 1000.0f)
                _breathTime = Mathf.PosMod(_breathTime, Mathf.Tau * 10.0f);
        }
        else
        {
            _breathTime = 0.0f;
        }

        QueueRedraw();
    }

    public void UpdateState(
        in AimSolution solution,
        ResolvedWeaponStats stats,
        int magazine,
        int reserve,
        int gadgetCharges,
        float gadgetCooldown01,
        CombatStance stance,
        bool reloading,
        float spreadDegrees)
    {
        _solution = solution;
        _stats = stats;
        _magazine = magazine;
        _reserve = reserve;
        _gadgetCharges = gadgetCharges;
        _gadgetCooldown01 = Mathf.Clamp(gadgetCooldown01, 0.0f, 1.0f);
        _stance = stance;
        _reloading = reloading;
        _spreadDegrees = spreadDegrees;
        EnsureCachedStrings();
    }

    public void ResetState()
    {
        _solution = default;
        _stats = null;
        _reloading = false;
        _spreadDegrees = 0.0f;
        _breathTime = 0.0f;
        _cachedMag = int.MinValue;
        _cachedReserve = int.MinValue;
        _cachedReloading = false;
        _ammoText = string.Empty;
        _weaponLabel = string.Empty;
        _cachedWeaponId = string.Empty;
        _gadgetText = string.Empty;
        _cachedGadgetCharges = int.MinValue;
        _cachedGadgetCooldownPct = int.MinValue;
        _stanceText = string.Empty;
        _cachedStance = (CombatStance)(-1);
    }

    private void EnsureCachedStrings()
    {
        if (_stats == null)
        {
            if (_cachedWeaponId.Length != 0)
            {
                _cachedWeaponId = string.Empty;
                _weaponLabel = string.Empty;
            }
        }
        else if (!string.Equals(_cachedWeaponId, _stats.Id, StringComparison.Ordinal))
        {
            _cachedWeaponId = _stats.Id ?? string.Empty;
            _weaponLabel = string.IsNullOrEmpty(_stats.ShortLabel) ? (_stats.DisplayName ?? string.Empty) : _stats.ShortLabel;
        }

        if (_cachedMag != _magazine || _cachedReserve != _reserve || _cachedReloading != _reloading)
        {
            _cachedMag = _magazine;
            _cachedReserve = _reserve;
            _cachedReloading = _reloading;
            _ammoText = _reloading
                ? string.Concat(_magazine.ToString(), " / ", _reserve.ToString(), "  RELOADING")
                : string.Concat(_magazine.ToString(), " / ", _reserve.ToString());
        }

        int cooldownPct = Mathf.Clamp(Mathf.RoundToInt(_gadgetCooldown01 * 100.0f), 0, 100);
        if (_cachedGadgetCharges != _gadgetCharges || _cachedGadgetCooldownPct != cooldownPct)
        {
            _cachedGadgetCharges = _gadgetCharges;
            _cachedGadgetCooldownPct = cooldownPct;
            _gadgetText = cooldownPct > 0
                ? string.Concat("GADGET ", _gadgetCharges.ToString(), "  ", cooldownPct.ToString(), "%")
                : string.Concat("GADGET ", _gadgetCharges.ToString());
        }

        if (_cachedStance != _stance)
        {
            _cachedStance = _stance;
            _stanceText = StanceLabel(_stance);
        }
    }

    private static string StanceLabel(CombatStance stance)
    {
        switch (stance)
        {
            case CombatStance.GunOut:
                return "GUN-OUT";
            case CombatStance.BrakingToExit:
                return "BRAKING";
            case CombatStance.StreetStance:
                return "STREET";
            case CombatStance.ReturnDash:
                return "RETURN";
            case CombatStance.KnockedDown:
                return "DOWN";
            default:
                return "DRIVE";
        }
    }

    public override void _Draw()
    {
        if (!Visible)
            return;

        Vector2 size = Size;
        if (size.X < 64.0f || size.Y < 64.0f)
            return;

        float breath = 0.0f;
        if (!AccessibilitySettings.ReducedMotion)
            breath = Mathf.Sin(_breathTime * 2.4f) * 1.5f;

        DrawReticle(size * 0.5f, breath);
        DrawReadout(size);
    }

    private void DrawReticle(Vector2 center, float breath)
    {
        ReticleState state = _solution.Reticle;
        float spread = Mathf.Clamp(_spreadDegrees, 0.0f, 12.0f);
        float radius = 16.0f + (spread * 1.8f) + breath;

        switch (state)
        {
            case ReticleState.Hostile:
                DrawHostileReticle(center, radius);
                break;
            case ReticleState.BreakPoint:
                DrawBreakPointReticle(center, radius);
                break;
            case ReticleState.Blocked:
                DrawBlockedReticle(center, radius);
                break;
            case ReticleState.FreeAim:
                DrawFreeAimReticle(center, radius, Ivory);
                break;
            default:
                DrawFreeAimReticle(center, radius, IvoryDim);
                break;
        }
    }

    private void DrawFreeAimReticle(Vector2 center, float radius, Color color)
    {
        // Ivory corner brackets.
        float arm = 9.0f;
        float gap = Mathf.Max(8.0f, radius * 0.55f);
        DrawCornerBracket(center, gap, arm, color);
        DrawDot(center, 1.4f, new Color(color, color.A * 0.75f));
    }

    private void DrawHostileReticle(Vector2 center, float radius)
    {
        // Coral brackets with a small chevron.
        float arm = 10.0f;
        float gap = Mathf.Max(9.0f, radius * 0.58f);
        DrawCornerBracket(center, gap, arm, Coral);
        DrawDot(center, 1.6f, Coral);

        // Chevron above center (downward-pointing).
        Vector2 tip = center + new Vector2(0.0f, -(gap + 10.0f));
        Vector2 left = tip + new Vector2(-6.0f, -6.0f);
        Vector2 right = tip + new Vector2(6.0f, -6.0f);
        DrawLine(left, tip, Coral, 2.0f, true);
        DrawLine(tip, right, Coral, 2.0f, true);
    }

    private void DrawBreakPointReticle(Vector2 center, float radius)
    {
        // Cyan segmented ring around the hit part.
        float ringR = Mathf.Max(14.0f, radius + 4.0f);
        float segment = Mathf.Pi / 3.5f;
        for (int i = 0; i < 4; i++)
        {
            float start = (i * (Mathf.Pi * 0.5f)) + (segment * 0.25f);
            float end = start + segment;
            DrawArc(center, ringR, start, end, 8, Cyan, 2.2f, true);
        }

        DrawDot(center, 1.5f, Cyan);
        // Small cross hairs to read as a part target.
        DrawLine(center + new Vector2(-ringR - 5.0f, 0.0f), center + new Vector2(-ringR + 1.0f, 0.0f), CyanDim, 1.5f, true);
        DrawLine(center + new Vector2(ringR - 1.0f, 0.0f), center + new Vector2(ringR + 5.0f, 0.0f), CyanDim, 1.5f, true);
        DrawLine(center + new Vector2(0.0f, -ringR - 5.0f), center + new Vector2(0.0f, -ringR + 1.0f), CyanDim, 1.5f, true);
        DrawLine(center + new Vector2(0.0f, ringR - 1.0f), center + new Vector2(0.0f, ringR + 5.0f), CyanDim, 1.5f, true);
    }

    private void DrawBlockedReticle(Vector2 center, float radius)
    {
        // Amber bar under the reticle; brackets collapse inward.
        float gap = Mathf.Max(6.0f, radius * 0.35f);
        float arm = 7.0f;
        DrawCornerBracket(center, gap, arm, Amber);

        float barHalfW = 12.0f;
        float barY = center.Y + gap + 10.0f;
        DrawLine(new Vector2(center.X - barHalfW, barY), new Vector2(center.X + barHalfW, barY), Amber, 2.6f, true);
        DrawLine(new Vector2(center.X - barHalfW + 2.0f, barY + 4.0f), new Vector2(center.X + barHalfW - 2.0f, barY + 4.0f), AmberDim, 1.6f, true);
    }

    private void DrawCornerBracket(Vector2 center, float gap, float arm, Color color)
    {
        // Top-left
        DrawBracketLine(new Vector2(center.X - gap, center.Y - gap), new Vector2(center.X - gap + arm, center.Y - gap), color);
        DrawBracketLine(new Vector2(center.X - gap, center.Y - gap), new Vector2(center.X - gap, center.Y - gap + arm), color);
        // Top-right
        DrawBracketLine(new Vector2(center.X + gap, center.Y - gap), new Vector2(center.X + gap - arm, center.Y - gap), color);
        DrawBracketLine(new Vector2(center.X + gap, center.Y - gap), new Vector2(center.X + gap, center.Y - gap + arm), color);
        // Bottom-left
        DrawBracketLine(new Vector2(center.X - gap, center.Y + gap), new Vector2(center.X - gap + arm, center.Y + gap), color);
        DrawBracketLine(new Vector2(center.X - gap, center.Y + gap), new Vector2(center.X - gap, center.Y + gap - arm), color);
        // Bottom-right
        DrawBracketLine(new Vector2(center.X + gap, center.Y + gap), new Vector2(center.X + gap - arm, center.Y + gap), color);
        DrawBracketLine(new Vector2(center.X + gap, center.Y + gap), new Vector2(center.X + gap, center.Y + gap - arm), color);
    }

    private void DrawBracketLine(Vector2 a, Vector2 b, Color color)
    {
        _lineBuf[0] = a;
        _lineBuf[1] = b;
        DrawPolyline(_lineBuf, color, 2.0f, true);
    }

    private void DrawDot(Vector2 center, float radius, Color color)
    {
        DrawCircle(center, radius, color);
    }
    private void DrawReadout(Vector2 size)
    {
        if (_stats == null && string.IsNullOrEmpty(_stanceText))
            return;

        Font font = _font;
        if (font == null)
            font = ThemeDB.FallbackFont;
        if (font == null)
            return;

        // Lift the readout above the bottom-right speedometer so both instruments
        // stay legible at 16:9 and ultrawide; the old bottom margin sat behind the dial.
        float panelWidth = 310.0f;
        float panelHeight = 74.0f;
        float marginRight = 20.0f;
        float marginBottom = 300.0f;
        float x = size.X - panelWidth - marginRight;
        float y = size.Y - panelHeight - marginBottom;
        if (x < 20.0f)
            x = 20.0f;
        if (y < 20.0f)
            y = 20.0f;

        Rect2 panel = new Rect2(x, y, panelWidth, panelHeight);
        DrawRect(panel, PanelBg);
        DrawRect(panel, PanelEdge, false, 2.0f);

        // Stance chip (top-left of panel).
        string stance = string.IsNullOrEmpty(_stanceText) ? "DRIVE" : _stanceText;
        float chipX = x + 10.0f;
        float chipY = y + 10.0f;
        float chipW = 72.0f;
        float chipH = 22.0f;
        Rect2 chip = new Rect2(chipX, chipY, chipW, chipH);
        Color chipColor = StanceColor(_stance);
        DrawRect(chip, new Color(chipColor, 0.12f));
        DrawRect(chip, new Color(chipColor, 0.80f), false, 1.5f);
        DrawString(font, new Vector2(chipX + 6.0f, chipY + 15.0f), stance, HorizontalAlignment.Left, chipW - 12.0f, 12, chipColor);

        // Weapon label.
        string weapon = string.IsNullOrEmpty(_weaponLabel) ? "ARMED" : _weaponLabel;
        DrawString(font, new Vector2(chipX + chipW + 12.0f, chipY + 15.0f), weapon, HorizontalAlignment.Left, panelWidth - chipW - 30.0f, 14, TextMain);

        // Ammo.
        string ammo = string.IsNullOrEmpty(_ammoText) ? "-- / --" : _ammoText;
        Color ammoColor = _reloading ? Amber : TextMain;
        DrawString(font, new Vector2(x + 10.0f, y + 50.0f), ammo, HorizontalAlignment.Left, 170.0f, 15, ammoColor);

        // Gadget status.
        string gadget = string.IsNullOrEmpty(_gadgetText) ? "GADGET 0" : _gadgetText;
        DrawString(font, new Vector2(x + 168.0f, y + 50.0f), gadget, HorizontalAlignment.Left, 122.0f, 12, TextDim);

        // Gadget recharge bar.
        float barX = x + 168.0f;
        float barY = y + 58.0f;
        float barW = 118.0f;
        float barH = 4.0f;
        DrawRect(new Rect2(barX, barY, barW, barH), new Color(1.0f, 1.0f, 1.0f, 0.10f));
        float fill = 1.0f - Mathf.Clamp(_gadgetCooldown01, 0.0f, 1.0f);
        if (fill > 0.001f)
            DrawRect(new Rect2(barX, barY, barW * fill, barH), new Color(Cyan, 0.85f));
    }

    private static Color StanceColor(CombatStance stance)
    {
        switch (stance)
        {
            case CombatStance.GunOut:
                return Coral;
            case CombatStance.StreetStance:
                return Cyan;
            case CombatStance.BrakingToExit:
            case CombatStance.ReturnDash:
                return Amber;
            case CombatStance.KnockedDown:
                return Coral;
            default:
                return Ivory;
        }
    }
}
