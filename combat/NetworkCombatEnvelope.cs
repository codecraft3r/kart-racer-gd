using System;
using System.Buffers.Binary;
using System.Collections.Generic;

/// <summary>
/// Bounded wire envelopes for the server-authoritative combat bridge.
///
/// Everything here is pure C#: no nodes, no scene lookups, no RPC side effects. The
/// bridge validates and routes; this file only packs/unpacks fixed-size records,
/// tracks wrap-safe sequence windows, meters request rates, and keeps the sparse
/// break-delta revision ledger. Keeping it pure makes the network contract testable
/// without an ENet peer.
/// </summary>
public enum CombatIntentKind : byte
{
    None = 0,
    AimHeld = 1,
    AimReleased = 2,
    QuickFire = 3,
    TriggerPressed = 4,
    TriggerReleased = 5,
    Reload = 6,
    Gadget = 7,
    ExitHeld = 8,
    ExitReleased = 9,
    MoveInput = 10,
    AimState = 11
}

/// <summary>One client-to-server combat intent. Never carries a hit target or damage.</summary>
public readonly struct CombatIntentPacket
{
    public const byte CurrentVersion = 1;
    public const int EncodedBytes = 16;
    public const int MaxBytes = 16;

    public CombatIntentKind Kind { get; init; }
    public int Sequence { get; init; }
    public int WeaponGeneration { get; init; }
    public float AimYaw { get; init; }
    public float AimPitch { get; init; }
    public float MoveX { get; init; }
    public float MoveY { get; init; }

    public static bool IsKnownKind(CombatIntentKind kind) => kind is >= CombatIntentKind.AimHeld and <= CombatIntentKind.AimState;

    /// <summary>Aim state is the only high-rate intent; reliable intents use the reliable channel.</summary>
    public static bool IsUnreliable(CombatIntentKind kind) => kind is CombatIntentKind.AimState or CombatIntentKind.MoveInput;

    public byte[] Encode()
    {
        byte[] bytes = new byte[EncodedBytes];
        bytes[0] = CurrentVersion;
        bytes[1] = (byte)Kind;
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(2, 4), Sequence);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(6, 2), (ushort)Math.Clamp(WeaponGeneration, 0, ushort.MaxValue));
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(8, 2), CombatAngle.QuantizeYaw(AimYaw));
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(10, 2), CombatAngle.QuantizePitch(AimPitch));
        bytes[12] = unchecked((byte)(sbyte)Math.Clamp((int)MathF.Round(MoveX * 127.0f), -127, 127));
        bytes[13] = unchecked((byte)(sbyte)Math.Clamp((int)MathF.Round(MoveY * 127.0f), -127, 127));
        bytes[14] = 0;
        bytes[15] = 0;
        return bytes;
    }

    public static bool TryDecode(byte[] data, out CombatIntentPacket packet)
    {
        packet = default;
        if (data == null || data.Length != EncodedBytes || data[0] != CurrentVersion)
            return false;

        var kind = (CombatIntentKind)data[1];
        if (!IsKnownKind(kind))
            return false;

        int sequence = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(2, 4));
        if (sequence < 0)
            return false;

        int generation = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(6, 2));
        float yaw = CombatAngle.DequantizeYaw(BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(8, 2)));
        float pitch = CombatAngle.DequantizePitch(BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(10, 2)));
        float moveX = unchecked((sbyte)data[12]) / 127.0f;
        float moveY = unchecked((sbyte)data[13]) / 127.0f;
        if (!CombatIntentValidator.IsAimValid(yaw, pitch))
            return false;

        packet = new CombatIntentPacket
        {
            Kind = kind,
            Sequence = sequence,
            WeaponGeneration = generation,
            AimYaw = yaw,
            AimPitch = pitch,
            MoveX = Math.Clamp(moveX, -1.0f, 1.0f),
            MoveY = Math.Clamp(moveY, -1.0f, 1.0f)
        };
        return true;
    }
}

/// <summary>Quantized aim angles shared by intent and event envelopes.</summary>
public static class CombatAngle
{
    public const float YawLimit = MathF.PI;
    public const float PitchLimit = MathF.PI * 0.5f;

    public static ushort QuantizeYaw(float radians)
    {
        if (!float.IsFinite(radians))
            return 0;
        float wrapped = MathfWrap(radians);
        float normalized = (wrapped + YawLimit) / (YawLimit * 2.0f);
        return (ushort)Math.Clamp((int)MathF.Round(normalized * ushort.MaxValue), 0, ushort.MaxValue);
    }

    public static float DequantizeYaw(ushort value) => value / (float)ushort.MaxValue * (YawLimit * 2.0f) - YawLimit;

    public static short QuantizePitch(float radians)
    {
        if (!float.IsFinite(radians))
            return 0;
        float clamped = Math.Clamp(radians, -PitchLimit, PitchLimit);
        return (short)Math.Clamp((int)MathF.Round(clamped / PitchLimit * short.MaxValue), short.MinValue, short.MaxValue);
    }

    public static float DequantizePitch(short value) => value / (float)short.MaxValue * PitchLimit;

    private static float MathfWrap(float radians)
    {
        float wrapped = (radians + YawLimit) % (YawLimit * 2.0f);
        if (wrapped < 0.0f)
            wrapped += YawLimit * 2.0f;
        return wrapped - YawLimit;
    }
}

/// <summary>Pure request gates used by both the bridge and the deterministic probe.</summary>
public static class CombatIntentValidator
{
    public const int MaxPayloadBytes = CombatIntentPacket.MaxBytes;

    /// <summary>
    /// Authority, existence, ownership and sender identity in one gate. A request is
    /// rejected before any game state changes when any of them fails.
    /// </summary>
    public static bool CanAcceptIntent(bool isServer, int senderId, bool kartExists, int kartOwnerId)
        => isServer && senderId > 0 && kartExists && kartOwnerId == senderId;

    public static bool IsPayloadWithinLimit(int byteCount, int limit = MaxPayloadBytes)
        => byteCount > 0 && byteCount <= limit;

    public static bool IsAimValid(float yaw, float pitch)
        => float.IsFinite(yaw) && float.IsFinite(pitch)
           && MathF.Abs(yaw) <= CombatAngle.YawLimit + 0.01f
           && MathF.Abs(pitch) <= CombatAngle.PitchLimit + 0.01f;

    /// <summary>Generation 0 means "current"; otherwise a client cannot use an older equip.</summary>
    public static bool IsWeaponGenerationCurrent(int requested, int authoritative)
        => requested == 0 || requested >= Math.Max(0, authoritative);

    /// <summary>Only a live, non-offline peer uses the bridge; solo keeps the local path.</summary>
    public static bool ShouldHandleNetworkCombat(bool hasMultiplayerPeer, bool isOfflinePeer)
        => hasMultiplayerPeer && !isOfflinePeer;
}

/// <summary>Wrap-safe monotonic sequence window (one per intent channel and sender).</summary>
public struct CombatSequenceWindow
{
    private int _last;
    private bool _hasValue;

    public int Last => _last;
    public bool HasValue => _hasValue;

    public bool TryAccept(int sequence)
    {
        if (sequence < 0)
            return false;
        if (_hasValue && !IsNewer(sequence, _last))
            return false;
        _last = sequence;
        _hasValue = true;
        return true;
    }

    public void Reset()
    {
        _last = 0;
        _hasValue = false;
    }

    public static bool IsNewer(int candidate, int previous)
    {
        int delta = unchecked(candidate - previous);
        return delta > 0 && delta < int.MaxValue;
    }
}

/// <summary>Small token bucket used to bound request and broadcast rates.</summary>
public sealed class CombatRateLimiter
{
    private readonly float _ratePerSecond;
    private readonly float _burst;
    private float _tokens;
    private float _lastSeconds;
    private bool _initialized;

    public CombatRateLimiter(float ratePerSecond, float burst)
    {
        _ratePerSecond = Math.Max(0.01f, ratePerSecond);
        _burst = Math.Max(1.0f, burst);
        _tokens = _burst;
    }

    public float RatePerSecond => _ratePerSecond;
    public float Burst => _burst;
    public float AvailableTokens => _tokens;

    public bool TryConsume(float nowSeconds)
    {
        if (!_initialized)
        {
            _initialized = true;
            _lastSeconds = nowSeconds;
        }
        float elapsed = Math.Max(0.0f, nowSeconds - _lastSeconds);
        _lastSeconds = nowSeconds;
        _tokens = Math.Min(_burst, _tokens + elapsed * _ratePerSecond);
        if (_tokens < 1.0f)
            return false;
        _tokens -= 1.0f;
        return true;
    }

    public void Reset(float nowSeconds)
    {
        _tokens = _burst;
        _lastSeconds = nowSeconds;
        _initialized = true;
    }
}

/// <summary>Fixed weapon ids keep event payloads bounded and version-stable.</summary>
public static class CombatWeaponCodec
{
    private static readonly string[] Ids =
    {
        "",
        "rattle_mg",
        "problem_rpg",
        "side_flak",
        "pinball_gl",
        "magnet_harpoon",
        "emp_horn",
        "oil_slick",
        "emp_shunt"
    };

    public static int Count => Ids.Length;

    public static byte CodeOf(string weaponId)
    {
        if (string.IsNullOrEmpty(weaponId))
            return 0;
        for (int i = 1; i < Ids.Length; i++)
        {
            if (string.Equals(Ids[i], weaponId, StringComparison.Ordinal))
                return (byte)i;
        }
        return 0;
    }

    public static string IdOf(byte code) => code < Ids.Length ? Ids[code] : string.Empty;
}

public enum CombatEventKind : byte
{
    None = 0,
    Stance = 1,
    Ammo = 2,
    Shot = 3,
    Blast = 4,
    DriverHealth = 5,
    Gadget = 6,
    DriverMove = 7
}

/// <summary>
/// One server-authored combat event. Reused fields keep the contract small:
/// stance events use X/Y/Z as the driver pose, shot events use X/Y/Z as muzzle and
/// Aim as the aim point, ammo events use ValueA/ValueB as magazine/reserve.
/// </summary>
public readonly struct CombatEventPacket
{
    public const byte CurrentVersion = 1;
    public const int EncodedBytes = 44;
    public const int MaxBytes = 44;

    public CombatEventKind Kind { get; init; }
    public int PeerId { get; init; }
    /// <summary>Stance generation, shot id, or driver-move sequence depending on Kind.</summary>
    public int Sequence { get; init; }
    public int ValueA { get; init; }
    public int ValueB { get; init; }
    public byte WeaponCode { get; init; }
    public byte Flags { get; init; }
    public float X { get; init; }
    public float Y { get; init; }
    public float Z { get; init; }
    public float AimX { get; init; }
    public float AimY { get; init; }
    public float AimZ { get; init; }

    public CombatStance Stance => (CombatStance)Math.Clamp(ValueA, 0, (int)CombatStance.KnockedDown);
    public bool FlagBit(int bit) => (Flags & (1 << bit)) != 0;

    public byte[] Encode()
    {
        byte[] bytes = new byte[EncodedBytes];
        bytes[0] = CurrentVersion;
        bytes[1] = (byte)Kind;
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(2, 4), PeerId);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(6, 4), Sequence);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(10, 4), ValueA);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(14, 4), ValueB);
        bytes[18] = WeaponCode;
        bytes[19] = Flags;
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(20, 4), FiniteOrZero(X));
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(24, 4), FiniteOrZero(Y));
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(28, 4), FiniteOrZero(Z));
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(32, 4), FiniteOrZero(AimX));
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(36, 4), FiniteOrZero(AimY));
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(40, 4), FiniteOrZero(AimZ));
        return bytes;
    }

    public static bool TryDecode(byte[] data, out CombatEventPacket packet)
    {
        packet = default;
        if (data == null || data.Length != EncodedBytes || data[0] != CurrentVersion)
            return false;
        var kind = (CombatEventKind)data[1];
        if (kind is < CombatEventKind.Stance or > CombatEventKind.DriverMove)
            return false;

        int peerId = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(2, 4));
        if (peerId < 0)
            return false;
        int sequence = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(6, 4));
        int valueA = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(10, 4));
        int valueB = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(14, 4));
        var packetValue = new CombatEventPacket
        {
            Kind = kind,
            PeerId = peerId,
            Sequence = sequence,
            ValueA = valueA,
            ValueB = valueB,
            WeaponCode = data[18],
            Flags = data[19],
            X = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(20, 4)),
            Y = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(24, 4)),
            Z = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(28, 4)),
            AimX = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(32, 4)),
            AimY = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(36, 4)),
            AimZ = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(40, 4))
        };
        if (!IsFinite(packetValue.X) || !IsFinite(packetValue.Y) || !IsFinite(packetValue.Z)
            || !IsFinite(packetValue.AimX) || !IsFinite(packetValue.AimY) || !IsFinite(packetValue.AimZ))
            return false;
        if (kind == CombatEventKind.Gadget && !IsValidGadgetPayload(packetValue.X, packetValue.Y, packetValue.Z, packetValue.AimX))
            return false;
        packet = packetValue;
        return true;
    }

    private static float FiniteOrZero(float value) => float.IsFinite(value) ? value : 0.0f;

    private static bool IsFinite(float value)
        => float.IsFinite(value) && MathF.Abs(value) < 1_000_000.0f;

    public static CombatEventPacket StanceEvent(int peerId, int generation, CombatStance stance, bool driverActive, float yaw, float x = 0, float y = 0, float z = 0)
        => new()
        {
            Kind = CombatEventKind.Stance,
            PeerId = peerId,
            Sequence = generation,
            ValueA = (int)stance,
            Flags = (byte)(driverActive ? 1 : 0),
            X = x,
            Y = y,
            Z = z,
            AimX = yaw
        };

    public static CombatEventPacket AmmoEvent(int peerId, int magazine, int reserve, byte weaponCode)
        => new()
        {
            Kind = CombatEventKind.Ammo,
            PeerId = peerId,
            ValueA = magazine,
            ValueB = reserve,
            WeaponCode = weaponCode
        };

    public static CombatEventPacket DriverHealthEvent(int peerId, int health, bool knockedDown)
        => new()
        {
            Kind = CombatEventKind.DriverHealth,
            PeerId = peerId,
            ValueA = health,
            Flags = (byte)(knockedDown ? 1 : 0)
        };

    public static CombatEventPacket DriverMoveEvent(int peerId, int sequence, float x, float y, float z, float yaw)
        => new()
        {
            Kind = CombatEventKind.DriverMove,
            PeerId = peerId,
            Sequence = sequence,
            X = x,
            Y = y,
            Z = z,
            AimX = yaw
        };

    /// <summary>
    /// Gadget event. For deployables (oil slick) X/Y/Z carry the authoritative spawn
    /// origin and AimX carries radius; non-deployables leave them at zero.
    /// </summary>
    public static CombatEventPacket GadgetEvent(int peerId, string weaponId, bool fired, float originX = 0.0f, float originY = 0.0f, float originZ = 0.0f, float radius = 0.0f)
    {
        bool hasOrigin = radius > 0.0f;
        return new()
        {
            Kind = CombatEventKind.Gadget,
            PeerId = peerId,
            ValueA = fired ? 1 : 0,
            WeaponCode = CombatWeaponCodec.CodeOf(weaponId),
            Flags = (byte)(hasOrigin ? 1 : 0),
            X = hasOrigin ? originX : 0.0f,
            Y = hasOrigin ? originY : 0.0f,
            Z = hasOrigin ? originZ : 0.0f,
            AimX = hasOrigin ? radius : 0.0f
        };
    }

    public static bool IsValidGadgetPayload(float x, float y, float z, float radius)
    {
        if (!IsFinite(x) || !IsFinite(y) || !IsFinite(z) || !IsFinite(radius))
            return false;
        if (radius < 0.0f || radius > 64.0f)
            return false;
        // Origin must be within a sensible world bound when a radius is carried.
        if (radius > 0.0f && (MathF.Abs(x) > 100000.0f || MathF.Abs(y) > 10000.0f || MathF.Abs(z) > 100000.0f))
            return false;
        return true;
    }
}

/// <summary>One sparse breakable-stage delta shared by deltas and snapshots.</summary>
public readonly struct CombatBreakEntry
{
    public const int EncodedBytes = 10;

    /// <summary>0 is the DestructibleWorld prop namespace; higher ids are routed to external sinks.</summary>
    public int ReceiverId { get; init; }
    public int Index { get; init; }
    public int Stage { get; init; }
    public bool Broken { get; init; }
    public int HealthBucket { get; init; }
    public ushort Revision { get; init; }
}

/// <summary>Batched sparse break state. Every payload is bounded by <see cref="MaxEntries"/>.</summary>
public static class CombatBreakCodec
{
    public const byte CurrentVersion = 1;
    public const int MaxEntries = 32;
    public const int HeaderBytes = 5;
    public const int MaxBytes = HeaderBytes + MaxEntries * CombatBreakEntry.EncodedBytes;

    public static byte[] EncodeBatch(IReadOnlyList<CombatBreakEntry> entries, int startIndex = 0)
    {
        int count = 0;
        if (entries != null)
            count = Math.Clamp(entries.Count - startIndex, 0, MaxEntries);
        byte[] bytes = new byte[HeaderBytes + count * CombatBreakEntry.EncodedBytes];
        bytes[0] = CurrentVersion;
        bytes[1] = (byte)count;
        bytes[2] = 0;
        bytes[3] = 0;
        bytes[4] = 0;
        for (int i = 0; i < count; i++)
        {
            CombatBreakEntry entry = entries![startIndex + i];
            int offset = HeaderBytes + i * CombatBreakEntry.EncodedBytes;
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(offset, 2), (ushort)Math.Clamp(entry.ReceiverId, 0, ushort.MaxValue));
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(offset + 2, 2), (ushort)Math.Clamp(entry.Index, 0, ushort.MaxValue));
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(offset + 4, 2), entry.Revision);
            bytes[offset + 6] = (byte)Math.Clamp(entry.Stage, 0, 255);
            bytes[offset + 7] = (byte)(entry.Broken ? 1 : 0);
            bytes[offset + 8] = (byte)Math.Clamp(entry.HealthBucket, 0, 255);
            bytes[offset + 9] = 0;
        }
        return bytes;
    }

    public static bool TryDecodeBatch(byte[] data, List<CombatBreakEntry> into)
    {
        if (data == null || into == null || data.Length < HeaderBytes || data[0] != CurrentVersion)
            return false;
        int count = data[1];
        if (count > MaxEntries || data.Length != HeaderBytes + count * CombatBreakEntry.EncodedBytes)
            return false;
        for (int i = 0; i < count; i++)
        {
            int offset = HeaderBytes + i * CombatBreakEntry.EncodedBytes;
            into.Add(new CombatBreakEntry
            {
                ReceiverId = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset, 2)),
                Index = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset + 2, 2)),
                Revision = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset + 4, 2)),
                Stage = data[offset + 6],
                Broken = data[offset + 7] != 0,
                HealthBucket = data[offset + 8]
            });
        }
        return true;
    }
}

/// <summary>
/// Client-side revision ledger. A delta is applied at most once and an older
/// revision never overwrites a newer stage, so duplicate reliable delivery and
/// late snapshots are idempotent.
/// </summary>
public sealed class CombatBreakLedger
{
    private readonly Dictionary<int, ushort> _revisions = new();

    public int Count => _revisions.Count;

    public bool TryApply(in CombatBreakEntry entry, out bool isNew)
    {
        int key = Key(entry.ReceiverId, entry.Index);
        isNew = false;
        if (_revisions.TryGetValue(key, out ushort known) && !IsNewer(entry.Revision, known))
            return false;
        _revisions[key] = entry.Revision;
        isNew = true;
        return true;
    }

    public bool IsKnown(int receiverId, int index) => _revisions.ContainsKey(Key(receiverId, index));

    public ushort KnownRevision(int receiverId, int index)
        => _revisions.TryGetValue(Key(receiverId, index), out ushort revision) ? revision : (ushort)0;

    public void Reset() => _revisions.Clear();

    public static bool IsNewer(ushort candidate, ushort previous)
    {
        if (candidate == previous)
            return false;
        return (ushort)(candidate - previous) < 0x8000;
    }

    private static int Key(int receiverId, int index) => (receiverId & 0xFFFF) << 16 | (index & 0xFFFF);
}

/// <summary>Clamps for every replicated resource; clients can never show a negative pool.</summary>
public static class CombatStateClamp
{
    public static int Magazine(int value, int capacity) => Math.Clamp(value, 0, Math.Max(0, capacity));

    public static int Reserve(int value) => Math.Max(0, value);

    public static int Health(int value, int maxHealth) => Math.Clamp(value, 0, Math.Max(0, maxHealth));

    public static int HealthBucket(int health, int maxHealth)
    {
        if (maxHealth <= 0)
            return 0;
        return Math.Clamp((int)MathF.Round(Math.Clamp(health, 0, maxHealth) / (float)maxHealth * 255.0f), 0, 255);
    }

    public static int HealthFromBucket(int bucket, int maxHealth)
        => Math.Clamp((int)MathF.Round(Math.Clamp(bucket, 0, 255) / 255.0f * Math.Max(0, maxHealth)), 0, Math.Max(0, maxHealth));
}
