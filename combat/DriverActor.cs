using Godot;
using System;

/// <summary>
/// Lightweight on-foot driver body used by Street Stance.
///
/// The actor is hidden and physics-disabled while the driver is seated. When the stance
/// controller activates it, it becomes a capsule <see cref="CharacterBody3D"/> that walks
/// at 4.6 m/s (2.4 m/s while aiming), snaps to floors, and stays inside a 9 m tether around
/// its cab. Exactly one <c>MoveAndSlide</c> runs per physics tick; no ray fans or scene
/// scans are performed.
///
/// Damage comes through the shared <see cref="IDamageReceiver"/> contract. The actor owns
/// its 60 HP health root and knockdown motion, but the stance controller owns the recall
/// and cab-penalty consequences.
/// </summary>
public partial class DriverActor : CharacterBody3D, IDamageReceiver
{
    public const int MaxHealthValue = 60;
    public const float WalkSpeed = 4.6f;
    public const float AimingWalkSpeed = 2.4f;
    public const float TetherRadius = 9.0f;
    public const float RecallRadius = 10.0f;
    public const float KnockdownSeconds = 0.6f;

    private static int _nextDamageRootId = 0x51000001;

    private Kart _kart;
    private CollisionShape3D _collision;
    private Node3D _presentationAnchor;
    private Vector2 _moveInput;
    private Vector3 _aimDirection = new(0.0f, 0.0f, 1.0f);
    private bool _aiming;
    private bool _dashing;
    private bool _recallSignalled;
    private Vector3 _dashTarget;
    private float _dashDuration;
    private float _dashElapsed;
    private float _knockdownTimer;
    private int _health = MaxHealthValue;
    private int _damageRootId = _nextDamageRootId++;

    [ExportGroup("Movement")]
    [Export] public float Gravity { get; set; } = 24.0f;
    [Export] public float GroundAcceleration { get; set; } = 30.0f;
    [Export] public float GroundDeceleration { get; set; } = 36.0f;
    [Export] public float KnockbackDrag { get; set; } = 14.0f;
    [Export] public float TurnSpeed { get; set; } = 12.0f;

    /// <summary>
    /// Lets a remote peer suppress simulation for this actor. The parent enables it on the
    /// authority (and offline) only; visuals can still be updated from replicated state.
    /// </summary>
    [Export] public bool SimulationEnabled { get; set; } = true;

    /// <summary>Stable damage root for this driver. Assign a replicable id in multiplayer.</summary>
    public int DamageRootId => _damageRootId;

    public int Health => _health;
    public int MaxHealth => MaxHealthValue;
    public bool IsActive { get; private set; }
    public bool IsKnockedDown { get; private set; }
    public bool IsDashing => _dashing;
    public bool IsAiming => _aiming;
    public Kart BoundKart => _kart;
    public Node3D PresentationAnchor => _presentationAnchor;
    public Vector3 AimDirection => _aimDirection;

    /// <summary>Planar distance from the cab at the end of the last tick.</summary>
    public float DistanceFromKart { get; private set; }

    public event Action Activated;
    public event Action Deactivated;
    public event Action<int> HealthChanged;
    public event Action KnockedOut;
    public event Action KnockdownEnded;
    public event Action ReturnDashCompleted;
    public event Action TetherExceeded;
    public event Action<HitInfo> Damaged;

    public override void _Ready()
    {
        // Physics authority matches Kart: peer 1 simulates, remote peers receive state.
        SetMultiplayerAuthority(1);

        MotionMode = MotionModeEnum.Grounded;
        UpDirection = Vector3.Up;
        FloorMaxAngle = Mathf.DegToRad(46.0f);
        FloorSnapLength = 0.35f;
        FloorStopOnSlope = true;
        SlideOnCeiling = true;
        // Layer 2 for the driver, colliding with the world/cab on layer 1.
        CollisionLayer = 2;
        CollisionMask = 1;

        _presentationAnchor = GetNodeOrNull<Node3D>("PresentationAnchor") ?? new Node3D { Name = "PresentationAnchor" };
        if (_presentationAnchor.GetParent() == null)
            AddChild(_presentationAnchor);

        _collision = GetNodeOrNull<CollisionShape3D>("DriverCollision") ?? new CollisionShape3D { Name = "DriverCollision" };
        if (_collision.GetParent() == null)
            AddChild(_collision);
        _collision.Shape ??= new CapsuleShape3D { Radius = 0.34f, Height = 1.70f };
        _collision.Position = new Vector3(0, 0.85f, 0);

        SetProcess(false);
        Deactivate();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!SimulationEnabled || !IsActive)
            return;

        float dt = (float)delta;
        if (_dashing)
        {
            TickReturnDash(dt);
            return;
        }

        if (IsKnockedDown)
        {
            TickKnockdown(dt);
            return;
        }

        TickMovement(dt);
    }

    public override void _ExitTree()
    {
        SetPhysicsProcess(false);
        SetProcess(false);
        _kart = null;
        _dashing = false;
    }

    /// <summary>Binds the cab used for the tether and recall distance.</summary>
    public void BindKart(Kart kart)
    {
        _kart = kart;
    }

    /// <summary>Shows the actor at a spawn transform and enables its physics tick.</summary>
    public void Activate(Transform3D spawn)
    {
        if (!IsInsideTree())
            Transform = spawn;
        else
            GlobalTransform = spawn;

        bool wasActive = IsActive;
        IsActive = true;
        Visible = true;
        Velocity = Vector3.Zero;
        _moveInput = Vector2.Zero;
        _recallSignalled = false;
        _dashing = false;
        IsKnockedDown = false;
        _knockdownTimer = 0.0f;
        SetCollisionEnabled(true);
        SetPhysicsProcess(true);
        if (!wasActive)
            Activated?.Invoke();
    }

    /// <summary>Hides the actor and stops all ticks. Safe to call while seated.</summary>
    public void Deactivate()
    {
        bool wasActive = IsActive;
        IsActive = false;
        Visible = false;
        Velocity = Vector3.Zero;
        _moveInput = Vector2.Zero;
        _dashing = false;
        IsKnockedDown = false;
        _knockdownTimer = 0.0f;
        SetPhysicsProcess(false);
        SetCollisionEnabled(false);
        if (wasActive)
            Deactivated?.Invoke();
    }

    /// <summary>Camera-relative movement input: X strafes, Y moves along the aim direction.</summary>
    public void SetMoveInput(Vector2 input)
    {
        if (input.LengthSquared() > 1.0f)
            input = input.Normalized();
        _moveInput = input;
    }

    /// <summary>World-space aim direction. Also drives the actor's facing when walking.</summary>
    public void SetAimDirection(Vector3 worldDirection)
    {
        if (!worldDirection.IsFinite() || worldDirection.LengthSquared() < 1e-6f)
            return;
        _aimDirection = worldDirection.Normalized();
    }

    public void SetAiming(bool aiming) => _aiming = aiming;

    /// <summary>
    /// Starts the scripted knockback. The actor keeps colliding with the world while the
    /// impulse decays, then raises <see cref="KnockdownEnded"/> after 0.6 s.
    /// </summary>
    public void Knockdown(Vector3 impulse)
    {
        if (!IsActive)
            return;

        IsKnockedDown = true;
        _dashing = false;
        _knockdownTimer = KnockdownSeconds;
        Vector3 flat = new(impulse.X, 0.0f, impulse.Z);
        Velocity = new Vector3(flat.X, Mathf.Max(impulse.Y, 2.4f), flat.Z);
    }

    /// <summary>Restores health after a completed recall.</summary>
    public void Revive()
    {
        _health = MaxHealthValue;
        IsKnockedDown = false;
        _knockdownTimer = 0.0f;
        HealthChanged?.Invoke(_health);
    }

    /// <summary>Assigns the damage root id used by DamageService and per-shot dedupe.</summary>
    public void AssignDamageRootId(int rootId) => _damageRootId = rootId;

    /// <summary>Applies a server-authored health value without running damage rules.</summary>
    public void SetReplicatedHealth(int health)
    {
        int clamped = Mathf.Clamp(health, 0, MaxHealthValue);
        if (clamped == _health)
            return;
        _health = clamped;
        HealthChanged?.Invoke(_health);
    }

    /// <summary>Mirrors a server knockdown flag on a presentation-only actor.</summary>
    public void ApplyReplicatedKnockdown(bool knockedDown)
    {
        IsKnockedDown = knockedDown;
        if (!knockedDown)
            _knockdownTimer = 0.0f;
    }

    /// <summary>Moves a presentation-only actor to a replicated pose; no physics runs.</summary>
    public void ApplyReplicatedTransform(Vector3 position, float yaw)
    {
        if (!IsActive)
            return;
        GlobalPosition = position;
        GlobalRotation = new Vector3(0.0f, yaw, 0.0f);
        Velocity = Vector3.Zero;
    }

    /// <summary>Starts the collision-checked hop back to the cab.</summary>
    public void BeginReturnDash(Vector3 target, float duration)
    {
        if (!IsActive)
            return;

        IsKnockedDown = false;
        _knockdownTimer = 0.0f;
        _dashing = true;
        _dashTarget = target;
        _dashDuration = Mathf.Max(0.05f, duration);
        _dashElapsed = 0.0f;
    }

    /// <summary>Stops a return dash without raising <see cref="ReturnDashCompleted"/>.</summary>
    public void CancelReturnDash()
    {
        _dashing = false;
        Velocity = Vector3.Zero;
    }

    public DamageResult ApplyDamage(in HitInfo hit)
    {
        // Driver health is server-owned in a live session; clients only mirror it.
        if (Multiplayer.HasMultiplayerPeer() && Multiplayer.MultiplayerPeer is not OfflineMultiplayerPeer
            && !Multiplayer.IsServer())
            return DamageResult.Ignored(DamageRootId, hit.PartId, CombatSurface.Flesh);
        if (!IsActive || _health <= 0)
            return DamageResult.Ignored(DamageRootId, hit.PartId, CombatSurface.Flesh);

        int damage = Mathf.Max(0, hit.Damage);
        Vector3 push = hit.Direction.IsFinite() && hit.Direction.LengthSquared() > 1e-5f
            ? hit.Direction.Normalized()
            : Vector3.Zero;
        float pushSpeed = Mathf.Clamp(hit.Impulse * 0.04f, 0.0f, 4.5f);
        if (pushSpeed > 0.01f)
            Velocity += push * pushSpeed + Vector3.Up * Mathf.Min(1.5f, pushSpeed * 0.35f);

        _health = Mathf.Max(0, _health - damage);
        HealthChanged?.Invoke(_health);
        Damaged?.Invoke(hit);

        bool destroyed = _health == 0;
        if (destroyed)
            KnockedOut?.Invoke();

        return new DamageResult(true, false, destroyed, damage, _health, DamageRootId, hit.PartId, CombatSurface.Flesh);
    }

    private void TickMovement(float dt)
    {
        if (!IsOnFloor())
            Velocity += Vector3.Down * Gravity * dt;

        Vector3 forward = new(_aimDirection.X, 0.0f, _aimDirection.Z);
        forward = forward.LengthSquared() > 1e-4f ? forward.Normalized() : new Vector3(0.0f, 0.0f, 1.0f);
        Vector3 right = Vector3.Up.Cross(forward);
        Vector3 wish = right * _moveInput.X + forward * _moveInput.Y;
        if (wish.LengthSquared() > 1.0f)
            wish = wish.Normalized();

        float speed = _aiming ? AimingWalkSpeed : WalkSpeed;
        Vector3 target = wish * speed;
        Vector3 horizontal = new(Velocity.X, 0.0f, Velocity.Z);
        float acceleration = wish.LengthSquared() > 0.0001f ? GroundAcceleration : GroundDeceleration;
        horizontal = horizontal.MoveToward(target, acceleration * dt);
        Velocity = new Vector3(horizontal.X, Velocity.Y, horizontal.Z);

        float targetYaw = Mathf.Atan2(forward.X, forward.Z);
        float yaw = Mathf.LerpAngle(GlobalRotation.Y, targetYaw, 1.0f - Mathf.Exp(-TurnSpeed * dt));
        GlobalRotation = new Vector3(0.0f, yaw, 0.0f);

        MoveAndSlide();
        ApplyTether();
    }

    private void TickKnockdown(float dt)
    {
        _knockdownTimer -= dt;
        if (!IsOnFloor())
            Velocity += Vector3.Down * Gravity * dt;

        Vector3 horizontal = new(Velocity.X, 0.0f, Velocity.Z);
        horizontal = horizontal.MoveToward(Vector3.Zero, KnockbackDrag * dt);
        Velocity = new Vector3(horizontal.X, Velocity.Y, horizontal.Z);

        MoveAndSlide();
        ApplyTether();

        if (_knockdownTimer <= 0.0f)
        {
            IsKnockedDown = false;
            KnockdownEnded?.Invoke();
        }
    }

    private void TickReturnDash(float dt)
    {
        _dashElapsed += dt;
        float remaining = Mathf.Max(_dashDuration - _dashElapsed, 0.016f);
        Vector3 delta = _dashTarget - GlobalPosition;
        Velocity = delta / remaining;
        MoveAndSlide();

        if (_dashElapsed >= _dashDuration || new Vector2(delta.X, delta.Z).LengthSquared() < 0.04f)
        {
            _dashing = false;
            Velocity = Vector3.Zero;
            ReturnDashCompleted?.Invoke();
        }
    }

    private void ApplyTether()
    {
        if (_kart == null || !GodotObject.IsInstanceValid(_kart))
        {
            DistanceFromKart = 0.0f;
            return;
        }

        Vector3 offset = GlobalPosition - _kart.GlobalPosition;
        offset.Y = 0.0f;
        float distance = offset.Length();
        DistanceFromKart = distance;

        if (distance > RecallRadius && !_recallSignalled)
        {
            _recallSignalled = true;
            TetherExceeded?.Invoke();
        }
        else if (distance < RecallRadius - 1.0f)
        {
            _recallSignalled = false;
        }

        if (distance <= TetherRadius || distance < 0.001f)
            return;

        Vector3 outward = offset / distance;
        Vector3 clamped = _kart.GlobalPosition + outward * TetherRadius;
        GlobalPosition = new Vector3(clamped.X, GlobalPosition.Y, clamped.Z);

        Vector3 velocity = Velocity;
        float radial = velocity.Dot(outward);
        if (radial > 0.0f)
            Velocity = velocity - outward * radial;
    }

    private void SetCollisionEnabled(bool enabled)
    {
        if (_collision == null)
            return;

        if (IsInsideTree())
            _collision.SetDeferred("disabled", !enabled);
        else
            _collision.Disabled = !enabled;
    }
}
