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

        if (failures.Count == 0)
            GD.Print("PASS: Combat HUD hit confirmation sets lethal/non-lethal state and clears deterministically");
        draw.Free();
        return failures.ToArray();
    }
}
