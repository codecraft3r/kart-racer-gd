using Godot;
using System;
using System.Collections.Generic;

public partial class RetroNeonCabShell
{
    private Control BuildGameplayScreen()
    {
        Control screen = FullRectControl("GameplayScreen");
        screen.MouseFilter = Control.MouseFilterEnum.Ignore;

        _slipstream = new Slipstream { Name = "Slipstream", MouseFilter = Control.MouseFilterEnum.Ignore };
        ConfigureFullRect(_slipstream);
        screen.AddChild(_slipstream);

        MarginContainer topBar = new()
        {
            Name = "HudTopBar",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorRight = 1.0f,
            AnchorBottom = 0.0f,
            OffsetLeft = 20.0f,
            OffsetTop = 16.0f,
            OffsetRight = -20.0f,
            OffsetBottom = 78.0f
        };
        screen.AddChild(topBar);

        HBoxContainer topRow = new()
        {
            Name = "HudTopRow",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        };
        topRow.AddThemeConstantOverride("separation", 8);
        topBar.AddChild(topRow);

        HBoxContainer hudRow = new()
        {
            Name = "HudTopLeft",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 1.15f,
            Alignment = BoxContainer.AlignmentMode.Begin
        };
        hudRow.AddThemeConstantOverride("separation", 6);
        topRow.AddChild(hudRow);

        // Orbitron draws zero as a slashed box, so every numeric readout reads as a broken glyph.
        // Numeric pills use the body font instead; the display faces stay on headings only.
        _scoreLabel = MakeLabel("$0", _fontBody, 30, Colors.White, HorizontalAlignment.Center);
        hudRow.AddChild(WrapPill("ScorePill", _scoreLabel, Hex("f5c451"), 138.0f, 50.0f));

        _healthLabel = MakeLabel("HP 100%", _fontBody, 30, Colors.White, HorizontalAlignment.Center);
        hudRow.AddChild(WrapPill("BoostPill", _healthLabel, Hex("8fd8c6"), 110.0f, 44.0f));

        _timerLabel = MakeLabel("03:00", _fontBody, 26, Colors.White, HorizontalAlignment.Center);
        hudRow.AddChild(WrapPill("TimerPill", _timerLabel, Hex("79d8e8"), 132.0f, 46.0f));

        _districtHudLabel = MakeLabel("DOWNTOWN CORE", _fontOrbitron, 20, Hex("79f5fa"), HorizontalAlignment.Left);
        _districtHudLabel.Name = "DistrictHudLabel";
        _districtHudLabel.MouseFilter = Control.MouseFilterEnum.Ignore;
        _districtHudLabel.AddThemeColorOverride("font_outline_color", Hex("05030c"));
        _districtHudLabel.AddThemeConstantOverride("outline_size", 6);

        CenterContainer objectiveCenter = new()
        {
            Name = "ObjectiveCenter",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 0.95f
        };
        topRow.AddChild(objectiveCenter);

        PanelContainer objectivePanel = new()
        {
            Name = "ObjectiveIndicator",
            CustomMinimumSize = new Vector2(210.0f, 46.0f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter
        };
        objectivePanel.AddThemeStyleboxOverride("panel", MakePillStyle(Hex("79d8e8")));
        HBoxContainer objectiveRow = new() { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        objectiveRow.AddThemeConstantOverride("separation", 4);
        _objectiveDirectionLabel = MakeLabel("▲", _fontOrbitron, 32, Hex("79d8e8"), HorizontalAlignment.Center);
        _objectiveDirectionLabel.Name = "HeadingArrow";
        _objectiveDirectionLabel.CustomMinimumSize = new Vector2(36, 36);
        _objectiveDirectionLabel.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        _objectiveDirectionLabel.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        _objectiveDirectionLabel.Resized += () => _objectiveDirectionLabel.PivotOffset = _objectiveDirectionLabel.Size * 0.5f;
        _checkpointLabel = MakeLabel("", _condensed, 24, Colors.White, HorizontalAlignment.Center);
        _checkpointLabel.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        objectiveRow.AddChild(_objectiveDirectionLabel);
        objectiveRow.AddChild(_checkpointLabel);
        objectivePanel.AddChild(objectiveRow);
        _objectivePanel = objectivePanel;
        objectiveCenter.AddChild(objectivePanel);

        HBoxContainer hudRowRight = new()
        {
            Name = "HudTopRight",
            Alignment = BoxContainer.AlignmentMode.End,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 1.0f
        };
        hudRowRight.AddThemeConstantOverride("separation", 6);
        topRow.AddChild(hudRowRight);

        _rankLabel = MakeLabel("RANK", _fontBody, 26, Colors.White, HorizontalAlignment.Center);
        hudRowRight.AddChild(WrapPill("RankPill", _rankLabel, Hex("79d8e8"), 116.0f, 44.0f));

        _weaponLabel = MakeLabel("LOADOUT: READY", _fontBody, 22, Colors.White, HorizontalAlignment.Center);
        _weaponLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _weaponLabel.ClipText = true;
        hudRowRight.AddChild(WrapPill("WeaponPill", _weaponLabel, Hex("8fd8c6"), 140.0f, 44.0f));

        Button pause = MakePixelButton("PAUSE", false, 90.0f, 38.0f);
        pause.Name = "PauseButton";
        pause.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        pause.AddThemeFontSizeOverride("font_size", 18);
        pause.Pressed += TogglePause;
        hudRowRight.AddChild(pause);

        VBoxContainer statusContainer = new VBoxContainer();
        statusContainer.Alignment = BoxContainer.AlignmentMode.End;
        statusContainer.AddThemeConstantOverride("separation", 5);

        _panicBar = new ProgressBar
        {
            Name = "PanicBar",
            MinValue = 0.0,
            MaxValue = 100.0,
            Value = 0.0,
            CustomMinimumSize = new Vector2(360.0f, 12.0f),
            ShowPercentage = false
        };
        var bgStyle = new StyleBoxFlat { BgColor = Hex("111122"), CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4 };
        var fgStyle = new StyleBoxFlat { BgColor = Hex("00ff00"), CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4 };
        _panicBar.AddThemeStyleboxOverride("background", bgStyle);
        _panicFill = fgStyle;
        _panicBar.AddThemeStyleboxOverride("fill", fgStyle);
        _panicBar.Visible = false;
        statusContainer.AddChild(_panicBar);

        _skillStripLabel = MakeLabel("", _fontBody, 18, Hex("fcd34d"), HorizontalAlignment.Center);
        _skillStripLabel.Name = "SkillStripLabel";
        _skillStripLabel.MouseFilter = Control.MouseFilterEnum.Ignore;
        _skillStripLabel.AddThemeColorOverride("font_outline_color", Hex("090717"));
        _skillStripLabel.AddThemeConstantOverride("outline_size", 5);
        _skillStripLabel.Visible = false;
        statusContainer.AddChild(_skillStripLabel);

        _statusLabel = MakeLabel("STATUS: VACANT", _fontBody, 30, Hex("00ff00"), HorizontalAlignment.Center);
        statusContainer.AddChild(WrapPill("StatusPill", _statusLabel, Hex("79f5fa"), 340.0f, 48.0f));

        statusContainer.AnchorLeft = 0.5f;
        statusContainer.AnchorRight = 0.5f;
        statusContainer.AnchorTop = 1.0f;
        statusContainer.AnchorBottom = 1.0f;
        statusContainer.OffsetLeft = -170.0f;
        statusContainer.OffsetRight = 170.0f;
        statusContainer.OffsetTop = -128.0f;
        statusContainer.OffsetBottom = -30.0f;
        screen.AddChild(statusContainer);

        _stopLabel = MakeLabel(">> STOP <<", _arcade, 42, Hex("ff0055"), HorizontalAlignment.Center);
        _stopLabel.Name = "DrivingPrompt";
        _stopLabel.AddThemeColorOverride("font_color", Colors.White);
        _stopLabel.AddThemeColorOverride("font_outline_color", Hex("090717"));
        _stopLabel.AddThemeConstantOverride("outline_size", 7);
        _stopLabel.AnchorLeft = 0.5f;
        _stopLabel.AnchorRight = 0.5f;
        _stopLabel.AnchorTop = 1.0f;
        _stopLabel.AnchorBottom = 1.0f;
        _stopLabel.OffsetLeft = -200.0f;
        _stopLabel.OffsetRight = 200.0f;
        _stopLabel.OffsetTop = -210.0f;
        _stopLabel.OffsetBottom = -150.0f;
        _stopLabel.Visible = false;
        screen.AddChild(_stopLabel);

        _floatingCashLabel = MakeLabel("", _arcade, 42, Colors.White, HorizontalAlignment.Center);
        _floatingCashLabel.Name = "FloatingCashLabel";
        _floatingCashLabel.AnchorLeft = 0.5f;
        _floatingCashLabel.AnchorRight = 0.5f;
        _floatingCashLabel.AnchorTop = 0.5f;
        _floatingCashLabel.AnchorBottom = 0.5f;
        _floatingCashLabel.PivotOffset = new Vector2(340, 25);
        _floatingCashLabel.OffsetLeft = -340;
        _floatingCashLabel.OffsetRight = 340;
        _floatingCashLabel.OffsetTop = -150.0f;
        _floatingCashLabel.OffsetBottom = -100.0f;
        _floatingCashLabel.AddThemeColorOverride("font_outline_color", Hex("090717"));
        _floatingCashLabel.AddThemeConstantOverride("outline_size", 8);
        _floatingCashLabel.Visible = false;
        screen.AddChild(_floatingCashLabel);

        _passengerSpeechPanel = new PanelContainer
        {
            Name = "PassengerSpeechPanel",
            GrowVertical = Control.GrowDirection.Begin,
            CustomMinimumSize = new Vector2(300.0f, 44.0f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false
        };
        _passengerSpeechPanel.AddThemeStyleboxOverride("panel", MakePillStyle(Hex("f5c451")));
        _passengerSpeechPanel.AnchorLeft = 0;
        _passengerSpeechPanel.AnchorRight = 0;
        _passengerSpeechPanel.AnchorTop = 1.0f;
        _passengerSpeechPanel.AnchorBottom = 1.0f;
        _passengerSpeechPanel.OffsetLeft = 32;
        _passengerSpeechPanel.OffsetRight = 482;
        // Above the radar so fare receipts stay legible while navigating.
        _passengerSpeechPanel.OffsetTop = -374;
        _passengerSpeechPanel.OffsetBottom = -318;
        _passengerSpeechLabel = MakeLabel("STEP ON IT!", _condensed, 28, Colors.White, HorizontalAlignment.Center);
        _passengerSpeechLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _passengerSpeechPanel.AddChild(_passengerSpeechLabel);
        screen.AddChild(_passengerSpeechPanel);

        Label shiftTag = _shiftTag = MakeLabel("", _fontBody, 28, Hex("fcd34d"), HorizontalAlignment.Left);
        shiftTag.Name = "ShiftTag";
        shiftTag.AddThemeColorOverride("font_outline_color", Hex("05030c"));
        shiftTag.AddThemeConstantOverride("outline_size", 10);
        var routeInfo = new VBoxContainer
        {
            Name = "RouteInfo",
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        routeInfo.AddThemeConstantOverride("separation", 4);
        routeInfo.AddChild(shiftTag);
        _districtHudLabel.AddThemeFontSizeOverride("font_size", 22);
        _districtHudLabel.AddThemeColorOverride("font_outline_color", Hex("05030c"));
        _districtHudLabel.AddThemeConstantOverride("outline_size", 7);
        routeInfo.AddChild(_districtHudLabel);
        _paceLabel = MakeLabel("", _fontBody, 28, Hex("79f5fa"), HorizontalAlignment.Left);
        _paceLabel.Name = "RoadSplit";
        _paceLabel.AddThemeColorOverride("font_outline_color", Hex("05030c"));
        _paceLabel.AddThemeConstantOverride("outline_size", 8);
        routeInfo.AddChild(_paceLabel);

        PanelContainer routeInfoPanel = new()
        {
            Name = "RouteInfoPanel",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorLeft = 0.0f,
            AnchorTop = 0.0f,
            AnchorRight = 0.0f,
            AnchorBottom = 0.0f,
            OffsetLeft = 24.0f,
            OffsetTop = 92.0f
        };
        StyleBoxFlat routeInfoStyle = new()
        {
            BgColor = new Color(0.055f, 0.04f, 0.11f, 0.62f),
            BorderWidthLeft = 0,
            BorderWidthTop = 0,
            BorderWidthRight = 0,
            BorderWidthBottom = 0,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            ContentMarginLeft = 12,
            ContentMarginRight = 14,
            ContentMarginTop = 6,
            ContentMarginBottom = 7,
            ShadowColor = new Color(0.02f, 0.01f, 0.05f, 0.35f),
            ShadowSize = 2,
            ShadowOffset = new Vector2(0, 2)
        };
        routeInfoPanel.AddThemeStyleboxOverride("panel", routeInfoStyle);
        routeInfoPanel.AddChild(routeInfo);
        screen.AddChild(routeInfoPanel);


        _countdownLabel = MakeLabel("", _fontOrbitron, 112, Hex("fcd34d"), HorizontalAlignment.Center);
        _countdownLabel.Name = "CountdownLabel";
        _countdownLabel.AnchorLeft = 0.5f;
        _countdownLabel.AnchorRight = 0.5f;
        _countdownLabel.AnchorTop = 0.5f;
        _countdownLabel.AnchorBottom = 0.5f;
        _countdownLabel.OffsetLeft = -180.0f;
        _countdownLabel.OffsetRight = 180.0f;
        _countdownLabel.OffsetTop = -250.0f;
        _countdownLabel.OffsetBottom = -70.0f;
        _countdownLabel.AddThemeColorOverride("font_outline_color", Hex("0b0214"));
        _countdownLabel.AddThemeConstantOverride("outline_size", 10);
        _countdownLabel.Visible = false;
        screen.AddChild(_countdownLabel);

        _digitalSpeed = new FareTicker(_arcade, _condensed) { Name = "SpeedometerGauge" };
        screen.AddChild(_digitalSpeed);
        _radar = new StreetRadar
        {
            Name = "StreetRadar", AnchorTop = 1, AnchorBottom = 1,
            OffsetLeft = 30, OffsetRight = 255, OffsetTop = -264, OffsetBottom = -39
        };
        var turn = MakeLabel("", _arcade, 30, Hex("ffdc52"), HorizontalAlignment.Center);
        turn.Name = "NextTurn";
        turn.AddThemeColorOverride("font_outline_color", Hex("130824"));
        turn.AddThemeConstantOverride("outline_size", 8);
        turn.OffsetTop = -47;
        turn.OffsetBottom = -5;
        turn.OffsetRight = 225;
        _radar.AddChild(turn);
        _radar.SetGuidanceLabel(turn);
        screen.AddChild(_radar);
        _rideTag = new RideTag { Name = "RideTag", Visible = false };
        AnchorTopRight(_rideTag, 24, 105, 408, 90);
        screen.AddChild(_rideTag);
        _rideTag.WarmOpening(_arcade, _condensed);
        BuildDispatchHud(screen);

        return screen;
    }

    private void ResetRunHud()
    {
        _displayedSplit = 0;
        _paceLabel.Visible = false;
        _service.Visible = _dispatchLine.Visible = _chainArc.Visible = _panicLimit.Visible = false;
        _focusedRide = null;
        _shownRejoins = 0;
        _rejoinUntil = 0;
        _retiring = false;
        _cachedScore = _cachedMult = _cachedHealth = _cachedBoostPct = _cachedDist = int.MinValue;
        _cachedCountdownSec = _cachedTimerSec = _cachedRank = _cachedRankTotal = int.MinValue;
        _cachedObjectiveDistance = int.MinValue;
        _rideTag.Visible = false;
        _lastHeat = _lastDistrict = -1;
        if (_districtHudLabel != null) _districtHudLabel.Visible = true;
        _lastStatus = null;
        _lastStatusColor = default;
        _timerColor = Colors.White;
        _cachedObjectiveSearching = false;
        _cachedErState = (EndlessRoadMode.RunState)(-1);
        _roadStatus = null;
        _cachedShift = _cachedQuota = _cachedEarnings = _cachedRivals = -1;
        _slipstream.SetActive(false);
        _panicBar.Visible = OnHighway;
        if (OnHighway)
        {
            _dispatchLine.Text = RoadTargetText(EndlessRoadMode.Instance);
            _dispatchLine.Visible = true;
            _panicBar.Value = 100;
            _panicFill.BgColor = Hex("79f5fa");
        }
        _healthLabel?.AddThemeColorOverride("font_color", OnHighway ? Hex("79f5fa") : Hex("8fd8c6"));
        _timerLabel.GetParent<Control>().Visible = !OnHighway;
        _cachedGear = null;
        _weaponLabel.GetParent<Control>().Visible = false;
        _rankLabel.GetParent<Control>().Visible = !OnHighway;
        int masteryOpt = _kart != null ? Mathf.Clamp(_kart.VehicleOption, 0, CabPerkRules.VehicleCount - 1) : Mathf.Clamp(_selectedVehicleOption, 0, CabPerkRules.VehicleCount - 1);
        _cachedCabMasteryLevel = CabPerkRules.ComputeMasteryLevel(RunRecordManager.Load().CabMasteryXp[masteryOpt]);
        _skillStripState = null;
        _skillStripLabel.Visible = OnHighway && _cachedCabMasteryLevel >= 2;
        if (_skillStripLabel.Visible)
        {
            string star = _cachedCabMasteryLevel >= 3 ? "★ " : "";
            _skillStripLabel.Text = $"{star}MASTERY LV {_cachedCabMasteryLevel}  •  {CabPerkRules.GetPerk(masteryOpt).PerkName}";
        }
        _timerLabel.AddThemeColorOverride("font_color", Colors.White);
        _checkpointLabel.AddThemeColorOverride("font_color", Colors.White);
        _cachedObjectiveColor = new Color(-1, -1, -1);
        _activePromptKind = KartPrompt.None;
        _wasBoarding = _wasRepairInProgress = false;
        _goLabelAlpha = 0;
        _lastFareReceiptSeen = _kart?.LastFarePayoutMs ?? 0;
        EndStory();
        _lastPassengerSpeechMs = 0;
        _lastPassengerSpeechText = string.Empty;
        _speechTween?.Kill();
        _speechTween = null;
        _rewardPulseTween?.Kill();
        _rewardPulseTween = null;
        if (_scoreLabel != null)
            _scoreLabel.Scale = Vector2.One;
        _rewardTime = 1.6f;
        _floatingCashLabel.Visible = _passengerSpeechPanel.Visible = _stopLabel.Visible = false;
        ResetCountdownCue();
    }

    private void UpdateGameplayStats(float speedMetersPerSecond)
    {
        TickCountdownGo();
        bool city = !OnHighway;
        _radar.Visible = city;
        bool hasKart = IsInstanceValid(_kart);
        bool reverse = hasKart && _kart.LinearVelocity.Dot(_kart.GlobalBasis.Z) < -.35f;
        _digitalSpeed.SetVelocity(speedMetersPerSecond, reverse);
        if (city)
        {
            int charges = hasKart ? GameManager.Instance?.GetNitrousCharges(_kart.OwnerPeerId) ?? 0 : 0;
            _digitalSpeed.SetBoost(charges / 3f);
        }

        if (OnHighway)
        {
            var erMode = EndlessRoadMode.Instance;
            _slipstream.SetActive(erMode.IsBoosting && !_reducedMotion);
            string targetText = RoadTargetText(erMode);
            if (_dispatchLine.Text != targetText) _dispatchLine.Text = targetText;
            int scoreER = erMode.Score;
            int multER = erMode.Multiplier;
            int healthER = Mathf.RoundToInt(erMode.Health);
            int boostPctER = erMode.BoostPercent;
            _digitalSpeed.SetBoost(boostPctER * .01f);
            int distER = Mathf.RoundToInt(erMode.DistanceMeters);
            var erState = erMode.State;
            _chainArc.Visible = multER > 1;
            _chainArc.Value = erMode.ChainRemaining01;
            if (erMode.RecoveryCount != _shownRejoins)
            {
                _shownRejoins = erMode.RecoveryCount;
                _rejoinUntil = erMode.ElapsedSeconds + 2;
            }
            if (erMode.SplitMeters > _displayedSplit)
            {
                _displayedSplit = erMode.SplitMeters;
                string comparison = erMode.HasSplitReference
                    ? $"  /  {erMode.SplitDelta:+0.00;-0.00;0.00}s VS BEST" : "  /  FIRST SPLIT";
                _paceLabel.Text = $"{_displayedSplit:N0} m  •  {erMode.SplitSeconds:0.00}s{comparison}";
                _paceLabel.AddThemeColorOverride("font_color", !erMode.HasSplitReference ? Hex("79f5fa")
                    : erMode.SplitDelta <= 0 ? Hex("44ffb0") : Hex("fcd34d"));
                _paceLabel.Visible = true;
            }
            else if (_paceLabel.Visible && erMode.ElapsedSeconds - erMode.SplitSeconds > 3.5f)
                _paceLabel.Visible = false;

            if (_scoreLabel != null && (scoreER != _cachedScore || multER != _cachedMult))
            {
                _cachedScore = scoreER;
                _cachedMult = multER;
                _scoreLabel.Text = multER > 1 ? $"{scoreER:N0}  ×{multER}" : $"{scoreER:N0} PTS";
            }
            if (healthER != _cachedHealth)
            {
                _cachedHealth = healthER;
                _healthLabel.Text = $"HP {healthER}%";
                Color healthColor = healthER <= 30 ? Hex("ff5f7a") : healthER <= 60 ? Hex("f5c451") : Hex("79f5fa");
                _healthLabel.AddThemeColorOverride("font_color", healthColor);
                _panicBar.Value = healthER;
                _panicFill.BgColor = healthColor;
            }
            if (boostPctER != _cachedBoostPct)
            {
                _cachedBoostPct = boostPctER;
            }
            bool countdownStateChanged = erState != _cachedErState;
            if (erState == EndlessRoadMode.RunState.Countdown)
            {
                int cd = Mathf.Max(1, Mathf.CeilToInt(erMode.CountdownRemaining));
                PlayCountdownBeat(cd);
                if (cd != _cachedCountdownSec || countdownStateChanged)
                {
                    _cachedCountdownSec = cd;
                    _checkpointLabel.Text = erMode.RunSeed == DailyRunSeed() ? "DAILY ROAD" : "ENDLESS ROAD";
                }
            }
            else
            {
                if (countdownStateChanged && _cachedErState == EndlessRoadMode.RunState.Countdown)
                    ShowCountdownGo();
                else if (!_countdownGoActive && _countdownLabel != null && IsInstanceValid(_countdownLabel) && _countdownLabel.Visible && _countdownLabel.Text != "GO")
                {
                    // Stale countdown label from a previous path; clear it.
                    ResetCountdownCue();
                }
                if (distER != _cachedDist || countdownStateChanged)
                {
                    _cachedDist = distER;
                    _checkpointLabel.Text = $"{distER:N0} m";
                }
            }

            int rivals = EndlessRoadRivalDirector.Instance?.RivalCount ?? 0;
            if (rivals != _cachedRivals)
            {
                _cachedRivals = rivals;
                _rankLabel.GetParent<Control>().Visible = rivals > 0;
                _rankLabel.Text = rivals == 1 ? "1 RIVAL" : $"{rivals} RIVALS";
            }
            if (erMode.BoostReady != _cachedBoostReady || erState != _cachedErState)
            {
                _cachedBoostReady = erMode.BoostReady;
                _shiftTag.Text = !_cachedBoostReady ? "DRAFT OR NEAR MISS TO REFILL"
                    : $"[{InputBindings.DescribeAction("boost")}] BOOST    [{InputBindings.DescribeAction("drift")}] DRIFT";
            }
            string status = erState switch
            {
                EndlessRoadMode.RunState.Countdown => "HOLD YOUR LANE",
                EndlessRoadMode.RunState.GameOver => "WRECKED",
                EndlessRoadMode.RunState.ImpactRecovery => "IMPACT",
                _ when erMode.ElapsedSeconds < _rejoinUntil => "REJOINED  /  CHAIN RESET",
                _ when healthER <= 30 => "HP CRITICAL",
                _ when erMode.IsBoosting => "BOOSTING",
                _ when EndlessRoadScoreSystem.Instance?.IsDrafting == true => "DRAFTING",
                _ when _kart?.CurrentDriftPhase == Kart.DriftPhase.Holding => "DRIFTING",
                _ when distER < 240 => "PASS CLOSE  /  BOOST OUT",
                _ when boostPctER >= 100 => "BOOST READY",
                _ => "DRAFT FOR BOOST"
            };
            if (status != _roadStatus)
            {
                _roadStatus = status;
                SetHudStatus(status, healthER <= 30 ? Hex("f5c451") : Hex("00f0ff"));
            }
            _cachedErState = erState;
            if (_districtHudLabel != null)
            {
                string sectorText = DistrictRules.GetSectorName(erMode.CurrentSector).ToUpperInvariant();
                if (sectorText != _districtHudText)
                {
                    _districtHudText = sectorText;
                    _districtHudLabel.Text = sectorText;
                    _districtHudLabel.AddThemeColorOverride("font_color", Hex("fcd34d"));
                }
            }

            return;
        }

        int peerId = IsNetworked() ? Multiplayer.GetUniqueId() : 1;
        int cash = GameManager.Instance != null ? GameManager.Instance.GetPlayerMoney(peerId) : 0;
        int health = GameManager.Instance != null ? GameManager.Instance.GetPlayerHealth(peerId) : 100;
        TaxiMode mode = TaxiMode.Instance;

        if (mode != null)
        {
            int earned = mode.IsRaid ? mode.RaidCash : mode.GetScore(peerId);
            int quota = mode.IsRaid ? mode.RaidQuota : mode.CurrentCashQuota;
            int stage = mode.IsRaid ? (mode.RaidWaiting ? 0 : mode.RaidPit ? -mode.RaidWave : mode.RaidWave) : mode.ShiftNumber;
            if (stage != _cachedShift || quota != _cachedQuota || earned != _cachedEarnings)
            {
                _cachedShift = stage;
                _cachedQuota = quota;
                _cachedEarnings = earned;
                _shiftTag.Text = mode.IsRaid
                    ? mode.RaidWaiting ? "HEIST  //  WAITING FOR A TEAMMATE"
                        : mode.RaidPit ? $"WAVE {mode.RaidWave} CLEARED  //  PIT STOP"
                        : $"WAVE {mode.RaidWave}/{RaidRules.RaidWaveCount}  •  TEAM  ${earned:N0} / ${quota:N0}"
                    : mode.EndlessRunActive
                    ? $"SHIFT {_cachedShift}  //  QUOTA  ${earned:N0} / ${_cachedQuota:N0}"
                    : $"TARGET  ${_cachedQuota:N0}";
            }
            if (_districtHudLabel != null && !_wasRepairInProgress)
            {
                int heatPct = Mathf.RoundToInt(mode.CityHeat);
                if (_lastHeat != heatPct || _lastDistrict != mode.CurrentPlayerDistrict)
                {
                    _lastHeat = heatPct;
                    _lastDistrict = mode.CurrentPlayerDistrict;
                    string district = DistrictRules.GetDistrictName(_lastDistrict);
                    _districtHudText = heatPct > 0 ? $"{district}  •  HEAT {heatPct}%" : district;
                    _districtHudLabel.Text = _districtHudText;
                    _districtHudLabel.AddThemeColorOverride("font_color", heatPct >= 75 ? Hex("ff4276") : Hex("79f5fa"));
                }
            }
        }
        if (_scoreLabel != null && cash != _cachedScore)
        {
            _cachedScore = cash;
            _scoreLabel.Text = $"${cash:N0}";
        }
        if (_healthLabel != null && health != _cachedHealth)
        {
            _cachedHealth = health;
            int maxHp = DailyCityRules.MinimumHealth(0);
            _healthLabel.Text = maxHp == 100 ? $"HP {health}%" : $"HP {health}/{maxHp}";
            int percent = health * 100 / maxHp;
            Color healthColor = percent <= 30 ? Hex("ff5f7a") : percent <= 60 ? Hex("f5c451") : Hex("8fd8c6");
            _healthLabel.AddThemeColorOverride("font_color", healthColor);
        }
        if (_timerLabel != null && mode != null)
        {
            if (mode.IsRaid && (mode.RaidWaiting || mode.RaidPit))
            {
                int remaining = mode.RaidWaiting ? -30 : Mathf.Max(0, Mathf.CeilToInt((float)mode.TimeRemaining));
                if (_cachedTimerSec != remaining || _timerColor != FareCyan)
                {
                    _cachedTimerSec = remaining;
                    _timerLabel.Text = mode.RaidWaiting ? "WAITING" : $"PIT {remaining}s";
                    _timerColor = FareCyan;
                    _timerLabel.AddThemeColorOverride("font_color", _timerColor);
                }
                _cachedCountdownSec = -1;
            }
            else if (mode.Phase == TaxiMode.MatchPhase.Countdown)
            {
                int cd = Mathf.Max(1, Mathf.CeilToInt((float)mode.CountdownRemaining));
                if (cd != _cachedCountdownSec)
                {
                    _cachedCountdownSec = cd;
                    _timerLabel.Text = $"START {cd}";
                }
            }
            else if (mode.Phase == TaxiMode.MatchPhase.Active)
            {
                int totalSeconds = Mathf.Max(0, Mathf.CeilToInt((float)mode.TimeRemaining));
                if (totalSeconds != _cachedTimerSec)
                {
                    _cachedTimerSec = totalSeconds;
                    int minutes = totalSeconds / 60;
                    int seconds = totalSeconds % 60;
                    _timerLabel.Text = $"{minutes:00}:{seconds:00}";
                }

                bool urgent = totalSeconds is > 0 and <= 30
                    && (AccessibilitySettings.ReducedMotion || Time.GetTicksMsec() % 400 < 200);
                Color clock = urgent ? FareRed : Colors.White;
                if (_timerColor != clock)
                {
                    _timerColor = clock;
                    _timerLabel.AddThemeColorOverride("font_color", clock);
                }
            }
            else if (mode.Phase == TaxiMode.MatchPhase.Finished || mode.Phase == TaxiMode.MatchPhase.Intermission)
            {
                if (_cachedTimerSec != -10)
                {
                    _cachedTimerSec = -10;
                    _timerLabel.Text = "TIME: DONE";
                }
            }
            else
            {
                if (_cachedTimerSec != -20)
                {
                    _cachedTimerSec = -20;
                    _timerLabel.Text = "TIME: --:--";
                }
            }
        }
        if (_rankLabel != null && mode != null)
        {
            int rank = mode.GetRank(peerId);
            int total = Mathf.Max(1, mode.Scores.Count);
            if (rank != _cachedRank || total != _cachedRankTotal)
            {
                _cachedRank = rank;
                _cachedRankTotal = total;
                _rankLabel.Text = mode.IsRaid ? $"CREW {total}" : $"{rank}/{total}";
            }
        }

        UpdateGear(peerId);

        UpdateSkillStrip(peerId);

        if (_kart != null && GodotObject.IsInstanceValid(_kart))
        {
            _activePromptKind = KartPrompt.None;
            bool boarding = _kart.BoardingProgress > 0;
            if (_wasBoarding && !boarding && _kart.ActivePassenger.HasValue)
                _goLabelAlpha = 1.0f;
            _wasBoarding = boarding;

            UpdateObjectiveIndicator(mode);
            ApplyFarePresentation(mode, peerId);
            UpdateRepairKartPrompt();
            if (_goLabelAlpha > 0 && _activePromptKind == KartPrompt.None)
            {
                RequestKartPrompt(KartPrompt.Go, new Color(0.2f, 1f, 0.55f, _goLabelAlpha), ">> GO <<");
                _goLabelAlpha -= (float)GetProcessDeltaTime() * 1.2f;
            }
            else
                _goLabelAlpha = 0;

            if (_kart.LastFarePayoutMs > _lastFareReceiptSeen)
            {
                _lastFareReceiptSeen = _kart.LastFarePayoutMs;
                var payout = _kart.LastFarePayout;
                if (payout.Golden)
                {
                    var drop = mode.LastGoldenDrop;
                    string bonus = drop.Kind switch
                    {
                        "cosmetic" => CosmeticCatalog.Find(drop.CosmeticId)?.Name.ToUpperInvariant() ?? "NEW COSMETIC",
                        "duplicate" => $"+{drop.ScrapBonus} SCRAP  +{drop.XpBonus} XP",
                        _ => $"+{drop.ScrapBonus} SCRAP  +{drop.NeonBonus} NEON"
                    };
                    ShowReward($"+${payout.FinalPayout} GOLDEN FARE\n{bonus}", Hex("fcd34d"), pulseFare: true);
                }
                else
                    ShowReward($"+${payout.FinalPayout} FARE PAID!", Hex("00ff88"), pulseFare: true);
                string receipt = $"BASE ${payout.BaseFare}";
                if (payout.CleanDrivingBonus > 0) receipt += $"   CLEAN +${payout.CleanDrivingBonus}";
                if (payout.ServiceTip > 0) receipt += $"   REQUEST +${payout.ServiceTip}";
                if (payout.StyleTip > 0) receipt += $"   STYLE +${payout.StyleTip}";
                if (payout.PanicDeduction > 0) receipt += $"   PANIC -${payout.PanicDeduction}";
                ShowSpeech(receipt, Hex("f5c451"), true);
            }
            RenderActiveKartPrompt();
        }
    }

    private void UpdateObjectiveIndicator(TaxiMode mode)
    {
        if (_checkpointLabel == null || _objectiveDirectionLabel == null || _kart == null || mode == null)
            return;

        if (!mode.TryGetObjectiveForKart(_kart, out TaxiMode.ObjectiveTarget target))
        {
            _rideTag.Visible = false;
            _service.Visible = _dispatchLine.Visible = false;
            _radar.SetDrive(_kart, TrackBuilder.Instance, null);
            if (_cachedObjectiveSearching == false)
            {
                _cachedObjectiveSearching = true;
                _cachedObjectiveDistance = int.MinValue;
                _checkpointLabel.Text = "FARE: SEARCHING";
            }
            _objectiveDirectionLabel.Visible = false;
            return;
        }

        var track = TrackBuilder.Instance;
        _radar.SetDrive(_kart, track, target.WorldPosition);
        UpdateDispatchHud(mode, target);
        if (target.Kind == TaxiMode.ObjectiveKind.Dropoff && track != null && _kart.ActivePassenger is { } rider)
        {
            // The customer's district controls pricing. The marker can be in another district.
            var goal = target.WorldPosition;
            var district = DistrictRules.Classify(goal.X, goal.Z, track.MaxHalfX, track.MaxHalfZ);
            string kind = rider.IsGolden ? "GOLD" : rider.Archetype switch
            {
                GameManager.CustomerArchetype.ThrillSeeker => "THRILL SEEKER",
                GameManager.CustomerArchetype.VIP => "VIP",
                _ => "PASSENGER"
            };
            // Only local shifts have the full fare modifiers. Network payouts are host-authoritative.
            int quote = IsNetworked() ? 0 : GameManager.Instance?.QuoteActiveBase(_kart, rider) ?? 0;
            var offer = rider.Offer;
            string stop = offer?.Stop.Length > 0 ? offer.Stop : DistrictRules.GetDistrictName((int)district);
            _rideTag.SetRide(stop, offer?.Rider.Length > 0 ? offer.Rider : kind, quote, _arcade, _condensed);
            _rideTag.Visible = true;
        }
        else
            _rideTag.Visible = false;
        int distanceInt = Mathf.RoundToInt(target.Distance);
        bool golden = target.Pickup?.IsGolden ?? _kart.ActivePassenger?.IsGolden ?? false;
        if (_cachedObjectiveSearching || target.Kind != _cachedObjectiveKind || distanceInt != _cachedObjectiveDistance || _cachedGolden != golden)
        {
            _cachedObjectiveSearching = false;
            _cachedObjectiveKind = target.Kind;
            _cachedGolden = golden;
            _cachedObjectiveDistance = distanceInt;
            string prefix = target.Kind switch
            {
                TaxiMode.ObjectiveKind.Dropoff => "DROPOFF",
                TaxiMode.ObjectiveKind.Repair => "REPAIR",
                _ => "PICKUP"
            };
            _checkpointLabel.Text = golden ? $"GOLD 2x  •  {distanceInt}m" : $"{prefix}: {distanceInt}m";
        }

        if (target.Pickup is { } pickup && GameManager.Instance != null)
        {
            int quote = GameManager.Instance.QuotePickup(_kart, pickup, _cachedCabMasteryLevel,
                mode.HasLocalPermitForDistrict(pickup.DistrictIndex));
            if (_quotedBaseFare != quote)
            {
                _quotedBaseFare = quote;
                _pickupInstruction = $"STOP IN RING  •  ${quote} BASE";
            }
        }
        float speedSq = _kart.LinearVelocity.LengthSquared();
        float closing = Mathf.Max(0, _kart.LinearVelocity.Dot((target.WorldPosition - _kart.GlobalPosition).Normalized()));
        float approach = mode.DispatchEnabled ? Mathf.Min(32, closing * (0.4f + closing / 112f)) : 0f;
        float brake = mode.DispatchEnabled ? Mathf.Min(approach, closing * (0.19f + closing / 112f)) : 0;
        bool brakeForPickup = target.Kind == TaxiMode.ObjectiveKind.Pickup && target.Distance <= Mathf.Max(5, brake)
            && _kart.BoardingProgress <= 0 && speedSq >= 0.8f * 0.8f;
        bool brakeForDropoff = target.Kind == TaxiMode.ObjectiveKind.Dropoff && target.Distance <= Mathf.Max(6, brake)
            && speedSq > TaxiMode.DropoffSettleSpeed * TaxiMode.DropoffSettleSpeed;
        if (brakeForPickup || brakeForDropoff)
            RequestKartPrompt(KartPrompt.Stop, target.Distance > 6 ? FareYellow : Hex("ff4567"),
                target.Distance > 6 ? "> BRAKE <" : ">> STOP <<");
        else if (target.Distance <= approach && target.Kind != TaxiMode.ObjectiveKind.Repair)
            RequestKartPrompt(KartPrompt.Stop, FareYellow, ">         <");

        Color targetColor = target.Color;
        if (target.Distance <= 45.0f && target.Distance > 0.0f)
        {
            // Close proximity beacon flash
            targetColor = AccessibilitySettings.ReducedMotion ? FareFlash : (Time.GetTicksMsec() % 300 < 150) ? FareFlash : target.Color;
        }
        if (targetColor != _cachedObjectiveColor)
        {
            _cachedObjectiveColor = targetColor;
            _checkpointLabel.AddThemeColorOverride("font_color", targetColor);
            _objectiveDirectionLabel.AddThemeColorOverride("font_color", targetColor);
        }
        _objectiveDirectionLabel.Visible = true;

        Camera3D camera = GetViewport().GetCamera3D();
        if (camera == null)
            return;

        Vector3 toTarget = target.WorldPosition - _kart.GlobalPosition;
        toTarget.Y = 0.0f;
        Vector3 forward = -camera.GlobalTransform.Basis.Z;
        forward.Y = 0.0f;
        if (toTarget.LengthSquared() > 0.001f && forward.LengthSquared() > 0.001f)
            _objectiveDirectionLabel.Rotation = -forward.SignedAngleTo(toTarget, Vector3.Up);
    }

    private void UpdateSkillStrip(int peer)
    {
        var game = GameManager.Instance;
        if (game == null) return;
        int trunk = game.GetTrunkFareCount(peer);
        float surge = game.GetSurgeMultiplier(peer);
        var state = (peer, trunk, surge, _cachedCabMasteryLevel);
        if (_skillStripState == state && game.HasSameSkills(peer, _shownSkills)) return;
        _skillStripState = state;
        _shownSkills = game.GetActiveSkills(peer);
        _skillStripLabel.Visible = _shownSkills.Length > 0 || _cachedCabMasteryLevel >= 2;
        if (!_skillStripLabel.Visible) return;

        var parts = new List<string>(_shownSkills.Length + 1);
        foreach (string id in _shownSkills)
        {
            string tag = SkillCatalog.Find(id)?.ShortTag ?? id.ToUpperInvariant();
            if (id == "surge_meter" && surge > 1f) tag += $" {surge:0.##}x";
            if (id == "double_fare_rig" && trunk > 0) tag += ":TRUNK";
            parts.Add(tag);
        }
        if (_cachedCabMasteryLevel >= 2)
            parts.Add((_cachedCabMasteryLevel >= 3 ? "★ LV" : "LV") + _cachedCabMasteryLevel);
        _skillStripLabel.Text = string.Join("  •  ", parts);
    }

    private void UpdateGear(int peerId)
    {
        var game = GameManager.Instance;
        var weapon = game?.GetPlayerWeapon(peerId);
        bool armed = weapon is { IsDepleted: false };
        int nitro = armed ? 0 : game?.GetNitrousCharges(peerId) ?? 0;
        bool armor = !armed && game?.HasArmorPlating(peerId) == true;
        bool radar = !armed && game?.HasFareRadar(peerId) == true;
        var gear = (weapon?.Class ?? default, weapon?.WeaponId, weapon?.Ammo ?? 0, weapon?.Reserve ?? 0, nitro, armor, radar);
        if (_cachedGear == gear) return;
        _cachedGear = gear;
        _weaponLabel.GetParent<Control>().Visible = armed || nitro > 0 || armor || radar;
        if (armed)
        {
            _weaponLabel.Text = weapon.Reserve > 0 ? $"{weapon.DisplayName} [{weapon.Ammo}/{weapon.Reserve}]" : $"{weapon.DisplayName} [{weapon.Ammo}]";
            _weaponLabel.AddThemeColorOverride("font_color", weapon.Class switch
            {
                GameManager.WeaponClass.Rocket => Hex("ff007f"),
                GameManager.WeaponClass.Special => FareTeal,
                _ => FareCyan
            });
        }
        else
        {
            string badges = armor ? "ARMOR " : "";
            if (nitro > 0) badges += $"NITRO({nitro}) ";
            if (radar) badges += "RADAR";
            _weaponLabel.Text = badges.TrimEnd();
            _weaponLabel.AddThemeColorOverride("font_color", FareFlash);
        }
    }

    private void SetHudStatus(string text, Color color)
    {
        if (text != _lastStatus)
            _statusLabel.Text = _lastStatus = text;
        if (_lastStatusColor != color)
        {
            _lastStatusColor = color;
            _statusLabel.AddThemeColorOverride("font_color", color);
        }
    }



    private void ApplyFarePresentation(TaxiMode mode, int peerId)
    {
        if (_kart == null || !GodotObject.IsInstanceValid(_kart) || _statusLabel == null)
            return;

        float settle = mode?.GetDropoffSettleProgress(peerId) ?? 0.0f;
        FareHudState state = settle > 0.0f && _kart.ActivePassenger.HasValue
            ? FareHudState.Settling
            : _kart.BoardingProgress > 0.0f
                ? FareHudState.Boarding
                : _kart.ActivePassenger.HasValue
                    ? FareHudState.Hired
                    : FareHudState.Vacant;

        _panicLimit.Visible = state == FareHudState.Hired && mode?.DispatchEnabled == true;
        if (state == FareHudState.Boarding) PrepareStory();
        else if (state is FareHudState.Vacant or FareHudState.Settling) EndStory();
        switch (state)
        {
            case FareHudState.Boarding:
            {
                int boardPct = Mathf.RoundToInt(_kart.BoardingProgress * 100.0f);
                SetHudStatus("PASSENGER BOARDING", FareYellow);
                if (mode?.DispatchEnabled != true) RequestKartPrompt(KartPrompt.Wait, FareYellow, "WAIT");
                _cachedObjectiveDistance = int.MinValue;
                _objectiveDirectionLabel.Visible = false;
                _checkpointLabel.Text = "BOARDING";
                if (_panicBar != null)
                {
                    _panicBar.Visible = true;
                    _panicBar.Value = boardPct;
                    _panicFill.BgColor = FareYellow;
                }
                break;
            }
            case FareHudState.Settling:
            {
                int settlePct = Mathf.RoundToInt(settle * 100.0f);
                SetHudStatus("SETTLING FARE", FareTeal);
                if (mode?.DispatchEnabled != true) RequestKartPrompt(KartPrompt.Wait, FareTeal, "WAIT");
                _cachedObjectiveDistance = int.MinValue;
                _objectiveDirectionLabel.Visible = false;
                _checkpointLabel.Text = "DROPOFF";
                if (_panicBar != null)
                {
                    _panicBar.Visible = true;
                    _panicBar.Value = settlePct;
                    _panicFill.BgColor = FareTeal;
                }
                break;
            }
            case FareHudState.Hired:
            {
                int panic = Mathf.RoundToInt(_kart.PanicMeter);
                SetHudStatus(panic >= 75 ? "PANIC: CRITICAL" : panic >= 50 ? "PANIC: HIGH"
                    : mode?.Ride?.Fixed == true ? $"PANIC  {panic}  /  100" : _kart.ActivePassenger.Value.Archetype switch
                    {
                        GameManager.CustomerArchetype.VIP => "VIP  //  KEEP IT SMOOTH",
                        GameManager.CustomerArchetype.ThrillSeeker => _kart.VehicleOption == 2 ? "THRILL  //  2.5X TIPS" : "THRILL  //  2X TIPS",
                        _ => "PASSENGER PANIC"
                    }, panic >= 75 ? FareRed : panic >= 50 ? FareYellow : FareCyan);
                if (_panicBar != null)
                {
                    _panicBar.Visible = true;
                    _panicBar.Value = panic;
                    Color meter = panic >= 75 ? FareRed : panic >= 50 ? FareYellow : FareGreen;
                    if (_panicFill.BgColor != meter) _panicFill.BgColor = meter;
                }
                var rider = _kart.ActivePassenger.Value.Archetype;
                bool thrill = rider == GameManager.CustomerArchetype.ThrillSeeker;
                bool vip = rider == GameManager.CustomerArchetype.VIP;
                bool group = rider == GameManager.CustomerArchetype.Commuter;
                if (panic >= 82)
                {
                    if (_reader?.Playing != true)
                        TriggerPassengerSpeech(vip ? "MY SUIT!" : group ? "WE JUST ATE!" : PanicLines[_speaker % 3], FareRed);
                }
                else if (TellStory() || _reader?.Playing == true || Time.GetTicksMsec() < _nextBeat)
                    break;
                else if (_kart.DriftAmount >= 0.65f && _kart.LinearVelocity.LengthSquared() > 100f)
                    TriggerPassengerSpeech(thrill ? "DO THAT AGAIN!" : vip ? "THE COFFEE!" : group ? "LEAN LEFT!" : "NICE DRIFT!", FareTeal);
                else if (_kart.LinearVelocity.LengthSquared() >= 784f)
                    TriggerPassengerSpeech(thrill ? "FASTER!" : vip ? "SMOOTHLY, PLEASE." : FastLines[_speaker % FastLines.Length], FareFlash);
                break;
            }
            default:
                SetHudStatus(_cachedObjectiveSearching ? "LOOKING FOR FARES"
                    : _cachedObjectiveKind == TaxiMode.ObjectiveKind.Repair ? "REPAIR TO GET FARES" : _pickupInstruction, FareReady);
                if (_panicBar != null) _panicBar.Visible = false;
                break;
        }
    }

    public void TriggerFloatingCash(string text, Color color)
    {
        ShowReward(text, color);
        AudioManager.Instance?.PlayLocal(AudioManager.Cue.Cash, -2.0f, 1.05f);
    }

    // Fare completion already plays the cash cue on the kart.

    private void ResetCountdownCue()
    {
        _countdownTween?.Kill();
        _countdownTween = null;
        _countdownBeatValue = int.MinValue;
        _countdownGoActive = false;
        _countdownGoUntilMs = 0;
        if (_countdownLabel != null && IsInstanceValid(_countdownLabel))
        {
            _countdownLabel.Visible = false;
            _countdownLabel.Text = "";
            _countdownLabel.Modulate = Colors.White;
            _countdownLabel.Scale = Vector2.One;
            _countdownLabel.Rotation = 0f;
            _countdownLabel.AddThemeColorOverride("font_color", Hex("fcd34d"));
        }
    }

    private void PlayCountdownBeat(int value)
    {
        if (_countdownLabel == null || !IsInstanceValid(_countdownLabel))
            return;
        if (_countdownGoActive)
        {
            // A new countdown restarted while GO was showing; clear stale GO.
            _countdownGoActive = false;
            _countdownGoUntilMs = 0;
            _countdownTween?.Kill();
            _countdownTween = null;
        }
        if (value == _countdownBeatValue && _countdownLabel.Visible)
        {
            _countdownLabel.Text = value.ToString();
            return;
        }

        _countdownBeatValue = value;
        _countdownLabel.Text = value.ToString();
        _countdownLabel.Visible = true;
        _countdownLabel.PivotOffset = _countdownLabel.Size * 0.5f;
        _countdownLabel.Rotation = 0f;
        _countdownLabel.Scale = Vector2.One;
        _countdownLabel.Modulate = Colors.White;
        _countdownLabel.AddThemeColorOverride("font_color", Hex("fcd34d"));

        _countdownTween?.Kill();
        _countdownTween = null;
        if (AccessibilitySettings.ReducedMotion)
            return;

        _countdownLabel.Scale = new Vector2(1.18f, 1.18f);
        _countdownLabel.Modulate = new Color(1f, 1f, 1f, 0.90f);
        _countdownTween = CreateTween();
        _countdownTween.SetPauseMode(Tween.TweenPauseMode.Stop);
        _countdownTween.SetParallel(true);
        _countdownTween.TweenProperty(_countdownLabel, "scale", Vector2.One, 0.18f)
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        _countdownTween.TweenProperty(_countdownLabel, "modulate:a", 1.0f, 0.12f)
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
    }

    private void ShowCountdownGo()
    {
        if (_countdownLabel == null || !IsInstanceValid(_countdownLabel))
            return;
        if (_countdownGoActive)
            return;

        _countdownGoActive = true;
        _countdownGoUntilMs = Time.GetTicksMsec() + 200;
        _countdownBeatValue = int.MinValue;
        _countdownLabel.Text = "GO";
        _countdownLabel.Visible = true;
        _countdownLabel.PivotOffset = _countdownLabel.Size * 0.5f;
        _countdownLabel.Rotation = 0f;
        _countdownLabel.AddThemeColorOverride("font_color", Hex("8dffb0"));

        _countdownTween?.Kill();
        _countdownTween = null;
        if (AccessibilitySettings.ReducedMotion)
        {
            _countdownLabel.Scale = Vector2.One;
            _countdownLabel.Modulate = Colors.White;
            return;
        }

        _countdownLabel.Scale = new Vector2(1.16f, 1.16f);
        _countdownLabel.Modulate = new Color(1f, 1f, 1f, 0.98f);
        _countdownTween = CreateTween();
        _countdownTween.SetPauseMode(Tween.TweenPauseMode.Stop);
        _countdownTween.TweenProperty(_countdownLabel, "scale", Vector2.One, 0.10f)
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        _countdownTween.Parallel().TweenProperty(_countdownLabel, "modulate:a", 1.0f, 0.05f)
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        _countdownTween.TweenInterval(0.04f);
        _countdownTween.TweenProperty(_countdownLabel, "modulate:a", 0.0f, 0.10f)
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
        _countdownTween.TweenCallback(Callable.From(() =>
        {
            if (!_countdownGoActive)
                return;
            _countdownGoActive = false;
            _countdownGoUntilMs = 0;
            if (_countdownLabel != null && IsInstanceValid(_countdownLabel))
            {
                _countdownLabel.Visible = false;
                _countdownLabel.Modulate = Colors.White;
                _countdownLabel.Scale = Vector2.One;
                _countdownLabel.Rotation = 0f;
                _countdownLabel.AddThemeColorOverride("font_color", Hex("fcd34d"));
            }
        }));
    }

    private void TickCountdownGo()
    {
        if (!_countdownGoActive || _countdownLabel == null || !IsInstanceValid(_countdownLabel))
            return;
        if (Time.GetTicksMsec() < _countdownGoUntilMs)
            return;

        _countdownTween?.Kill();
        _countdownTween = null;
        _countdownGoActive = false;
        _countdownGoUntilMs = 0;
        _countdownLabel.Visible = false;
        _countdownLabel.Text = "";
        _countdownLabel.Modulate = Colors.White;
        _countdownLabel.Scale = Vector2.One;
        _countdownLabel.Rotation = 0f;
        _countdownLabel.AddThemeColorOverride("font_color", Hex("fcd34d"));
    }

    private void ShowReward(string text, Color color, bool pulseFare = false)
    {
        if (_floatingCashLabel == null) return;
        _floatingCashLabel.Text = text;
        _floatingCashLabel.Modulate = color;
        _floatingCashLabel.Visible = true;
        _rewardTime = 0;
        AnimateReward(0);

        if (pulseFare && !AccessibilitySettings.ReducedMotion && _scoreLabel != null && IsInstanceValid(_scoreLabel))
        {
            _rewardPulseTween?.Kill();
            _scoreLabel.PivotOffset = _scoreLabel.Size * 0.5f;
            _scoreLabel.Scale = Vector2.One;
            _rewardPulseTween = CreateTween();
            _rewardPulseTween.SetPauseMode(Tween.TweenPauseMode.Stop);
            _rewardPulseTween.TweenProperty(_scoreLabel, "scale", new Vector2(1.08f, 1.08f), 0.08f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            _rewardPulseTween.TweenProperty(_scoreLabel, "scale", Vector2.One, 0.2f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        }
    }

    // The label has one animation clock. A second reward restarts it, so an
    // older tween can no longer hide a newer reward in a chain of takedowns.

    private void AnimateReward(float delta)
    {
        _rewardTime += delta;
        if (_rewardTime >= 1.6f)
        {
            _floatingCashLabel.Visible = false;
            return;
        }
        float t = Mathf.Min(_rewardTime / .18f, 1f) - 1f;
        _floatingCashLabel.Scale = AccessibilitySettings.ReducedMotion ? Vector2.One : Vector2.One * (1f + .5f * t * t * (2.70158f * t + 1.70158f));
        float rise = AccessibilitySettings.ReducedMotion ? 0f : 1f - _rewardTime / 1.6f;
        _floatingCashLabel.Position = GetViewport().GetVisibleRect().Size * .5f +
            new Vector2(-340f, -215f + 65f * rise * rise);
        if (_rewardTime > 1.1f)
        {
            Color tint = _floatingCashLabel.Modulate;
            tint.A = (1.6f - _rewardTime) * 2f;
            _floatingCashLabel.Modulate = tint;
        }
    }

    public void TriggerPassengerSpeech(string text, Color color) => ShowSpeech(text, color, false);

    private void ShowSpeech(string text, Color color, bool receipt, float duration = 0f)
    {
        if (_passengerSpeechPanel == null || _passengerSpeechLabel == null) return;
        ulong now = Time.GetTicksMsec();
        if (!receipt && _lastPassengerSpeechMs != 0 && now - _lastPassengerSpeechMs < (text == _lastPassengerSpeechText ? 8000UL : 2500UL))
            return;
        _speechTween?.Kill();
        _passengerSpeechPanel.Modulate = Colors.White;
        _lastPassengerSpeechMs = now;
        _lastPassengerSpeechText = text;

        _passengerSpeechLabel.AddThemeFontSizeOverride("font_size", duration > 0f ? 23 : 28);
        _passengerSpeechLabel.Text = text;
        _passengerSpeechLabel.Modulate = color;
        _passengerSpeechPanel.Visible = true;
        _passengerSpeechPanel.PivotOffset = new Vector2(225, 22);
        _passengerSpeechPanel.Scale = Vector2.One;
        if (!receipt && duration == 0f)
            AudioManager.Instance?.PlayLocal(AudioManager.Cue.UiConfirm, -9.0f, 1.35f);

        var tween = _speechTween = CreateTween().SetPauseMode(Tween.TweenPauseMode.Stop);
        if (!AccessibilitySettings.ReducedMotion)
        {
            _passengerSpeechPanel.Scale = Vector2.One * 0.85f;
            tween.TweenProperty(_passengerSpeechPanel, "scale", Vector2.One, 0.16f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        }
        tween.TweenInterval(receipt ? 2.2f : Mathf.Max(1.6f, duration));
        tween.TweenProperty(_passengerSpeechPanel, "modulate:a", 0.0f, 0.35f);
        tween.TweenCallback(Callable.From(() => {
            _speechTween = null;
            _passengerSpeechPanel.Visible = false;
            _passengerSpeechPanel.Modulate = Colors.White;
        }));
    }

    private void UpdateRepairKartPrompt()
    {
        if (_currentScreen != ShellScreen.Gameplay || IsNetworked()) return;
        if (_kart == null || !GodotObject.IsInstanceValid(_kart)) return;

        RepairShop shop = TrackBuilder.Instance?.GetNearestRepairShop(_kart.GlobalPosition);
        if (shop == null || !GodotObject.IsInstanceValid(shop) ||
            !shop.TryGetPromptForLocalKart(out string service, out bool inProgress, out _))
        {
            if (_wasRepairInProgress && _districtHudLabel != null)
            {
                _districtHudLabel.Visible = true;
                _lastDistrict = -1;
            }
            _wasRepairInProgress = false;
            return;
        }

        if (_wasRepairInProgress && !inProgress && GameManager.Instance?.GetPlayerHealth(1) == DailyCityRules.MinimumHealth(0))
            _goLabelAlpha = 1f;
        _wasRepairInProgress = inProgress;
        if (_districtHudLabel != null) _districtHudLabel.Visible = !inProgress;
        if (inProgress && _floatingCashLabel != null && _floatingCashLabel.Text.StartsWith("ENTERING ", System.StringComparison.Ordinal))
            _floatingCashLabel.Visible = false;
        if (inProgress) _lastDistrict = -1;

        if (inProgress)
        {
            _cachedObjectiveDistance = int.MinValue;
            _objectiveDirectionLabel.Visible = false;
            _checkpointLabel.Text = "REPAIR";
            SetHudStatus(service, Hex("f5c451"));
            RequestKartPrompt(KartPrompt.Wait, Hex("f5c451"), "WAIT");
        }
        else if (!_kart.ActivePassenger.HasValue && shop.NeedsService(1))
        {
            SetHudStatus(service, Hex("f5c451"));
        }
    }

    /// <summary>
    /// Single point that writes to _stopLabel. Reads the highest-priority
    /// prompt registered this frame and applies it. Subsystems call
    /// <see cref="RequestKartPrompt"/> during UpdateGameplayStats; this is the
    /// final step.
    /// </summary>

    private void RenderActiveKartPrompt()
    {
        if (_stopLabel == null) return;

        _objectivePanel.Visible = _activePromptKind != KartPrompt.Wait;
        if (_activePromptKind == KartPrompt.None)
        {
            _stopLabel.Visible = false;
            return;
        }

        _stopLabel.Visible = true;
        _stopLabel.Text = _activePromptText;
        _stopLabel.Modulate = _activePromptTint;
    }
}
