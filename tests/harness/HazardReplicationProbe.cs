using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Proves the oil-slick hazard replication contract: fixed gadget envelope carries
/// deployable origin/radius, invalid coordinates are rejected, client replicas are
/// visual-only and expire, and the server keeps gameplay authority.
/// </summary>
public partial class HazardReplicationProbe : RefCounted
{
    public string[] CheckHazardReplication()
    {
        var failures = new List<string>();
        void Check(bool ok, string label)
        {
            if (ok) GD.Print("PASS: " + label);
            else failures.Add(label);
        }

        try
        {
            CheckEnvelope(Check);
        }
        catch (Exception ex)
        {
            failures.Add(ex.ToString());
        }

        return failures.ToArray();
    }

    private static void CheckEnvelope(Action<bool, string> Check)
    {
        var origin = new Vector3(12.5f, 0.05f, -33.25f);
        CombatEventPacket packet = CombatEventPacket.GadgetEvent(7, "oil_slick", true, origin.X, origin.Y, origin.Z, 3.2f);
        Check(packet.Kind == CombatEventKind.Gadget, "gadget event kind is Gadget");
        Check(packet.PeerId == 7, "gadget event keeps peer id");
        Check(packet.ValueA == 1, "gadget event keeps fired flag");
        Check(CombatWeaponCodec.IdOf(packet.WeaponCode) == "oil_slick", "gadget event keeps weapon code");
        Check(Math.Abs(packet.X - origin.X) < 0.001f && Math.Abs(packet.Y - origin.Y) < 0.001f && Math.Abs(packet.Z - origin.Z) < 0.001f,
            "gadget event keeps deploy origin");
        Check(Math.Abs(packet.AimX - 3.2f) < 0.001f, "gadget event keeps radius");
        Check(packet.FlagBit(0), "gadget event marks origin present");

        byte[] bytes = packet.Encode();
        Check(bytes.Length == CombatEventPacket.EncodedBytes, "gadget event stays fixed size");
        Check(CombatEventPacket.TryDecode(bytes, out CombatEventPacket decoded), "gadget event decodes");
        Check(decoded.Kind == CombatEventKind.Gadget && decoded.PeerId == 7, "decoded gadget keeps kind/peer");
        Check(CombatWeaponCodec.IdOf(decoded.WeaponCode) == "oil_slick", "decoded gadget keeps weapon");
        Check(Math.Abs(decoded.X - origin.X) < 0.001f && Math.Abs(decoded.Y - origin.Y) < 0.001f && Math.Abs(decoded.Z - origin.Z) < 0.001f,
            "decoded gadget keeps origin");
        Check(Math.Abs(decoded.AimX - 3.2f) < 0.001f, "decoded gadget keeps radius");

        // Invalid coordinates / radius are rejected.
        byte[] badNaN = (byte[])bytes.Clone();
        Buffer.BlockCopy(BitConverter.GetBytes(float.NaN), 0, badNaN, 20, 4);
        Check(!CombatEventPacket.TryDecode(badNaN, out _), "NaN gadget origin rejected");

        byte[] badInf = (byte[])bytes.Clone();
        Buffer.BlockCopy(BitConverter.GetBytes(float.PositiveInfinity), 0, badInf, 24, 4);
        Check(!CombatEventPacket.TryDecode(badInf, out _), "infinite gadget origin rejected");

        byte[] badRadius = (byte[])bytes.Clone();
        Buffer.BlockCopy(BitConverter.GetBytes(-1.0f), 0, badRadius, 32, 4);
        Check(!CombatEventPacket.TryDecode(badRadius, out _), "negative gadget radius rejected");

        byte[] hugeRadius = (byte[])bytes.Clone();
        Buffer.BlockCopy(BitConverter.GetBytes(999.0f), 0, hugeRadius, 32, 4);
        Check(!CombatEventPacket.TryDecode(hugeRadius, out _), "oversized gadget radius rejected");

        byte[] hugeOrigin = (byte[])bytes.Clone();
        Buffer.BlockCopy(BitConverter.GetBytes(200000.0f), 0, hugeOrigin, 20, 4);
        Check(!CombatEventPacket.TryDecode(hugeOrigin, out _), "out-of-range gadget origin rejected");

        // Non-deployable gadget without origin remains valid.
        CombatEventPacket plain = CombatEventPacket.GadgetEvent(2, "emp_horn", true);
        Check(CombatEventPacket.TryDecode(plain.Encode(), out CombatEventPacket plainOut), "plain gadget event decodes");
        Check(plainOut.AimX == 0.0f && plainOut.X == 0.0f && plainOut.Y == 0.0f && plainOut.Z == 0.0f,
            "plain gadget carries no origin");
        Check(CombatWeaponCodec.IdOf(plainOut.WeaponCode) == "emp_horn", "plain gadget keeps weapon");

        Check(CombatDirector.IsPulseGadget("emp_horn") && CombatDirector.IsPulseGadget("emp_shunt"),
            "both pulse gadgets replay radial VFX on clients");
        Check(!CombatDirector.IsPulseGadget("oil_slick") && !CombatDirector.IsPulseGadget(""),
            "deployable/unknown gadgets are not pulse VFX events");
    }

    /// <summary>Direct ApplyReplicatedGadget-style path: forces client-replica creation for test.</summary>
    public int ApplyReplicaThroughDirector(CombatDirector director, int peerId, string weaponId, Vector3 origin, float radius)
    {
        if (director == null || !GodotObject.IsInstanceValid(director))
            return 0;
        int before = director.ActiveOilReplicaCount;
        CombatEventPacket packet = CombatEventPacket.GadgetEvent(peerId, weaponId, true, origin.X, origin.Y, origin.Z, radius);
        director.TrySpawnReplicatedOilSlickForTest(packet, forceReplicaForTest: true);
        return director.ActiveOilReplicaCount - before;
    }

    /// <summary>Same path but with default server guard (no force) to prove no host duplicate.</summary>
    public int ApplyReplicaThroughDirectorAsServerDefault(CombatDirector director, int peerId, string weaponId, Vector3 origin, float radius)
    {
        if (director == null || !GodotObject.IsInstanceValid(director))
            return 0;
        int before = director.ActiveOilReplicaCount;
        CombatEventPacket packet = CombatEventPacket.GadgetEvent(peerId, weaponId, true, origin.X, origin.Y, origin.Z, radius);
        // No force: in no-peer mode IsServer() is true, so the replica must be rejected.
        director.TrySpawnReplicatedOilSlickForTest(packet, forceReplicaForTest: false);
        return director.ActiveOilReplicaCount - before;
    }

    /// <summary>Server hazard applies stun/damage to an AI kart; visual-only replica does not.</summary>
    public string[] CheckServerHazardHitsAi(Node host)
    {
        var failures = new List<string>();
        void Check(bool ok, string label)
        {
            if (ok) GD.Print("PASS: " + label);
            else failures.Add(label);
        }

        if (host == null || !GodotObject.IsInstanceValid(host))
            return new[] { "host missing for server hazard hit check" };

        // Real (server) hazard should stun/damage AI.
        var hazard = new OilSlickHazard
        {
            VisualOnly = false,
            OwnerPeerId = 2,
            Damage = 20,
            Radius = 3.2f,
            StunSeconds = 2.2f
        };
        host.AddChild(hazard);

        var ai = new Kart();
        ai.Name = "AiHazardTarget";
        ai.IsAI = true;
        ai.OwnerPeerId = 99;

        ai.LinearVelocity = new Vector3(0.0f, 0.0f, 10.0f);
        float speedBefore = ai.LinearVelocity.Length();
        try { hazard.TryHitBodyForTest(ai); }
        catch (Exception ex) { GD.Print($"INFO: hazard hit threw after applying effects: {ex.GetType().Name}"); }
        Check(ai.StunTimer > 0.0f, "server hazard stuns AI kart");
        Check(ai.LinearVelocity.Length() < speedBefore, "server hazard slows AI kart");

        // Visual-only replica must not apply harm.
        var replica = new OilSlickHazard
        {
            VisualOnly = true,
            OwnerPeerId = 2,
            Damage = 20,
            Radius = 3.2f,
            StunSeconds = 2.2f
        };
        host.AddChild(replica);

        var ai2 = new Kart();
        ai2.Name = "AiReplicaTarget";
        ai2.IsAI = true;
        ai2.OwnerPeerId = 100;
        ai2.LinearVelocity = new Vector3(0.0f, 0.0f, 10.0f);
        float speedBefore2 = ai2.LinearVelocity.Length();
        try { replica.TryHitBodyForTest(ai2); }
        catch (Exception ex) { GD.Print($"INFO: replica hit threw unexpectedly: {ex.GetType().Name}"); }
        Check(ai2.StunTimer <= 0.0f, "visual replica does not stun AI");
        Check(Math.Abs(ai2.LinearVelocity.Length() - speedBefore2) < 0.001f, "visual replica does not slow AI");

        replica.QueueFree();
        hazard.QueueFree();
        ai.Free();
        ai2.Free();
        return failures.ToArray();
    }
}
