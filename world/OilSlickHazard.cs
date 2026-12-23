using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Road oil slick hazard spawned by the crafted oil_slick weapon.
/// Lasts 12 s, spins out and stuns pursuing Rivals, and deals damage attributed to OwnerPeerId.
/// VisualOnly replicas render the same slick on clients but have no gameplay authority.
/// </summary>
public partial class OilSlickHazard : Area3D
{
    public const float LifetimeSeconds = 12.0f;

    [Export] public int OwnerPeerId = 1;
    [Export] public int Damage = 20;
    [Export] public float Radius = 3.2f;
    [Export] public float StunSeconds = 2.2f;
    /// <summary>Client-side visual replica: no collision, no damage/stun, same lifetime/appearance.</summary>
    [Export] public bool VisualOnly = false;

    private float _remainingLifetime = LifetimeSeconds;
    private readonly HashSet<int> _hitPeers = new();
    private static readonly Dictionary<int, CylinderMesh> MeshCache = new();
    private static StandardMaterial3D _materialCache;

    public override void _Ready()
    {
        Monitoring = !VisualOnly;
        SetDeferred(Area3D.PropertyName.Monitorable, false);
        CollisionLayer = 0;
        CollisionMask = VisualOnly ? 0u : 1u;

        if (!VisualOnly)
        {
            var shape = new CollisionShape3D { Name = "CollisionShape" };
            shape.Shape = new CylinderShape3D { Radius = Radius, Height = 0.6f };
            AddChild(shape);
        }

        var disc = new MeshInstance3D
        {
            Name = "VisualDisc",
            Mesh = GetOrCreateMesh(Radius),
            MaterialOverride = GetOrCreateMaterial()
        };
        disc.Position = new Vector3(0.0f, 0.04f, 0.0f);
        AddChild(disc);

        if (!VisualOnly)
            BodyEntered += OnBodyEntered;
    }

    public override void _PhysicsProcess(double delta)
    {
        _remainingLifetime -= (float)delta;
        if (_remainingLifetime <= 0.0f)
            QueueFree();
    }

    internal void SetRemainingLifetimeForTest(float seconds) => _remainingLifetime = seconds;
    internal void TryHitBodyForTest(Node3D body) => OnBodyEntered(body);

    private void OnBodyEntered(Node3D body)
    {
        if (VisualOnly)
            return;
        if (body is not Kart kart || !kart.IsAI)
            return;
        if (_hitPeers.Contains(kart.OwnerPeerId))
            return;

        _hitPeers.Add(kart.OwnerPeerId);
        kart.ApplyStun(StunSeconds);
        kart.LinearVelocity *= 0.25f;
        kart.TriggerSpeechBubble("OIL SPIN!");
        GameManager.Instance?.ApplyVehicleDamageFrom(kart.OwnerPeerId, Damage, OwnerPeerId);
    }

    private static CylinderMesh GetOrCreateMesh(float radius)
    {
        int key = Mathf.RoundToInt(radius * 100.0f);
        if (MeshCache.TryGetValue(key, out CylinderMesh cached) && GodotObject.IsInstanceValid(cached))
            return cached;
        var mesh = new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = 0.06f, RadialSegments = 20 };
        MeshCache[key] = mesh;
        return mesh;
    }

    private static StandardMaterial3D GetOrCreateMaterial()
    {
        if (_materialCache != null && GodotObject.IsInstanceValid(_materialCache))
            return _materialCache;
        _materialCache = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.08f, 0.06f, 0.14f, 0.85f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Metallic = 0.65f,
            Roughness = 0.15f,
            EmissionEnabled = true,
            Emission = new Color(0.28f, 0.08f, 0.42f),
            EmissionEnergyMultiplier = 0.8f
        };
        return _materialCache;
    }
}
