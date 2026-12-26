using Godot;
using System;

/// <summary>
/// Burnout Paradise-style scoring: near-miss, drift, drafting, takedown, boost.
/// Lives alongside EndlessRoadMode so scoring survives even if mode is idle.
/// </summary>
public partial class EndlessRoadScoreSystem : Node
{
    public static EndlessRoadScoreSystem Instance { get; private set; }

    // Fixed storage for the bodies currently passing through the sensor.
    private const int MaxOverlaps = 12;
    private readonly Pass[] _passes = new Pass[MaxOverlaps];
    private struct Pass
    {
        public Node3D Body;
        public float Gap;
        public bool Crossed;
        public bool PassedOnRight;
        public ulong Seen;
    }

    private float _draftTimer;
    public bool IsDrafting => _draftTimer > 0.1f;
    private Kart _kart;

    private const float DriftAwardIntervalSeconds = 1.0f;
    private const int DriftPointsPerAward = 18;
    private const float RecentActionWindowSeconds = 1.5f;

    // Keep hit buffers native. These casts run manually, only while driving.
    private readonly ShapeCast3D _nearMiss = new()
    {
        Enabled = false, CollisionMask = uint.MaxValue, MaxResults = MaxOverlaps,
        Shape = new BoxShape3D { Size = new Vector3(5f, 1.4f, 10f) }, TargetPosition = Vector3.Zero
    };
    private readonly RayCast3D _draft = new() { Enabled = false, CollisionMask = uint.MaxValue };
    private float _driftAwardTimer;
    private float _recentDodgeTimer;
    private float _recentAttackTimer;

    internal bool HasRecentDodge => _recentDodgeTimer > 0.0f;
    internal bool HasRecentAttack => _recentAttackTimer > 0.0f;

    internal void MarkRecentAttack() => _recentAttackTimer = RecentActionWindowSeconds;

    public override void _Ready()
    {
        if (Instance != null && Instance != this) { QueueFree(); return; }
        Instance = this;
        AddChild(_draft);
        AddChild(_nearMiss);
    }

    public override void _ExitTree()
    {
        BindKart(null);
        if (Instance == this) Instance = null;
    }

    public void BindKart(Kart kart)
    {
        if (IsInstanceValid(_kart)) _kart.BodyEntered -= CancelPass;
        ResetDriving();
        _kart = kart;
        _draft.ClearExceptions();
        _nearMiss.ClearExceptions();
        if (kart == null) return;
        kart.BodyEntered += CancelPass;
        _draft.AddException(kart);
        _nearMiss.AddException(kart);
    }

    private void ResetDriving()
    {
        _draftTimer = _driftAwardTimer = _recentDodgeTimer = _recentAttackTimer = 0f;
        Array.Clear(_passes);
    }

    private void CancelPass(Node body)
    {
        foreach (ref Pass pass in _passes.AsSpan())
            if (pass.Body == body) pass = default;
    }

    // Query each simulated pose once, even on high refresh rate displays.
    public override void _PhysicsProcess(double delta)
    {
        var mode = EndlessRoadMode.Instance;
        if (mode?.State != EndlessRoadMode.RunState.Running || !IsInstanceValid(_kart))
        {
            ResetDriving();
            return;
        }

        float dt = (float)delta;
        _recentDodgeTimer = Mathf.Max(0.0f, _recentDodgeTimer - dt);
        _recentAttackTimer = Mathf.Max(0.0f, _recentAttackTimer - dt);

        // Drift tick: award on a fixed interval. The old per-frame tick was frame-rate
        // dependent and bumped the score multiplier once per frame while drifting.
        if (_kart.CurrentDriftPhase == Kart.DriftPhase.Holding)
        {
            _driftAwardTimer += dt;
            if (_driftAwardTimer >= DriftAwardIntervalSeconds)
            {
                _driftAwardTimer -= DriftAwardIntervalSeconds;
                if (mode.RegisterProgressScore())
                {
                    mode.AddScore(DriftPointsPerAward);
                    mode.AddBoost(mode.Settings.BoostAwardDrift);
                }
            }
        }
        else
        {
            _driftAwardTimer = 0.0f;
        }

        UpdateDrafting(mode, dt);
        UpdateNearMiss(mode);
    }

    private void UpdateDrafting(EndlessRoadMode mode, float dt)
    {
        Vector3 velocity = _kart.LinearVelocity;
        if (velocity.Z < 14f) { _draftTimer = 0f; return; }

        Vector3 forward = _kart.GlobalBasis.Z;
        _draft.GlobalPosition = _kart.GlobalPosition + forward * 1.2f + Vector3.Up * 0.35f;
        _draft.TargetPosition = forward * 9f;
        _draft.ForceRaycastUpdate();
        Node3D lead = _draft.GetCollider() as Node3D;
        Vector3 leadVelocity = lead switch
        {
            EndlessRoadTraffic traffic => traffic.Velocity,
            EndlessRoadRival rival when rival.State != EndlessRoadRival.RivalState.Disabled => rival.LinearVelocity,
            _ => Vector3.Zero
        };

        // Parked barricades have no wake. Require aligned travel behind a moving vehicle.
        Vector3 travel = velocity.Normalized();
        if (leadVelocity.Z > 1f && travel.Dot(leadVelocity.Normalized()) > 0.9f
            && travel.Dot(_kart.GlobalPosition.DirectionTo(lead.GlobalPosition)) > 0.95f)
        {
            _draftTimer += dt;
            if (_draftTimer >= 0.9f)
            {
                if (mode.RegisterProgressScore())
                {
                    mode.AddScore(18);
                    mode.AddBoost(mode.Settings.BoostAwardDraft);
                }
                _draftTimer -= 0.45f;
            }
        }
        else
        {
            _draftTimer = Mathf.Max(0f, _draftTimer - dt * 1.5f);
        }
    }

    private void UpdateNearMiss(EndlessRoadMode mode)
    {
        // The highway runs along +Z. Require an approach, a close crossing
        // and rear clearance, even when the cab is angled during the pass.
        if (_kart.LinearVelocity.Z < 12f)
        {
            Array.Clear(_passes);
            return;
        }

        Vector3 position = _kart.GlobalPosition;
        _nearMiss.GlobalPosition = position + Vector3.Up * 0.35f;
        _nearMiss.ForceShapecastUpdate();
        ulong tick = Engine.GetPhysicsFrames();
        for (int i = 0, count = _nearMiss.GetCollisionCount(); i < count; i++)
        {
            if (_nearMiss.GetCollider(i) is not Node3D body) continue;
            if (body is not EndlessRoadTraffic &&
                body is not EndlessRoadRival { State: not EndlessRoadRival.RivalState.Disabled }) continue;

            Vector3 offset = body.GlobalPosition - position;
            if (Mathf.Abs(offset.Y) > 1.15f) continue;
            int slot = -1;
            for (int j = 0; j < _passes.Length; j++)
            {
                if (_passes[j].Body == body) { slot = j; break; }
                if (_passes[j].Body == null) slot = j;
            }
            if (slot < 0) continue;
            ref Pass pass = ref _passes[slot];
            if (pass.Body == null)
            {
                if (offset.Z < 3.25f) continue;
                pass = new Pass { Body = body, Gap = offset.Z };
            }
            pass.Seen = tick;
            if (pass.Gap > 0 && offset.Z <= 0)
            {
                float side = Mathf.Abs(offset.X);
                // Reject discontinuities from recovery or chunk recycling.
                pass.PassedOnRight = offset.Dot(_kart.GlobalBasis.X) < 0;
                pass.Crossed = side >= 1.4f && side <= 2.2f && pass.Gap - offset.Z < 2.5f;
            }
            pass.Gap = offset.Z;
            if (offset.Z > -3.25f) continue;
            if (pass.Crossed) AwardNearMiss(mode, pass.PassedOnRight);
            pass = default;
        }
        foreach (ref Pass pass in _passes.AsSpan())
            if (pass.Seen != tick) pass = default;
    }

    private void AwardNearMiss(EndlessRoadMode mode, bool right)
    {
        if (!mode.RegisterProgressScore())
            return;
        if (Mathf.Abs(_kart.VisualSteeringInput) > 0.1f || mode.IsBoosting) _recentDodgeTimer = RecentActionWindowSeconds;
        int before = mode.Score;
        mode.AddScore(95);
        mode.AddBoost(mode.Settings.BoostAwardNearMiss);
        mode.RecordNearMiss();
        if (_kart.VehicleOption == 3)
            _kart.TriggerSlipstreamPhase();
        _kart.GetNodeOrNull<VehicleAudioController>("VehicleAudio")?.PassBy(right);
        RetroNeonCabShell.Instance?.PassBy(right);
        RetroNeonCabShell.Instance?.TriggerFloatingCash($"+{mode.Score - before} NEAR MISS! +BOOST", new Color(0.0f, 0.94f, 1.0f));
        RetroNeonCabShell.Instance?.TriggerPassengerSpeech("CLOSE ONE!", new Color(1.0f, 0.9f, 0.2f));
    }
}
