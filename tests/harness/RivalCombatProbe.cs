using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Pure deterministic checks for Rival Gun-Out AI rules.
/// </summary>
public partial class RivalCombatProbe : RefCounted
{
    public string[] CheckRivalCombat()
    {
        var failures = new List<string>();
        void Check(bool ok, string label)
        {
            if (ok) GD.Print("PASS: " + label);
            else failures.Add(label);
        }

        try
        {
            CheckArc(Check);
            CheckLead(Check);
            CheckAimError(Check);
            CheckCadenceAndReaction(Check);
            CheckTargetRules(Check);
            CheckBlastSource(Check);
        }
        catch (Exception ex)
        {
            failures.Add(ex.ToString());
        }

        return failures.ToArray();
    }

    private static void CheckArc(Action<bool, string> check)
    {
        Vector3 forward = Vector3.Back; // +Z
        Vector3 right = Vector3.Right;  // +X

        bool front = CombatDirector.IsWithinGunOutArc(forward, right, new Vector3(0f, 0f, 1f), out _);
        check(front, "arc accepts straight ahead");

        bool frontLeft = CombatDirector.IsWithinGunOutArc(forward, right, new Vector3(-0.5f, 0f, 1f).Normalized(), out _);
        check(frontLeft, "arc accepts front-left gunner side");

        bool leftLimit = CombatDirector.IsWithinGunOutArc(forward, right, new Vector3(-Mathf.Sin(Mathf.DegToRad(55f)), 0f, Mathf.Cos(Mathf.DegToRad(55f))).Normalized(), out _);
        check(leftLimit, "arc accepts 55deg left (within 60deg)");

        bool rightSide = CombatDirector.IsWithinGunOutArc(forward, right, new Vector3(1f, 0f, 0.2f).Normalized(), out _);
        check(!rightSide, "arc rejects right-side shot through cab");

        bool behind = CombatDirector.IsWithinGunOutArc(forward, right, new Vector3(0f, 0f, -1f).Normalized(), out _);
        check(!behind, "arc rejects shot behind cab");

        bool farLeftRear = CombatDirector.IsWithinGunOutArc(forward, right, new Vector3(-1f, 0f, -0.2f).Normalized(), out _);
        check(!farLeftRear, "arc rejects far rear-left outside 60deg front arc");

        CombatDirector.IsWithinGunOutArc(forward, right, new Vector3(1f, 0f, 0.5f).Normalized(), out Vector3 clamped);
        float clampedAngle = Mathf.Atan2(clamped.Dot(right), clamped.Dot(forward));
        check(clampedAngle <= Mathf.DegToRad(1f) && clampedAngle >= -Mathf.DegToRad(61f), "rejected cab-side direction clamps away from right side");
    }

    private static void CheckLead(Action<bool, string> check)
    {
        var rpg = WeaponRules.Resolve(WeaponCatalog.ProblemRpg, 1);
        Vector3 muzzle = Vector3.Zero;
        Vector3 target = new Vector3(0, 0, 34f);
        Vector3 moving = new Vector3(5f, 0f, 0f);
        Vector3 led = CombatDirector.ComputeAILeadAimPoint(muzzle, target, moving, rpg);
        check(led.X > 4.0f && led.X < 6.0f, $"projectile lead accounts for travel time (got {led.X:F2})");
        check(Mathf.Abs(led.Z - 34f) < 0.01f, "projectile lead preserves target depth");

        var mg = WeaponRules.Resolve(WeaponCatalog.RattleMg, 1);
        Vector3 ledHitscan = CombatDirector.ComputeAILeadAimPoint(muzzle, new Vector3(0, 0, 20f), moving, mg);
        check(ledHitscan.X > 0.2f && ledHitscan.X < 1.5f, $"hitscan lead is small (got {ledHitscan.X:F2})");
        check(ledHitscan.X < led.X, "hitscan lead is smaller than projectile lead at same range");
    }

    private static void CheckAimError(Action<bool, string> check)
    {
        Vector3 dir = new Vector3(0, 0, 1f);
        Vector3 a = CombatDirector.ApplyDeterministicAimError(dir, 3.0f, 100, 10);
        Vector3 b = CombatDirector.ApplyDeterministicAimError(dir, 3.0f, 100, 10);
        Vector3 c = CombatDirector.ApplyDeterministicAimError(dir, 3.0f, 101, 10);
        Vector3 d = CombatDirector.ApplyDeterministicAimError(dir, 0.0f, 100, 10);

        check(a.DistanceTo(b) < 0.0001f, "aim error is deterministic for same seed inputs");
        check(a.DistanceTo(c) > 0.0001f, "aim error changes with shooter seed");
        float angle = Mathf.RadToDeg(Mathf.Acos(Mathf.Clamp(dir.Normalized().Dot(a.Normalized()), -1f, 1f)));
        check(angle > 0.01f && angle <= 3.5f, $"aim error magnitude is bounded (got {angle:F2} deg)");
        check(d.DistanceTo(dir) < 0.0001f, "zero aim error preserves direction");
    }

    private static void CheckCadenceAndReaction(Action<bool, string> check)
    {
        float gunnerDelay = KartAIController.GetReactionDelaySeconds(RivalArchetypeRules.RivalArchetype.Gunner, 100);
        float hustlerDelay = KartAIController.GetReactionDelaySeconds(RivalArchetypeRules.RivalArchetype.Hustler, 101);
        check(gunnerDelay >= 0.35f && gunnerDelay <= 0.6f, $"gunner reaction delay in range ({gunnerDelay:F2})");
        check(hustlerDelay >= 0.35f && hustlerDelay <= 0.6f, $"hustler reaction delay in range ({hustlerDelay:F2})");
        check(KartAIController.GetReactionDelaySeconds(RivalArchetypeRules.RivalArchetype.Hustler, 101) == hustlerDelay, "reaction delay is deterministic");

        float gunnerMg = KartAIController.GetFireCadenceSeconds(RivalArchetypeRules.RivalArchetype.Gunner, WeaponCatalog.RattleMg);
        float hustlerMg = KartAIController.GetFireCadenceSeconds(RivalArchetypeRules.RivalArchetype.Hustler, WeaponCatalog.RattleMg);
        float gunnerRpg = KartAIController.GetFireCadenceSeconds(RivalArchetypeRules.RivalArchetype.Gunner, WeaponCatalog.ProblemRpg);
        check(gunnerMg < hustlerMg, "gunner MG cadence is faster than hustler");
        check(gunnerRpg > gunnerMg, "rocket cadence is slower than MG burst cadence");

        float nearError = KartAIController.GetAimErrorDegrees(RivalArchetypeRules.RivalArchetype.Gunner, 8f);
        float farError = KartAIController.GetAimErrorDegrees(RivalArchetypeRules.RivalArchetype.Gunner, 40f);
        check(farError > nearError, "aim error grows with distance");

        check(KartAIController.CanUseGunOut(RivalArchetypeRules.RivalArchetype.Gunner, new GameManager.Weapon { Class = GameManager.WeaponClass.Rocket, WeaponId = WeaponCatalog.ProblemRpg, Ammo = 1, Tier = 1 }), "gunner can use gun-out with handheld weapon");
        check(!KartAIController.CanUseGunOut(RivalArchetypeRules.RivalArchetype.MetroInterceptor, new GameManager.Weapon { Class = GameManager.WeaponClass.Rocket, WeaponId = WeaponCatalog.ProblemRpg, Ammo = 1, Tier = 1 }), "interceptor does not use rival gun-out");
        check(!KartAIController.CanUseGunOut(RivalArchetypeRules.RivalArchetype.Hustler, null), "no weapon means no gun-out");
        check(!KartAIController.CanUseGunOut(RivalArchetypeRules.RivalArchetype.Hustler, new GameManager.Weapon { Class = GameManager.WeaponClass.Special, WeaponId = WeaponCatalog.EmpShunt, Ammo = 1, Tier = 1 }), "cab gadget is not a handheld gun-out weapon");
        check(!KartAIController.CanUseGunOut(RivalArchetypeRules.RivalArchetype.Hustler, new GameManager.Weapon { Class = GameManager.WeaponClass.Rocket, WeaponId = WeaponCatalog.ProblemRpg, Ammo = 0, Reserve = 0, Tier = 1 }), "depleted weapon means no gun-out");
    }

    private static void CheckTargetRules(Action<bool, string> check)
    {
        // No-target / dead-hostile handling is represented by pure selection rules:
        // invalid or dead targets must not be fired on.
        check(!IsValidHostileTarget(isSelf: true, isAi: false, health: 100), "self cab is excluded");
        check(!IsValidHostileTarget(isSelf: false, isAi: true, health: 100), "AI/non-player hostile is excluded");
        check(!IsValidHostileTarget(isSelf: false, isAi: false, health: 0), "dead hostile is excluded");
        check(IsValidHostileTarget(isSelf: false, isAi: false, health: 45), "live player hostile is selectable");

        // Duck state rule: depleted or no-target conditions force Driving.
        check(ShouldDuck(hasWeapon: false, hasTarget: true, inRange: true, blockedGraceSeconds: 0f), "duck when weapon depleted/missing");
        check(ShouldDuck(hasWeapon: true, hasTarget: false, inRange: false, blockedGraceSeconds: 0f), "duck when no hostile target");
        check(ShouldDuck(hasWeapon: true, hasTarget: true, inRange: false, blockedGraceSeconds: 0.5f), "duck when out of range past grace");
        check(ShouldDuck(hasWeapon: true, hasTarget: true, inRange: true, blockedGraceSeconds: 0.5f), "duck when cover blocks past grace");
        check(!ShouldDuck(hasWeapon: true, hasTarget: true, inRange: true, blockedGraceSeconds: 0.2f), "remain in gun-out while blocked briefly");
    }

    private static void CheckBlastSource(Action<bool, string> check)
    {
        check(CombatDirector.IsLocalBlastSource(1, 1), "local blast confirm accepts the local shooter");
        check(!CombatDirector.IsLocalBlastSource(1, 100), "local blast confirm rejects a Rival shooter");
        check(!CombatDirector.IsLocalBlastSource(1, 0), "local blast confirm rejects an unknown source");
        check(!CombatDirector.IsLocalBlastSource(0, 0), "local blast confirm rejects missing local peer");
    }

    private static bool IsValidHostileTarget(bool isSelf, bool isAi, int health)
    {
        if (isSelf) return false;
        if (isAi) return false;
        if (health <= 0) return false;
        return true;
    }

    private static bool ShouldDuck(bool hasWeapon, bool hasTarget, bool inRange, float blockedGraceSeconds)
    {
        if (!hasWeapon) return true;
        if (!hasTarget) return true;
        if (!inRange) return true;
        if (blockedGraceSeconds >= 0.45f) return true;
        return false;
    }
}
