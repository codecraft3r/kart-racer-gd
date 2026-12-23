using Godot;
using System.Collections.Generic;

/// <summary>Static checks for combat HUD hit-confirmation state (no scene/input device).</summary>
public partial class CombatHudProbe : RefCounted
{
    public string[] CheckHitConfirmation()
    {
        var failures = new List<string>();
        var draw = new CombatHudDraw();

        draw.ConfirmHit(false);
        if (draw.HitConfirmTimer <= 0.0f)
            failures.Add("applied hit did not start confirmation timer");
        if (draw.HitConfirmLethal)
            failures.Add("non-lethal hit was marked lethal");

        draw.ConfirmHit(true);
        if (!draw.HitConfirmLethal)
            failures.Add("lethal hit did not set lethal confirmation");
        if (draw.HitConfirmTimer <= 0.0f)
            failures.Add("lethal hit did not refresh confirmation timer");

        // A non-lethal hit should not downgrade an active lethal confirmation.
        draw.ConfirmHit(false);
        if (!draw.HitConfirmLethal)
            failures.Add("non-lethal hit downgraded active lethal confirmation");

        draw.ClearHitConfirmation();
        if (draw.HitConfirmTimer > 0.0f || draw.HitConfirmLethal)
            failures.Add("ClearHitConfirmation did not reset hit-confirm state");

        draw.ResetState();
        if (draw.HitConfirmTimer > 0.0f || draw.HitConfirmLethal)
            failures.Add("ResetState did not reset hit-confirm state");

        var touch = new CombatTouchControls();
        touch.NoteTouchObserved();
        draw.SetTouchControls(touch);
        if (draw.TouchHintTimer <= 0.0f)
            failures.Add("first visible touch controls did not start tutorial hint");
        draw.SetTouchControls(touch);
        if (draw.TouchHintTimer > CombatHudDraw.TouchHintDuration)
            failures.Add("repeated touch updates stretched tutorial hint");
        draw._Process(CombatHudDraw.TouchHintDuration + 0.1);
        if (draw.TouchHintTimer > 0.0f)
            failures.Add("touch tutorial hint did not expire");
        draw.ResetState();
        if (draw.TouchHintTimer > 0.0f)
            failures.Add("ResetState did not clear touch tutorial hint");

        if (failures.Count == 0)
            GD.Print("PASS: Combat HUD hit confirmation and touch tutorial hint set/clear deterministically");
        draw.Free();
        return failures.ToArray();
    }
}
