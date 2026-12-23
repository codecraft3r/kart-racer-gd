using Godot;
using System.Collections.Generic;

/// <summary>Confirms runtime-created combat actions carry both desktop and controller defaults.</summary>
public partial class CombatInputProbe : RefCounted
{
    public string[] CheckCombatInput()
    {
        var failures = new List<string>();
        InputBindings.LoadAndApply();

        ExpectAxis(failures, "aim_left", JoyAxis.RightX, -1.0f);
        ExpectAxis(failures, "aim_right", JoyAxis.RightX, 1.0f);
        ExpectAxis(failures, "aim_up", JoyAxis.RightY, -1.0f);
        ExpectAxis(failures, "aim_down", JoyAxis.RightY, 1.0f);
        ExpectAxis(failures, "aim_weapon", JoyAxis.TriggerLeft, 1.0f);
        ExpectAxis(failures, "fire_weapon", JoyAxis.TriggerRight, 1.0f);
        ExpectButton(failures, "reload_weapon", JoyButton.X);
        ExpectButton(failures, "use_gadget", JoyButton.RightShoulder);
        ExpectButton(failures, "leave_vehicle", JoyButton.Y);
        ExpectMouse(failures, "aim_weapon", MouseButton.Right);
        ExpectMouse(failures, "fire_weapon", MouseButton.Left);

        // Custom saved keyboard bindings may legitimately change the key; only the suffix is stable.
        if (!InputBindings.DescribeAction("aim_weapon").EndsWith(" / RMB"))
            failures.Add($"aim_weapon description lost mouse hint: {InputBindings.DescribeAction("aim_weapon")}");

        if (failures.Count == 0)
            GD.Print("PASS: Combat input has right-stick aim, triggers, face buttons, RMB and LMB bindings");
        CheckAimInput(failures);
        return failures.ToArray();
    }

    private static void CheckAimInput(List<string> failures)
    {
        var input = new CombatAimInput();
        float yaw = 0.0f, pitch = 0.0f;
        input.ApplyMouseMotion(new Vector2(100.0f, -50.0f), ref yaw, ref pitch, -0.55f, 0.65f);
        if (input.Mode != AimInputMode.Mouse || yaw >= 0.0f || pitch <= 0.0f || !input.AssistSuspended)
            failures.Add($"mouse aim produced unexpected yaw/pitch/mode ({yaw}, {pitch}, {input.Mode})");
        input.Tick(0.4f);
        if (input.AssistSuspended)
            failures.Add("mouse assist override did not decay after 0.35s");

        yaw = 0.0f; pitch = 0.0f;
        if (!input.ApplyStick(Vector2.Right, 0.1f, ref yaw, ref pitch, -0.55f, 0.65f)
            || input.Mode != AimInputMode.Gamepad || yaw >= 0.0f || !input.AssistSuspended)
            failures.Add($"right stick did not enter gamepad aim ({input.Mode}, yaw {yaw})");

        yaw = 0.0f; pitch = 0.0f;
        input.ClearOverride();
        input.ApplyTouchDrag(new Vector2(12.0f, 8.0f), ref yaw, ref pitch, -0.55f, 0.65f);
        if (input.Mode != AimInputMode.Touch || yaw >= 0.0f || pitch >= 0.0f || input.AssistSuspended)
            failures.Add($"small touch drag should aim without suppressing assist ({input.Mode}, yaw {yaw}, pitch {pitch})");
        input.ApplyTouchDrag(new Vector2(40.0f, 0.0f), ref yaw, ref pitch, -0.55f, 0.65f);
        if (!input.AssistSuspended)
            failures.Add("large touch drag did not suspend assist");

        pitch = 5.0f;
        input.ApplyStick(Vector2.Up, 1.0f, ref yaw, ref pitch, -0.55f, 0.65f);
        if (pitch > 0.65f + 0.0001f)
            failures.Add($"stick pitch was not clamped: {pitch}");

        if (failures.Count == 0)
            GD.Print("PASS: CombatAimInput routes mouse/gamepad/touch yaw-pitch with timed assist override");
    }

    private static void ExpectAxis(List<string> failures, string action, JoyAxis axis, float value)
    {
        if (!InputMap.HasAction(action))
        {
            failures.Add($"missing action {action}");
            return;
        }
        foreach (InputEvent evt in InputMap.ActionGetEvents(action))
        {
            if (evt is InputEventJoypadMotion motion && motion.Axis == axis && Mathf.IsEqualApprox(motion.AxisValue, value))
                return;
        }
        failures.Add($"{action} missing joypad axis {axis} {value}");
    }

    private static void ExpectButton(List<string> failures, string action, JoyButton button)
    {
        if (!InputMap.HasAction(action))
        {
            failures.Add($"missing action {action}");
            return;
        }
        foreach (InputEvent evt in InputMap.ActionGetEvents(action))
        {
            if (evt is InputEventJoypadButton pad && pad.ButtonIndex == button)
                return;
        }
        failures.Add($"{action} missing joypad button {button}");
    }

    private static void ExpectMouse(List<string> failures, string action, MouseButton button)
    {
        if (!InputMap.HasAction(action))
        {
            failures.Add($"missing action {action}");
            return;
        }
        foreach (InputEvent evt in InputMap.ActionGetEvents(action))
        {
            if (evt is InputEventMouseButton mouse && mouse.ButtonIndex == button)
                return;
        }
        failures.Add($"{action} missing mouse button {button}");
    }
}
