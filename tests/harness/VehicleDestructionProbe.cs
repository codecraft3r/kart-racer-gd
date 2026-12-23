using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Deterministic checks for staged vehicle destruction plus small hooks that push
/// real HitInfo values through the shared DamageService into a live Kart or Crown
/// Victoria receiver. Pure checks run without a scene tree.
/// </summary>
public partial class VehicleDestructionProbe : RefCounted
{
    private int _nextShotId;

    public string[] CheckVehicleDestruction()
    {
        var failures = new List<string>();
        void Check(bool ok, string label)
        {
            if (ok) GD.Print("PASS: " + label);
            else failures.Add(label);
        }

        try
        {
            CheckThresholds(Check);
            CheckLocalization(Check);
            CheckDamageTypes(Check);
            CheckRejectedHits(Check);
            CheckCaps(Check);
            CheckReset(Check);
            CheckCabAdapter(Check);
            CheckCrownPartMapping(Check);
        }
        catch (Exception ex)
        {
            failures.Add(ex.ToString());
        }

        return failures.ToArray();
    }

    /// <summary>Applies one real HitInfo through CombatDirector's DamageService.</summary>
    public Godot.Collections.Dictionary ApplyWeaponHit(Kart target, int damage, int damageType,
        Vector3 localImpact, int sourcePeerId)
    {
        var result = new Godot.Collections.Dictionary();
        if (target == null || !GodotObject.IsInstanceValid(target))
        {
            result["error"] = "invalid target";
            return result;
        }

        DamageService service = CombatDirector.Instance?.Damage;
        bool ownsService = false;
        if (service == null)
        {
            // Ordinary driving does not build combat services; probes still exercise
            // the real service instead of calling the receiver directly.
            service = new DamageService { Name = "ProbeDamageService" };
            service.Initialize();
            ownsService = true;
        }
        try
        {
            Vector3 world = target.ToGlobal(localImpact);
            Vector3 forward = target.GlobalBasis.Z.Normalized();
            if (forward.LengthSquared() < 0.0001f)
                forward = Vector3.Forward;

            var hit = new HitInfo
            {
                Origin = world - forward * 6.0f,
                ImpactPoint = world,
                Normal = -forward,
                Direction = forward,
                TargetVelocity = target.LinearVelocity,
                Impulse = 0.0f,
                SelfDamageScale = 1.0f,
                Damage = damage,
                Type = (DamageType)Mathf.Clamp(damageType, 0, 5),
                SourceActorId = sourcePeerId,
                SourcePeerId = sourcePeerId,
                WeaponId = "probe_weapon",
                ShotId = ++_nextShotId,
                DamageRootId = target.DamageRootId,
                PartId = -1,
                FromBlast = false
            };

            DamageResult applied = service.ApplyHit(target, in hit, -1, dedupe: false);
            result["applied"] = applied.Applied;
            result["blocked"] = applied.Blocked;
            result["destroyed"] = applied.Destroyed;
            result["applied_damage"] = applied.AppliedDamage;
            result["remaining_health"] = applied.RemainingHealth;
            result["stage"] = (int)target.VehicleDestructionStage;
            result["cumulative"] = target.CumulativeVisualDamage;
            result["missing"] = target.GetMissingPanels();
            result["dents"] = target.GetCabDents();
            result["stun"] = target.StunTimer;
        }
        finally
        {
            if (ownsService)
                service.Free();
        }
        return result;
    }

    /// <summary>Applies a real explosive blast hit whose reported point is the target origin.</summary>
    public Godot.Collections.Dictionary ApplyBlastWeaponHit(Kart target, int damage, Vector3 localBlastOrigin)
    {
        var result = new Godot.Collections.Dictionary();
        if (target == null || !GodotObject.IsInstanceValid(target))
        {
            result["error"] = "invalid target";
            return result;
        }

        DamageService service = CombatDirector.Instance?.Damage;
        bool ownsService = false;
        if (service == null)
        {
            service = new DamageService { Name = "ProbeBlastDamageService" };
            service.Initialize();
            ownsService = true;
        }
        try
        {
            Vector3 worldOrigin = target.ToGlobal(localBlastOrigin);
            Vector3 direction = target.GlobalPosition - worldOrigin;
            if (direction.LengthSquared() < 0.0001f)
                direction = Vector3.Down;
            else
                direction = direction.Normalized();

            var hit = new HitInfo
            {
                Origin = worldOrigin,
                ImpactPoint = target.GlobalPosition,
                Normal = -direction,
                Direction = direction,
                TargetVelocity = target.LinearVelocity,
                Impulse = 0.0f,
                SelfDamageScale = 1.0f,
                Damage = damage,
                Type = DamageType.Explosive,
                SourceActorId = 999,
                SourcePeerId = 999,
                WeaponId = WeaponCatalog.ProblemRpg,
                ShotId = ++_nextShotId,
                DamageRootId = target.DamageRootId,
                PartId = -1,
                FromBlast = true
            };

            DamageResult applied = service.ApplyHit(target, in hit, -1, dedupe: false);
            result["applied"] = applied.Applied;
            result["stage"] = (int)target.VehicleDestructionStage;
            result["zone"] = (int)target.LastVehicleDamageEvent.Zone;
            result["dents"] = target.GetCabDents();
            result["remaining_health"] = applied.RemainingHealth;
        }
        finally
        {
            if (ownsService)
                service.Free();
        }
        return result;
    }

    /// <summary>
    /// Binds a real Crown Victoria GLB receiver to <paramref name="host"/>, applies one
    /// weapon hit, then restores it through ResetDamage.
    /// </summary>
    public Godot.Collections.Dictionary ApplyCrownWeaponHit(Kart host, int damage, int damageType,
        Vector3 localImpact)
    {
        var result = new Godot.Collections.Dictionary();
        Node parent = host != null && GodotObject.IsInstanceValid(host) ? host.GetParent() : null;
        if (parent == null)
        {
            result["error"] = "invalid host";
            return result;
        }

        PackedScene packed = GD.Load<PackedScene>("res://assets/crown-victoria/crown_victoria_game.tscn");
        if (packed == null)
        {
            result["error"] = "crown scene missing";
            return result;
        }

        Node3D crown = packed.Instantiate<Node3D>();
        crown.Name = "ProbeCrownVictoria";
        parent.AddChild(crown);
        var visual = new CrownVictoriaVisual { Name = "ProbeCrownVisual" };
        crown.AddChild(visual);
        visual.Bind(host, crown, 0, true);

        VehicleDamageEvent applied = visual.ApplyWeaponDamage(
            crown.ToGlobal(localImpact), damage, (DamageType)Mathf.Clamp(damageType, 0, 5), 100, 100);
        result["accepted"] = applied.Accepted;
        result["stunned_only"] = applied.StunnedOnly;
        result["stage"] = (int)visual.WeaponDestructionStage;
        result["cumulative"] = visual.WeaponCumulativeDamage;
        result["dents"] = visual.WeaponDentCount;
        result["gone"] = visual.WeaponDetachedPartCount;
        result["new_parts"] = (int)applied.NewParts;

        visual.ResetDamage();
        result["reset_stage"] = (int)visual.WeaponDestructionStage;
        result["reset_cumulative"] = visual.WeaponCumulativeDamage;
        result["reset_dents"] = visual.WeaponDentCount;
        result["reset_gone"] = visual.WeaponDetachedPartCount;
        crown.QueueFree();
        return result;
    }

    private static void CheckThresholds(Action<bool, string> Check)
    {
        Check(VehicleDestruction.StageForHullFraction(1.0f) == 0
            && VehicleDestruction.StageForHullFraction(0.76f) == 0,
            "full hull stays intact");
        Check(VehicleDestruction.StageForHullFraction(0.75f) == 1,
            "hull threshold 0.75 enters cracked");
        Check(VehicleDestruction.StageForHullFraction(0.45f) == 2,
            "hull threshold 0.45 enters stripped");
        Check(VehicleDestruction.StageForHullFraction(0.15f) == 3
            && VehicleDestruction.StageForHullFraction(0.0f) == 3,
            "hull threshold 0.15 enters wrecked");
        Check(VehicleDestruction.StageForHull(75, 100) == 1
            && VehicleDestruction.StageForHull(45, 100) == 2
            && VehicleDestruction.StageForHull(15, 100) == 3,
            "integer hull maps through the same thresholds");
        Check(VehicleDestruction.StageForHull(50, 0) == 0,
            "unknown max hull does not invent a stage");
        Check(VehicleDestruction.StageForHull(-5, 100) == 3,
            "negative hull clamps to wrecked");

        Check(VehicleDestruction.StageForVisualDamage(0) == 0
            && VehicleDestruction.StageForVisualDamage(19) == 0,
            "low visual damage stays intact");
        Check(VehicleDestruction.StageForVisualDamage(20) == 1,
            "visual threshold 20 enters cracked");
        Check(VehicleDestruction.StageForVisualDamage(55) == 2,
            "visual threshold 55 enters stripped");
        Check(VehicleDestruction.StageForVisualDamage(100) == 3,
            "visual threshold 100 enters wrecked");
    }

    private static void CheckLocalization(Action<bool, string> Check)
    {
        Check(VehicleDestruction.ClassifyLocalPoint(new Vector3(0f, 0.2f, 1.2f)) == VehicleImpactZone.Front,
            "front point classifies as front");
        Check(VehicleDestruction.ClassifyLocalPoint(new Vector3(0f, 0.2f, -1.2f)) == VehicleImpactZone.Rear,
            "rear point classifies as rear");
        Check(VehicleDestruction.ClassifyLocalPoint(new Vector3(-0.8f, 0.2f, 0f)) == VehicleImpactZone.Left,
            "negative X classifies as left");
        Check(VehicleDestruction.ClassifyLocalPoint(new Vector3(0.8f, 0.2f, 0f)) == VehicleImpactZone.Right,
            "positive X classifies as right");
        Check(VehicleDestruction.ClassifyLocalPoint(new Vector3(0f, 1.05f, 0.2f)) == VehicleImpactZone.Roof,
            "high centered point classifies as roof");
        Check(VehicleDestruction.ClassifyLocalPoint(-new Vector3(0f, 0f, 1f) * 1.35f) == VehicleImpactZone.Rear,
            "blast contact projection from behind classifies as rear");
        Check(VehicleDestruction.ClassifyLocalPoint(-new Vector3(1f, 0f, 0f) * 1.35f) == VehicleImpactZone.Left,
            "blast contact projection from the left classifies as left");
        Check(VehicleDestruction.ClassifyLocalPoint(-new Vector3(0f, -1f, 0f) * 1.35f) == VehicleImpactZone.Roof,
            "blast contact projection from above classifies as roof");

        var front = new VehicleDestruction();
        VehicleDamageEvent frontEvent = front.Apply(MakeInput(new Vector3(0f, 0.25f, 1.4f), DamageType.Ballistic, 30));
        Check(frontEvent.Accepted && frontEvent.Zone == VehicleImpactZone.Front, "front hit reports front zone");
        Check(front.Dents.X > 0f && front.Dents.Y == 0f && front.Dents.Z == 0f && front.Dents.W == 0f,
            "front hit dents only the front slot");

        var rear = new VehicleDestruction();
        rear.Apply(MakeInput(new Vector3(0f, 0.25f, -1.4f), DamageType.Ballistic, 30));
        Check(rear.Dents.Y > 0f && rear.Dents.X == 0f, "rear hit dents only the rear slot");

        var left = new VehicleDestruction();
        left.Apply(MakeInput(new Vector3(-0.8f, 0.25f, 0f), DamageType.Ballistic, 30));
        Check(left.Dents.Z > 0f && left.Dents.W == 0f, "left hit dents only the left slot");

        var right = new VehicleDestruction();
        right.Apply(MakeInput(new Vector3(0.8f, 0.25f, 0f), DamageType.Ballistic, 30));
        Check(right.Dents.W > 0f && right.Dents.Z == 0f, "right hit dents only the right slot");

        var roof = new VehicleDestruction();
        VehicleDamageEvent roofEvent = roof.Apply(MakeInput(new Vector3(0f, 1.05f, 0.2f), DamageType.Ballistic, 95));
        Check(roofEvent.Zone == VehicleImpactZone.Roof, "roof hit reports roof zone");
        Check((roofEvent.NewParts & VehicleDamagePart.RoofSign) != 0,
            "sustained roof damage releases the roof sign");

        var bumper = new VehicleDestruction();
        VehicleDamageEvent bumperEvent = bumper.Apply(MakeInput(new Vector3(0f, 0.25f, 1.4f), DamageType.Ballistic, 95));
        Check((bumperEvent.NewParts & VehicleDamagePart.FrontBumper) != 0,
            "sustained front damage releases the front bumper");
        Check((bumper.LostParts & VehicleDamagePart.RearBumper) == 0,
            "front damage does not release the rear bumper");
    }

    private static void CheckDamageTypes(Action<bool, string> Check)
    {
        var shock = new VehicleDestruction();
        VehicleDamageEvent shockEvent = shock.Apply(MakeInput(new Vector3(0f, 0.4f, 1.0f), DamageType.Shock, 30));
        Check(shockEvent.Accepted && shockEvent.StunnedOnly, "shock is accepted as a stun-only hit");
        Check(shock.CumulativeVisualDamage == 0 && shock.LostParts == VehicleDamagePart.None
            && shock.Dents == Vector4.Zero && shock.Stage == VehicleDestructionStage.Intact,
            "shock strips no panels and adds no dents");

        var ballistic = new VehicleDestruction();
        ballistic.Apply(MakeInput(new Vector3(0f, 0.2f, 1.0f), DamageType.Ballistic, 20));
        var explosive = new VehicleDestruction();
        explosive.Apply(MakeInput(new Vector3(0f, 0.2f, 1.0f), DamageType.Explosive, 20));
        var pellet = new VehicleDestruction();
        pellet.Apply(MakeInput(new Vector3(0f, 0.2f, 1.0f), DamageType.Pellet, 20));
        var crush = new VehicleDestruction();
        crush.Apply(MakeInput(new Vector3(0f, 0.2f, 1.0f), DamageType.Crush, 20));
        var fall = new VehicleDestruction();
        fall.Apply(MakeInput(new Vector3(0f, 0.2f, 1.0f), DamageType.Fall, 20));

        Check(explosive.CumulativeVisualDamage > ballistic.CumulativeVisualDamage,
            "explosive advances visual damage faster than ballistic");
        Check(pellet.CumulativeVisualDamage < ballistic.CumulativeVisualDamage,
            "one pellet advances visual damage slower than one bullet");
        Check(crush.CumulativeVisualDamage < ballistic.CumulativeVisualDamage
            && fall.CumulativeVisualDamage < crush.CumulativeVisualDamage,
            "crush and fall rank below ballistic");
    }

    private static void CheckRejectedHits(Action<bool, string> Check)
    {
        var state = new VehicleDestruction();
        VehicleDamageEvent zero = state.Apply(MakeInput(Vector3.Zero, DamageType.Ballistic, 0));
        Check(!zero.Accepted && state.CumulativeVisualDamage == 0 && state.Stage == VehicleDestructionStage.Intact,
            "zero damage is rejected without mutation");

        VehicleDamageEvent negative = state.Apply(MakeInput(Vector3.Zero, DamageType.Ballistic, -5));
        Check(!negative.Accepted && state.CumulativeVisualDamage == 0,
            "negative damage is rejected without mutation");

        VehicleDamageEvent nanPoint = state.Apply(MakeInput(new Vector3(float.NaN, 0f, 0f), DamageType.Explosive, 50));
        Check(!nanPoint.Accepted && state.CumulativeVisualDamage == 0,
            "non-finite impact point is rejected");

        VehicleDamageEvent accepted = state.Apply(MakeInput(new Vector3(0f, 0.2f, 1f), DamageType.Ballistic, 10));
        int afterAccepted = state.CumulativeVisualDamage;
        VehicleDamageEvent rejected = state.Apply(MakeInput(new Vector3(0f, 0.2f, 1f), DamageType.Ballistic, 0));
        Check(accepted.Accepted && !rejected.Accepted && state.CumulativeVisualDamage == afterAccepted,
            "a rejected hit after an accepted hit changes nothing");
    }

    private static void CheckCaps(Action<bool, string> Check)
    {
        var state = new VehicleDestruction();
        for (int i = 0; i < 8; i++)
            state.Apply(MakeInput(new Vector3(0f, 0.2f, 1f), DamageType.Explosive, 100000));
        Check(state.CumulativeVisualDamage == VehicleDestruction.MaxCumulativeVisualDamage,
            "cumulative visual damage is capped");
        Check(state.Stage == VehicleDestructionStage.Wrecked, "huge hit reaches wrecked");
        Check(state.LostParts == VehicleDamagePart.All, "wrecked stage releases every authored part");
        Check(state.Dents.X <= 1f && state.Dents.Y <= 1f && state.Dents.Z <= 1f && state.Dents.W <= 1f,
            "dent vector stays bounded");

        int capped = state.CumulativeVisualDamage;
        state.Apply(MakeInput(new Vector3(0f, 0.2f, 1f), DamageType.Explosive, 100000));
        Check(state.CumulativeVisualDamage == capped, "repeated huge hits cannot overflow the cap");

        Vector3 clamped = VehicleDestruction.ClampLocalPoint(new Vector3(999f, -999f, 999f));
        Check(clamped == new Vector3(1.6f, -0.6f, 2.6f), "extreme local point clamps to the cab bounds");
        Check(VehicleDestruction.ClassifyLocalPoint(new Vector3(999f, -999f, 999f)) == VehicleImpactZone.Front,
            "extreme point still classifies deterministically");
    }

    private static void CheckReset(Action<bool, string> Check)
    {
        var state = new VehicleDestruction();
        state.Apply(MakeInput(new Vector3(0f, 0.2f, 1f), DamageType.Explosive, 95));
        Check(state.Stage != VehicleDestructionStage.Intact && state.CumulativeVisualDamage > 0,
            "state is damaged before reset");

        state.Reset();
        Check(state.Stage == VehicleDestructionStage.Intact && state.CumulativeVisualDamage == 0
            && state.LostParts == VehicleDamagePart.None && state.Dents == Vector4.Zero,
            "reset returns stage, damage, parts and dents to intact");

        VehicleDamageEvent afterReset = state.Apply(MakeInput(new Vector3(0f, 0.2f, 1f), DamageType.Ballistic, 20));
        Check(afterReset.Accepted && afterReset.PreviousStage == VehicleDestructionStage.Intact
            && state.CumulativeVisualDamage == 20,
            "state accepts a fresh hit after reset");
    }

    private static void CheckCabAdapter(Action<bool, string> Check)
    {
        var cab = new CabDamage();
        int generation = cab.Generation;
        cab.Destruction.Apply(MakeInput(new Vector3(0f, 0.2f, 1f), DamageType.Explosive, 95));
        Check(cab.Destruction.Stage == VehicleDestructionStage.Wrecked,
            "cab adapter owns a wrecked staged state");

        int lost = cab.ApplyWeaponDamage(
            (int)(VehicleDamagePart.FrontBumper | VehicleDamagePart.Windshield),
            new Vector4(0.25f, 0f, 0f, 0f));
        Check(lost == (int)(VehicleDamagePart.FrontBumper | VehicleDamagePart.Windshield),
            "cab adapter reports newly lost parts");
        Check((cab.Missing & (int)VehicleDamagePart.FrontBumper) != 0
            && (cab.Missing & (int)VehicleDamagePart.Windshield) != 0,
            "cab adapter updates the existing panel mask");
        Check(Mathf.IsEqualApprox(cab.Dents.X, 0.25f), "cab adapter accumulates front dents");

        int repeat = cab.ApplyWeaponDamage((int)VehicleDamagePart.FrontBumper, Vector4.Zero);
        Check(repeat == 0, "cab adapter does not report an already-missing part twice");

        cab.Reset();
        Check(cab.Missing == 0 && cab.Dents == Vector4.Zero
            && cab.Destruction.Stage == VehicleDestructionStage.Intact
            && cab.Generation == generation + 1,
            "cab Reset restores panels, dents, stage and bumps the generation");
    }

    private static void CheckCrownPartMapping(Action<bool, string> Check)
    {
        Check(CrownVictoriaVisual.MapWeaponPartToCrownPart(VehicleDamagePart.FrontBumper, new Vector3(0f, 0f, 1f)) == "Bumper_Front",
            "Crown maps the front bumper");
        Check(CrownVictoriaVisual.MapWeaponPartToCrownPart(VehicleDamagePart.RearGlass, new Vector3(0f, 0f, -1f)) == "Glass_Rear",
            "Crown maps rear glass");
        Check(CrownVictoriaVisual.MapWeaponPartToCrownPart(VehicleDamagePart.LeftDoor, new Vector3(0f, 0f, 1f)) == "Door_FR"
            && CrownVictoriaVisual.MapWeaponPartToCrownPart(VehicleDamagePart.RightDoor, new Vector3(0f, 0f, -1f)) == "Door_RL",
            "Crown maps doors with the GLB side swap and front/rear split");
        Check(CrownVictoriaVisual.MapWeaponPartToCrownPart(VehicleDamagePart.LeftGlass, new Vector3(0f, 0f, 1f)) == "Glass_FR"
            && CrownVictoriaVisual.MapWeaponPartToCrownPart(VehicleDamagePart.RightGlass, new Vector3(0f, 0f, -1f)) == "Glass_RL",
            "Crown maps glass with the GLB side swap");
        Check(CrownVictoriaVisual.MapWeaponPartToCrownPart(VehicleDamagePart.RoofSign, Vector3.Zero) == "RoofSign",
            "Crown maps the roof sign");
    }

    private static VehicleDamageInput MakeInput(Vector3 localPoint, DamageType type, int damage, int remainingHull = 100, int maxHull = 100)
    {
        return new VehicleDamageInput
        {
            LocalImpactPoint = localPoint,
            Type = type,
            AppliedDamage = damage,
            RemainingHull = remainingHull,
            MaxHull = maxHull
        };
    }
}
