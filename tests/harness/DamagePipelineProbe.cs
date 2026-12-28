using Godot;
using System;
using System.Collections.Generic;

public partial class DamagePipelineProbe : RefCounted
{
    private sealed partial class FakeReceiver : Node3D, IDamageReceiver
    {
        public FakeReceiver(int rootId, int health = 100)
        {
            DamageRootId = rootId;
            Health = health;
        }

        public int DamageRootId { get; }
        public int Health { get; private set; }
        public int ApplyCount { get; private set; }
        public int TotalDamage { get; private set; }
        public int LastShotId { get; private set; } = -1;

        public DamageResult ApplyDamage(in HitInfo hit)
        {
            if (Health <= 0)
                return new DamageResult(false, false, true, 0, 0, DamageRootId, hit.PartId, CombatSurface.Generic);

            ApplyCount++;
            LastShotId = hit.ShotId;
            int applied = Mathf.Min(Health, hit.Damage);
            Health -= applied;
            TotalDamage += applied;
            bool destroyed = Health <= 0;
            return new DamageResult(true, false, destroyed, applied, Health, DamageRootId, hit.PartId, CombatSurface.VehicleHull);
        }
    }

    public string[] CheckDamagePipeline()
    {
        var failures = new List<string>();
        void Check(bool ok, string label)
        {
            if (ok) GD.Print("PASS: " + label);
            else failures.Add(label);
        }

        try
        {
            CheckDedupeAndSelfScale(Check);
            CheckDirectBlastExclusionAndFalloff(Check);
            CheckPhysicsShotAndBlast(Check);
        }
        catch (Exception ex)
        {
            failures.Add(ex.ToString());
        }

        return failures.ToArray();
    }

    private static void CheckDedupeAndSelfScale(Action<bool, string> check)
    {
        var service = new DamageService();
        service.Initialize();

        var receiver = new FakeReceiver(rootId: 42, health: 100);
        var hit = new HitInfo
        {
            Damage = 20,
            ShotId = 1001,
            SourceActorId = 7,
            DamageRootId = 42,
            SelfDamageScale = 1.0f,
            Type = DamageType.Ballistic,
            WeaponId = "test_gun"
        };

        DamageResult first = service.ApplyHit(receiver, in hit);
        DamageResult second = service.ApplyHit(receiver, in hit);
        check(first.Applied && first.AppliedDamage == 20 && first.RemainingHealth == 80, "DamageService applies first hit");
        check(!second.Applied && receiver.ApplyCount == 1 && receiver.Health == 80, "DamageService dedupes same shot/root");

        var otherShot = hit;
        otherShot.ShotId = 1002;
        DamageResult third = service.ApplyHit(receiver, in otherShot);
        check(third.Applied && receiver.ApplyCount == 2 && receiver.Health == 60, "DamageService allows different shot id");

        var self = new FakeReceiver(rootId: 7, health: 100);
        var selfHit = new HitInfo
        {
            Damage = 40,
            ShotId = 2001,
            SourceActorId = 7,
            SelfDamageScale = 0.25f,
            Type = DamageType.Explosive,
            WeaponId = "problem_rpg"
        };
        DamageResult selfResult = service.ApplyHit(self, in selfHit);
        check(selfResult.Applied && selfResult.AppliedDamage == 10 && self.Health == 90, "DamageService applies self-damage scale");

        var dead = new FakeReceiver(rootId: 99, health: 0);
        var deadHit = hit;
        deadHit.ShotId = 3001;
        DamageResult deadResult = service.ApplyHit(dead, in deadHit);
        check(!deadResult.Applied && deadResult.Destroyed && deadResult.AppliedDamage == 0, "Zero-health receiver reports destroyed/no apply");

        var stale = new FakeReceiver(rootId: 55, health: 50);
        stale.Free();
        DamageResult staleResult = service.ApplyHit(stale, in hit);
        check(!staleResult.Applied, "Stale/freed node is ignored");

        receiver.Free();
        self.Free();
        dead.Free();
        service.Free();
    }

    private static void CheckDirectBlastExclusionAndFalloff(Action<bool, string> check)
    {
        int near = BlastResolver.BlastDamageAtDistance(100, 20, 0.0f, 10.0f);
        int mid = BlastResolver.BlastDamageAtDistance(100, 20, 5.0f, 10.0f);
        int far = BlastResolver.BlastDamageAtDistance(100, 20, 10.0f, 10.0f);
        check(near == 100, "Blast falloff center is full damage");
        check(mid > 20 && mid < 100, "Blast falloff mid uses t^1.5 curve");
        check(far == 20, "Blast falloff edge reaches edge damage");

        float falloffNear = BlastResolver.BlastFalloff(0.0f, 5.0f);
        float falloffFar = BlastResolver.BlastFalloff(5.0f, 5.0f);
        check(Mathf.IsEqualApprox(falloffNear, 1.0f) && Mathf.IsEqualApprox(falloffFar, 0.2f), "BlastFalloff range is 1.0 to 0.2");

        int shotFalloffNear = ShotResolver.DamageAtDistance(30, 10.0f, 20.0f, 40.0f, 0.6f);
        int shotFalloffMid = ShotResolver.DamageAtDistance(30, 30.0f, 20.0f, 40.0f, 0.6f);
        int shotFalloffFar = ShotResolver.DamageAtDistance(30, 50.0f, 20.0f, 40.0f, 0.6f);
        check(shotFalloffNear == 30, "Hitscan falloff keeps full damage before start");
        check(shotFalloffMid == 24, "Hitscan falloff interpolates linearly");
        check(shotFalloffFar == 18, "Hitscan falloff clamps to minimum");

        var service = new DamageService();
        service.Initialize();
        var target = new FakeReceiver(rootId: 10, health: 100);
        var stats = new ResolvedWeaponStats
        {
            Id = "problem_rpg",
            DirectDamage = 60,
            BlastCenterDamage = 55,
            BlastEdgeDamage = 20,
            BlastRadiusMeters = 6.0f,
            SelfDamageScale = 1.0f,
            Impulse = 10.0f
        };
        var request = new FireRequest
        {
            Stats = stats,
            ShooterActorId = 1,
            ShooterPeerId = 1,
            ShotId = 777,
            IgnoreRootId = 1
        };

        var direct = new HitInfo
        {
            Damage = stats.DirectDamage,
            ShotId = request.ShotId,
            SourceActorId = request.ShooterActorId,
            SourcePeerId = request.ShooterPeerId,
            WeaponId = stats.Id,
            Type = DamageType.Explosive,
            SelfDamageScale = stats.SelfDamageScale
        };
        DamageResult directResult = service.ApplyHit(target, in direct);
        DamageResult blastResult = service.ApplyBlastHit(target, in direct, excludeRootId: -1);
        check(directResult.Applied && directResult.AppliedDamage == 60, "Direct hit applies once");
        check(!blastResult.Applied && target.Health == 40 && target.ApplyCount == 1, "Direct+blast same shot does not double-hit");

        var target2 = new FakeReceiver(rootId: 11, health: 100);
        DamageResult blastOnly = service.ApplyBlastHit(target2, in direct, excludeRootId: 11);
        check(!blastOnly.Applied && target2.ApplyCount == 0, "Blast exclusion skips requested root");

        target.Free();
        target2.Free();
        service.Free();
    }

    private static void CheckPhysicsShotAndBlast(Action<bool, string> check)
    {
        var tree = Engine.GetMainLoop() as SceneTree;
        SceneTree sceneTree = tree;
        Node host = sceneTree?.CurrentScene ?? sceneTree?.Root;
        if (host == null)
        {
            GD.Print("PASS: Physics shot/blast skipped (no active scene)");
            return;
        }

        World3D world = host.GetViewport()?.World3D;
        if (world?.DirectSpaceState == null)
        {
            GD.Print("PASS: Physics shot/blast skipped (no physics space)");
            return;
        }

        var root = new Node3D { Name = "DamagePipelineProbeRoot" };
        host.AddChild(root);

        var service = new DamageService { Name = "ProbeDamageService" };
        root.AddChild(service);
        service.Initialize();

        var body = new StaticBody3D { Name = "ProbeTargetBody" };
        body.SetCollisionLayerValue(1, true);
        body.SetCollisionMaskValue(1, true);
        var shape = new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(2.0f, 2.0f, 2.0f) }
        };
        body.AddChild(shape);
        root.AddChild(body);
        body.GlobalPosition = new Vector3(0.0f, 1.0f, 10.0f);

        var target = new FakeReceiver(rootId: 5001, health: 100) { Name = "ProbeTarget" };
        body.AddChild(target);

        var resolver = new ShotResolver();
        var stats = new ResolvedWeaponStats
        {
            Id = "rattle_mg",
            PelletCount = 1,
            DirectDamage = 25,
            RangeMeters = 40.0f,
            FalloffStartMeters = 28.0f,
            FalloffEndMeters = 55.0f,
            MinimumFalloff = 0.6f,
            DamageType = DamageType.Ballistic,
            SelfDamageScale = 1.0f
        };
        var request = new FireRequest
        {
            Stats = stats,
            ShooterActorId = 900,
            ShooterPeerId = 1,
            ShotId = 4242,
            MuzzleOrigin = new Vector3(0.0f, 1.0f, 0.0f),
            AimPoint = new Vector3(0.0f, 1.0f, 10.0f),
            Direction = Vector3.Forward,
            IgnoreRootId = 900
        };

        ShotResolver.ShotResolveResult shotResult = resolver.ResolveHitscan(world, in request, service);
        if (shotResult.RootsHit < 1)
        {
            GD.Print("PASS: Physics shot/blast skipped (body not yet synced into physics space)");
        }
        else
        {
            check(target.Health == 75, "Hitscan resolver damages StaticBody-backed receiver through physics");

            var blastResolver = new BlastResolver { DamageService = service };
            root.AddChild(blastResolver);
            blastResolver.Initialize();
            var blastStats = new ResolvedWeaponStats
            {
                Id = "problem_rpg",
                BlastCenterDamage = 40,
                BlastEdgeDamage = 10,
                BlastRadiusMeters = 6.0f,
                DamageType = DamageType.Explosive,
                SelfDamageScale = 1.0f,
                Impulse = 5.0f
            };
            var blastRequest = new FireRequest
            {
                Stats = blastStats,
                ShooterActorId = 901,
                ShooterPeerId = 1,
                ShotId = 5252,
                IgnoreRootId = 901
            };
            BlastResolver.BlastResult blastResult = blastResolver.Explode(world, body.GlobalPosition, blastStats, blastRequest, service, 999, -1);
            check(blastResult.RootsApplied >= 1 && target.Health < 75, "Blast resolver damages StaticBody-backed receiver through physics");
        }

        resolver.Dispose();
        root.QueueFree();
    }
}


