using Godot;
using System;

public partial class CompassArrow : Node3D
{
    private MeshInstance3D _meshInstance;
    private StandardMaterial3D _arrowMaterial;
    private Color? _objectiveColor;
    private float _timeAccumulator = 0.0f;

    // Keep the direction silhouette readable even when aimed away from the camera.
    private const float HoverHeight = 2.78f;
    private const float BobAmplitude = 0.07f;
    private const float BobSpeed = 4.5f;
    private const float HideWithinMeters = 7.0f;
    private const float FullOpacityMeters = 28.0f;

    public override void _Ready()
    {
        using var shape = new SurfaceTool();
        shape.Begin(Mesh.PrimitiveType.Triangles);
        // Slightly slimmer silhouette keeps the destination readable with less center occlusion.
        var points = new Vector2[] { new(0,.34f), new(.33f,.00f), new(.14f,.00f),
            new(.14f,-.31f), new(-.14f,-.31f), new(-.14f,0), new(-.33f,0) };
        Color faceCenter = new(0.78f, 0.98f, 0.78f);
        Color faceEdge = Colors.White;
        Color sideFront = new(0.30f, 0.56f, 0.26f);
        Color sideBack = new(0.14f, 0.30f, 0.12f);
        var back = new Vector3(0, -0.062f, -0.064f);
        for (int i = 0; i < points.Length; ++i)
        {
            int j = (i + 1) % points.Length;
            Vector3 a = new(points[i].X, points[i].Y, 0);
            Vector3 b = new(points[j].X, points[j].Y, 0);
            // Front face: bright rim with a softer center gives shape without losing loudness.
            shape.SetColor(faceCenter);
            shape.AddVertex(Vector3.Zero);
            shape.SetColor(faceEdge);
            shape.AddVertex(a);
            shape.SetColor(faceEdge);
            shape.AddVertex(b);
            // Side extrusion: darker back edge gives a crisp bevel against dusk/rain.
            shape.SetColor(sideFront);
            shape.AddVertex(a);
            shape.SetColor(sideBack);
            shape.AddVertex(a + back);
            shape.SetColor(sideFront);
            shape.AddVertex(b);
            shape.SetColor(sideFront);
            shape.AddVertex(b);
            shape.SetColor(sideBack);
            shape.AddVertex(a + back);
            shape.SetColor(sideBack);
            shape.AddVertex(b + back);
        }
        var arrowMesh = shape.Commit();
        _arrowMaterial = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            NoDepthTest = false
        };

        _meshInstance = new MeshInstance3D
        {
            Name = "ArrowMesh",
            Mesh = arrowMesh,
            MaterialOverride = _arrowMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_meshInstance);

        // Position above the kart
        Position = new Vector3(0.0f, HoverHeight, 0.0f);
        Visible = false;
    }

    public override void _Process(double delta)
    {
        var parentKart = GetParent<Kart>();
        if (parentKart == null || !IsInstanceValid(parentKart))
            return;

        // Only show arrow for local player
        if (!parentKart.IsLocalPlayer)
        {
            Visible = false;
            return;
        }

        // Match the HUD, including the local player's fare, radar and damage restrictions.
        if (TaxiMode.Instance == null || !parentKart.ControlsEnabled || parentKart.BoardingProgress > 0 ||
            !TaxiMode.Instance.TryGetObjectiveForKart(parentKart, out var target))
        {
            Visible = false;
            return;
        }

        _timeAccumulator += (float)delta;
        float hoverOffset = AccessibilitySettings.ReducedMotion ? 0 : Mathf.Sin(_timeAccumulator * BobSpeed) * BobAmplitude;
        Position = new Vector3(0.0f, HoverHeight + hoverOffset, 0.0f);
        Vector3 targetPos = new(target.WorldPosition.X, GlobalPosition.Y, target.WorldPosition.Z);
        Color arrowColor = target.Color;

        // Shrink the cue out as the objective arrives so it never sits on top of the pickup or
        // drop-off marker it is pointing at.
        float distance = GlobalPosition.DistanceTo(targetPos);
        if (distance <= HideWithinMeters)
        {
            Visible = false;
            return;
        }

        Visible = true;
        var camera = GetViewport().GetCamera3D();
        if (camera == null) return;
        // Keep the cue off the vanishing point as the camera pulls back.
        Position += Vector3.Up * Mathf.Clamp((camera.GlobalPosition.DistanceTo(parentKart.GlobalPosition) - 5.3f) * .36f, 0f, .86f);
        var basis = camera.GlobalBasis.Orthonormalized();
        var heading = targetPos - GlobalPosition;
        var right = basis.X;
        right.Y = 0f;
        right = right.Normalized();
        float angle = Mathf.Atan2(-heading.Dot(right), heading.Dot(Vector3.Up.Cross(right)));
        float t = Mathf.SmoothStep(HideWithinMeters, FullOpacityMeters, distance);
        _meshInstance.GlobalBasis = basis * new Basis(Vector3.Back, angle)
            * Basis.FromScale(Vector3.One * Mathf.Lerp(.42f, .80f, t));
        if (_objectiveColor != arrowColor)
        {
            _objectiveColor = arrowColor;
            _arrowMaterial.AlbedoColor = arrowColor.Lerp(new Color("58ff35"), .70f);
        }
    }
}
