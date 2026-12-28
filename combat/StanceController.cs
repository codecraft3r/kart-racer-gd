using Godot;
using System;

/// <summary>
/// Method-driven combat stance machine for the driver.
///
/// It never reads the Input singleton: the parent feeds held/pressed state through
/// <see cref="SetAimHeld"/>, <see cref="SetFireHeld"/>, <see cref="SetExitHeld"/> and
/// <see cref="SetMoveInput"/>. The controller then exposes the values the Kart,
/// camera, HUD and weapon runtime need (<see cref="WantsHandbrake"/>,
/// <see cref="SteeringAuthorityScale"/>, <see cref="ThrottleScale"/>,
/// <see cref="BlocksDriveInput"/>, <see cref="WantsGunOut"/>) plus C# events for
/// stance changes, shot requests, recall and knockdown consequences.
///
/// States: Driving, GunOut, BrakingToExit, StreetStance, ReturnDash and KnockedDown.
/// </summary>
public partial class StanceController : Node
{
    public enum ReturnReason
    {
        Manual,
        Knockdown,
        CabDistance,
        CabWrecked,
        CabLost
    }

    private static readonly Vector3 ProjectForward = new(0.0f, 0.0f, 1.0f);

    private Kart _kart;
    private DriverRig _driverRig;
    private DriverActor _driverActor;
    private Node3D _doorAnchor;
    private Node3D _gunnerAnchor;

    private CombatStance _stance = CombatStance.Driving;
    private bool _aimHeld;
    private bool _fireHeld;
    private bool _exitHeld;
    private bool _firePressed;
    private bool _exitPressed;
    private Vector2 _moveInput;
    private Vector3 _aimDirection = ProjectForward;
    private Vector3 _aimTargetPoint;
    private bool _hasAimTarget;

    private bool _quickFire;
    private bool _weaponAutomatic;
    private string _weaponId = string.Empty;
    private float _aimGraceTimer;
    private float _quickFireTimer;
    private float _fireRepeatTimer;
    private float _exitHoldTime;

    private float _knockdownTimer;
    private float _dashDelay;
    private bool _dashStarted;
    private float _returnElapsed;
    private float _returnDuration;
    private ReturnReason _returnReason;

    [ExportGroup("Gun-Out")]
    [Export] public float AimReleaseGrace { get; set; } = 0.16f;
    [Export] public float QuickFireSeconds { get; set; } = 0.24f;
    [Export] public float FireRepeatSeconds { get; set; } = 0.12f;

    [ExportGroup("Brake To Exit")]
    [Export] public float ExitSpeedThreshold { get; set; } = 2.0f;
    [Export] public float AutoBrakeDeceleration { get; set; } = 16.0f;
    [Export] public float ParkingDeceleration { get; set; } = 10.0f;
    [Export] public float HandbrakeYawDamping { get; set; } = 2.4f;
    [Export] public float MaxHandbrakeYawTorque { get; set; } = 6.0f;
    [Export] public bool CancelBrakeOnRelease { get; set; } = true;
    [Export] public float ExitHoldFloorSeconds { get; set; } = 0.10f;

    [ExportGroup("Return")]
    [Export] public float ReturnDashSpeed { get; set; } = 10.0f;
    [Export] public float ReturnDashMinSeconds { get; set; } = 0.20f;
    [Export] public float ReturnDashMaxSeconds { get; set; } = 0.65f;
    [Export] public float RecallDistance { get; set; } = 10.0f;
    [Export] public float RecallRetrySeconds { get; set; } = 0.5f;

    [ExportGroup("Knockdown")]
    [Export] public float KnockdownRecallDelay { get; set; } = 0.6f;
    [Export] public int KnockdownCabDamage { get; set; } = 15;
    [Export] public float KnockdownCabStun { get; set; } = 1.5f;

    /// <summary>Current stance, safe to read from camera/HUD code at any time.</summary>
    public CombatStance CurrentStance => _stance;

    /// <summary>Last world aim direction supplied by the parent.</summary>
    public Vector3 AimDirection => _aimDirection;

    /// <summary>Last world aim point supplied by the parent, or a point along the aim ray.</summary>
    public Vector3 AimTargetPoint => _hasAimTarget ? _aimTargetPoint : AimOrigin() + _aimDirection * 30.0f;

    /// <summary>The on-foot driver while Street Stance / return / knockdown is active, else null.</summary>
    public DriverActor ActiveDriverActor => _driverActor != null && GodotObject.IsInstanceValid(_driverActor) && _driverActor.IsActive
        ? _driverActor
        : null;

    /// <summary>The shared driver presentation rig, seated or standing.</summary>
    public DriverRig DriverRig => _driverRig;

    /// <summary>Reason for the most recent recall.</summary>
    public ReturnReason LastReturnReason => _returnReason;

    public bool WantsHandbrake { get; private set; }
    public float SteeringAuthorityScale { get; private set; } = 1.0f;
    public float ThrottleScale { get; private set; } = 1.0f;
    public bool BlocksDriveInput { get; private set; }
    public bool WantsGunOut { get; private set; }

    /// <summary>
    /// True on a peer that only presents server-authored stance. The controller then
    /// skips every transition and never simulates handbrake/driver movement; callers
    /// apply authoritative events through <see cref="ApplyReplicatedStance"/>.
    /// </summary>
    public bool ReplicatedPresentation { get; set; }

    public Vector3 MuzzleWorldPosition => _driverRig != null && GodotObject.IsInstanceValid(_driverRig)
        ? _driverRig.MuzzleWorldPosition
        : AimOrigin();

    /// <summary>Raised whenever the stance changes. The argument is the new stance.</summary>
    public event Action<CombatStance> StanceChanged;

    /// <summary>Raised once per requested shot; WeaponRuntime decides whether it can fire.</summary>
    public event Action ShotRequested;

    /// <summary>Raised when a recall starts, with the reason.</summary>
    public event Action<ReturnReason> ReturnStarted;

    /// <summary>Raised when the driver is back in the cab and control resumes.</summary>
    public event Action ReturnCompleted;

    /// <summary>Raised with the world impulse applied to the driver on knockdown.</summary>
    public event Action<Vector3> DriverKnockedDown;

    /// <summary>Raised after the knockdown delay: (hull damage, stun seconds) for the cab.</summary>
    public event Action<int, float> CabPenaltyRequested;

    public override void _Ready()
    {
        SetProcess(false);
        SetPhysicsProcess(_kart != null);
        RefreshAuthorityScales();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!HasKart())
        {
            _firePressed = false;
            _exitPressed = false;
            return;
        }

        float dt = (float)delta;
        bool firePressed = _firePressed;
        bool exitPressed = _exitPressed;
        _firePressed = false;
        _exitPressed = false;

        UpdateRigPlacement();
        if (_driverRig != null && GodotObject.IsInstanceValid(_driverRig))
            _driverRig.SetAim(_aimDirection);

        if (ReplicatedPresentation)
            return;

        switch (_stance)
        {
            case CombatStance.GunOut:
                TickGunOut(dt, firePressed, exitPressed);
                break;
            case CombatStance.BrakingToExit:
                TickBrakingToExit(dt, exitPressed);
                break;
            case CombatStance.StreetStance:
                TickStreetStance(dt, firePressed, exitPressed);
                break;
            case CombatStance.ReturnDash:
                TickReturnDash(dt);
                break;
            case CombatStance.KnockedDown:
                TickKnockedDown(dt);
                break;
            default:
                TickDriving(firePressed, exitPressed);
                break;
        }

        ApplyHandbrake(dt);
    }

    public override void _ExitTree()
    {
        SetPhysicsProcess(false);
        SetProcess(false);
        UnsubscribeDriver();
        _kart = null;
        _driverRig = null;
        _driverActor = null;
        _doorAnchor = null;
        _gunnerAnchor = null;
    }

    // --- wiring ---

    /// <summary>One-call wiring used by the cab spawn path.</summary>
    public void Configure(Kart kart, DriverRig driverRig, DriverActor driverActor, Node3D doorAnchor = null, Node3D gunnerAnchor = null)
    {
        SetKart(kart);
        SetDriverRig(driverRig);
        SetDriverActor(driverActor);
        SetDoorAnchor(doorAnchor);
        SetGunnerAnchor(gunnerAnchor);
    }

    public void SetKart(Kart kart)
    {
        _kart = kart;
        SetPhysicsProcess(_kart != null);
        SyncBakedDriverPresentation(_stance);
    }

    public void SetDriverRig(DriverRig rig)
    {
        _driverRig = rig;
        if (_driverRig != null && GodotObject.IsInstanceValid(_driverRig))
            _driverRig.SetStance(_stance);
        SyncBakedDriverPresentation(_stance);
    }

    public void SetDriverActor(DriverActor actor)
    {
        if (_driverActor == actor)
            return;

        UnsubscribeDriver();
        _driverActor = actor;
        SubscribeDriver();
    }

    /// <summary>Authored driver-door anchor. Falls back to an offset from the cab.</summary>
    public void SetDoorAnchor(Node3D anchor) => _doorAnchor = anchor;

    /// <summary>Authored gunner shoulder anchor for Gun-Out presentation.</summary>
    public void SetGunnerAnchor(Node3D anchor) => _gunnerAnchor = anchor;

    // --- input contract (the parent maps InputBindings / touch / gamepad to these) ---

    public void SetAimHeld(bool held) => _aimHeld = held;

    public void SetFireHeld(bool held)
    {
        if (held && !_fireHeld)
            _firePressed = true;
        _fireHeld = held;
    }

    /// <summary>Enter/Exit is held: releasing while the cab is still braking cancels.</summary>
    public void SetExitHeld(bool held)
    {
        if (held && !_exitHeld)
            _exitPressed = true;
        _exitHeld = held;
    }

    public void PressExit() => SetExitHeld(true);
    public void ReleaseExit() => SetExitHeld(false);

    public void SetMoveInput(Vector2 input)
    {
        if (input.LengthSquared() > 1.0f)
            input = input.Normalized();
        _moveInput = input;
    }

    public void SetAimDirection(Vector3 worldDirection)
    {
        if (!worldDirection.IsFinite() || worldDirection.LengthSquared() < 1e-6f)
            return;
        _aimDirection = worldDirection.Normalized();
        if (_driverActor != null && GodotObject.IsInstanceValid(_driverActor) && _driverActor.IsActive)
            _driverActor.SetAimDirection(_aimDirection);
    }

    public void SetAimTargetPoint(Vector3 worldPoint)
    {
        _aimTargetPoint = worldPoint;
        _hasAimTarget = true;
    }

    public void ClearAimTarget() => _hasAimTarget = false;

    /// <summary>Convenience adapter for the shared aim solve produced by AimSolver.</summary>
    public void SetAimSolution(in AimSolution solution)
    {
        Vector3 direction = solution.AimPoint - solution.EyeOrigin;
        if (direction.LengthSquared() < 1e-4f)
            direction = solution.TargetPoint - solution.EyeOrigin;
        SetAimDirection(direction);
        SetAimTargetPoint(solution.AimPoint);
    }

    /// <summary>Equips a weapon on the rig and records whether held fire may repeat.</summary>
    public void SetWeapon(string weaponId, bool automatic = false)
    {
        _weaponId = weaponId ?? string.Empty;
        _weaponAutomatic = automatic;
        if (_driverRig != null && GodotObject.IsInstanceValid(_driverRig))
            _driverRig.SetWeapon(_weaponId);
    }

    public void SetAutomaticWeapon(bool automatic) => _weaponAutomatic = automatic;

    /// <summary>Lets the parent flash the muzzle after the weapon runtime accepts a shot.</summary>
    public void NotifyShotFired()
    {
        if (_driverRig != null && GodotObject.IsInstanceValid(_driverRig))
            _driverRig.ShowMuzzleFlash();
    }

    // --- forced transitions ---

    /// <summary>
    /// Recall or cancel combat. From Street Stance / knockdown this starts the return dash;
    /// from Gun-Out it ducks back into Driving. The parent calls this on cab wreck or loss.
    /// </summary>
    public void ForceReturn(ReturnReason reason = ReturnReason.Manual)
    {
        switch (_stance)
        {
            case CombatStance.StreetStance:
            case CombatStance.KnockedDown:
                BeginReturnDash(reason);
                break;
            case CombatStance.GunOut:
            case CombatStance.BrakingToExit:
                EnterDriving();
                break;
        }
    }

    public void NotifyCabWrecked() => ForceReturn(ReturnReason.CabWrecked);

    /// <summary>External ram or scripted hit on the on-foot driver.</summary>
    public void ApplyDriverKnockdown(Vector3 impulse)
    {
        if (_stance != CombatStance.StreetStance)
            return;
        BeginKnockdown(impulse);
    }

    /// <summary>
    /// Applies a server-authored stance on a presentation-only peer. It updates the
    /// rig, authority scales and listeners exactly like a local transition, but runs
    /// no input, timers or handbrake.
    /// </summary>
    public void ApplyReplicatedStance(CombatStance stance)
    {
        bool changed = _stance != stance;
        _stance = stance;
        _quickFire = false;
        _quickFireTimer = 0.0f;
        _aimGraceTimer = 0.0f;
        _fireRepeatTimer = 0.0f;
        _exitHoldTime = 0.0f;
        RefreshAuthorityScales();
        if (_driverRig != null && GodotObject.IsInstanceValid(_driverRig))
            _driverRig.SetStance(stance);
        SyncBakedDriverPresentation(stance);
        if (stance is not (CombatStance.StreetStance or CombatStance.ReturnDash or CombatStance.KnockedDown)
            && _driverActor != null && GodotObject.IsInstanceValid(_driverActor) && _driverActor.IsActive)
            _driverActor.Deactivate();
        if (changed)
            StanceChanged?.Invoke(stance);
    }

    // --- state handlers ---

    private void TickDriving(bool firePressed, bool exitPressed)
    {
        if (exitPressed)
        {
            EnterBrakingToExit();
            return;
        }

        if (_aimHeld || firePressed || (_fireHeld && _weaponAutomatic))
        {
            EnterGunOut(!_aimHeld);
            if (firePressed || (_fireHeld && _weaponAutomatic))
                RequestShot();
        }
    }

    private void TickGunOut(float dt, bool firePressed, bool exitPressed)
    {
        if (exitPressed)
        {
            EnterBrakingToExit();
            return;
        }

        if (_quickFire)
        {
            _quickFireTimer -= dt;
            if (_quickFireTimer <= 0.0f)
            {
                _quickFire = false;
                if (!_aimHeld && !(_weaponAutomatic && _fireHeld))
                {
                    EnterDriving();
                    return;
                }
            }
        }

        if (!_aimHeld && !_quickFire)
        {
            _aimGraceTimer += dt;
            if (_aimGraceTimer >= AimReleaseGrace)
            {
                EnterDriving();
                return;
            }
        }
        else
        {
            _aimGraceTimer = 0.0f;
        }

        if (firePressed)
        {
            RequestShot();
            _fireRepeatTimer = FireRepeatSeconds;
        }

        if (_weaponAutomatic && _fireHeld)
        {
            _fireRepeatTimer -= dt;
            if (_fireRepeatTimer <= 0.0f)
            {
                RequestShot();
                _fireRepeatTimer = FireRepeatSeconds;
            }
        }
        else
        {
            _fireRepeatTimer = 0.0f;
        }
    }

    private void TickBrakingToExit(float dt, bool exitPressed)
    {
        if (_exitHeld)
            _exitHoldTime += dt;

        // A second press cancels immediately; releasing after the short floor also
        // cancels while the cab is still moving.
        bool released = CancelBrakeOnRelease && !_exitHeld && _exitHoldTime >= ExitHoldFloorSeconds;
        if (exitPressed || released)
        {
            EnterDriving();
            return;
        }

        if (PlanarSpeed() <= ExitSpeedThreshold)
            EnterStreetStance();
    }

    private void TickStreetStance(float dt, bool firePressed, bool exitPressed)
    {
        if (_driverActor != null && GodotObject.IsInstanceValid(_driverActor) && _driverActor.IsActive)
        {
            _driverActor.SetMoveInput(_moveInput);
            _driverActor.SetAimDirection(_aimDirection);
            _driverActor.SetAiming(_aimHeld);
        }

        if (exitPressed)
        {
            BeginReturnDash(ReturnReason.Manual);
            return;
        }

        if (firePressed)
        {
            RequestShot();
            _fireRepeatTimer = FireRepeatSeconds;
        }

        if (_weaponAutomatic && _fireHeld)
        {
            _fireRepeatTimer -= dt;
            if (_fireRepeatTimer <= 0.0f)
            {
                RequestShot();
                _fireRepeatTimer = FireRepeatSeconds;
            }
        }
        else
        {
            _fireRepeatTimer = 0.0f;
        }

        if (!HasKart())
        {
            ForceReturn(ReturnReason.CabLost);
            return;
        }

        if (_driverActor == null || !GodotObject.IsInstanceValid(_driverActor) || !_driverActor.IsActive)
            return;

        Vector3 offset = _driverActor.GlobalPosition - _kart.GlobalPosition;
        offset.Y = 0.0f;
        if (offset.Length() > RecallDistance)
            ForceReturn(ReturnReason.CabDistance);
        else if (_driverActor.GlobalPosition.Y < _kart.GlobalPosition.Y - 8.0f)
            ForceReturn(ReturnReason.CabLost);
    }

    private void TickReturnDash(float dt)
    {
        if (!_dashStarted)
        {
            if (_dashDelay > 0.0f)
            {
                _dashDelay -= dt;
                if (_dashDelay > 0.0f)
                    return;
            }

            if (TryStartReturnDash())
                _dashStarted = true;
            else
                _dashDelay = RecallRetrySeconds;
            return;
        }

        _returnElapsed += dt;
        // The actor raises ReturnDashCompleted; this timeout is only a safety net
        // for a blocked or externally cancelled dash.
        if (_returnElapsed > _returnDuration + 1.0f)
            CompleteReturn();
    }

    private void TickKnockedDown(float dt)
    {
        _knockdownTimer -= dt;
        if (_knockdownTimer > 0.0f)
            return;

        CabPenaltyRequested?.Invoke(KnockdownCabDamage, KnockdownCabStun);
        BeginReturnDash(ReturnReason.Knockdown);
    }

    // --- transitions ---

    private void EnterDriving()
    {
        _quickFire = false;
        _quickFireTimer = 0.0f;
        _aimGraceTimer = 0.0f;
        _fireRepeatTimer = 0.0f;
        _exitHoldTime = 0.0f;
        SetStance(CombatStance.Driving);
    }

    private void EnterGunOut(bool quickFire)
    {
        _quickFire = quickFire;
        _quickFireTimer = quickFire ? QuickFireSeconds : 0.0f;
        _aimGraceTimer = 0.0f;
        _fireRepeatTimer = 0.0f;
        SetStance(CombatStance.GunOut);
    }

    private void EnterBrakingToExit()
    {
        _exitHoldTime = 0.0f;
        SetStance(CombatStance.BrakingToExit);
    }

    private void EnterStreetStance()
    {
        _quickFire = false;
        _exitHoldTime = 0.0f;
        SetStance(CombatStance.StreetStance);

        if (_driverActor == null || !GodotObject.IsInstanceValid(_driverActor))
            return;

        Vector3 door = DoorAnchorWorld();
        Vector3 outward = door - _kart.GlobalPosition;
        outward.Y = 0.0f;
        outward = outward.LengthSquared() > 0.01f ? outward.Normalized() : _kart.GlobalTransform.Basis.X;
        Vector3 spawn = door + outward * 0.75f;
        spawn.Y = _kart.GlobalPosition.Y;
        Basis facing = new(Vector3.Up, Mathf.Atan2(outward.X, outward.Z));

        _driverActor.BindKart(_kart);
        _driverActor.Activate(new Transform3D(facing, spawn));
        _driverActor.SetAimDirection(_aimDirection);
        _driverActor.SetMoveInput(Vector2.Zero);
    }

    private void BeginReturnDash(ReturnReason reason)
    {
        if (_stance == CombatStance.ReturnDash)
            return;

        SetStance(CombatStance.ReturnDash);
        _returnReason = reason;
        _returnElapsed = 0.0f;
        _dashDelay = 0.0f;
        _dashStarted = false;
        _returnDuration = ReturnDashMinSeconds;
        ReturnStarted?.Invoke(reason);

        if (_driverActor == null || !GodotObject.IsInstanceValid(_driverActor) || !_driverActor.IsActive
            || _kart == null || !GodotObject.IsInstanceValid(_kart))
        {
            CompleteReturn();
        }
    }

    private bool TryStartReturnDash()
    {
        if (_driverActor == null || !GodotObject.IsInstanceValid(_driverActor) || !_driverActor.IsActive)
            return false;

        Vector3 start = _driverActor.GlobalPosition;
        Vector3 door = DoorAnchorWorld();
        if (IsPathClear(start, door))
            return StartReturnDash(door);

        Vector3 opposite = OppositeDoorTarget(door);
        if (IsPathClear(start, opposite))
            return StartReturnDash(opposite);

        return false;
    }

    private bool StartReturnDash(Vector3 target)
    {
        float distance = _driverActor.GlobalPosition.DistanceTo(target);
        _returnDuration = Mathf.Clamp(distance / Mathf.Max(1.0f, ReturnDashSpeed), ReturnDashMinSeconds, ReturnDashMaxSeconds);
        _returnElapsed = 0.0f;
        _driverActor.BeginReturnDash(target, _returnDuration);
        return true;
    }

    private void CompleteReturn()
    {
        if (_driverActor != null && GodotObject.IsInstanceValid(_driverActor))
        {
            _driverActor.CancelReturnDash();
            // A knockout is a setback, not a loss: restore health only when the
            // driver actually went down. A ram knockdown keeps its remaining HP.
            if (_driverActor.Health <= 0)
                _driverActor.Revive();
            _driverActor.Deactivate();
        }

        _dashDelay = 0.0f;
        _dashStarted = false;
        _returnElapsed = 0.0f;
        bool hasKart = _kart != null && GodotObject.IsInstanceValid(_kart);
        SetStance(hasKart && _aimHeld ? CombatStance.GunOut : CombatStance.Driving);
        if (hasKart && _aimHeld)
            _aimGraceTimer = 0.0f;

        ReturnCompleted?.Invoke();
    }

    private void BeginKnockdown(Vector3 impulse)
    {
        if (_stance != CombatStance.StreetStance)
            return;

        Vector3 push = impulse;
        if (push.LengthSquared() < 0.01f)
        {
            Vector3 away = -_aimDirection;
            away.Y = 0.0f;
            if (away.LengthSquared() < 0.01f)
                away = -ProjectForward;
            push = away.Normalized() * 5.5f + Vector3.Up * 1.5f;
        }

        SetStance(CombatStance.KnockedDown);
        _knockdownTimer = KnockdownRecallDelay;
        if (_driverActor != null && GodotObject.IsInstanceValid(_driverActor))
            _driverActor.Knockdown(push);
        DriverKnockedDown?.Invoke(push);
    }

    private void SetStance(CombatStance next)
    {
        if (_stance == next)
            return;

        _stance = next;
        RefreshAuthorityScales();
        if (_driverRig != null && GodotObject.IsInstanceValid(_driverRig))
            _driverRig.SetStance(next);
        SyncBakedDriverPresentation(next);
        StanceChanged?.Invoke(next);
    }

    private void SyncBakedDriverPresentation(CombatStance stance)
    {
        if (_kart != null && GodotObject.IsInstanceValid(_kart))
            _kart.SetBakedDriverHidden(stance != CombatStance.Driving);
    }

    private void RefreshAuthorityScales()
    {
        switch (_stance)
        {
            case CombatStance.GunOut:
                WantsHandbrake = false;
                SteeringAuthorityScale = 0.8f;
                ThrottleScale = 0.75f;
                BlocksDriveInput = false;
                WantsGunOut = true;
                break;
            case CombatStance.BrakingToExit:
            case CombatStance.StreetStance:
            case CombatStance.ReturnDash:
            case CombatStance.KnockedDown:
                WantsHandbrake = true;
                SteeringAuthorityScale = 0.0f;
                ThrottleScale = 0.0f;
                BlocksDriveInput = true;
                WantsGunOut = false;
                break;
            default:
                WantsHandbrake = false;
                SteeringAuthorityScale = 1.0f;
                ThrottleScale = 1.0f;
                BlocksDriveInput = false;
                WantsGunOut = false;
                break;
        }
    }

    private void RequestShot()
    {
        if (_stance is not (CombatStance.GunOut or CombatStance.StreetStance))
            return;
        ShotRequested?.Invoke();
    }

    // --- cab coupling ---

    /// <summary>
    /// Bounded handbrake applied by the controller itself. It only pushes against
    /// existing motion, never adds any, and stops touching the body once velocity and
    /// yaw are effectively zero so it cannot fight Jolt at rest.
    /// </summary>
    private void ApplyHandbrake(float dt)
    {
        if (!WantsHandbrake || _kart == null || !GodotObject.IsInstanceValid(_kart) || !IsAuthority())
            return;

        Vector3 velocity = _kart.LinearVelocity;
        Vector3 planar = new(velocity.X, 0.0f, velocity.Z);
        float speed = planar.Length();
        float yaw = _kart.AngularVelocity.Y;

        if (speed > 0.06f)
        {
            float deceleration = _stance == CombatStance.BrakingToExit ? AutoBrakeDeceleration : ParkingDeceleration;
            Vector3 deltaVelocity = planar / speed * Mathf.Min(deceleration * dt, speed);
            _kart.ApplyCentralImpulse(-deltaVelocity * _kart.Mass);
        }

        if (Mathf.Abs(yaw) > 0.02f)
        {
            float maxDelta = MaxHandbrakeYawTorque * dt;
            float delta = Mathf.Clamp(yaw, -maxDelta, maxDelta);
            _kart.ApplyTorque(new Vector3(0.0f, -delta * _kart.Mass * HandbrakeYawDamping, 0.0f));
        }

        if (speed > 0.06f || Mathf.Abs(yaw) > 0.02f)
            _kart.Sleeping = false;
    }

    private bool IsAuthority()
    {
        MultiplayerApi api = _kart.Multiplayer;
        return !api.HasMultiplayerPeer()
            || api.MultiplayerPeer is OfflineMultiplayerPeer
            || api.IsServer();
    }

    private float PlanarSpeed()
    {
        if (_kart == null || !GodotObject.IsInstanceValid(_kart))
            return 0.0f;
        Vector3 velocity = _kart.LinearVelocity;
        return new Vector2(velocity.X, velocity.Z).Length();
    }

    private bool HasKart()
    {
        if (_kart != null && GodotObject.IsInstanceValid(_kart) && _kart.IsInsideTree())
            return true;
        _kart = null;
        SetPhysicsProcess(false);
        return false;
    }

    private Vector3 AimOrigin() => HasKart() ? _kart.GlobalPosition + Vector3.Up : Vector3.Up;

    private Vector3 DoorAnchorWorld()
    {
        if (_doorAnchor != null && GodotObject.IsInstanceValid(_doorAnchor))
            return _doorAnchor.GlobalPosition;
        if (_kart == null || !GodotObject.IsInstanceValid(_kart))
            return Vector3.Zero;
        return _kart.GlobalPosition + _kart.GlobalTransform.Basis.X * 0.95f + Vector3.Up * 0.05f;
    }

    private Vector3 OppositeDoorTarget(Vector3 door)
    {
        if (_kart == null || !GodotObject.IsInstanceValid(_kart))
            return door;
        Vector3 local = _kart.ToLocal(door);
        local.X = -local.X;
        return _kart.ToGlobal(local);
    }

    /// <summary>
    /// One shape cast decides whether the hop path is clear. It runs only when a return
    /// starts (or retries after 0.5 s), never per frame.
    /// </summary>
    private bool IsPathClear(Vector3 from, Vector3 to)
    {
        if (_kart == null || !GodotObject.IsInstanceValid(_kart))
            return true;

        PhysicsDirectSpaceState3D space = _kart.GetWorld3D()?.DirectSpaceState;
        if (space == null)
            return true;

        Vector3 motion = to - from;
        if (motion.LengthSquared() < 0.01f)
            return true;

        using var shape = new SphereShape3D { Radius = 0.32f };
        var exclude = new Godot.Collections.Array<Rid>();
        if (_kart is CollisionObject3D collider)
            exclude.Add(collider.GetRid());
        using var query = new PhysicsShapeQueryParameters3D
        {
            Shape = shape,
            Transform = new Transform3D(Basis.Identity, from + Vector3.Up * 0.85f),
            Motion = motion,
            CollisionMask = 1,
            Margin = 0.02f,
            Exclude = exclude
        };

        float[] result = space.CastMotion(query);
        return result.Length < 2 || result[1] >= 0.999f;
    }

    private void UpdateRigPlacement()
    {
        if (_driverRig == null || !GodotObject.IsInstanceValid(_driverRig) || _stance == CombatStance.Driving)
            return;

        if (_driverActor != null && GodotObject.IsInstanceValid(_driverActor) && _driverActor.IsActive
            && _driverActor.PresentationAnchor != null
            && _stance is CombatStance.StreetStance or CombatStance.ReturnDash or CombatStance.KnockedDown)
        {
            _driverRig.GlobalTransform = _driverActor.PresentationAnchor.GlobalTransform;
        }
        else if (_gunnerAnchor != null && GodotObject.IsInstanceValid(_gunnerAnchor))
        {
            // The authored anchor is a shoulder point, so drop the rig by its aim-pivot
            // height instead of putting the driver's feet on the window sill.
            Transform3D anchor = _gunnerAnchor.GlobalTransform;
            Vector3 origin = anchor.Origin - anchor.Basis.Y.Normalized() * _driverRig.AimPivotLocalHeight;
            _driverRig.GlobalTransform = new Transform3D(anchor.Basis, origin);
        }
        else if (_kart != null && GodotObject.IsInstanceValid(_kart))
        {
            // No authored anchor: park the window rig just outside the driver's side.
            Basis basis = _kart.GlobalTransform.Basis.Orthonormalized();
            Vector3 origin = _kart.GlobalPosition + basis * new Vector3(0.55f, 0.35f, 0.15f);
            _driverRig.GlobalTransform = new Transform3D(basis, origin);
        }
    }

    private void SubscribeDriver()
    {
        if (_driverActor == null)
            return;
        _driverActor.KnockedOut += OnDriverKnockedOut;
        _driverActor.ReturnDashCompleted += OnReturnDashCompleted;
        _driverActor.TetherExceeded += OnTetherExceeded;
    }

    private void UnsubscribeDriver()
    {
        if (_driverActor == null)
            return;
        _driverActor.KnockedOut -= OnDriverKnockedOut;
        _driverActor.ReturnDashCompleted -= OnReturnDashCompleted;
        _driverActor.TetherExceeded -= OnTetherExceeded;
    }

    private void OnDriverKnockedOut()
    {
        if (_stance == CombatStance.StreetStance)
            BeginKnockdown(Vector3.Zero);
    }

    private void OnReturnDashCompleted()
    {
        if (_stance == CombatStance.ReturnDash)
            CompleteReturn();
    }

    private void OnTetherExceeded()
    {
        if (_stance == CombatStance.StreetStance)
            ForceReturn(ReturnReason.CabDistance);
    }
}
