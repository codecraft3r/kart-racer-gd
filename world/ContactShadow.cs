using Godot;

/// <summary>
/// Shared, low-cost contact shadow: one flattened radial quad with a procedural
/// gradient material. No textures, no lights, no per-frame allocations.
/// </summary>
public partial class ContactShadow : MeshInstance3D
{
    private static PlaneMesh _sharedMesh;
    private static ShaderMaterial _sharedMaterial;
    private const float GroundEpsilon = 0.035f;
    private float _radius = 1f;

    public static ContactShadow Create(float radius, float opacity = 1f)
    {
        _sharedMesh ??= new PlaneMesh { Size = new Vector2(2f, 2f) };
        _sharedMaterial ??= new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://assets/shader/contact_shadow.gdshader"),
            RenderPriority = -1
        };
        // opacity is shared; radius gives per-instance size. Keep one conservative material.
        _sharedMaterial.SetShaderParameter("shadow_color", new Color(0.02f, 0.025f, 0.05f, 0.38f * opacity));

        return new ContactShadow
        {
            Name = "ContactShadow",
            Mesh = _sharedMesh,
            MaterialOverride = _sharedMaterial,
            CastShadow = ShadowCastingSetting.Off,
            GIMode = GeometryInstance3D.GIModeEnum.Disabled,
            TopLevel = true,
            Visible = false,
            Scale = new Vector3(radius, 1f, radius),
            _radius = radius
        };
    }

    public void SetRadius(float radius)
    {
        _radius = Mathf.Max(0.1f, radius);
        Scale = new Vector3(_radius, 1f, _radius);
    }

    /// <summary>
    /// Place the shadow on the ground. Pass a grounded point and surface normal.
    /// Radial sprite so yaw is irrelevant; only normal matters.
    /// </summary>
    public void SnapTo(Vector3 groundPoint, Vector3 groundNormal)
    {
        Vector3 normal = groundNormal.LengthSquared() > 0.0001f ? groundNormal.Normalized() : Vector3.Up;
        Vector3 pos = groundPoint + normal * GroundEpsilon;
        // Build a basis with Y = normal. X/Z orientation doesn't matter for a radial shadow.
        Vector3 z = normal.Cross(Vector3.Right);
        if (z.LengthSquared() < 0.0001f)
            z = normal.Cross(Vector3.Forward);
        z = z.Normalized();
        Vector3 x = z.Cross(normal).Normalized();
        Basis b = new Basis(x, normal, z).Scaled(new Vector3(_radius, 1f, _radius));
        GlobalTransform = new Transform3D(b, pos);
        Visible = true;
    }

    public void SnapToFlat(Vector3 worldPosition, float yOffset = 0.04f)
    {
        GlobalPosition = new Vector3(worldPosition.X, worldPosition.Y + yOffset, worldPosition.Z);
        Basis b = Basis.Identity.Scaled(new Vector3(_radius, 1f, _radius));
        GlobalBasis = b;
        Visible = true;
    }

    public void HideShadow()
    {
        Visible = false;
    }
}
