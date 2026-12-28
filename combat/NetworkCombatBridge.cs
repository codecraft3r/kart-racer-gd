using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Server-authoritative combat bridge for live multiplayer sessions.
///
/// Solo/offline never creates this node. When a real (non-offline) peer exists the
/// CombatDirector adds one bridge, and it becomes the only route for handheld
/// combat intent: owning clients send bounded, sequenced requests; the server
/// validates authority/ownership/rate/size and resolves them through the same
/// CombatDirector/WeaponRules/StanceController path used offline. The server then
/// broadcasts bounded events for stance, ammo, shots, blasts, driver health and
/// sparse destruction deltas. Clients apply them to presentation only and never
/// run damage or consume ammo from a remote event.
/// </summary>
public partial class NetworkCombatBridge : Node
{
    public const int MaxIntentBytes = CombatIntentPacket.MaxBytes;
    public const int MaxEventBytes = CombatEventPacket.MaxBytes;
    public const int MaxBreakBytes = CombatBreakCodec.MaxBytes;
    public const float IntentRatePerSecond = 30.0f;
    public const int IntentBurst = 15;
    public const float AimRatePerSecond = 30.0f;
    public const int AimBurst = 10;
    public const float DriverMoveHz = 10.0f;
    public const float AmmoSendHz = 20.0f;
    public const int MaxBreakEntriesPerTick = 16;
    public const int TracerCapacity = 32;

    private sealed class PeerChannel
    {
        public int PeerId;
        public CombatSequenceWindow IntentWindow;
        public CombatSequenceWindow IntentUnreliableWindow;
        public CombatSequenceWindow AimWindow;
        public CombatRateLimiter IntentLimiter = new(IntentRatePerSecond, IntentBurst);
        public CombatRateLimiter AimLimiter = new(AimRatePerSecond, AimBurst);
        public int WeaponGeneration;
        public float AimYaw;
        public float AimPitch;
        public int AcceptedIntents;
        public int RejectedIntents;
        public int LastMagazine = -1;
        public int LastReserve = -1;
        public float AmmoAccumulator;
        public float DriverAccumulator;
        public int DriverSequence;
    }

    private CombatDirector _director;
    private GameManager _game;
    private readonly Dictionary<int, PeerChannel> _channels = new();
    private readonly List<CombatBreakEntry> _pendingBreaks = new();
    private readonly List<CombatBreakEntry> _decodeScratch = new();
    private readonly List<CombatBreakEntry> _deferredBreaks = new();
    private readonly CombatBreakLedger _breakLedger = new();
    private readonly Dictionary<int, int> _shotOwners = new();
    private readonly Queue<int> _shotOwnerOrder = new();

    private int _localIntentSequence;
    private int _localAimSequence;
    private int _localWeaponGeneration;
    private float _localAimYaw;
    private float _localAimPitch;
    private float _clock;
    private ushort _breakRevision;
    private bool _boundDestructibles;
    private bool _requestedInitialSnapshot;

    private MultiMeshInstance3D _tracerBatch;
    private MultiMesh _tracerMultiMesh;
    private readonly float[] _tracerExpiry = new float[TracerCapacity];
    private int _tracerIndex;
    private bool _tracersActive;

    public bool IsLive => HasLiveNetworkPeer(this);
    public bool IsNetworkAuthority => !IsLive || Multiplayer.IsServer();
    public int RejectedIntentCount { get; private set; }
    public int AcceptedIntentCount { get; private set; }
    public int SentBreakDeltaCount { get; private set; }
    public int AppliedBreakDeltaCount { get; private set; }
    public int PendingBreakCount => _pendingBreaks.Count;

    /// <summary>Generic sink for future non-prop breakables (city buildings).</summary>
    public event Action<int, int, int, int> ExternalStageDeltaApplied;

    public override void _Ready()
    {
        SetMultiplayerAuthority(1);
        Name = "NetworkCombatBridge";
    }

    public override void _ExitTree()
    {
        if (_boundDestructibles && _director?.Destructibles != null
            && GodotObject.IsInstanceValid(_director.Destructibles))
        {
            _director.Destructibles.PropStateChanged -= OnPropStateChanged;
        }
        _boundDestructibles = false;
        _director = null;
        _game = null;
        _channels.Clear();
        _pendingBreaks.Clear();
        _breakLedger.Reset();
        _tracerBatch = null;
        _tracerMultiMesh = null;
    }

    public void Initialize(CombatDirector director, GameManager game)
    {
        _director = director;
        _game = game;
        _clock = 0.0f;
        if (IsLive && !Multiplayer.IsServer() && !_requestedInitialSnapshot)
        {
            _requestedInitialSnapshot = true;
            CallDeferred(nameof(RequestCombatSnapshotDeferred));
        }
    }

    private void RequestCombatSnapshotDeferred()
    {
        if (!IsInsideTree() || !IsLive || Multiplayer.IsServer())
            return;
        RpcId(1, nameof(RequestCombatSnapshotRpc));
    }

    /// <summary>True only for a real, connected, non-offline transport. Solo keeps the old path.</summary>
    public static bool HasLiveNetworkPeer(Node node)
    {
        if (node == null)
            return false;
        MultiplayerApi api = node.Multiplayer;
        if (api == null || !api.HasMultiplayerPeer() || api.MultiplayerPeer is OfflineMultiplayerPeer)
            return false;
        return api.MultiplayerPeer.GetConnectionStatus() == MultiplayerPeer.ConnectionStatus.Connected;
    }

    // --- local intent submission -------------------------------------------

    public void SetLocalAim(float yaw, float pitch)
    {
        if (!float.IsFinite(yaw) || !float.IsFinite(pitch))
            return;
        _localAimYaw = yaw;
        _localAimPitch = Math.Clamp(pitch, -CombatAngle.PitchLimit, CombatAngle.PitchLimit);
    }

    public void SetLocalWeaponGeneration(int generation)
    {
        _localWeaponGeneration = Math.Max(0, generation);
    }

    /// <summary>
    /// Sends one reliable intent from the owning client. Returns false offline or on
    /// the server, where the local path already owns the action.
    /// </summary>
    public bool SubmitLocalIntent(CombatIntentKind kind, float moveX = 0.0f, float moveY = 0.0f)
    {
        if (!IsLive || Multiplayer.IsServer() || kind == CombatIntentKind.None)
            return false;

        var packet = new CombatIntentPacket
        {
            Kind = kind,
            Sequence = ++_localIntentSequence,
            WeaponGeneration = _localWeaponGeneration,
            AimYaw = _localAimYaw,
            AimPitch = _localAimPitch,
            MoveX = moveX,
            MoveY = moveY
        };
        byte[] payload = packet.Encode();
        if (CombatIntentPacket.IsUnreliable(kind))
            RpcId(1, nameof(SubmitIntentUnreliableRpc), payload);
        else
            RpcId(1, nameof(SubmitIntentRpc), payload);
        return true;
    }

    /// <summary>Lightweight aim state; callers throttle to 30 Hz.</summary>
    public bool SubmitLocalAim()
    {
        if (!IsLive || Multiplayer.IsServer())
            return false;
        var packet = new CombatIntentPacket
        {
            Kind = CombatIntentKind.AimState,
            Sequence = ++_localAimSequence,
            WeaponGeneration = _localWeaponGeneration,
            AimYaw = _localAimYaw,
            AimPitch = _localAimPitch
        };
        RpcId(1, nameof(SubmitAimRpc), packet.Encode());
        return true;
    }

    // --- client requests ----------------------------------------------------

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void SubmitIntentRpc(byte[] payload)
    {
        if (!Multiplayer.IsServer())
            return;
        int sender = Multiplayer.GetRemoteSenderId();
        HandleServerIntent(sender, payload, unreliable: false);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Unreliable)]
    private void SubmitIntentUnreliableRpc(byte[] payload)
    {
        if (!Multiplayer.IsServer())
            return;
        int sender = Multiplayer.GetRemoteSenderId();
        HandleServerIntent(sender, payload, unreliable: true);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Unreliable)]
    private void SubmitAimRpc(byte[] payload)
    {
        if (!Multiplayer.IsServer())
            return;
        int sender = Multiplayer.GetRemoteSenderId();
        if (!CombatIntentValidator.IsPayloadWithinLimit(payload?.Length ?? 0, MaxIntentBytes))
            return;
        if (!CombatIntentPacket.TryDecode(payload, out CombatIntentPacket packet) || packet.Kind != CombatIntentKind.AimState)
            return;
        if (!CombatIntentValidator.IsAimValid(packet.AimYaw, packet.AimPitch))
            return;

        PeerChannel channel = GetChannel(sender);
        if (channel == null || !channel.AimLimiter.TryConsume(_clock) || !channel.AimWindow.TryAccept(packet.Sequence))
            return;
        channel.AimYaw = packet.AimYaw;
        channel.AimPitch = packet.AimPitch;
        _director?.ApplyServerAim(sender, packet.AimYaw, packet.AimPitch);
    }

    private void HandleServerIntent(int sender, byte[] payload, bool unreliable)
    {
        if (!Multiplayer.IsServer() || sender <= 0)
            return;
        if (!CombatIntentValidator.IsPayloadWithinLimit(payload?.Length ?? 0, MaxIntentBytes))
            return;
        if (!CombatIntentPacket.TryDecode(payload, out CombatIntentPacket packet))
            return;
        if (CombatIntentPacket.IsUnreliable(packet.Kind) != unreliable)
            return;

        Kart kart = _game?.GetKart(sender);
        bool kartExists = kart != null && GodotObject.IsInstanceValid(kart);
        if (!CombatIntentValidator.CanAcceptIntent(true, sender, kartExists, kartExists ? kart.OwnerPeerId : -1))
        {
            RejectedIntentCount++;
            return;
        }

        PeerChannel channel = GetChannel(sender);
        if (channel == null)
            return;
        if (!CombatIntentValidator.IsWeaponGenerationCurrent(packet.WeaponGeneration, channel.WeaponGeneration))
        {
            channel.RejectedIntents++;
            RejectedIntentCount++;
            return;
        }
        if (!channel.IntentLimiter.TryConsume(_clock)
            || !(unreliable ? channel.IntentUnreliableWindow : channel.IntentWindow).TryAccept(packet.Sequence))
        {
            channel.RejectedIntents++;
            RejectedIntentCount++;
            return;
        }

        channel.AimYaw = packet.AimYaw;
        channel.AimPitch = packet.AimPitch;
        channel.AcceptedIntents++;
        AcceptedIntentCount++;
        _director?.ApplyServerIntent(sender, packet);
    }

    private PeerChannel GetChannel(int peerId)
    {
        if (_channels.TryGetValue(peerId, out PeerChannel channel))
            return channel;
        if (_game?.GetKart(peerId) == null)
            return null;
        channel = new PeerChannel
        {
            PeerId = peerId,
            IntentWindow = default,
            IntentUnreliableWindow = default,
            AimWindow = default
        };
        channel.IntentLimiter.Reset(_clock);
        channel.AimLimiter.Reset(_clock);
        _channels[peerId] = channel;
        return channel;
    }

    public void ForgetPeer(int peerId)
    {
        _channels.Remove(peerId);
        _director?.ForgetPeerCombat(peerId);
    }

    public void ResetNetworkState()
    {
        _channels.Clear();
        _requestedInitialSnapshot = false;
        RejectedIntentCount = 0;
        AcceptedIntentCount = 0;
        SentBreakDeltaCount = 0;
        AppliedBreakDeltaCount = 0;
        // The server keeps revisions monotonic across rounds; clients clear their
        // replica ledger and pending entries before a fresh snapshot.
        if (!Multiplayer.IsServer())
        {
            _pendingBreaks.Clear();
            _deferredBreaks.Clear();
            _breakLedger.Reset();
        }
    }

    // --- server-authored events --------------------------------------------

    public void BroadcastStance(int peerId, int generation, CombatStance stance, bool driverActive, float yaw, Vector3 driverPosition)
    {
        if (!Multiplayer.IsServer())
            return;
        CombatEventPacket packet = CombatEventPacket.StanceEvent(peerId, generation, stance, driverActive, yaw,
            driverPosition.X, driverPosition.Y, driverPosition.Z);
        SendEvent(packet, reliable: true);
    }

    public void BroadcastDriverMove(int peerId, int sequence, Vector3 position, float yaw)
    {
        if (!Multiplayer.IsServer())
            return;
        SendEvent(CombatEventPacket.DriverMoveEvent(peerId, sequence, position.X, position.Y, position.Z, yaw), reliable: false);
    }

    public void BroadcastDriverHealth(int peerId, int health, bool knockedDown)
    {
        if (!Multiplayer.IsServer())
            return;
        SendEvent(CombatEventPacket.DriverHealthEvent(peerId, health, knockedDown), reliable: true);
    }

    public void BroadcastAmmo(int peerId, int magazine, int reserve, string weaponId)
    {
        if (!Multiplayer.IsServer())
            return;
        PeerChannel channel = GetChannel(peerId);
        if (channel == null)
            return;
        int clampedMagazine = CombatStateClamp.Magazine(magazine, GetMagazineCapacity(weaponId));
        int clampedReserve = CombatStateClamp.Reserve(reserve);
        if (channel.LastMagazine == clampedMagazine && channel.LastReserve == clampedReserve)
            return;
        channel.LastMagazine = clampedMagazine;
        channel.LastReserve = clampedReserve;
        SendEvent(CombatEventPacket.AmmoEvent(peerId, clampedMagazine, clampedReserve, CombatWeaponCodec.CodeOf(weaponId)), reliable: true);
    }

    public void BroadcastShot(int peerId, int shotId, string weaponId, Vector3 muzzle, Vector3 aimPoint, byte fireMode = 0)
    {
        if (!Multiplayer.IsServer())
            return;
        RememberShotOwner(shotId, peerId);
        var packet = new CombatEventPacket
        {
            Kind = CombatEventKind.Shot,
            PeerId = peerId,
            Sequence = shotId,
            WeaponCode = CombatWeaponCodec.CodeOf(weaponId),
            Flags = (byte)((fireMode & 0x7) << 1),
            X = muzzle.X,
            Y = muzzle.Y,
            Z = muzzle.Z,
            AimX = aimPoint.X,
            AimY = aimPoint.Y,
            AimZ = aimPoint.Z
        };
        SendEvent(packet, reliable: false);
    }

    public void BroadcastBlast(int peerId, int shotId, string weaponId, Vector3 origin, int rootsApplied, int totalDamage)
    {
        if (!Multiplayer.IsServer())
            return;
        var packet = new CombatEventPacket
        {
            Kind = CombatEventKind.Blast,
            PeerId = peerId,
            Sequence = shotId,
            ValueA = rootsApplied,
            ValueB = totalDamage,
            WeaponCode = CombatWeaponCodec.CodeOf(weaponId),
            X = origin.X,
            Y = origin.Y,
            Z = origin.Z
        };
        SendEvent(packet, reliable: false);
    }

    public void BroadcastGadget(int peerId, string weaponId, bool fired, Vector3 origin = default, float radius = 0.0f)
    {
        if (!Multiplayer.IsServer())
            return;
        CombatEventPacket packet = CombatEventPacket.GadgetEvent(peerId, weaponId, fired, origin.X, origin.Y, origin.Z, radius);
        SendEvent(packet, reliable: true);
    }

    private void RememberShotOwner(int shotId, int peerId)
    {
        if (shotId <= 0)
            return;
        if (!_shotOwners.ContainsKey(shotId))
            _shotOwnerOrder.Enqueue(shotId);
        _shotOwners[shotId] = peerId;
        while (_shotOwners.Count > 512 && _shotOwnerOrder.Count > 0)
            _shotOwners.Remove(_shotOwnerOrder.Dequeue());
    }

    public int SourcePeerForShot(int shotId)
        => _shotOwners.TryGetValue(shotId, out int peerId) ? peerId : 0;

    private void SendEvent(in CombatEventPacket packet, bool reliable)
    {
        if (_game == null)
            return;
        byte[] payload = packet.Encode();
        if (payload.Length > MaxEventBytes)
            return;
        if (reliable)
            _game.SendToDrivers(this, nameof(CombatEventRpc), payload);
        else
            _game.SendToDrivers(this, nameof(CombatEventUnreliableRpc), payload);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void CombatEventRpc(byte[] payload)
    {
        if (Multiplayer.IsServer())
            return;
        if (payload == null || payload.Length > MaxEventBytes || !CombatEventPacket.TryDecode(payload, out CombatEventPacket packet))
            return;
        _director?.ApplyReplicatedEvent(packet);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Unreliable)]
    private void CombatEventUnreliableRpc(byte[] payload)
    {
        if (Multiplayer.IsServer())
            return;
        if (payload == null || payload.Length > MaxEventBytes || !CombatEventPacket.TryDecode(payload, out CombatEventPacket packet))
            return;
        if (packet.Kind is CombatEventKind.Shot or CombatEventKind.Blast or CombatEventKind.DriverMove)
            _director?.ApplyReplicatedEvent(packet);
    }

    // --- destruction replication -------------------------------------------

    public void BindDestructibles()
    {
        DestructibleWorld world = _director?.Destructibles;
        if (world == null || !GodotObject.IsInstanceValid(world) || _boundDestructibles)
            return;
        world.PropStateChanged += OnPropStateChanged;
        _boundDestructibles = true;
    }

    private void OnPropStateChanged(DestructibleProp prop)
    {
        if (!IsNetworkAuthority || prop == null)
            return;
        int index = _director?.Destructibles?.IndexOfProp(prop) ?? -1;
        if (index < 0)
            return;
        QueueBreakEntry(new CombatBreakEntry
        {
            ReceiverId = 0,
            Index = index,
            Stage = prop.Stage,
            Broken = prop.IsBroken,
            HealthBucket = CombatStateClamp.HealthBucket(prop.Health, prop.MaxHealth),
            Revision = ++_breakRevision
        });
    }

    /// <summary>Routes a future building/chunk receiver delta into the same sparse stream.</summary>
    public void RouteExternalStageDelta(int receiverId, int partIndex, int stage, int healthBucket)
    {
        if (!IsNetworkAuthority || receiverId <= 0)
            return;
        QueueBreakEntry(new CombatBreakEntry
        {
            ReceiverId = receiverId,
            Index = partIndex,
            Stage = Math.Max(0, stage),
            Broken = healthBucket <= 0,
            HealthBucket = Math.Clamp(healthBucket, 0, 255),
            Revision = ++_breakRevision
        });
    }

    /// <summary>Test hook: delivers the same callback used by BreakDeltaRpc to a local binding.</summary>
    public void InvokeExternalStageDeltaForTest(int receiverId, int index, int stage, int healthBucket)
        => ExternalStageDeltaApplied?.Invoke(receiverId, index, stage, healthBucket);

    private void QueueBreakEntry(in CombatBreakEntry entry)
    {
        if (_pendingBreaks.Count >= 256)
            _pendingBreaks.RemoveAt(0);
        _pendingBreaks.Add(entry);
    }

    private void FlushBreakDeltas()
    {
        if (!Multiplayer.IsServer() || _pendingBreaks.Count == 0)
            return;
        _decodeScratch.Clear();
        int count = Math.Min(MaxBreakEntriesPerTick, _pendingBreaks.Count);
        for (int i = 0; i < count; i++)
            _decodeScratch.Add(_pendingBreaks[i]);
        _pendingBreaks.RemoveRange(0, count);
        if (_decodeScratch.Count == 0)
            return;
        byte[] payload = CombatBreakCodec.EncodeBatch(_decodeScratch);
        if (payload.Length > MaxBreakBytes)
            return;
        _game?.SendToDrivers(this, nameof(BreakDeltaRpc), payload);
        SentBreakDeltaCount += _decodeScratch.Count;
    }

    public void SendBreakSnapshotTo(int peerId)
    {
        if (!Multiplayer.IsServer() || _game == null || peerId <= 1 || !_game.IsReadyPeer(peerId))
            return;
        DestructibleWorld world = _director?.Destructibles;
        if (world == null || !GodotObject.IsInstanceValid(world))
            return;

        var entries = new List<CombatBreakEntry>(CombatBreakCodec.MaxEntries);
        for (int i = 0; i < world.RegisteredPropCount; i++)
        {
            DestructibleProp prop = world.GetRegisteredProp(i);
            if (prop == null || !GodotObject.IsInstanceValid(prop))
                continue;
            entries.Add(new CombatBreakEntry
            {
                ReceiverId = 0,
                Index = i,
                Stage = prop.Stage,
                Broken = prop.IsBroken,
                HealthBucket = CombatStateClamp.HealthBucket(prop.Health, prop.MaxHealth),
                Revision = _breakRevision
            });
            if (entries.Count == CombatBreakCodec.MaxEntries)
            {
                RpcId(peerId, nameof(BreakSnapshotRpc), CombatBreakCodec.EncodeBatch(entries));
                entries.Clear();
            }
        }
        if (entries.Count > 0)
            RpcId(peerId, nameof(BreakSnapshotRpc), CombatBreakCodec.EncodeBatch(entries));
    }

    /// <summary>Sends sparse snapshot entries for an external receiver namespace (e.g. city blocks).</summary>
    public void SendExternalBreakSnapshotTo(int peerId, List<CombatBreakEntry> entries)
    {
        if (!Multiplayer.IsServer() || _game == null || peerId <= 1 || !_game.IsReadyPeer(peerId) || entries == null)
            return;
        var stamped = new List<CombatBreakEntry>(CombatBreakCodec.MaxEntries);
        for (int start = 0; start < entries.Count; start += CombatBreakCodec.MaxEntries)
        {
            stamped.Clear();
            int end = Math.Min(entries.Count, start + CombatBreakCodec.MaxEntries);
            for (int i = start; i < end; i++)
            {
                CombatBreakEntry entry = entries[i];
                stamped.Add(new CombatBreakEntry
                {
                    ReceiverId = entry.ReceiverId,
                    Index = entry.Index,
                    Stage = entry.Stage,
                    Broken = entry.Broken,
                    HealthBucket = entry.HealthBucket,
                    Revision = ++_breakRevision
                });
            }
            byte[] payload = CombatBreakCodec.EncodeBatch(stamped);
            if (payload.Length > MaxBreakBytes) continue;
            RpcId(peerId, nameof(BreakSnapshotRpc), payload);
        }
    }

    public void SendCombatSnapshotTo(int peerId)
    {
        if (!Multiplayer.IsServer() || peerId <= 1)
            return;
        _director?.SendPeerCombatSnapshotTo(peerId);
        SendBreakSnapshotTo(peerId);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RequestCombatSnapshotRpc()
    {
        if (!Multiplayer.IsServer())
            return;
        int sender = Multiplayer.GetRemoteSenderId();
        if (sender <= 1 || !_game.IsReadyPeer(sender))
            return;
        SendCombatSnapshotTo(sender);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void BreakDeltaRpc(byte[] payload)
    {
        if (Multiplayer.IsServer())
            return;
        ApplyBreakPayload(payload);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void BreakSnapshotRpc(byte[] payload)
    {
        if (Multiplayer.IsServer())
            return;
        ApplyBreakPayload(payload);
    }

    private void ApplyBreakPayload(byte[] payload)
    {
        if (payload == null || payload.Length > MaxBreakBytes)
            return;
        _decodeScratch.Clear();
        if (!CombatBreakCodec.TryDecodeBatch(payload, _decodeScratch))
            return;
        for (int i = 0; i < _decodeScratch.Count; i++)
        {
            CombatBreakEntry entry = _decodeScratch[i];
            if (entry.ReceiverId == 0)
            {
                if (_director == null || !_director.ApplyReplicatedBreak(entry.Index, entry.Stage, entry.Broken, entry.HealthBucket))
                {
                    AddDeferredBreak(entry);
                    continue;
                }
            }
            else
            {
                ExternalStageDeltaApplied?.Invoke(entry.ReceiverId, entry.Index, entry.Stage, entry.HealthBucket);
            }
            _breakLedger.TryApply(in entry, out _);
            AppliedBreakDeltaCount++;
        }
    }

    private void AddDeferredBreak(in CombatBreakEntry entry)
    {
        for (int i = 0; i < _deferredBreaks.Count; i++)
        {
            CombatBreakEntry existing = _deferredBreaks[i];
            if (existing.ReceiverId != entry.ReceiverId || existing.Index != entry.Index)
                continue;
            if (CombatBreakLedger.IsNewer(entry.Revision, existing.Revision))
                _deferredBreaks[i] = entry;
            return;
        }
        if (_deferredBreaks.Count < 256)
            _deferredBreaks.Add(entry);
    }

    private void RetryDeferredBreaks()
    {
        if (_deferredBreaks.Count == 0 || _director == null)
            return;
        for (int i = _deferredBreaks.Count - 1; i >= 0; i--)
        {
            CombatBreakEntry entry = _deferredBreaks[i];
            if (!_director.ApplyReplicatedBreak(entry.Index, entry.Stage, entry.Broken, entry.HealthBucket))
                continue;
            _breakLedger.TryApply(in entry, out _);
            AppliedBreakDeltaCount++;
            _deferredBreaks.RemoveAt(i);
        }
    }

    // --- per-tick bridge work ----------------------------------------------

    public override void _PhysicsProcess(double delta)
    {
        if (_director == null || !IsLive)
            return;
        float dt = (float)delta;
        _clock += dt;
        BindDestructibles();
        if (Multiplayer.IsServer())
        {
            FlushBreakDeltas();
            _director.TickNetworkServerPeers(dt, _clock);
        }
        else
        {
            RetryDeferredBreaks();
            _director.TickNetworkClientPeers(dt);
        }
        TickTracers(dt);
    }

    /// <summary>Server-side coalesced ammo/driver-move cadence for one peer.</summary>
    internal void TickPeerBroadcast(int peerId, int magazine, int reserve, string weaponId,
        Vector3 driverPosition, float driverYaw, bool driverActive, float dt)
    {
        PeerChannel channel = GetChannel(peerId);
        if (channel == null)
            return;
        channel.AmmoAccumulator += dt;
        if (channel.AmmoAccumulator >= 1.0f / AmmoSendHz)
        {
            channel.AmmoAccumulator = 0.0f;
            BroadcastAmmo(peerId, magazine, reserve, weaponId);
        }

        if (!driverActive)
            return;
        channel.DriverAccumulator += dt;
        if (channel.DriverAccumulator < 1.0f / DriverMoveHz)
            return;
        channel.DriverAccumulator = 0.0f;
        BroadcastDriverMove(peerId, ++channel.DriverSequence, driverPosition, driverYaw);
    }

    internal void SetPeerWeaponGeneration(int peerId, int generation)
    {
        PeerChannel channel = GetChannel(peerId);
        if (channel != null)
            channel.WeaponGeneration = Math.Max(0, generation);
    }

    /// <summary>Driver-move events actually sent to one peer (0 until the first send).</summary>
    public int GetPeerDriverSequence(int peerId)
        => _channels.TryGetValue(peerId, out PeerChannel channel) ? channel.DriverSequence : -1;

    /// <summary>Targeted event send used by late-join snapshots.</summary>
    public void SendEventTo(int peerId, in CombatEventPacket packet, bool reliable)
    {
        if (!Multiplayer.IsServer() || peerId <= 1 || _game?.IsReadyPeer(peerId) != true)
            return;
        byte[] payload = packet.Encode();
        if (payload.Length > MaxEventBytes)
            return;
        if (reliable)
            RpcId(peerId, nameof(CombatEventRpc), payload);
        else
            RpcId(peerId, nameof(CombatEventUnreliableRpc), payload);
    }

    private static int GetMagazineCapacity(string weaponId)
    {
        if (string.IsNullOrEmpty(weaponId))
            return 999;
        ResolvedWeaponStats mk1 = WeaponRules.Resolve(weaponId, 1);
        ResolvedWeaponStats mk2 = WeaponRules.Resolve(weaponId, 2);
        return Math.Max(mk1?.MagazineSize ?? 0, mk2?.MagazineSize ?? 0);
    }

    // --- pooled tracer presentation ---------------------------------------

    public void PlayTracer(Vector3 from, Vector3 to)
    {
        if (from.DistanceSquaredTo(to) < 0.01f)
            return;
        EnsureTracerBatch();
        if (_tracerMultiMesh == null)
            return;

        Vector3 direction = (to - from);
        float length = direction.Length();
        if (length < 0.05f)
            return;
        direction /= length;
        Basis basis = BasisFromDirection(direction);
        var transform = new Transform3D(basis, from + direction * (length * 0.5f));
        transform.Basis = transform.Basis.Scaled(new Vector3(1.0f, 1.0f, length));

        int index = _tracerIndex;
        _tracerIndex = (_tracerIndex + 1) % TracerCapacity;
        _tracerMultiMesh.SetInstanceTransform(index, transform);
        _tracerExpiry[index] = _clock + 0.07f;
        _tracersActive = true;
        SetPhysicsProcess(true);
    }

    private void TickTracers(float dt)
    {
        _ = dt;
        if (!_tracersActive || _tracerMultiMesh == null)
            return;
        bool any = false;
        for (int i = 0; i < TracerCapacity; i++)
        {
            if (_tracerExpiry[i] <= 0.0f)
                continue;
            if (_clock >= _tracerExpiry[i])
            {
                _tracerExpiry[i] = 0.0f;
                HideTracer(i);
            }
            else
            {
                any = true;
            }
        }
        _tracersActive = any;
    }

    private void EnsureTracerBatch()
    {
        if (_tracerBatch != null && GodotObject.IsInstanceValid(_tracerBatch) && _tracerMultiMesh != null)
            return;

        var box = new BoxMesh { Size = new Vector3(0.035f, 0.035f, 1.0f) };
        var material = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.82f, 0.35f, 0.9f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.66f, 0.18f) * 1.8f,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha
        };
        _tracerMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            InstanceCount = TracerCapacity,
            Mesh = box
        };
        for (int i = 0; i < TracerCapacity; i++)
            HideTracer(i);

        _tracerBatch = new MultiMeshInstance3D
        {
            Name = "NetworkTracers",
            Multimesh = _tracerMultiMesh,
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_tracerBatch);
    }

    private void HideTracer(int index)
    {
        if (_tracerMultiMesh == null)
            return;
        _tracerMultiMesh.SetInstanceTransform(index, new Transform3D(new Basis(Vector3.Zero, Vector3.Zero, Vector3.Zero), Vector3.Zero));
    }

    private static Basis BasisFromDirection(Vector3 direction)
    {
        Vector3 up = Mathf.Abs(direction.Dot(Vector3.Up)) > 0.98f ? Vector3.Right : Vector3.Up;
        Vector3 right = up.Cross(direction).Normalized();
        Vector3 correctedUp = direction.Cross(right).Normalized();
        return new Basis(right, correctedUp, direction);
    }
}
