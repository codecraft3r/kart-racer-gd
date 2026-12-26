using Godot;
using System.Collections.Generic;

/// One low-resolution mirror shared by the tidal strip and the active map.
/// Layer 20 is opt-in. Receivers, UI and the grading quad must never see themselves.
internal sealed class WaterReflection
{
    internal const uint Layer = 1u << 19;
    private readonly SubViewport _target;
    private readonly Camera3D _mirror;
    private readonly List<ShaderMaterial> _receivers = new(3);
    private float _weight;
    private float _sinceDraw;
    private Transform3D _previousPose;

    internal WaterReflection(Node3D owner)
    {
        _target = new SubViewport
        {
            Name = "WaterReflection", World3D = owner.GetWorld3D(),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
            GuiDisableInput = true, HandleInputLocally = false,
            Size = new Vector2I(320, 180), MeshLodThreshold = 4f,
            PositionalShadowAtlasSize = 0
        };
        owner.AddChild(_target);
        _mirror = new Camera3D
        {
            Name = "ReflectedCoast", CullMask = Layer,
            PhysicsInterpolationMode = Node.PhysicsInterpolationModeEnum.Off,
            Current = true
        };
        _target.AddChild(_mirror);
    }

    internal void Bind(ShaderMaterial material)
    {
        if (material == null) return;
        material.SetShaderParameter("planar_map", _target.GetTexture());
        material.SetShaderParameter("planar_weight", _weight);
        _receivers.Add(material);
    }

    internal void Update(Camera3D source, float level, bool enabled, bool near, float delta)
    {
        // Fade at shore-cell boundaries. Menus and Fast mode switch off immediately.
        bool starting = _weight == 0f;
        float weight = enabled ? Mathf.MoveToward(_weight, near ? 1f : 0f, delta * 6f) : 0f;
        if (weight != _weight)
        {
            _weight = weight;
            foreach (var material in _receivers)
                material.SetShaderParameter("planar_weight", weight);
        }
        if (weight <= 0f) return;

        // Waves move at full rate. Reuse the distant image between draws on
        // straights, refreshing immediately for a turn, cut or large change of FOV.
        _sinceDraw += delta;
        Transform3D pose = source.GetCameraTransform();
        if (!starting && _sinceDraw < 1f / 30f &&
            pose.Origin.DistanceSquaredTo(_previousPose.Origin) < 2.25f &&
            pose.Basis.Z.Dot(_previousPose.Basis.Z) > .99995f &&
            pose.Basis.Y.Dot(_previousPose.Basis.Y) > .99995f &&
            Mathf.Abs(source.Fov - _mirror.Fov) < .75f) return;
        _sinceDraw = 0f;
        _previousPose = pose;
        Vector2I window = source.GetWindow().Size;
        int height = Mathf.Clamp(Mathf.RoundToInt(320f * window.Y / Mathf.Max(1, window.X)), 96, 480);
        if (_target.Size.Y != height) _target.Size = new Vector2I(320, height);
        _target.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        // Reflect position and axes across y = level. Negate camera up to
        // restore handedness, then invert screen Y when sampling in the shader.
        Vector3 flip = new(1, -1, 1);
        Basis b = pose.Basis;
        _mirror.GlobalTransform = new Transform3D(
            new Basis(b.X * flip, -b.Y * flip, b.Z * flip), pose.Origin * flip + Vector3.Up * (2 * level));
        _mirror.Fov = source.Fov;
        _mirror.KeepAspect = source.KeepAspect;
        _mirror.Far = Mathf.Min(460f, source.Far);
    }
}
