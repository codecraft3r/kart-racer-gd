using Godot;
using System;

/// <summary>
/// Endless Road — an offline endless-forward survival run. This mode is
/// intentionally isolated from TaxiMode so its rules, tuning, and failure
/// states can iterate independently.
/// </summary>
public partial class EndlessRoadMode : Node
{
    public enum RunState
    {
        Idle,
        Countdown,
        Running,
        ImpactRecovery,
        GameOver
    }

    public static EndlessRoadMode Instance { get; private set; }

    public event Action<RunState, RunState> StateChanged;
    public event Action<int> SectorChanged;

    [Export] public EndlessRoadSettings Settings = new();

    [ExportGroup("Runtime")]
    [Export] public float CountdownSeconds = 3.0f;

    public RunState State { get; private set; } = RunState.Idle;
    public float CountdownRemaining => State == RunState.Countdown ? _stateTimer : 0.0f;
    public float DistanceMeters { get; private set; }
    public int Score { get; private set; }
    public int Multiplier { get; private set; } = 1;
    public float Health { get; set; }
    public float Boost { get; set; }
    public bool IsBoosting { get; private set; }
    internal bool IsBoostingFor(Kart kart) => IsBoosting && State == RunState.Running && _kart == kart;
    public int BoostPercent => Mathf.RoundToInt(Boost / Settings.BoostMaxCharge * 100);
    public bool BoostReady => BoostPercent > 5;
    public float CurrentSpeedMps => (State is RunState.Running or RunState.ImpactRecovery)
        && IsInstanceValid(_kart) ? _kart.LinearVelocity.Length() : 0f;
    /// <summary>
    /// Identity of the current run. Kept as an integer because a float silently rounds
    /// above 2^24, which would make distinct eight-digit seeds collide.
    /// </summary>
    public int RunSeed { get; private set; }
    public int TakedownCount { get; private set; }
    public int NearMissCount { get; private set; }
    public int PackTakedownCount { get; private set; }
    public int CurrentSector { get; private set; }
    public ProgressionRules.RunProgressionSummary LastProgressionSummary { get; private set; }
    public int RecoveryCount { get; private set; }
    public float ChainRemaining01
    {
        get
        {
            if (Multiplier <= 1 || _chainTimer <= 0.0f)
                return 0.0f;
            float window = _chainInGrace ? ChainGraceSeconds : ChainDecayStepSeconds;
            return Mathf.Clamp(_chainTimer / window, 0.0f, 1.0f);
        }
    }

    /// <summary>Pace checkpoint just crossed, in metres; 0 until the first split.</summary>
    public int SplitMeters => _pace.LastSplitMeters;
    public float SplitSeconds => _pace.LastSplitSeconds;
    /// <summary>Seconds versus the best at this checkpoint on this seed; negative is faster.</summary>
    public float SplitDelta => _pace.LastSplitDelta;
    public bool HasSplitReference => _pace.HasLastSplitReference;
    public float ElapsedSeconds => _pace.ElapsedSeconds;

    public int PreviousBestMeters { get; private set; }
    public bool DailySetPaid { get; private set; }
    private readonly RoadPace _pace = new();
    private float _stateTimer;
    private Kart _kart;
    private float _chainTimer;
    private float _invulnerabilityTimer;
    private float _sectorBonusScrap;
    private int _sectorBonusXp;
    private int _impactsBeforePacifistCrossing;

    private float _lastProgressZ;
    private float _idleProgressSeconds;
    private float _offDeckTimer;
    private bool _chainInGrace;
    private bool _playerDrivenThisRun;

    private const int PacifistDistanceMeters = 2500;
    private const int PackWreckerTakedowns = 2;
    private const int TenKExpressDistanceMeters = 10000;
    private const float ChainGraceSeconds = 6.0f;
    private const float ChainDecayStepSeconds = 2.0f;
    private const float StallRecoverySeconds = 2.25f;
    private const float StallMinForwardSpeed = 6.0f;
    private const float OffDeckRecoverySeconds = 0.16f;
    private const float RejoinBackDistance = 26.0f;
    private const float RejoinHeight = 1.0f;
    private const float DrivingProgressEpsilon = 0.15f;
    private float _lastLaneX, _wrongWaySeconds, _intentTimer;
    internal bool HasRecentInput => _intentTimer > 0;

    public override void _EnterTree()
    {
        if (Instance != null && Instance != this)
        {
            QueueFree();
            return;
        }

        Instance = this;
    }

    public override void _ExitTree()
    {
        if (Instance == this)
            Instance = null;
    }

    public void StartRun(Kart kart, int seed)
    {
        ResetRun();
        _kart = kart;
        RunSeed = seed;
        _stateTimer = CountdownSeconds;
        var records = RunRecordManager.Load();
        records.EndlessSplitsBySeed.TryGetValue(RunRecordManager.RoadKey(seed), out float[] reference);
        _pace.SetReference(reference);
        int masteryLv = CabPerkRules.ComputeMasteryLevel(
            records.CabMasteryXp[Mathf.Clamp(kart.VehicleOption, 0, CabPerkRules.VehicleCount - 1)]);
        if (CabPerkRules.GrantsStartingNitrous(masteryLv))
            Boost = Mathf.Min(Settings.BoostMaxCharge, Boost + 0.35f);
        Vector3 start = new Vector3(0, Settings.StartHeight, Settings.StartZ);
        kart.ResetForRun(new Transform3D(Basis.Identity, start));
        _lastProgressZ = start.Z;
        GameManager.Instance?.SetAllKartControlsEnabled(false);
        EndlessRoadChunk.ApplySectorPalette(0);
        SetState(RunState.Countdown);
    }

    public void ResetRun()
    {
        _kart = null;
        DistanceMeters = 0;
        Score = 0;
        Multiplier = 1;
        Health = Settings.VehicleHealth;
        Boost = Settings.BoostMaxCharge;
        TakedownCount = 0;
        NearMissCount = 0;
        PackTakedownCount = 0;
        RecoveryCount = 0;
        _impactsBeforePacifistCrossing = 0;
        CurrentSector = 0;
        _sectorBonusScrap = 0.0f;
        _sectorBonusXp = 0;
        LastProgressionSummary = default;
        _pace.Reset();
        PreviousBestMeters = 0;
        DailySetPaid = false;
        _chainTimer = _invulnerabilityTimer = _idleProgressSeconds = _offDeckTimer = 0.0f;
        _lastProgressZ = _lastLaneX = _wrongWaySeconds = _intentTimer = 0.0f;
        _chainInGrace = false;
        _playerDrivenThisRun = false;
        IsBoosting = false;
        SetState(RunState.Idle);
    }

    private void SetState(RunState next)
    {
        if (State == next) return;
        RunState previous = State;
        if (next == RunState.GameOver && previous != RunState.GameOver)
        {
            int meters = Mathf.RoundToInt(DistanceMeters);
            int xp = ProgressionRules.ComputeEndlessRunXp(meters, TakedownCount, NearMissCount) + _sectorBonusXp;
            int scrap = ProgressionRules.ComputeEndlessRunScrap(meters, TakedownCount) + Mathf.RoundToInt(_sectorBonusScrap);
            int vehicleOpt = IsInstanceValid(_kart) ? _kart.VehicleOption : -1;
            int previousBest = 0;
            bool dailySetPaid = false;
            bool saved = RunRecordManager.AwardProgression(xp, scrap, 0, TakedownCount, vehicleOpt, out var summary, records =>
            {
                RunRecordManager.ApplyRoadScore(records, RunSeed, Score);
                previousBest = RunRecordManager.ApplyRoadRecord(records, RunSeed, meters, _pace);
                dailySetPaid = DailyContracts.Apply(records, DailyContracts.Today, roadMeters: (int)DistanceMeters,
                    nearMisses: NearMissCount, wrecks: TakedownCount);
                AwardHighwayAchievements(records);
            });
            if (saved)
            {
                PreviousBestMeters = previousBest;
                DailySetPaid = dailySetPaid;
                LastProgressionSummary = summary;
            }
        }
        State = next;
        StateChanged?.Invoke(previous, next);
    }

    public void FinishDrive()
    {
        if (Health <= 0.0f || State is not (RunState.Running or RunState.ImpactRecovery))
            return;

        IsBoosting = false;
        _chainTimer = 0.0f;
        Multiplier = 1;
        GameManager.Instance?.SetAllKartControlsEnabled(false);
        SetState(RunState.GameOver);
    }

    /// <summary>
    /// Pays the native highway achievements from this run's authoritative counters. Runs inside
    /// the GameOver save so the unlocks share the run's single record write.
    /// </summary>
    private void AwardHighwayAchievements(RunRecordManager.RunRecordData records)
    {
        if (DistanceMeters >= PacifistDistanceMeters && _impactsBeforePacifistCrossing == 0)
            RunRecordManager.ApplyAchievement(records, "pacifist_highway");
        if (PackTakedownCount >= PackWreckerTakedowns)
            RunRecordManager.ApplyAchievement(records, "pack_wrecker");
        if (DistanceMeters >= TenKExpressDistanceMeters)
            RunRecordManager.ApplyAchievement(records, "ten_k_express");
    }

    public void RecordTakedown()
    {
        if (State != RunState.Running)
            return;

        TakedownCount++;
        float scrapMult = DistrictRules.SectorTakedownScrapMultiplier(CurrentSector);
        if (scrapMult > 1.0f)
            _sectorBonusScrap += 15.0f * (scrapMult - 1.0f);
        if (CurrentSector == 3)
            _sectorBonusXp += 45;
    }

    /// <summary>
    /// A takedown scored by the pack wrecking itself rather than by the player's cab. Kept
    /// separate because pack_wrecker only credits real pack-on-pack hits.
    /// </summary>
    public void RecordPackTakedown()
    {
        if (State != RunState.Running)
            return;

        RecordTakedown();
        PackTakedownCount++;
    }

    public void RecordNearMiss()
    {
        if (State != RunState.Running)
            return;

        NearMissCount++;
        if (CurrentSector == 3)
            _sectorBonusXp += 8;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!IsInstanceValid(_kart)) return;
        float dt = (float)delta;
        if (State == RunState.Countdown)
        {
            _stateTimer -= dt;
            if (_stateTimer <= 0)
            {
                GameManager.Instance?.SetAllKartControlsEnabled(true);
                SetState(RunState.Running);
            }
            return;
        }

        if (State is not (RunState.Running or RunState.ImpactRecovery)) return;

        // The road runs along +Z. Count each metre once, even after a spin or a rebound.
        float z = _kart.GlobalPosition.Z;
        if (Health > 0) DistanceMeters = Mathf.Max(DistanceMeters, z - Settings.StartZ);
        int sector = DistrictRules.SelectHighwaySector(DistanceMeters);
        if (sector != CurrentSector)
        {
            CurrentSector = sector;
            EndlessRoadChunk.ApplySectorPalette(sector);
            SectorChanged?.Invoke(sector);
        }
        EndlessRoadStreamer.Instance?.UpdateStream(Settings.StartZ + DistanceMeters);

        // Countdown and pause never reach here, so the clock runs only while driving.
        // Impact recovery still counts: the player is in the run, just not in control.
        _pace.Update(dt, DistanceMeters);

        if (State == RunState.ImpactRecovery)
        {
            _stateTimer -= dt;
            if (_stateTimer <= 0)
            {
                _invulnerabilityTimer = Settings.InvulnerabilitySeconds;
                SetState(Health > 0 ? RunState.Running : RunState.GameOver);
            }
            return;
        }

        UpdateRunning(dt);
    }

    private void UpdateRunning(float dt)
    {
        UpdateDriveState(dt);

        if (IsBoosting)
        {
            Boost = Mathf.Max(0, Boost - Settings.BoostConsumePerSecond * dt);
            if (Boost <= 0) IsBoosting = false;
        }
        else
            AddBoost(Settings.BoostRechargePerSecond * dt);

        UpdateChain(dt);
        _invulnerabilityTimer = Mathf.Max(0, _invulnerabilityTimer - dt);
    }

    private void UpdateChain(float dt)
    {
        if (Multiplier <= 1)
        {
            _chainTimer = 0.0f;
            _chainInGrace = false;
            return;
        }

        _chainTimer -= dt;
        while (_chainTimer <= 0.0f && Multiplier > 1)
        {
            if (_chainInGrace)
            {
                _chainInGrace = false;
                _chainTimer += ChainDecayStepSeconds;
            }
            else
            {
                Multiplier = Mathf.Max(1, Multiplier - 1);
                if (Multiplier > 1)
                    _chainTimer += ChainDecayStepSeconds;
                else
                {
                    _chainTimer = 0.0f;
                    _chainInGrace = false;
                }
            }
        }
    }

    private void UpdateDriveState(float dt)
    {
        if (!IsInstanceValid(_kart))
            return;

        Vector3 pos = _kart.GlobalPosition;
        bool controls = _kart.GetControlsEnabled();
        _intentTimer = Mathf.Abs(_kart.VisualSteeringInput) > 0.1f || IsBoosting || _kart.BrakeInputActive
            || _kart.CurrentDriftPhase != Kart.DriftPhase.None ? 1.5f : Mathf.Max(0, _intentTimer - dt);
        bool madeProgress = pos.Z > _lastProgressZ + DrivingProgressEpsilon;
        if (madeProgress)
        {
            _lastProgressZ = pos.Z;
            _idleProgressSeconds = 0.0f;
            if (controls)
                _playerDrivenThisRun = true;
        }
        else if (controls && State == RunState.Running)
        {
            _idleProgressSeconds += dt;
        }
        else
        {
            _idleProgressSeconds = 0.0f;
        }

        if (pos.Y < -0.35f)
            _offDeckTimer += dt;
        else
            _offDeckTimer = 0.0f;

        if (pos.Y >= 0 && pos.Y <= 1.5f && _kart.LinearVelocity.Z > 8 && _kart.GlobalBasis.Z.Z > 0.7f)
            _lastLaneX = pos.X;
        _wrongWaySeconds = controls && (_kart.LinearVelocity.Z < -2f || _kart.GlobalBasis.Z.Z < -0.2f)
            ? _wrongWaySeconds + dt : 0;
        bool reversingOffCourse = _wrongWaySeconds >= 0.85f;
        bool stalled = controls && _playerDrivenThisRun && _idleProgressSeconds >= StallRecoverySeconds
            && _kart.LinearVelocity.Z < StallMinForwardSpeed && DistanceMeters > 4.0f;
        bool fellOffDeck = _offDeckTimer >= OffDeckRecoverySeconds;

        if (fellOffDeck || reversingOffCourse || stalled)
            RejoinToSafeLane();
    }

    private void RejoinToSafeLane()
    {
        if (!IsInstanceValid(_kart))
            return;

        float rejoinZ = Mathf.Max(Settings.StartZ, Settings.StartZ + DistanceMeters - RejoinBackDistance);
        float laneX = GetSafeLaneX(rejoinZ);
        Vector3 pos = new Vector3(laneX, RejoinHeight, rejoinZ);
        _kart.GlobalPosition = pos;
        _kart.LinearVelocity = new Vector3(0.0f, 0.0f, Settings.OpeningSpeed * 0.65f);
        _kart.AngularVelocity = Vector3.Zero;
        _kart.Rotation = Vector3.Zero;
        _kart.ResetPhysicsInterpolation();

        _intentTimer = 0;
        _lastProgressZ = rejoinZ;
        _wrongWaySeconds = 0;
        _idleProgressSeconds = 0.0f;
        _offDeckTimer = 0.0f;
        IsBoosting = false;
        Multiplier = 1;
        _chainTimer = 0.0f;
        _chainInGrace = false;
        _invulnerabilityTimer = Mathf.Max(_invulnerabilityTimer, 0.75f);
        RecoveryCount++;
        GD.Print($"Road rejoin {RecoveryCount} seed={RunSeed} time={ElapsedSeconds:F2} best={DistanceMeters:F1} pos={pos}");
    }

    private float GetSafeLaneX(float z)
    {
        int lanes = Mathf.Max(1, Settings.LaneCount);
        float laneWidth = Settings.LaneWidth;
        float centerOffset = (lanes - 1) * 0.5f;
        int preferred = Mathf.Clamp(Mathf.RoundToInt(_lastLaneX / laneWidth + centerOffset), 0, lanes - 1);
        bool[] blocked = new bool[lanes];

        EndlessRoadStreamer streamer = EndlessRoadStreamer.Instance;
        if (streamer != null)
        foreach (EndlessRoadChunk chunk in streamer.ActiveChunks)
        {
            foreach (Node child in chunk.GetChildren())
            {
                if (child is EndlessRoadTraffic traffic)
                {
                    if (traffic.GlobalPosition.Z < z - 10f || traffic.GlobalPosition.Z > z + RejoinBackDistance + 12f)
                        continue;
                    int lane = Mathf.Clamp(Mathf.RoundToInt(traffic.GlobalPosition.X / laneWidth + centerOffset), 0, lanes - 1);
                    blocked[lane] = true;
                }
                else if (child is EndlessRoadHazard hazard)
                {
                    if (hazard.GlobalPosition.Z < z - 8f || hazard.GlobalPosition.Z > z + RejoinBackDistance + 12f)
                        continue;
                    int lane = Mathf.Clamp(Mathf.RoundToInt(hazard.GlobalPosition.X / laneWidth + centerOffset), 0, lanes - 1);
                    blocked[lane] = true;
                }
            }
        }

        if (EndlessRoadRivalDirector.Instance is { } director)
            foreach (var rival in director.Rivals)
                if (IsInstanceValid(rival) && Mathf.Abs(rival.GlobalPosition.Z - z) < 9)
                    blocked[Mathf.Clamp(Mathf.RoundToInt(rival.GlobalPosition.X / laneWidth + centerOffset), 0, lanes - 1)] = true;
        int bestLane = preferred;
        int bestDist = int.MaxValue;
        for (int lane = 0; lane < lanes; lane++)
        {
            if (blocked[lane])
                continue;
            int dist = Mathf.Abs(lane - preferred);
            if (dist < bestDist)
            {
                bestDist = dist;
                bestLane = lane;
            }
        }

        return (bestLane - centerOffset) * laneWidth;
    }

    internal bool CanAwardPlayerPackAction()
    {
        if (State != RunState.Running || Health <= 0.0f || !IsInstanceValid(_kart))
            return false;
        if (!_kart.GetControlsEnabled())
            return false;

        float forwardSpeed = _kart.LinearVelocity.Dot(_kart.GlobalTransform.Basis.Z);
        bool moving = forwardSpeed >= 8.0f;
        bool madeProgressRecently = _idleProgressSeconds <= 0.6f;
        bool recentDodge = EndlessRoadScoreSystem.Instance?.HasRecentDodge ?? false;
        bool recentAttack = EndlessRoadScoreSystem.Instance?.HasRecentAttack ?? false;
        return HasRecentInput && madeProgressRecently && (recentAttack || (moving && recentDodge));
    }

    internal bool RegisterProgressScore(float minDistanceMeters = 0.0f)
    {
        if (State != RunState.Running || Health <= 0.0f || !IsInstanceValid(_kart))
            return false;
        if (!_kart.GetControlsEnabled())
            return false;

        float z = _kart.GlobalPosition.Z;
        bool hasProgress = z >= Settings.StartZ + DistanceMeters - 0.75f && DistanceMeters >= minDistanceMeters;
        if (!hasProgress)
            return false;

        return _kart.LinearVelocity.Z >= 3f && _idleProgressSeconds <= 0.6f;
    }

    public void ApplyImpact(Kart.ImpactSeverity severity)
    {
        if (State != RunState.Running || _invulnerabilityTimer > 0.0f)
            return;

        if (IsInstanceValid(_kart))
        {
            if (_kart.VehicleOption == 1 && severity == Kart.ImpactSeverity.Glance)
                return;
            if (_kart.SlipstreamGraceTimer > 0.0f)
                return;
        }

        float damage = severity switch
        {
            Kart.ImpactSeverity.Glance => Settings.ImpactDamageGlance,
            Kart.ImpactSeverity.Bump => Settings.ImpactDamageBump,
            Kart.ImpactSeverity.Crash => Settings.ImpactDamageCrash,
            _ => Settings.ImpactDamageBump
        };

        // The cab can coast during the wreck animation. Finish at the impact point.
        DistanceMeters = Mathf.Max(DistanceMeters, _kart.GlobalPosition.Z - Settings.StartZ);
        // A fatal impact stops distance updates, so bank any split reached exactly here.
        _pace.Update(0.0f, DistanceMeters);
        // Pacifist Expressway counts every damaging impact, but only those landed before the
        // 2,500 m line: a crash after crossing cannot take the clean run back.
        if (DistanceMeters < PacifistDistanceMeters)
            _impactsBeforePacifistCrossing++;
        Health = Mathf.Max(0.0f, Health - damage * _kart.DamageScale);
        IsBoosting = false;
        _stateTimer = Mathf.Max(0.45f, severity == Kart.ImpactSeverity.Crash ? 1.2f : 0.7f);
        Multiplier = Mathf.Max(1, Multiplier - 2);
        _chainTimer = Multiplier > 1 ? ChainDecayStepSeconds : 0;
        _chainInGrace = false;
        SetState(RunState.ImpactRecovery);
    }

    public void AddScore(int basePoints)
    {
        AddScoreInternal(basePoints, true);
    }

    public void AddBonusScore(int basePoints)
    {
        AddScoreInternal(basePoints, false);
    }

    private void AddScoreInternal(int basePoints, bool extendChain)
    {
        if (State != RunState.Running || Health <= 0 || basePoints <= 0) return;
        float multScale = DistrictRules.SectorScoreMultiplier(CurrentSector);
        int awarded = Mathf.RoundToInt(basePoints * Multiplier * multScale);
        Score += awarded;
        if (!extendChain)
            return;

        Multiplier = Mathf.Min(Settings.MaxMultiplier, Multiplier + 1);
        _chainTimer = ChainGraceSeconds;
        _chainInGrace = true;
    }

    public void AddBoost(float amount)
    {
        if (amount <= 0.0f)
            return;

        float sectorBoost = amount * DistrictRules.SectorDriftBoostMultiplier(CurrentSector);
        Boost = Mathf.Min(Settings.BoostMaxCharge, Boost + sectorBoost);
    }

    public void ActivateBoost()
    {
        if (State == RunState.Running && BoostReady)
            IsBoosting = true;
    }
}
