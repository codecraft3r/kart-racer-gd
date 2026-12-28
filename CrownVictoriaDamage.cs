using Godot;
using System;
using System.Collections.Generic;

/// <summary>Progressive, localized Crown Victoria impact damage and debris.</summary>
public partial class CrownVictoriaVisual
{
    private readonly HashSet<RigidBody3D> _glassFragments = new();
    private readonly VehicleDestruction _weaponDestruction = new();
    private int _damageGeneration;
    private const int MaxGlassFragments = 24;
    private static PackedScene _shardScene;

    /// <summary>Weapon-driven staged state for this Crown receiver.</summary>
    public VehicleDestructionStage WeaponDestructionStage => _weaponDestruction.Stage;
    public int WeaponCumulativeDamage => _weaponDestruction.CumulativeVisualDamage;
    public int WeaponDetachedPartCount => _debris.Count + _pendingDetach.Count + _brokenGlass.Count;
    public int WeaponDentCount => _dents.Count;
    public bool IsWeaponPartGone(string id) =>
        _brokenGlass.Contains(id) || _debris.ContainsKey(id) || _pendingDetach.Contains(id);

    /// <summary>
    /// Applies one already-applied weapon hit to the existing Crown parts. It reuses
    /// the same detach/glass/dent paths as ramming; shock advances no visuals.
    /// </summary>
    public VehicleDamageEvent ApplyWeaponDamage(Vector3 worldPoint, int damage, DamageType type,
        int remainingHull = 0, int maxHull = 0)
    {
        if (_model == null || damage <= 0 || !worldPoint.IsFinite())
            return default;

        Vector3 local = _model.ToLocal(worldPoint);
        VehicleDamageEvent damageEvent = _weaponDestruction.Apply(new VehicleDamageInput
        {
            LocalImpactPoint = local,
            Type = type,
            AppliedDamage = damage,
            RemainingHull = remainingHull,
            MaxHull = maxHull
        });
        if (!damageEvent.Accepted || damageEvent.StunnedOnly)
            return damageEvent;

        Vector3 away = _kart != null
            ? (worldPoint - _kart.GlobalPosition)
            : _model.GlobalBasis.Z;
        away.Y = Mathf.Max(0.15f, away.Y);
        away = away.LengthSquared() > 0.0001f ? away.Normalized() : Vector3.Up;
        float speed = Mathf.Clamp(damage * 1.4f, 8.0f, 34.0f);

        Vector4 delta = damageEvent.DentDelta;
        if (delta.X > 0.0f) AddDent("Dent_Front", delta.X);
        if (delta.Y > 0.0f) AddDent("Dent_Rear", delta.Y);
        if (delta.Z > 0.0f) AddDent("Dent_Right", delta.Z);
        if (delta.W > 0.0f) AddDent("Dent_Left", delta.W);
        if (damageEvent.Zone == VehicleImpactZone.Roof)
            AddDent("Dent_Roof", Mathf.Clamp(damage / 180.0f, 0.02f, 0.18f));

        ApplyWeaponParts(damageEvent.NewParts, local, away, speed);
        return damageEvent;
    }

    private void ApplyWeaponParts(VehicleDamagePart parts, Vector3 local, Vector3 away, float speed)
    {
        if (parts == VehicleDamagePart.None)
            return;

        for (int partIndex = 1; partIndex <= 11; partIndex++)
        {
            var flag = (VehicleDamagePart)(1 << partIndex);
            if ((parts & flag) == 0)
                continue;
            string id = MapWeaponPartToCrownPart(flag, local);
            if (id.Length == 0 || !_parts.TryGetValue(id, out Node3D part))
                continue;

            if (id.StartsWith("Glass", System.StringComparison.Ordinal))
            {
                BreakGlass(id, away, speed);
                continue;
            }

            if (id == "RoofSign" && _kart != null && !_kart.CrownRoofSignVisible)
                continue;

            if (_kart == null)
                part.Visible = false;
            else
                QueueDetach(id, away, speed);

            if (id == "Bumper_Front")
                BreakFittedLamp(true, local.X);
            else if (id == "Bumper_Rear")
                BreakFittedLamp(false, local.X);
        }
    }

    /// <summary>Maps a shared cab part bit onto the Crown GLB part names.</summary>
    public static string MapWeaponPartToCrownPart(VehicleDamagePart part, Vector3 local)
    {
        bool front = local.Z >= 0.0f;
        return part switch
        {
            VehicleDamagePart.FrontBumper => "Bumper_Front",
            VehicleDamagePart.RearBumper => "Bumper_Rear",
            VehicleDamagePart.Hood => "Hood",
            VehicleDamagePart.Trunk => "Trunk",
            // The GLB wrapper swaps source left/right: -X is the right side.
            VehicleDamagePart.LeftDoor => front ? "Door_FR" : "Door_RR",
            VehicleDamagePart.RightDoor => front ? "Door_FL" : "Door_RL",
            VehicleDamagePart.RoofSign => "RoofSign",
            VehicleDamagePart.Windshield => "Glass_Windshield",
            VehicleDamagePart.RearGlass => "Glass_Rear",
            VehicleDamagePart.LeftGlass => front ? "Glass_FR" : "Glass_RR",
            VehicleDamagePart.RightGlass => front ? "Glass_FL" : "Glass_RL",
            _ => string.Empty
        };
    }

    public void ApplyImpact(Vector3 worldPoint, float impactSpeed)
    {
        if (_model == null || _kart == null || impactSpeed <= 0.0f) return;
        Vector3 local = _model.ToLocal(worldPoint);
        // The imported GLB faces -Z and is wrapped with a 180 degree yaw. In
        // model-local space +Z is the car's front; source left/right suffixes
        // are swapped relative to kart space by that wrapper.
        bool front = local.Z >= 0.0f;
        bool sideHit = Mathf.Abs(local.X) > 0.42f && Mathf.Abs(local.Z) < 0.92f;
        string doorId = sideHit
            ? $"Door_{(front ? "F" : "R")}{(local.X < 0.0f ? "R" : "L")}"
            : string.Empty;
        if (doorId.Length > 0 && _debris.ContainsKey(doorId)) return;
        if (!sideHit)
            AddDent(front ? "Dent_Front" : "Dent_Rear", Mathf.Clamp((impactSpeed - 2.0f) / 55.0f, 0.025f, 0.34f));
        else
        {
            // The wrapper rotates source +X onto negative model X.
            string sideDent = local.X < 0.0f ? "Dent_Right" : "Dent_Left";
            AddDent(sideDent, Mathf.Clamp((impactSpeed - 3.0f) / 60.0f, 0.02f, 0.30f));
        }
        if (local.Y > 0.72f && impactSpeed > 8.0f)
            AddDent("Dent_Roof", Mathf.Clamp((impactSpeed - 6.0f) / 90.0f, 0.02f, 0.18f));

        Vector3 away = (worldPoint - _kart.GlobalPosition).Normalized();
        if (away.LengthSquared() < 0.01f) away = _kart.GlobalBasis.Z;
        if (impactSpeed < 8.0f) return;

        if (sideHit)
        {
            string pane = doorId.Replace("Door", "Glass", StringComparison.Ordinal);
            if (impactSpeed >= 10.0f) BreakGlass(pane, away, impactSpeed);
            if (impactSpeed >= 16.0f) QueueDetach(doorId, away, impactSpeed);
        }
        else if (front)
        {
            if (impactSpeed >= 11.0f) QueueDetach("Bumper_Front", away, impactSpeed);
            if (impactSpeed >= 15.0f) QueueDetach("Grille", away, impactSpeed);
            if (impactSpeed >= 21.0f) QueueDetach("Hood", away, impactSpeed);
            if (impactSpeed >= 17.0f) BreakGlass("Glass_Windshield", away, impactSpeed);
            if (impactSpeed >= 14.0f) BreakFittedLamp(true, local.X);
        }
        else
        {
            if (impactSpeed >= 11.0f) QueueDetach("Bumper_Rear", away, impactSpeed);
            if (impactSpeed >= 18.0f) QueueDetach("Trunk", away, impactSpeed);
            if (impactSpeed >= 17.0f) BreakGlass("Glass_Rear", away, impactSpeed);
            if (impactSpeed >= 14.0f) BreakFittedLamp(false, local.X);
        }

        if (local.Y > 0.8f && impactSpeed >= 15.0f && _kart.CrownRoofSignVisible &&
            _parts.TryGetValue("RoofSign", out Node3D roofSign) && roofSign.Visible && !_debris.ContainsKey("RoofSign"))
            QueueDetach("RoofSign", away + Vector3.Up * 0.35f, impactSpeed);
    }

    private void AddDent(string key, float amount)
    {
        _dents[key] = Mathf.Clamp(_dents.GetValueOrDefault(key) + amount, 0.0f, 1.0f);
        ApplyDents(_model);
    }

    private void ApplyDents(Node node)
    {
        if (node is MeshInstance3D instance && instance.Mesh is ArrayMesh arrayMesh)
        {
            for (int i = 0; i < arrayMesh.GetBlendShapeCount(); i++)
            {
                string name = arrayMesh.GetBlendShapeName(i).ToString();
                if (_dents.TryGetValue(name, out float weight)) instance.SetBlendShapeValue(i, weight);
            }
        }
        foreach (Node child in node.GetChildren()) ApplyDents(child);
    }

    private void BreakGlass(string id, Vector3 away, float speed)
    {
        if (!_brokenGlass.Add(id) || !_parts.TryGetValue(id, out Node3D pane)) return;
        pane.Visible = false;
        // Showroom/standalone crowns have no kart to host fragments.
        if (_kart == null) return;
        int generation = _damageGeneration;
        Callable.From(() =>
        {
            if (generation == _damageGeneration && GodotObject.IsInstanceValid(pane))
                SpawnGlassFragments(id, away, speed);
        }).CallDeferred();
    }

    private void SpawnGlassFragments(string id, Vector3 away, float speed)
    {
        if (_glassFragments.Count >= MaxGlassFragments || _kart == null || !_kart.IsInsideTree()) return;
        // These fragments use the same GLB origin as the intact car. Take only
        // the hit pane, and release the unused template before the next frame.
        _shardScene ??= GD.Load<PackedScene>("res://assets/crown-victoria/taxi_glass_debris.scn");
        Node template = _shardScene.Instantiate();
        Transform3D frame = _model.GetNode<Node3D>("VehicleVisual").GlobalTransform;
        Node parent = _kart.GetParent();
        int index = 0;
        foreach (Node child in template.FindChildren($"Shard_{id}_*", "MeshInstance3D", true, false))
        {
            if (_glassFragments.Count >= MaxGlassFragments) break;
            var shard = (MeshInstance3D)child;
            Transform3D pose = frame * shard.Transform;
            var body = new RigidBody3D
            {
                Name = "CrownGlassFragment", Mass = .03f,
                CollisionLayer = 0, CollisionMask = 0
            };
            parent.AddChild(body);
            body.GlobalPosition = pose.Origin;
            shard.Owner = null;
            shard.Reparent(body, false);
            shard.Transform = new Transform3D(pose.Basis, Vector3.Zero);
            Vector3 spread = new(Mathf.Cos(index * 2.4f), .45f + index % 4 * .36f, Mathf.Sin(index * 2.4f));
            body.LinearVelocity = _kart.LinearVelocity + away * (speed * .085f) + spread;
            body.AngularVelocity = spread * (4.5f + index % 5);
            _glassFragments.Add(body);
            index++;
            // A child timer is cancelled automatically if the car is repaired.
            var life = new Timer { OneShot = true, WaitTime = 1.35f };
            body.AddChild(life);
            life.Timeout += () =>
            {
                _glassFragments.Remove(body);
                body.QueueFree();
            };
            life.Start();
        }
        template.Free();
    }

    private void QueueDetach(string id, Vector3 direction, float speed)
    {
        if (_debris.ContainsKey(id) || !_pendingDetach.Add(id)) return;
        int generation = _damageGeneration;
        Callable.From(() =>
        {
            if (generation == _damageGeneration) Detach(id, direction, speed);
        }).CallDeferred();
    }

    private void Detach(string id, Vector3 direction, float speed)
    {
        _pendingDetach.Remove(id);
        if (_debris.ContainsKey(id) || !_parts.TryGetValue(id, out Node3D part) || !_rest.ContainsKey(id)) return;
        MeshInstance3D mesh = FindMesh(part);
        if (mesh?.Mesh == null) return;
        float mass = id.StartsWith("Door", StringComparison.Ordinal) ? 24.0f :
            id == "RoofSign" ? 3.0f : id.StartsWith("Bumper", StringComparison.Ordinal) ? 8.0f : 12.0f;
        var body = new RigidBody3D
        {
            Name = $"CrownDebris_{id}", Mass = mass, CollisionLayer = 2, CollisionMask = 1,
            ContinuousCd = true, GravityScale = 1.0f
        };
        Node parent = _kart.GetParent() ?? GetTree().CurrentScene;
        parent.AddChild(body);
        Transform3D partWorld = part.GlobalTransform;
        body.GlobalTransform = new Transform3D(partWorld.Basis.Orthonormalized(), partWorld.Origin);
        part.Reparent(body, true);
        CollisionShape3D shape = new() { Name = "DebrisHull", Shape = mesh.Mesh.CreateConvexShape(true, true) };
        body.AddChild(shape);
        shape.GlobalTransform = mesh.GlobalTransform;
        body.AddCollisionExceptionWith(_kart);
        body.LinearVelocity = _kart.LinearVelocity + _kart.AngularVelocity.Cross(body.GlobalPosition - _kart.GlobalPosition);
        body.AngularVelocity = _kart.AngularVelocity;
        body.ApplyCentralImpulse((direction + Vector3.Up * 0.3f).Normalized() * Mathf.Clamp(speed * 0.22f, 1.5f, 12.0f) * mass);
        body.ApplyTorqueImpulse(new Vector3(0.0f, 0.0f, 1.0f).Cross(direction) * speed * mass * 0.035f);
        _debris[id] = body;
    }

    private static MeshInstance3D FindMesh(Node node)
    {
        if (node is MeshInstance3D mesh) return mesh;
        foreach (Node child in node.GetChildren())
        {
            MeshInstance3D found = FindMesh(child);
            if (found != null) return found;
        }
        return null;
    }

    public void ResetDamage()
    {
        _damageGeneration++;
        _weaponDestruction.Reset();
        foreach (var (id, body) in _debris)
        {
            if (GodotObject.IsInstanceValid(body) && _parts.TryGetValue(id, out Node3D part) &&
                _rest.TryGetValue(id, out var rest) && GodotObject.IsInstanceValid(rest.Parent))
            {
                part.Reparent(rest.Parent, false);
                part.Transform = rest.Transform;
            }
            if (GodotObject.IsInstanceValid(body)) body.QueueFree();
        }
        _debris.Clear();
        _pendingDetach.Clear();
        foreach (RigidBody3D body in _glassFragments)
            if (GodotObject.IsInstanceValid(body)) body.QueueFree();
        _glassFragments.Clear();
        foreach (string id in _brokenGlass)
            if (_parts.TryGetValue(id, out Node3D glass)) glass.Visible = true;
        _brokenGlass.Clear();
        _dents.Clear();
        if (_model != null) ClearDents(_model);
        ResetLamps();
        SetRoofSignVisible(_kart?.CrownRoofSignVisible ?? true);
        ResetMotion();
    }

    private void CleanupDebris()
    {
        _damageGeneration++;
        foreach (RigidBody3D body in _glassFragments)
            if (GodotObject.IsInstanceValid(body)) body.QueueFree();
        _glassFragments.Clear();
        foreach (RigidBody3D body in _debris.Values)
            if (GodotObject.IsInstanceValid(body)) body.QueueFree();
        _debris.Clear();
        _pendingDetach.Clear();
    }

    private static void ClearDents(Node node)
    {
        if (node is MeshInstance3D instance && instance.Mesh is ArrayMesh arrayMesh)
            for (int i = 0; i < arrayMesh.GetBlendShapeCount(); i++) instance.SetBlendShapeValue(i, 0.0f);
        foreach (Node child in node.GetChildren()) ClearDents(child);
    }
}
