using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Deterministic checks for the multiplayer combat contract: authority/sender/
/// ownership gates, sequence windows, rate/size bounds, intent and event
/// pack/unpack, resource clamps, and sparse break-delta idempotency. Runs without
/// an ENet peer or a scene tree.
/// </summary>
public partial class NetworkCombatProbe : RefCounted
{
    public string[] CheckNetworkCombat()
    {
        var failures = new List<string>();
        void Check(bool ok, string label)
        {
            if (ok) GD.Print("PASS: " + label);
            else failures.Add(label);
        }

        try
        {
            CheckAuthorityAndOwnership(Check);
            CheckSequences(Check);
            CheckRateAndSize(Check);
            CheckIntentEnvelope(Check);
            CheckEventEnvelope(Check);
            CheckResourceClamps(Check);
            CheckBreakDeltas(Check);
            CheckOfflineBypass(Check);
        }
        catch (Exception ex)
        {
            failures.Add(ex.ToString());
        }

        return failures.ToArray();
    }

    private static void CheckAuthorityAndOwnership(Action<bool, string> Check)
    {
        // reject-before-authority: a perfectly-formed request from the owner still
        // fails on a client.
        Check(!CombatIntentValidator.CanAcceptIntent(false, senderId: 2, kartExists: true, kartOwnerId: 2),
            "client rejects intent before authority");
        Check(CombatIntentValidator.CanAcceptIntent(true, senderId: 2, kartExists: true, kartOwnerId: 2),
            "server accepts the owning sender");
        Check(!CombatIntentValidator.CanAcceptIntent(true, senderId: 2, kartExists: true, kartOwnerId: 3),
            "server rejects sender that does not own the kart");
        Check(!CombatIntentValidator.CanAcceptIntent(true, senderId: 2, kartExists: false, kartOwnerId: 2),
            "server rejects intent for a missing kart");
        Check(!CombatIntentValidator.CanAcceptIntent(true, senderId: 0, kartExists: true, kartOwnerId: 0),
            "server rejects the zero sender");
        Check(!CombatIntentValidator.CanAcceptIntent(true, senderId: -4, kartExists: true, kartOwnerId: -4),
            "server rejects a negative sender");
    }

    private static void CheckSequences(Action<bool, string> Check)
    {
        var window = new CombatSequenceWindow();
        Check(!window.HasValue, "fresh sequence window has no value");
        Check(window.TryAccept(10), "first sequence accepted");
        Check(!window.TryAccept(10), "duplicate sequence rejected");
        Check(!window.TryAccept(9), "stale sequence rejected");
        Check(window.TryAccept(11), "newer sequence accepted");
        Check(!window.TryAccept(-1), "negative sequence rejected");

        // Wrap-safe comparison: an int wrap keeps newer values newer.
        Check(CombatSequenceWindow.IsNewer(int.MinValue, int.MaxValue), "wrapped sequence compares newer");
        Check(!CombatSequenceWindow.IsNewer(int.MaxValue, int.MinValue), "wrapped sequence never goes backwards");
    }

    private static void CheckRateAndSize(Action<bool, string> Check)
    {
        var limiter = new CombatRateLimiter(ratePerSecond: 10.0f, burst: 3.0f);
        float now = 0.0f;
        Check(limiter.TryConsume(now), "rate burst 1 accepted");
        Check(limiter.TryConsume(now), "rate burst 2 accepted");
        Check(limiter.TryConsume(now), "rate burst 3 accepted");
        Check(!limiter.TryConsume(now), "rate burst exhausted");
        now += 0.1f;
        Check(limiter.TryConsume(now), "rate refills after time");
        Check(!limiter.TryConsume(now), "rate refill is bounded");

        Check(CombatIntentValidator.IsPayloadWithinLimit(CombatIntentPacket.EncodedBytes), "exact payload size accepted");
        Check(!CombatIntentValidator.IsPayloadWithinLimit(0), "empty payload rejected");
        Check(!CombatIntentValidator.IsPayloadWithinLimit(CombatIntentPacket.MaxBytes + 1), "oversized payload rejected");
        Check(CombatEventPacket.MaxBytes <= 64 && CombatBreakCodec.MaxBytes <= 512,
            "event and break payloads stay bounded");
    }

    private static void CheckIntentEnvelope(Action<bool, string> Check)
    {
        var sent = new CombatIntentPacket
        {
            Kind = CombatIntentKind.AimState,
            Sequence = 12345,
            WeaponGeneration = 0x0102,
            AimYaw = -1.25f,
            AimPitch = 0.42f,
            MoveX = -0.5f,
            MoveY = 0.75f
        };
        byte[] payload = sent.Encode();
        Check(payload.Length == CombatIntentPacket.EncodedBytes, "intent encodes at a fixed size");
        Check(CombatIntentPacket.TryDecode(payload, out CombatIntentPacket received), "intent decodes");
        Check(received.Kind == sent.Kind, "intent kind round-trips");
        Check(received.Sequence == sent.Sequence, "intent sequence round-trips");
        Check(received.WeaponGeneration == sent.WeaponGeneration, "intent weapon generation round-trips");
        Check(Math.Abs(received.AimYaw - sent.AimYaw) < 0.001f, "intent yaw round-trips quantized");
        Check(Math.Abs(received.AimPitch - sent.AimPitch) < 0.001f, "intent pitch round-trips quantized");
        Check(Math.Abs(received.MoveX - sent.MoveX) < 0.02f && Math.Abs(received.MoveY - sent.MoveY) < 0.02f,
            "intent move axes round-trip quantized");
        Check(CombatIntentPacket.IsUnreliable(CombatIntentKind.AimState), "aim state is the unreliable channel");
        Check(!CombatIntentPacket.IsUnreliable(CombatIntentKind.TriggerPressed), "trigger intent is reliable");

        byte[] truncated = new byte[payload.Length - 1];
        Array.Copy(payload, truncated, truncated.Length);
        Check(!CombatIntentPacket.TryDecode(truncated, out _), "truncated intent rejected");
        byte[] badVersion = (byte[])payload.Clone();
        badVersion[0] = 99;
        Check(!CombatIntentPacket.TryDecode(badVersion, out _), "unknown intent version rejected");
        byte[] badKind = (byte[])payload.Clone();
        badKind[1] = 250;
        Check(!CombatIntentPacket.TryDecode(badKind, out _), "unknown intent kind rejected");

        Check(CombatIntentValidator.IsWeaponGenerationCurrent(0, 7), "generation 0 means current");
        Check(CombatIntentValidator.IsWeaponGenerationCurrent(7, 7), "matching generation accepted");
        Check(!CombatIntentValidator.IsWeaponGenerationCurrent(6, 7), "stale generation rejected");
        Check(!CombatIntentValidator.IsAimValid(float.NaN, 0.0f), "NaN aim rejected");
        Check(!CombatIntentValidator.IsAimValid(0.0f, float.PositiveInfinity), "infinite pitch rejected");
        Check(!CombatIntentValidator.IsAimValid(0.0f, 2.0f), "out-of-range pitch rejected");
        Check(CombatIntentValidator.IsAimValid(3.0f, -0.5f), "valid aim accepted");
    }

    private static void CheckEventEnvelope(Action<bool, string> Check)
    {
        var stance = CombatEventPacket.StanceEvent(7, 42, CombatStance.StreetStance, true, 1.1f, 2.0f, 0.5f, -3.0f);
        Check(CombatEventPacket.TryDecode(stance.Encode(), out CombatEventPacket stanceOut), "stance event decodes");
        Check(stanceOut.Kind == CombatEventKind.Stance && stanceOut.PeerId == 7, "stance event keeps kind/peer");
        Check(stanceOut.Sequence == 42 && stanceOut.Stance == CombatStance.StreetStance, "stance event keeps generation/stance");
        Check(stanceOut.FlagBit(0), "stance event carries driver-active flag");
        Check(Math.Abs(stanceOut.X - 2.0f) < 0.001f && Math.Abs(stanceOut.Y - 0.5f) < 0.001f
              && Math.Abs(stanceOut.Z + 3.0f) < 0.001f, "stance event keeps driver pose");
        Check(Math.Abs(stanceOut.AimX - 1.1f) < 0.001f, "stance event keeps driver yaw");

        var ammo = CombatEventPacket.AmmoEvent(2, 35, 70, CombatWeaponCodec.CodeOf("rattle_mg"));
        Check(CombatEventPacket.TryDecode(ammo.Encode(), out CombatEventPacket ammoOut), "ammo event decodes");
        Check(ammoOut.ValueA == 35 && ammoOut.ValueB == 70, "ammo event keeps magazine/reserve");
        Check(CombatWeaponCodec.IdOf(ammoOut.WeaponCode) == "rattle_mg", "ammo event keeps weapon code");

        var shot = new CombatEventPacket
        {
            Kind = CombatEventKind.Shot,
            PeerId = 3,
            Sequence = 99,
            WeaponCode = CombatWeaponCodec.CodeOf("problem_rpg"),
            X = 1.0f, Y = 2.0f, Z = 3.0f,
            AimX = 4.0f, AimY = 5.0f, AimZ = 6.0f
        };
        Check(CombatEventPacket.TryDecode(shot.Encode(), out CombatEventPacket shotOut), "shot event decodes");
        Check(shotOut.Kind == CombatEventKind.Shot && shotOut.Sequence == 99, "shot event keeps id");
        Check(Math.Abs(shotOut.X - 1.0f) < 0.001f && Math.Abs(shotOut.AimZ - 6.0f) < 0.001f, "shot event keeps muzzle/aim");

        var nanShot = new CombatEventPacket { Kind = CombatEventKind.Shot, PeerId = 3, X = float.NaN };
        Check(CombatEventPacket.TryDecode(nanShot.Encode(), out CombatEventPacket sanitized) && Math.Abs(sanitized.X) < 0.001f,
            "non-finite event fields are sanitized on encode");
        var hugeShot = new CombatEventPacket { Kind = CombatEventKind.Shot, PeerId = 3, X = 2_000_000.0f };
        Check(!CombatEventPacket.TryDecode(hugeShot.Encode(), out _), "out-of-range event fields rejected");

        byte[] bad = ammo.Encode();
        bad[1] = 250;
        Check(!CombatEventPacket.TryDecode(bad, out _), "unknown event kind rejected");
        bad = ammo.Encode();
        bad[0] = 9;
        Check(!CombatEventPacket.TryDecode(bad, out _), "unknown event version rejected");
    }

    private static void CheckResourceClamps(Action<bool, string> Check)
    {
        Check(CombatStateClamp.Magazine(-5, 36) == 0, "negative magazine clamps to zero");
        Check(CombatStateClamp.Magazine(99, 36) == 36, "oversized magazine clamps to capacity");
        Check(CombatStateClamp.Magazine(12, -1) == 0, "negative capacity clamps to zero");
        Check(CombatStateClamp.Reserve(-12) == 0, "negative reserve clamps to zero");
        Check(CombatStateClamp.Reserve(72) == 72, "reserve keeps valid value");
        Check(CombatStateClamp.Health(-3, 60) == 0 && CombatStateClamp.Health(61, 60) == 60,
            "driver health clamps to its root");

        int bucket = CombatStateClamp.HealthBucket(30, 60);
        Check(bucket == 128, "health bucket is normalized");
        Check(CombatStateClamp.HealthFromBucket(bucket, 60) == 30, "health bucket round-trips");
        Check(CombatStateClamp.HealthBucket(-10, 60) == 0, "negative health buckets to zero");
        Check(CombatStateClamp.HealthBucket(999, 60) == 255, "over-max health buckets to 255");
        Check(CombatStateClamp.HealthFromBucket(255, 0) == 0, "zero max health cannot overflow");
    }

    private static void CheckBreakDeltas(Action<bool, string> Check)
    {
        var entries = new List<CombatBreakEntry>
        {
            new() { ReceiverId = 0, Index = 3, Stage = 1, Broken = false, HealthBucket = 180, Revision = 4 },
            new() { ReceiverId = 0, Index = 4, Stage = 2, Broken = true, HealthBucket = 0, Revision = 5 },
            new() { ReceiverId = 2, Index = 9, Stage = 3, Broken = false, HealthBucket = 90, Revision = 6 }
        };
        byte[] payload = CombatBreakCodec.EncodeBatch(entries);
        Check(payload.Length <= CombatBreakCodec.MaxBytes, "break batch stays bounded");
        var decoded = new List<CombatBreakEntry>();
        Check(CombatBreakCodec.TryDecodeBatch(payload, decoded), "break batch decodes");
        Check(decoded.Count == entries.Count, "break batch keeps entry count");
        Check(decoded[1].Index == 4 && decoded[1].Broken && decoded[1].Stage == 2, "break entry keeps stage/broken");
        Check(decoded[1].Revision == 5 && decoded[2].ReceiverId == 2, "break entry keeps revision/receiver");

        // Oversized batches are truncated to the wire cap by the encoder.
        var many = new List<CombatBreakEntry>();
        for (int i = 0; i < CombatBreakCodec.MaxEntries + 8; i++)
            many.Add(new CombatBreakEntry { Index = i, Revision = (ushort)i });
        Check(CombatBreakCodec.EncodeBatch(many).Length == CombatBreakCodec.MaxBytes,
            "encoder caps an oversized batch");

        var ledger = new CombatBreakLedger();
        CombatBreakEntry first = decoded[0];
        Check(ledger.TryApply(in first, out bool isNew) && isNew, "first break delta applies");
        Check(!ledger.TryApply(in first, out _), "duplicate break delta is idempotent");
        Check(ledger.KnownRevision(0, 3) == 4, "ledger records the applied revision");

        CombatBreakEntry older = first;
        older = new CombatBreakEntry { ReceiverId = 0, Index = 3, Stage = 0, Revision = 3 };
        Check(!ledger.TryApply(in older, out _), "older revision cannot roll state back");

        var newer = new CombatBreakEntry { ReceiverId = 0, Index = 3, Stage = 2, Broken = true, Revision = 9 };
        Check(ledger.TryApply(in newer, out isNew) && isNew, "newer revision applies");
        Check(ledger.KnownRevision(0, 3) == 9, "ledger advances the revision");

        Check(CombatBreakLedger.IsNewer(1, 0), "revision comparison accepts forward");
        Check(!CombatBreakLedger.IsNewer(0, 1), "revision comparison rejects backward");
        Check(!CombatBreakLedger.IsNewer(5, 5), "revision comparison rejects equal");
        Check(CombatBreakLedger.IsNewer(0, 65535), "revision comparison wraps forward");

        ledger.Reset();
        Check(ledger.Count == 0, "ledger reset clears state");
    }

    private static void CheckOfflineBypass(Action<bool, string> Check)
    {
        Check(!CombatIntentValidator.ShouldHandleNetworkCombat(false, false), "no peer keeps the local path");
        Check(!CombatIntentValidator.ShouldHandleNetworkCombat(true, true), "offline peer keeps the local path");
        Check(CombatIntentValidator.ShouldHandleNetworkCombat(true, false), "live peer uses the bridge");
    }
}
