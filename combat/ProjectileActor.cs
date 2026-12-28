using Godot;
using System;

/// <summary>
/// Pooled projectile actor. Handles swept movement, arming, lobbed bounce/fuse, direct hit, and blast handoff.
/// No per-launch node/mesh allocation.
/// </summary>
public partial class ProjectileActor : Node3D
{
    public enum ProjectileMode
    {
        Ballistic,
        Lobbed
    }

    public struct LaunchConfig
    {
        public FireRequest Request;
        public ProjectileMode Mode;
        public float Gravity;
        public int MaxBounces;
        public float BounceDamping;
        public float FuseSeconds;
    }

    public bool IsActive { get; private set; }
    public int ShotId => _request.ShotId;
    public int PoolIndex { get; internal set; } = -1;

    public event Action<ProjectileActor, Node, Vector3, Vector3, FireRequest> DirectImpact;
    public event Action<ProjectileActor, Vector3, FireRequest, int> BlastRequested;

    private readonly PhysicsRayQueryParameters3D _rayQuery = new();
    private MeshInstance3D _mesh;
    private FireRequest _request;
    private ResolvedWeaponStats _stats;
    private Vector3 _velocity;
    private float _lifeSeconds;
    private float _armingSeconds;
    private float _fuseSeconds;
    private float _gravity;
    private int _maxBounces;
    private int _bounces;
    private float _bounceDamping;
    private ProjectileMode _mode;
    private bool _detonated;

    public override void _Ready()
    {
        _rayQuery.CollideWithBodies = true;
        _rayQuery.CollideWithAreas = false;
        _rayQuery.CollisionMask = 1;
        _rayQuery.HitFromInside = false;
        Visible = false;
        SetPhysicsProcess(false);
    }

    public override void _ExitTree()
    {
        _rayQuery.Dispose();
    }

    internal void ConfigureMesh(Mesh mesh, Material material)
    {
        if (_mesh == null)
        {
            _mesh = new MeshInstance3D { Name = "Mesh" };
            AddChild(_mesh);
        }

        _mesh.Mesh = mesh;
        _mesh.MaterialOverride = material;
        _mesh.RotationDegrees = new Vector3(90.0f, 0.0f, 0.0f);
    }

    public void Launch(in LaunchConfig config)
    {
        _request = config.Request;
        _stats = config.Request.Stats;
        _mode = config.Mode;
        _gravity = config.Gravity;
        _maxBounces = Mathf.Max(0, config.MaxBounces);
        _bounceDamping = Mathf.Clamp(config.BounceDamping, 0.0f, 1.0f);
        _bounces = 0;
        _detonated = false;
        _lifeSeconds = Mathf.Max(0.05f, _stats?.ProjectileLifetimeSeconds ?? 3.0f);
        _armingSeconds = Mathf.Max(0.0f, _stats?.ArmingSeconds ?? 0.0f);
        _fuseSeconds = config.Mode == ProjectileMode.Lobbed
            ? (config.FuseSeconds > 0.0f ? config.FuseSeconds : _lifeSeconds)
            : _lifeSeconds;

        Vector3 dir = config.Request.Direction.LengthSquared() > 0.000001f
            ? config.Request.Direction.Normalized()
            : Vector3.Forward;
        float speed = Mathf.Max(0.1f, _stats?.ProjectileSpeed ?? 20.0f);
        _velocity = dir * speed;

        GlobalPosition = config.Request.MuzzleOrigin;
        if (dir.LengthSquared() > 0.000001f)
            LookAt(GlobalPosition + dir, Mathf.Abs(dir.Y) > 0.98f ? Vector3.Right : Vector3.Up);

        IsActive = true;
        Visible = true;
        SetPhysicsProcess(true);
    }

    public void Deactivate()
    {
        IsActive = false;
        _detonated = false;
        _velocity = Vector3.Zero;
        _lifeSeconds = 0.0f;
        _armingSeconds = 0.0f;
        _fuseSeconds = 0.0f;
        _bounces = 0;
        Visible = false;
        SetPhysicsProcess(false);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!IsActive || _detonated)
            return;

        float dt = (float)delta;
        _lifeSeconds -= dt;
        _fuseSeconds -= dt;
        _armingSeconds -= dt;

        if (_lifeSeconds <= 0.0f || _fuseSeconds <= 0.0f)
        {
            Detonate(GlobalPosition, null, -1, wasDirectImpact: false);
            return;
        }

        if (_mode == ProjectileMode.Lobbed)
            _velocity += Vector3.Down * _gravity * dt;

        Vector3 step = _velocity * dt;
        if (step.LengthSquared() < 0.0000001f)
            return;

        Vector3 from = GlobalPosition;
        Vector3 to = from + step;
        _rayQuery.From = from;
        _rayQuery.To = to;

        PhysicsDirectSpaceState3D spaceState = GetWorld3D()?.DirectSpaceState;
        if (spaceState == null)
        {
            GlobalPosition = to;
            return;
        }

        Godot.Collections.Dictionary hit = spaceState.IntersectRay(_rayQuery);
        if (hit.Count == 0)
        {
            GlobalPosition = to;
            OrientToVelocity();
            return;
        }

        Vector3 hitPoint = hit.TryGetValue("position", out Variant posVar) ? posVar.AsVector3() : to;
        Vector3 normal = hit.TryGetValue("normal", out Variant normalVar) ? normalVar.AsVector3() : -step.Normalized();
        Node collider = hit.TryGetValue("collider", out Variant colVar) ? colVar.AsGodotObject() as Node : null;
        GlobalPosition = hitPoint;

        bool armed = _armingSeconds <= 0.0f;
        int colliderRootId = ResolveRootId(collider, hitPoint);
        bool hitShooterRoot = _request.IgnoreRootId >= 0 && colliderRootId == _request.IgnoreRootId;

        if (!armed && hitShooterRoot)
        {
            // Ignore early source contact while arming.
            GlobalPosition = to;
            OrientToVelocity();
            return;
        }

        if (_mode == ProjectileMode.Lobbed && _bounces < _maxBounces && collider != null)
        {
            // A lob that strikes a combat target detonates on that impact. Only a
            // world/ground contact bounces once before the next contact detonates.
            if (_bounces == 0 && DamageService.ResolveReceiver(collider, hitPoint) != null)
            {
                Detonate(hitPoint, collider, colliderRootId, wasDirectImpact: true);
                return;
            }
            _bounces++;
            _velocity = _velocity.Bounce(normal) * _bounceDamping;
            GlobalPosition = hitPoint + normal * 0.05f;
            OrientToVelocity();
            if (_velocity.LengthSquared() < 0.2f)
                Detonate(hitPoint, collider, colliderRootId, wasDirectImpact: false);
            return;
        }

        if (_mode == ProjectileMode.Lobbed && _bounces >= 1)
        {
            // Impact after the first bounce.
            Detonate(hitPoint, collider, colliderRootId, wasDirectImpact: collider != null);
            return;
        }

        Detonate(hitPoint, collider, colliderRootId, wasDirectImpact: collider != null);
    }

    private void Detonate(Vector3 point, Node collider, int colliderRootId, bool wasDirectImpact)
    {
        if (_detonated || !IsActive)
            return;

        _detonated = true;
        int excludeRootId = -1;
        if (wasDirectImpact && collider != null)
        {
            DirectImpact?.Invoke(this, collider, point, _velocity.LengthSquared() > 0.000001f ? _velocity.Normalized() : _request.Direction, _request);
            excludeRootId = colliderRootId;
        }

        if (excludeRootId < 0 && _request.IgnoreRootId >= 0 && colliderRootId == _request.IgnoreRootId)
            excludeRootId = colliderRootId;

        BlastRequested?.Invoke(this, point, _request, excludeRootId);
        Deactivate();
    }

    private void OrientToVelocity()
    {
        if (_velocity.LengthSquared() < 0.0001f)
            return;
        Vector3 dir = _velocity.Normalized();
        Vector3 up = Mathf.Abs(dir.Y) > 0.98f ? Vector3.Right : Vector3.Up;
        LookAt(GlobalPosition + dir, up);
    }

    private static int ResolveRootId(Node collider, Vector3 worldPoint)
    {
        IDamageReceiver receiver = DamageService.ResolveReceiver(collider, worldPoint);
        return receiver?.DamageRootId ?? -1;
    }
}

