using Godot;
using System;

public partial class TrackCamera : Camera3D
{
    [ExportGroup("Target")]
    [Export] public NodePath TargetVehiclePath;

    [ExportGroup("Follow")]
    [Export] public float FollowSpeed = 10.0f;
    [Export] public float LookAtSpeed = 12.0f;
    [Export] public float BaseDistance = 5.2f;
    [Export] public float BaseHeight = 2.1f;
    [Export] public float SpeedPullback = 2.8f;
    [Export] public float SpeedLift = 0.8f;
    [Export] public float LookHeight = 0.75f;
    [Export] public float LookAheadDistance = 4.5f;
    [Export] public float VelocityHeadingWeight = 0.3f;
    [Export] public float DriftCameraOffset = 0.65f;
    [Export] public float DriftSlipRange = 15.0f;
    [Export] public float DriftAnticipation = 0.35f;
    [Export] public float DriftSmoothing = 7.0f;
    [Export] public float DriftDeadzone = 0.04f;
    [Export] public float ObstructionPadding = 0.35f;
    [Export] public float ObstructionMinClearance = 1.35f;
    [Export] public float AccelerationLag = 0.05f;
    [Export] public float MaxAccelerationLag = 0.35f;
    [Export] public float AccelerationLagSmoothing = 4.0f;

    [ExportGroup("Racing Feel")]
    [Export] public float MaxReferenceSpeed = 46.0f;
    [Export] public float MinFov = 63.0f;
    [Export] public float MaxFov = 78.0f;
    [Export] public float FovLerpSpeed = 5.0f;
    [Export] public float MaxRollDegrees = 4.0f;
    [Export] public float RollResponse = 0.144f;
    [Export] public float BoostFovKick = 6.0f;
    [Export] public float BoostFovDecay = 2.6f;

    [ExportGroup("Impact Shake")]
    [Export] public float ShakeDecay = 1.8f;
    [Export] public float MaxShakeOffset = 0.22f;
    [Export] public float MaxShakeRollDegrees = 2.2f;

    // The 1.7, 2.3 and 1.3 shake terms all complete whole cycles over 10*Tau,
    // so wrapping the phase there is seamless and keeps the value bounded.
    private const float ShakePhasePeriod = Mathf.Tau * 10.0f;

    private Node3D _targetVehicle;
    private Node3D _visualContainer;
    private RigidBody3D _targetBody;
    private Kart _targetKart;
    private bool _hasSnapped;
    private Vector3 _lastVehiclePosition;
    private float _trauma;
    private float _shakeTime;
    private RayCast3D _obstruction;
    private float _boostFov;
    private bool _wasBoosting;
    private float _smoothedSlip;
    private float _lastPlanarSpeed;
    private float _smoothedAccelerationLag;

    public Node3D TargetVehicle => _targetVehicle;
    public float BoostKickStrength => _boostFov;

    public override void _Ready()
    {
        // Chase smoothing runs at render rate, independently of the 60 Hz physics tick.
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        if (TargetVehiclePath == null || string.IsNullOrWhiteSpace(TargetVehiclePath.ToString()))
            return;

        SetTarget(GetNodeOrNull<Node3D>(TargetVehiclePath));
    }

    public void SetTarget(Node3D targetVehicle)
    {
        if (targetVehicle == null || !GodotObject.IsInstanceValid(targetVehicle))
        {
            ClearTarget();
            return;
        }

        UnsubscribeBoostEvents();

        _targetVehicle = targetVehicle;
        _visualContainer = _targetVehicle.GetNodeOrNull<Node3D>("VisualContainer");
        _targetBody = _targetVehicle as RigidBody3D;
        _targetKart = _targetVehicle as Kart;
        if (_targetKart != null)
        {
            _targetKart.NitrousFired += OnTargetNitrous;
            _targetKart.DriftReleased += OnTargetDriftReleased;
        }
        _hasSnapped = false;
        _boostFov = 0.0f;
        _wasBoosting = false;
        _smoothedSlip = 0.0f;
        _smoothedAccelerationLag = 0.0f;
        _lastPlanarSpeed = 0.0f;
        if (_obstruction == null)
        {
            // Read the result in place instead of allocating a Dictionary every frame.
            _obstruction = new RayCast3D { TopLevel = true, Enabled = false, CollisionMask = uint.MaxValue };
            AddChild(_obstruction);
        }
        _obstruction.ClearExceptions();
        if (_targetBody != null)
            _obstruction.AddException(_targetBody);

        if (_visualContainer == null)
            GD.PushWarning("TrackCamera expects the target vehicle to contain a VisualContainer child.");
    }

    public override void _Process(double delta)
    {
        if (HasValidTarget() == false) return;

        float dt = (float)delta;
        float followBlend = 1.0f - Mathf.Exp(-FollowSpeed * dt);
        float lookBlend = 1.0f - Mathf.Exp(-LookAtSpeed * dt);
        Vector3 planarVelocity = _targetBody?.LinearVelocity ?? Vector3.Zero;
        planarVelocity.Y = 0.0f;
        float speed = planarVelocity.Length();
        // The authored MinFov/MaxFov range only means something if speedT is
        // normalized against this cab's real top speed. MaxReferenceSpeed is
        // the fallback for targets that are not a Kart.
        float referenceSpeed = _targetKart != null && GodotObject.IsInstanceValid(_targetKart)
            ? _targetKart.MaxForwardSpeed
            : MaxReferenceSpeed;
        float speedT = Mathf.Clamp(speed / Mathf.Max(1.0f, referenceSpeed), 0.0f, 1.0f);

        Transform3D vehiclePose = _visualContainer.GetGlobalTransformInterpolated();
        // A teleport is a cut. Chasing across the gap can expose the backs of buildings.
        if (_hasSnapped && _lastVehiclePosition.DistanceSquaredTo(vehiclePose.Origin) > 12f * 12f)
        {
            _hasSnapped = false;
            _trauma = 0f;
            _boostFov = 0f;
            _smoothedSlip = 0f;
            _smoothedAccelerationLag = 0f;
        }
        _lastVehiclePosition = vehiclePose.Origin;
        Vector3 bodyForward = vehiclePose.Basis.Z;
        bodyForward.Y = 0.0f;
        bodyForward = bodyForward.LengthSquared() > 0.0001f ? bodyForward.Normalized() : Vector3.Back;

        Vector3 chaseForward = bodyForward;
        if (speed > 4.0f)
        {
            Vector3 travelDirection = planarVelocity.Normalized();
            if (travelDirection.Dot(bodyForward) > 0.15f)
                // Vector3.Slerp can throw when numerical drift leaves its
                // implied rotation axis degenerate.  A normalized linear blend
                // is stable here and visually equivalent at this small weight.
                chaseForward = bodyForward.Lerp(travelDirection, VelocityHeadingWeight * speedT).Normalized();
        }

        Vector3 right = Vector3.Up.Cross(chaseForward).Normalized();
        float lateralSpeed = planarVelocity.Dot(right);
        float slipT = Mathf.Clamp(lateralSpeed / Mathf.Max(1.0f, DriftSlipRange), -1.0f, 1.0f);
        float driftAmount = _targetKart != null && GodotObject.IsInstanceValid(_targetKart) ? _targetKart.DriftAmount : 0.0f;
        // Anticipate the slide from the kart's already-smoothed DriftAmount,
        // then filter the sign-flipping raw slip so the offset cannot chatter.
        float targetSlip = slipT;
        if (driftAmount > 0.01f && Mathf.Abs(slipT) > 0.01f)
            targetSlip = Mathf.Clamp(slipT + Mathf.Sign(slipT) * driftAmount * DriftAnticipation, -1.0f, 1.0f);
        _smoothedSlip = Mathf.Lerp(_smoothedSlip, targetSlip, 1.0f - Mathf.Exp(-DriftSmoothing * dt));
        if (Mathf.Abs(_smoothedSlip) < DriftDeadzone)
            _smoothedSlip = 0.0f;

        // A small speed-derivative lag: accelerating stretches the chase a
        // little, braking tucks it in. It is clamped and smoothed so impacts
        // and teleports cannot yank the camera.
        float acceleration = _hasSnapped ? (speed - _lastPlanarSpeed) / Mathf.Max(Mathf.Min(dt, 0.05f), 0.0001f) : 0.0f;
        _lastPlanarSpeed = speed;
        float targetAccelerationLag = Mathf.Clamp(acceleration * AccelerationLag, -MaxAccelerationLag, MaxAccelerationLag);
        _smoothedAccelerationLag = Mathf.Lerp(_smoothedAccelerationLag, targetAccelerationLag, 1.0f - Mathf.Exp(-AccelerationLagSmoothing * dt));

        float distance = Mathf.Max(1.5f, BaseDistance + SpeedPullback * speedT + _smoothedAccelerationLag);
        float height = BaseHeight + SpeedLift * speedT;
        Vector3 targetPosition = vehiclePose.Origin + Vector3.Up * height - chaseForward * distance - right * _smoothedSlip * DriftCameraOffset;
        Vector3 obstructionAnchor = vehiclePose.Origin + Vector3.Up * (height * 0.7f);
        Vector3 toTarget = targetPosition - obstructionAnchor;
        float desiredDistance = toTarget.Length();
        Vector3 rayDirection = desiredDistance > 0.0001f ? toTarget / desiredDistance : Vector3.Back;
        _obstruction.GlobalTransform = new Transform3D(Basis.Identity, obstructionAnchor);
        _obstruction.TargetPosition = rayDirection * desiredDistance;
        _obstruction.ForceRaycastUpdate();
        bool obstructed = _obstruction.IsColliding();
        if (obstructed)
        {
            // A wall between cab and chase position must never pull the camera
            // inside the cab: keep a cab-sized clearance from the anchor.
            float hitDistance = obstructionAnchor.DistanceTo(_obstruction.GetCollisionPoint());
            float allowedDistance = Mathf.Max(ObstructionMinClearance, hitDistance - ObstructionPadding);
            targetPosition = obstructionAnchor + rayDirection * Mathf.Min(allowedDistance, desiredDistance);
        }
        Vector3 previous = GlobalPosition;
        // At racing speeds an exponential chase adds several metres
        // of unintended pullback at speed. Carry some longitudinal motion
        // forward while keeping lateral smoothing and the designed speed lift.
        if (_hasSnapped && !obstructed)
            previous += chaseForward * (Mathf.Max(0, planarVelocity.Dot(chaseForward)) * Mathf.Min(dt, .04f) * .94f);
        Vector3 smoothPosition = _hasSnapped ? previous.Lerp(targetPosition, followBlend) : targetPosition;

        Vector3 lookTarget = vehiclePose.Origin + Vector3.Up * LookHeight + chaseForward * LookAheadDistance * Mathf.Lerp(0.35f, 1.0f, speedT);
        Transform3D targetTransform = new Transform3D(Basis.Identity, smoothPosition).LookingAt(lookTarget, Vector3.Up);
        // Reduced motion keeps the horizon stable: drift lean is a comfort
        // risk even though it is not a trauma shake, so hold roll at zero.
        float rollRadians = AccessibilitySettings.ReducedMotion
            ? 0.0f
            : Mathf.DegToRad(Mathf.Clamp(-lateralSpeed * RollResponse, -MaxRollDegrees, MaxRollDegrees));
        Basis targetBasis = targetTransform.Basis.Rotated(targetTransform.Basis.Z.Normalized(), rollRadians).Orthonormalized();

        if (AccessibilitySettings.ReducedMotion)
        {
            _trauma = 0.0f;
            _boostFov = 0.0f;
        }
        else
        {
            _trauma = Mathf.Max(0.0f, _trauma - ShakeDecay * dt * (0.55f + _trauma));
            _boostFov *= Mathf.Exp(-BoostFovDecay * dt);
            if (_boostFov < 0.001f)
                _boostFov = 0.0f;
        }
        Vector3 shakeOffset = Vector3.Zero;
        if (_trauma > 0.0f)
        {
            // Wrap the phase on the common period of every shake sine: no pop,
            // and no precision loss or unbounded growth over a long session.
            _shakeTime = Mathf.PosMod(_shakeTime + dt * 28.0f, ShakePhasePeriod);
            float shake = _trauma * _trauma;
            shakeOffset = right * (Mathf.Sin(_shakeTime * 1.7f) * MaxShakeOffset * shake) +
                Vector3.Up * (Mathf.Sin(_shakeTime * 2.3f) * MaxShakeOffset * 0.65f * shake);
            float shakeRoll = Mathf.DegToRad(Mathf.Sin(_shakeTime * 1.3f) * MaxShakeRollDegrees * shake);
            targetBasis = targetBasis.Rotated(targetBasis.Z.Normalized(), shakeRoll).Orthonormalized();
        }

        GlobalTransform = new Transform3D(
            _hasSnapped ? GlobalTransform.Basis.Orthonormalized().Slerp(targetBasis, lookBlend).Orthonormalized() : targetBasis,
            smoothPosition + shakeOffset
        );

        // Endless Road keeps its boost state on the mode; mirror the same real
        // event DrivingVfx reads so the kick lands without a parent wiring step.
        bool boosting = _targetKart != null && GodotObject.IsInstanceValid(_targetKart) &&
            EndlessRoadMode.Instance?.IsBoostingFor(_targetKart) == true;
        if (boosting && !_wasBoosting)
            AddBoostFovKick(0.85f);
        _wasBoosting = boosting;

        float targetFov = Mathf.Lerp(MinFov, MaxFov, speedT) + BoostFovKick * _boostFov;
        targetFov = Mathf.Clamp(targetFov, MinFov, MaxFov + BoostFovKick);
        float fovResponse = targetFov > Fov ? Mathf.Max(FovLerpSpeed, 9.0f) : FovLerpSpeed;
        float fovStep = _hasSnapped ? 1.0f - Mathf.Exp(-fovResponse * dt) : 1.0f;
        Fov = Mathf.Lerp(Fov, targetFov, fovStep);
        _hasSnapped = true;
    }

    /// <summary>
    /// Adds an additive FOV kick (0..1 strength) for boost, nitrous, or drift release. It decays
    /// smoothly over the following frames and is ignored when reduced motion is on.
    /// The camera wires itself to the target kart's nitrous and drift release events and to Endless
    /// Road boost; other callers can use this directly.
    /// </summary>
    public void AddBoostFovKick(float strength = 1.0f)
    {
        if (AccessibilitySettings.ReducedMotion || strength <= 0.0f)
            return;

        _boostFov = Mathf.Clamp(_boostFov + strength, 0.0f, 1.0f);
    }

    public void AddTrauma(float amount)
    {
        // Reduced motion comes from the shared accessibility setting, so collisions, nitrous,
        // and rocket blasts are all damped by the same switch.
        if (AccessibilitySettings.ReducedMotion)
            return;

        _trauma = Mathf.Clamp(_trauma + amount, 0.0f, 1.0f);
    }

    public override void _ExitTree()
    {
        UnsubscribeBoostEvents();
    }

    private void OnTargetNitrous()
    {
        AddBoostFovKick(0.9f);
    }

    private void OnTargetDriftReleased()
    {
        AddBoostFovKick(0.55f);
    }

    private void UnsubscribeBoostEvents()
    {
        if (_targetKart != null && GodotObject.IsInstanceValid(_targetKart))
        {
            _targetKart.NitrousFired -= OnTargetNitrous;
            _targetKart.DriftReleased -= OnTargetDriftReleased;
        }

        _targetKart = null;
        _wasBoosting = false;
    }

    private bool HasValidTarget()
    {
        if (_targetVehicle == null || !GodotObject.IsInstanceValid(_targetVehicle) ||
            _visualContainer == null || !GodotObject.IsInstanceValid(_visualContainer))
        {
            ClearTarget();
            return false;
        }

        if (_targetBody != null && !GodotObject.IsInstanceValid(_targetBody))
            _targetBody = null;

        if (_targetKart != null && !GodotObject.IsInstanceValid(_targetKart))
        {
            _targetKart = null;
            _wasBoosting = false;
        }

        return true;
    }

    private void ClearTarget()
    {
        UnsubscribeBoostEvents();
        _targetVehicle = null;
        _visualContainer = null;
        _targetBody = null;
        _hasSnapped = false;
        _trauma = 0.0f;
        _boostFov = 0.0f;
        _smoothedSlip = 0.0f;
        _smoothedAccelerationLag = 0.0f;
        _lastPlanarSpeed = 0.0f;
    }
}
