using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Pure-C# weapon rules/catalog checks. No scene, no save/profile side effects.
/// </summary>
public partial class WeaponRulesProbe : RefCounted
{
    public string[] CheckWeaponRules()
    {
        var failures = new List<string>();
        void Check(bool ok, string label)
        {
            if (ok) GD.Print("PASS: " + label);
            else failures.Add(label);
        }

        try
        {
            CheckCatalog(Check);
            CheckResolve(Check);
            CheckRuntime(Check);
            CheckFalloff(Check);
        }
        catch (Exception ex)
        {
            failures.Add(ex.ToString());
        }

        return failures.ToArray();
    }

    private static void CheckCatalog(Action<bool, string> check)
    {
        check(WeaponRules.CanonicalId("rocket") == "problem_rpg", "alias rocket -> problem_rpg");
        check(WeaponRules.CanonicalId("assault") == "rattle_mg", "alias assault -> rattle_mg");
        check(WeaponRules.CanonicalId("Rocket") == "problem_rpg", "alias Rocket canonicalized case-insensitively");
        check(WeaponRules.CanonicalId("side_flak") == "side_flak", "canonical side_flak preserved");
        check(WeaponRules.IsKnown("rocket") && WeaponRules.IsKnown("assault"), "legacy aliases are known");
        check(WeaponRules.IsKnown("emp_shunt"), "emp_shunt is known");
        check(!WeaponRules.IsKnown("laser_beam"), "unknown id is rejected");

        // Legacy catalog compatibility.
        var flak = WeaponCatalog.Find("side_flak");
        check(flak != null && flak.Value.Id == "side_flak", "Find side_flak preserves id");
        check(WeaponCatalog.GetAmmo("side_flak", 2) == 9, "GetAmmo side_flak Mk.II == 9");
        check(WeaponCatalog.GetAmmo("side_flak", 1) == 6, "GetAmmo side_flak Mk.I == 6");
        check(WeaponCatalog.GetDamage("side_flak", 1) == 35 && WeaponCatalog.GetDamage("side_flak", 2) == 45, "GetDamage side_flak preserved");
        check(WeaponCatalog.GetShortLabel("side_flak") == "CURBSIDE SPECIAL", "side_flak label renamed to CURBSIDE SPECIAL");
        check(WeaponCatalog.GetShortLabel("emp_shunt") == "EMP SHUNT", "emp_shunt label preserved");
        check(WeaponCatalog.Find("rocket") != null && WeaponCatalog.Find("rocket")!.Value.Id == "problem_rpg", "Find resolves rocket alias");
        check(WeaponCatalog.Find("assault") != null && WeaponCatalog.Find("assault")!.Value.Id == "rattle_mg", "Find resolves assault alias");
        check(WeaponCatalog.CanCraftOrUpgrade("side_flak", 0, 140, 0, 60), "CanCraftOrUpgrade craft preserved");
        check(WeaponCatalog.CanCraftOrUpgrade("side_flak", 1, 200, 0, 120), "CanCraftOrUpgrade upgrade preserved");
        check(!WeaponCatalog.CanCraftOrUpgrade("side_flak", 2, 999, 999, 999), "CanCraftOrUpgrade rejects max tier");
        check(!WeaponCatalog.CanCraftOrUpgrade("rattle_mg", 0, 999, 999, 999), "non-craftable weapon is not craftable");
        string statsJson = WeaponCatalog.WeaponStatsJson("side_flak", 2);
        check(statsJson.Contains("\"ammo\":9") && statsJson.Contains("\"id\":\"side_flak\""), "WeaponStatsJson preserved");

        // Canonical table contains the 8 design weapons.
        string[] required = { "rattle_mg", "problem_rpg", "side_flak", "pinball_gl", "magnet_harpoon", "emp_horn", "oil_slick", "emp_shunt" };
        for (int i = 0; i < required.Length; i++)
            check(WeaponRules.IsKnown(required[i]), $"canonical weapon present: {required[i]}");
    }

    private static void CheckResolve(Action<bool, string> check)
    {
        var rattle1 = WeaponRules.Resolve("assault", 1);
        var rattle2 = WeaponRules.Resolve("rattle_mg", 2);
        check(rattle1 != null && rattle1.Id == "rattle_mg" && rattle1.DisplayName == "RATTLE CAN", "Resolve assault alias to RATTLE CAN");
        check(rattle1!.Automatic && rattle1.FireIntervalSeconds == 0.1f && rattle1.MagazineSize == 36 && rattle1.ReserveAmmo == 72, "Rattle Can Mk.I stats");
        check(rattle1.ReloadSeconds == 1.65f && rattle1.SpreadDegrees == 0.55f && rattle1.MaxSpreadDegrees == 2.4f, "Rattle Can spread/reload");
        check(rattle1.BloomPerShotDegrees == 0.12f && rattle1.SpreadRecoveryDegreesPerSecond == 7.0f, "Rattle Can bloom/recovery");
        check(rattle1.FalloffStartMeters == 28.0f && rattle1.FalloffEndMeters == 55.0f && Math.Abs(rattle1.MinimumFalloff - 0.60f) < 0.001f, "Rattle Can falloff");
        check(rattle2 != null && rattle2.MagazineSize == 48 && Math.Abs(rattle2.ReloadSeconds - 1.5f) < 0.001f, "Rattle Can Mk.II magazine/reload modifier");

        var rpg1 = WeaponRules.Resolve("rocket", 1);
        var rpg2 = WeaponRules.Resolve("problem_rpg", 2);
        check(rpg1 != null && rpg1.Id == "problem_rpg" && rpg1.DirectDamage == 95, "Problem Solver alias/stats");
        check(rpg1!.MagazineSize == 1 && rpg1.ReserveAmmo == 2 && Math.Abs(rpg1.ReloadSeconds - 1.75f) < 0.001f, "Problem Solver Mk.I ammo/reload");
        check(rpg1.BlastCenterDamage == 55 && rpg1.BlastEdgeDamage == 20 && Math.Abs(rpg1.BlastRadiusMeters - 5.5f) < 0.001f, "Problem Solver blast");
        check(Math.Abs(rpg1.ProjectileSpeed - 34.0f) < 0.001f && Math.Abs(rpg1.ArmingSeconds - 0.12f) < 0.001f && Math.Abs(rpg1.SelfDamageScale - 0.35f) < 0.001f, "Problem Solver projectile/self scale");
        check(rpg2 != null && rpg2.ReserveAmmo == 3, "Problem Solver Mk.II +1 reserve");

        var flak1 = WeaponRules.Resolve("side_flak", 1);
        var flak2 = WeaponRules.Resolve("side_flak", 2);
        check(flak1 != null && flak1.DisplayName == "CURBSIDE SPECIAL" && flak1.PelletCount == 8 && flak1.PelletDamage == 9, "Curbside Special pellets");
        check(flak1!.MagazineSize == 6 && flak1.ReserveAmmo == 12 && Math.Abs(flak1.FireIntervalSeconds - 0.75f) < 0.001f, "Curbside Special Mk.I cadence/ammo");
        check(Math.Abs(flak1.ReloadSeconds - 0.38f) < 0.001f && flak1.FalloffStartMeters == 8.0f && flak1.FalloffEndMeters == 22.0f && Math.Abs(flak1.MinimumFalloff - 0.25f) < 0.001f, "Curbside Special reload/falloff");
        check(flak2 != null && flak2.MagazineSize == 9 && flak2.ReserveAmmo == 12, "Curbside Special Mk.II magazine");

        var pin1 = WeaponRules.Resolve("pinball_gl", 1);
        var pin2 = WeaponRules.Resolve("pinball_gl", 2);
        check(pin1 != null && pin1.FireMode == WeaponFireMode.Lobbed && Math.Abs(pin1.FireIntervalSeconds - 0.95f) < 0.001f, "Pinball lob/cadence");
        check(pin1!.MagazineSize == 4 && pin1.ReserveAmmo == 4 && Math.Abs(pin1.ReloadSeconds - 2.0f) < 0.001f, "Pinball ammo/reload");
        check(Math.Abs(pin1.BlastRadiusMeters - 4.5f) < 0.001f && pin1.BlastCenterDamage == 65 && pin1.BlastEdgeDamage == 20, "Pinball blast");
        check(pin2 != null && Math.Abs(pin2.BlastRadiusMeters - 5.0f) < 0.001f && pin2.ReserveAmmo == 5, "Pinball Mk.II modifier");

        var hook1 = WeaponRules.Resolve("magnet_harpoon", 1);
        var hook2 = WeaponRules.Resolve("magnet_harpoon", 2);
        check(hook1 != null && hook1.MagazineSize == 3 && hook1.DirectDamage == 25 && Math.Abs(hook1.FireIntervalSeconds - 0.85f) < 0.001f, "Bounty Hook Mk.I stats");
        check(hook1!.RangeMeters == 32.0f && Math.Abs(hook1.ProjectileSpeed - 60.0f) < 0.001f && Math.Abs(hook1.ReloadSeconds - 1.6f) < 0.001f, "Bounty Hook travel/reload");
        check(hook2 != null && hook2.MagazineSize == 4 && hook2.DirectDamage == 35, "Bounty Hook Mk.II stats");

        var horn1 = WeaponRules.Resolve("emp_horn", 1);
        var horn2 = WeaponRules.Resolve("emp_horn", 2);
        check(horn1 != null && horn1.WieldStyle == WeaponWieldStyle.CabGadget && horn1.MagazineSize == 3 && horn1.DirectDamage == 30, "EMP Horn Mk.I");
        check(horn1!.RangeMeters == 11.0f && Math.Abs(horn1.FireIntervalSeconds - 2.4f) < 0.001f, "EMP Horn range/cooldown");
        check(horn2 != null && horn2.MagazineSize == 4 && horn2.DirectDamage == 35 && horn2.RangeMeters == 14.0f, "EMP Horn Mk.II");

        var slick1 = WeaponRules.Resolve("oil_slick", 1);
        var slick2 = WeaponRules.Resolve("oil_slick", 2);
        check(slick1 != null && slick1.WieldStyle == WeaponWieldStyle.CabGadget && slick1.MagazineSize == 4 && slick1.DirectDamage == 20, "Oil Slick Mk.I");
        check(slick1!.RangeMeters == 3.2f && Math.Abs(slick1.FireIntervalSeconds - 0.75f) < 0.001f, "Oil Slick range/cooldown");
        check(slick2 != null && slick2.MagazineSize == 6 && slick2.DirectDamage == 25 && slick2.RangeMeters == 4.4f, "Oil Slick Mk.II");

        var shunt = WeaponRules.Resolve("emp_shunt", 1);
        check(shunt != null && shunt.WieldStyle == WeaponWieldStyle.CabGadget && shunt.MagazineSize == 1 && shunt.DirectDamage == 25 && shunt.RangeMeters == 8.5f, "EMP Shunt stats");
    }

    private static void CheckRuntime(Action<bool, string> check)
    {
        // Trigger edge / semi-auto.
        var semi = new WeaponRuntime();
        semi.Equip(WeaponRules.Resolve("problem_rpg", 1)!);
        check(semi.Magazine == 1 && semi.Reserve == 2, "equip fills magazine/reserve");
        check(semi.TryConsumeShot(triggerPressed: true, triggerHeld: true), "semi-auto fires on trigger edge");
        check(!semi.TryConsumeShot(triggerPressed: true, triggerHeld: true), "semi-auto does not refire while held");
        semi.Tick(1.75f);
        check(semi.Magazine == 1 && !semi.IsReloading, "Problem Solver reload completes after 1.75s");
        check(!semi.TryConsumeShot(triggerPressed: false, triggerHeld: true), "semi-auto still requires new edge after reload");
        check(semi.TryConsumeShot(triggerPressed: true, triggerHeld: true), "semi-auto fires on next edge");

        // Automatic fire cadence.
        var mg = new WeaponRuntime();
        mg.Equip(WeaponRules.Resolve("rattle_mg", 1)!);
        int fired = 0;
        // Simulate 1 second at 60fps holding trigger.
        for (int i = 0; i < 60; i++)
        {
            mg.Tick(1.0f / 60.0f);
            if (mg.TryConsumeShot(triggerPressed: i == 0, triggerHeld: true))
                fired++;
        }
        check(fired == 10, $"Rattle Can fires 10 rounds/sec while held (got {fired})");
        check(mg.Magazine == 26, $"Rattle Can consumes magazine (got {mg.Magazine})");

        // Reload completion and automatic reload on empty.
        var reload = new WeaponRuntime();
        reload.Equip(WeaponRules.Resolve("rattle_mg", 1)!);
        // Empty magazine.
        for (int i = 0; i < 36; i++)
        {
            reload.Tick(0.1f);
            reload.TryConsumeShot(triggerPressed: i == 0, triggerHeld: true);
        }
        check(reload.Magazine == 0, "Rattle Can can empty magazine");
        check(reload.IsReloading, "empty magazine starts auto reload");
        reload.Tick(1.64f);
        check(reload.IsReloading && reload.Magazine == 0, "reload not complete before timer");
        reload.Tick(0.02f);
        check(!reload.IsReloading && reload.Magazine == 36 && reload.Reserve == 36, "Rattle Can reload completes to full magazine");

        // Manual reload.
        var manual = new WeaponRuntime();
        manual.Equip(WeaponRules.Resolve("rattle_mg", 1)!);
        manual.Tick(0.1f);
        manual.TryConsumeShot(triggerPressed: true, triggerHeld: true);
        check(manual.Magazine == 35, "manual reload setup consumed one round");
        check(manual.TryStartReload(manual: true), "manual reload starts");
        manual.Tick(1.65f);
        check(manual.Magazine == 36 && manual.Reserve == 71, "manual reload refills magazine from reserve");

        // Shell-by-shell reload interruption (Curbside Special).
        var flak = new WeaponRuntime();
        flak.Equip(WeaponRules.Resolve("side_flak", 2)!); // 9/12
        check(flak.TryConsumeShot(true, true), "Curbside Special fires");
        check(flak.Magazine == 8, "Curbside Special consumed one shell");
        // Fire remaining until empty.
        for (int i = 0; i < 8; i++)
        {
            flak.Tick(0.75f);
            flak.TryConsumeShot(triggerPressed: true, triggerHeld: false);
        }
        check(flak.Magazine == 0 && flak.Reserve == 12, "Curbside Special emptied to reload state");
        check(flak.IsReloading, "Curbside Special auto reload started");
        flak.Tick(0.38f);
        check(flak.Magazine == 1 && flak.Reserve == 11 && flak.IsReloading, "shell-by-shell reload loads one shell and continues");
        // The pump cooldown from the previous shot still owns the next 0.37s;
        // once it clears, a loaded shell can interrupt the continuing reload.
        flak.Tick(0.38f);
        check(flak.Magazine == 2 && flak.Reserve == 10 && flak.IsReloading, "shell-by-shell reload loads a second shell");
        check(flak.TryConsumeShot(triggerPressed: true, triggerHeld: false), "can fire during shell-by-shell reload");
        check(flak.Magazine == 1 && !flak.IsReloading, "firing interrupts shell-by-shell reload");

        // Interrupt reload explicit.
        var interrupt = new WeaponRuntime();
        interrupt.Equip(WeaponRules.Resolve("problem_rpg", 1)!);
        interrupt.TryConsumeShot(true, true);
        check(interrupt.IsReloading, "Problem Solver reload started after shot");
        interrupt.InterruptReload();
        check(!interrupt.IsReloading && interrupt.Magazine == 0, "InterruptReload clears reload state");
        interrupt.Tick(0.1f);
        check(interrupt.IsReloading, "empty weapon resumes reload after interruption");

        // Empty depletion.
        var empty = new WeaponRuntime();
        empty.Equip(WeaponRules.Resolve("emp_shunt", 1)!);
        check(empty.TryConsumeShot(true, true), "EMP Shunt fires once");
        check(empty.Magazine == 0 && empty.Reserve == 0 && empty.IsEmpty, "EMP Shunt depletes");
        check(!empty.TryConsumeShot(true, false), "depleted weapon cannot fire");
        check(!empty.TryConsumeShot(false, false), "depleted weapon stays empty");

        // Spread recovery.
        var spread = new WeaponRuntime();
        spread.Equip(WeaponRules.Resolve("rattle_mg", 1)!);
        for (int i = 0; i < 20; i++)
        {
            spread.Tick(0.1f);
            spread.TryConsumeShot(triggerPressed: i == 0, triggerHeld: true);
        }
        float bloomed = spread.CurrentSpreadDegrees(0.55f);
        check(bloomed > 1.0f, $"bloom accumulates while firing (got {bloomed:F2})");
        float before = spread.BloomDegrees;
        spread.TryConsumeShot(triggerPressed: false, triggerHeld: false);
        spread.Tick(0.5f);
        check(spread.BloomDegrees < before, "spread recovers over time");
        spread.Tick(10.0f);
        check(Math.Abs(spread.CurrentSpreadDegrees(0.55f) - 0.55f) < 0.001f, "spread recovers to base");
    }

    private static void CheckFalloff(Action<bool, string> check)
    {
        // Rattle Can: 28-55m to 60%.
        check(Math.Abs(WeaponRules.DamageFalloffMultiplier(10f, 28f, 55f, 0.60f) - 1.0f) < 0.001f, "falloff before start is 1.0");
        check(Math.Abs(WeaponRules.DamageFalloffMultiplier(28f, 28f, 55f, 0.60f) - 1.0f) < 0.001f, "falloff at start is 1.0");
        float mid = WeaponRules.DamageFalloffMultiplier(41.5f, 28f, 55f, 0.60f);
        check(Math.Abs(mid - 0.8f) < 0.01f, $"falloff midpoint is linear (got {mid:F3})");
        check(Math.Abs(WeaponRules.DamageFalloffMultiplier(55f, 28f, 55f, 0.60f) - 0.60f) < 0.001f, "falloff at end is min");
        check(Math.Abs(WeaponRules.DamageFalloffMultiplier(80f, 28f, 55f, 0.60f) - 0.60f) < 0.001f, "falloff past end clamps to min");

        // Curbside Special: 8-22m to 25%.
        check(Math.Abs(WeaponRules.DamageFalloffMultiplier(8f, 8f, 22f, 0.25f) - 1.0f) < 0.001f, "Curbside falloff start");
        check(Math.Abs(WeaponRules.DamageFalloffMultiplier(22f, 8f, 22f, 0.25f) - 0.25f) < 0.001f, "Curbside falloff end");

        var rattle = WeaponRules.Resolve("rattle_mg", 1)!;
        check(WeaponRules.ComputeDirectDamage(rattle, 10f) == 6, "Rattle Can full damage before falloff");
        check(WeaponRules.ComputeDirectDamage(rattle, 55f) == 4, "Rattle Can min falloff damage (60% of 6 rounds to 3.6 => 4)");

        var flak = WeaponRules.Resolve("side_flak", 1)!;
        check(WeaponRules.ComputeDirectDamage(flak, 8f) == 9, "Curbside full pellet damage at 8m");
        check(WeaponRules.ComputeDirectDamage(flak, 22f) == 2, "Curbside min pellet damage at 22m (25% of 9 rounds to 2.25 => 2)");

        // Blast falloff.
        var rpg = WeaponRules.Resolve("problem_rpg", 1)!;
        check(WeaponRules.ComputeBlastDamage(rpg, 0f) == 55, "Problem Solver blast center");
        check(WeaponRules.ComputeBlastDamage(rpg, 5.5f) == 0, "Problem Solver blast at edge is out of radius");
        int nearEdge = WeaponRules.ComputeBlastDamage(rpg, 5.4f);
        check(nearEdge >= 20 && nearEdge <= 25, $"Problem Solver blast near edge approaches edge damage (got {nearEdge})");
        check(WeaponRules.BlastFalloffMultiplier(0f, 5.5f, 20f / 55f) > 0.99f, "blast multiplier center");
        check(WeaponRules.BlastFalloffMultiplier(5.5f, 5.5f, 20f / 55f) == 0.0f, "blast multiplier outside/edge returns 0");

        var pin = WeaponRules.Resolve("pinball_gl", 1)!;
        check(WeaponRules.ComputeBlastDamage(pin, 0f) == 65, "Pinball blast center");
        check(WeaponRules.ComputeBlastDamage(pin, 4.5f) == 0, "Pinball blast edge out of radius");
    }
}
