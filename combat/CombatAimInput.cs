using Godot;

/// <summary>
/// Turns mouse, right-stick, and touch-drag motion into the same yaw/pitch angles
/// and records the active input family so AimSolver can use the matching assist
/// table. Manual motion suspends assist briefly instead of disabling it forever.
/// </summary>
public sealed class CombatAimInput
{
    public const float MouseYawSensitivity = 0.0026f;
    public const float MousePitchSensitivity = 0.0022f;
    public const float TouchYawSensitivity = 0.0036f;
    public const float TouchPitchSensitivity = 0.0030f;
    public const float GamepadYawRate = 2.25f;
    public const float GamepadPitchRate = 1.55f;
    public const float AssistOverrideSeconds = 0.35f;

    public AimInputMode Mode { get; private set; } = AimInputMode.Mouse;
    public float OverrideRemaining { get; private set; }
    public bool AssistSuspended => OverrideRemaining > 0.0f;
    public float LastStickMagnitude { get; private set; }

    public void Reset()
    {
        Mode = AimInputMode.Mouse;
        OverrideRemaining = 0.0f;
        LastStickMagnitude = 0.0f;
    }

    public void ClearOverride()
    {
        OverrideRemaining = 0.0f;
    }

    /// <summary>Used by test helpers / explicit aim snaps to pause assist briefly.</summary>
    public void SuspendAssist(float seconds = AssistOverrideSeconds)
    {
        OverrideRemaining = Mathf.Max(OverrideRemaining, seconds);
    }

    public void Tick(float dt)
    {
        if (OverrideRemaining > 0.0f)
            OverrideRemaining = Mathf.Max(0.0f, OverrideRemaining - Mathf.Max(0.0f, dt));
    }

    /// <summary>Applies pointer motion while captured. Returns true when the event moved the aim.</summary>
    public bool ApplyMouseMotion(Vector2 relative, ref float yaw, ref float pitch, float pitchMin, float pitchMax)
    {
        Mode = AimInputMode.Mouse;
        if (relative.LengthSquared() < 0.0001f)
            return false;
        yaw -= relative.X * MouseYawSensitivity;
        pitch = Mathf.Clamp(pitch - relative.Y * MousePitchSensitivity, pitchMin, pitchMax);
        if (relative.LengthSquared() > 0.25f)
            OverrideRemaining = AssistOverrideSeconds;
        return true;
    }

    /// <summary>Applies right-stick aim continuously. Deadzone is already applied by InputMap.</summary>
    public bool ApplyStick(Vector2 stick, float dt, ref float yaw, ref float pitch, float pitchMin, float pitchMax)
    {
        LastStickMagnitude = stick.Length();
        if (LastStickMagnitude < 0.12f || dt <= 0.0f)
            return false;
        Mode = AimInputMode.Gamepad;
        Vector2 clamped = stick.LengthSquared() > 1.0f ? stick.Normalized() : stick;
        // A small quadratic response keeps fine aim controllable while still reaching
        // full turn speed at the rim of the stick.
        Vector2 curved = new(clamped.X * Mathf.Abs(clamped.X), clamped.Y * Mathf.Abs(clamped.Y));
        Vector2 amount = clamped.Lerp(curved, 0.55f);
        yaw -= amount.X * GamepadYawRate * dt;
        pitch = Mathf.Clamp(pitch - amount.Y * GamepadPitchRate * dt, pitchMin, pitchMax);
        if (LastStickMagnitude > 0.9f)
            OverrideRemaining = AssistOverrideSeconds;
        return true;
    }

    /// <summary>Applies finger drag within the right aim zone (relative pixels).</summary>
    public bool ApplyTouchDrag(Vector2 relative, ref float yaw, ref float pitch, float pitchMin, float pitchMax)
    {
        Mode = AimInputMode.Touch;
        if (relative.LengthSquared() < 0.0001f)
            return false;
        yaw -= relative.X * TouchYawSensitivity;
        pitch = Mathf.Clamp(pitch - relative.Y * TouchPitchSensitivity, pitchMin, pitchMax);
        // 28 px is roughly a 5.8 degree drag at the touch sensitivity above.
        if (relative.LengthSquared() > 28.0f * 28.0f)
            OverrideRemaining = AssistOverrideSeconds;
        return true;
    }

    /// <summary>Explicitly enters gamepad mode when a pad combat button is pressed.</summary>
    public void NotifyGamepadButton()
    {
        Mode = AimInputMode.Gamepad;
    }

    /// <summary>Marks touch as the active aim source when a right-side drag begins.</summary>
    public void NotifyTouch()
    {
        Mode = AimInputMode.Touch;
    }
}
