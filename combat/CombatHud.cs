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

        _draw.SetCombatVisible(false);
        _draw.ResetCombatState();
        _draw.ClearHitConfirmation();
        _draw.Visible = _draw.HasTouchControls;
    }

    public void SetTouchControls(CombatTouchControls controls)
    {
        _draw?.SetTouchControls(controls);
        if (_draw != null && _draw.HasTouchControls)
            _draw.Visible = true;
    }

    public void ConfirmHit(bool lethal)
    {
        _draw?.ConfirmHit(lethal);
    }

    public void ClearHitConfirmation()
    {
        _draw?.ClearHitConfirmation();
    }
}

public partial class CombatHudDraw : Control
{
    private static readonly Color Ivory = new Color(0.97f, 0.95f, 0.88f, 0.96f);
    private static readonly Color IvoryDim = new Color(0.97f, 0.95f, 0.88f, 0.42f);
    private static readonly Color Coral = new Color("ff4f64");
    private static readonly Color CoralDim = new Color(1.0f, 0.31f, 0.39f, 0.35f);
    private static readonly Color Cyan = new Color("35e6ff");
    private static readonly Color CyanDim = new Color(0.21f, 0.90f, 1.0f, 0.30f);
    private static readonly Color Amber = new Color("ffc400");
    private static readonly Color AmberDim = new Color(1.0f, 0.77f, 0.0f, 0.30f);
    private static readonly Color PanelBg = new Color(0.063f, 0.043f, 0.149f, 0.86f); // ink
    private static readonly Color PanelEdge = new Color(1.0f, 0.953f, 0.839f, 0.72f); // cream
    private static readonly Color TextMain = new Color("fff3d6");
    private static readonly Color TextDim = new Color(1.0f, 0.953f, 0.839f, 0.64f);
    private static readonly Color TouchBg = new Color(0.063f, 0.043f, 0.149f, 0.72f);
    private static readonly Color TouchBgPressed = new Color(0.21f, 0.90f, 1.0f, 0.22f);
    private static readonly Color TouchEdge = new Color(1.0f, 0.953f, 0.839f, 0.78f);
    private static readonly Color TouchEdgePressed = new Color("35e6ff");
    private static readonly Color TouchText = new Color("fff3d6");
    private static readonly Color TouchTextPressed = new Color("fffdf2");
    private static readonly Color FireBg = new Color(0.20f, 0.05f, 0.08f, 0.58f);
    private static readonly Color FireBgPressed = new Color(1.0f, 0.31f, 0.39f, 0.42f);
    private static readonly Color FireEdge = new Color("ff4f64");
    private static readonly Color FireEdgePressed = new Color("fff3d6");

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
    private bool _combatVisible;
    private CombatTouchControls _touchControls;
    private float _hitConfirmTimer;
    private bool _hitConfirmLethal;
    private float _firePulseTimer;
    private float _touchHintTimer;
    private bool _touchHintShown;

    public const float HitConfirmDuration = 0.18f;
    public const float TouchHintDuration = 4.5f;
    public const float FirePulseDuration = 0.08f;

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

    public bool HasTouchControls => _touchControls != null && _touchControls.Visible;
    public float HitConfirmTimer => _hitConfirmTimer;
    public bool HitConfirmLethal => _hitConfirmLethal;
    public float TouchHintTimer => _touchHintTimer;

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

        float dt = (float)delta;
        bool reducedMotion = AccessibilitySettings.ReducedMotion;
        if (!reducedMotion)
        {
            _breathTime += dt;
            if (_breathTime > 1000.0f)
                _breathTime = Mathf.PosMod(_breathTime, Mathf.Tau * 10.0f);
        }
        else
        {
            _breathTime = 0.0f;
        }

        if (_hitConfirmTimer > 0.0f)
            _hitConfirmTimer = Mathf.Max(0.0f, _hitConfirmTimer - dt);
        if (_firePulseTimer > 0.0f)
            _firePulseTimer = Mathf.Max(0.0f, _firePulseTimer - dt);
        if (_touchHintTimer > 0.0f)
            _touchHintTimer = Mathf.Max(0.0f, _touchHintTimer - dt);

        QueueRedraw();
    }

    public void SetTouchControls(CombatTouchControls controls)
    {
        _touchControls = controls;
        if (!_touchHintShown && _touchControls != null && _touchControls.Visible)
        {
            _touchHintShown = true;
            _touchHintTimer = TouchHintDuration;
        }
        if (HasTouchControls)
            Visible = true;
    }

    public void SetCombatVisible(bool visible)
    {
        _combatVisible = visible;
        if (visible || HasTouchControls)
            Visible = true;
    }

    public void ConfirmHit(bool lethal)
    {
        _hitConfirmLethal = lethal || (_hitConfirmTimer > 0.0f && _hitConfirmLethal);
        _hitConfirmTimer = HitConfirmDuration;
    }

    public void ClearHitConfirmation()
    {
        _hitConfirmTimer = 0.0f;
        _hitConfirmLethal = false;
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
        // Subtle fire pulse when ammo count drops (shot fired).
        if (_combatVisible && !reloading && !_reloading && magazine < _magazine && _magazine != int.MinValue)
            _firePulseTimer = FirePulseDuration;

        _combatVisible = true;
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

    public void ResetCombatState()
    {
        _combatVisible = false;
        _solution = default;
        _stats = null;
        _reloading = false;
        _spreadDegrees = 0.0f;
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
        _firePulseTimer = 0.0f;
    }

    public void ResetState()
    {
        ResetCombatState();
        _breathTime = 0.0f;
        _touchHintTimer = 0.0f;
        _touchHintShown = false;
        _firePulseTimer = 0.0f;
        ClearHitConfirmation();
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

        if (_combatVisible)
        {
            DrawReticle(size * 0.5f, breath);
            DrawReadout(size);
        }

        DrawTouchControls(size);
    }

    private void DrawReticle(Vector2 center, float breath)
    {
        ReticleState state = _solution.Reticle;
        float spread = Mathf.Clamp(_spreadDegrees, 0.0f, 12.0f);
        float hitT = _hitConfirmTimer > 0.0f ? Mathf.Clamp(_hitConfirmTimer / HitConfirmDuration, 0.0f, 1.0f) : 0.0f;
        float fireT = _firePulseTimer > 0.0f ? Mathf.Clamp(_firePulseTimer / FirePulseDuration, 0.0f, 1.0f) : 0.0f;
        // Subtle fire/hit pop: expand on confirm/fire then settle.
        float pop = (hitT * 5.0f) + (fireT * 3.0f);
        float radius = 16.0f + (spread * 1.8f) + breath + pop;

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

        DrawHitConfirmation(center, radius);
    }

    private void DrawHitConfirmation(Vector2 center, float radius)
    {
        if (_hitConfirmTimer <= 0.0f)
            return;

        float t = Mathf.Clamp(_hitConfirmTimer / HitConfirmDuration, 0.0f, 1.0f);
        Color color = _hitConfirmLethal ? Coral : Ivory;
        color.A = 0.55f + (0.43f * t);

        // Expanding hit-pop ring.
        float ringR = radius + (6.0f * (1.0f - t)) + 2.0f;
        Color ring = new Color(color, (0.20f + (0.35f * t)) * (_hitConfirmLethal ? 1.0f : 0.8f));
        DrawArc(center, ringR, 0.0f, Mathf.Tau, 20, ring, 1.8f, true);

        // Inward confirmation brackets/ticks.
        float gap = Mathf.Max(5.0f, (radius * 0.30f) - ((1.0f - t) * 2.0f));
        float arm = 7.0f;
        // Top
        DrawLine(new Vector2(center.X - arm, center.Y - gap - arm), new Vector2(center.X, center.Y - gap), color, 2.2f, true);
        DrawLine(new Vector2(center.X + arm, center.Y - gap - arm), new Vector2(center.X, center.Y - gap), color, 2.2f, true);
        // Bottom
        DrawLine(new Vector2(center.X - arm, center.Y + gap + arm), new Vector2(center.X, center.Y + gap), color, 2.2f, true);
        DrawLine(new Vector2(center.X + arm, center.Y + gap + arm), new Vector2(center.X, center.Y + gap), color, 2.2f, true);
        // Left
        DrawLine(new Vector2(center.X - gap - arm, center.Y - arm), new Vector2(center.X - gap, center.Y), color, 2.2f, true);
        DrawLine(new Vector2(center.X - gap - arm, center.Y + arm), new Vector2(center.X - gap, center.Y), color, 2.2f, true);
        // Right
        DrawLine(new Vector2(center.X + gap + arm, center.Y - arm), new Vector2(center.X + gap, center.Y), color, 2.2f, true);
        DrawLine(new Vector2(center.X + gap + arm, center.Y + arm), new Vector2(center.X + gap, center.Y), color, 2.2f, true);

        if (_hitConfirmLethal)
        {
            float x = Mathf.Max(10.0f, radius + 8.0f);
            Color xColor = new Color(Coral.R, Coral.G, Coral.B, 0.65f + (0.33f * t));
            DrawLine(center + new Vector2(-x, -x), center + new Vector2(x, x), xColor, 2.6f, true);
            DrawLine(center + new Vector2(-x, x), center + new Vector2(x, -x), xColor, 2.6f, true);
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

    private void DrawTouchControls(Vector2 size)
    {
        if (_touchControls == null || !_touchControls.Visible)
            return;

        _touchControls.EnsureLayout(size);
        Font font = _font ?? ThemeDB.FallbackFont;
        if (font == null)
            return;

        DrawTouchButton(_touchControls.FireRect, "FIRE", _touchControls.FireHeld, true, font);
        DrawTouchButton(_touchControls.ExitRect, "CAB", _touchControls.ExitHeld, false, font);
        DrawTouchButton(_touchControls.ReloadRect, "RLD", _touchControls.IsPressed(CombatTouchControls.ControlKind.Reload), false, font);
        DrawTouchButton(_touchControls.GadgetRect, "GAD", _touchControls.IsPressed(CombatTouchControls.ControlKind.Gadget), false, font);

        // Subtle "DRAG TO AIM" hint in the right aim area.
        float hintX = size.X * 0.72f;
        float hintY = size.Y * 0.42f;
        Color hintColor = new Color(Ivory.R, Ivory.G, Ivory.B, _touchControls.AimPointerActive ? 0.10f : 0.24f);
        DrawString(font, new Vector2(hintX - 42.0f, hintY), "DRAG TO AIM", HorizontalAlignment.Left, 140.0f, 12, hintColor);
        // Small directional ticks to read as an aim area, not a button.
        DrawLine(new Vector2(hintX - 2.0f, hintY + 12.0f), new Vector2(hintX + 18.0f, hintY + 12.0f), new Color(hintColor, hintColor.A * 0.8f), 1.2f, true);
        DrawLine(new Vector2(hintX + 18.0f, hintY + 12.0f), new Vector2(hintX + 13.0f, hintY + 8.0f), new Color(hintColor, hintColor.A * 0.8f), 1.2f, true);
        DrawLine(new Vector2(hintX + 18.0f, hintY + 12.0f), new Vector2(hintX + 13.0f, hintY + 16.0f), new Color(hintColor, hintColor.A * 0.8f), 1.2f, true);

        if (_touchHintTimer > 0.0f)
            DrawTouchTutorialHint(size, font);
    }

    private void DrawTouchTutorialHint(Vector2 size, Font font)
    {
        float scale = Mathf.Clamp(Mathf.Min(size.X, size.Y) / 720.0f, 0.75f, 1.35f);
        float width = 420.0f * scale;
        float height = 46.0f * scale;
        float x = Mathf.Max(12.0f, (size.X - width) * 0.5f);
        float y = size.Y - (268.0f * scale);
        float fade = Mathf.Clamp(_touchHintTimer / 0.8f, 0.0f, 1.0f);
        Rect2 panel = new Rect2(x, y, width, height);
        DrawRect(panel, new Color(PanelBg.R, PanelBg.G, PanelBg.B, PanelBg.A * fade));
        DrawRect(panel, new Color(PanelEdge.R, PanelEdge.G, PanelEdge.B, PanelEdge.A * fade), false, 1.6f);
        DrawRect(new Rect2(x, y, 4.0f * scale, height), new Color(Amber.R, Amber.G, Amber.B, 0.92f * fade));
        int fontSize = Mathf.Clamp(Mathf.RoundToInt(13.0f * scale), 12, 17);
        DrawString(font, new Vector2(x + (12.0f * scale), panel.GetCenter().Y + (fontSize * 0.35f)),
            "TOUCH  ·  DRAG RIGHT TO AIM  ·  HOLD FIRE  ·  CAB BRAKES",
            HorizontalAlignment.Center, width - (24.0f * scale), fontSize, new Color(TextMain.R, TextMain.G, TextMain.B, fade));
    }

    private void DrawTouchButton(Rect2 rect, string label, bool pressed, bool fire, Font font)
    {
        Color bg = fire
            ? (pressed ? new Color(1.0f, 0.31f, 0.39f, 0.52f) : new Color(0.24f, 0.05f, 0.09f, 0.82f))
            : (pressed ? new Color(0.21f, 0.90f, 1.0f, 0.28f) : TouchBg);
        Color edge = fire ? (pressed ? VisualTheme.WhiteHot : FireEdge) : (pressed ? TouchEdgePressed : TouchEdge);
        Color text = pressed ? TouchTextPressed : TouchText;
        VisualTheme.DrawPanel(this, rect, bg, edge, fire ? 14.0f : 8.0f, fire ? 2.5f : 2.0f);

        // Corner notches for a game-styled control surface.
        float notch = Mathf.Min(10.0f, rect.Size.X * 0.12f);
        Vector2 tl = rect.Position;
        Vector2 br = rect.Position + rect.Size;
        Color notchColor = new Color(edge, pressed ? 0.95f : 0.65f);
        DrawLine(tl + new Vector2(6.0f, 6.0f), tl + new Vector2(6.0f + notch, 6.0f), notchColor, 1.5f, true);
        DrawLine(tl + new Vector2(6.0f, 6.0f), tl + new Vector2(6.0f, 6.0f + notch), notchColor, 1.5f, true);
        DrawLine(br - new Vector2(6.0f, 6.0f), br - new Vector2(6.0f + notch, 6.0f), notchColor, 1.5f, true);
        DrawLine(br - new Vector2(6.0f, 6.0f), br - new Vector2(6.0f, 6.0f + notch), notchColor, 1.5f, true);

        if (fire)
        {
            // Unmistakable FIRE pad: crosshair mark + big label.
            Vector2 c = rect.GetCenter();
            float r = Mathf.Min(rect.Size.X, rect.Size.Y) * 0.20f;
            Color mark = new Color(edge, pressed ? 1.0f : 0.72f);
            // Outer ring makes it read as the primary action.
            DrawArc(c + new Vector2(0, -10.0f), r + 8.0f, 0.0f, Mathf.Tau, 24, new Color(edge, pressed ? 0.38f : 0.18f), 2.0f, true);
            DrawArc(c + new Vector2(0, -10.0f), r, 0.0f, Mathf.Tau, 20, mark, 2.4f, true);
            DrawLine(c + new Vector2(-r - 7.0f, -10.0f), c + new Vector2(-r + 4.0f, -10.0f), mark, 2.2f, true);
            DrawLine(c + new Vector2(r - 4.0f, -10.0f), c + new Vector2(r + 7.0f, -10.0f), mark, 2.2f, true);
            DrawLine(c + new Vector2(0, -10.0f - r - 7.0f), c + new Vector2(0, -10.0f - r + 4.0f), mark, 2.2f, true);
            DrawLine(c + new Vector2(0, -10.0f + r - 4.0f), c + new Vector2(0, -10.0f + r + 7.0f), mark, 2.2f, true);
            DrawCircle(c + new Vector2(0, -10.0f), 3.0f, mark);
        }
        else
        {
            // Compact icon-like glyph for cab/reload/gadget strip.
            Vector2 iconCenter = new Vector2(rect.GetCenter().X, rect.Position.Y + rect.Size.Y * 0.36f);
            Color icon = new Color(edge, pressed ? 1.0f : 0.68f);
            if (label == "CAB")
            {
                // exit arrow + door
                DrawLine(iconCenter + new Vector2(8, -6), iconCenter + new Vector2(-6, -6), icon, 2.0f, true);
                DrawLine(iconCenter + new Vector2(-6, -6), iconCenter + new Vector2(-1, -11), icon, 2.0f, true);
                DrawLine(iconCenter + new Vector2(-6, -6), iconCenter + new Vector2(-1, -1), icon, 2.0f, true);
                DrawRect(new Rect2(iconCenter.X + 2, iconCenter.Y - 12, 8, 14), new Color(icon, icon.A * 0.7f), false, 1.6f);
            }
            else if (label == "RLD")
            {
                DrawArc(iconCenter + new Vector2(0, -4), 8.0f, -2.4f, 1.8f, 12, icon, 2.0f, true);
                DrawLine(iconCenter + new Vector2(7, -1), iconCenter + new Vector2(10, -6), icon, 2.0f, true);
                DrawLine(iconCenter + new Vector2(7, -1), iconCenter + new Vector2(3, -4), icon, 2.0f, true);
            }
            else if (label == "GAD")
            {
                // star/bolt mark
                DrawLine(iconCenter + new Vector2(0, -13), iconCenter + new Vector2(0, 3), icon, 2.0f, true);
                DrawLine(iconCenter + new Vector2(-7, -5), iconCenter + new Vector2(7, -5), icon, 2.0f, true);
                DrawLine(iconCenter + new Vector2(-4, -10), iconCenter + new Vector2(4, 0), icon, 1.6f, true);
                DrawLine(iconCenter + new Vector2(4, -10), iconCenter + new Vector2(-4, 0), icon, 1.6f, true);
            }
        }

        int fontSize = Mathf.Clamp(Mathf.RoundToInt(rect.Size.Y * 0.20f), 12, fire ? 24 : 18);
        float textY = rect.End.Y - (fire ? 18.0f : 12.0f);
        DrawString(font, new Vector2(rect.Position.X, textY), label, HorizontalAlignment.Center, rect.Size.X, fontSize, text);

        // Strong pressed/idle contrast indicator.
        Rect2 inner = new Rect2(rect.Position.X + 10.0f, rect.End.Y - 6.0f, rect.Size.X - 20.0f, 3.0f);
        DrawRect(inner, new Color(edge, pressed ? 0.95f : 0.25f));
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

        // Bottom-right weapon/ammo cluster, sitting above the speedometer.
        float panelWidth = 292.0f;
        float panelHeight = 92.0f;
        float marginRight = 28.0f;
        float marginBottom = 306.0f;
        float x = size.X - panelWidth - marginRight;
        float y = size.Y - panelHeight - marginBottom;
        if (x < 20.0f)
            x = 20.0f;
        if (y < 20.0f)
            y = 20.0f;

        Rect2 panel = new Rect2(x, y, panelWidth, panelHeight);
        Color accent = StanceColor(_stance);
        VisualTheme.DrawPanelWithAccent(this, panel, PanelBg, PanelEdge, accent, 10.0f);

        // Stance + weapon label (small, top row).
        string stance = string.IsNullOrEmpty(_stanceText) ? "DRIVE" : _stanceText;
        string weapon = string.IsNullOrEmpty(_weaponLabel) ? "ARMED" : _weaponLabel;
        DrawString(font, new Vector2(x + 12.0f, y + 20.0f), stance, HorizontalAlignment.Left, 84.0f, 12, accent);
        DrawString(font, new Vector2(x + 96.0f, y + 20.0f), weapon, HorizontalAlignment.Left, panelWidth - 108.0f, 13, TextDim);

        // Ammo is the largest readout.
        string ammo = string.IsNullOrEmpty(_ammoText) ? "-- / --" : _ammoText;
        Color ammoColor = _reloading ? Amber : TextMain;
        DrawString(font, new Vector2(x + 12.0f, y + 60.0f), ammo, HorizontalAlignment.Left, 190.0f, 34, ammoColor);

        // Gadget status (compact, right side).
        string gadget = string.IsNullOrEmpty(_gadgetText) ? "GADGET 0" : _gadgetText;
        DrawString(font, new Vector2(x + 184.0f, y + 44.0f), gadget, HorizontalAlignment.Left, 96.0f, 11, TextDim);

        // Gadget recharge bar.
        float barX = x + 184.0f;
        float barY = y + 52.0f;
        float barW = 92.0f;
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
