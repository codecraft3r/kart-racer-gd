using Godot;
using System;

public partial class RetroNeonCabShell
{
    private MenuCab _menuCab;
    private Label _dispatchRankLabel;
    private Button _garageButton;

    private void RefreshDispatchRankLabel()
    {
        if (_dispatchRankLabel == null)
            return;

        RunRecordManager.RunRecordData records = RunRecordManager.Load();
        int xpInRank = ProgressionRules.XpIntoCurrentRank(records.DispatchXp, out int xpNext);
        string badge = CosmeticCatalog.Find(CabLoadout.Selected(records, _kart?.VehicleOption ?? 0,
            CosmeticCatalog.CosmeticSlot.Badge))?.Name;
        string prefix = string.IsNullOrEmpty(badge) ? "DISPATCH" : badge;
        _dispatchRankLabel.Text = $"{prefix} RANK {records.DispatchRank}   •   {xpInRank}/{xpNext} XP   •   {records.Scrap} SCRAP";
    }

    private Control BuildMainMenuScreen()
    {
        var screen = FullRectControl("MainMenuScreen");
        screen.MouseFilter = Control.MouseFilterEnum.Stop;
        var waterfront = new TextureRect
        {
            Name = "Waterfront", Texture = GD.Load<Texture2D>("res://assets/waterfront.png"),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        ConfigureFullRect(waterfront);
        screen.AddChild(waterfront);
        var shade = FullRectColor("Dusk", Colors.White);
        shade.Material = new ShaderMaterial { Shader = new Shader { Code = @"
shader_type canvas_item;
void fragment(){
    float left = 1.0 - smoothstep(0.12, 0.56, UV.x);
    float base = smoothstep(0.72,1.03,UV.y);
    COLOR = vec4(0.013,0.025,0.105, max(left * 0.83, base * 0.94));
}" } };
        screen.AddChild(shade);

        // Use the logical height to keep the lettering and car proportional on ultrawide.
        var logo = new TaxiLettering { Name = "Wordmark", ScriptFace = _fontScript, DisplayFace = _fontOrbitron,
            MouseFilter = Control.MouseFilterEnum.Ignore, AnchorLeft = 0.055f, AnchorRight = 0.055f,
            AnchorTop = 0.205f, AnchorBottom = 0.205f, OffsetTop = -178, OffsetBottom = 178, OffsetRight = 575 };
        screen.AddChild(logo);

        _dispatchRankLabel = MakeLabel("DISPATCH RANK 1   •   0/250 XP   •   0 SCRAP", _fontBody, 24, Hex("f5c451"), HorizontalAlignment.Left);
        _dispatchRankLabel.Name = "DispatchRankLabel";
        _dispatchRankLabel.FocusMode = Control.FocusModeEnum.None;
        _dispatchRankLabel.MouseFilter = Control.MouseFilterEnum.Ignore;
        _dispatchRankLabel.AnchorLeft = 0.061f;
        _dispatchRankLabel.AnchorRight = 0.061f;
        _dispatchRankLabel.AnchorTop = 0.355f;
        _dispatchRankLabel.AnchorBottom = 0.395f;
        _dispatchRankLabel.OffsetRight = 560;
        _dispatchRankLabel.AddThemeColorOverride("font_outline_color", Hex("080c20"));
        _dispatchRankLabel.AddThemeConstantOverride("outline_size", 6);
        screen.AddChild(_dispatchRankLabel);

        _menuCab = new MenuCab { Name = "SelectedCab", AnchorLeft = 0.69f, AnchorRight = 0.69f,
            AnchorTop = 0.620f, AnchorBottom = 0.620f, OffsetLeft = -607, OffsetRight = 607,
            OffsetTop = -304, OffsetBottom = 304, MouseFilter = Control.MouseFilterEnum.Ignore };
        screen.AddChild(_menuCab);

        var scroll = new ScrollContainer
        {
            Name = "MainMenuScroll", HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            AnchorLeft = 0.055f, AnchorRight = 0.055f, AnchorTop = 0.405f, AnchorBottom = 0.985f,
            OffsetRight = 586, FollowFocus = true
        };
        screen.AddChild(scroll);
        scroll.FocusMode = Control.FocusModeEnum.None;
        var actions = new VBoxContainer { Name = "MainMenuButtons", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        actions.AddThemeConstantOverride("separation", 12);
        var gutter = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        gutter.AddThemeConstantOverride("margin_left", 13);
        gutter.AddThemeConstantOverride("margin_right", 13);
        scroll.AddChild(gutter);
        gutter.AddChild(actions);
        actions.AddChild(RunButton("StartRunButton", "DOWNTOWN SHIFT", StartRun));
        actions.AddChild(RunButton("EndlessRoadButton", "ENDLESS ROAD", StartEndlessRoad));
        _dailyRunButton = RunButton("DailyRunButton", "DAILY ROAD", StartDailyRun);
        actions.AddChild(_dailyRunButton);
        _dailyCityButton = RunButton("DailyCityButton", "DAILY CITY", StartDailyCityRun, true);
        _dailyCityButton.CustomMinimumSize = new Vector2(0, 94);
        actions.AddChild(_dailyCityButton);
        actions.AddChild(RunButton("MultiplayerButton", "MULTIPLAYER", () => ShowScreen(ShellScreen.Multiplayer)));
        var utility = new HBoxContainer();
        utility.AddThemeConstantOverride("separation", 12);
        actions.AddChild(utility);
        utility.AddChild(RunButton("PermitsButton", "PERMITS", () => ShowScreen(ShellScreen.Permits), true));
        utility.AddChild(RunButton("ChopShopButton", "CHOP SHOP", () => ShowScreen(ShellScreen.ChopShop), true));
        utility.AddChild(RunButton("MainSettingsButton", "SETTINGS", () => OpenSettings("main"), true));
        utility.AddChild(RunButton("CreditsButton", "CREDITS", OpenCredits, true));

        _contractsButton = RunButton("ContractsButton", "DAILY CONTRACTS", () => ShowScreen(ShellScreen.Contracts), true);
        var garageActions = new HBoxContainer();
        garageActions.AddThemeConstantOverride("separation", 12);
        _contractsButton.SizeFlagsStretchRatio = 1.5f;
        garageActions.AddChild(_contractsButton);
        _garageButton = RunButton("FleetButton", "CAB GARAGE", () => ShowScreen(ShellScreen.Fleet), true);
        garageActions.AddChild(_garageButton);
        actions.AddChild(garageActions);
        var challenge = RunButton("PasteChallenge", "PASTE ROAD CHALLENGE", () =>
        {
            if (!DisplayServer.HasFeature(DisplayServer.Feature.Clipboard) || !TryStartSharedRoad(DisplayServer.ClipboardGet()))
                _dailyRunButton.Text = "COPY A PTX CODE FIRST";
        }, true);
        actions.AddChild(challenge);
        _lastPhoto = RunButton("LastCornerPhoto", "LAST CORNER PHOTO", () => OpenRidePhoto(_lastPhoto), true);
        _lastPhoto.Visible = System.IO.File.Exists(RidePhotoPath);
        actions.AddChild(_lastPhoto);

        var garage = new VBoxContainer { Name = "GarageColumn", Alignment = BoxContainer.AlignmentMode.Center,
            AnchorLeft = 0.69f, AnchorRight = 0.69f, AnchorTop = 0.896f, AnchorBottom = 0.896f,
            OffsetLeft = -295, OffsetRight = 295, OffsetTop = -90, OffsetBottom = 90 };
        garage.AddThemeConstantOverride("separation", 3);
        screen.AddChild(garage);
        var row = new HBoxContainer { Name = "GarageSelector", Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 12);
        garage.AddChild(row);
        row.AddChild(CarArrow(-1));
        var details = new VBoxContainer { CustomMinimumSize = new Vector2(400, 92), Alignment = BoxContainer.AlignmentMode.Center };
        details.AddThemeConstantOverride("separation", -2);
        _vehicleLabel = MakeLabel("", _fontOrbitron, 28, Colors.White, HorizontalAlignment.Center);
        _vehicleSubtitleLabel = MakeLabel("", _fontBody, 22, Hex("75edff"), HorizontalAlignment.Center);
        _vehicleSubtitleLabel.Name = "VehicleSubtitleLabel";
        _vehicleMasteryLabel = MakeLabel("", _fontBody, 19, Hex("fcd34d"), HorizontalAlignment.Center);
        _vehicleMasteryLabel.Name = "VehicleMasteryLabel";
        foreach (Label line in new[] { _vehicleLabel, _vehicleSubtitleLabel, _vehicleMasteryLabel })
        {
            line.AddThemeColorOverride("font_outline_color", Hex("080c20"));
            line.AddThemeConstantOverride("outline_size", 7);
            details.AddChild(line);
        }
        row.AddChild(details);
        row.AddChild(CarArrow(1));
        _crownCustomization = new VBoxContainer { Name = "CrownVictoriaCustomization", Visible = false };
        _crownCustomization.AddChild(RunButton("OpenCrownGarageButton", "CUSTOMIZE", OpenCrownGarage, true));
        garage.AddChild(_crownCustomization);
        return screen;
    }

    private Button CarArrow(int direction)
    {
        var b = MakePixelButton("", false, 72, 72);
        b.Name = direction == 1 ? "NextCarButton" : "PreviousCarButton";
        b.TooltipText = direction == 1 ? "Next car" : "Previous car";
        b.Draw += () =>
        {
            Vector2 mid = b.Size * 0.5f;
            b.DrawPolyline(new[] { mid + new Vector2(-6 * direction, -13), mid + new Vector2(7 * direction, 0),
                mid + new Vector2(-6 * direction, 13) }, b.HasFocus() || b.IsHovered() ? Hex("091124") : Colors.White, 5, true);
        };
        b.Pressed += () => CycleVehicle(direction);
        return b;
    }

    // The same focus treatment works for keyboard, gamepad and pointer.
    private void DecorateAction(Button button, string glyph, int size, bool alignLeft)
    {
        if (alignLeft)
            foreach (string state in new[] { "normal", "hover", "pressed", "focus", "disabled" })
                button.GetThemeStylebox(state).ContentMarginLeft = 98;
        button.Draw += () =>
        {
            Color tint = button.HasFocus() || button.IsHovered() ? Hex("170b24") : Hex("ff8dc1");
            CabGlyphs.Draw(button, glyph, new Vector2(50, button.Size.Y / 2), size, tint);
        };
    }

    private void StyleAction(Button button, bool small, int size)
    {
        button.AddThemeFontOverride("font", _arcade);
        button.AddThemeFontSizeOverride("font_size", size);
        foreach (var state in new[] { "normal", "hover", "focus", "pressed", "disabled" })
        {
            string fill = state switch
            {
                "focus" => "ffca38", "pressed" => "ff5386", "hover" => "57f5ef",
                "disabled" => "21172db8", _ => "21132eef"
            };
            string edge = state switch
            {
                "focus" => "fff296", "pressed" => "ff94aa", "hover" => "a4fff4",
                "disabled" => "694363", _ => small ? "904777" : "f255a6"
            };
            var style = new StyleBoxFlat
            {
                BgColor = Hex(fill), BorderColor = Hex(edge), Skew = new Vector2(.24f, 0),
                ContentMarginLeft = small ? 8 : 32, ContentMarginRight = small ? 8 : 32,
                ContentMarginTop = 2, ContentMarginBottom = 2,
                ShadowColor = Hex("150c24a8"), ShadowSize = 2, ShadowOffset = Vector2.Down * 3
            };
            style.SetCornerRadiusAll(small ? 6 : 10);
            style.SetBorderWidthAll(small ? 2 : 3);
            button.AddThemeStyleboxOverride(state, style);
        }
        button.AddThemeColorOverride("font_color", Hex("fff3ff"));
        button.AddThemeColorOverride("font_disabled_color", Hex("aa92aa"));
        button.AddThemeColorOverride("font_hover_color", Hex("160e25"));
        button.AddThemeColorOverride("font_pressed_color", Hex("160e25"));
        button.AddThemeColorOverride("font_focus_color", Hex("160e25"));
    }

    private Button RunButton(string name, string text, Action action, bool small = false)
    {
        var b = MakePixelButton(text, false, 0, small ? 69 : 94);
        b.Name = name;
        b.Alignment = small ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        StyleAction(b, small, small ? 26 : 41);
        if (!small)
        {
            string glyph = name switch { "MultiplayerButton" => "team", "DailyRunButton" => "flag",
                "EndlessRoadButton" => "road", _ => "play" };
            DecorateAction(b, glyph, 39, true);
        }
        b.Pressed += action;
        return b;
    }
}

internal partial class TaxiLettering : Control
{
    public Font ScriptFace, DisplayFace;

    public override void _Draw()
    {
        var heavy = new FontVariation { BaseFont = DisplayFace, VariationEmbolden = 1.35f };
        DrawSetTransformMatrix(new Transform2D(new Vector2(1.19f, 0), new Vector2(-0.18f, 1), new Vector2(6, 310)));
        var baseline = Vector2.Zero;
        DrawStringOutline(heavy, baseline, "TAXI", HorizontalAlignment.Left, -1, 159, 17, Color.FromHtml("090e2a"));
        DrawString(heavy, baseline, "TAXI", HorizontalAlignment.Left, -1, 159, Color.FromHtml("fff8e5"));
        DrawSetTransform(new Vector2(23, 195), -0.12f, new Vector2(1.23f, 1.0f));
        DrawStringOutline(ScriptFace, Vector2.Zero, "Pain", HorizontalAlignment.Left, -1, 218, 15, Color.FromHtml("150e32"));
        DrawString(ScriptFace, Vector2.Zero, "Pain", HorizontalAlignment.Left, -1, 218, Color.FromHtml("ff4276"));
    }
}
