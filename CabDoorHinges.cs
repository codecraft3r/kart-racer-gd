using Godot;

public partial class Kart
{
    private static readonly StringName DoorSwingParam = new("door_swing");
    private Vector2 _doorMount;
    private Hinge _leftDoor, _rightDoor;

    // A single angular degree of freedom per damaged door. The chassis stays
    // authoritative for collisions, including on frozen network replicas.
    private struct Hinge
    {
        private const float Rest = .36f;
        public float Angle;
        public float Rate;

        public void SetLoose(bool loose)
        {
            if (!loose) this = default;
            else if (Angle == 0f)
            {
                Angle = AccessibilitySettings.ReducedMotion ? Rest : .12f;
                Rate = AccessibilitySettings.ReducedMotion ? 0f : 5.8f;
            }
        }

        public void Step(float dt, float lateral, float air)
        {
            if (Angle == 0f) return;
            if (AccessibilitySettings.ReducedMotion)
            {
                Angle = Rest;
                Rate = 0f;
                return;
            }
            // A bent latch holds the panel ajar. Air pressure pushes the
            // trailing edge shut and cornering loads the two sides oppositely.
            float torque = 26f * (Rest - Angle) - air * Angle + lateral;
            Rate += (torque - 4.6f * Rate) * dt;
            Angle += Rate * dt;
            if (Angle < .045f || Angle > 1.18f)
            {
                Angle = Mathf.Clamp(Angle, .045f, 1.18f);
                Rate *= -.24f;
            }
        }
    }

    private void ConfigureDoorMount(Mesh mesh)
    {
        _doorMount = mesh.GetMeta("door_mount").AsVector2();
        _finish.SetShaderParameter("door_mount", _doorMount);
    }

    private void SyncDoorHinges()
    {
        _leftDoor.SetLoose((_panels.LooseDoors & (1 << 5)) != 0);
        _rightDoor.SetLoose((_panels.LooseDoors & (1 << 6)) != 0);
        _bodywork.ExtraCullMargin = _panels.LooseDoors == 0 ? .5f : 1.4f;
        _finish.SetShaderParameter(DoorSwingParam, new Vector2(_leftDoor.Angle, _rightDoor.Angle));
    }

    private void StepDoorHinges(float delta)
    {
        var before = new Vector2(_leftDoor.Angle, _rightDoor.Angle);
        float forward = LinearVelocity.Dot(GlobalBasis.Z);
        float lateral = Mathf.Clamp(forward * AngularVelocity.Dot(GlobalBasis.Y), -20f, 20f);
        float air = Mathf.Min(forward * forward * .018f, 26f);
        // Keep integration stable after a paused or slow frame.
        float elapsed = Mathf.Clamp(delta, 0f, .1f);
        int steps = Mathf.Max(1, Mathf.CeilToInt(elapsed * 90f));
        for (int i = 0; i < steps; ++i)
        {
            _leftDoor.Step(elapsed / steps, lateral, air);
            _rightDoor.Step(elapsed / steps, -lateral, air);
        }
        var after = new Vector2(_leftDoor.Angle, _rightDoor.Angle);
        if (after != before) _finish.SetShaderParameter(DoorSwingParam, after);
    }

    private void ReleaseDoor(int part, Transform3D body, Vector3 pivot,
        ref Transform3D source, ref Vector3 velocity, out Vector3 spin)
    {
        Hinge hinge = part == 5 ? _leftDoor : _rightDoor;
        spin = Vector3.Zero;
        if (hinge.Angle == 0f) return;
        float side = part == 5 ? -1f : 1f;
        var mount = new Vector3(side * _doorMount.X, pivot.Y, _doorMount.Y);
        // Positive rotation in the shader's XZ plane is negative yaw.
        var opening = new Basis(Vector3.Up, -side * hinge.Angle);
        source = new Transform3D(body.Basis * opening, body * (mount + opening * (pivot - mount)));
        spin = body.Basis.Y.Normalized() * (-side * hinge.Rate);
        velocity += spin.Cross(source.Origin - body * mount);
    }
}
