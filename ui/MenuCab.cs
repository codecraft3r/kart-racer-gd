using Godot;
using System.Collections.Generic;

/// <summary>One rendered frame of the selected car for the main menu.</summary>
internal partial class MenuCab : TextureRect
{
    private static readonly Vector2I PreviewSize = new(1100, 550);
    private static readonly Vector3 ViewDirection = new Vector3(.84f, .16f, .65f).Normalized();
    private SubViewport _viewport;
    private Camera3D _camera;
    private Vector4 _previewAxles;
    private Transform3D _previewTransform;
    private Node3D _car;
    private MeshInstance3D _road;
    public bool CloseUp { get; init; }
    private ulong _sourceId;
    private int _paint = -1;
    private int _styleRevision;
    private bool _sign;
    private float _orbit;
    private List<Vector3> _framePoints;
    private bool _inspectDamage;
    private Tween _turnTween;

    public override void _GuiInput(InputEvent input)
    {
        if (!CloseUp || _viewport == null) return;
        if (input is InputEventMouseMotion motion && motion.ButtonMask.HasFlag(MouseButtonMask.Left))
        {
            _turnTween?.Kill();
            SetOrbit(_orbit - motion.Relative.X * .009f);
            AcceptEvent();
        }
    }

    public void Turn(float angle)
    {
        if (_framePoints == null || _viewport == null) return;
        float target = _orbit + angle;
        _turnTween?.Kill();
        if (AccessibilitySettings.ReducedMotion) { SetOrbit(target); return; }
        _turnTween = CreateTween();
        _turnTween.TweenMethod(Callable.From<float>(SetOrbit), _orbit, target, 0.12f).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
    }

    private void SetOrbit(float value)
    {
        if (_viewport == null || _framePoints == null) return;
        _orbit = Mathf.PosMod(value, Mathf.Tau);
        FrameVehicle(_framePoints);
        _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    public override void _Ready()
    {
        // The preview renders once while gameplay is paused. Interpolating from the
        // last car's camera would freeze a half-finished transition into the texture.
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        ExpandMode = ExpandModeEnum.IgnoreSize;
        StretchMode = StretchModeEnum.KeepAspectCentered;
        MouseFilter = CloseUp ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
        if (CloseUp)
        {
            MouseDefaultCursorShape = CursorShape.Drag;
            Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shader/workshop.gdshader") };
        }
    }

    // The MSAA render target is useful only while choosing a car.
    public void ReleasePreview()
    {
        if (_viewport == null) return;
        _turnTween?.Kill();
        _turnTween = null;
        Texture = null;
        _viewport.QueueFree();
        _viewport = null;
        _camera = null;
        _car = null;
        _road = null;
        _sourceId = 0;
        _framePoints = null;
        _orbit = 0;
    }

    public void ShowCar(Kart kart, bool inspectDamage = false)
    {
        if (!IsInsideTree() || !IsInstanceValid(kart) || !kart.IsInsideTree())
            return;

        Node3D visuals = kart.GetNodeOrNull<Node3D>("VisualContainer");
        if (visuals == null) return;
        Node3D source = visuals.GetNodeOrNull<Node3D>("VehicleOptionVisual");
        if (source == null) return;
        ulong sourceId = source.GetInstanceId();
        if (_sourceId == sourceId && inspectDamage == _inspectDamage && _styleRevision == kart.StyleRevision && _paint == kart.CrownPaintIndex && _sign == kart.CrownRoofSignVisible)
            return;

        if (_viewport == null) BuildStage();
        foreach (Node child in _car.GetChildren())
        {
            _car.RemoveChild(child);
            child.QueueFree();
        }

        var bounds = new List<Vector3>();
        _inspectDamage = inspectDamage;
        if (CloseUp && Material is ShaderMaterial stage)
            stage.SetShaderParameter("impact", inspectDamage);
        _previewTransform = source.Transform;
        _previewAxles = source is MeshInstance3D body && body.Mesh != null && body.Mesh.HasMeta("axles")
            ? body.Mesh.GetMeta("axles").AsVector4() : Vector4.Zero;
        CopyVisuals(source, source.Transform, bounds, kart.PreviewFinish(inspectDamage));
        if (bounds.Count == 0)
        {
            Texture = null;
            return;
        }

        if (visuals.GetNodeOrNull<Node3D>("CabTopper") is { } roof)
            CopyVisuals(roof, roof.Transform, bounds);
        _styleRevision = kart.StyleRevision;
        var shader = (ShaderMaterial)_road.MaterialOverride;
        var glow = CosmeticCatalog.Find(kart.GlowId);
        shader.SetShaderParameter("neon", glow.HasValue ? Color.FromString(glow.Value.HexColor, Colors.Black) : Colors.Black);
        shader.SetShaderParameter("prism", kart.GlowId == "prismatic");
        _sourceId = sourceId;
        _paint = kart.CrownPaintIndex;
        _sign = kart.CrownRoofSignVisible;
        _framePoints = bounds;
        _turnTween?.Kill();
        _orbit = AccessibilitySettings.ReducedMotion || !CloseUp ? 0f : -0.18f;
        FrameVehicle(bounds);
        Texture = _viewport.GetTexture();
        if (!CloseUp || AccessibilitySettings.ReducedMotion) { _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once; return; }
        _turnTween = CreateTween();
        _turnTween.TweenMethod(Callable.From<float>(SetOrbit), _orbit, 0f, 0.22f).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
    }

    private void BuildStage()
    {
        _viewport = new SubViewport
        {
            Name = "MenuCabViewport",
            Size = PreviewSize,
            OwnWorld3D = true,
            TransparentBg = true,
            Msaa3D = Viewport.Msaa.Msaa4X,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled
        };
        AddChild(_viewport);
        _viewport.AddChild(new WorldEnvironment
        {
            Environment = new Environment
            {
                AmbientLightSource = Environment.AmbientSource.Color,
                AmbientLightColor = new Color(.62f, .72f, 1f),
                AmbientLightEnergy = .46f,
                TonemapMode = Environment.ToneMapper.Filmic
            }
        });
        _car = new Node3D { Name = "VehiclePresentation" };
        _viewport.AddChild(_car);

        AddLight("GoldKey", new Vector3(-.15f, .65f, 1f), new Color(1f, .78f, .49f), 1.42f);
        AddLight("CyanFill", new Vector3(1f, .24f, .09f), new Color(.28f, .84f, 1f), .64f);
        AddLight("PinkRim", new Vector3(-.38f, .54f, -1f), new Color(1f, .28f, .55f), 1.42f);

        _camera = new Camera3D { Name = "MenuCabCamera", Fov = 28f, Near = .045f, Far = 80f, Current = true };
        _viewport.AddChild(_camera);

        _road = new MeshInstance3D
        {
            Name = "WetRoadContact",
            Mesh = new PlaneMesh { Size = Vector2.One },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new ShaderMaterial
            {
                RenderPriority = -10,
                Shader = new Shader { Code = @"
shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, fog_disabled;
uniform vec3 neon : source_color;
uniform bool prism;
uniform vec3 tire_centers;
uniform vec2 tire_widths;
void fragment() {
    vec2 p = (UV - 0.5) * 2.0;
    vec2 contact_space = p / vec2(0.36, 0.63);
    float shell_contact = 0.69 * exp(-pow(length(contact_space), 4.0));
    // Both axles share a track. The four soft patches stay grounded while
    // the showroom camera orbits, even with the hood or doors removed.
    vec2 tire;
    tire.x = abs(abs(p.x) - tire_centers.x);
    tire.y = min(abs(p.y - tire_centers.y), abs(p.y - tire_centers.z));
    vec2 section = tire / max(tire_widths, vec2(.001));
    float contact = max(shell_contact, .91 * exp(-dot(section, section) * 2.6));
    float soft = 0.36 * exp(-5.8 * dot(p, p));
    float rain = 0.76 + 0.16 * sin(p.x * 187.0 + p.y * 15.0)
        + 0.08 * sin(p.x * 491.0 - p.y * 35.0);
    vec2 amber = (p - vec2(0.035, -0.34)) * vec2(4.8, 2.3);
    vec2 cyan = (p - vec2(0.40, 0.09)) * vec2(5.6, 2.8);
    vec2 rose = (p - vec2(-0.29, 0.39)) * vec2(5.5, 3.3);
    vec3 bounce = vec3(0.31, 0.12, 0.023) * exp(-dot(amber, amber))
        + vec3(0.026, 0.15, 0.23) * exp(-dot(cyan, cyan))
        + vec3(0.19, 0.026, 0.098) * exp(-dot(rose, rose));
    vec3 accent = prism ? 0.55 + 0.45 * cos(5.0 * p.x + vec3(0., 2., 4.)) : neon;
    float halo = exp(-pow(length(p / vec2(0.48, 0.72)), 4.0));
    bounce += 1.4 * accent * halo;
    float feather = 1.0 - smoothstep(0.67, 1.0, max(abs(p.x), abs(p.y)));
    ALBEDO = mix(vec3(0.012, 0.016, 0.04), rain * bounce, 1.0 - contact);
    ALPHA = clamp(feather * max(max(contact, soft), 0.26 * length(bounce) * rain), 0.0, 1.0);
}" }
            }
        };
        _viewport.AddChild(_road);
    }

    private void AddLight(string name, Vector3 from, Color color, float energy)
    {
        var light = new DirectionalLight3D { Name = name, LightColor = color, LightEnergy = energy };
        _viewport.AddChild(light);
        light.LookAtFromPosition(from, Vector3.Zero);
    }

    private void CopyVisuals(Node source, Transform3D transform, List<Vector3> bounds, Material finish = null)
    {
        // The showroom uses its own damage sample, even when a roof was
        // knocked off the live car in the previous shift.
        if (source is Node3D spatial && !spatial.Visible && spatial.Name != "CabTopper") return;
        if (source is MeshInstance3D mesh && mesh.Mesh != null &&
            mesh.CastShadow != GeometryInstance3D.ShadowCastingSetting.ShadowsOnly)
        {
            var clone = new MeshInstance3D
            {
                Name = mesh.Name,
                Transform = transform,
                Mesh = mesh.Mesh,
                LodBias = 4f,
                MaterialOverride = finish ?? mesh.MaterialOverride,
                MaterialOverlay = mesh.MaterialOverlay,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            for (int i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
            {
                Material material = mesh.GetSurfaceOverrideMaterial(i);
                if (material != null) clone.SetSurfaceOverrideMaterial(i, material);
            }
            _car.AddChild(clone, true);
            Aabb box = mesh.GetAabb();
            if (finish != null && CloseUp)
            {
                // The AABB above the nose and trunk is mostly empty air. Fit
                // the hood, canopy and roof sign separately at every orbit angle.
                var mount = mesh.Mesh.GetMeta("mount").AsVector3();
                var body = new Aabb(box.Position, new Vector3(box.Size.X, .91f, box.Size.Z));
                var cabin = new Aabb(new Vector3(-.61f, .42f, -1.23f), new Vector3(1.22f, mount.Y - .42f, 2.2f));
                var sign = new Aabb(mount - Vector3.Right * .28f, new Vector3(.56f, .2f, .10f));
                foreach (var section in new[] { body, cabin, sign })
                    for (int corner = 0; corner < 8; corner++) bounds.Add(transform * section.GetEndpoint(corner));
            }
            else
            {
                for (int corner = 0; corner < 8; corner++) bounds.Add(transform * box.GetEndpoint(corner));
            }
        }
        foreach (Node child in source.GetChildren())
        {
            Transform3D relative = child is Node3D child3D ? transform * child3D.Transform : transform;
            CopyVisuals(child, relative, bounds);
        }
    }

    private void FrameVehicle(List<Vector3> points)
    {
        Aabb bounds = new(points[0], Vector3.Zero);
        foreach (Vector3 point in points) bounds = bounds.Expand(point);

        Vector3 center = bounds.GetCenter();
        Vector3 forward = ViewDirection.Rotated(Vector3.Up, _orbit);
        Vector3 right = Vector3.Up.Cross(forward).Normalized();
        Vector3 up = forward.Cross(right);
        _camera.Fov = 28;
        float vertical = Mathf.Tan(Mathf.DegToRad(14f));
        float horizontal = vertical * PreviewSize.X / PreviewSize.Y;
        float distance = 0f;
        foreach (Vector3 point in points)
        {
            Vector3 relative = point - center;
            float depth = forward.Dot(relative);
            distance = Mathf.Max(distance, depth + Mathf.Abs(right.Dot(relative)) / (horizontal * .91f));
            distance = Mathf.Max(distance, depth + Mathf.Abs(up.Dot(relative)) / (vertical * .83f));
        }

        _camera.HOffset = _camera.VOffset = 0;
        _camera.LookAtFromPosition(center + forward * distance, center);
        _camera.ResetPhysicsInterpolation();
        // Fit projected corners in camera space. UnprojectPosition may still
        // use the prior render's camera while this paused viewport is idle.
        float aspect = (float)PreviewSize.X / PreviewSize.Y;
        float halfFov = 0.001f;
        foreach (Vector3 point in points)
        {
            Vector3 relative = point - center;
            float depth = Mathf.Max(_camera.Near, distance - forward.Dot(relative));
            float x = Mathf.Abs(right.Dot(relative)) / (depth * aspect);
            float y = Mathf.Abs(up.Dot(relative)) / depth;
            halfFov = Mathf.Max(halfFov, Mathf.Max(x / (CloseUp ? .94f : .78f), y / (CloseUp ? .94f : .81f)));
        }
        _camera.Fov = Mathf.RadToDeg(2f * Mathf.Atan(halfFov));

        _road.Position = new Vector3(center.X, bounds.Position.Y - .012f, center.Z);
        _road.Scale = new Vector3(bounds.Size.X * 2.35f, 1f, bounds.Size.Z * 1.65f);
        Vector3 front = _previewTransform * new Vector3(_previewAxles.X, -.21f, _previewAxles.Z);
        Vector3 rear = _previewTransform * new Vector3(_previewAxles.X, -.21f, _previewAxles.W);
        var finish = (ShaderMaterial)_road.MaterialOverride;
        finish.SetShaderParameter("tire_centers", new Vector3(
            2f * Mathf.Abs(front.X - center.X) / _road.Scale.X,
            2f * (front.Z - center.Z) / _road.Scale.Z,
            2f * (rear.Z - center.Z) / _road.Scale.Z));
        finish.SetShaderParameter("tire_widths", _previewAxles.X > 0
            ? new Vector2(.38f / _road.Scale.X, .62f / _road.Scale.Z) : Vector2.Zero);
    }
}
