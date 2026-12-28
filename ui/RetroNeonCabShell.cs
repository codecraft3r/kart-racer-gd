using Godot;
using System;
using System.Collections.Generic;

public partial class RetroNeonCabShell : CanvasLayer
{
    [Export] public NodePath KartPath { get; set; } = "../Kart";
    [Export] public NodePath PostProcessMeshPath { get; set; } = "../Camera3D/MeshInstance3D";
    [Export] public int DefaultPixelation { get; set; } = 4;

    private const string SettingsPath = "user://pain_taxi_settings.cfg";
    private static string ResolvedSettingsPath => HarnessProfile.Resolve(SettingsPath);

    private enum ShellScreen
    {
        Main,
        Multiplayer,
        Gameplay,
        Paused,
        Settings,
        Credits,
        Results,
        CrownGarage,
        Permits,
        ChopShop,
        Contracts,
        Fleet
    }

    public static RetroNeonCabShell Instance { get; private set; }

    private Control _shellRoot;
    private Control _crtWarp;
    private Control _mainMenuScreen;
    private Control _multiplayerScreen;
    private Control _gameplayScreen;
    private Control _pauseScreen;
    private Control _settingsScreen;
    private Control _creditsScreen;
    private Control _resultsScreen;
    private Control _crownGarageScreen;
    private Control _permitsScreen;
    private Control _chopShopScreen;
    private Label _chopShopResourceLabel;
    private readonly Dictionary<string, Label> _chopShopStatusLabels = new();
    private readonly Dictionary<string, Button> _chopShopButtons = new();
    private readonly Dictionary<string, Button> _chopShopEquipButtons = new();
    private Label _permitsScrapLabel;
    private readonly Dictionary<string, Label> _permitStatusLabels = new();
    private readonly Dictionary<string, Button> _permitButtons = new();
    private Label _permitsFeedbackLabel;
    private Label _chopShopFeedbackLabel;
    private Label _districtHudLabel;
    private Label _paceLabel;
    private int _displayedSplit;
    private string _districtHudText = string.Empty;
    private CrownShowroom _crownShowroom;
    private RetroScanlineOverlay _scanlineOverlay;
    private RetroVignetteOverlay _crtOverlay;

    private Label _scoreLabel;
    private Label _healthLabel;
    private FontFile _arcade, _condensed;
    private StreetRadar _radar;
    private RideTag _rideTag;
    private FareTicker _digitalSpeed;
    private Slipstream _slipstream;
    internal void PassBy(bool right)
    {
        if (!_reducedMotion) _slipstream?.PassBy(right);
    }
    private PanelContainer _objectivePanel;
    private Label _timerLabel;
    private Label _rankLabel;
    private double _playTime;
    private Button _hostButton;
    private Button _hostRaidButton;
    private Button _joinButton;
    private Label _pauseRivalsLabel;
    private Label _checkpointLabel;
    private Label _objectiveDirectionLabel;
    private Label _statusLabel;
    private ProgressBar _panicBar;
    private StyleBoxFlat _panicFill;
    private string _lastStatus;
    private Color _lastStatusColor, _timerColor;
    private int _lastHeat = -1, _lastDistrict = -1;
    private static readonly Color FareYellow = new("f5c451"), FareRed = new("ff0055"),
        FareTeal = new("35e7f2"), FareCyan = new("00f0ff"), FareGreen = new("00ff88"),
        FareFlash = new("fcd34d"), FareReady = new("00ff00");
    private Label _stopLabel;
    private Label _countdownLabel;
    private Label _shiftTag;
    private int _cachedShift, _cachedQuota, _cachedEarnings, _cachedRivals;
    private string _roadStatus;
    private bool _cachedBoostReady;
    private Tween _speechTween;
    private Label _resultTitleLabel;
    private Label _resultGradeLabel;
    private Label _resultHint;
    private Label _vehicleSubtitleLabel;
    
    private bool _wasBoarding = false;
    private float _goLabelAlpha = 0.0f;
    private Tween _countdownTween;
    private int _countdownBeatValue = int.MinValue;
    private bool _countdownGoActive;
    private ulong _countdownGoUntilMs;
    private Tween _screenFadeTween;

    /// <summary>
    /// Centralised kart-control prompt priority. Each frame every subsystem
    /// (pickup zone, repair shop, ...) registers its desired prompt via
    /// <see cref="RequestKartPrompt"/>; the highest-priority one renders on
    /// the shared _stopLabel. Higher enum value = higher priority.
    /// </summary>
    public enum KartPrompt { None = 0, Stop = 1, Wait = 2, Go = 3 }
    private KartPrompt _activePromptKind = KartPrompt.None;
    private Color _activePromptTint = Colors.White;
    private string _activePromptText = string.Empty;

    // Tracks the previous frame's repair-shop-in-progress state so we can
    // emit a one-shot GO when the repair finishes (without that we'd just
    // flip back to STOP the frame after completion).
    private bool _wasRepairInProgress;

    private enum FareHudState
    {
        Vacant,
        Boarding,
        Hired,
        Settling
    }

    /// <summary>
    /// Request a kart-control prompt for this frame. Higher-priority prompts
    /// replace lower-priority ones (Go > Wait > Stop). Equal-priority prompts
    /// keep the first one (don't flicker between callers).
    /// </summary>
    public void RequestKartPrompt(KartPrompt kind, Color tint, string text)
    {
        if ((int)kind <= (int)KartPrompt.None) return;
        if ((int)kind < (int)_activePromptKind) return;
        if ((int)kind > (int)_activePromptKind)
        {
            _activePromptKind = kind;
            _activePromptTint = tint;
            _activePromptText = text;
        }
        else if (_activePromptText != text)
        {
            // Same priority but different caller (e.g. WAIT from repair shop
            // vs WAIT from pickup zone); keep existing text to avoid flicker.
        }
    }
    private Label _resultSummaryLabel;
    private Label _resultStandingsLabel;
    private Label _resultRecordLabel;
    private Button _resultPrimaryButton;
    private Button _pitRepairButton;
    private readonly Button[] _pitSkillButtons = new Button[3];
    private readonly string[] _pitDraftIds = { "", "", "" };
    private Button _pitRerollButton;
    private Control _pitStopSection;
    private Label _skillStripLabel;
    private string[] _shownSkills = Array.Empty<string>();
    private (int Peer, int Trunk, float Surge, int Mastery)? _skillStripState;
    private int _cachedCabMasteryLevel = 1;
    private Label _weaponLabel;
    private Label _connectionStatusLabel;
    private LineEdit _joinAddressField;
    private LineEdit _playerNameField;
    private Label _pauseSpeedLabel;
    private Label _pauseDistanceLabel;
    private Label _volumeLabel;
    private HSlider _volumeSlider;
    private Label _pixelLabel;
    private Button _audioButton;
    private Button _scanlineButton;
    private Button _crtButton;
    private Button _reducedMotionButton;
    private Button _dailyRunButton;
    private Button _dailyCityButton;
    private int _dailyMenuSeed;
    private int _pendingCitySeed;
    private Label _vehicleLabel;
    private Label _vehicleMasteryLabel;
    private Control _crownCustomization;
    private Button _crownRoofSignButton;
    private Button[] _crownSwatchButtons = Array.Empty<Button>();
    private ColorRect[] _crownSwatchIndicators = Array.Empty<ColorRect>();
    private Button[] _crownViewButtons = Array.Empty<Button>();
    private Label _crownGaragePaintLabel;
    private Label _crownGarageStatusLabel;
    private readonly Dictionary<int, Button> _pixelButtons = new();
    private readonly List<Button> _lookButtons = new();
    private static readonly string[] Looks = { "CLASSIC", "NEON", "ARCADE", "CLEAR" };
    private int _look = 1;

    private FontFile _fontBody;
    private FontFile _fontPixel;
    private FontFile _fontOrbitron;
    private FontFile _fontScript;
    private Kart _kart;
    private ShaderMaterial _postProcessMaterial;
    private MeshInstance3D _postProcessMesh;
    private SubViewport _pixelWorld;
    private TextureRect _worldImage;
    public SubViewport PixelWorld => _pixelWorld;
    private Transform3D _kartInitialTransform;
    private bool _hasKartInitialTransform;
    private bool _pendingStartRun;
    private bool _pendingStartEndless;
    private int? _pendingSeedOverride;
    private bool _modeEventsWired;
    private static bool OnHighway => EndlessRoadMode.Instance is { State: not EndlessRoadMode.RunState.Idle };
    private int _announcedUnlockMask = -1;
    private int _awaitingBindingIndex = -1;
    private readonly List<Button> _bindingButtons = new();
    private Label _bindingStatusLabel;

    private ShellScreen _currentScreen = ShellScreen.Main;
    private ShellScreen _previousScreen = ShellScreen.Main;
    private readonly List<System.Action> _modalViewportSyncs = new();
    private int _pixelationFactor;
    internal bool ShowWaterReflection => !_performanceWorld && _currentScreen == ShellScreen.Gameplay;
    private bool _balancedWorld;
    private bool _performanceWorld;
    private Button _performanceButton;
    private Button _renderScaleButton;
    private float _masterVolume = 80.0f;
    // Picture grading. Defaults match the post-process shader so a fresh install looks
    // the same whether or not a settings file exists.
    private float _hazeStrength = 0.55f;
    private float _vignetteStrength = 0.26f;
    private float _shadowLift = 0.40f;
    private bool _audioEnabled = true;
    private bool _scanlinesEnabled;
    private bool _crtEnabled;
    private bool _reducedMotion;
    private int _crownPaintIndex;
    private int _crownSelectedView;
    private bool _crownRoofSignVisible = true;
    private int _selectedVehicleOption;
    private double _cityDistance;
    private double _driftMeters;
    private ulong _lastFareReceiptSeen;

    // Cached HUD dirty tracking to eliminate per-frame allocations
    private int _cachedScore = int.MinValue;
    private int _cachedMult = int.MinValue;
    private int _cachedHealth = int.MinValue;
    private int _cachedBoostPct = int.MinValue;
    private int _cachedDist = int.MinValue;
    private int _cachedCountdownSec = int.MinValue;
    private int _quotedBaseFare;
    private bool _cachedGolden;
    private string _pickupInstruction = "STOP IN PICKUP ZONE";
    private int _cachedObjectiveDistance = int.MinValue;
    private TaxiMode.ObjectiveKind _cachedObjectiveKind;
    private bool _cachedObjectiveSearching;
    private Color _cachedObjectiveColor = new(-1.0f, -1.0f, -1.0f, -1.0f);
    private int _cachedTimerSec = int.MinValue;
    private int _cachedRank = int.MinValue;
    private int _cachedRankTotal = int.MinValue;
    private (GameManager.WeaponClass Class, string Id, int Ammo, int Reserve, int Nitro, bool Armor, bool Radar)? _cachedGear;
    private EndlessRoadMode.RunState _cachedErState = (EndlessRoadMode.RunState)(-1);
    private Label _floatingCashLabel;
    private float _rewardTime = 1.6f;
    private bool _rewardFontReady;
    private Tween _rewardPulseTween;
    private PanelContainer _passengerSpeechPanel;
    private Label _passengerSpeechLabel;
    private ulong _lastPassengerSpeechMs;
    private string _lastPassengerSpeechText = string.Empty;

    public override void _Ready()
    {
        Instance = this;
        ProcessMode = ProcessModeEnum.Always;
        _pixelationFactor = Mathf.Clamp(DefaultPixelation, 1, 16);

        LoadFonts();
        ResolveSceneReferences();
        LoadSettings();
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--performance-world") >= 0)
            _performanceWorld = true;
        InputBindings.LoadAndApply();
        BuildShell();
        WireNetworkEvents();
        if (TaxiMode.Instance != null)
        {
            TaxiMode.Instance.DistrictChanged += OnDistrictChanged;
            TaxiMode.Instance.AlertBannerRequested += OnAlertBannerRequested;
        }
        if (EndlessRoadMode.Instance != null)
            EndlessRoadMode.Instance.SectorChanged += OnSectorChanged;
        SetPixelation(_pixelationFactor);
        ApplyWorldRenderScale();
        SetScanlinesEnabled(_scanlinesEnabled);
        SetCrtEnabled(_crtEnabled);
        SetReducedMotion(_reducedMotion);
        ApplyMasterVolume(_masterVolume);
        ShowScreen(ShellScreen.Main);

        if (_pendingStartRun)
        {
            if (_pendingStartEndless) CallDeferred(nameof(StartEndlessRoad));
            else Callable.From(() => StartCityRun(_pendingCitySeed)).CallDeferred();
        }

        GetViewport().SizeChanged += UpdateCrtTransform;
        GetViewport().SizeChanged += SyncModalViewports;
        GetViewport().SizeChanged += UpdatePixelWorld;
        GetViewport().SizeChanged += ApplyWorldRenderScale;
    }

    public override void _ExitTree()
    {
        EndStory();
        _speech?.Dispose();
        if (Instance == this)
        {
            if (AudioManager.Instance is { } audio) audio.PassengerSpeaking = false;
            Instance = null;
        }

        if (IsInstanceValid(GetViewport()))
        {
            GetViewport().SizeChanged -= UpdateCrtTransform;
            GetViewport().SizeChanged -= SyncModalViewports;
            GetViewport().SizeChanged -= UpdatePixelWorld;
            GetViewport().SizeChanged -= ApplyWorldRenderScale;
            if (_pixelWorld != null)
                GetViewport().Disable3D = false;
        }

        _modalViewportSyncs.Clear();

        if (GetTree() != null)
            GetTree().Paused = false;

        if (MultiplayerManager.Instance != null)
            MultiplayerManager.Instance.ConnectionStateChanged -= OnConnectionStateChanged;

        if (EndlessRoadMode.Instance != null)
        {
            EndlessRoadMode.Instance.StateChanged -= OnEndlessStateChanged;
            EndlessRoadMode.Instance.SectorChanged -= OnSectorChanged;
        }

        if (TaxiMode.Instance != null)
        {
            TaxiMode.Instance.DistrictChanged -= OnDistrictChanged;
            TaxiMode.Instance.AlertBannerRequested -= OnAlertBannerRequested;
        }

        if (_modeEventsWired && TaxiMode.Instance != null)
        {
            TaxiMode.Instance.MatchStateChanged -= OnMatchStateChanged;
        }
    }

    public override void _Input(InputEvent @event)
    {
        if (_photoOverlay?.Visible == true)
        {
            if (@event.IsActionPressed("ui_cancel"))
            {
                CloseRidePhoto();
                GetViewport().SetInputAsHandled();
            }
            return;
        }
        if (_awaitingBindingIndex >= 0)
        {
            CaptureBinding(@event);
            return;
        }

        if (_currentScreen == ShellScreen.Gameplay &&
            (@event.IsActionPressed("radio_prev") || @event.IsActionPressed("radio_next")))
        {
            StepStation(@event.IsActionPressed("radio_prev") ? -1 : 1);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed("ui_cancel"))
        {
            AudioManager.Instance?.PlayUiBack();
            if (_currentScreen == ShellScreen.Gameplay)
                TogglePause();
            else if (_currentScreen == ShellScreen.Paused)
                ResumeRun();
            else if (_currentScreen == ShellScreen.Settings)
                CloseSettings();
            else if (_currentScreen == ShellScreen.Credits)
                CloseCredits();
            else if (_currentScreen == ShellScreen.Multiplayer)
                ShowScreen(ShellScreen.Main);
            else if (_currentScreen == ShellScreen.Results)
                ExitToMainMenu();
            else if (_currentScreen is ShellScreen.CrownGarage or ShellScreen.Permits or ShellScreen.ChopShop or ShellScreen.Contracts or ShellScreen.Fleet)
                ShowScreen(ShellScreen.Main);

            GetViewport().SetInputAsHandled();
        }
    }

    private Label _saveWarning;
    private double _saveRetryDelay;

    public override void _Process(double delta)
    {
        UpdateNowPlaying((float)delta);
        if (RunRecordManager.HasPendingReward)
        {
            if (_saveWarning == null)
            {
                _saveWarning = MakeLabel("PROGRESS UNSAVED   -   RETRYING...", _fontBody, 32, Hex("ffca65"), HorizontalAlignment.Center);
                _saveWarning.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide);
                _saveWarning.MouseFilter = Control.MouseFilterEnum.Ignore;
                _saveWarning.ZIndex = 100;
                AddChild(_saveWarning);
                _saveRetryDelay = 3;
            }
            _saveWarning.Visible = true;
            if ((_saveRetryDelay -= delta) <= 0)
            {
                _saveRetryDelay = 3;
                RunRecordManager.RetryPendingReward();
            }
        }
        else if (_saveWarning != null && _saveWarning.Visible)
            _saveWarning.Visible = false;

        if (_currentScreen == ShellScreen.Contracts && _displayedDay != DailyContracts.Today)
            RefreshContracts(RunRecordManager.Load());
        if (_currentScreen == ShellScreen.Main && _dailyMenuSeed != DailyRunSeed())
            RefreshDailyRunLabel();
        WireModeEvents();

        if (_currentScreen == ShellScreen.Gameplay && _rewardTime < 1.6f)
            AnimateReward((float)delta);

        if (_currentScreen != ShellScreen.Gameplay)
            return;

        float speed = GetKartSpeedMetersPerSecond();
        if (OnHighway)
        {
            if (EndlessRoadMode.Instance.State == EndlessRoadMode.RunState.Running)
                _playTime += delta;
        }
        else if (!IsNetworked() && TaxiMode.Instance?.Phase == TaxiMode.MatchPhase.Active)
        {
            _playTime += delta;
            _cityDistance += speed * delta;
        }
        if (_kart?.CurrentDriftPhase == Kart.DriftPhase.Holding)
            _driftMeters += speed * delta;
        UpdateGameplayStats(speed);
    }

    public void StartRun() => StartCityRun(0);

    public void StartDailyCityRun() => StartCityRun(DailyRunSeed());

    private void StartCityRun(int citySeed)
    {
        if (citySeed > 0 && IsInsideTree() && IsNetworked()) return;
        if (IsShellReady() == false)
        {
            _pendingStartRun = true;
            _pendingStartEndless = false;
            _pendingCitySeed = citySeed;
            return;
        }

        _pendingCitySeed = 0;
        _pendingStartRun = false;
        _pendingStartEndless = false;
        ResetRidePhoto();
        WarmVoice();
        _cityDistance = 0.0;
        _playTime = 0.0;
        _driftMeters = 0.0;
        if (OnHighway) EndlessRoadDirector.Instance?.Deactivate();
        ResetRunHud();
        WireModeEvents();
        TrackBuilder.Instance?.SetEndlessPresentation(false);
        ShowScreen(ShellScreen.Gameplay);
        AnnounceNewUnlocks();

        if (!IsNetworked())
        {
            if (citySeed > 0) GameManager.Instance?.StartDailyCitySession(citySeed);
            else GameManager.Instance?.StartSoloSession();
        }
        UpdateGameplayStats(GetKartSpeedMetersPerSecond());
    }

    /// <summary>
    /// Public entry point for the endless mode. The smoke test and the perf benchmark both
    /// need to start a run, and neither should have to reach a private method to do it.
    /// </summary>
    public void StartEndlessRoadRun()
    {
        StartEndlessRoad();
    }

    /// <summary>
    /// The day's shared seed as YYYYMMDD. It follows UTC so players in every timezone get
    /// the same road on the same day, and the value is printed on the results screen so a
    /// run can be compared or replayed.
    /// </summary>
    public static int DailyRunSeed() => DailyContracts.Today;

    public void StartDailyRun()
    {
        StartEndlessRoadWithSeed(DailyRunSeed());
    }

    /// <summary>Starts Endless Road with a caller-supplied reproducible seed.</summary>
    public void StartEndlessRoadWithSeed(int seed)
    {
        _pendingSeedOverride = seed;
        StartEndlessRoadRun();
    }

    /// <summary>
    /// Typed shell state for the scene harness. Values come from mode and kart APIs rather
    /// than rendered labels, so missing or stale text cannot masquerade as telemetry.
    /// </summary>
    public Godot.Collections.Dictionary ObserveHarnessState()
    {
        Kart kart = _kart;
        EndlessRoadMode endless = OnHighway ? EndlessRoadMode.Instance : null;
        TaxiMode taxi = TaxiMode.Instance;
        bool validKart = kart != null && GodotObject.IsInstanceValid(kart);
        bool hasPassenger = validKart && kart.ActivePassenger.HasValue;
        string modeName = OnHighway ? "endless" : taxi != null ? "taxi" : "unknown";
        int peerId = IsNetworked() ? Multiplayer.GetUniqueId() : 1;
        double score = endless != null
            ? endless.Score
            : GameManager.Instance?.GetPlayerScore(peerId) ?? 0;
        double timeRemaining = taxi?.TimeRemaining ?? 0.0;
        float settleProgress = taxi?.GetDropoffSettleProgress(peerId) ?? 0.0f;
        bool repairActive = false;
        if (validKart && TrackBuilder.Instance != null)
        {
            RepairShop shop = TrackBuilder.Instance.GetNearestRepairShop(kart.GlobalPosition);
            repairActive = shop != null && shop.IsRepairingPeer(peerId);
        }
        string passengerState = !validKart || (!hasPassenger && kart.BoardingProgress <= 0.0f)
            ? "vacant"
            : kart.BoardingProgress > 0.0f
                ? "boarding"
                : "hired";
        var visibleScreens = new Godot.Collections.Array<string>();
        AddVisibleScreen(visibleScreens, _mainMenuScreen, "main");
        AddVisibleScreen(visibleScreens, _multiplayerScreen, "multiplayer");
        AddVisibleScreen(visibleScreens, _gameplayScreen, "gameplay");
        AddVisibleScreen(visibleScreens, _pauseScreen, "paused");
        AddVisibleScreen(visibleScreens, _settingsScreen, "settings");
        AddVisibleScreen(visibleScreens, _crownGarageScreen, "crown_garage");
        AddVisibleScreen(visibleScreens, _permitsScreen, "permits");
        AddVisibleScreen(visibleScreens, _chopShopScreen, "chop_shop");
        AddVisibleScreen(visibleScreens, _contractsScreen, "contracts");
        AddVisibleScreen(visibleScreens, _fleetScreen, "fleet");
        AddVisibleScreen(visibleScreens, _creditsScreen, "credits");
        AddVisibleScreen(visibleScreens, _resultsScreen, "results");

        var result = new Godot.Collections.Dictionary();
        result["screen"] = _currentScreen.ToString().ToLowerInvariant();
        result["actual_screen"] = _currentScreen.ToString().ToLowerInvariant();
        result["visible_screens"] = visibleScreens;
        result["mode"] = modeName;
        result["phase"] = endless != null
            ? endless.State.ToString().ToLowerInvariant()
            : taxi?.Phase.ToString().ToLowerInvariant() ?? "unknown";
        result["score"] = score;
        result["elapsed_seconds"] = _playTime;
        result["time_remaining_seconds"] = timeRemaining;
        result["distance_meters"] = endless?.DistanceMeters ?? 0.0f;
        result["health"] = endless != null
            ? endless.Health
            : GameManager.Instance?.GetPlayerHealth(peerId) ?? 100;
        result["boost"] = endless?.Boost ?? 0.0f;
        result["boost_active"] = endless?.IsBoosting ?? false;
        result["repair_active"] = repairActive;
        result["has_passenger"] = hasPassenger;
        result["passenger_state"] = passengerState;
        result["boarding_progress"] = validKart ? kart.BoardingProgress : 0.0f;
        result["dropoff_settle_progress"] = settleProgress;
        result["panic_meter"] = validKart ? kart.PanicMeter : 0.0f;
        result["drift_phase"] = validKart ? kart.CurrentDriftPhase.ToString().ToLowerInvariant() : "none";
        result["drift_amount"] = validKart ? kart.DriftAmount : 0.0f;
        result["drift_meters"] = _driftMeters;
        result["vehicle_option"] = validKart ? kart.VehicleOption : -1;
        result["vehicle_name"] = validKart ? kart.VehicleName : string.Empty;
        result["seed"] = endless?.RunSeed ?? GameManager.Instance?.DailyCitySeed ?? 0;
        result["daily_city"] = GameManager.Instance?.IsDailyCity == true;
        result["raid"] = taxi?.IsRaid == true;
        result["raid_wave"] = taxi?.RaidWave ?? 0;
        result["raid_cash"] = taxi?.RaidCash ?? 0;
        result["raid_quota"] = taxi?.RaidQuota ?? 0;
        result["raid_waiting"] = taxi?.RaidWaiting == true;
        result["raid_pit"] = taxi?.RaidPit == true;
        result["raid_won"] = taxi?.RaidWon == true;
        var records = RunRecordManager.Load();
        result["dispatch_rank"] = records.DispatchRank;
        result["dispatch_xp"] = records.DispatchXp;
        result["scrap"] = records.Scrap;
        result["rivals_wrecked_run"] = taxi?.RivalsWreckedRun ?? 0;
        result["active_skills"] = new Godot.Collections.Array<string>(GameManager.Instance?.GetActiveSkills(peerId) ?? Array.Empty<string>());
        int masteryOpt = validKart ? Mathf.Clamp(kart.VehicleOption, 0, CabPerkRules.VehicleCount - 1) : 0;
        result["cab_mastery_level"] = CabPerkRules.ComputeMasteryLevel(records.CabMasteryXp[masteryOpt]);
        result["surge_multiplier"] = GameManager.Instance?.GetSurgeMultiplier(peerId) ?? 1.0f;
        result["current_district"] = taxi?.CurrentPlayerDistrict ?? 0;
        result["highway_sector"] = endless?.CurrentSector ?? 0;
        result["city_heat"] = taxi?.CityHeat ?? 0.0f;
        result["unlocked_permits"] = new Godot.Collections.Array<string>(records.UnlockedPermits ?? new List<string>());
        result["neon_cells"] = records.NeonCells;
        result["contraband_tech"] = records.ContrabandTech;
        result["equipped_starting_weapon"] = records.EquippedStartingWeaponId ?? string.Empty;
        var currentWeapon = GameManager.Instance?.GetPlayerWeapon(peerId);
        result["weapon_id"] = currentWeapon?.WeaponId ?? string.Empty;
        result["weapon_tier"] = currentWeapon?.Tier ?? 0;
        result["weapon_capacity"] = currentWeapon?.MaxAmmo ?? 0;
        result["weapon_name"] = currentWeapon != null && !currentWeapon.IsDepleted ? currentWeapon.DisplayName : string.Empty;
        result["weapon_ammo"] = currentWeapon != null && !currentWeapon.IsDepleted ? currentWeapon.Ammo : 0;
        result["weapon_reserve"] = currentWeapon != null && !currentWeapon.IsDepleted ? currentWeapon.Reserve : 0;
        result["weapon_class"] = currentWeapon != null && !currentWeapon.IsDepleted ? (int)currentWeapon.Class : -1;
        result["results_visible"] = _currentScreen == ShellScreen.Results;
        return result;
    }

    private static void AddVisibleScreen(Godot.Collections.Array<string> screens, Control screen, string name)
    {
        if (screen != null && screen.Visible)
            screens.Add(name);
    }

    /// <summary>
    /// Shows today's best on the menu entry, so the daily is meaningful before a run
    /// rather than only afterwards.
    /// </summary>
    private void RefreshDailyRunLabel()
    {
        if (_dailyRunButton == null)
            return;

        _dailyMenuSeed = DailyRunSeed();
        int best = RunRecordManager.GetEndlessBest(_dailyMenuSeed);
        _dailyRunButton.Text = best > 0 ? $"DAILY ROAD    {best:N0} m" : "DAILY ROAD";
        _dailyRunButton.AddThemeFontSizeOverride("font_size", best > 0 ? 24 : 31);
        int cityBest = RunRecordManager.GetDailyCityBest(_dailyMenuSeed);
        var (first, second) = MutatorRules.PickDailyMutators(_dailyMenuSeed);
        var a = MutatorRules.All[first];
        var b = MutatorRules.All[second];
        string headline = cityBest > 0 ? $"DAILY CITY    ${cityBest:N0}" : "DAILY CITY";
        _dailyCityButton.Text = $"{headline}\n{a.Name} + {b.Name}";
        _dailyCityButton.AddThemeFontSizeOverride("font_size", 21);
        _dailyCityButton.TooltipText = $"{a.Description}\n{b.Description}\nNew challenge at midnight UTC";
    }

    private void StartEndlessRoad()
    {
        if (IsShellReady() == false)
        {
            _pendingStartRun = true;
            _pendingStartEndless = true;
            return;
        }

        _pendingStartRun = false;
        _pendingStartEndless = false;
        if (IsNetworked() || !IsInstanceValid(_kart)) return;
        // Consumed here so a later unseeded run is not pinned to the daily seed.
        int seedOverride = _pendingSeedOverride ?? (int)GD.RandRange(1, 2147483646);
        _pendingSeedOverride = null;
        _cityDistance = 0.0;
        _playTime = 0.0;
        _driftMeters = 0.0;
        _objectiveDirectionLabel.Visible = false;
        if (!_rewardFontReady && _arcade != null)
        {
            // Cache the score font and its outline before the first impact.
            foreach (char ch in "TAKEDOWN! +BOOST RIVAL WRECKED! +95 NEAR MISS!")
            {
                int glyph = _arcade.GetGlyphIndex(42, ch, 0);
                _arcade.RenderGlyph(0, new Vector2I(42, 0), glyph);
                _arcade.RenderGlyph(0, new Vector2I(42, 8), glyph);
            }
            _rewardFontReady = true;
        }
        WireModeEvents();
        TrackBuilder.Instance?.SetEndlessPresentation(true);
        GameManager.Instance?.ResetSoloSession();
        EndlessRoadDirector.EnsureInTree(this);
        EndlessRoadDirector.Instance.Activate(_kart, seedOverride);
        if (_stockRoad) _kart.ApplyLocalStyle(RunRecordManager.Load(), true);
        ResetRoadTarget(EndlessRoadMode.Instance);
        ResetRunHud();
        ShowScreen(ShellScreen.Gameplay);
        AnnounceNewUnlocks();
        UpdateGameplayStats(0);
    }

    public void HostRush() => HostMatch(false);

    public void HostRaid() => HostMatch(true);

    private void HostMatch(bool raid)
    {
        if (MultiplayerManager.Instance == null)
        {
            SetConnectionStatus("MULTIPLAYER MANAGER MISSING", true);
            return;
        }

        MultiplayerManager.Instance.RaidRequested = raid;
        Error err = MultiplayerManager.Instance.Host();
        if (err != Error.Ok) MultiplayerManager.Instance.RaidRequested = false;
        SetConnectionStatus(err == Error.Ok ? (raid ? "HOSTING RAID..." : "HOSTING RUSH...") : $"HOST ERROR: {err}", err != Error.Ok);
    }

    public void JoinRush()
    {
        if (MultiplayerManager.Instance == null)
        {
            SetConnectionStatus("MULTIPLAYER MANAGER MISSING", true);
            return;
        }

        string address = _joinAddressField?.Text?.Trim();
        if (string.IsNullOrWhiteSpace(address))
            address = "127.0.0.1";

        Error err = MultiplayerManager.Instance.Join(address);
        SetConnectionStatus(err == Error.Ok ? $"CONNECTING TO {address}..." : $"JOIN ERROR: {err}", err != Error.Ok);
    }

    public void SetKart(Kart kart)
    {
        if (kart == null || !GodotObject.IsInstanceValid(kart))
        {
            _kart = null;
            _hasKartInitialTransform = false;
            return;
        }

        _kart = kart;
        _hasKartInitialTransform = true;
        _kartInitialTransform = _kart.GlobalTransform;

        if (_kart.IsLocalPlayer)
        {
            RunRecordManager.RunRecordData records = RunRecordManager.Load();
            _selectedVehicleOption = GetUnlockedVehicleOption(_selectedVehicleOption, _kart.VehicleOptionCount, records);
            _kart.SetCrownPaint(_crownPaintIndex);
            _kart.SetCrownRoofSign(_crownRoofSignVisible);
            _kart.SetVehicleOption(_selectedVehicleOption);
            RefreshGarageLabel(records);
        }
    }

    public void TogglePause()
    {
        if (_currentScreen == ShellScreen.Gameplay)
        {
            UpdatePauseStats();
            ShowScreen(ShellScreen.Paused);
        }
        else if (_currentScreen == ShellScreen.Paused)
        {
            ResumeRun();
        }
    }

    public void ResumeRun()
    {
        _cachedErState = (EndlessRoadMode.RunState)(-1);
        ShowScreen(ShellScreen.Gameplay);
    }

    public void RestartRun()
    {
        if (TaxiMode.Instance?.IsRaid == true) return;
        if (OnHighway)
        {
            StartEndlessRoadWithSeed(EndlessRoadMode.Instance.RunSeed);
            return;
        }
        int citySeed = GameManager.Instance?.DailyCitySeed ?? 0;
        ResetKart();
        StartCityRun(citySeed);
    }

    public void AdvanceOrRestartRun()
    {
        if (TaxiMode.Instance?.IsRaid == true)
        {
            ExitToMainMenu();
            ShowScreen(ShellScreen.Multiplayer);
            return;
        }
        if (!IsNetworked() && TaxiMode.Instance?.Phase == TaxiMode.MatchPhase.Intermission)
        {
            ShowScreen(ShellScreen.Gameplay);
            ResetRidePhoto();
            ResetRunHud();
            GameManager.Instance?.ContinueSoloSession();
            return;
        }

        RestartRun();
    }

    public void BuyPitRepair()
    {
        if (IsNetworked() || TaxiMode.Instance?.Phase != TaxiMode.MatchPhase.Intermission)
            return;

        int cost = CabPerkRules.ComputePitRepairCost(_kart?.VehicleOption ?? 0);
        if (GameManager.Instance?.TryPurchaseRepair(1, cost) == true)
            AudioManager.Instance?.PlayUiConfirm();

        RefreshPitStoreButtons();
    }

    public void BuyPitSkillSlot(int slot)
    {
        if (IsNetworked() || TaxiMode.Instance?.Phase != TaxiMode.MatchPhase.Intermission)
            return;

        if (slot < 0 || slot >= _pitDraftIds.Length)
            return;

        string skillId = _pitDraftIds[slot];
        if (string.IsNullOrEmpty(skillId))
            return;

        bool swapped = _replace.Visible && _replace.Selected >= 0;
        if (swapped ? GameManager.Instance.TrySwapPassive(1, _replace.GetItemMetadata(_replace.Selected).AsString(), skillId)
            : GameManager.Instance?.TryPurchaseSkill(1, skillId) == true)
            AudioManager.Instance?.PlayUiConfirm();

        RefreshPitStoreButtons();
    }

    public void RerollPitSkills()
    {
        if (IsNetworked() || TaxiMode.Instance?.Phase != TaxiMode.MatchPhase.Intermission)
            return;

        if (GameManager.Instance?.TryRerollPitStop(1) == true)
            AudioManager.Instance?.PlayUiConfirm();

        RefreshPitStoreButtons();
    }

    public void BuyArmorUpgrade()
    {
        if (IsNetworked() || TaxiMode.Instance?.Phase != TaxiMode.MatchPhase.Intermission)
            return;

        if (GameManager.Instance?.TryPurchaseArmor(1, 200) == true)
            AudioManager.Instance?.PlayUiConfirm();

        RefreshPitStoreButtons();
    }

    public void BuyNitrousUpgrade()
    {
        if (IsNetworked() || TaxiMode.Instance?.Phase != TaxiMode.MatchPhase.Intermission)
            return;

        if (GameManager.Instance?.TryPurchaseNitrous(1, 150) == true)
            AudioManager.Instance?.PlayUiConfirm();

        RefreshPitStoreButtons();
    }

    public void BuyRadarUpgrade()
    {
        if (IsNetworked() || TaxiMode.Instance?.Phase != TaxiMode.MatchPhase.Intermission)
            return;

        if (GameManager.Instance?.TryPurchaseRadar(1, 150) == true)
            AudioManager.Instance?.PlayUiConfirm();

        RefreshPitStoreButtons();
    }

    public void ExitToMainMenu()
    {
        EndStory();
        SetSharedSplit("");
        if (_stockRoad) { _stockRoad = false; _friendPoints = 0; _kart.ApplyLocalStyle(RunRecordManager.Load()); }
        if (OnHighway) EndlessRoadDirector.Instance?.Deactivate();
        else if (!IsNetworked()) TaxiMode.Instance?.FlushRunProgressionOnExit();
        TrackBuilder.Instance?.SetEndlessPresentation(false);
        if (IsNetworked())
            MultiplayerManager.Instance?.Disconnect();
        else
            GameManager.Instance?.ResetSoloSession();
        ResetKart();
        ShowScreen(ShellScreen.Main);
    }

    public void OpenSettings(string fromScreen)
    {
        _previousScreen = fromScreen.Equals("pause", StringComparison.OrdinalIgnoreCase) || _currentScreen == ShellScreen.Paused
            ? ShellScreen.Paused
            : ShellScreen.Main;
        ShowScreen(ShellScreen.Settings);
    }

    public void CloseSettings()
    {
        // Leaving the screen must end any key capture, or gameplay would keep eating input.
        _awaitingBindingIndex = -1;
        ShowScreen(_previousScreen == ShellScreen.Paused ? ShellScreen.Paused : ShellScreen.Main);
    }

    public void OpenCredits()
    {
        ShowScreen(ShellScreen.Credits);
    }

    public void CloseCredits()
    {
        ShowScreen(ShellScreen.Main);
    }

    public void SetVisualPreset(int index)
    {
        _look = Mathf.Clamp(index, 0, Looks.Length - 1);
        SetPixelation(_look switch { 2 => 3, 3 => 1, _ => 2 });
        SetScanlinesEnabled(_look is 0 or 2);
        SetCrtEnabled(_look is 0 or 2);
    }

    public void SetPixelation(int factor)
    {
        _pixelationFactor = Mathf.Clamp(factor, 1, 16);
        _postProcessMaterial?.SetShaderParameter("pixel_size", _pixelationFactor);
        _postProcessMaterial?.SetShaderParameter("treatment", _look);
        for (int i = 0; i < _lookButtons.Count; i++)
            ApplyPixelButtonStyle(_lookButtons[i], i == _look);
        // The grade, quantisation, and dither run in one full-screen pass even at 1x, so OFF
        // hides the overlay instead of paying for a pass with neutral settings.
        if (_postProcessMesh != null)
            _postProcessMesh.Visible = _pixelationFactor > 1;
        UpdatePixelWorld();

        if (_pixelLabel != null)
            _pixelLabel.Text = PixelationLabel(_pixelationFactor);

        foreach (KeyValuePair<int, Button> entry in _pixelButtons)
        {
            bool active = entry.Key == _pixelationFactor;
            ApplyPixelButtonStyle(entry.Value, active);
        }
    }

    // The retro pass takes one sample per pixel block. Render directly on
    // that grid, then nearest-expand only the world. HUD and menus stay native.
    private void UpdatePixelWorld()
    {
        if (_postProcessMaterial == null || DisplayServer.GetName() == "headless" ||
            _postProcessMesh.GetParent() is not Camera3D camera) return;
        Viewport main = GetViewport();
        Vector2I size = GetWindow().Size;
        int scale = _pixelationFactor == 3 ? 3 : _pixelationFactor % 2 == 0 ? 2 : 1;
        bool useGrid = scale > 1 && size.X >= scale && size.Y >= scale;
        if (useGrid && _pixelWorld == null)
        {
            var layer = new CanvasLayer { Layer = -1, Name = "PixelWorldLayer" };
            AddChild(layer);
            _pixelWorld = new SubViewport
            {
                Name = "PixelWorld", World3D = main.World3D, HandleInputLocally = false,
                GuiDisableInput = true, MeshLodThreshold = main.MeshLodThreshold * 0.5f,
                Msaa3D = Viewport.Msaa.Msaa2X
            };
            layer.AddChild(_pixelWorld);
            RenderingServer.ViewportAttachCamera(_pixelWorld.GetViewportRid(), camera.GetCameraRid());
            _worldImage = new TextureRect
            {
                Texture = _pixelWorld.GetTexture(), TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, MouseFilter = Control.MouseFilterEnum.Ignore
            };
            layer.AddChild(_worldImage);
            _worldImage.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        }
        _postProcessMaterial.SetShaderParameter("grid_scale", useGrid ? scale : 1);
        bool showRoad = _currentScreen != ShellScreen.Main;
        main.Disable3D = useGrid || !showRoad;
        if (_pixelWorld == null) return;
        if (useGrid)
        {
            _pixelWorld.Size = (size + Vector2I.One * (scale - 1)) / scale;
            _pixelWorld.MeshLodThreshold = main.MeshLodThreshold / scale;
        }
        _worldImage.Visible = useGrid && showRoad;
        _pixelWorld.RenderTargetUpdateMode = useGrid && showRoad ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
    }

    private void ApplyWorldRenderScale()
    {
        // Scale the 3D world only. Pixelated presets already use a smaller
        // subviewport, and the HUD remains at the window's resolution.
        Vector2I size = GetWindow().Size;
        float pixelBudget = 1280f * 720f;
        float scale = Mathf.Min(1f, Mathf.Sqrt(pixelBudget / Mathf.Max(1f, (float)size.X * size.Y)));
        GetViewport().Scaling3DScale = _performanceWorld ? scale : _balancedWorld ? .82f : 1f;
        if (_performanceButton != null)
            ApplyPixelButtonStyle(_performanceButton, _performanceWorld);
        if (_renderScaleButton == null) return;
        _renderScaleButton.Text = _balancedWorld ? "BALANCED 82%" : "NATIVE 100%";
        ApplyPixelButtonStyle(_renderScaleButton, !_performanceWorld && _balancedWorld);
    }

    public void SetScanlinesEnabled(bool enabled)
    {
        _scanlinesEnabled = enabled;
        if (_scanlineOverlay != null)
            _scanlineOverlay.Visible = enabled && _currentScreen == ShellScreen.Gameplay;
        if (_scanlineButton != null)
        {
            _scanlineButton.Text = enabled ? "ON" : "OFF";
            ApplyPixelButtonStyle(_scanlineButton, enabled);
        }
    }

    /// <summary>
    /// Accessibility option: stops camera shake and the prompts that pulse at roughly
    /// 2-3 Hz. Nothing else about the run changes.
    /// </summary>
    public void SetReducedMotion(bool enabled)
    {
        _reducedMotion = enabled;
        AccessibilitySettings.ReducedMotion = enabled;
        DistantSkyline.SetPalmMotion(enabled);
        TrackBuilder.Instance?.SetForeshoreMotion(enabled);
        if (_reducedMotionButton != null)
        {
            _reducedMotionButton.Text = enabled ? "REDUCED" : "FULL";
            ApplyPixelButtonStyle(_reducedMotionButton, enabled);
        }
    }

    public void SetCrtEnabled(bool enabled)
    {
        _crtEnabled = enabled;
        if (_crtOverlay != null)
            _crtOverlay.Visible = enabled && _currentScreen == ShellScreen.Gameplay;
        if (_crtButton != null)
        {
            _crtButton.Text = enabled ? "ON" : "OFF";
            ApplyPixelButtonStyle(_crtButton, enabled);
        }
        UpdateCrtTransform();
    }

    private void LoadFonts()
    {
        _fontBody = LoadDynamicFont("res://assets/fonts/VT323-Regular.ttf");
        _fontPixel = LoadDynamicFont("res://assets/fonts/PressStart2P-Regular.ttf");
        _fontOrbitron = LoadDynamicFont("res://assets/fonts/Orbitron-wght.ttf");
        _arcade = LoadDynamicFont("res://assets/fonts/barlowcondensed/BarlowCondensed-ExtraBoldItalic.ttf") ?? _fontOrbitron;
        _condensed = LoadDynamicFont("res://assets/fonts/barlowcondensed/BarlowCondensed-SemiBoldItalic.ttf") ?? _fontBody;
        _fontScript = LoadDynamicFont("res://assets/fonts/MrDafoe-Regular.ttf");
    }

    private FontFile LoadDynamicFont(string path)
    {
        // The PCK stores imported font resources, not the source TTF bytes.
        return ResourceLoader.Load<FontFile>(path);
    }

    private void ResolveSceneReferences()
    {
        _kart = GetNodeOrNull<Kart>(KartPath);
        if (_kart != null)
        {
            _kartInitialTransform = _kart.GlobalTransform;
            _hasKartInitialTransform = true;
        }

        _postProcessMesh = GetNodeOrNull<MeshInstance3D>(PostProcessMeshPath);
        _postProcessMaterial = _postProcessMesh?.MaterialOverride as ShaderMaterial;

        // Debug builds pick up shader edits without a restart, so the look can be tuned live.
        if (OS.IsDebugBuild() && _postProcessMaterial != null)
        {
            var hotReload = new ShaderHotReload { Name = "ShaderHotReload" };
            AddChild(hotReload);
            hotReload.Watch(_postProcessMaterial, "res://assets/shader/retropostprocessing.gdshader");
        }
        ApplyPictureSettings();
    }

    /// <summary>Pushes the player-facing grading sliders into the post-process material.</summary>
    private void ApplyPictureSettings()
    {
        _postProcessMaterial?.SetShaderParameter("haze_strength", _hazeStrength);
        _postProcessMaterial?.SetShaderParameter("vignette_strength", _vignetteStrength);
        _postProcessMaterial?.SetShaderParameter("shadow_lift", _shadowLift);
    }

    private void BuildShell()
    {
        _shellRoot = FullRectControl("ShellRoot");
        AddChild(_shellRoot);

        _crtWarp = FullRectControl("CrtScreenWarp");
        _shellRoot.AddChild(_crtWarp);

        _mainMenuScreen = BuildMainMenuScreen();
        _multiplayerScreen = BuildMultiplayerScreen();
        _gameplayScreen = BuildGameplayScreen();
        BuildNowPlaying();
        _pauseScreen = BuildPauseScreen();
        _settingsScreen = BuildSettingsScreen();
        _creditsScreen = BuildCreditsScreen();
        _resultsScreen = BuildResultsScreen();
        _crownGarageScreen = BuildCrownGarageScreen();
        _permitsScreen = BuildPermitsScreen();
        _chopShopScreen = BuildChopShopScreen();
        _contractsScreen = BuildContractsScreen();
        _fleetScreen = BuildFleetScreen();

        _crtWarp.AddChild(_mainMenuScreen);
        _crtWarp.AddChild(_multiplayerScreen);
        _crtWarp.AddChild(_gameplayScreen);
        _crtWarp.AddChild(_pauseScreen);
        _crtWarp.AddChild(_settingsScreen);
        _crtWarp.AddChild(_creditsScreen);
        _crtWarp.AddChild(_resultsScreen);
        _crtWarp.AddChild(_crownGarageScreen);
        _crtWarp.AddChild(_permitsScreen);
        _crtWarp.AddChild(_chopShopScreen);
        _crtWarp.AddChild(_contractsScreen);
        _crtWarp.AddChild(_fleetScreen);
        BuildPhotoViewer();

        ConfigureScreenFocus(_mainMenuScreen);
        ConfigureScreenFocus(_multiplayerScreen);
        ConfigureScreenFocus(_pauseScreen);
        ConfigureScreenFocus(_settingsScreen);
        ConfigureScreenFocus(_creditsScreen);
        ConfigureScreenFocus(_resultsScreen);
        ConfigureScreenFocus(_crownGarageScreen);
        ConfigureScreenFocus(_permitsScreen);
        ConfigureScreenFocus(_chopShopScreen);
        ConfigureScreenFocus(_contractsScreen);
        ConfigureScreenFocus(_fleetScreen);

        _audioButton = MakePixelButton("AUDIO ON", true, 112.0f, 34.0f);
        _audioButton.Name = "AudioToggleButton";
        AnchorTopRight(_audioButton, 16.0f, 16.0f, 158.0f, 36.0f);
        _audioButton.Pressed += ToggleAudio;
        _shellRoot.AddChild(_audioButton);

        _scanlineOverlay = new RetroScanlineOverlay { Name = "ScanlinesLayer" };
        ConfigureFullRect(_scanlineOverlay);
        _shellRoot.AddChild(_scanlineOverlay);

        _crtOverlay = new RetroVignetteOverlay { Name = "CrtVignetteOverlay" };
        ConfigureFullRect(_crtOverlay);
        _shellRoot.AddChild(_crtOverlay);
    }

    private void CycleVehicle(int direction)
    {
        if (_kart == null)
            return;

        RunRecordManager.RunRecordData records = RunRecordManager.Load();
        int count = _kart.VehicleOptionCount;

        // Step past locked cars instead of selecting them, so the arrows always land on
        // something the player can actually drive.
        for (int step = 1; step <= count; step++)
        {
            int candidate = Mathf.PosMod(_kart.VehicleOption + direction * step, count);
            if (!VehicleUnlocks.IsUnlocked(candidate, records))
                continue;

            _kart.SetVehicleOption(candidate);
            _selectedVehicleOption = candidate;
            RefreshGarageLabel(records);
            SaveSettings();
            AudioManager.Instance?.PlayUiHover();
            return;
        }

        // Everything that way is locked: say what the garage is waiting for.
        RefreshGarageLabel(records);
        int next = VehicleUnlocks.NextLocked(records);
        if (next >= 0 && _vehicleSubtitleLabel != null)
            _vehicleSubtitleLabel.Text = $"NEXT: {VehicleUnlocks.Get(next).Description}";
    }

    private void RefreshGarageLabel(RunRecordManager.RunRecordData records)
    {
        if (_kart == null)
            return;

        int opt = Mathf.Clamp(_kart.VehicleOption, 0, CabPerkRules.VehicleCount - 1);
        if (_garageButton != null)
        {
            int next = CabUpgradeRules.NextCost(records, opt);
            bool ready = next > 0 && records.Scrap >= next;
            _garageButton.Text = ready ? "CAB GARAGE +" : "CAB GARAGE";
            _garageButton.AddThemeColorOverride("font_color", Hex(ready ? "ffcd41" : "fff8ed"));
            _garageButton.TooltipText = ready ? $"Fit a part for {next} Scrap" : "Style your cab and fit solo upgrades";
        }
        int masteryXp = records.CabMasteryXp[opt];
        int masteryLv = CabPerkRules.ComputeMasteryLevel(masteryXp);
        _cachedCabMasteryLevel = masteryLv;
        CabPerkRules.CabPerkDef perk = CabPerkRules.GetPerk(opt);

        if (_vehicleLabel != null)
            _vehicleLabel.Text = masteryLv >= 3 ? $"★ {_kart.VehicleName}" : _kart.VehicleName;

        if (_vehicleSubtitleLabel != null)
            _vehicleSubtitleLabel.Text = $"{_kart.GetVehicleSubtitle()}  •  {perk.PerkName}";

        if (_vehicleMasteryLabel != null)
        {
            _vehicleMasteryLabel.Text = masteryLv >= CabPerkRules.MaxMasteryLevel
                ? $"MASTERY LV {masteryLv} MAX ({masteryXp} XP)  •  {perk.Summary}"
                : $"MASTERY LV {masteryLv} ({masteryXp}/{CabPerkRules.NextMasteryThreshold(masteryLv)} XP)  •  {perk.Summary}";
        }

        if (_crownCustomization != null)
            _crownCustomization.Visible = _kart.VehicleOption == 5;
        _kart.ApplyLocalStyle(records);
        _menuCab?.ShowCar(_kart);
        RefreshCrownCustomizationLabels();
    }

    /// <summary>Opens the dedicated Crown Victoria customization view (also used by capture tooling).</summary>
    public void OpenCrownGarage()
    {
        if (_kart == null || _kart.VehicleOption != 5)
            return;
        ShowScreen(ShellScreen.CrownGarage);
    }

    private Control BuildCrownGarageScreen()
    {
        Control screen = FullRectControl("CrownGarageScreen");
        screen.MouseFilter = Control.MouseFilterEnum.Stop;
        screen.AddChild(FullRectColor("GarageBackdrop", Hex("090714")));
        ColorRect topBand = new() { Name = "GarageHeaderBand", Color = Hex("120923"), MouseFilter = Control.MouseFilterEnum.Ignore };
        topBand.AnchorRight = 1; topBand.AnchorBottom = 0.16f;
        screen.AddChild(topBand);

        VBoxContainer heading = new() { Name = "GarageHeading", Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        heading.AnchorLeft = 0.04f; heading.AnchorRight = 0.72f; heading.AnchorTop = 0.008f; heading.AnchorBottom = 0.15f;
        heading.AddThemeConstantOverride("separation", 0);
        heading.AddChild(MakeLabel("NIGHT SHIFT MOTOR POOL", _fontPixel, 13, Hex("ff2d7a"), HorizontalAlignment.Left));
        heading.AddChild(MakeLabel("CROWN VICTORIA", _fontOrbitron, 40, Hex("35e7f2"), HorizontalAlignment.Left));
        screen.AddChild(heading);

        HBoxContainer body = new() { Name = "GarageBody", AnchorLeft = 0.035f, AnchorRight = 0.965f, AnchorTop = 0.19f, AnchorBottom = 0.89f, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 18);
        PanelContainer previewFrame = new() { Name = "CrownPreviewFrame", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Stop };
        previewFrame.SizeFlagsStretchRatio = 2.35f;
        previewFrame.AddThemeStyleboxOverride("panel", MakePanelStyle());
        _crownShowroom = new CrownShowroom { Name = "CrownShowroom", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        previewFrame.AddChild(_crownShowroom);
        body.AddChild(previewFrame);

        PanelContainer rail = new() { Name = "CrownControlRail", CustomMinimumSize = new Vector2(370, 0), SizeFlagsHorizontal = Control.SizeFlags.Fill, SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Stop };
        rail.AddThemeStyleboxOverride("panel", MakePanelStyle());
        VBoxContainer controls = new() { Name = "CrownGarageControls", Alignment = BoxContainer.AlignmentMode.Center, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        controls.AddThemeConstantOverride("separation", 16);
        rail.AddChild(controls);
        controls.AddChild(MakeLabel("BODY COLOUR", _fontPixel, 14, Hex("f5c451"), HorizontalAlignment.Left));
        _crownGaragePaintLabel = MakeLabel("TAXI YELLOW", _fontOrbitron, 22, Hex("f2efff"), HorizontalAlignment.Left);
        _crownGaragePaintLabel.Name = "CrownPaintName";
        controls.AddChild(_crownGaragePaintLabel);

        _crownSwatchButtons = new Button[Kart.CrownPaintNames.Length];
        _crownSwatchIndicators = new ColorRect[_crownSwatchButtons.Length];
        for (int i = 0; i < _crownSwatchButtons.Length; i++)
        {
            int paint = i;
            HBoxContainer swatchRow = new() { Name = $"CrownSwatchRow{i}", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            swatchRow.AddThemeConstantOverride("separation", 6);
            ColorRect activeMark = new() { Name = $"CrownSwatchActive{i}", CustomMinimumSize = new Vector2(5, 50), Color = Colors.Transparent, MouseFilter = Control.MouseFilterEnum.Ignore };
            _crownSwatchIndicators[i] = activeMark;
            swatchRow.AddChild(activeMark);
            Button swatch = MakePixelButton(Kart.CrownPaintNames[i], false, 0, 50);
            swatch.Name = $"CrownPaintSwatch{i}";
            swatch.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            swatch.Pressed += () => SelectCrownPaint(paint);
            _crownSwatchButtons[i] = swatch;
            swatchRow.AddChild(swatch);
            controls.AddChild(swatchRow);
        }
        HSeparator separator = new() { CustomMinimumSize = new Vector2(0, 3) };
        controls.AddChild(separator);
        controls.AddChild(MakeLabel("ROOF DISPLAY", _fontPixel, 14, Hex("f5c451"), HorizontalAlignment.Left));
        _crownRoofSignButton = MakePixelButton("ROOF SIGN  /  ON", true, 0, 48);
        _crownRoofSignButton.Name = "CrownRoofSignToggle";
        _crownRoofSignButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _crownRoofSignButton.Pressed += ToggleCrownRoofSign;
        controls.AddChild(_crownRoofSignButton);
        controls.AddChild(MakeLabel("INSPECT", _fontPixel, 14, Hex("f5c451"), HorizontalAlignment.Left));
        HBoxContainer views = new() { Name = "CrownViewChoices", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        views.AddThemeConstantOverride("separation", 6);
        string[] viewLabels = { "FRONT", "SIDE", "REAR" };
        _crownViewButtons = new Button[3];
        for (int i = 0; i < 3; i++)
        {
            int view = i;
            Button viewButton = MakePixelButton(viewLabels[i], i == 0, 94, 42);
            viewButton.Name = $"CrownView{i}";
            viewButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            viewButton.Pressed += () => SelectCrownView(view);
            viewButton.FocusEntered += RefreshCrownViewStyles;
            viewButton.FocusExited += RefreshCrownViewStyles;
            _crownViewButtons[i] = viewButton;
            views.AddChild(viewButton);
        }
        controls.AddChild(views);
        _crownGarageStatusLabel = MakeLabel("CHANGES SAVE AUTOMATICALLY", _fontBody, 22, Hex("8c89a0"), HorizontalAlignment.Center);
        _crownGarageStatusLabel.Name = "CrownGarageSaveStatus";
        controls.AddChild(_crownGarageStatusLabel);
        Control spacer = new() { CustomMinimumSize = new Vector2(0, 8) };
        controls.AddChild(spacer);
        Button back = MakePixelButton("‹  BACK TO GARAGE", false, 0, 52);
        back.Name = "BackToGarageButton";
        back.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        back.Pressed += () => ShowScreen(ShellScreen.Main);
        controls.AddChild(back);
        body.AddChild(rail);
        screen.AddChild(body);

        Label hint = MakeLabel("ARROWS / D-PAD  MOVE     ENTER / A  SELECT     ESC  BACK", _fontPixel, 11, Hex("8c89a0"), HorizontalAlignment.Center);
        hint.Name = "GarageNavigationHint";
        hint.AnchorLeft = 0.03f; hint.AnchorRight = 0.97f; hint.AnchorTop = 0.92f; hint.AnchorBottom = 0.98f;
        screen.AddChild(hint);
        return screen;
    }

    private void RefreshCrownGarage()
    {
        if (_crownShowroom == null || _kart == null) return;
        _crownShowroom.SetAppearance(_crownPaintIndex, _crownRoofSignVisible);
        if (_crownGaragePaintLabel != null && Kart.CrownPaintNames?.Length > 0)
            _crownGaragePaintLabel.Text = Kart.CrownPaintNames[Mathf.PosMod(_crownPaintIndex, Kart.CrownPaintNames.Length)];
        RefreshCrownViewStyles();
        if (_crownRoofSignButton != null)
        {
            _crownRoofSignButton.Text = $"ROOF SIGN  /  {(_crownRoofSignVisible ? "ON" : "OFF")}";
            ApplyPixelButtonStyle(_crownRoofSignButton, _crownRoofSignVisible);
        }
        for (int i = 0; i < _crownSwatchButtons.Length; i++)
        {
            bool selected = i == _crownPaintIndex;
            Button button = _crownSwatchButtons[i];
            Color[] paints = { Hex("f2b705"), Hex("19263d"), Hex("e9e5d6") };
            Color[] ink = { Hex("090717"), Hex("f2efff"), Hex("090717") };
            Color paint = paints[i];
            button.Text = Kart.CrownPaintNames[i];
            StyleBoxFlat normal = MakeButtonStyle(paint, selected ? Hex("35e7f2") : Hex("8c89a0"), Hex("080612"));
            normal.SetBorderWidthAll(selected ? 4 : 2);
            button.AddThemeStyleboxOverride("normal", normal);
            button.AddThemeStyleboxOverride("hover", MakeButtonStyle(paint.Lightened(0.16f), Hex("fff0a8"), Hex("080612")));
            button.AddThemeStyleboxOverride("pressed", MakeButtonStyle(paint.Darkened(0.12f), Hex("ff7eb6"), Hex("080612")));
            StyleBoxFlat focus = MakeButtonStyle(paint.Lightened(0.16f), Hex("ffdc65"), Hex("080612"));
            focus.SetBorderWidthAll(3);
            button.AddThemeStyleboxOverride("focus", focus);
            _crownSwatchIndicators[i].Color = selected ? Hex("35e7f2") : Colors.Transparent;
            button.AddThemeColorOverride("font_color", ink[i]);
            button.AddThemeColorOverride("font_hover_color", ink[i]);
            button.AddThemeColorOverride("font_pressed_color", ink[i]);
            button.AddThemeColorOverride("font_focus_color", ink[i]);
        }
    }

    private void SelectCrownPaint(int paint)
    {
        if (_kart == null) return;
        _crownPaintIndex = Mathf.PosMod(paint, Kart.CrownPaintNames.Length);
        _kart.SetCrownPaint(_crownPaintIndex);
        RefreshCrownCustomizationLabels();
        SetGarageSaveFeedback(SaveSettings());
        AudioManager.Instance?.PlayUiHover();
    }

    private void SelectCrownView(int view)
    {
        _crownSelectedView = Mathf.Clamp(view, 0, 2);
        _crownShowroom?.SetView(view);
        RefreshCrownViewStyles();
    }

    private void RefreshCrownViewStyles()
    {
        for (int i = 0; i < _crownViewButtons.Length; i++)
        {
            Button button = _crownViewButtons[i];
            bool selected = i == _crownSelectedView;
            bool focused = button.HasFocus();
            Color bg = selected ? Hex("0a4454") : Hex("21152f");
            Color border = focused ? Hex("ffdc65") : selected ? Hex("35e7f2") : Hex("6e5d89");
            StyleBoxFlat style = MakeButtonStyle(bg, border, Hex("080612"));
            style.SetBorderWidthAll(focused ? 3 : selected ? 4 : 2);
            button.AddThemeStyleboxOverride("normal", style);
            button.AddThemeStyleboxOverride("focus", style);
            button.AddThemeStyleboxOverride("hover", MakeButtonStyle(selected ? Hex("116275") : Hex("342044"), focused ? Hex("ffdc65") : Hex("fff0a8"), Hex("080612")));
            Color text = selected ? Hex("dffcff") : Hex("f2efff");
            button.AddThemeColorOverride("font_color", text);
            button.AddThemeColorOverride("font_focus_color", text);
        }
    }

    private void SetGarageSaveFeedback(bool saved)
    {
        if (_crownGarageStatusLabel == null) return;
        _crownGarageStatusLabel.Text = saved ? "SAVED" : "SAVE FAILED";
        _crownGarageStatusLabel.AddThemeColorOverride("font_color", saved ? Hex("35e7f2") : Hex("ff2d7a"));
    }

    private void ToggleCrownRoofSign()
    {
        if (_kart == null)
            return;

        _crownRoofSignVisible = !_crownRoofSignVisible;
        _kart.SetCrownRoofSign(_crownRoofSignVisible);
        RefreshCrownCustomizationLabels();
        SetGarageSaveFeedback(SaveSettings());
        AudioManager.Instance?.PlayUiHover();
    }

    private void RefreshCrownCustomizationLabels()
    {
        if (Kart.CrownPaintNames?.Length > 0)
            _crownPaintIndex = Mathf.PosMod(_crownPaintIndex, Kart.CrownPaintNames.Length);
        RefreshCrownGarage();
    }

    /// <summary>
    /// Tells the player about cars that became available since the last check. The first
    /// check only records the baseline, so a returning player is not read old news.
    /// </summary>
    private void AnnounceNewUnlocks()
    {
        RunRecordManager.RunRecordData records = RunRecordManager.Load();
        int mask = 0;
        for (int option = 0; option < VehicleUnlocks.Count; option++)
        {
            if (VehicleUnlocks.IsUnlocked(option, records))
                mask |= 1 << option;
        }

        if (_announcedUnlockMask < 0)
        {
            _announcedUnlockMask = mask;
            return;
        }

        for (int option = 1; option < VehicleUnlocks.Count; option++)
        {
            int bit = 1 << option;
            if ((mask & bit) != 0 && (_announcedUnlockMask & bit) == 0)
                TriggerFloatingCash($"NEW CAR: {Kart.GetVehicleName(option)}", Hex("fcd34d"));
        }

        _announcedUnlockMask = mask;
    }

    private Control BuildMultiplayerScreen()
    {
        Control screen = FullRectControl("MultiplayerScreen");
        screen.MouseFilter = Control.MouseFilterEnum.Stop;
        screen.AddChild(FullRectColor("MultiplayerBackdrop", new Color(0.035f, 0.012f, 0.067f, 0.94f)));

        RetroGridBackground grid = new() { Name = "MultiplayerNeonGrid", Modulate = new Color(1, 1, 1, 0.18f) };
        ConfigureFullRect(grid);
        screen.AddChild(grid);

        PanelContainer panel = AddScrollablePanel(screen, "MultiplayerPanel", 590.0f, 650.0f);

        VBoxContainer stack = new()
        {
            Name = "MultiplayerStack",
            Alignment = BoxContainer.AlignmentMode.Center
        };
        stack.AddThemeConstantOverride("separation", 14);
        panel.AddChild(stack);

        stack.AddChild(MakeLabel("PAIN TAXI MULTIPLAYER", _fontBody, 42, Hex("00f0ff"), HorizontalAlignment.Center));
        stack.AddChild(MakeLabel("HOST OR JOIN A UDP 7000 ENET MATCH", _fontBody, 20, Hex("ff007f"), HorizontalAlignment.Center));

        // Both fields are pre-filled, so their placeholders never show; without captions the
        // name and the host address are indistinguishable.
        stack.AddChild(MakeLabel("DRIVER NAME", _fontBody, 20, Hex("8c89a0"), HorizontalAlignment.Left));
        _playerNameField = MakeLineEdit("Driver name", "PLAYER");
        stack.AddChild(WrapDarkBox("PlayerNameBox", _playerNameField));

        stack.AddChild(MakeLabel("HOST ADDRESS", _fontBody, 20, Hex("8c89a0"), HorizontalAlignment.Left));
        _joinAddressField = MakeLineEdit("Server address", "127.0.0.1");
        stack.AddChild(WrapDarkBox("JoinAddressBox", _joinAddressField));

        HBoxContainer row = new()
        {
            Name = "MultiplayerButtonRow",
            Alignment = BoxContainer.AlignmentMode.Center
        };
        row.AddThemeConstantOverride("separation", 12);

        _hostButton = MakePixelButton("HOST RUSH", true, 250.0f, 52.0f);
        _hostButton.Name = "HostRushButton";
        _hostButton.Pressed += HostRush;
        row.AddChild(_hostButton);

        _joinButton = MakePixelButton("JOIN GAME", true, 250.0f, 52.0f);
        _joinButton.Name = "JoinRushButton";
        _joinButton.Pressed += JoinRush;
        row.AddChild(_joinButton);
        stack.AddChild(row);
        _hostRaidButton = MakePixelButton("HOST RAID  /  RUSH HOUR HEIST", true, 520, 52);
        _hostRaidButton.Name = "HostRaidButton";
        _hostRaidButton.Pressed += HostRaid;
        stack.AddChild(_hostRaidButton);
        stack.AddChild(MakeLabel("2–4 DRIVERS   •   3 WAVES   •   SHARED QUOTA", _fontBody, 20, FareCyan, HorizontalAlignment.Center));

        Button back = MakePixelButton("BACK", false, 520.0f, 48.0f);
        back.Name = "BackToMainButton";
        back.Pressed += () => ShowScreen(ShellScreen.Main);
        stack.AddChild(back);

        _connectionStatusLabel = MakeLabel("OFFLINE", _fontBody, 23, Hex("fcd34d"), HorizontalAlignment.Center);
        stack.AddChild(WrapDarkBox("ConnectionStatusBox", _connectionStatusLabel));

        return screen;
    }

    private Control BuildPauseScreen()
    {
        Control screen = FullRectControl("PauseScreen");
        screen.MouseFilter = Control.MouseFilterEnum.Stop;

        screen.AddChild(FullRectColor("PauseBackdrop", new Color(0.035f, 0.012f, 0.067f, 0.72f)));

        PanelContainer panel = AddScrollablePanel(screen, "PausePanel", 544.0f, 510.0f);

        VBoxContainer stack = new()
        {
            Name = "PauseStack",
            Alignment = BoxContainer.AlignmentMode.Center
        };
        stack.AddThemeConstantOverride("separation", 12);
        panel.AddChild(new NeonStamp { Name = "PauseBackdrop" });
        panel.AddChild(stack);

        Label title = MakeLabel("PAUSED", _fontOrbitron, 52, Hex("ff65b5"), HorizontalAlignment.Center);
        title.AddThemeFontOverride("font", _arcade);
        title.AddThemeColorOverride("font_shadow_color", Colors.Black);
        title.AddThemeConstantOverride("shadow_offset_x", 2);
        title.AddThemeConstantOverride("shadow_offset_y", 2);
        stack.AddChild(title);

        ColorRect divider = new() { Name = "PauseDivider", Color = Hex("ff2d7a"), CustomMinimumSize = new Vector2(0, 2) };
        stack.AddChild(divider);

        HBoxContainer stats = new()
        {
            Name = "PauseStats",
            CustomMinimumSize = new Vector2(0, 68),
            Alignment = BoxContainer.AlignmentMode.Center
        };
        stats.AddThemeConstantOverride("separation", 18);
        stack.AddChild(WrapDarkBox("PauseStatsBox", stats));

        _pauseDistanceLabel = AddStat(stats, "DIST", "0m", Hex("35e7f2"));
        _pauseSpeedLabel = AddStat(stats, "SPEED", "000 KM/H", Hex("f5c451"));
        _pauseRivalsLabel = AddStat(stats, "RIVALS", "00", Hex("ff2d7a"));

        Control pauseSpacer = new() { CustomMinimumSize = new Vector2(0, 2) };
        stack.AddChild(pauseSpacer);

        Button resume = MakePixelButton("RESUME", true, 412.0f, 52.0f);
        resume.Name = "ResumeButton";
        resume.Pressed += ResumeRun;
        stack.AddChild(resume);

        Button settings = MakePixelButton("SETTINGS", false, 412.0f, 44.0f);
        settings.Name = "PauseSettingsButton";
        settings.Pressed += () => OpenSettings("pause");
        stack.AddChild(settings);

        Button restart = MakePixelButton("RESTART", false, 412.0f, 44.0f);
        restart.Name = "RestartButton";
        restart.Pressed += RestartRun;
        stack.AddChild(restart);
        _finishRoad = MakePixelButton("FINISH DRIVE  /  BANK", false, 412, 44);
        _finishRoad.Name = "FinishDriveButton";
        _finishRoad.Pressed += () => { _retiring = true; EndlessRoadMode.Instance?.FinishDrive(); };
        stack.AddChild(_finishRoad);
        stack.VisibilityChanged += () =>
        {
            _finishRoad.Visible = OnHighway && EndlessRoadMode.Instance.State is EndlessRoadMode.RunState.Running or EndlessRoadMode.RunState.ImpactRecovery;
            restart.Text = OnHighway ? "RESTART  /  DISCARD" : "RESTART";
            restart.Visible = TaxiMode.Instance?.IsRaid != true;
        };

        Button quit = MakePixelButton("QUIT TO MAIN", false, 412.0f, 44.0f);
        quit.Name = "QuitToMainButton";
        quit.AddThemeColorOverride("font_color", new Color(1.0f, 0.62f, 0.62f));
        quit.Pressed += ExitToMainMenu;
        stack.AddChild(quit);
        foreach (var action in new[] { resume, settings, restart, quit })
            StyleAction(action, false, 29);
        DecorateAction(resume, "play", 24, false);
        DecorateAction(settings, "gear", 24, false);
        DecorateAction(restart, "retry", 24, false);
        DecorateAction(quit, "quit", 24, false);

        Label hint = MakeLabel("ESC RESUME", _fontBody, 20, Hex("8c89a0"), HorizontalAlignment.Center);
        stack.AddChild(hint);

        return screen;
    }

    private Control BuildResultsScreen()
    {
        Control screen = FullRectControl("ResultsScreen");
        screen.MouseFilter = Control.MouseFilterEnum.Stop;
        screen.AddChild(FullRectColor("ResultsBackdrop", new Color(0.01f, 0.025f, 0.11f, 0.68f)));

        RetroGridBackground grid = new() { Name = "ResultsNeonGrid", Modulate = new Color(1, 1, 1, 0.3f) };
        ConfigureFullRect(grid);
        screen.AddChild(grid);

        PanelContainer panel = AddScrollablePanel(screen, "ResultsPanel", 760.0f, 400.0f);

        VBoxContainer stack = new()
        {
            Name = "ResultsStack",
            Alignment = BoxContainer.AlignmentMode.Center
        };
        stack.AddThemeConstantOverride("separation", 10);
        panel.AddChild(stack);

        _resultTitleLabel = MakeLabel("FARE RECEIPT", _fontOrbitron, 36, Hex("f5c451"), HorizontalAlignment.Center);
        _resultTitleLabel.Name = "ResultTitleLabel";
        stack.AddChild(_resultTitleLabel);

        Label resultsDivider = _receiptHeading = MakeLabel("- - - - -   SHIFT RECEIPT   - - - - -", _fontBody, 20, Hex("ff2d7a"), HorizontalAlignment.Center);
        resultsDivider.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        resultsDivider.Name = "ResultsDivider";
        stack.AddChild(resultsDivider);

        HBoxContainer columns = new()
        {
            Name = "ResultsColumns",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        columns.AddThemeConstantOverride("separation", 14);
        stack.AddChild(columns);

        VBoxContainer summaryColumn = new()
        {
            Name = "ResultsSummaryColumn",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.Center
        };
        summaryColumn.AddThemeConstantOverride("separation", 8);
        columns.AddChild(summaryColumn);

        _resultGradeLabel = MakeLabel("GRADE: S", _fontOrbitron, 46, Hex("f5c451"), HorizontalAlignment.Center);
        _resultGradeLabel.Name = "ResultGradeLabel";
        summaryColumn.AddChild(_resultGradeLabel);

        _resultSummaryLabel = MakeLabel("THANK YOU FOR RIDING PAIN TAXI", _fontBody, 24, Hex("f2efff"), HorizontalAlignment.Center);
        _resultSummaryLabel.Name = "ResultSummaryLabel";
        summaryColumn.AddChild(_resultSummaryLabel);

        _resultStandingsLabel = MakeLabel("FARE: $0  •  RANK: 1/3", _fontBody, 24, Hex("35e7f2"), HorizontalAlignment.Center);
        _resultStandingsLabel.Name = "ResultStandingsLabel";
        summaryColumn.AddChild(WrapDarkBox("ResultStandingsBox", _resultStandingsLabel));

        _resultRecordLabel = MakeLabel("BESTS: SHIFT 1  •  CASH $0", _fontBody, 18, Hex("f5c451"), HorizontalAlignment.Center);
        _resultRecordLabel.Name = "ResultRecordLabel";
        summaryColumn.AddChild(_resultRecordLabel);
        _receipt = MakeLabel("", _fontBody, 22, FareYellow, HorizontalAlignment.Center);
        _receipt.Name = "FinalReceipt";
        _goal = MakeLabel("", _fontBody, 19, FareCyan, HorizontalAlignment.Center);
        _goal.Name = "CareerTip";
        foreach (var line in new[] { _receipt, _goal, _resultRecordLabel, _resultStandingsLabel })
            line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        summaryColumn.AddChild(_receipt);
        summaryColumn.AddChild(_goal);
        BuildRidePhoto(summaryColumn);

        VBoxContainer pitColumn = new()
        {
            Name = "ResultsPitColumn",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.Center
        };
        pitColumn.AddThemeConstantOverride("separation", 8);
        _pitStopSection = pitColumn;
        columns.AddChild(pitColumn);

        _resultHint = MakeLabel("", _fontBody, 22, Hex("ff7599"), HorizontalAlignment.Center);
        pitColumn.AddChild(_resultHint);

        GridContainer pitGrid = new()
        {
            Name = "PitStopGrid",
            Columns = 2,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        pitGrid.AddThemeConstantOverride("h_separation", 8);
        pitGrid.AddThemeConstantOverride("v_separation", 8);
        pitColumn.AddChild(pitGrid);

        _pitRepairButton = MakePixelButton("REPAIR TAXI - $100", false, 200.0f, 48.0f);
        _pitRepairButton.Name = "PitRepairButton";
        _pitRepairButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _pitRepairButton.Pressed += BuyPitRepair;
        pitGrid.AddChild(_pitRepairButton);

        for (int i = 0; i < _pitSkillButtons.Length; i++)
        {
            int slot = i;
            Button card = MakePixelButton("SKILL CARD", false, 200.0f, 48.0f);
            card.Name = i == 0 ? "PitArmorButton" : $"PitSkillCard{i}";
            card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            card.Pressed += () => BuyPitSkillSlot(slot);
            _pitSkillButtons[i] = card;
            pitGrid.AddChild(card);
        }

        _pitRerollButton = MakePixelButton($"REROLL SKILLS - ${SkillCatalog.RerollCost}", false, 200.0f, 42.0f);
        _pitRerollButton.Name = "PitRerollButton";
        _pitRerollButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _pitRerollButton.Pressed += RerollPitSkills;
        pitColumn.AddChild(_pitRerollButton);
        AddPitActions(pitColumn, pitGrid);

        HBoxContainer actionRow = new()
        {
            Name = "ResultsActionRow",
            Alignment = BoxContainer.AlignmentMode.Center
        };
        actionRow.AddThemeConstantOverride("separation", 12);
        stack.AddChild(actionRow);

        _resultPrimaryButton = MakePixelButton("RUN IT AGAIN", true, 300.0f, 50.0f);
        _resultPrimaryButton.Name = "ResultRestartButton";
        _resultPrimaryButton.Pressed += AdvanceOrRestartRun;
        actionRow.AddChild(_resultPrimaryButton);

        Button main = MakePixelButton("BACK TO MAIN", false, 220.0f, 50.0f);
        main.Name = "ResultMainButton";
        main.Pressed += ExitToMainMenu;
        actionRow.AddChild(main);

        return screen;
    }

    private Control BuildSettingsScreen()
    {
        Control screen = FullRectControl("SettingsScreen");
        screen.MouseFilter = Control.MouseFilterEnum.Stop;
        screen.AddChild(FullRectColor("SettingsBackdrop", new Color(0.035f, 0.012f, 0.067f, 0.96f)));

        RetroGridBackground grid = new() { Name = "SettingsNeonGrid", Modulate = new Color(1, 1, 1, 0.20f) };
        ConfigureFullRect(grid);
        screen.AddChild(grid);

        PanelContainer panel = AddScrollablePanel(screen, "SettingsPanel", 560.0f, 470.0f);

        VBoxContainer stack = new()
        {
            Name = "SettingsStack",
            Alignment = BoxContainer.AlignmentMode.Center
        };
        stack.AddThemeConstantOverride("separation", 13);
        panel.AddChild(stack);

        Label title = MakeLabel("SETTINGS", _fontOrbitron, 36, Hex("00f0ff"), HorizontalAlignment.Center);
        stack.AddChild(title);

        var columns = new HBoxContainer();
        columns.AddThemeConstantOverride("separation", 18);
        stack.AddChild(columns);
        var display = new VBoxContainer();
        display.AddThemeConstantOverride("separation", 8);
        columns.AddChild(display);

        HBoxContainer volumeHeader = new();
        volumeHeader.AddChild(MakeLabel("MASTER", _fontBody, 27, Hex("efeff5"), HorizontalAlignment.Left));
        _volumeLabel = MakeLabel("80%", _fontBody, 27, Hex("79f5fa"), HorizontalAlignment.Right);
        _volumeLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        volumeHeader.AddChild(_volumeLabel);
        var voices = MakePixelButton("VOICE " + VoiceLabels[(int)_voiceMode], true, 204, 36);
        voices.Name = "PassengerVoiceButton";
        voices.TooltipText = "Passenger voices: varied, mellow, lively or captions only.";
        voices.Pressed += () => {
            _voiceMode = (VoiceMode)(((int)_voiceMode + 1) % VoiceLabels.Length);
            _previewPlayer?.Stop();
            voices.Text = "VOICE " + VoiceLabels[(int)_voiceMode];
            EndStory();
        };
        volumeHeader.AddThemeConstantOverride("separation", 14);
        volumeHeader.AddChild(voices);
        display.AddChild(WrapDarkBox("VolumeBox", MakeSettingStack(volumeHeader, MakeVolumeSlider())));

        HBoxContainer pictureHeader = new();
        pictureHeader.AddChild(MakeLabel("PICTURE  //  ATMOSPHERE", _fontBody, 24, Hex("efeff5"), HorizontalAlignment.Left));
        display.AddChild(WrapDarkBox("PictureBox", MakeSettingStack(pictureHeader, BuildPictureRows())));

        var looks = new GridContainer { Name = "VisualPresets", Columns = 4 };
        looks.AddThemeConstantOverride("h_separation", 8);
        for (int i = 0; i < Looks.Length; i++)
        {
            int preset = i;
            var button = MakePixelButton(Looks[i], _look == i, 129f, 48f);
            button.AddThemeFontSizeOverride("font_size", 23);
            button.Name = "Look" + Looks[i];
            button.Pressed += () => SetVisualPreset(preset);
            _lookButtons.Add(button);
            looks.AddChild(button);
        }
        display.AddChild(WrapDarkBox("LookBox", MakeSettingStack(
            MakeLabel("DISPLAY PRESETS", _fontBody, 27, Hex("efeff5"), HorizontalAlignment.Left), looks)));
        var resolution = new HBoxContainer();
        var scaleLabel = MakeLabel("3D RESOLUTION", _fontBody, 27, Hex("efeff5"), HorizontalAlignment.Left);
        scaleLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        resolution.AddChild(scaleLabel);
        _renderScaleButton = MakePixelButton("", _balancedWorld, 250f, 48f);
        _renderScaleButton.Name = "RenderScaleButton";
        _renderScaleButton.TooltipText = "Reduce 3D workload while keeping menus and HUD full resolution. Pixel sizes 2x and above use their own render grid.";
        _renderScaleButton.Pressed += () =>
        {
            if (_performanceWorld) _performanceWorld = false;
            else _balancedWorld = !_balancedWorld;
            ApplyWorldRenderScale();
        };
        resolution.AddChild(_renderScaleButton);
        _performanceButton = MakePixelButton("FAST", _performanceWorld, 96f, 48f);
        _performanceButton.Name = "PerformanceWorldButton";
        _performanceButton.TooltipText = "Limit the 3D scene to about 0.92 megapixels for smoother driving. HUD stays sharp. Pixel presets use their own grid.";
        _performanceButton.Pressed += () =>
        {
            _performanceWorld = !_performanceWorld;
            ApplyWorldRenderScale();
        };
        resolution.AddChild(_performanceButton);
        display.AddChild(WrapDarkBox("RenderScaleBox", resolution));
        HBoxContainer pixelHeader = new();
        pixelHeader.AddChild(MakeLabel("PIXEL SIZE", _fontBody, 27, Hex("efeff5"), HorizontalAlignment.Left));
        _pixelLabel = MakeLabel(PixelationLabel(_pixelationFactor), _fontBody, 27, Hex("ff2d7a"), HorizontalAlignment.Right);
        _pixelLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        pixelHeader.AddChild(_pixelLabel);

        GridContainer pixelGrid = new()
        {
            Name = "PixelationGrid",
            Columns = 5
        };
        pixelGrid.AddThemeConstantOverride("h_separation", 8);
        pixelGrid.AddThemeConstantOverride("v_separation", 8);
        AddPixelButton(pixelGrid, "OFF", 1);
        AddPixelButton(pixelGrid, "2X", 2);
        AddPixelButton(pixelGrid, "3X", 3);
        AddPixelButton(pixelGrid, "4X", 4);
        AddPixelButton(pixelGrid, "8X", 8);
        display.AddChild(WrapDarkBox("PixelationBox", MakeSettingStack(pixelHeader, pixelGrid)));

        GridContainer toggles = new()
        {
            Name = "MonitorToggles",
            Columns = 3
        };
        toggles.AddThemeConstantOverride("h_separation", 12);
        toggles.AddThemeConstantOverride("v_separation", 12);
        _crtButton = AddToggleBox(toggles, "CRT ZOOM", () => SetCrtEnabled(!_crtEnabled));
        _scanlineButton = AddToggleBox(toggles, "SCANLINE GRID", () => SetScanlinesEnabled(!_scanlinesEnabled));
        _reducedMotionButton = AddToggleBox(toggles, "MOTION", () => SetReducedMotion(!_reducedMotion));
        display.AddChild(toggles);

        HBoxContainer controlsHeader = new();
        controlsHeader.AddChild(MakeLabel("CONTROLS", _fontBody, 24, Hex("efeff5"), HorizontalAlignment.Left));
        var right = new VBoxContainer();
        right.AddThemeConstantOverride("separation", 10);
        right.AddChild(BuildTuner());
        right.AddChild(WrapDarkBox("ControlsBox", MakeSettingStack(controlsHeader, BuildControlsSection())));
        columns.AddChild(right);

        Button save = MakePixelButton("SAVE AND APPLY", true, 430.0f, 52.0f);
        save.Name = "SaveApplyButton";
        save.Pressed += SaveAndApplySettings;
        display.AddChild(save);
        // The modal has no cancel button and every toggle applies live, so say how to leave
        // instead of leaving ESC as a hidden affordance.
        display.AddChild(MakeLabel("ESC BACK  ·  CHANGES APPLY AS YOU PICK", _fontBody, 22, Hex("8c89a0"), HorizontalAlignment.Center));

        return screen;
    }

    private Control BuildCreditsScreen()
    {
        Control screen = FullRectControl("CreditsScreen");
        screen.MouseFilter = Control.MouseFilterEnum.Stop;
        screen.AddChild(FullRectColor("CreditsBackdrop", new Color(0.035f, 0.012f, 0.067f, 0.96f)));

        RetroGridBackground grid = new() { Name = "CreditsNeonGrid", Modulate = new Color(1, 1, 1, 0.20f) };
        ConfigureFullRect(grid);
        screen.AddChild(grid);

        PanelContainer panel = AddScrollablePanel(screen, "CreditsPanel", 454.0f, 430.0f);

        VBoxContainer stack = new()
        {
            Name = "CreditsStack",
            Alignment = BoxContainer.AlignmentMode.Center
        };
        stack.AddThemeConstantOverride("separation", 14);
        panel.AddChild(stack);

        Label title = MakeLabel("CAB CREW", _fontOrbitron, 36, Hex("ff007f"), HorizontalAlignment.Center);
        stack.AddChild(title);

        VBoxContainer crew = new()
        {
            Name = "CreditsList",
            Alignment = BoxContainer.AlignmentMode.Center
        };
        crew.AddThemeConstantOverride("separation", 12);
        AddCredit(crew, "MUSIC & SYNTH", "Original PAIN TAXI soundtrack");
        AddCredit(crew, "SOUND EFFECTS", "Kenney • rubberduck • OpenGameArt contributors");
        AddCredit(crew, "TIRE SKID", "audible-edge (Tom Haigh), CC BY 3.0");
        AddCredit(crew, "CROWN VICTORIA TAXI", "Crown Victoria Taxi 2.0 by MAC2001, CC BY 3.0");
        AddCredit(crew, "OPENCITIES 3D MAP", "3D Vancouver geometry derived from OpenCities • MIT");
        AddCredit(crew, "VANCOUVER DATA", "© OpenStreetMap contributors, ODbL 1.0");
        AddCredit(crew, "ADDITIONAL DATA", "City of Vancouver • LidarBC • OGL");
        // The crew list sits directly in the panel: the panel is already the scroll viewport,
        // and a nested scroller clipped the list and added a stray horizontal bar.
        stack.AddChild(WrapDarkBox("CreditsListBox", crew));

        Button back = MakePixelButton("BACK TO RUNS", false, 360.0f, 52.0f);
        back.Name = "BackToRunsButton";
        back.Pressed += CloseCredits;
        stack.AddChild(back);

        return screen;
    }

    private void ShowScreen(ShellScreen screen)
    {
        if (IsShellReady() == false)
            return;

        if (screen != ShellScreen.Settings) _previewPlayer?.Stop();
        if (_photoOverlay?.Visible == true) CloseRidePhoto();
        _currentScreen = screen;
        bool gameplayContext = screen == ShellScreen.Gameplay || screen == ShellScreen.Paused
            || (screen == ShellScreen.Settings && _previousScreen == ShellScreen.Paused);
        if (!gameplayContext)
            ResetCountdownCue();
        UpdatePixelWorld();
        SetCrtEnabled(_crtEnabled);

        if (_mainMenuScreen.Visible && screen != ShellScreen.Main)
            _menuCab.ReleasePreview();
        _mainMenuScreen.Visible = screen == ShellScreen.Main;
        _multiplayerScreen.Visible = screen == ShellScreen.Multiplayer;
        _gameplayScreen.Visible = screen == ShellScreen.Gameplay || screen == ShellScreen.Paused || (screen == ShellScreen.Settings && _previousScreen == ShellScreen.Paused);
        _pauseScreen.Visible = screen == ShellScreen.Paused || (screen == ShellScreen.Settings && _previousScreen == ShellScreen.Paused);
        _settingsScreen.Visible = screen == ShellScreen.Settings;
        _creditsScreen.Visible = screen == ShellScreen.Credits;
        _resultsScreen.Visible = screen == ShellScreen.Results;
        if (!_resultsScreen.Visible) ShowRidePhoto(false);
        _crownGarageScreen.Visible = screen == ShellScreen.CrownGarage;
        _contractsScreen.Visible = screen == ShellScreen.Contracts;
        if (_fleetScreen.Visible && screen != ShellScreen.Fleet) _fleetPreview.ReleasePreview();
        _fleetScreen.Visible = screen == ShellScreen.Fleet;
        if (_permitsScreen != null)
            _permitsScreen.Visible = screen == ShellScreen.Permits;
        if (_chopShopScreen != null)
            _chopShopScreen.Visible = screen == ShellScreen.ChopShop;
        if (_scanlineOverlay != null)
            _scanlineOverlay.Visible = _scanlinesEnabled && screen == ShellScreen.Gameplay;
        _audioButton.Visible = screen == ShellScreen.Main || screen == ShellScreen.Multiplayer || screen == ShellScreen.Settings || screen == ShellScreen.Credits || screen == ShellScreen.Permits || screen == ShellScreen.ChopShop;

        bool gameplayAudio = screen == ShellScreen.Gameplay ||
            (screen == ShellScreen.Results && !OnHighway && TaxiMode.Instance?.Phase == TaxiMode.MatchPhase.Intermission) ||
            screen == ShellScreen.Paused ||
            (screen == ShellScreen.Settings && _previousScreen == ShellScreen.Paused);
        AudioManager.Instance?.SetGameplayMix(gameplayAudio);
        if (AudioManager.Instance != null)
        {
            AudioManager.MusicContext musicContext = screen == ShellScreen.Multiplayer
                ? AudioManager.MusicContext.Lobby
                : gameplayAudio
                    ? AudioManager.MusicContext.Gameplay
                    : screen == ShellScreen.Results
                        ? TaxiMode.Instance?.Phase == TaxiMode.MatchPhase.Intermission
                            ? AudioManager.MusicContext.Results
                            : AudioManager.MusicContext.RadioDontCloseYet
                        : AudioManager.MusicContext.Menu;
            AudioManager.Instance.SetMusicContext(musicContext);
        }

        bool gameplayActive = screen == ShellScreen.Gameplay;
        if (GetTree() != null)
            GetTree().Paused = !gameplayActive;
        CombatDirector.Instance?.SetUiBlocking(!gameplayActive);

        if (screen == ShellScreen.Main)
        {
            RefreshDailyRunLabel();
            RefreshDispatchRankLabel();
            var records = RunRecordManager.Load();
            RefreshGarageLabel(records);
            RefreshContracts(records);
            FocusFirstButton(_mainMenuScreen);
        }
        else if (screen == ShellScreen.Multiplayer)
            FocusFirstButton(_multiplayerScreen);
        else if (screen == ShellScreen.Paused)
            FocusFirstButton(_pauseScreen);
        else if (screen == ShellScreen.Settings)
            FocusFirstButton(_settingsScreen);
        else if (screen == ShellScreen.Credits)
            FocusFirstButton(_creditsScreen);
        else if (screen == ShellScreen.Results)
            _resultPrimaryButton.GrabFocus();
        else if (screen == ShellScreen.CrownGarage)
        {
            RefreshCrownGarage();
            _crownSwatchButtons[_crownPaintIndex].GrabFocus();
        }
        else if (screen == ShellScreen.Permits && _permitsScreen != null)
        {
            RefreshPermitsScreen();
            FocusFirstButton(_permitsScreen);
        }
        else if (screen == ShellScreen.Fleet)
        {
            _showDamage = false;
            var data = RunRecordManager.Load();
            int price = CabUpgradeRules.NextCost(data, _kart.VehicleOption);
            bool ready = price > 0 && data.Scrap >= price;
            SwitchWorkshop(ready, data);
            (ready ? _upgradeTab : _styleTab).GrabFocus();
        }
        else if (screen == ShellScreen.Contracts)
        {
            SetContractsView(false);
            RefreshContracts(RunRecordManager.Load());
            _contractsViewToggleButton.GrabFocus();
        }
        else if (screen == ShellScreen.ChopShop && _chopShopScreen != null)
        {
            RefreshChopShopScreen();
            FocusFirstButton(_chopShopScreen);
        }
    }

    private void OnDistrictChanged(int districtIndex)
    {
        if (OnHighway)
            return;
        string name = DistrictRules.GetDistrictName(districtIndex);
        TriggerFloatingCash($"ENTERING {name.ToUpperInvariant()}", Hex("79f5fa"));
    }

    private void OnAlertBannerRequested(string text)
    {
        if (!string.IsNullOrWhiteSpace(text))
            TriggerFloatingCash(text, Hex("ff4276"));
    }

    private void OnSectorChanged(int sectorIndex)
    {
        string name = DistrictRules.GetSectorName(sectorIndex);
        TriggerFloatingCash($"SECTOR: {name.ToUpperInvariant()}", Hex("fcd34d"));
    }

    private void UpdatePauseStats()
    {
        var road = OnHighway ? EndlessRoadMode.Instance : null;
        int kph = Mathf.RoundToInt(GetKartSpeedMetersPerSecond() * 3.6f);
        int rivals = road != null ? EndlessRoadRivalDirector.Instance?.RivalCount ?? 0
            : IsNetworked() ? Multiplayer.GetPeers().Length
            : Mathf.Max(0, (GameManager.Instance?.GetRegisteredPlayerCount() ?? 1) - 1);
        _pauseDistanceLabel.Text = $"{Mathf.RoundToInt(road?.DistanceMeters ?? (float)_cityDistance):N0}m";
        _pauseSpeedLabel.Text = $"{kph:000} KM/H";
        _pauseRivalsLabel.Text = $"{rivals:00}";
    }

    private float GetKartSpeedMetersPerSecond()
    {
        if (_kart == null)
            return 0.0f;

        if (GodotObject.IsInstanceValid(_kart) == false)
        {
            _kart = null;
            _hasKartInitialTransform = false;
            return 0.0f;
        }

        return OnHighway ? EndlessRoadMode.Instance.CurrentSpeedMps : _kart.LinearVelocity.Length();
    }

    private void ResetKart()
    {
        if (_kart == null || !_hasKartInitialTransform || GodotObject.IsInstanceValid(_kart) == false)
            return;

        _kart.GlobalTransform = _kartInitialTransform;
        _kart.LinearVelocity = Vector3.Zero;
        _kart.AngularVelocity = Vector3.Zero;
        _cityDistance = 0.0;
        _driftMeters = 0.0;
    }

    private bool IsShellReady()
    {
        return _mainMenuScreen != null &&
            _multiplayerScreen != null &&
            _gameplayScreen != null &&
            _pauseScreen != null &&
            _settingsScreen != null &&
            _creditsScreen != null &&
            _resultsScreen != null;
    }

    private void ToggleAudio()
    {
        _audioEnabled = !_audioEnabled;
        int busIndex = AudioServer.GetBusIndex("Master");
        if (busIndex >= 0)
            AudioServer.SetBusMute(busIndex, !_audioEnabled);

        if (_audioEnabled)
            AudioManager.Instance?.PlayUiToggle();

        _audioButton.Text = _audioEnabled ? "AUDIO ON" : "AUDIO OFF";
        ApplyPixelButtonStyle(_audioButton, _audioEnabled);
    }

    private void WireNetworkEvents()
    {
        if (MultiplayerManager.Instance == null)
            return;

        MultiplayerManager.Instance.ConnectionStateChanged += OnConnectionStateChanged;
    }

    private void WireModeEvents()
    {
        if (_modeEventsWired || TaxiMode.Instance == null)
            return;

        TaxiMode.Instance.MatchStateChanged += OnMatchStateChanged;
        if (EndlessRoadMode.Instance != null)
        {
            EndlessRoadMode.Instance.StateChanged += OnEndlessStateChanged;
        }
        _modeEventsWired = true;
    }

    private void OnEndlessStateChanged(EndlessRoadMode.RunState prev, EndlessRoadMode.RunState next)
    {
        if (next == EndlessRoadMode.RunState.GameOver && OnHighway)
            ShowEndlessResults();
    }

    private void ShowEndlessResults()
    {
        var road = EndlessRoadMode.Instance;
        int metres = Mathf.RoundToInt(road.DistanceMeters);
        int best = road.PreviousBestMeters;
        string grade = metres switch
        {
            >= 5000 => "S",
            >= 3000 => "A",
            >= 1500 => "B",
            >= 600 => "C",
            _ => "D"
        };

        _receiptHeading.Text = _stockRoad ? "ROAD RECEIPT  /  STOCK PARTS" : "ROAD RECEIPT";
        _resultTitleLabel.Text = _retiring ? "DRIVE BANKED" : "WRECKED";
        _resultTitleLabel.AddThemeColorOverride("font_color", _retiring ? FareCyan : Hex("ff007f"));
        _resultGradeLabel.Text = $"{metres:N0} m";
        _resultGradeLabel.AddThemeColorOverride("font_color", Hex("fcd34d"));
        _resultSummaryLabel.Text = $"GRADE {grade}    •    {road.Score:N0} POINTS    •    {road.ElapsedSeconds:0.00}s";
        _resultStandingsLabel.Text = best == 0 ? "FIRST RUN"
            : metres > best ? $"NEW BEST    +{metres - best:N0} m"
            : metres == best ? "MATCHED YOUR BEST"
            : $"{best - metres:N0} m SHORT OF YOUR BEST";
        _resultHint.Visible = false;
        string route = road.RunSeed == DailyRunSeed() ? $"DAILY ROAD   {road.RunSeed}" : $"ROAD {road.RunSeed}";
        string baseRecord = best > 0 ? $"{route}    /    PREVIOUS BEST {best:N0} m" : route;
        var summary = road.LastProgressionSummary;
        string progressionText = $"    •    +{summary.EarnedXp} XP  •  +{summary.EarnedScrap} SCRAP"
            + (summary.RankedUp ? $"  •  ★ RANK UP → RANK {summary.NewRank}!" : "");
        _resultRecordLabel.Text = baseRecord + progressionText;
        if (road.DailySetPaid) _resultStandingsLabel.Text += "    •    DAILY CONTRACTS PAID";
        _resultPrimaryButton.Text = "RETRY THIS ROAD";

        _pitStopSection.Visible = true;
        _receipt.Text = $"PTX-{road.RunSeed}   /   BEST {RunRecordManager.GetRoadScore(road.RunSeed):N0} PTS";
        if (_friendPoints > 0)
            _receipt.Text += $"\nCHALLENGE  /  {road.Score - _friendPoints:+0;-0;TIE} PTS";
        _goal.Text = CareerTip(_kart?.VehicleOption ?? 0, true);
        ShowRidePhoto(false);
        SetPitActions(false, true);
        _copyRoad.Text = "COPY ROAD CHALLENGE";
        if (_pitRepairButton != null) _pitRepairButton.Visible = false;
        foreach (Button card in _pitSkillButtons)
        {
            if (card != null) card.Visible = false;
        }
        if (_pitRerollButton != null) _pitRerollButton.Visible = false;

        ShowScreen(ShellScreen.Results);
    }

    private void OnConnectionStateChanged(MultiplayerManager.ConnectionState state, string message)
    {
        SetConnectionStatus(message?.ToUpperInvariant() ?? state.ToString().ToUpperInvariant(), state == MultiplayerManager.ConnectionState.Failed);

        if (state == MultiplayerManager.ConnectionState.InMatch || state == MultiplayerManager.ConnectionState.Hosting)
        {
            StartRun();
            SetMultiplayerButtonsDisabled(false);
        }
        else if (state == MultiplayerManager.ConnectionState.Disconnected || state == MultiplayerManager.ConnectionState.Failed)
        {
            ShowScreen(ShellScreen.Multiplayer);
            SetMultiplayerButtonsDisabled(false);
        }
        else if (state == MultiplayerManager.ConnectionState.Connecting)
        {
            SetMultiplayerButtonsDisabled(true);
        }
    }

    private void SetMultiplayerButtonsDisabled(bool disabled)
    {
        if (_hostButton != null)
            _hostButton.Disabled = disabled;
        if (_hostRaidButton != null)
            _hostRaidButton.Disabled = disabled;
        if (_joinButton != null)
            _joinButton.Disabled = disabled;
    }

    private void OnMatchStateChanged(double timeRemaining, bool matchActive, int winnerPeerId)
    {
        if (OnHighway) return;
        TaxiMode mode = TaxiMode.Instance;
        int totalSeconds = Mathf.Max(0, Mathf.CeilToInt((float)timeRemaining));
        int minutes = totalSeconds / 60;
        int seconds = totalSeconds % 60;

        if (_countdownLabel != null)
        {
            bool countingDown = mode?.Phase == TaxiMode.MatchPhase.Countdown && !mode.RaidWaiting;
            if (countingDown)
            {
                int cd = Mathf.Max(1, Mathf.CeilToInt((float)mode.CountdownRemaining));
                PlayCountdownBeat(cd);
            }
            else if (_countdownBeatValue > 0 && mode?.Phase == TaxiMode.MatchPhase.Active)
            {
                ShowCountdownGo();
            }
            else if (!_countdownGoActive)
            {
                ResetCountdownCue();
            }
        }

        if (_timerLabel != null && mode?.Phase == TaxiMode.MatchPhase.Active && !mode.RaidWaiting && !mode.RaidPit)
            _timerLabel.Text = $"{minutes:00}:{seconds:00}";

        if (mode?.IsRaid == true && mode.Phase != TaxiMode.MatchPhase.Finished) return;
        if ((mode?.Phase == TaxiMode.MatchPhase.Finished || mode?.Phase == TaxiMode.MatchPhase.Intermission) && _currentScreen != ShellScreen.Results)
            ShowResults(winnerPeerId);
    }

    public void ShowResults(int winnerPeerId)
    {
        TaxiMode mode = TaxiMode.Instance;
        int localPeerId = IsNetworked() ? Multiplayer.GetUniqueId() : 1;
        if (mode?.IsRaid == true)
        {
            ShowRaidResults(mode, localPeerId);
            return;
        }
        int score = mode?.GetScore(localPeerId) ?? 0;
        bool shiftCleared = mode?.Phase == TaxiMode.MatchPhase.Intermission;

        if (_resultTitleLabel != null)
        {
            _resultTitleLabel.Text = shiftCleared ? "SHIFT CLEARED!" : "RUN OVER";
            _resultTitleLabel.AddThemeColorOverride("font_color", shiftCleared ? Hex("fcd34d") : Hex("ff007f"));
        }

        string grade;
        Color gradeColor;
        int quota = mode?.CurrentCashQuota ?? 500;
        _resultHint.Visible = true;
        _resultHint.Text = shiftCleared ? "PIT STOP  //  UPGRADES LAST THIS RUN"
            : $"SHIFT {mode?.ShiftNumber ?? 1}  //  ${Math.Max(0, quota - score):N0} SHORT";
        if (mode?.DailySetPaid == true) _resultHint.Text = "DAILY CONTRACTS PAID  •  " + _resultHint.Text;
        float scoreRatio = quota > 0 ? (float)score / quota : 1.0f;

        if (scoreRatio >= 1.5f) { grade = "GRADE: S  //  OUTSTANDING"; gradeColor = Hex("fcd34d"); }
        else if (scoreRatio >= 1.2f) { grade = "GRADE: A  //  EXCELLENT"; gradeColor = Hex("00f0ff"); }
        else if (scoreRatio >= 1.0f) { grade = "GRADE: B  //  PROFITABLE"; gradeColor = Hex("00ff88"); }
        else if (scoreRatio >= 0.7f) { grade = "GRADE: C  //  SCRAPING BY"; gradeColor = Colors.White; }
        else { grade = "GRADE: D  //  BUST"; gradeColor = Hex("ff007f"); }

        if (_resultGradeLabel != null)
        {
            _resultGradeLabel.Text = grade;
            _resultGradeLabel.AddThemeColorOverride("font_color", gradeColor);
        }

        if (_resultSummaryLabel != null)
            _resultSummaryLabel.Text = shiftCleared
                ? $"SHIFT {mode.ShiftNumber} QUOTA CRUSHED"
                : $"MISSED THE ${(mode?.CurrentCashQuota ?? 0):N0} QUOTA";
        if (_resultStandingsLabel != null)
            _resultStandingsLabel.Text = shiftCleared
                ? $"SHIFT: ${score:N0}  •  BANK: ${(GameManager.Instance?.GetPlayerMoney(localPeerId) ?? 0):N0}  •  NEXT: ${(mode.CurrentCashQuota + mode.EndlessQuotaStep):N0}"
                : $"TOTAL: ${(mode?.TotalRunCash ?? 0):N0}  •  SHIFTS: {Mathf.Max(0, (mode?.ShiftNumber ?? 1) - 1)}";
        if (_resultPrimaryButton != null)
            _resultPrimaryButton.Text = shiftCleared ? "NEXT SHIFT" : "RUN IT AGAIN";

        if (_resultRecordLabel != null)
        {
            var records = RunRecordManager.Load();
            var summary = mode?.LastProgressionSummary ?? default;
            string progressionText = $"  •  +{summary.EarnedXp} XP  •  +{summary.EarnedScrap} SCRAP"
                + (summary.RankedUp ? $"  •  ★ RANK UP → RANK {summary.NewRank}!" : "");
            _resultRecordLabel.Text = $"PERSONAL BESTS: SHIFT {records.BestShiftNumber}  •  CASH ${records.HighestTotalCash:N0}  •  FARE ${records.HighestSingleFare:N0}{progressionText}";
        }

        _receiptHeading.Text = CourtesyReceipt(mode, shiftCleared);
        ShowDispatchResults(mode, shiftCleared);
        RefreshPitStoreButtons();

        if (shiftCleared)
            AudioManager.Instance?.PlayLocal(AudioManager.Cue.Cash, 0.0f, 1.1f);
        else
            AudioManager.Instance?.PlayLocal(AudioManager.Cue.CollisionHeavy, -4.0f, 0.85f);

        ShowScreen(ShellScreen.Results);
    }

    private void ShowRaidResults(TaxiMode mode, int localPeerId)
    {
        Color accent = mode.RaidWon ? FareYellow : FareRed;
        _receiptHeading.Text = "RUSH HOUR HEIST";
        _resultTitleLabel.Text = mode.RaidWon ? "HEIST CLEARED" : "HEIST FAILED";
        _resultTitleLabel.AddThemeColorOverride("font_color", accent);
        _resultGradeLabel.Text = $"WAVE {mode.RaidWave} / {RaidRules.RaidWaveCount}";
        _resultGradeLabel.AddThemeColorOverride("font_color", accent);
        _resultSummaryLabel.Text = $"TEAM   ${mode.RaidCash:N0} / ${mode.RaidQuota:N0}";
        _resultStandingsLabel.Text = "DRIVER CONTRIBUTIONS";
        var standings = new List<KeyValuePair<int, int>>(mode.Scores);
        standings.Sort((a, b) => a.Value != b.Value ? b.Value.CompareTo(a.Value) : a.Key.CompareTo(b.Key));
        var lines = new List<string>();
        foreach (var entry in standings)
        {
            string name = entry.Key == localPeerId ? "YOU" : entry.Key == 1 ? "HOST" : $"DRIVER {entry.Key}";
            lines.Add($"{lines.Count + 1}.   {name}    ${entry.Value:N0}");
        }
        _receipt.Text = string.Join("\n", lines);
        _resultRecordLabel.Text = "";
        _goal.Text = mode.RaidWon ? "ALL THREE QUOTAS MET" : $"${Math.Max(0, mode.RaidQuota - mode.RaidCash):N0} SHORT OF THE TEAM QUOTA";
        _resultPrimaryButton.Text = "MULTIPLAYER";
        _resultHint.Visible = false;
        ShowRidePhoto(false);
        RefreshPitStoreButtons();
        ShowScreen(ShellScreen.Results);
    }

    private void RefreshPitStoreButtons()
    {
        RefreshPitRepairButton();
        if (_pitSkillButtons == null || _pitSkillButtons.Length < 3) return;

        bool availableAtPit = !IsNetworked() && TaxiMode.Instance?.Phase == TaxiMode.MatchPhase.Intermission;
        SetPitActions(availableAtPit, false);
        _pitStopSection.Visible = availableAtPit || _resultHint.Visible;
        foreach (Button card in _pitSkillButtons)
        {
            if (card != null)
                card.Visible = availableAtPit;
        }
        if (_pitRerollButton != null)
            _pitRerollButton.Visible = availableAtPit;
        if (!availableAtPit) return;

        int bank = GameManager.Instance?.GetPlayerMoney(1) ?? 0;
        var taxi = TaxiMode.Instance;
        _resultStandingsLabel.Text = $"SHIFT: ${taxi.GetScore(1):N0}  •  BANK: ${bank:N0}  •  NEXT: ${(taxi.NextQuota + (GameManager.Instance.HasRush(1) ? TaxiMode.RushSurcharge : 0)):N0}";

        var records = RunRecordManager.Load();
        int runSeed = TrackBuilder.Instance?.Seed ?? 1337;
        int rerolls = GameManager.Instance?.GetPitRerollCount(1) ?? 0;
        string[] owned = GameManager.Instance?.GetActiveSkills(1) ?? Array.Empty<string>();
        if (_drawnShift != taxi.ShiftNumber || _drawnReroll != rerolls)
        {
            var rolled = SkillCatalog.RollDraft(runSeed, taxi.ShiftNumber, rerolls, records.DispatchRank, owned);
            for (int i = 0; i < _pitDraftIds.Length; i++)
                _pitDraftIds[i] = i < rolled.Length ? rolled[i] : "";
            _drawnShift = taxi.ShiftNumber;
            _drawnReroll = rerolls;
        }
        bool canFit = GameManager.Instance.CanInstallPassive(1);
        _resultHint.Visible = true;
        _resultHint.Text = canFit ? "ONE INSTALL  •  THIS RUN ONLY\nSpending keeps your quota intact" : "INSTALLED  •  NEXT SLOT AFTER SHIFT";

        // Assign temporary names first so renaming PitArmorButton never collides across cards.
        for (int i = 0; i < _pitSkillButtons.Length; i++)
        {
            if (_pitSkillButtons[i] != null)
                _pitSkillButtons[i].Name = $"_TempPitCard_{i}";
        }

        int passiveCount = GameManager.Instance?.GetPassiveSkillCount(1) ?? 0;
        int nitrous = GameManager.Instance?.GetNitrousCharges(1) ?? 0;

        for (int i = 0; i < _pitSkillButtons.Length; i++)
        {
            Button btn = _pitSkillButtons[i];
            if (btn == null) continue;
            string skillId = _pitDraftIds[i];
            btn.Name = skillId == "armor_plating" ? "PitArmorButton" : $"PitSkillCard{i}";

            var def = SkillCatalog.Find(skillId);
            if (def == null)
            {
                btn.Disabled = true;
                btn.Text = "SLOT SOLD OUT";
                btn.TooltipText = "";
                continue;
            }

            var s = def.Value;
            bool isOwned = s.Id != "nitrous_pack" && (GameManager.Instance?.HasSkill(1, s.Id) ?? false);
            bool atCap = s.Id != "nitrous_pack" && !isOwned && passiveCount >= SkillCatalog.MaxPassiveSkillsPerRun;
            bool nitrousFull = s.Id == "nitrous_pack" && nitrous >= 3;

            btn.Disabled = isOwned || !canFit || nitrousFull || (!atCap && bank < s.Cost);
            btn.TooltipText = s.Description;
            if (isOwned)
                btn.Text = $"{s.Name}: INSTALLED";
            else if (atCap)
                btn.Text = $"SWAP  /  {s.Name}\nFREE";
            else if (nitrousFull)
                btn.Text = "NITROUS TANK: FULL (3)";
            else
                btn.Text = $"{s.Name} - ${s.Cost}\n{s.Description}";
        }

        var gm = GameManager.Instance;
        bool rush = gm.HasRush(1);
        _rush.Visible = taxi.DispatchEnabled && !canFit && !gm.HasReservation(1) && !rush;
        if (_rush.Visible)
        {
            _rush.Disabled = !Array.Exists(_pitDraftIds, id => !string.IsNullOrEmpty(id) &&
                !gm.HasSkill(1, id) && SkillCatalog.Find(id) is { } part &&
                (passiveCount >= SkillCatalog.MaxPassiveSkillsPerRun || bank >= part.Cost));
            _resultHint.Text = "INSTALLED  •  OPTIONAL SECOND SLOT";
        }
        if (rush)
            _resultHint.Text = (canFit ? "BUY A SECOND PART" : "BOTH PARTS INSTALLED") +
                "  •  RUSH ACCEPTED\n35s to Harbour  /  Panic below 25  /  Miss adds $150";
        if (taxi.DailySetPaid) _resultHint.Text += "\nDAILY CONTRACTS PAID";
        if (_pitRerollButton != null)
        {
            _pitRerollButton.Disabled = !canFit || bank < SkillCatalog.RerollCost;
            _pitRerollButton.Text = $"REROLL SKILLS - ${SkillCatalog.RerollCost}";
        }
    }

    private void RefreshPitRepairButton()
    {
        if (_pitRepairButton == null)
            return;

        bool availableAtPit = !IsNetworked() && TaxiMode.Instance?.Phase == TaxiMode.MatchPhase.Intermission;
        _pitRepairButton.Visible = availableAtPit;
        if (!availableAtPit)
            return;

        bool needsRepair = GameManager.Instance?.NeedsRepair(1) == true;
        int bank = GameManager.Instance?.GetPlayerMoney(1) ?? 0;
        int repairCost = CabPerkRules.ComputePitRepairCost(_kart?.VehicleOption ?? 0);
        _pitRepairButton.Disabled = !needsRepair || bank < repairCost;
        _pitRepairButton.Text = !needsRepair
            ? "TAXI AT FULL HP"
            : bank < repairCost
                ? $"REPAIR NEEDS ${repairCost}"
                : $"REPAIR TAXI - ${repairCost}";
    }

    private void SetConnectionStatus(string text, bool isError)
    {
        if (_connectionStatusLabel == null)
            return;

        _connectionStatusLabel.Text = text;
        _connectionStatusLabel.AddThemeColorOverride("font_color", isError ? new Color(1.0f, 0.62f, 0.62f) : Hex("fcd34d"));
    }

    private bool IsNetworked()
    {
        return Multiplayer.HasMultiplayerPeer() && Multiplayer.MultiplayerPeer is not OfflineMultiplayerPeer;
    }

    private void OnVolumeValueChanged(double value)
    {
        ApplyMasterVolume((float)value);
    }

    private void ApplyMasterVolume(float value)
    {
        _masterVolume = Mathf.Clamp(value, 0.0f, 100.0f);

        float normalized = _masterVolume / 100.0f;
        int busIndex = AudioServer.GetBusIndex("Master");
        if (busIndex >= 0)
            AudioServer.SetBusVolumeDb(busIndex, normalized <= 0.001f ? -80.0f : Mathf.LinearToDb(normalized));

        if (_volumeLabel != null)
            _volumeLabel.Text = $"{Mathf.RoundToInt(_masterVolume)}%";

        if (_volumeSlider != null && !Mathf.IsEqualApprox((float)_volumeSlider.Value, _masterVolume))
            _volumeSlider.SetValueNoSignal(_masterVolume);
    }

    /// <summary>
    /// Reads the persisted options before the shell is built, so the menus open on the
    /// saved values instead of the defaults.
    /// </summary>
    private void LoadSettings()
    {
        var config = new ConfigFile();
        bool hasSavedSettings = config.Load(ResolvedSettingsPath) == Error.Ok;
        LoadRadio(config);
        if (hasSavedSettings)
        {
            _pixelationFactor = Mathf.Clamp(config.GetValue("video", "pixelation", DefaultPixelation).AsInt32(), 1, 16);
            _performanceWorld = config.GetValue("video", "performance_world", false).AsBool();
            _balancedWorld = config.GetValue("video", "balanced_world", false).AsBool();
            _look = Mathf.Clamp(config.GetValue("video", "look", 0).AsInt32(), 0, Looks.Length - 1);
            _scanlinesEnabled = config.GetValue("video", "scanlines", true).AsBool();
            _crtEnabled = config.GetValue("video", "crt", true).AsBool();
            _reducedMotion = config.GetValue("accessibility", "reduced_motion", false).AsBool();
            _voiceMode = (VoiceMode)Mathf.Clamp(config.GetValue("audio", "voice_mode", 0).AsInt32(), 0, 3);
            _fixedSpeaker = Mathf.Clamp(config.GetValue("audio", "speaker", -1).AsInt32(), -1, 108);
            _voicePitch = Mathf.Clamp(config.GetValue("audio", "pitch", 1f).AsSingle(), .84f, 1.18f);
            _voicePace = Mathf.Clamp(config.GetValue("audio", "pace", 1f).AsSingle(), .8f, 1.3f);
            _masterVolume = Mathf.Clamp(config.GetValue("audio", "master_volume", 80.0f).AsSingle(), 0.0f, 100.0f);
            _hazeStrength = Mathf.Clamp(config.GetValue("video", "haze_strength", 0.55f).AsSingle(), 0.0f, 1.0f);
            _vignetteStrength = Mathf.Clamp(config.GetValue("video", "vignette_strength", 0.26f).AsSingle(), 0.0f, 0.8f);
            _shadowLift = Mathf.Clamp(config.GetValue("video", "shadow_lift", 0.40f).AsSingle(), 0.0f, 1.0f);
        }

        int defaultPaint = _kart?.CrownPaintIndex ?? 0;
        bool defaultRoofSign = _kart?.CrownRoofSignVisible ?? true;
        _crownPaintIndex = config.GetValue("garage", "crown_paint", defaultPaint).AsInt32();
        _crownRoofSignVisible = config.GetValue("garage", "crown_roof_sign", defaultRoofSign).AsBool();
        _selectedVehicleOption = config.GetValue("garage", "vehicle_option", _kart?.VehicleOption ?? _selectedVehicleOption).AsInt32();
        if (_kart != null)
        {
            _kart.SetCrownPaint(_crownPaintIndex);
            _kart.SetCrownRoofSign(_crownRoofSignVisible);
            _selectedVehicleOption = GetUnlockedVehicleOption(_selectedVehicleOption, _kart.VehicleOptionCount, RunRecordManager.Load());
            _kart.SetVehicleOption(_selectedVehicleOption);
        }
    }

    private static int GetUnlockedVehicleOption(int option, int optionCount, RunRecordManager.RunRecordData records)
    {
        if (optionCount <= 0)
            return 0;

        int clampedOption = Mathf.Clamp(option, 0, optionCount - 1);
        if (VehicleUnlocks.IsUnlocked(clampedOption, records))
            return clampedOption;

        // A saved car may become unavailable if progression data is reset. Fall back to
        // the first currently unlocked option so loading always leaves a drivable choice.
        for (int candidate = 0; candidate < optionCount; candidate++)
        {
            if (VehicleUnlocks.IsUnlocked(candidate, records))
                return candidate;
        }

        return 0;
    }

    /// <summary>
    /// Keyboard rebinding. The settings screen only opens while the tree is paused, so
    /// capturing a key here cannot also drive the kart.
    /// </summary>
    private Control BuildControlsSection()
    {
        VBoxContainer section = new() { Name = "ControlsSection" };
        section.AddThemeConstantOverride("separation", 4);

        GridContainer grid = new() { Name = "ControlsGrid", Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 12);
        grid.AddThemeConstantOverride("v_separation", 4);

        for (int index = 0; index < InputBindings.Count; index++)
        {
            int captured = index;
            Label label = MakeLabel(InputBindings.Get(captured).Label, _fontBody, 25, Hex("efeff5"), HorizontalAlignment.Left);
            label.CustomMinimumSize = new Vector2(205.0f, 30.0f);
            grid.AddChild(label);

            Button button = MakePixelButton(InputBindings.Describe(captured), false, 204.0f, 36.0f);
            button.Name = $"Bind{InputBindings.Get(captured).Action}Button";
            button.Pressed += () => BeginBindingCapture(captured);
            _bindingButtons.Add(button);
            grid.AddChild(button);
        }

        section.AddChild(grid);

        _bindingStatusLabel = MakeLabel("", _fontBody, 18, Hex("7bb374"), HorizontalAlignment.Center);
        section.AddChild(_bindingStatusLabel);

        Button reset = MakePixelButton("RESET CONTROLS", false, 240.0f, 38.0f);
        reset.Name = "ResetControlsButton";
        reset.Pressed += ResetControls;
        section.AddChild(reset);
        AddVoiceControls(section);

        return section;
    }

    private void BeginBindingCapture(int index)
    {
        _awaitingBindingIndex = index;
        RefreshBindingButtons();

        if (index < _bindingButtons.Count)
            _bindingButtons[index].Text = "...";

        SetBindingStatus($"PRESS A KEY FOR {InputBindings.Get(index).Label}  (ESC CANCELS)", Hex("fcd34d"));
    }

    private void CaptureBinding(InputEvent @event)
    {
        // Mouse events keep flowing so the panel stays usable while a key is expected.
        if (@event is not InputEventKey keyEvent)
            return;

        GetViewport().SetInputAsHandled();
        if (!keyEvent.Pressed || keyEvent.Echo)
            return;

        int index = _awaitingBindingIndex;
        _awaitingBindingIndex = -1;

        if (keyEvent.Keycode == Key.Escape)
        {
            SetBindingStatus("BINDING CANCELLED", Hex("fcd34d"));
            RefreshBindingButtons();
            return;
        }

        if (InputBindings.TryRebind(index, keyEvent.PhysicalKeycode, out string conflict))
        {
            SetBindingStatus($"{InputBindings.Get(index).Label} BOUND TO {InputBindings.Describe(index)}", Hex("7bb374"));
        }
        else if (!string.IsNullOrEmpty(conflict))
        {
            string keyName = OS.GetKeycodeString(keyEvent.PhysicalKeycode).ToUpperInvariant();
            SetBindingStatus($"{keyName} IS ALREADY {conflict}", Hex("ff007f"));
        }

        RefreshBindingButtons();
    }

    private void ResetControls()
    {
        InputBindings.ResetToDefaults();
        _awaitingBindingIndex = -1;
        RefreshBindingButtons();
        SetBindingStatus("CONTROLS RESET TO DEFAULTS", Hex("7bb374"));
    }

    private void RefreshBindingButtons()
    {
        for (int index = 0; index < _bindingButtons.Count; index++)
            _bindingButtons[index].Text = InputBindings.Describe(index);
    }

    private void SetBindingStatus(string text, Color color)
    {
        if (_bindingStatusLabel == null)
            return;

        _bindingStatusLabel.Text = text;
        _bindingStatusLabel.AddThemeColorOverride("font_color", color);
    }

    private bool SaveSettings()
    {
        var config = new ConfigFile();
        // Merge rather than overwrite so the input bindings section survives a settings save.
        config.Load(ResolvedSettingsPath);
        config.SetValue("video", "pixelation", _pixelationFactor);
        config.SetValue("video", "balanced_world", _balancedWorld);
        config.SetValue("video", "performance_world", _performanceWorld);
        config.SetValue("video", "look", _look);
        config.SetValue("video", "scanlines", _scanlinesEnabled);
        config.SetValue("video", "crt", _crtEnabled);
        config.SetValue("accessibility", "reduced_motion", _reducedMotion);
        SaveRadio(config);
        config.SetValue("audio", "master_volume", _masterVolume);
        config.SetValue("audio", "voice_mode", (int)_voiceMode);
        config.SetValue("audio", "speaker", _fixedSpeaker);
        config.SetValue("audio", "pitch", _voicePitch);
        config.SetValue("audio", "pace", _voicePace);
        config.SetValue("video", "haze_strength", _hazeStrength);
        config.SetValue("video", "vignette_strength", _vignetteStrength);
        config.SetValue("video", "shadow_lift", _shadowLift);
        config.SetValue("garage", "crown_paint", _crownPaintIndex);
        config.SetValue("garage", "crown_roof_sign", _crownRoofSignVisible);
        int vehicleOption = _kart != null && GodotObject.IsInstanceValid(_kart)
            ? _kart.VehicleOption
            : _selectedVehicleOption;
        config.SetValue("garage", "vehicle_option", vehicleOption);

        Error error = config.Save(ResolvedSettingsPath);
        if (error != Error.Ok)
            GD.PushWarning($"RetroNeonCabShell: could not save settings to {SettingsPath} ({error}).");
        return error == Error.Ok;
    }

    public void SaveAndApplySettings()
    {
        SaveSettings();
        CloseSettings();
    }

    private Control BuildPictureRows()
    {
        VBoxContainer rows = new() { Name = "PictureRows" };
        rows.AddThemeConstantOverride("separation", 2);
        AddPictureRow(rows, "HAZE", "HazeSlider", 0.0f, 1.0f, _hazeStrength, 1);
        AddPictureRow(rows, "VIGNETTE", "VignetteSlider", 0.0f, 0.8f, _vignetteStrength, 2);
        AddPictureRow(rows, "SHADOW LIFT", "ShadowLiftSlider", 0.0f, 1.0f, _shadowLift, 3);
        return rows;
    }

    private void AddPictureRow(VBoxContainer rows, string caption, string sliderName, float min, float max, float value, int kind)
    {
        HBoxContainer header = new();
        header.AddChild(MakeLabel(caption, _fontBody, 21, Hex("efeff5"), HorizontalAlignment.Left));
        Label readout = MakeLabel($"{Mathf.RoundToInt(value * 100.0f)}%", _fontBody, 21, Hex("79f5fa"), HorizontalAlignment.Right);
        readout.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        header.AddChild(readout);
        rows.AddChild(header);

        HSlider slider = new()
        {
            Name = sliderName,
            MinValue = min,
            MaxValue = max,
            Step = 0.01f,
            Value = value,
            CustomMinimumSize = new Vector2(0, 22)
        };
        slider.ValueChanged += v =>
        {
            readout.Text = $"{Mathf.RoundToInt((float)v * 100.0f)}%";
            ApplyPictureValue(kind, (float)v);
        };
        rows.AddChild(slider);
    }

    private void ApplyPictureValue(int kind, float value)
    {
        switch (kind)
        {
            case 1: _hazeStrength = Mathf.Clamp(value, 0.0f, 1.0f); break;
            case 2: _vignetteStrength = Mathf.Clamp(value, 0.0f, 0.8f); break;
            case 3: _shadowLift = Mathf.Clamp(value, 0.0f, 1.0f); break;
        }
        ApplyPictureSettings();
    }

    private HSlider MakeVolumeSlider()
    {
        HSlider slider = new()
        {
            Name = "VolumeSlider",
            MinValue = 0.0,
            MaxValue = 100.0,
            Step = 1.0,
            Value = _masterVolume,
            CustomMinimumSize = new Vector2(0, 28)
        };
        slider.ValueChanged += OnVolumeValueChanged;
        _volumeSlider = slider;
        return slider;
    }

    private void AddPixelButton(GridContainer grid, string text, int factor)
    {
        Button button = MakePixelButton(text, factor == _pixelationFactor, 78.0f, 36.0f);
        button.Name = $"Pixelation{text}Button";
        button.Pressed += () => SetPixelation(factor);
        _pixelButtons[factor] = button;
        grid.AddChild(button);
    }

    private Button AddToggleBox(GridContainer grid, string label, Action pressed)
    {
        VBoxContainer box = new()
        {
            Name = label.Replace(" ", string.Empty) + "Box",
            CustomMinimumSize = new Vector2(157, 84)
        };
        box.AddThemeConstantOverride("separation", 8);
        box.AddChild(MakeLabel(label, _fontBody, 22, Hex("efeff5"), HorizontalAlignment.Center));

        Button button = MakePixelButton("ON", true, 152.0f, 36.0f);
        button.Pressed += pressed;
        box.AddChild(button);
        grid.AddChild(WrapDarkBox(box.Name + "Panel", box));
        return button;
    }

    private VBoxContainer MakeSettingStack(Control first, Control second)
    {
        VBoxContainer stack = new()
        {
            CustomMinimumSize = new Vector2(430, 86)
        };
        stack.AddThemeConstantOverride("separation", 8);
        stack.AddChild(first);
        stack.AddChild(second);
        return stack;
    }

    private Label AddStat(HBoxContainer parent, string label, string value, Color valueColor)
    {
        VBoxContainer stack = new()
        {
            CustomMinimumSize = new Vector2(110, 62),
            Alignment = BoxContainer.AlignmentMode.Center
        };
        stack.AddChild(MakeLabel(label, _fontPixel, 10, Hex("8c89a0"), HorizontalAlignment.Center));
        Label valueLabel = MakeLabel(value, _fontBody, 26, valueColor, HorizontalAlignment.Center);
        stack.AddChild(valueLabel);
        parent.AddChild(stack);
        return valueLabel;
    }

    private void AddCredit(VBoxContainer parent, string role, string person)
    {
        VBoxContainer item = new()
        {
            Alignment = BoxContainer.AlignmentMode.Center
        };
        item.AddChild(MakeLabel(role, _fontBody, 24, Hex("00f0ff"), HorizontalAlignment.Center));
        item.AddChild(MakeLabel(person, _fontBody, 24, Colors.White, HorizontalAlignment.Center));
        parent.AddChild(item);
    }

    private PanelContainer WrapPill(string name, Label label, Color accentColor, float minimumWidth = 126.0f, float minimumHeight = 42.0f)
    {
        bool primary = name is "ScorePill" or "TimerPill";
        bool secondary = name == "BoostPill";
        PanelContainer panel = new()
        {
            Name = name,
            CustomMinimumSize = new Vector2(minimumWidth, minimumHeight),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        };
        var style = MakePillStyle(accentColor, primary);
        string glyph = name switch { "TimerPill" => "timer", "ScorePill" => "cash", _ => "" };
        if (glyph.Length > 0)
        {
            style.ContentMarginLeft = 46;
            panel.Draw += () => CabGlyphs.Draw(panel, glyph, new Vector2(26, panel.Size.Y * .5f), 22, accentColor);
        }
        panel.AddThemeStyleboxOverride("panel", style);
        if (primary)
        {
            label.AddThemeFontOverride("font", _arcade);
            label.AddThemeFontSizeOverride("font_size", name == "TimerPill" ? 30 : 38);
            label.ClipText = false;
        }
        else
        {
            label.AddThemeFontOverride("font", _condensed);
            label.AddThemeFontSizeOverride("font_size", name == "StatusPill" ? 24 : secondary ? 24 : 26);
            label.Modulate = Colors.White;
            label.AddThemeColorOverride("font_color", name == "StatusPill" ? accentColor : VisualTheme.Cream);
        }
        label.AddThemeColorOverride("font_color", accentColor);
        label.TextOverrunBehavior = primary ? TextServer.OverrunBehavior.NoTrimming : TextServer.OverrunBehavior.TrimEllipsis;
        panel.AddChild(label);
        return panel;
    }

    private PanelContainer WrapDarkBox(string name, Control child)
    {
        PanelContainer panel = new()
        {
            Name = name,
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        panel.AddThemeStyleboxOverride("panel", MakeDarkBoxStyle());
        panel.AddChild(child);
        return panel;
    }

    private PanelContainer MakePanel(string name, float width, float height)
    {
        PanelContainer panel = new()
        {
            Name = name,
            CustomMinimumSize = new Vector2(width, height)
        };
        panel.AddThemeStyleboxOverride("panel", MakePanelStyle());
        return panel;
    }

    private PanelContainer AddScrollablePanel(Control screen, string name, float width, float height)
    {
        MarginContainer safeArea = new()
        {
            Name = $"{name}SafeArea",
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        ConfigureFullRect(safeArea);
        safeArea.AddThemeConstantOverride("margin_left", 32);
        safeArea.AddThemeConstantOverride("margin_top", 32);
        safeArea.AddThemeConstantOverride("margin_right", 32);
        safeArea.AddThemeConstantOverride("margin_bottom", 32);
        screen.AddChild(safeArea);

        CenterContainer viewportCenter = new()
        {
            Name = $"{name}ViewportCenter",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        safeArea.AddChild(viewportCenter);

        // A ScrollContainer reports no content size, and containers skip hidden children, so a
        // parent-driven viewport can stay degenerate. Size it explicitly instead: the design
        // height is a floor, the panel's own content raises it, and the visible canvas caps it
        // so a long form scrolls rather than running off the screen.
        ScrollContainer scroll = new()
        {
            Name = $"{name}Scroll",
            FocusMode = Control.FocusModeEnum.None,
            FollowFocus = true,
            CustomMinimumSize = new Vector2(width, height),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        viewportCenter.AddChild(scroll);
        StyleModalScrollbar(scroll);

        CenterContainer panelCenter = new()
        {
            Name = $"{name}Center",
            CustomMinimumSize = new Vector2(width, height),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        scroll.AddChild(panelCenter);

        PanelContainer panel = MakePanel(name, width, height);
        panelCenter.AddChild(panel);

        void SyncViewport()
        {
            Vector2 content = panel.GetCombinedMinimumSize();
            float canvasHeight = GetViewport()?.GetVisibleRect().Size.Y ?? height + 64.0f;
            float available = Mathf.Max(canvasHeight - 64.0f, height);
            Vector2 target = new(Mathf.Max(width, content.X), Mathf.Clamp(content.Y, height, available));
            if (scroll.CustomMinimumSize != target)
                scroll.CustomMinimumSize = target;
            if (panelCenter.CustomMinimumSize != target)
                panelCenter.CustomMinimumSize = target;
        }

        // The panel is populated after this returns, and its pit-stop rows toggle at runtime,
        // so track the content minimum instead of trusting a one-shot design height.
        panel.MinimumSizeChanged += SyncViewport;
        _modalViewportSyncs.Add(SyncViewport);
        Callable.From(SyncViewport).CallDeferred();
        return panel;
    }

    private Button MakePixelButton(string text, bool green, float width, float height)
    {
        Button button = new()
        {
            Text = text,
            CustomMinimumSize = new Vector2(width, height),
            FocusMode = Control.FocusModeEnum.All,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };
        button.AddThemeFontOverride("font", _fontBody);
        button.AddThemeFontSizeOverride("font_size", 27);
        button.AddThemeColorOverride("font_focus_color", Hex("100a20"));
        button.MouseEntered += () => AudioManager.Instance?.PlayUiHover();
        button.FocusEntered += () => AudioManager.Instance?.PlayUiHover();
        button.Pressed += () => AudioManager.Instance?.PlayUiConfirm();
        ApplyPixelButtonStyle(button, green);
        return button;
    }

    private LineEdit MakeLineEdit(string placeholder, string text)
    {
        LineEdit field = new()
        {
            PlaceholderText = placeholder,
            Text = text,
            CustomMinimumSize = new Vector2(520.0f, 44.0f),
            FocusMode = Control.FocusModeEnum.All,
            MouseDefaultCursorShape = Control.CursorShape.Ibeam
        };
        field.AddThemeFontOverride("font", _fontBody);
        field.AddThemeFontSizeOverride("font_size", 26);
        field.AddThemeColorOverride("font_color", Colors.White);
        field.AddThemeColorOverride("font_placeholder_color", Hex("8c89a0"));
        return field;
    }

    private void ApplyPixelButtonStyle(Button button, bool green)
    {
        if (button == null)
            return;

        Color ink = Hex("091129");
        button.AddThemeStyleboxOverride("normal", MakeButtonStyle(green ? Hex("184258") : Hex("251936"), green ? Hex("68eef7") : Hex("b54d92"), ink));
        button.AddThemeStyleboxOverride("hover", MakeButtonStyle(Hex("79f5fa"), Hex("c5faff"), ink));
        button.AddThemeStyleboxOverride("pressed", MakeButtonStyle(Hex("ff6187"), Hex("ff98a9"), ink));
        button.AddThemeStyleboxOverride("focus", MakeButtonStyle(Hex("ffcb42"), Hex("ffdc65"), ink));
        button.AddThemeColorOverride("font_color", green ? Hex("92faff") : Hex("fff8ed"));
        button.AddThemeColorOverride("font_hover_color", ink);
        button.AddThemeColorOverride("font_pressed_color", ink);
        button.AddThemeColorOverride("font_focus_color", ink);
        button.AddThemeConstantOverride("outline_size", 0);
    }

    private Label MakeLabel(string text, FontFile font, int size, Color color, HorizontalAlignment alignment)
    {
        Label label = new()
        {
            Text = text,
            HorizontalAlignment = alignment,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        if (font != null)
            label.AddThemeFontOverride("font", font);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    private Control FullRectControl(string name)
    {
        Control control = new()
        {
            Name = name,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ProcessMode = ProcessModeEnum.Always
        };
        ConfigureFullRect(control);
        return control;
    }

    private ColorRect FullRectColor(string name, Color color)
    {
        ColorRect rect = new()
        {
            Name = name,
            Color = color,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        ConfigureFullRect(rect);
        return rect;
    }

    private void ConfigureFullRect(Control control)
    {
        control.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        control.OffsetLeft = 0.0f;
        control.OffsetTop = 0.0f;
        control.OffsetRight = 0.0f;
        control.OffsetBottom = 0.0f;
    }

    private void AnchorCenter(Control control, float width, float height, float xOffset = 0.0f, float yOffset = 0.0f)
    {
        control.AnchorLeft = 0.5f;
        control.AnchorRight = 0.5f;
        control.AnchorTop = 0.5f;
        control.AnchorBottom = 0.5f;
        control.OffsetLeft = -width * 0.5f + xOffset;
        control.OffsetRight = width * 0.5f + xOffset;
        control.OffsetTop = -height * 0.5f + yOffset;
        control.OffsetBottom = height * 0.5f + yOffset;
    }

    private void AnchorTopRight(Control control, float right, float top, float width, float height)
    {
        control.AnchorLeft = 1.0f;
        control.AnchorRight = 1.0f;
        control.AnchorTop = 0.0f;
        control.AnchorBottom = 0.0f;
        control.OffsetLeft = -right - width;
        control.OffsetRight = -right;
        control.OffsetTop = top;
        control.OffsetBottom = top + height;
    }

    private void FocusFirstButton(Node parent)
    {
        Control control = FindFirstFocusable(parent);
        control?.GrabFocus();
    }

    /// <summary>
    /// Re-fits every modal viewport after a canvas resize. Subscribed as an instance method so
    /// the shell can unsubscribe in <see cref="_ExitTree"/>; a capturing lambda on the viewport
    /// signal would outlive the shell and keep freed panels alive.
    /// </summary>
    private void SyncModalViewports()
    {
        foreach (System.Action sync in _modalViewportSyncs)
            sync();
    }

    private void ConfigureScreenFocus(Control screen, bool refresh = false)
    {
        List<Control> focusable = new();
        CollectFocusableControls(screen, focusable);
        if (refresh)
            focusable.RemoveAll(control => !control.IsVisibleInTree() || control is BaseButton { Disabled: true });
        for (int index = 0; index < focusable.Count; index++)
        {
            Control control = focusable[index];
            Control previous = focusable[(index - 1 + focusable.Count) % focusable.Count];
            Control next = focusable[(index + 1) % focusable.Count];
            control.FocusNeighborTop = previous.GetPath();
            control.FocusNeighborBottom = next.GetPath();
            control.FocusNeighborLeft = previous.GetPath();
            control.FocusNeighborRight = next.GetPath();
            control.FocusPrevious = previous.GetPath();
            control.FocusNext = next.GetPath();
            if (!refresh) control.FocusEntered += () => EnsureFocusedControlVisible(control);
        }
    }

    private static void CollectFocusableControls(Node parent, List<Control> output)
    {
        foreach (Node child in parent.GetChildren())
        {
            if (child is Control control && control.FocusMode == Control.FocusModeEnum.All)
                output.Add(control);
            CollectFocusableControls(child, output);
        }
    }

    private static void EnsureFocusedControlVisible(Control control)
    {
        Node current = control.GetParent();
        while (current != null)
        {
            if (current is ScrollContainer scroll)
            {
                scroll.EnsureControlVisible(control);
                return;
            }
            current = current.GetParent();
        }
    }

    private Control FindFirstFocusable(Node parent)
    {
        foreach (Node child in parent.GetChildren())
        {
            if (child is Control control && control.FocusMode == Control.FocusModeEnum.All && control.IsVisibleInTree())
                return control;
            Control nested = FindFirstFocusable(child);
            if (nested != null)
                return nested;
        }
        return null;
    }

    private Button FindFirstButton(Node parent)
    {
        foreach (Node child in parent.GetChildren())
        {
            if (child is Button button)
                return button;

            Button nested = FindFirstButton(child);
            if (nested != null)
                return nested;
        }
        return null;
    }

    private void UpdateCrtTransform()
    {
        if (_crtWarp == null)
            return;

        if (_crtEnabled && _currentScreen == ShellScreen.Gameplay)
        {
            Vector2 size = GetViewport().GetVisibleRect().Size;
            _crtWarp.Scale = new Vector2(1.01f, 1.01f);
            _crtWarp.Position = size * -0.005f;
        }
        else
        {
            _crtWarp.Scale = Vector2.One;
            _crtWarp.Position = Vector2.Zero;
        }
    }

    private StyleBoxFlat MakeButtonStyle(Color bg, Color border, Color shadow)
    {
        StyleBoxFlat style = new()
        {
            BgColor = bg,
            BorderColor = border,
            ShadowColor = shadow,
            ShadowSize = 3,
            ShadowOffset = new Vector2(3, 3)
        };
        style.SetBorderWidthAll(3);
        style.SetCornerRadiusAll(7);
        style.SetContentMarginAll(8);
        return style;
    }

    private static StyleBoxFlat MakePillStyle(Color accentColor, bool primary = false)
    {
        // Taxi-cockpit: chamfered-feel ink panel, consistent 2px border, role accent.
        var pill = new StyleBoxFlat
        {
            BgColor = VisualTheme.InkPanel,
            Skew = new Vector2(.10f, 0),
            BorderColor = accentColor * new Color(1, 1, 1, primary ? 0.92f : 0.62f),
            ShadowColor = new Color(0, 0, 0, 0),
            ShadowOffset = new Vector2(0, 0),
            ShadowSize = 0,
            ContentMarginLeft = 14,
            ContentMarginRight = 12,
            ContentMarginTop = 4,
            ContentMarginBottom = 4
        };
        pill.SetBorderWidthAll(2);
        pill.SetCornerRadiusAll(2);
        return pill;
    }

    private StyleBoxFlat MakePanelStyle()
    {
        StyleBoxFlat style = new()
        {
            BgColor = Hex("0b1530"),
            BorderColor = Hex("293d66"),
            ShadowColor = Colors.Black,
            ShadowSize = 8,
            ShadowOffset = new Vector2(8, 8)
        };
        style.SetBorderWidthAll(4);
        style.SetCornerRadiusAll(0);
        style.SetContentMarginAll(22);
        return style;
    }

    private StyleBoxFlat MakeDarkBoxStyle()
    {
        StyleBoxFlat style = new()
        {
            BgColor = new Color(0, 0, 0, 0.48f),
            BorderColor = Hex("15141d")
        };
        style.SetBorderWidthAll(2);
        style.SetCornerRadiusAll(0);
        style.SetContentMarginAll(12);
        return style;
    }

    private string PixelationLabel(int factor)
    {
        return factor switch
        {
            1 => "OFF (NO POST-FX)",
            2 => "2X (SMOOTH)",
            3 => "3X (ARCADE)",
            4 => "4X (RETRO)",
            8 => "8X (CHUNKY)",
            _ => $"{factor}X"
        };
    }

    /// <summary>
    /// A long modal (the settings form) legitimately scrolls, and the stock scrollbar is a
    /// plain grey bar that reads as a layout bug next to the pixel/neon chrome. Theme it.
    /// </summary>
    private void StyleModalScrollbar(ScrollContainer scroll)
    {
        VScrollBar bar = scroll.GetVScrollBar();
        if (bar == null)
            return;

        bar.CustomMinimumSize = new Vector2(6.0f, 0.0f);
        bar.AddThemeStyleboxOverride("scroll", MakeScrollTrackStyle());
        bar.AddThemeStyleboxOverride("scroll_focus", MakeScrollTrackStyle());
        bar.AddThemeStyleboxOverride("grabber", MakeScrollGrabberStyle(Hex("6e5d89")));
        bar.AddThemeStyleboxOverride("grabber_highlight", MakeScrollGrabberStyle(Hex("35e7f2")));
        bar.AddThemeStyleboxOverride("grabber_pressed", MakeScrollGrabberStyle(Hex("ff007f")));
    }

    private static StyleBoxFlat MakeScrollTrackStyle()
    {
        StyleBoxFlat style = new() { BgColor = new Color(0, 0, 0, 0.42f) };
        style.SetBorderWidthAll(0);
        style.SetCornerRadiusAll(0);
        style.SetContentMarginAll(0);
        return style;
    }

    private static StyleBoxFlat MakeScrollGrabberStyle(Color color)
    {
        StyleBoxFlat style = new() { BgColor = color };
        style.SetBorderWidthAll(0);
        style.SetCornerRadiusAll(0);
        style.SetContentMarginAll(0);
        return style;
    }

    private static Color Hex(string hex)
    {
        return Color.FromHtml("#" + hex.TrimStart('#'));
    }
}

internal partial class RetroScanlineOverlay : Control
{
    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        Vector2 size = Size;
        for (float y = 0.0f; y < size.Y; y += 4.0f)
            DrawRect(new Rect2(0.0f, y + 3.0f, size.X, 1.0f), new Color(0, 0, 0, 0.12f));
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized)
            QueueRedraw();
    }
}

internal partial class RetroVignetteOverlay : Control
{
    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        Vector2 size = Size;
        DrawRect(new Rect2(0, 0, size.X, 58), new Color(0, 0, 0, 0.12f));
        DrawRect(new Rect2(0, size.Y - 90, size.X, 90), new Color(0, 0, 0, 0.20f));
        DrawRect(new Rect2(0, 0, 58, size.Y), new Color(0, 0, 0, 0.16f));
        DrawRect(new Rect2(size.X - 58, 0, 58, size.Y), new Color(0, 0, 0, 0.16f));
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized)
            QueueRedraw();
    }
}

internal partial class RetroGridBackground : Control
{
    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        Vector2 size = Size;
        float horizon = size.Y * 0.50f;
        Color lineColor = new(1.0f, 0.0f, 0.50f, 0.24f);

        for (int i = -12; i <= 12; i++)
        {
            float topX = size.X * 0.5f + i * 23.0f;
            float bottomX = size.X * 0.5f + i * 96.0f;
            DrawLine(new Vector2(topX, horizon), new Vector2(bottomX, size.Y), lineColor, 1.0f);
        }

        for (int i = 0; i < 14; i++)
        {
            float t = i / 13.0f;
            float y = Mathf.Lerp(horizon, size.Y, t * t);
            DrawLine(new Vector2(0, y), new Vector2(size.X, y), lineColor, 1.0f);
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized)
            QueueRedraw();
    }
}

internal partial class Slipstream : Control
{
    private float _phase;
    private bool _active;
    private readonly Vector2[] _rays = new Vector2[72];
    private readonly Color[] _colors = new Color[36];
    private static readonly Color Pink = Color.FromHtml("ff5798"), Cyan = Color.FromHtml("69eeff");
    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Pausable;
        SetProcess(false);
    }

    private float _pass;
    internal void PassBy(bool right)
    {
        _pass = right ? 1f : -1f;
        SetProcess(true);
    }

    public void SetActive(bool active)
    {
        if (_active == active) return;
        _active = active;
        _phase = 0;
        SetProcess(active || _pass != 0f);
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        _pass = AccessibilitySettings.ReducedMotion ? 0f : Mathf.MoveToward(_pass, 0, (float)delta * 4.2f);
        if (!_active && _pass == 0f) SetProcess(false);
        _phase = (_phase + (float)delta * 2.7f) % 1;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_pass != 0)
        {
            float t = Mathf.Abs(_pass);
            for (int i = 0; i < 5; i++)
            {
                float x = t * (.06f + i * .025f);
                var tip = Size * new Vector2(_pass > 0 ? 1 - x : x, .38f + i * .073f);
                DrawLine(tip, tip + Size * new Vector2(Mathf.Sign(_pass) * .14f, .04f + i * .02f),
                    new Color(.45f, .96f, 1f, t * .78f), 3, true);
            }
        }
        if (!_active) return;
        var origin = Size * new Vector2(0.5f, 0.44f);
        for (int i = 0; i < 36; i++)
        {
            float t = (_phase + i * 0.618f) % 1;
            var edge = new Vector2(i % 2, (i * 0.387f + 0.17f) % 1);
            Vector2 ray = Size * edge - origin;
            Color tint = i % 3 == 0 ? Colors.White : i % 2 == 0 ? Pink : Cyan;
            tint.A = 0.52f * t;
            Vector2 start = origin + ray * (0.64f + 0.37f * t);
            Vector2 end = start + ray * (0.055f + 0.14f * t);
            _rays[i * 2] = start;
            _rays[i * 2 + 1] = end;
            _colors[i] = tint;
        }
        DrawMultilineColors(_rays, _colors, 2f);
    }
}
