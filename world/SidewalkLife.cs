using Godot;

// Decorative foot traffic in surveyed sidewalk strips. Two shared draws
// for the active street, independent of head count and gameplay collision.
internal partial class SidewalkLife : Node3D
{
    private readonly record struct Walk(Vector3 Start, float Yaw, float Offset, float Length);
    private static readonly Walk[] Walks =
    {
        new(new(-40.38f, .08f, -342.51f), 2.3562f, 11.6f, 32),
        new(new(-40.38f, .08f, -342.51f), 2.3562f, -12.3f, 30),
        new(new(705, .08f, -139.67f), -1.845f, 8.7f, 40),
        new(new(398, .08f, -475.82f), 1.03f, 6.2f, 38)
    };
    private const int PerWalk = 4;
    private readonly MultiMesh[] _batches = new MultiMesh[2];
    private float _clock;
    private readonly ShaderMaterial[] _materials = new ShaderMaterial[2];
    private static readonly StringName Clock = "walk_clock";

    internal void Build()
    {
        for (int i = 0; i < _batches.Length; i++)
        {
            var body = CrowdBody.Make(i, Colors.White, .5f, true);
            _materials[i] = body.material;
            _batches[i] = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = body.mesh, InstanceCount = PerWalk * Walks.Length / 2 };
            AddChild(new MultiMeshInstance3D { Name = $"Walkers{i}", Multimesh = _batches[i],
                MaterialOverride = body.material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
        Pose();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!IsVisibleInTree() || AccessibilitySettings.ReducedMotion) return;
        _clock += (float)delta;
        Pose();
    }

    private void Pose()
    {
        foreach (var mat in _materials) mat.SetShaderParameter(Clock, _clock);
        for (int i = 0; i < Walks.Length; i++)
        {
            Walk w = Walks[i];
            var axis = new Basis(Vector3.Up, w.Yaw);
            for (int j = 0; j < PerWalk; j++)
            {
                int id = i * PerWalk + j;
                float distance = Mathf.PosMod(_clock * (1.19f + i * .055f) + (j + .21f + i * .13f) * w.Length * .5f, 2 * w.Length);
                float along = w.Length - Mathf.Abs(distance - w.Length);
                float turn = Mathf.SmoothStep(w.Length - .55f, w.Length + .55f, distance)
                    - Mathf.SmoothStep(2*w.Length - 1.1f, 2*w.Length, distance);
                var basis = axis * new Basis(Vector3.Up, turn * Mathf.Pi);
                Vector3 origin = w.Start + axis.Z * (along + 2) + axis.X * (w.Offset + .49f * Mathf.Cos(turn * Mathf.Pi));
                var batch = _batches[id % 2];
                batch.SetInstanceTransform(id/2, new Transform3D(basis, origin));
            }
        }
    }
}
