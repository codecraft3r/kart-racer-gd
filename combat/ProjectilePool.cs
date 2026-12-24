using Godot;
using System;

/// <summary>
/// Preallocated projectile pool. Owns shared projectile visuals, two trail lights, and launch routing.
/// </summary>
public partial class ProjectilePool : Node3D
{
    public const int MaxProjectiles = 24;
    public const int MaxTrailLights = 2;
    public const int InitialProjectiles = 2;

    public readonly struct ProjectileHandle
    {
        public ProjectileHandle(int shotId, int actorIndex)
        {
            ShotId = shotId;
            ActorIndex = actorIndex;
        }

        public int ShotId { get; }
        public int ActorIndex { get; }
        public bool IsValid => ActorIndex >= 0;
    }

    public struct ProjectileImpactEvent
    {
        public int ShotId;
        public int SourceActorId;
        public int SourcePeerId;
        public string WeaponId;
        public int HitRootId;
        public Vector3 ImpactPoint;
        public Vector3 Direction;
        public Node Collider;
        public DamageResult DamageResult;
    }

    public struct BlastResolvedEvent
    {
        public int ShotId;
        public int SourceActorId;
        public int SourcePeerId;
        public string WeaponId;
        public Vector3 Origin;
        public int RootsApplied;
        public int TotalDamageApplied;
    }

    public struct ProjectileLaunchedEvent
    {
        public int ShotId;
        public int SourceActorId;
        public int SourcePeerId;
        public string WeaponId;
        public Vector3 MuzzleOrigin;
        public Vector3 Direction;
    }

    public event Action<ProjectileImpactEvent> ProjectileImpact;
    public event Action<BlastResolvedEvent> BlastResolved;
    public event Action<ProjectileLaunchedEvent> ProjectileLaunched;

    [Export] public NodePath DamageServicePath { get; set; } = default;
    [Export] public NodePath BlastResolverPath { get; set; } = default;

    public DamageService DamageService { get; set; }
    public BlastResolver BlastResolver { get; set; }

    private readonly ProjectileActor[] _actors = new ProjectileActor[MaxProjectiles];
    private readonly OmniLight3D[] _trailLights = new OmniLight3D[MaxTrailLights];
    private readonly int[] _trailLightActor = new int[MaxTrailLights];

    private Mesh _projectileMesh;
    private Material _projectileMaterial;
    private int _nextActorIndex;
    private int _actorCount;

    public override void _Ready()
    {
        if (DamageService == null && DamageServicePath != default && !DamageServicePath.IsEmpty)
            DamageService = GetNodeOrNull<DamageService>(DamageServicePath);
        if (BlastResolver == null && BlastResolverPath != default && !BlastResolverPath.IsEmpty)
            BlastResolver = GetNodeOrNull<BlastResolver>(BlastResolverPath);

        Initialize();
    }

    public override void _ExitTree()
    {
        ClearAll();
        _projectileMesh?.Dispose();
        _projectileMesh = null;
        _projectileMaterial?.Dispose();
        _projectileMaterial = null;
    }

    public void Initialize()
    {
        EnsureSharedResources();
        EnsureActors(InitialProjectiles);
    }

    public ProjectileHandle Launch(in FireRequest request)
    {
        if (request.Stats == null)
            return new ProjectileHandle(request.ShotId, -1);

        ProjectileActor actor = AcquireActor();
        if (actor == null && _actorCount < MaxProjectiles)
        {
            EnsureActors(_actorCount + 1);
            actor = AcquireActor();
        }
        if (actor == null)
            return new ProjectileHandle(request.ShotId, -1);

        var mode = request.Stats.FireMode == WeaponFireMode.Lobbed
            ? ProjectileActor.ProjectileMode.Lobbed
            : ProjectileActor.ProjectileMode.Ballistic;
        float gravity = mode == ProjectileActor.ProjectileMode.Lobbed ? 18.0f : 0.0f;
        int maxBounces = mode == ProjectileActor.ProjectileMode.Lobbed ? 1 : 0;
        float bounceDamping = 0.55f;
        float fuseSeconds = request.Stats.ProjectileLifetimeSeconds > 0.0f ? request.Stats.ProjectileLifetimeSeconds : 3.0f;

        var config = new ProjectileActor.LaunchConfig
        {
            Request = request,
            Mode = mode,
            Gravity = gravity,
            MaxBounces = maxBounces,
            BounceDamping = bounceDamping,
            FuseSeconds = fuseSeconds
        };

        actor.Launch(config);
        EnsureLights();
        AssignTrailLight(actor.PoolIndex);
        ProjectileLaunched?.Invoke(new ProjectileLaunchedEvent
        {
            ShotId = request.ShotId,
            SourceActorId = request.ShooterActorId,
            SourcePeerId = request.ShooterPeerId,
            WeaponId = request.Stats.Id ?? string.Empty,
            MuzzleOrigin = request.MuzzleOrigin,
            Direction = request.Direction
        });
        return new ProjectileHandle(request.ShotId, actor.PoolIndex);
    }

    public void ClearAll()
    {
        for (int i = 0; i < _actors.Length; i++)
            _actors[i]?.Deactivate();

        for (int i = 0; i < _trailLights.Length; i++)
        {
            _trailLightActor[i] = -1;
            if (_trailLights[i] != null)
                _trailLights[i].Visible = false;
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        UpdateTrailLights();
    }

    private void EnsureSharedResources()
    {
        _projectileMesh ??= new CylinderMesh
        {
            TopRadius = 0.08f,
            BottomRadius = 0.14f,
            Height = 0.85f
        };

        _projectileMaterial ??= new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.1f, 0.35f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.3f, 0.1f) * 0.9f,
            Roughness = 0.3f
        };
    }

    private void EnsureActors(int count)
    {
        int limit = Mathf.Clamp(count, 0, MaxProjectiles);
        for (int i = 0; i < limit; i++)
        {
            if (_actors[i] != null)
                continue;

            var actor = new ProjectileActor
            {
                Name = $"Projectile_{i}",
                PoolIndex = i
            };
            AddChild(actor);
            actor.ConfigureMesh(_projectileMesh, _projectileMaterial);
            actor.DirectImpact += OnActorDirectImpact;
            actor.BlastRequested += OnActorBlastRequested;
            actor.Deactivate();
            _actors[i] = actor;
            _actorCount = Mathf.Max(_actorCount, i + 1);
        }
    }

    private void EnsureLights()
    {
        for (int i = 0; i < MaxTrailLights; i++)
        {
            _trailLightActor[i] = -1;
            if (_trailLights[i] != null)
                continue;

            var light = new OmniLight3D
            {
                Name = $"TrailLight_{i}",
                LightColor = new Color(1.0f, 0.45f, 0.1f),
                LightEnergy = 1.8f,
                OmniRange = 6.0f,
                ShadowEnabled = false,
                Visible = false
            };
            AddChild(light);
            _trailLights[i] = light;
        }
    }

    private ProjectileActor AcquireActor()
    {
        for (int i = 0; i < MaxProjectiles; i++)
        {
            int index = (_nextActorIndex + i) % MaxProjectiles;
            ProjectileActor actor = _actors[index];
            if (actor == null || actor.IsActive)
                continue;
            _nextActorIndex = (index + 1) % MaxProjectiles;
            return actor;
        }

        if (_actorCount < MaxProjectiles)
            return null;

        // Pool exhausted: reuse oldest slot deterministically.
        int reused = _nextActorIndex % MaxProjectiles;
        _nextActorIndex = (_nextActorIndex + 1) % MaxProjectiles;
        ProjectileActor reusedActor = _actors[reused];
        reusedActor?.Deactivate();
        return reusedActor;
    }

    private void AssignTrailLight(int actorIndex)
    {
        for (int i = 0; i < MaxTrailLights; i++)
        {
            if (_trailLightActor[i] == actorIndex)
                return;
        }

        for (int i = 0; i < MaxTrailLights; i++)
        {
            if (_trailLightActor[i] == -1)
            {
                _trailLightActor[i] = actorIndex;
                if (_trailLights[i] != null)
                    _trailLights[i].Visible = true;
                return;
            }
        }

        // No free light slot; keep limit of 2.
    }

    private void UpdateTrailLights()
    {
        for (int i = 0; i < MaxTrailLights; i++)
        {
            int actorIndex = _trailLightActor[i];
            OmniLight3D light = _trailLights[i];
            if (light == null)
                continue;

            if (actorIndex < 0 || actorIndex >= _actors.Length)
            {
                light.Visible = false;
                continue;
            }

            ProjectileActor actor = _actors[actorIndex];
            if (actor == null || !actor.IsActive)
            {
                _trailLightActor[i] = -1;
                light.Visible = false;
                continue;
            }

            light.Visible = true;
            light.GlobalPosition = actor.GlobalPosition;
        }
    }

    private void OnActorDirectImpact(ProjectileActor actor, Node collider, Vector3 point, Vector3 direction, FireRequest request)
    {
        if (DamageService == null || request.Stats == null)
            return;

        var hitInfo = new HitInfo
        {
            Origin = request.MuzzleOrigin,
            ImpactPoint = point,
            Normal = -direction,
            Direction = direction,
            TargetVelocity = Vector3.Zero,
            Impulse = request.Stats.Impulse,
            SelfDamageScale = request.Stats.SelfDamageScale,
            Damage = request.Stats.DirectDamage,
            Type = request.Stats.DamageType,
            SourceActorId = request.ShooterActorId,
            SourcePeerId = request.ShooterPeerId,
            WeaponId = request.Stats.Id ?? string.Empty,
            ShotId = request.ShotId,
            PartId = -1,
            FromBlast = false
        };

        DamageResult result = DamageService.ApplyHit(collider, in hitInfo, request.IgnoreRootId);
        int hitRootId = result.DamageRootId >= 0 ? result.DamageRootId : ResolveRootId(collider);
        ProjectileImpact?.Invoke(new ProjectileImpactEvent
        {
            ShotId = request.ShotId,
            SourceActorId = request.ShooterActorId,
            SourcePeerId = request.ShooterPeerId,
            WeaponId = request.Stats.Id ?? string.Empty,
            HitRootId = hitRootId,
            ImpactPoint = point,
            Direction = direction,
            Collider = collider,
            DamageResult = result
        });
    }

    private void OnActorBlastRequested(ProjectileActor actor, Vector3 origin, FireRequest request, int excludeRootId)
    {
        int rootsApplied = 0;
        int totalDamage = 0;
        if (BlastResolver != null && request.Stats != null)
        {
            BlastResolver.BlastResult result = BlastResolver.Explode(GetWorld3D(), origin, request.Stats, request, DamageService, 999, excludeRootId);
            rootsApplied = result.RootsApplied;
            totalDamage = result.TotalDamageApplied;
        }

        BlastResolved?.Invoke(new BlastResolvedEvent
        {
            ShotId = request.ShotId,
            SourceActorId = request.ShooterActorId,
            SourcePeerId = request.ShooterPeerId,
            WeaponId = request.Stats?.Id ?? string.Empty,
            Origin = origin,
            RootsApplied = rootsApplied,
            TotalDamageApplied = totalDamage
        });

        ReleaseTrailLight(actor.PoolIndex);
    }

    private void ReleaseTrailLight(int actorIndex)
    {
        for (int i = 0; i < MaxTrailLights; i++)
        {
            if (_trailLightActor[i] != actorIndex)
                continue;
            _trailLightActor[i] = -1;
            if (_trailLights[i] != null)
                _trailLights[i].Visible = false;
        }
    }

    private static int ResolveRootId(Node collider)
    {
        IDamageReceiver receiver = DamageService.ResolveReceiver(collider);
        return receiver?.DamageRootId ?? -1;
    }
}
