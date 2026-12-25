using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class TaxiMode : Node3D
{
    public enum ObjectiveKind
    {
        Pickup,
        Dropoff,
        Repair
    }

    /// <summary>
    /// The one authoritative UI/world-marker objective for a kart.  Keeping
    /// the target and its presentation colour together prevents the HUD and
    /// the world beacons from disagreeing about the current fare state.
    /// </summary>
    public readonly struct ObjectiveTarget
    {
        public ObjectiveKind Kind { get; }
        public Vector3 WorldPosition { get; }
        public float Distance { get; }
        public Color Color { get; }
        public PickupZone Pickup { get; }

        public ObjectiveTarget(ObjectiveKind kind, Vector3 worldPosition, float distance, Color color, PickupZone pickup = null)
        {
            Kind = kind;
            WorldPosition = worldPosition;
            Distance = distance;
            Color = color;
            Pickup = pickup;
        }
    }

    public enum MatchPhase
    {
        Idle,
        Countdown,
        Active,
        Finished,
        Intermission
    }

    public static TaxiMode Instance { get; private set; }

    public event Action<int, int, int> ScoreboardChanged; // peerId, score, rank
    public event Action<int, Vector3> CheckpointChanged;  // index, position (reused for active destination)
    public event Action<double, bool, int> MatchStateChanged; // timeRemaining, matchActive, winnerPeerId
    public event Action<int> DistrictChanged;
    public event Action<string> AlertBannerRequested;

    [Export] public double MatchDurationSeconds = 180.0;
    [Export] public double CountdownSeconds = 3.0;
    [Export] public int WinningCashTarget = 750;
    [Export] public int EndlessQuotaStep = 250;

    public Vector3 ActiveDestination { get; private set; } = Vector3.Zero;

    private readonly Dictionary<int, int> _scores = new(); // peerId -> cash earned
    private readonly List<PickupZone> _activeZones = new();
    private PickupZone _openingPickupZone;
    private const int MaxActiveCustomers = 5;
    private const double MatchStateHeartbeatSeconds = 0.2;
    private double _matchStateHeartbeat;
    private int _pickupZoneCounter = 0;
    private double _timeRemaining;
    private double _countdownRemaining;
    private bool _matchActive;
    private int _winnerPeerId;
    private MatchPhase _phase = MatchPhase.Idle;
    private bool _endlessRunActive;
    private int _shiftNumber = 1;
    private int _currentCashQuota;
    private int _totalRunCash;
    private int _lastShiftCash;

    private readonly Dictionary<int, Vector3> _playerDestinations = new();
    private readonly Dictionary<int, Area3D> _playerDropoffAreas = new();
    private readonly Dictionary<int, Kart> _settlingDropoffs = new();
    private readonly Dictionary<int, float> _dropoffSettleSeconds = new();
    private readonly List<WeaponPickup> _activeWeaponPickups = new();
    private readonly List<BumperCrate> _activeBumperCrates = new();
    private readonly List<EndlessRoadHazard> _activeDistrictRamps = new();
    private readonly List<BountyCrate> _activeBounties = new();
    private const float DropoffSettleDuration = 0.5f;
    public const float DropoffSettleSpeed = 2.2f;

    // Stage 01 & Stage 03 telemetry / progression bookmarks
    private int _nearFaresRun;
    private int _modFaresRun;
    private int _farFaresRun;
    private int _cleanVipRun;
    private int _styleTipsRun;
    private int _highestSingleFareRun;
    private int _bountiesCollectedRun;
    private int _rivalsWreckedRun;
    private int _cratesBrokenRun;
    private int _clearedShiftsRun;
    private int _scannerBonusScrapRun;
    private int _extraBonusScrapRun;
    private int _extraBonusXpRun;
    private int _interceptorsWreckedRun;
    private readonly int[] _districtFaresRun = new int[DistrictRules.DistrictCount];
    private readonly int[] _bankedDistrictFares = new int[DistrictRules.DistrictCount];
    private int _bankedNearFares;
    private int _bankedModFares;
    private int _bankedFarFares;
    private int _bankedCleanVips;
    private int _bankedClearedShifts;
    private int _bankedBounties;
    private int _bankedCrates;
    private int _bankedRivalsWrecked;
    private int _bankedScannerScrap;
    private int _bankedExtraScrap;
    private int _bankedExtraXp;
    private int _bankedInterceptorsWrecked;
    // Achievement telemetry (solo/local player only, in-memory).
    private int _whiteGloveVipRun;
    private bool _paidRepairUsedRun;
    private int _shiftStyleTips;
    private int _shiftRivalWrecksNoRocket;
    private bool _rocketFiredThisShift;
    private int _shiftSideFlakHits;
    private bool _speedDemonEarnedRun;
    private double _fareSeconds = -1.0;
    private readonly int[] _masteryByCab = new int[CabPerkRules.VehicleCount];
    private Node3D _dropoffVisual;
    private StandardMaterial3D _dropoffMaterial;
    private float _dropoffAlpha;
    private readonly bool[] _cachedPermits = { true, false, false, false };
    private float _interceptorCooldown;

    public ProgressionRules.RunProgressionSummary LastProgressionSummary { get; private set; }
    public int RivalsWreckedRun => _rivalsWreckedRun;
    public int FaresDeliveredRun => _nearFaresRun + _modFaresRun + _farFaresRun;
    public int StyleTipsRun => _styleTipsRun;
    public int CurrentPlayerDistrict { get; private set; }
    public float CityHeat { get; private set; }
    public int InterceptorsWreckedRun => _interceptorsWreckedRun;

    public bool HasLocalPermitForDistrict(int districtIndex)
        => districtIndex <= 0 || (districtIndex < _cachedPermits.Length && _cachedPermits[districtIndex]);

    internal int MasteryForCab(int option)
        => Math.Max(1, _masteryByCab[Math.Clamp(option, 0, _masteryByCab.Length - 1)]);

    public void RefreshPermitCache()
    {
        // Mastery and permits change between shifts. Keep every fare on the
        // same rates as the quoted base without disk access during settlement.
        var records = RunRecordManager.Load();
        for (int i = 0; i < _masteryByCab.Length; i++)
            _masteryByCab[i] = CabPerkRules.ComputeMasteryLevel(records.CabMasteryXp[i]);
        for (int i = 0; i < DistrictRules.DistrictCount; i++)
            _cachedPermits[i] = RunRecordManager.HasPermitForDistrict(records, i);
    }

    public bool IsHeatActive()
        => _shiftNumber >= 3 || (CurrentPlayerDistrict == (int)DistrictRules.DistrictId.Ringway && HasLocalPermitForDistrict(3));

    public void AddCityHeat(float amount)
    {
        if (amount <= 0.0f || _phase != MatchPhase.Active || !IsHeatActive())
            return;

        CityHeat = Mathf.Clamp(CityHeat + amount, 0.0f, 100.0f);
        TryTriggerInterceptor();
    }

    private void TryTriggerInterceptor()
    {
        if (CityHeat < 100.0f || _interceptorCooldown > 0.0f || GameManager.Instance == null || GameManager.Instance.HasActiveInterceptor)
            return;

        Kart localKart = GameManager.Instance.GetKart(1);
        Vector3 nearPos = localKart != null && GodotObject.IsInstanceValid(localKart) ? localKart.GlobalPosition : Vector3.Zero;
        if (GameManager.Instance.SpawnMetroInterceptor(nearPos))
        {
            AudioManager.Instance?.PlayLocal(AudioManager.Cue.Warning);
            AlertBannerRequested?.Invoke("LOCKDOWN INTERCEPTOR INBOUND!");
        }
    }

    public override void _Ready()
    {
        if (Instance != null && Instance != this)
        {
            QueueFree();
            return;
        }

        Instance = this;
        _timeRemaining = MatchDurationSeconds;
        PublishLocalEvents();
    }

    public override void _ExitTree()
    {
        if (Instance == this)
            Instance = null;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!Multiplayer.IsServer())
            return;

        if (_phase == MatchPhase.Countdown)
        {
            _countdownRemaining = Math.Max(0.0, _countdownRemaining - delta);
            if (_countdownRemaining <= 0.0)
                BeginActiveMatch();
            else
                BroadcastMatchStateIfDue(delta);
            return;
        }

        if (_phase != MatchPhase.Active)
            return;

        float dt = (float)delta;
        UpdateDistrictAndHeat(dt);
        // Only active, unpaused physics ticks count towards the express fare.
        if (_fareSeconds >= 0) _fareSeconds += delta;
        UpdateDropoffSettles(dt);
        // A last-tick delivery can finish the match or open the pit stop.
        // Don't time it out as a second result in the same physics tick.
        if (_phase != MatchPhase.Active) return;

        _timeRemaining = Math.Max(0.0, _timeRemaining - delta);
        if (_timeRemaining <= 0.0)
        {
            if (_endlessRunActive)
                EndEndlessRun();
            else
                EndMatch(FindLeader());
        }
        else
            BroadcastMatchStateIfDue(delta);
    }

    private static int DriverDistrict(int fallback)
    {
        Kart kart = GameManager.Instance?.GetKart(1);
        TrackBuilder map = TrackBuilder.Instance;
        if (kart == null || map == null) return fallback;
        Vector3 pos = kart.GlobalPosition;
        return (int)DistrictRules.Classify(pos.X, pos.Z, map.MaxHalfX, map.MaxHalfZ);
    }

    private void UpdateDistrictAndHeat(float dt)
    {
        int district = DriverDistrict(CurrentPlayerDistrict);
        if (district != CurrentPlayerDistrict)
        {
            CurrentPlayerDistrict = district;
            DistrictChanged?.Invoke(district);
        }

        _interceptorCooldown = Mathf.Max(0.0f, _interceptorCooldown - dt);
        bool hasInterceptor = GameManager.Instance?.HasActiveInterceptor ?? false;
        if (CityHeat >= 100.0f && _interceptorCooldown <= 0.0f && !hasInterceptor && IsHeatActive())
            TryTriggerInterceptor();
        else if (!hasInterceptor && CityHeat > 0.0f)
            CityHeat = Mathf.Max(0.0f, CityHeat - DistrictRules.HeatDecayPerSec * dt);
    }

    public override void _Process(double delta)
    {
        UpdateDropoffMarkerVisuals();
    }

    public void StartEndlessRun()
    {
        if (!Multiplayer.IsServer())
            return;

        _endlessRunActive = true;
        _shiftNumber = 1;
        _currentCashQuota = WinningCashTarget;
        _totalRunCash = 0;
        _lastShiftCash = 0;
        ResetRunTelemetry();
        StartMatch();
    }

    public void ContinueEndlessRun()
    {
        if (!Multiplayer.IsServer() || !_endlessRunActive || _phase != MatchPhase.Intermission)
            return;

        _shiftNumber++;
        _currentCashQuota = WinningCashTarget + ((_shiftNumber - 1) * EndlessQuotaStep);
        ResetShiftAchievementTelemetry();
        StartMatch();
    }

    public void StartMatch()
    {
        if (!Multiplayer.IsServer())
            return;

        DailySetPaid = false;
        RefreshPermitCache();
        // Spawning on the coast is not a district crossing. Keep the opening
        // pickup visible and use its district rules from the very first tick.
        CurrentPlayerDistrict = DriverDistrict(0);
        CityHeat = 0.0f;
        _interceptorCooldown = 0.0f;
        _scores.Clear();
        ClearDropoffAreas();
        ClearPickupZones();
        ClearBountyCrates();

        foreach (int peerId in GetMatchPlayerIds())
            _scores[peerId] = 0;

        _timeRemaining = MatchDurationSeconds;
        _countdownRemaining = Math.Max(0.0, CountdownSeconds);
        _winnerPeerId = 0;
        _matchActive = false;
        _phase = _countdownRemaining > 0.0 ? MatchPhase.Countdown : MatchPhase.Active;

        ClearWeaponPickups();
        SpawnPickupZones();
        SpawnWeaponPickups();
        ApplyShiftAtmosphere(_shiftNumber);
        GameManager.Instance?.SetAllKartControlsEnabled(_phase == MatchPhase.Active);
        BroadcastFullState();

        if (_phase == MatchPhase.Active)
            BeginActiveMatch();
    }

    public void ResetMatch()
    {
        _matchActive = false;
        _phase = MatchPhase.Idle;
        _winnerPeerId = 0;
        _timeRemaining = MatchDurationSeconds;
        _countdownRemaining = 0.0;
        _endlessRunActive = false;
        _shiftNumber = 1;
        _currentCashQuota = WinningCashTarget;
        _totalRunCash = 0;
        _lastShiftCash = 0;
        CurrentPlayerDistrict = 0;
        CityHeat = 0.0f;
        _interceptorCooldown = 0.0f;
        ResetRunTelemetry();
        ApplyShiftAtmosphere(1);
        _scores.Clear();
        ClearDropoffAreas();
        ClearPickupZones();
        ClearWeaponPickups();
        ClearBountyCrates();
        GameManager.Instance?.SetAllKartControlsEnabled(true);
        PublishLocalEvents();
    }

    private void BeginActiveMatch()
    {
        _countdownRemaining = 0.0;
        _matchActive = true;
        _phase = MatchPhase.Active;
        GameManager.Instance?.SetAllKartControlsEnabled(true);
        BroadcastFullState();
    }

    public void RegisterPlayer(int peerId)
    {
        if (!Multiplayer.IsServer())
            return;

        if (!_scores.ContainsKey(peerId))
            _scores[peerId] = 0;

        BroadcastFullState();
    }

    public void RemovePlayer(int peerId)
    {
        if (!Multiplayer.IsServer())
            return;

        _scores.Remove(peerId);
        _playerDestinations.Remove(peerId);
        _settlingDropoffs.Remove(peerId);
        _dropoffSettleSeconds.Remove(peerId);
        if (_playerDropoffAreas.TryGetValue(peerId, out Area3D area) && IsInstanceValid(area))
        {
            area.QueueFree();
        }
        _playerDropoffAreas.Remove(peerId);
        if (IsLocalPlayer(peerId))
        {
            _dropoffVisual = null;
            _dropoffMaterial = null;
        }

        BroadcastFullState();
    }

    public void SyncToPeer(int peerId)
    {
        if (!Multiplayer.IsServer())
            return;

        if (peerId == Multiplayer.GetUniqueId())
            return;

        int[] peerIds = _scores.Keys.OrderBy(id => id).ToArray();
        int[] scores = peerIds.Select(id => _scores[id]).ToArray();
        
        // Sync active destination if any
        Vector3 dest = _playerDestinations.TryGetValue(peerId, out Vector3 value) ? value : Vector3.Zero;

        RpcId(peerId, nameof(SyncFullStateRpc), _timeRemaining, _matchActive, _winnerPeerId, (int)_phase, _countdownRemaining, dest, peerIds, scores);
    }

    public IReadOnlyDictionary<int, int> Scores => _scores;
    public bool MatchActive => _matchActive;
    public double TimeRemaining => _timeRemaining;
    public double CountdownRemaining => _countdownRemaining;
    public MatchPhase Phase => _phase;
    public int WinnerPeerId => _winnerPeerId;
    public bool EndlessRunActive => _endlessRunActive;
    public LootRollRules.DropOutcome LastGoldenDrop { get; private set; }
    public int ShiftNumber => _shiftNumber;
    public int CurrentCashQuota => _endlessRunActive ? _currentCashQuota : WinningCashTarget;
    public int TotalRunCash => _totalRunCash;
    public int LastShiftCash => _lastShiftCash;

    public int GetPhaseValue() => (int)_phase;
    public int GetWinnerPeerId() => _winnerPeerId;
    public int GetShiftNumber() => _shiftNumber;
    public int GetCurrentCashQuota() => CurrentCashQuota;
    public int GetTotalRunCash() => _totalRunCash;

    public bool TryGetObjectiveForKart(Kart kart, out ObjectiveTarget target)
    {
        target = default;
        if (kart == null || !GodotObject.IsInstanceValid(kart))
            return false;

        int peerId = kart.OwnerPeerId;
        if (kart.ActivePassenger.HasValue)
        {
            Vector3 destination = GetPlayerDestination(peerId);
            if (destination == Vector3.Zero)
                destination = ActiveDestination;
            if (destination == Vector3.Zero)
                return false;

            target = new ObjectiveTarget(
                ObjectiveKind.Dropoff,
                destination,
                kart.GlobalPosition.DistanceTo(destination),
                FareColor(kart.ActivePassenger.Value.Wealth, kart.ActivePassenger.Value.IsGolden));
            return true;
        }

        int health = GameManager.Instance?.GetPlayerHealth(peerId) ?? 100;
        bool hasRadar = GameManager.Instance != null && GameManager.Instance.HasFareRadar(peerId);
        PickupZone bestZone = null;
        float bestScore = float.MinValue;
        float bestDistance = float.MaxValue;
        bool blockedByDamage = false;

        foreach (PickupZone zone in _activeZones)
        {
            if (!GodotObject.IsInstanceValid(zone) || zone.IsQueuedForDeletion())
                continue;
            if (health < 100 - zone.MaxAcceptableDamage)
            {
                blockedByDamage = true;
                continue;
            }

            float distance = kart.GlobalPosition.DistanceTo(zone.GlobalPosition);
            float score = -distance;
            if (hasRadar)
            {
                if (zone.Archetype == GameManager.CustomerArchetype.VIP) score += 250.0f;
                if (zone.Wealth == GameManager.CustomerWealth.High) score += 180.0f;
            }

            if (score > bestScore)
            {
                bestZone = zone;
                bestScore = score;
                bestDistance = distance;
            }
        }

        if (bestZone == null)
        {
            if (!blockedByDamage)
                return false;
            RepairShop nearestShop = TrackBuilder.Instance?.GetNearestRepairShop(kart.GlobalPosition);
            if (nearestShop != null && GodotObject.IsInstanceValid(nearestShop))
            {
                target = new ObjectiveTarget(
                    ObjectiveKind.Repair,
                    nearestShop.GlobalPosition,
                    kart.GlobalPosition.DistanceTo(nearestShop.GlobalPosition),
                    new Color(0.0f, 0.92f, 1.0f, 1.0f));
                return true;
            }
            return false;
        }

        target = new ObjectiveTarget(ObjectiveKind.Pickup, bestZone.GlobalPosition, bestDistance, FareColor(bestZone.Wealth, bestZone.IsGolden), bestZone);
        return true;
    }

    public static Color FareColor(GameManager.CustomerWealth wealth, bool golden)
        => golden ? new Color(1.0f, 0.9f, 0.22f) : WealthColor(wealth);

    public static Color WealthColor(GameManager.CustomerWealth wealth)
    {
        return wealth switch
        {
            GameManager.CustomerWealth.Medium => new Color(0.10f, 0.86f, 0.95f, 1.0f),
            GameManager.CustomerWealth.High => new Color(0.93f, 0.16f, 0.50f, 1.0f),
            _ => new Color(0.96f, 0.72f, 0.18f, 1.0f)
        };
    }

    public void SpawnWeaponPickups()
    {
        if (TrackBuilder.Instance == null) return;

        ClearWeaponPickups();
        var intersections = TrackBuilder.Instance.IntersectionPositions;
        int count = 0;
        bool ringwayPermit = HasLocalPermitForDistrict((int)DistrictRules.DistrictId.Ringway);
        bool docksPermit = HasLocalPermitForDistrict((int)DistrictRules.DistrictId.Docks);
        int extraRingwayRockets = 0;

        foreach (var pos in intersections)
        {
            if (IsStopOccupied(pos)) continue;
            int district = (int)DistrictRules.Classify(pos.X, pos.Z, TrackBuilder.Instance.MaxHalfX, TrackBuilder.Instance.MaxHalfZ);
            bool spawnBaseline = pos.Length() > 55.0f && count < 6;
            bool spawnRingwayExtra = !spawnBaseline && ringwayPermit && district == (int)DistrictRules.DistrictId.Ringway && extraRingwayRockets < 2;
            if (spawnBaseline || spawnRingwayExtra)
            {
                var weapon = new WeaponPickup
                {
                    Name = $"WeaponPickup_{count + extraRingwayRockets}",
                    WeaponType = (spawnRingwayExtra || count % 2 == 0) ? GameManager.WeaponClass.Rocket : GameManager.WeaponClass.Assault,
                    Position = pos + Vector3.Up * 0.1f
                };
                AddChild(weapon);
                _activeWeaponPickups.Add(weapon);
                if (spawnBaseline) count++;
                else extraRingwayRockets++;
            }
        }

        int crateCount = 0;
        int docksRamps = 0;
        foreach (var pos in intersections)
        {
            if (IsStopOccupied(pos)) continue;
            int district = (int)DistrictRules.Classify(pos.X, pos.Z, TrackBuilder.Instance.MaxHalfX, TrackBuilder.Instance.MaxHalfZ);
            bool docksExtraCrate = docksPermit && district == (int)DistrictRules.DistrictId.Docks && crateCount < 6;
            if (crateCount >= 4 && !docksExtraCrate)
                continue;
            if (pos.Length() < 90.0f && !docksExtraCrate)
                continue;

            RepairShop nearShop = TrackBuilder.Instance.GetNearestRepairShop(pos);
            if (nearShop != null && nearShop.GlobalPosition.DistanceTo(pos) < 12.0f)
                continue;

            var crate = new BumperCrate
            {
                Name = $"BumperCrate_{crateCount}",
                Position = pos + Vector3.Up * 0.1f
            };
            AddChild(crate);
            _activeBumperCrates.Add(crate);
            crateCount++;

            if (docksPermit && district == (int)DistrictRules.DistrictId.Docks && docksRamps < 2)
            {
                var ramp = new EndlessRoadHazard { Name = $"DocksRamp_{docksRamps}" };
                ramp.Configure(EndlessRoadHazard.HazardKind.Ramp);
                AddChild(ramp);
                ramp.Position = pos + new Vector3(3.2f, 0.02f, 0.0f);
                _activeDistrictRamps.Add(ramp);
                docksRamps++;
            }
        }
    }

    public void ClearWeaponPickups()
    {
        foreach (var w in _activeWeaponPickups)
        {
            if (IsInstanceValid(w))
                w.QueueFree();
        }
        _activeWeaponPickups.Clear();

        foreach (var c in _activeBumperCrates)
        {
            if (IsInstanceValid(c))
                c.QueueFree();
        }
        _activeBumperCrates.Clear();

        foreach (var r in _activeDistrictRamps)
        {
            if (IsInstanceValid(r))
                r.QueueFree();
        }
        _activeDistrictRamps.Clear();
    }

    public void ClearBountyCrates()
    {
        foreach (var b in _activeBounties)
        {
            if (IsInstanceValid(b))
                b.QueueFree();
        }
        _activeBounties.Clear();
    }

    public void ApplyShiftAtmosphere(int shift)
    {
        var scene = GetParent()?.GetParent();
        scene?.GetNodeOrNull<CameraRainVfx>("Camera3D/CameraRainVfx")?.SetRain(shift == 3);
        int atmosphere = Mathf.Clamp(shift - 1, 0, 3);
        TrackBuilder.Instance?.SetFacadeAtmosphere(atmosphere);
        if (scene?.GetNodeOrNull<WorldEnvironment>("RaceWorldEnvironment")?.Environment is { } world)
        {
            if (world.Sky?.SkyMaterial is ShaderMaterial sky)
                sky.SetShaderParameter("atmosphere", atmosphere);
            ApplyAtmosphereLook(world, atmosphere);
        }
        if (scene?.GetNodeOrNull<Camera3D>("Camera3D")?.GetNodeOrNull<MeshInstance3D>("MeshInstance3D")?.MaterialOverride is ShaderMaterial grade)
            ApplyAtmosphereGrade(grade, atmosphere);
        var dirLight = FindFirstDirectionalLight(GetTree()?.Root);
        if (dirLight == null) return;

        if (shift <= 1)
        {
            // Shift 1: Neon Dusk
            dirLight.LightColor = new Color(1.0f, 0.70f, 0.50f);
            dirLight.LightEnergy = 0.76f;
        }
        else if (shift == 2)
        {
            // Shift 2: Midnight Neon
            dirLight.LightColor = new Color(0.36f, 0.48f, 1.0f);
            dirLight.LightEnergy = 0.56f;
        }
        else if (shift == 3)
        {
            // Shift 3: Midnight Rain
            dirLight.LightColor = new Color(0.36f, 0.47f, 0.62f);
            dirLight.LightEnergy = 0.38f;
        }
        else
        {
            // Shift 4+: Red Alert Lockdown
            dirLight.LightColor = new Color(1.0f, 0.18f, 0.27f);
            dirLight.LightEnergy = 0.70f;
        }
    }

    private static void ApplyAtmosphereLook(Godot.Environment world, int atmosphere)
    {
        // Each shift gets its own exposure and fog palette so the same city reads
        // as a slow descent from rose dusk into indigo midnight, rain, and alert.
        world.AmbientLightColor = atmosphere switch
        {
            1 => new Color(0.20f, 0.26f, 0.56f),
            2 => new Color(0.24f, 0.30f, 0.44f),
            3 => new Color(0.44f, 0.18f, 0.24f),
            _ => new Color(0.46f, 0.38f, 0.52f),
        };
        world.AmbientLightEnergy = atmosphere switch { 1 => 0.48f, 2 => 0.44f, 3 => 0.50f, _ => 0.54f };
        world.FogLightColor = atmosphere switch
        {
            1 => new Color(0.10f, 0.15f, 0.34f),
            2 => new Color(0.16f, 0.22f, 0.34f),
            3 => new Color(0.34f, 0.10f, 0.18f),
            _ => new Color(0.52f, 0.30f, 0.34f),
        };
        // The Vancouver open world spans 2.7 km; scale the same authored fog
        // look to the map depth so distant streets and skyline remain visible.
        float fogScale = TrackBuilder.Instance?.UseVancouverMap == true ? 0.12f : 1f;
        world.FogDensity = atmosphere switch { 1 => 0.0038f, 2 => 0.0058f, 3 => 0.0044f, _ => 0.0028f } * fogScale;
        world.FogSkyAffect = atmosphere == 0 ? 0.010f : 0.014f;
        world.TonemapExposure = atmosphere switch { 1 => 0.96f, 2 => 0.92f, 3 => 0.98f, _ => 1.00f };
        world.GlowIntensity = atmosphere switch { 1 => 0.84f, 2 => 0.76f, 3 => 0.90f, _ => 0.74f };
        world.GlowStrength = atmosphere == 2 ? 0.84f : (atmosphere == 3 ? 0.90f : 0.88f);
        world.GlowBloom = atmosphere switch { 1 => 0.18f, 2 => 0.16f, 3 => 0.20f, _ => 0.14f };
    }

    private static void ApplyAtmosphereGrade(ShaderMaterial grade, int atmosphere)
    {
        grade.SetShaderParameter("saturation", atmosphere switch { 1 => 1.06f, 2 => 0.96f, 3 => 1.08f, _ => 1.06f });
        grade.SetShaderParameter("contrast", atmosphere == 1 ? 1.05f : (atmosphere == 3 ? 1.06f : 1.04f));
        grade.SetShaderParameter("shadow_tint", atmosphere switch
        {
            1 => new Vector3(0.10f, 0.14f, 0.36f),
            2 => new Vector3(0.12f, 0.16f, 0.28f),
            3 => new Vector3(0.24f, 0.08f, 0.18f),
            _ => new Vector3(0.22f, 0.14f, 0.32f),
        });
        grade.SetShaderParameter("shadow_tint_strength", atmosphere is 1 or 3 ? 0.12f : (atmosphere == 2 ? 0.10f : 0.10f));
        grade.SetShaderParameter("haze_color", atmosphere switch
        {
            1 => new Vector3(0.08f, 0.12f, 0.30f),
            2 => new Vector3(0.16f, 0.20f, 0.30f),
            3 => new Vector3(0.30f, 0.08f, 0.16f),
            _ => new Vector3(0.40f, 0.20f, 0.30f),
        });
        grade.SetShaderParameter("haze_strength", atmosphere switch { 1 => 0.48f, 2 => 0.58f, 3 => 0.46f, _ => 0.40f });
        grade.SetShaderParameter("haze_desaturate", atmosphere switch { 1 => 0.42f, 2 => 0.48f, 3 => 0.38f, _ => 0.34f });
        grade.SetShaderParameter("shadow_lift", atmosphere is 1 or 3 ? 0.28f : (atmosphere == 2 ? 0.30f : 0.26f));
        grade.SetShaderParameter("shadow_lift_color", atmosphere == 3 ? new Vector3(0.08f, 0.04f, 0.12f) : (atmosphere == 1 ? new Vector3(0.05f, 0.06f, 0.18f) : new Vector3(0.07f, 0.05f, 0.16f)));
        grade.SetShaderParameter("highlight_rolloff", atmosphere == 1 ? 0.50f : 0.46f);
        grade.SetShaderParameter("highlight_desaturate", atmosphere == 2 ? 0.28f : 0.22f);
        grade.SetShaderParameter("vignette_strength", atmosphere switch { 1 => 0.26f, 2 => 0.28f, 3 => 0.28f, _ => 0.24f });
    }

    private static DirectionalLight3D FindFirstDirectionalLight(Node node)
    {
        if (node == null)
            return null;

        if (node is DirectionalLight3D light)
            return light;

        foreach (Node child in node.GetChildren())
        {
            DirectionalLight3D found = FindFirstDirectionalLight(child);
            if (found != null)
                return found;
        }

        return null;
    }

    private void SpawnPickupZones()
    {
        if (TrackBuilder.Instance == null)
        {
            GD.PushWarning("TaxiMode: TrackBuilder.Instance is null, cannot spawn pickup zones!");
            return;
        }

        _activeZones.RemoveAll(z => !IsInstanceValid(z) || z.IsQueuedForDeletion());

        int spawned = 0;
        while (_activeZones.Count < MaxActiveCustomers)
        {
            if (!SpawnSinglePickupZone(opening: !Multiplayer.HasMultiplayerPeer() || Multiplayer.MultiplayerPeer is OfflineMultiplayerPeer))
                break;
            spawned++;
        }

        GD.Print($"TaxiMode: Initialized {spawned} pickup zones. Total active: {_activeZones.Count}");
    }

    private bool SpawnSinglePickupZone(bool opening = false)
    {
        var intersections = TrackBuilder.Instance.IntersectionPositions;
        if (intersections.Count == 0) return false;

        var available = new System.Collections.Generic.List<Vector3>();
        foreach (Vector3 pos in intersections)
        {
            if (pos.Length() < 35.0f) continue;

            if (IsStopOccupied(pos)) continue;
            available.Add(pos);
        }

        if (available.Count == 0) return false;

        // Give a fresh solo shift a visible first fare on the opening straight.
        // Keep respawns and multiplayer random and avoid a U-turn at launch.
        Vector3 openingStart = opening ? TrackBuilder.Instance.GetCoastalStart().Origin : Vector3.Zero;
        if (opening && available.Count > 1)
            available.RemoveAll(p => Mathf.Abs(p.X - openingStart.X) < .1f && p.Z < openingStart.Z);
        Vector3 spawnPos = available[GD.RandRange(0, available.Count - 1)];
        bool isOpeningFare = opening && _activeZones.Count == 0 && TrackBuilder.Instance != null;
        if (isOpeningFare)
        {
            Transform3D startTransform = TrackBuilder.Instance.GetCoastalStart();
            Vector3 start = openingStart;
            Vector3 forward = startTransform.Basis.Z;
            forward.Y = 0.0f;
            if (forward.LengthSquared() > 0.0001f)
            {
                forward = forward.Normalized();
                Vector3 right = Vector3.Up.Cross(forward).Normalized();
                const float minForward = 12.0f;
                const float maxLateral = 12.0f;
                float bestForward = float.MaxValue;
                float bestForwardAny = float.MaxValue;
                Vector3 bestCorridor = spawnPos;
                Vector3 bestAnyForward = spawnPos;
                bool foundCorridor = false;
                bool foundForward = false;
                foreach (Vector3 point in available)
                {
                    Vector3 delta = point - start;
                    delta.Y = 0.0f;
                    float forwardOffset = delta.Dot(forward);
                    if (forwardOffset <= 0.0f)
                        continue;
                    float lateral = Mathf.Abs(delta.Dot(right));
                    if (forwardOffset >= minForward && lateral <= maxLateral && forwardOffset < bestForward)
                    {
                        bestForward = forwardOffset;
                        bestCorridor = point;
                        foundCorridor = true;
                    }
                    if (forwardOffset < bestForwardAny)
                    {
                        bestForwardAny = forwardOffset;
                        bestAnyForward = point;
                        foundForward = true;
                    }
                }

                if (foundCorridor)
                    spawnPos = bestCorridor;
                else if (foundForward)
                    spawnPos = bestAnyForward;
            }
        }
        else if (opening && _openingPickupZone != null && IsInstanceValid(_openingPickupZone)
            && !_openingPickupZone.IsQueuedForDeletion())
        {
            // Keep later opening-straight fares outside the reserved opener's
            // radius so the player's nearest-target HUD actually points at it.
            float openingDistance = openingStart.DistanceTo(_openingPickupZone.GlobalPosition);
            var farther = available.FindAll(p => p.DistanceTo(openingStart) >= openingDistance + 16.0f);
            if (farther.Count > 0)
            {
                available = farther;
                spawnPos = available[GD.RandRange(0, available.Count - 1)];
            }
        }
        int district = TrackBuilder.Instance != null
            ? (int)DistrictRules.Classify(spawnPos.X, spawnPos.Z, TrackBuilder.Instance.MaxHalfX, TrackBuilder.Instance.MaxHalfZ)
            : 0;
        bool hasPermit = HasLocalPermitForDistrict(district);

        float dist = spawnPos.Length();
        GameManager.CustomerDistance customerDist;
        GameManager.CustomerWealth customerWealth;
        int maxDmg;
        int groupSize = GD.RandRange(1, 3);
        float loadTime = 1.0f + groupSize * 0.5f;

        if (dist < 90.0f)
        {
            customerDist = GameManager.CustomerDistance.Near;
            customerWealth = GameManager.CustomerWealth.Low;
            maxDmg = 80;
        }
        else if (dist < 185.0f)
        {
            customerDist = GameManager.CustomerDistance.Moderate;
            customerWealth = GameManager.CustomerWealth.Medium;
            maxDmg = 50;
        }
        else
        {
            customerDist = GameManager.CustomerDistance.Far;
            customerWealth = GameManager.CustomerWealth.High;
            maxDmg = 30;
        }

        if (hasPermit && district == (int)DistrictRules.DistrictId.Ringway && customerWealth < GameManager.CustomerWealth.High)
        {
            customerWealth = GameManager.CustomerWealth.High;
            customerDist = GameManager.CustomerDistance.Far;
            maxDmg = 35;
        }
        else if (!hasPermit && district > 0 && customerWealth == GameManager.CustomerWealth.High)
        {
            customerWealth = GameManager.CustomerWealth.Medium;
        }

        GameManager.CustomerArchetype archetype = GameManager.CustomerArchetype.Standard;
        float archetypeRoll = (float)GD.RandRange(0.0, 1.0);
        float vipThreshold = hasPermit && district == (int)DistrictRules.DistrictId.Harbor ? 0.55f : 0.25f;
        if (customerWealth == GameManager.CustomerWealth.High || archetypeRoll < vipThreshold)
        {
            archetype = GameManager.CustomerArchetype.VIP;
            maxDmg = 25;
            loadTime = 2.0f;
        }
        else if (archetypeRoll < 0.55f)
        {
            archetype = GameManager.CustomerArchetype.ThrillSeeker;
            maxDmg = 70;
            loadTime = 1.0f;
        }
        else if (groupSize >= 2 || archetypeRoll < 0.80f)
        {
            archetype = GameManager.CustomerArchetype.Commuter;
            groupSize = Math.Max(2, groupSize);
            loadTime = 2.5f;
        }

        var newZone = new PickupZone
        {
            Name = $"PickupZone_{_pickupZoneCounter++}",
            IsGolden = _endlessRunActive && _shiftNumber >= 2
                && (!Multiplayer.HasMultiplayerPeer() || Multiplayer.MultiplayerPeer is OfflineMultiplayerPeer)
                && GD.Randf() < LootRollRules.GoldenFareChance,
            Distance = customerDist,
            Wealth = customerWealth,
            Archetype = archetype,
            MaxAcceptableDamage = maxDmg,
            GroupSize = groupSize,
            LoadTime = loadTime,
            DistrictIndex = district,
            RequiresPermitBadge = !hasPermit && district > 0,
            Position = spawnPos + Vector3.Up * 0.1f
        };

        AddChild(newZone);
        _activeZones.Add(newZone);
        if (isOpeningFare)
            _openingPickupZone = newZone;
        return true;
    }

    private void ClearPickupZones()
    {
        _openingPickupZone = null;
        foreach (var zone in _activeZones)
        {
            if (IsInstanceValid(zone))
                zone.QueueFree();
        }
        _activeZones.Clear();
    }

    private void ClearDropoffAreas()
    {
        foreach (var area in _playerDropoffAreas.Values)
        {
            if (IsInstanceValid(area))
                area.QueueFree();
        }
        _playerDropoffAreas.Clear();
        _dropoffVisual = null;
        _dropoffMaterial = null;
        _playerDestinations.Clear();
        _settlingDropoffs.Clear();
        _dropoffSettleSeconds.Clear();
        ActiveDestination = Vector3.Zero;
    }

    private void UpdateDropoffMarkerVisuals()
    {
        if (!IsInstanceValid(_dropoffVisual)) return;
        int peer = Multiplayer.HasMultiplayerPeer() ? Multiplayer.GetUniqueId() : 1;
        Kart kart = GameManager.Instance?.GetKart(peer);
        bool show = IsInstanceValid(kart) && kart.ActivePassenger.HasValue
            && GetPlayerDestination(peer).DistanceSquaredTo(_dropoffVisual.GlobalPosition) < 0.01f;
        if (_dropoffVisual.Visible != show) _dropoffVisual.Visible = show;
        if (!show) return;

        // The ring and all four brackets share a material. Update it only on
        // entering or leaving one of the two approach bands.
        float d2 = kart.GlobalPosition.DistanceSquaredTo(_dropoffVisual.GlobalPosition);
        float alpha = d2 <= 36f ? 0.12f : d2 <= 100f ? 0.18f : 0.30f;
        if (_dropoffAlpha == alpha) return;
        _dropoffAlpha = alpha;
        Color color = _dropoffMaterial.AlbedoColor;
        _dropoffMaterial.AlbedoColor = new Color(color, alpha);
        _dropoffMaterial.Emission = new Color(color, 1f) * (0.25f + alpha);
    }

    // Called by PickupZone when a player successfully boards a passenger
    public void OnPassengerBoarded(int peerId, GameManager.CustomerData customer)
    {
        if (!Multiplayer.IsServer() || _phase != MatchPhase.Active)
            return;

        if (peerId == 1) _fareSeconds = 0.0;

        // Choose a random intersection for drop-off destination
        Vector3 dest = PickRandomDestination(peerId, customer.Distance);
        _playerDestinations[peerId] = dest;

        // Create Drop-off Beacon at destination
        SpawnDropoffBeacon(peerId, dest, FareColor(customer.Wealth, customer.IsGolden));

        NotifyDestination(peerId, dest);

        GD.Print($"TaxiMode: Peer {peerId} boarded passenger group of {customer.GroupSize}. Destination selected at {dest}");

        // Cleanup destroyed zones and spawn a new one to maintain the pool
        RefillPickupZones();
    }

    public void RefillPickupZones()
    {
        if (!Multiplayer.IsServer() || _phase != MatchPhase.Active)
            return;

        _activeZones.RemoveAll(z => !IsInstanceValid(z) || z.IsQueuedForDeletion());
        if (_openingPickupZone != null && (!_activeZones.Contains(_openingPickupZone) || !IsInstanceValid(_openingPickupZone) || _openingPickupZone.IsQueuedForDeletion()))
            _openingPickupZone = null;
        while (_activeZones.Count < MaxActiveCustomers)
        {
            if (!SpawnSinglePickupZone())
                break;
        }
    }

    private Vector3 PickRandomDestination(int peerId, GameManager.CustomerDistance distanceType)
    {
        if (TrackBuilder.Instance == null || TrackBuilder.Instance.IntersectionPositions.Count == 0)
            return new Vector3(0, 0.5f, 0);

        var playerKart = GameManager.Instance?.GetKart(peerId);
        Vector3 currentPos = playerKart != null ? playerKart.GlobalPosition : Vector3.Zero;

        // Filter intersections based on distance bounds. The 1:1 Vancouver
        // open world is roughly 3.5x wider than the test grid, so route lengths
        // scale with it while the legacy layout keeps its tuned values.
        float mapScale = TrackBuilder.Instance.UseVancouverMap ? 3.5f : 1.0f;
        float minRange = 40.0f * mapScale;
        float maxRange = 100.0f * mapScale;

        switch (distanceType)
        {
            case GameManager.CustomerDistance.Near:
                minRange = 35.0f * mapScale;
                maxRange = 85.0f * mapScale;
                break;
            case GameManager.CustomerDistance.Moderate:
                minRange = 85.0f * mapScale;
                maxRange = 175.0f * mapScale;
                break;
            case GameManager.CustomerDistance.Far:
                minRange = 175.0f * mapScale;
                maxRange = 500.0f * mapScale;
                break;
        }

        // Prefer the requested distance. On a small map a free stop outside that
        // band is safer than immediately boarding a second fare at delivery.
        var candidates = new List<Vector3>();
        var fallback = new List<Vector3>();
        foreach (Vector3 pos in TrackBuilder.Instance.IntersectionPositions)
        {
            float distance = pos.DistanceTo(currentPos);
            if (distance < 12.0f || IsStopOccupied(pos, peerId))
                continue;
            if (distance >= minRange && distance <= maxRange)
                candidates.Add(pos);
            else
                fallback.Add(pos);
        }
        if (candidates.Count == 0)
            candidates = fallback;
        if (candidates.Count == 0)
        {
            // A fully occupied custom layout must still let the driver finish.
            return TrackBuilder.Instance.IntersectionPositions.MaxBy(pos => pos.DistanceSquaredTo(currentPos));
        }
        return candidates[GD.RandRange(0, candidates.Count - 1)];
    }

    private bool IsStopOccupied(Vector3 position, int? replacingPeer = null)
    {
        // Reserve two drop-off radii so even adjacent pickup and delivery rings clear.
        const float clearanceSq = 12.0f * 12.0f;
        foreach (PickupZone zone in _activeZones)
        {
            if (IsInstanceValid(zone) && !zone.IsQueuedForDeletion()
                && zone.GlobalPosition.DistanceSquaredTo(position) < clearanceSq)
                return true;
        }
        // Never change the driver's weapon simply because they stopped for a fare.
        foreach (var item in _activeWeaponPickups)
        {
            if (IsInstanceValid(item) && item.GlobalPosition.DistanceSquaredTo(position) < clearanceSq)
                return true;
        }
        foreach (var crate in _activeBumperCrates)
        {
            if (IsInstanceValid(crate) && crate.GlobalPosition.DistanceSquaredTo(position) < clearanceSq)
                return true;
        }
        foreach (var entry in _playerDestinations)
        {
            if (entry.Key != replacingPeer && entry.Value.DistanceSquaredTo(position) < clearanceSq)
                return true;
        }
        return false;
    }

    private void SpawnDropoffBeacon(int peerId, Vector3 position, Color color)
    {
        // Remove existing area for this player if any
        if (_playerDropoffAreas.TryGetValue(peerId, out Area3D oldArea) && IsInstanceValid(oldArea))
        {
            oldArea.QueueFree();
        }

        // Create Drop-off Area3D
        var area = new Area3D { Name = $"DropoffArea_{peerId}", Monitoring = true, Monitorable = false };
        var shape = new CollisionShape3D { Name = "CollisionShape" };
        shape.Shape = new CylinderShape3D { Radius = 6.0f, Height = 4.0f };
        area.AddChild(shape);

        // All fares need a trigger. Only the local driver sees this marker.
        if (IsLocalPlayer(peerId))
            AddDropoffVisual(area, color);

        area.BodyEntered += (body) => OnDropoffAreaEntered(body, peerId);
        area.BodyExited += (body) => OnDropoffAreaExited(body, peerId);
        AddChild(area);
        area.GlobalPosition = position;
        _playerDropoffAreas[peerId] = area;
    }

    private void AddDropoffVisual(Area3D area, Color markerColor)
    {
        Color beaconColor = new(markerColor.R, markerColor.G, markerColor.B, 0.30f);
        // A thin perimeter and brackets retain the interaction radius without
        // painting an opaque disc over the road or the arriving kart.
        var visual = new Node3D { Name = "Visual" };
        area.AddChild(visual);

        var beaconMaterial = new StandardMaterial3D
        {
            AlbedoColor = beaconColor,
            EmissionEnabled = true,
            Emission = markerColor * 0.45f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        _dropoffVisual = visual;
        _dropoffMaterial = beaconMaterial;
        _dropoffAlpha = -1f;
        visual.AddChild(new MeshInstance3D
        {
            Name = "DropoffRing",
            Mesh = DispatchMark.Dropoff,
            MaterialOverride = beaconMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Position = Vector3.Up * .075f
        });

        var light = new OmniLight3D
        {
            LightCullMask = 4,
            LightColor = beaconColor,
            LightEnergy = 0.45f,
            OmniRange = 10.0f,
            Position = new Vector3(0, 4.0f, 0)
        };
        visual.AddChild(light);

        var arrow = new HolographicArrow
        {
            Name = "HolographicArrow",
            ArrowColor = markerColor,
            Position = new Vector3(0.0f, 4.0f, 0.0f)
        };
        visual.AddChild(arrow);
    }

    private void OnDropoffAreaEntered(Node body, int peerId)
    {
        if (!Multiplayer.IsServer() || !_matchActive)
            return;

        if (body is not Kart kart || kart.OwnerPeerId != peerId)
            return;

        // Player arrived: the server confirms a brief, low-speed settle before payout.
        if (kart.ActivePassenger.HasValue)
        {
            _settlingDropoffs[peerId] = kart;
            _dropoffSettleSeconds[peerId] = 0.0f;
        }
    }

    private void OnDropoffAreaExited(Node body, int peerId)
    {
        if (body is Kart kart && kart.OwnerPeerId == peerId)
        {
            _settlingDropoffs.Remove(peerId);
            _dropoffSettleSeconds.Remove(peerId);
        }
    }

    private void UpdateDropoffSettles(float dt)
    {
        using var perf = PerfProbe.Measure(PerfHotspot.TaxiDropoffSettles);
        if (_settlingDropoffs.Count == 0) return;
        foreach (int peerId in _settlingDropoffs.Keys.ToArray())
        {
            Kart kart = _settlingDropoffs[peerId];
            if (!IsInstanceValid(kart) || !kart.ActivePassenger.HasValue)
            {
                _settlingDropoffs.Remove(peerId);
                _dropoffSettleSeconds.Remove(peerId);
                continue;
            }

            if (kart.LinearVelocity.Length() > DropoffSettleSpeed)
            {
                _dropoffSettleSeconds[peerId] = 0.0f;
                continue;
            }

            float settled = _dropoffSettleSeconds.GetValueOrDefault(peerId) + dt;
            _dropoffSettleSeconds[peerId] = settled;
            if (settled >= DropoffSettleDuration)
            {
                GameManager.Instance.AwardFarePayout(peerId);
                ClearActiveFare(peerId, promoteTrunk: true);
            }
        }
    }

    public float GetDropoffSettleProgress(int peerId) => Mathf.Clamp(_dropoffSettleSeconds.GetValueOrDefault(peerId) / DropoffSettleDuration, 0.0f, 1.0f);

    public void ClearActiveFare(int peerId, bool promoteTrunk = false)
    {
        if (!Multiplayer.IsServer())
            return;

        if (peerId == 1) _fareSeconds = -1.0;

        _playerDestinations.Remove(peerId);
        _settlingDropoffs.Remove(peerId);
        _dropoffSettleSeconds.Remove(peerId);

        if (_playerDropoffAreas.TryGetValue(peerId, out Area3D area) && IsInstanceValid(area))
        {
            area.QueueFree();
        }
        _playerDropoffAreas.Remove(peerId);
        if (IsLocalPlayer(peerId))
        {
            _dropoffVisual = null;
            _dropoffMaterial = null;
        }

        NotifyDestination(peerId, Vector3.Zero);

        var kart = GameManager.Instance?.GetKart(peerId);
        if (IsInstanceValid(kart))
        {
            kart.ClearPassenger();
            kart.SetBoardingProgress(0.0f);
            if (promoteTrunk && _phase == MatchPhase.Active && (GameManager.Instance?.TryDequeueTrunkFare(peerId, out var trunkFare) ?? false))
            {
                kart.BoardPassenger(trunkFare);
                OnPassengerBoarded(peerId, trunkFare);
                kart.TriggerSpeechBubble("TRUNK FARE ACTIVE!");
            }
        }
    }

    public void AddCashScore(int peerId, int cash)
    {
        if (!Multiplayer.IsServer() || _phase != MatchPhase.Active || cash <= 0)
            return;

        if (!_scores.ContainsKey(peerId))
            _scores[peerId] = 0;

        _scores[peerId] += cash;

        if (_endlessRunActive)
        {
            if (peerId == 1)
            {
                _totalRunCash += cash;
                if (_scores[peerId] >= _currentCashQuota)
                    CompleteEndlessShift();
            }
        }
        else if (_scores[peerId] >= WinningCashTarget)
        {
            EndMatch(peerId);
        }

        if (_phase == MatchPhase.Active)
            BroadcastFullState();
    }

    private int _recordsFaresBanked;
    private int _recordsTipsBanked;

    private void ResetRunAchievementTelemetry()
    {
        _whiteGloveVipRun = 0;
        _paidRepairUsedRun = false;
        _speedDemonEarnedRun = false;
    }

    private void ResetShiftAchievementTelemetry()
    {
        _fareSeconds = -1.0;
        _shiftStyleTips = 0;
        _shiftRivalWrecksNoRocket = 0;
        _rocketFiredThisShift = false;
        _shiftSideFlakHits = 0;
    }

    public void RecordPaidRepair(int peerId)
    {
        if (!Multiplayer.IsServer() || peerId != 1 || !_endlessRunActive)
            return;
        _paidRepairUsedRun = true;
    }

    public void RecordRocketFired(int peerId)
    {
        if (!Multiplayer.IsServer() || peerId != 1 || !_endlessRunActive || _phase != MatchPhase.Active)
            return;
        _rocketFiredThisShift = true;
    }

    public void RecordSideFlakHit(int attackerPeerId)
    {
        if (!Multiplayer.IsServer() || attackerPeerId != 1 || !_endlessRunActive || _phase != MatchPhase.Active)
            return;
        _shiftSideFlakHits++;
    }

    private void ResetRunTelemetry()
    {
        _nearFaresRun = 0;
        _modFaresRun = 0;
        _farFaresRun = 0;
        _cleanVipRun = 0;
        _styleTipsRun = 0;
        _highestSingleFareRun = 0;
        _bountiesCollectedRun = 0;
        _rivalsWreckedRun = 0;
        _cratesBrokenRun = 0;
        _clearedShiftsRun = 0;
        _scannerBonusScrapRun = 0;
        _extraBonusScrapRun = 0;
        _extraBonusXpRun = 0;
        _interceptorsWreckedRun = 0;
        Array.Clear(_districtFaresRun, 0, _districtFaresRun.Length);
        Array.Clear(_bankedDistrictFares, 0, _bankedDistrictFares.Length);
        _bankedNearFares = 0;
        _bankedModFares = 0;
        _bankedFarFares = 0;
        _bankedCleanVips = 0;
        _bankedClearedShifts = 0;
        _bankedBounties = 0;
        _bankedCrates = 0;
        _bankedRivalsWrecked = 0;
        _bankedScannerScrap = 0;
        _bankedExtraScrap = 0;
        _bankedExtraXp = 0;
        _bankedInterceptorsWrecked = 0;
        _recordsFaresBanked = 0;
        _recordsTipsBanked = 0;
        LastProgressionSummary = default;
        ResetRunAchievementTelemetry();
        ResetShiftAchievementTelemetry();
    }

    public void RecordFareDelivered(int peerId, GameManager.CustomerData passenger, GameManager.FarePayoutBreakdown breakdown, float panic)
    {
        if (!Multiplayer.IsServer() || peerId != 1)
            return;

        if (passenger.IsGolden && _endlessRunActive)
            LastGoldenDrop = RunRecordManager.RecordGoldenDelivery(TrackBuilder.Instance?.Seed ?? 1337);

        switch (passenger.Distance)
        {
            case GameManager.CustomerDistance.Far: _farFaresRun++; break;
            case GameManager.CustomerDistance.Moderate: _modFaresRun++; break;
            default: _nearFaresRun++; break;
        }
        if (passenger.Archetype == GameManager.CustomerArchetype.VIP && panic < 25.0f)
            _cleanVipRun++;
        if (_endlessRunActive && passenger.Archetype == GameManager.CustomerArchetype.VIP && panic < 10.0f)
            _whiteGloveVipRun++;
        if (_endlessRunActive && passenger.Distance == GameManager.CustomerDistance.Far
            && _fareSeconds is >= 0.0 and < 22.0)
            _speedDemonEarnedRun = true;

        int dIdx = Math.Clamp(passenger.DistrictIndex, 0, DistrictRules.DistrictCount - 1);
        _districtFaresRun[dIdx]++;
        if (dIdx == (int)DistrictRules.DistrictId.Docks && HasLocalPermitForDistrict(dIdx))
            _extraBonusScrapRun += DistrictRules.DocksExpressBonusScrap;
        else if (dIdx == (int)DistrictRules.DistrictId.Harbor)
            RunRecordManager.AwardResources(0, WeaponCatalog.HarborFareNeonCells, 0);
        else if (dIdx == (int)DistrictRules.DistrictId.Ringway)
            RunRecordManager.AwardResources(0, 0, WeaponCatalog.RingwayFareTech);

        int styleTip = Math.Max(0, breakdown.StyleTip);
        _styleTipsRun += styleTip;
        if (_endlessRunActive)
            _shiftStyleTips += breakdown.DriftTip;
        _highestSingleFareRun = Math.Max(_highestSingleFareRun, breakdown.FinalPayout);
    }

    public void RecordBountyCollected(int peerId, int extraScrap = 0, int bonusXp = 0)
    {
        if (!Multiplayer.IsServer() || peerId != 1)
            return;

        _bountiesCollectedRun++;
        _extraBonusScrapRun += Math.Max(0, extraScrap);
        _extraBonusXpRun += Math.Max(0, bonusXp);
    }

    public void RecordBumperCrateBroken(int peerId)
    {
        if (!Multiplayer.IsServer() || !_endlessRunActive || peerId != 1)
            return;

        _cratesBrokenRun++;
    }

    public void OnRivalWrecked(int rivalPeerId, int attackerPeerId, Vector3 wreckPos, GameManager.CustomerData? stolenPassenger)
    {
        if (!Multiplayer.IsServer() || _phase != MatchPhase.Active)
            return;

        if (attackerPeerId == 1)
        {
            _rivalsWreckedRun++;
            AddCityHeat(DistrictRules.HeatWreckGain);
            if (_endlessRunActive)
                _shiftRivalWrecksNoRocket++;
        }

        Kart wreckedKart = GameManager.Instance?.GetKart(rivalPeerId);
        var archetype = wreckedKart != null && GodotObject.IsInstanceValid(wreckedKart)
            ? wreckedKart.RivalArchetype
            : RivalArchetypeRules.RivalArchetype.Hustler;
        if (rivalPeerId == GameManager.InterceptorPeerId)
            archetype = RivalArchetypeRules.RivalArchetype.MetroInterceptor;
        var spec = RivalArchetypeRules.Get(archetype);

        bool isInterceptor = archetype == RivalArchetypeRules.RivalArchetype.MetroInterceptor;
        if (isInterceptor)
        {
            if (attackerPeerId == 1) _interceptorsWreckedRun++;
            CityHeat = 0.0f;
            _interceptorCooldown = DistrictRules.InterceptorCooldownSeconds;
            AlertBannerRequested?.Invoke("INTERCEPTOR WRECKED! HEAT CLEARED");
        }

        int techDrop = isInterceptor
            ? WeaponCatalog.InterceptorTechDrop
            : archetype == RivalArchetypeRules.RivalArchetype.Gunner
                ? WeaponCatalog.GunnerTechDrop
                : 0;

        var bounty = new BountyCrate
        {
            Name = $"BountyCrate_{rivalPeerId}_{Time.GetTicksMsec()}",
            CashOverride = isInterceptor
                ? DistrictRules.InterceptorCashBounty
                : Mathf.RoundToInt(ProgressionRules.BountyCashReward * spec.CashMultiplier),
            ScrapMultiplier = spec.ScrapMultiplier,
            BonusXp = isInterceptor ? DistrictRules.InterceptorXpBounty : 0,
            IsInterceptorBounty = isInterceptor,
            TechAmount = techDrop,
            Position = new Vector3(wreckPos.X, 0.1f, wreckPos.Z)
        };
        AddChild(bounty);
        _activeBounties.Add(bounty);

        if (archetype == RivalArchetypeRules.RivalArchetype.Gunner)
        {
            var drop = new WeaponPickup
            {
                Name = $"GunnerDrop_{rivalPeerId}_{Time.GetTicksMsec()}",
                WeaponType = GameManager.WeaponClass.Rocket,
                Position = new Vector3(wreckPos.X + 1.4f, 0.1f, wreckPos.Z)
            };
            AddChild(drop);
            _activeWeaponPickups.Add(drop);
        }

        if (stolenPassenger.HasValue)
            SpawnRescuedPickupZone(wreckPos, stolenPassenger.Value);
    }

    private void SpawnRescuedPickupZone(Vector3 nearPos, GameManager.CustomerData stolen)
    {
        if (TrackBuilder.Instance == null || TrackBuilder.Instance.IntersectionPositions.Count == 0)
            return;

        Vector3 bestPos = Vector3.Zero;
        float bestDistSq = float.MaxValue;
        foreach (Vector3 pos in TrackBuilder.Instance.IntersectionPositions)
        {
            if (IsStopOccupied(pos)) continue;
            float dSq = pos.DistanceSquaredTo(nearPos);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestPos = pos;
            }
        }

        if (bestDistSq == float.MaxValue)
            return;

        var rescuedWealth = stolen.Wealth < GameManager.CustomerWealth.Medium
            ? GameManager.CustomerWealth.Medium
            : stolen.Wealth;

        var rescuedZone = new PickupZone
        {
            Name = $"PickupZone_Rescued_{_pickupZoneCounter++}",
            Distance = stolen.Distance,
            Wealth = rescuedWealth,
            Archetype = stolen.Archetype,
            MaxAcceptableDamage = Math.Max(stolen.MaxAcceptableDamage, 50),
            GroupSize = Math.Max(1, stolen.GroupSize),
            LoadTime = 0.8f,
            IsRescuedFare = true,
            DistrictIndex = stolen.DistrictIndex,
            Position = bestPos + Vector3.Up * 0.1f
        };
        AddChild(rescuedZone);
        _activeZones.Add(rescuedZone);
    }

    public bool DailySetPaid { get; private set; }

    private void TryAwardSoloCityAchievements(RunRecordManager.RunRecordData records)
    {
        if (!_endlessRunActive || records == null)
            return;

        if (_whiteGloveVipRun >= 3)
            RunRecordManager.ApplyAchievement(records, "white_glove");
        if (!_paidRepairUsedRun && _clearedShiftsRun >= 3)
            RunRecordManager.ApplyAchievement(records, "zero_pit_ironman");
        if (_shiftStyleTips >= 500)
            RunRecordManager.ApplyAchievement(records, "drift_king");
        if (_speedDemonEarnedRun)
            RunRecordManager.ApplyAchievement(records, "speed_demon");
        if (_shiftRivalWrecksNoRocket >= 3 && !_rocketFiredThisShift)
            RunRecordManager.ApplyAchievement(records, "demolition_dispatch");
        if (_bountiesCollectedRun >= 5)
            RunRecordManager.ApplyAchievement(records, "bounty_hunter");
        if (_interceptorsWreckedRun > 0)
            RunRecordManager.ApplyAchievement(records, "cop_breaker");
        if (_shiftSideFlakHits >= 3)
        {
            RunRecordManager.ApplyAchievement(records, "window_justice");
            _shiftSideFlakHits = 0;
        }
        if (Array.TrueForAll(_districtFaresRun, count => count > 0))
            RunRecordManager.ApplyAchievement(records, "district_tour");
        if (_clearedShiftsRun >= 5)
            RunRecordManager.ApplyAchievement(records, "shift_five_legend");
    }

    private void BankPendingProgression()
    {
        int dNear = Math.Max(0, _nearFaresRun - _bankedNearFares);
        int dMod = Math.Max(0, _modFaresRun - _bankedModFares);
        int dFar = Math.Max(0, _farFaresRun - _bankedFarFares);
        int dCleanVip = Math.Max(0, _cleanVipRun - _bankedCleanVips);
        int dBounties = Math.Max(0, _bountiesCollectedRun - _bankedBounties);
        int dCrates = Math.Max(0, _cratesBrokenRun - _bankedCrates);
        int dRivals = Math.Max(0, _rivalsWreckedRun - _bankedRivalsWrecked);
        int dScannerScrap = Math.Max(0, _scannerBonusScrapRun - _bankedScannerScrap);
        int dExtraScrap = Math.Max(0, _extraBonusScrapRun - _bankedExtraScrap);
        int dExtraXp = Math.Max(0, _extraBonusXpRun - _bankedExtraXp);
        int dInterceptors = Math.Max(0, _interceptorsWreckedRun - _bankedInterceptorsWrecked);
        var dDistricts = new int[DistrictRules.DistrictCount];
        bool hasDistrictDelta = false;
        for (int i = 0; i < DistrictRules.DistrictCount; i++)
        {
            dDistricts[i] = Math.Max(0, _districtFaresRun[i] - _bankedDistrictFares[i]);
            if (dDistricts[i] > 0) hasDistrictDelta = true;
            _bankedDistrictFares[i] = _districtFaresRun[i];
        }

        int shiftStart = _bankedClearedShifts + 1;
        int shiftEnd = _clearedShiftsRun;

        int xp = ProgressionRules.ComputeCityRunXp(dNear, dMod, dFar, dCleanVip, shiftStart, shiftEnd, dBounties, dCrates) + dExtraXp;
        int scrap = ProgressionRules.ComputeCityRunScrap(shiftStart, shiftEnd, dBounties, dCrates) + dScannerScrap + dExtraScrap;

        // Flak can earn a medal without a wreck or any other progression delta.
        if (xp > 0 || scrap > 0 || dRivals > 0 || hasDistrictDelta || dInterceptors > 0 || _shiftSideFlakHits >= 3)
        {
            int vehicleOption = GameManager.Instance?.GetKart(1)?.VehicleOption ?? -1;
            RunRecordManager.AwardProgression(xp, scrap, dRivals, 0, vehicleOption, out var summary, records =>
            {
                RunRecordManager.ApplyDistrictProgress(records, dDistricts, dInterceptors);
                int outer = dDistricts[(int)DistrictRules.DistrictId.Harbor] + dDistricts[(int)DistrictRules.DistrictId.Docks];
                DailySetPaid |= DailyContracts.Apply(records, DailyContracts.Today,
                    fares: dNear + dMod + dFar, outerFares: outer, wrecks: dRivals,
                    clearedShift: shiftEnd >= shiftStart ? shiftEnd : 0);
                TryAwardSoloCityAchievements(records);
            });
            LastProgressionSummary = summary;
        }
        else if (LastProgressionSummary.NewRank == 0)
        {
            var data = RunRecordManager.Load();
            LastProgressionSummary = new ProgressionRules.RunProgressionSummary(0, 0, data.DispatchXp, data.DispatchRank, data.DispatchRank);
        }

        _bankedNearFares = _nearFaresRun;
        _bankedModFares = _modFaresRun;
        _bankedFarFares = _farFaresRun;
        _bankedCleanVips = _cleanVipRun;
        _bankedBounties = _bountiesCollectedRun;
        _bankedCrates = _cratesBrokenRun;
        _bankedRivalsWrecked = _rivalsWreckedRun;
        _bankedScannerScrap = _scannerBonusScrapRun;
        _bankedExtraScrap = _extraBonusScrapRun;
        _bankedExtraXp = _extraBonusXpRun;
        _bankedInterceptorsWrecked = _interceptorsWreckedRun;
        _bankedClearedShifts = _clearedShiftsRun;
    }

    private void BankRunRecordsDelta(int recordedShift)
    {
        int dFares = Math.Max(0, FaresDeliveredRun - _recordsFaresBanked);
        int dTips = Math.Max(0, _styleTipsRun - _recordsTipsBanked);
        RunRecordManager.CheckAndRecordRun(recordedShift, _totalRunCash, _highestSingleFareRun, dFares, dTips, out _);
        _recordsFaresBanked = FaresDeliveredRun;
        _recordsTipsBanked = _styleTipsRun;
    }

    public void FlushRunProgressionOnExit()
    {
        if (!Multiplayer.IsServer() || !_endlessRunActive)
            return;

        BankPendingProgression();
        BankRunRecordsDelta(Math.Max(1, _clearedShiftsRun > 0 ? _clearedShiftsRun : 1));
    }

    private void CompleteEndlessShift()
    {
        _matchActive = false;
        _phase = MatchPhase.Intermission;
        _winnerPeerId = 1;
        _lastShiftCash = GetScore(1);
        _clearedShiftsRun = Math.Max(_clearedShiftsRun, _shiftNumber);
        BankPendingProgression();
        BankRunRecordsDelta(_shiftNumber);
        ClearDropoffAreas();
        ClearPickupZones();
        ClearBountyCrates();
        GameManager.Instance?.SetAllKartControlsEnabled(false);
        BroadcastFullState();
    }

    private void EndEndlessRun()
    {
        _lastShiftCash = GetScore(1);
        BankPendingProgression();
        BankRunRecordsDelta(_shiftNumber);
        EndMatch(FindLeader());
    }

    private void EndMatch(int winnerPeerId)
    {
        _matchActive = false;
        _phase = MatchPhase.Finished;
        _winnerPeerId = winnerPeerId;
        _timeRemaining = Math.Max(0.0, _timeRemaining);
        ClearDropoffAreas();
        ClearPickupZones();
        ClearBountyCrates();
        GameManager.Instance?.SetAllKartControlsEnabled(false);
        // There is no heartbeat after a timeout. Send final scores and control
        // lock together on the reliable channel even when nobody scored.
        BroadcastFullState();
    }

    private int FindLeader()
    {
        if (_scores.Count == 0)
            return 0;

        return _scores.OrderByDescending(entry => entry.Value).ThenBy(entry => entry.Key).First().Key;
    }

    private IEnumerable<int> GetConnectedPeerIds()
    {
        yield return Multiplayer.GetUniqueId();
        foreach (int peerId in Multiplayer.GetPeers())
            if (GameManager.Instance?.IsReadyPeer(peerId) == true)
                yield return peerId;
    }

    private IEnumerable<int> GetMatchPlayerIds()
    {
        int[] registered = GameManager.Instance?.GetRegisteredPlayerIds();
        if (registered != null && registered.Length > 0)
        {
            foreach (int id in registered)
                yield return id;
            yield break;
        }

        foreach (int id in GetConnectedPeerIds())
            yield return id;
    }

    private void BroadcastFullState()
    {
        int[] peerIds = _scores.Keys.OrderBy(id => id).ToArray();
        int[] scores = peerIds.Select(id => _scores[id]).ToArray();
        
        foreach (int id in GetConnectedPeerIds())
        {
            if (id == Multiplayer.GetUniqueId())
                continue;
            Vector3 dest = _playerDestinations.TryGetValue(id, out Vector3 val) ? val : Vector3.Zero;
            RpcId(id, nameof(SyncFullStateRpc), _timeRemaining, _matchActive, _winnerPeerId, (int)_phase, _countdownRemaining, dest, peerIds, scores);
            PerfProbe.Count(PerfEvent.FullStateRpcSent);
        }

        PublishLocalEvents();
    }

    /// <summary>
    /// Throttled match-state publish. Clients only need the timer, phase, and winner at a
    /// human-visible cadence, which drops the send rate from every physics frame to
    /// <see cref="MatchStateHeartbeatSeconds"/>.
    /// </summary>
    private void BroadcastMatchStateIfDue(double delta)
    {
        _matchStateHeartbeat += delta;
        if (_matchStateHeartbeat < MatchStateHeartbeatSeconds)
            return;

        _matchStateHeartbeat = 0.0;
        BroadcastMatchState();
    }

    private void BroadcastMatchState()
    {
        foreach (int id in Multiplayer.GetPeers())
        {
            if (GameManager.Instance?.IsReadyPeer(id) != true)
                continue;
            RpcId(id, nameof(SyncMatchStateRpc), _timeRemaining, _matchActive, _winnerPeerId, (int)_phase, _countdownRemaining);
            PerfProbe.Count(PerfEvent.MatchStateRpcSent);
        }

        PublishLocalEvents();
    }

    private bool IsLocalPlayer(int peerId)
    {
        return peerId == Multiplayer.GetUniqueId();
    }

    private void NotifyDestination(int peerId, Vector3 destination)
    {
        if (IsLocalPlayer(peerId))
        {
            SetDestinationRpc(destination);
            return;
        }

        if (GameManager.Instance?.IsReadyPeer(peerId) == true)
            RpcId(peerId, nameof(SetDestinationRpc), destination);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void SetDestinationRpc(Vector3 destination)
    {
        ActiveDestination = destination;
        CheckpointChanged?.Invoke(0, destination);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void SyncFullStateRpc(double timeRemaining, bool matchActive, int winnerPeerId, int phase, double countdownRemaining, Vector3 destination, int[] peerIds, int[] scores)
    {
        _timeRemaining = timeRemaining;
        _matchActive = matchActive;
        _winnerPeerId = winnerPeerId;
        _phase = (MatchPhase)phase;
        _countdownRemaining = countdownRemaining;
        // The server owns control release. Mirroring it keeps a client locked through the
        // countdown instead of streaming input the server discards.
        GameManager.Instance?.SetAllKartControlsEnabled(_phase == MatchPhase.Active);
        _scores.Clear();

        int count = Math.Min(peerIds.Length, scores.Length);
        for (int i = 0; i < count; i++)
            _scores[peerIds[i]] = scores[i];

        ActiveDestination = destination;
        CheckpointChanged?.Invoke(0, destination);
        PublishLocalEvents();
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Unreliable)]
    private void SyncMatchStateRpc(double timeRemaining, bool matchActive, int winnerPeerId, int phase, double countdownRemaining)
    {
        // Phase changes always arrive in a reliable full snapshot. A late
        // heartbeat must never restart play or roll the countdown backwards.
        if ((MatchPhase)phase != _phase || matchActive != _matchActive || winnerPeerId != _winnerPeerId)
            return;
        _timeRemaining = Math.Min(_timeRemaining, timeRemaining);
        _countdownRemaining = Math.Min(_countdownRemaining, countdownRemaining);
        MatchStateChanged?.Invoke(_timeRemaining, _matchActive, _winnerPeerId);
    }

    private void PublishLocalEvents()
    {
        MatchStateChanged?.Invoke(_timeRemaining, _matchActive, _winnerPeerId);
        foreach (KeyValuePair<int, int> entry in _scores)
            ScoreboardChanged?.Invoke(entry.Key, entry.Value, GetRank(entry.Key));
    }

    public Vector3 GetPlayerDestination(int peerId)
    {
        return _playerDestinations.TryGetValue(peerId, out Vector3 dest) ? dest : Vector3.Zero;
    }

    public Vector3 GetStrategicPickupPosition(Vector3 from, int requesterPeerId = 0)
    {
        if (_openingPickupZone != null && (!IsInstanceValid(_openingPickupZone) || _openingPickupZone.IsQueuedForDeletion()))
            _openingPickupZone = null;

        bool reserveOpeningForSoloOnboarding =
            requesterPeerId > 1
            && (!Multiplayer.HasMultiplayerPeer() || Multiplayer.MultiplayerPeer is OfflineMultiplayerPeer)
            && _openingPickupZone != null;

        PickupZone bestZone = null;
        float bestScore = float.MinValue;
        PickupZone bestZoneIgnoringReserved = null;
        float bestScoreIgnoringReserved = float.MinValue;
        foreach (PickupZone zone in _activeZones)
        {
            if (!IsInstanceValid(zone) || zone.IsQueuedForDeletion())
                continue;

            float dist = from.DistanceTo(zone.GlobalPosition);
            float value = zone.Wealth == GameManager.CustomerWealth.High ? 350.0f : zone.Wealth == GameManager.CustomerWealth.Medium ? 200.0f : 100.0f;
            if (zone.Archetype == GameManager.CustomerArchetype.VIP) value *= 1.4f;

            float score = value - (dist * 0.85f);
            if (score > bestScore)
            {
                bestScore = score;
                bestZone = zone;
            }

            if (reserveOpeningForSoloOnboarding && zone == _openingPickupZone)
                continue;

            if (score > bestScoreIgnoringReserved)
            {
                bestScoreIgnoringReserved = score;
                bestZoneIgnoringReserved = zone;
            }
        }

        PickupZone selected = reserveOpeningForSoloOnboarding && bestZoneIgnoringReserved != null
            ? bestZoneIgnoringReserved
            : bestZone;
        return selected != null ? selected.GlobalPosition : GetNearestPickupPosition(from);
    }

    public Vector3 GetNearestPickupPosition(Vector3 from)
    {
        Vector3 nearest = Vector3.Zero;
        float nearestDistance = float.MaxValue;
        foreach (PickupZone zone in _activeZones)
        {
            if (!IsInstanceValid(zone) || zone.IsQueuedForDeletion())
                continue;

            float distance = from.DistanceSquaredTo(zone.GlobalPosition);
            if (distance < nearestDistance)
            {
                nearest = zone.GlobalPosition;
                nearestDistance = distance;
            }
        }

        return nearest;
    }

    public int GetActivePickupCount()
    {
        return _activeZones.Count(zone => IsInstanceValid(zone) && !zone.IsQueuedForDeletion());
    }

    public int GetScore(int peerId)
    {
        return _scores.TryGetValue(peerId, out int score) ? score : 0;
    }

    public int GetRank(int peerId)
    {
        int rank = 1;
        int score = GetScore(peerId);
        foreach (KeyValuePair<int, int> entry in _scores)
        {
            if (entry.Value > score)
                rank++;
        }
        return rank;
    }
}
