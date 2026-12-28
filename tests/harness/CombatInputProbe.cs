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
        CheckTouchControls(failures);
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

    private static void CheckTouchControls(List<string> failures)
    {
        var touch = new CombatTouchControls();
        Vector2 size = new Vector2(1280.0f, 720.0f);
        touch.EnsureLayout(size);

        Vector2 firePoint = touch.FireRect.Position + (touch.FireRect.Size * 0.5f);
        Vector2 exitPoint = touch.ExitRect.Position + (touch.ExitRect.Size * 0.5f);
        Vector2 reloadPoint = touch.ReloadRect.Position + (touch.ReloadRect.Size * 0.5f);
        Vector2 gadgetPoint = touch.GadgetRect.Position + (touch.GadgetRect.Size * 0.5f);
        Vector2 aimPoint = new Vector2(size.X * 0.75f, size.Y * 0.35f);

        // Landscape layouts stay clear of the fixed left radar and right speedometer,
        // and the action buttons never overlap each other or leave the viewport.
        foreach (Vector2 viewport in new[] { new Vector2(640f, 480f), new Vector2(720f, 480f), new Vector2(800f, 600f), new Vector2(1024f, 720f), new Vector2(1024f, 768f), new Vector2(1280f, 720f), new Vector2(1920f, 1080f) })
        {
            touch.EnsureLayout(viewport);
            Rect2 fire = touch.FireRect;
            Rect2 cab = touch.ExitRect;
            Rect2 reload = touch.ReloadRect;
            Rect2 gadget = touch.GadgetRect;
            float scale = Mathf.Clamp(Mathf.Min(viewport.X, viewport.Y) / 720f, 0.75f, 1.35f);
            bool inside = new Rect2(Vector2.Zero, viewport).Encloses(fire) && new Rect2(Vector2.Zero, viewport).Encloses(cab)
                && new Rect2(Vector2.Zero, viewport).Encloses(reload) && new Rect2(Vector2.Zero, viewport).Encloses(gadget);
            bool disjoint = !fire.Intersects(cab) && !fire.Intersects(reload) && !fire.Intersects(gadget)
                && !cab.Intersects(reload) && !cab.Intersects(gadget) && !reload.Intersects(gadget);
            bool besideRadar = cab.Position.X >= 268f && cab.End.Y <= viewport.Y - (100f * scale) + 0.01f;
            bool aboveRadar = cab.Position.X >= (28f * scale) - 0.01f
                && cab.End.Y <= viewport.Y - 264f + 0.01f;
            bool clearHud = fire.End.X <= viewport.X - (228f * scale) + 0.01f
                && (besideRadar || aboveRadar);
            if (!inside || !disjoint || !clearHud)
                failures.Add($"touch layout at {viewport.X}x{viewport.Y} overlaps HUD/invalid (inside={inside}, disjoint={disjoint}, clearHud={clearHud})");
        }
        touch.EnsureLayout(size);

        if (touch.HitTest(firePoint, size) != CombatTouchControls.ControlKind.Fire)
            failures.Add("fire touch did not hit FIRE button");
        if (touch.HitTest(aimPoint, size) != CombatTouchControls.ControlKind.AimZone)
            failures.Add("right-side touch did not hit aim zone");
        if (touch.HitTest(new Vector2(size.X * 0.20f, size.Y * 0.20f), size) != CombatTouchControls.ControlKind.None)
            failures.Add("left/top touch should not hit combat controls or aim zone");
        if (!touch.IsAimZone(aimPoint, size) || touch.IsAimZone(new Vector2(size.X * 0.20f, size.Y * 0.5f), size))
            failures.Add("aim zone boundary mismatch (expected right 55%)");

        // Multi-touch: FIRE hold + aim drag pointer.
        touch.Reset();
        touch.NoteTouchObserved();
        CombatTouchControls.ControlKind fireKind = touch.Press(1, firePoint, size);
        CombatTouchControls.ControlKind aimKind = touch.Press(2, aimPoint, size);
        if (fireKind != CombatTouchControls.ControlKind.Fire || aimKind != CombatTouchControls.ControlKind.AimZone)
            failures.Add($"multi-touch press classification wrong: fire={fireKind} aim={aimKind}");
        if (!touch.FireHeld || !touch.AimPointerActive)
            failures.Add("multi-touch did not keep FIRE held while aim pointer active");
        if (touch.AimPointerIndex != 2 || touch.FirePointerIndex != 1)
            failures.Add("multi-touch pointer indices were not tracked independently");

        // Releasing aim must not release fire.
        CombatTouchControls.ControlKind released = touch.Release(2);
        if (released != CombatTouchControls.ControlKind.AimZone)
            failures.Add($"releasing aim pointer returned {released}");
        if (!touch.FireHeld || touch.AimPointerActive)
            failures.Add("releasing aim pointer incorrectly affected FIRE hold");

        released = touch.Release(1);
        if (released != CombatTouchControls.ControlKind.Fire || touch.FireHeld)
            failures.Add("releasing FIRE pointer did not clear FIRE hold");

        // Tap controls classify and clean up.
        touch.Reset();
        touch.NoteTouchObserved();
        if (touch.Press(10, reloadPoint, size) != CombatTouchControls.ControlKind.Reload)
            failures.Add("reload touch did not hit RELOAD button");
        if (touch.Press(11, gadgetPoint, size) != CombatTouchControls.ControlKind.Gadget)
            failures.Add("gadget touch did not hit GADGET button");
        if (touch.Press(12, exitPoint, size) != CombatTouchControls.ControlKind.ExitCab)
            failures.Add("exit touch did not hit CAB button");
        if (!touch.ExitHeld)
            failures.Add("CAB button was not held");
        touch.ClearPointers();
        if (touch.FireHeld || touch.ExitHeld || touch.AimPointerActive || touch.IsPressed(CombatTouchControls.ControlKind.Reload) || touch.IsPressed(CombatTouchControls.ControlKind.Gadget))
            failures.Add("ClearPointers did not clear touch control state");
        if (!touch.Visible)
            failures.Add("ClearPointers should not hide already-discovered touch controls");

        if (failures.Count == 0)
            GD.Print("PASS: Touch controls hit-test buttons before aim zone and support multi-touch fire+aim with cleanup");
    }
}

