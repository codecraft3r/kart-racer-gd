using Godot;
using System.Collections.Generic;

public partial class GameManager : Node
{
    public enum BakedKartState
    {
        OfflinePreview,
        SoloActive,
        NetworkHidden
    }

    public readonly record struct FarePayoutBreakdown(int BaseFare, int CleanDrivingBonus, int StyleTip, int PanicDeduction, int FinalPayout, bool Golden = false, int DriftTip = 0, int ServiceTip = 0);
    public static GameManager Instance { get; private set; }
    public CombatDirector Combat { get; private set; }

    [Export] public int SoloAiCount { get; set; } = 2;
    public int DailyCitySeed { get; private set; }
    public bool IsDailyCity => DailyCitySeed > 0;

    public event System.Action<int, Vector3> LocalPlayerSpawned;

    private const string KartScenePath = "res://kart.tscn";
    private const double SnapshotInterval = 1.0 / 20.0;

    // A connected transport may still be loading the seed and replacing the lobby.
    // Only the reliable scene-ready handshake makes match node paths safe to target.
    private readonly HashSet<int> _readyPeers = new();
    internal bool IsReadyPeer(int id) => _readyPeers.Contains(id);

    internal void SendToDrivers(Node source, StringName method, params Variant[] args)
    {
        foreach (int peerId in _readyPeers)
            source.RpcId(peerId, method, args);
    }

    private readonly Dictionary<int, Kart> _playerKarts = new();
    private readonly Dictionary<int, PlayerState> _playerStates = new();
    private Kart _pendingLocalKart;
    private double _snapshotAccumulator;
    private readonly Dictionary<int, int> _nextSnapshotSequences = new();
    private int _readyRetryFrames;
    private bool _multiplayerSignalsConnected;
    private readonly List<Kart> _aiKarts = new();
    private readonly RivalLivery[] _rivalLiveries =
    {
        new("3d55a0", "67d4ed", "4cfbff"),
        new("a8385a", "ffe6c0", "ff7592")
    };

    public override void _Ready()
    {
        if (Instance != null && Instance != this)
        {
            GD.PushWarning("Duplicate GameManager detected; removing the later instance.");
            QueueFree();
            return;
        }

        Instance = this;
        if (CombatDirector.Instance == null)
        {
            Combat = new CombatDirector { Name = "CombatDirector" };
            AddChild(Combat);
            Combat.Initialize(this);
        }
        ConnectMultiplayerSignals();
        if (IsMultiplayerSmokeRequested())
            CallDeferred(nameof(StartMultiplayerSmokeProbe));

        if (HasActiveNetworkPeer())
        {
            PrepareNetworkSession();
            Combat?.EnsureNetworkBridge();

            if (Multiplayer.IsServer())
                CallDeferred(nameof(StartNetworkSession));
            else
                CallDeferred(nameof(NotifyServerReadyForMatch));
        }
    }

    public override void _ExitTree()
    {
        DisconnectMultiplayerSignals();
        if (Instance == this)
            Instance = null;
    }

    public void StartNetworkSession()
    {
        if (!Multiplayer.IsServer())
            return;

        PrepareNetworkSession();
        SpawnPlayerForPeer(Multiplayer.GetUniqueId());

        TaxiMode.Instance?.StartMatch();
    }

    public const int InterceptorPeerId = 199;
    public bool HasActiveInterceptor => GetKart(InterceptorPeerId)?.IsAI == true;

    public void ContinueSoloSession()
    {
        if (TaxiMode.Instance?.Phase != TaxiMode.MatchPhase.Intermission)
            return;

        DespawnMetroInterceptor();
        int nextShiftNumber = TaxiMode.Instance.ShiftNumber + 1;
        int targetRivalCount = Mathf.Clamp(SoloAiCount + ((nextShiftNumber - 1) / 2), 0, 6);
        if (RaidRules.IsBossShift(nextShiftNumber) &&
            RaidRules.SelectBossEvent(IsDailyCity ? DailyCitySeed : TrackBuilder.Instance?.Seed ?? 1337, nextShiftNumber) == RaidRules.BossEventKind.SyndicateConvoy)
            targetRivalCount = Mathf.Max(3, targetRivalCount);
        while (_aiKarts.Count < targetRivalCount)
            SpawnSoloRival(_aiKarts.Count);

        int district = TaxiMode.Instance.CurrentPlayerDistrict;
        for (int idx = 0; idx < _aiKarts.Count; idx++)
        {
            Kart aiKart = _aiKarts[idx];
            if (!GodotObject.IsInstanceValid(aiKart)) continue;
            float roll = ((idx * 37 + nextShiftNumber * 19) % 100) / 100.0f;
            var arch = RivalArchetypeRules.PickForShiftAndDistrict(nextShiftNumber, district, roll);
            ConfigureRivalArchetype(aiKart, aiKart.OwnerPeerId, arch, applyVisual: nextShiftNumber >= 2);
        }

        int slot = 0;
        foreach (int id in GetRegisteredPlayerIds())
        {
            if (_playerStates.TryGetValue(id, out var st))
            {
                st.AutoFlareAvailable = st.ActiveSkills.Contains("auto_flare");
                st.PitRerolls = 0;
                st.PassiveInstallsThisPit = 0;
                st.LastDropoffMs = 0;
                st.HustleSecondsRemaining = 0f;
                st.TrunkFares.Clear();
                st.Health = id >= 100 ? st.MaxHealth : st.Health;
            }

            Kart kart = GetKart(id);
            if (GodotObject.IsInstanceValid(kart))
            {
                kart.ClearPassenger();
                kart.SetBoardingProgress(0.0f);
                kart.ResetForRun(GetSpawnTransform(slot));
            }
            slot++;
        }

        TaxiMode.Instance.ContinueEndlessRun();
        StartDailyInterceptor();
    }

    public void ResetNetworkSession()
    {
        Combat?.ResetCombatRound();
        TaxiMode.Instance?.ResetMatch();
        DailyCitySeed = 0;
        Kart sceneKart = GetParent()?.GetNodeOrNull<Kart>("Kart");

        foreach (Kart kart in _playerKarts.Values)
        {
            if (GodotObject.IsInstanceValid(kart) && kart != sceneKart)
                kart.QueueFree();
        }

        foreach (Kart aiKart in _aiKarts)
        {
            if (GodotObject.IsInstanceValid(aiKart))
                aiKart.QueueFree();
        }

        _playerKarts.Clear();
        _playerStates.Clear();
        _aiKarts.Clear();
        _pendingLocalKart = null;
        _snapshotAccumulator = 0.0;
        _nextSnapshotSequences.Clear();
        _raidRivals.Clear();
        _readyPeers.Clear();
        _readyRetryFrames = 0;
        ApplyBakedKartState(BakedKartState.OfflinePreview);
    }

    public void StartSoloSession() => StartCitySession(0);

    public void StartDailyCitySession(int seed)
    {
        if (seed > 0 && !HasActiveNetworkPeer())
            StartCitySession(seed);
    }

    private void StartCitySession(int seed)
    {
        ResetSoloSession();
        DailyCitySeed = seed;
        ApplyBakedKartState(BakedKartState.SoloActive);

        var localKart = GetParent()?.GetNodeOrNull<Kart>("Kart");
        if (localKart != null)
        {
            _playerKarts[1] = localKart;
            int hp = DailyCityRules.Has("glass_cannons") ? 50 : 100;
            _playerStates[1] = new PlayerState { Health = hp, MaxHealth = hp };
            localKart.OwnerPeerId = 1;
            localKart.IsAI = false;
            localKart.IsLocalPlayer = true;
            localKart.UseLocalInput = true;
            localKart.Visible = true;
            localKart.Freeze = false;
            localKart.ProcessMode = ProcessModeEnum.Inherit;
            localKart.EnsureLocalPlayerFeatures();
            localKart.ConfigureIdentityGlow(new Color(0.0f, 0.86f, 1.0f));
            localKart.ResetForRun(TrackBuilder.Instance?.GetCoastalStart() ?? GetSpawnTransform(0));

            var records = RunRecordManager.Load();
            int masteryXp = records.CabMasteryXp[Mathf.Clamp(localKart.VehicleOption, 0, CabPerkRules.VehicleCount - 1)];
            int masteryLevel = CabPerkRules.ComputeMasteryLevel(masteryXp);
            if (CabPerkRules.GrantsStartingNitrous(masteryLevel))
                TryGrantNitrous(1, 1, 3);
            if (!string.IsNullOrEmpty(records.EquippedStartingWeaponId))
            {
                int tier = RunRecordManager.GetWeaponTier(records, records.EquippedStartingWeaponId);
                if (tier >= 1)
                    EquipCraftedWeapon(1, records.EquippedStartingWeaponId, tier);
            }
        }

        int aiCount = Mathf.Clamp(SoloAiCount, 0, 6);
        for (int i = 0; i < aiCount; i++)
            SpawnSoloRival(i);

        TaxiMode.Instance?.StartEndlessRun();
        StartDailyInterceptor();
    }

    private void StartDailyInterceptor()
    {
        if (DailyCityRules.Has("interceptor_swarm") && GetKart(1) is { } kart)
            SpawnMetroInterceptor(kart.GlobalPosition);
    }

    internal void SetBossHealth(int peerId, int hp)
    {
        if (hp <= 0 || !_playerStates.TryGetValue(peerId, out var state)) return;
        state.MaxHealth = state.Health = hp;
        SyncPlayerState(peerId, state.Score, state.Money, hp);
    }

    internal void TuneAce(Kart kart, bool active)
    {
        int index = kart.OwnerPeerId - 100;
        if (index < 0 || index >= _aiKarts.Count) return;
        int hp = RivalArchetypeRules.Get(kart.RivalArchetype).MaxHp;
        if (DailyCityRules.Has("glass_cannons")) hp = 50;
        SetBossHealth(kart.OwnerPeerId, active && !DailyCityRules.Has("glass_cannons") ? Mathf.RoundToInt(hp * 1.25f) : hp);
        if (active)
            new RivalLivery("d99921", "fff3ac", "ffdc40").Apply(kart);
        else
            _rivalLiveries[index % _rivalLiveries.Length].Apply(kart);
    }

    public void ConfigureRivalArchetype(Kart aiKart, int peerId, RivalArchetypeRules.RivalArchetype archetype, bool applyVisual = true)
    {
        if (aiKart == null || !GodotObject.IsInstanceValid(aiKart))
            return;

        var spec = RivalArchetypeRules.Get(archetype);
        aiKart.RivalArchetype = archetype;
        aiKart.ArchetypeSpeedScale = spec.SpeedScale;
        aiKart.ArchetypeRamDamageMultiplier = spec.RamDamageMultiplier;
        if (applyVisual && spec.VehicleOption != 0)
            aiKart.SetVehicleOption(spec.VehicleOption);

        if (_playerStates.TryGetValue(peerId, out var state))
        {
            state.MaxHealth = DailyCityRules.Has("glass_cannons") ? 50 : spec.MaxHp;
            state.Health = state.MaxHealth;
            SyncPlayerState(peerId, state.Score, state.Money, state.Health);
        }
    }

    public bool SpawnMetroInterceptor(Vector3 nearPlayerPos)
    {
        if (HasActiveInterceptor)
            return false;

        PackedScene kartScene;
        using (PerfProbe.Measure(PerfHotspot.KartSceneLoad))
            kartScene = GD.Load<PackedScene>(KartScenePath);

        var interceptor = kartScene.Instantiate<Kart>();
        interceptor.Name = InterceptorPeerId.ToString();
        interceptor.OwnerPeerId = InterceptorPeerId;
        interceptor.IsAI = true;
        interceptor.UseLocalInput = false;
        interceptor.IsLocalPlayer = false;
        interceptor.AddChild(new KartAIController { Name = "KartAIController" });

        GetParent()?.AddChild(interceptor);
        interceptor.ConfigureIdentityGlow(new Color(1.0f, 0.14f, 0.30f));

        Vector3 spawnPos = nearPlayerPos + new Vector3(0.0f, 0.65f, -45.0f);
        if (TrackBuilder.Instance != null && TrackBuilder.Instance.IntersectionPositions.Count > 0)
        {
            Vector3 best = spawnPos;
            float bestDiff = float.MaxValue;
            foreach (Vector3 pos in TrackBuilder.Instance.IntersectionPositions)
            {
                float diff = Mathf.Abs(pos.DistanceTo(nearPlayerPos) - 45.0f);
                if (diff < bestDiff)
                {
                    bestDiff = diff;
                    best = pos + Vector3.Up * 0.65f;
                }
            }
            spawnPos = best;
        }

        interceptor.ResetForRun(new Transform3D(Basis.Identity, spawnPos));
        _playerKarts[InterceptorPeerId] = interceptor;
        _playerStates[InterceptorPeerId] = new PlayerState { MaxHealth = 130, Health = 130 };
        _aiKarts.Add(interceptor);
        ConfigureRivalArchetype(interceptor, InterceptorPeerId, RivalArchetypeRules.RivalArchetype.MetroInterceptor, applyVisual: true);
        interceptor.TriggerSpeechBubble("LOCKDOWN INTERCEPTOR!");
        return true;
    }

    public void DespawnMetroInterceptor()
    {
        if (_playerKarts.TryGetValue(InterceptorPeerId, out Kart interceptor))
        {
            _playerKarts.Remove(InterceptorPeerId);
            _aiKarts.Remove(interceptor);
            if (GodotObject.IsInstanceValid(interceptor))
            {
                // Wrecks can happen inside a RigidBody collision callback; Godot
                // defers the CollisionObject removal safely through QueueFree().
                interceptor.QueueFree();
            }
        }
        _playerStates.Remove(InterceptorPeerId);
    }

    private void SpawnSoloRival(int rivalIndex)
    {
        using var perf = PerfProbe.Measure(PerfHotspot.KartSceneSpawn);
        int aiId = 100 + rivalIndex;
        if (_playerKarts.ContainsKey(aiId))
            return;

        PackedScene kartScene;
        using (PerfProbe.Measure(PerfHotspot.KartSceneLoad))
            kartScene = GD.Load<PackedScene>(KartScenePath);
        var aiKart = kartScene.Instantiate<Kart>();
        aiKart.Name = aiId.ToString();
        aiKart.OwnerPeerId = aiId;
        aiKart.IsAI = true;
        aiKart.UseLocalInput = false;
        aiKart.IsLocalPlayer = false;
        aiKart.AddChild(new KartAIController { Name = "KartAIController" });

        GetParent()?.AddChild(aiKart);
        _rivalLiveries[rivalIndex % _rivalLiveries.Length].Apply(aiKart);
        aiKart.ConfigureIdentityGlow(rivalIndex % 2 == 0 ? new Color(1.0f, 0.02f, 0.48f) : new Color(1.0f, 0.68f, 0.08f));
        aiKart.ResetForRun(GetSpawnTransform(rivalIndex + 1));
        _playerKarts[aiId] = aiKart;
        int rivalHp = DailyCityRules.Has("glass_cannons") ? 50 : 80;
        _playerStates[aiId] = new PlayerState { MaxHealth = rivalHp, Health = rivalHp };
        _aiKarts.Add(aiKart);

        int shift = TaxiMode.Instance?.ShiftNumber ?? 1;
        if (shift >= 2)
        {
            float roll = ((rivalIndex * 41 + shift * 17) % 100) / 100.0f;
            var arch = RivalArchetypeRules.PickForShiftAndDistrict(shift, TaxiMode.Instance?.CurrentPlayerDistrict ?? 0, roll);
            ConfigureRivalArchetype(aiKart, aiId, arch, applyVisual: true);
        }
        else
        {
            ConfigureRivalArchetype(aiKart, aiId, RivalArchetypeRules.RivalArchetype.Hustler, applyVisual: false);
        }
    }

    public void ResetSoloSession()
    {
        Combat?.ResetCombatRound();
        TaxiMode.Instance?.ResetMatch();
        DailyCitySeed = 0;
        DespawnMetroInterceptor();

        foreach (var aiKart in _aiKarts)
        {
            if (GodotObject.IsInstanceValid(aiKart))
            {
                aiKart.GetParent()?.RemoveChild(aiKart);
                aiKart.QueueFree();
            }
        }
        _aiKarts.Clear();
        _raidRivals.Clear();

        _playerKarts.Clear();
        _playerStates.Clear();

        var localKart = GetParent()?.GetNodeOrNull<Kart>("Kart");
        if (localKart != null)
        {
            _playerKarts[1] = localKart;
            _playerStates[1] = new PlayerState();
            localKart.ClearPassenger();
            localKart.SetBoardingProgress(0.0f);
            localKart.SetControlsEnabled(true);
        }
    }

    /// <summary>
    /// Removes the scene-authored kart from the network simulation before any
    /// dynamic peer kart can be spawned. This is safe to call from the lobby
    /// before the match scene reloads and again once GameManager is ready.
    /// </summary>
    public void PrepareNetworkSession()
    {
        // Returning to the lobby after solo leaves the authored kart registered
        // as player 1. It must never stand in for the host's dynamic replica.
        if (_playerKarts.TryGetValue(1, out Kart previous) && previous == GetParent()?.GetNodeOrNull<Kart>("Kart"))
            ResetNetworkSession();
        ApplyBakedKartState(BakedKartState.NetworkHidden);
    }

    public Kart GetKart(int id)
    {
        return _playerKarts.TryGetValue(id, out Kart kart) && GodotObject.IsInstanceValid(kart) ? kart : null;
    }

    public int GetRegisteredPlayerCount() => _playerKarts.Count - _raidRivals.Count;
    internal IReadOnlyList<Kart> CityRivals => _aiKarts;

    public int[] GetRegisteredPlayerIds()
    {
        var ids = new int[_playerKarts.Count];
        _playerKarts.Keys.CopyTo(ids, 0);
        System.Array.Sort(ids);
        return ids;
    }

    /// <summary>
    /// Fill-style twin of <see cref="GetRegisteredPlayerIds"/> for per-tick callers.
    /// The buffer belongs to the caller, so nested iteration cannot corrupt it.
    /// </summary>
    public void FillRegisteredPlayerIds(List<int> buffer)
    {
        if (buffer == null)
            return;
        buffer.Clear();
        foreach (int id in _playerKarts.Keys)
            buffer.Add(id);
        buffer.Sort();
    }

    public void SetAllKartControlsEnabled(bool enabled)
    {
        foreach (Kart kart in _playerKarts.Values)
        {
            if (GodotObject.IsInstanceValid(kart))
                kart.SetControlsEnabled(enabled);
        }
    }

    private Transform3D GetSpawnTransform(int slot)
    {
        if (TrackBuilder.Instance != null)
            return TrackBuilder.Instance.GetSpawnTransform(slot);

        return new Transform3D(Basis.Identity, new Vector3((slot - 1) * 3.4f, 0.65f, -12.0f));
    }

    public override void _PhysicsProcess(double delta)
    {
        TickSoloHustleTimers(delta);

        if (!Multiplayer.IsServer())
            return;

        if (HasActiveNetworkPeer())
            SendKartSnapshots(delta);
    }

    private void ConnectMultiplayerSignals()
    {
        if (_multiplayerSignalsConnected)
            return;

        Multiplayer.PeerConnected += OnPeerConnected;
        Multiplayer.PeerDisconnected += OnPeerDisconnected;
        _multiplayerSignalsConnected = true;
    }

    private void DisconnectMultiplayerSignals()
    {
        if (!_multiplayerSignalsConnected)
            return;

        Multiplayer.PeerConnected -= OnPeerConnected;
        Multiplayer.PeerDisconnected -= OnPeerDisconnected;
        _multiplayerSignalsConnected = false;
    }

    private void OnPeerConnected(long id)
    {
        if (Multiplayer.IsServer())
            GD.Print($"Peer {id} connected; waiting for match-scene ready signal.");
    }

    private void OnPeerDisconnected(long id)
    {
        _readyPeers.Remove((int)id);
        _nextSnapshotSequences.Remove((int)id);
        Combat?.NetworkBridge?.ForgetPeer((int)id);
        TaxiMode.Instance?.RemovePlayer((int)id);
        if (Multiplayer.IsServer())
            RemovePlayerForPeer((int)id);
    }

    public void NotifyServerReadyForMatch()
    {
        if (!HasActiveNetworkPeer() || Multiplayer.IsServer())
            return;
        // _Ready can run before ENet finishes the handshake; sending then errors and
        // the match never spawns this peer. Retry on deferred frames for a bounded time.
        if (Multiplayer.MultiplayerPeer.GetConnectionStatus() != MultiplayerPeer.ConnectionStatus.Connected)
        {
            if (_readyRetryFrames++ < 600)
                CallDeferred(nameof(NotifyServerReadyForMatch));
            return;
        }
        _readyRetryFrames = 0;
        RpcId(1, nameof(ClientReadyForMatchRpc));
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ClientReadyForMatchRpc()
    {
        if (!Multiplayer.IsServer())
            return;

        int senderId = Multiplayer.GetRemoteSenderId();
        if (senderId <= 1 || !_readyPeers.Add(senderId))
            return;

        SendExistingPlayersTo(senderId);
        SpawnPlayerForPeer(senderId);
        SendDriverState(senderId, _playerStates[senderId], senderId);
        TaxiMode.Instance?.RegisterPlayer(senderId);
        // Late join: the bridge sends stance/weapon/driver and sparse break state
        // after the peer's karts exist on both sides.
        Combat?.EnsureNetworkBridge();
        Combat?.NetworkBridge?.SendCombatSnapshotTo(senderId);
    }

    private void SpawnPlayerForPeer(int id)
    {
        if (!Multiplayer.IsServer())
            return;

        if (_playerKarts.TryGetValue(id, out Kart existingKart))
        {
            RpcId(id, nameof(SpawnPlayerRpc), id, existingKart.GlobalPosition,
                existingKart.VehicleOption, existingKart.CrownPaintIndex, existingKart.CrownRoofSignVisible,
                existingKart.GetMissingPanels(), existingKart.GetCabDents(), existingKart.GetLooseDoors());
            return;
        }

        Vector3 spawn = PickSpawnPosition();
        SendToDrivers(this, nameof(SpawnPlayerRpc), id, spawn, 0, 0, true, 0, Vector4.Zero, 0);
        SpawnPlayerRpc(id, spawn, 0, 0, true, 0, Vector4.Zero, 0);
    }

    private void SendExistingPlayersTo(int targetPeerId)
    {
        foreach (KeyValuePair<int, Kart> entry in _playerKarts)
        {
            if (!IsRaidRival(entry.Key)) SendExistingKart(targetPeerId, entry.Key, entry.Value);
        }
        SyncRaidRoster(targetPeerId);
    }

    private void SendExistingKart(int targetPeerId, int id, Kart kart)
    {
        RpcId(targetPeerId, nameof(SpawnPlayerRpc), id, kart.GlobalPosition,
            kart.VehicleOption, kart.CrownPaintIndex, kart.CrownRoofSignVisible,
            kart.GetMissingPanels(), kart.GetCabDents(), kart.GetLooseDoors());
        if (kart.HasPassenger()) kart.ReplicateFare(targetPeerId);
        if (_playerStates.TryGetValue(id, out var state))
            SendDriverState(id, state, targetPeerId);
    }

    private Vector3 PickSpawnPosition()
    {
        // Use the depot's north-south street, independent of the generated
        // block footprints. Random world-space points can land inside shops.
        Vector3 depot = TrackBuilder.Instance?.GetDepotPosition() ?? Vector3.Zero;
        Vector3 best = depot + new Vector3(-2.6f, .65f, 6f);
        float bestClearance = -1f;
        for (int slot = 0; slot < 18; slot++)
        {
            Vector3 candidate = depot + new Vector3((slot % 3 - 1) * 2.6f, .65f, 6f - (slot / 3) * 5.3f);
            float clearance = float.PositiveInfinity;
            foreach (Kart other in _playerKarts.Values)
            {
                if (!GodotObject.IsInstanceValid(other)) continue;
                Vector3 offset = other.GlobalPosition - candidate;
                float gap = Mathf.Max(Mathf.Abs(offset.X) / 2.05f, Mathf.Abs(offset.Z) / 4.30f);
                clearance = Mathf.Min(clearance, gap);
            }
            if (clearance >= 1f) return candidate;
            if (clearance > bestClearance)
            {
                best = candidate;
                bestClearance = clearance;
            }
        }
        return best;
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void SpawnPlayerRpc(int id, Vector3 position, int vehicleOption, int crownPaint, bool crownRoofSign,
        int missing, Vector4 dents, int looseDoors)
    {
        using var perf = PerfProbe.Measure(PerfHotspot.KartSceneSpawn);
        if (_playerKarts.ContainsKey(id))
            return;

        PackedScene kartScene;
        using (PerfProbe.Measure(PerfHotspot.KartSceneLoad))
            kartScene = GD.Load<PackedScene>(KartScenePath);
        var kart = kartScene.Instantiate<Kart>();

        kart.Name = id.ToString();
        kart.OwnerPeerId = id;
        kart.Position = position;
        kart.SetVehicleOption(vehicleOption);
        kart.SetCrownPaint(crownPaint);
        kart.SetCrownRoofSign(crownRoofSign);
        kart.SetMultiplayerAuthority(1);

        bool hasNetworkPeer = HasActiveNetworkPeer();
        bool isLocalPlayer = id == Multiplayer.GetUniqueId();
        kart.IsLocalPlayer = isLocalPlayer;
        // The server owns every rigid body, but the local peer always owns the
        // input stream for its matching spawned kart.
        kart.IsAI = IsRaidRival(id);
        kart.UseLocalInput = !kart.IsAI && (!hasNetworkPeer || isLocalPlayer);
        // The server owns every simulated rigid body. Clients keep replicas frozen,
        // including their local kart; local processing remains active to send input.
        kart.Freeze = hasNetworkPeer && !Multiplayer.IsServer();

        AddChild(kart, true);
        kart.RestoreBodyState(missing, dents, looseDoors);
        kart.ResetNetworkReplicationState();
        _playerKarts[id] = kart;
        if (!_playerStates.ContainsKey(id))
            _playerStates[id] = new PlayerState();

        if (kart.IsAI) InitializeRaidRival(kart);

        if (hasNetworkPeer)
            PrepareNetworkSession();

        if (isLocalPlayer)
        {
            QueueLocalViewRetarget(kart);
            LocalPlayerSpawned?.Invoke(id, position);
        }

        GD.Print($"Spawned kart for peer {id}");
    }

    private void RemovePlayerForPeer(int id)
    {
        if (!Multiplayer.IsServer() || !_playerKarts.ContainsKey(id))
            return;

        SendToDrivers(this, nameof(RemovePlayerRpc), id);
        RemovePlayerRpc(id);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RemovePlayerRpc(int id)
    {
        if (_playerKarts.TryGetValue(id, out Kart kart))
        {
            if (_raidRivals.Remove(id)) _aiKarts.Remove(kart);
            kart.QueueFree();
            _playerKarts.Remove(id);
            _playerStates.Remove(id);
            GD.Print($"Removed kart for peer {id}");
        }
    }

    private void RetargetLocalView(Kart kart)
    {
        Node parent = GetParent();
        parent?.GetNodeOrNull<TrackCamera>("Camera3D")?.SetTarget(kart);

        RetroNeonCabShell shell = parent?.GetNodeOrNull<RetroNeonCabShell>("RetroNeonCabShell");
        if (shell != null)
        {
            shell.SetKart(kart);
            if (HasActiveNetworkPeer())
                shell.StartRun();
        }
    }

    private void QueueLocalViewRetarget(Kart kart)
    {
        _pendingLocalKart = kart;
        CallDeferred(nameof(ApplyPendingLocalViewTarget));
    }

    public void ApplyPendingLocalViewTarget()
    {
        if (_pendingLocalKart == null || !GodotObject.IsInstanceValid(_pendingLocalKart))
        {
            _pendingLocalKart = null;
            return;
        }

        RetargetLocalView(_pendingLocalKart);
        _pendingLocalKart = null;
    }

    private void StartMultiplayerSmokeProbe()
    {
        // A client can still be on the loading scene when its first GameManager
        // becomes ready; the inbound seed then replaces that scene and frees this
        // probe. Only the GameManager of the match scene starts the runner.
        string matchPath = MultiplayerManager.Instance?.MatchScenePath;
        Node currentScene = GetTree()?.CurrentScene;
        if (!Multiplayer.IsServer() && !string.IsNullOrEmpty(matchPath)
            && currentScene != null && currentScene.SceneFilePath != matchPath)
        {
            return;
        }

        PackedScene probeScene = GD.Load<PackedScene>("res://tests/multiplayer_two_instance_smoke.tscn");
        Node probe = probeScene?.Instantiate<Node>();
        if (probe != null)
        {
            probe.Name = "MultiplayerSmokeProbe";
            AddChild(probe);
        }
        else
        {
            GD.PushError("Unable to load multiplayer smoke probe.");
        }
    }

    private static bool IsMultiplayerSmokeRequested()
    {
        foreach (string arg in OS.GetCmdlineArgs())
        {
            if (arg.StartsWith("--multiplayer-smoke-role=", System.StringComparison.OrdinalIgnoreCase))
                return true;
        }

        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--multiplayer-smoke-role=", System.StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private void SendKartSnapshots(double delta)
    {
        if (_readyPeers.Count == 0)
            return;

        _snapshotAccumulator += delta;
        if (_snapshotAccumulator < SnapshotInterval)
            return;

        _snapshotAccumulator = 0.0;
        foreach (KeyValuePair<int, Kart> entry in _playerKarts)
        {
            Kart kart = entry.Value;
            if (kart == null || !GodotObject.IsInstanceValid(kart))
                continue;

            int sequence = _nextSnapshotSequences.TryGetValue(entry.Key, out int currentSequence)
                ? currentSequence + 1
                : 0;
            _nextSnapshotSequences[entry.Key] = sequence;
            SendToDrivers(this, nameof(ApplyKartSnapshotRpc), entry.Key, sequence,
                kart.GlobalPosition, kart.Rotation, kart.LinearVelocity,
                new Vector2(kart.PanicMeter, kart.BoardingProgress));
            PerfProbe.Count(PerfEvent.SnapshotRpcSent);
        }
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Unreliable)]
    private void ApplyKartSnapshotRpc(int id, int sequence, Vector3 position, Vector3 rotation, Vector3 velocity, Vector2 fare)
    {
        if (Multiplayer.IsServer())
            return;

        if (_playerKarts.TryGetValue(id, out Kart kart) && kart != null && GodotObject.IsInstanceValid(kart))
            kart.ApplyNetworkSnapshot(sequence, position, rotation, velocity, fare);
    }

    private bool HasActiveNetworkPeer()
    {
        return Multiplayer.HasMultiplayerPeer() && Multiplayer.MultiplayerPeer is not OfflineMultiplayerPeer;
    }

    private bool IsSoloSession()
    {
        return TaxiMode.Instance?.EndlessRunActive == true && !HasActiveNetworkPeer();
    }

    private bool IsSoloPitStopActive()
    {
        return IsSoloSession() && TaxiMode.Instance?.Phase == TaxiMode.MatchPhase.Intermission;
    }

    private void TickSoloHustleTimers(double delta)
    {
        if (TaxiMode.Instance?.EndlessRunActive != true || HasActiveNetworkPeer())
            return;
        if (TaxiMode.Instance.Phase != TaxiMode.MatchPhase.Active)
            return;
        if (GetTree().Paused)
            return;

        float dt = (float)delta;
        foreach (PlayerState state in _playerStates.Values)
        {
            if (state.HustleSecondsRemaining > 0f)
                state.HustleSecondsRemaining = Mathf.Max(0f, state.HustleSecondsRemaining - dt);
        }
    }

    private void ApplyBakedKartState(BakedKartState state)
    {
        Kart sceneKart = GetParent()?.GetNodeOrNull<Kart>("Kart");
        if (sceneKart == null || sceneKart.GetParent() == this)
            return;

        bool networked = state == BakedKartState.NetworkHidden;
        sceneKart.UseLocalInput = !networked;
        sceneKart.IsLocalPlayer = !networked;
        sceneKart.Visible = !networked;
        sceneKart.Freeze = networked;
        sceneKart.ProcessMode = networked ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
        sceneKart.SetControlsEnabled(!networked);
        if (networked)
        {
            sceneKart.LinearVelocity = Vector3.Zero;
            sceneKart.AngularVelocity = Vector3.Zero;
            GetParent()?.GetNodeOrNull<TrackCamera>("Camera3D")?.SetTarget(null);
            return;
        }

        sceneKart.EnsureLocalPlayerFeatures();
        RetargetLocalView(sceneKart);
    }

    // --- Phase 1 additions: PlayerState + respawn at depot ---

    public void RespawnAtDepot(int id)
    {
        if (!_playerKarts.TryGetValue(id, out Kart kart)) return;

        int spawnSlot = IsRaidRival(id) ? -id % 100 + 1 : kart.IsAI && id >= 100 ? id - 99 : 0;
        kart.ResetForRun(GetSpawnTransform(spawnSlot));

        if (_playerStates.TryGetValue(id, out var state))
        {
            state.Health = state.MaxHealth;
            state.Money = Mathf.Max(0, state.Money - 50);
            SyncPlayerState(id, state.Score, state.Money, state.Health);
        }

        TaxiMode.Instance?.ClearActiveFare(id);
        kart.BroadcastRespawnAudio();
        GD.Print($"Respawned peer {id} at depot with penalty.");
    }

    public int GetPlayerHealth(int id)
    {
        return _playerStates.TryGetValue(id, out var state) ? state.Health : 100;
    }

    public int GetPlayerMaxHealth(int id)
    {
        return _playerStates.TryGetValue(id, out var state) ? state.MaxHealth : 100;
    }

    public int GetPlayerScore(int id)
    {
        return _playerStates.TryGetValue(id, out var state) ? state.Score : 0;
    }

    public int GetPlayerMoney(int id)
    {
        return _playerStates.TryGetValue(id, out var state) ? state.Money : 0;
    }

    public void ApplyVehicleDamage(int id, int damage) => ApplyVehicleDamageFrom(id, damage, 0);

    public void ApplyVehicleDamageFrom(int id, int damage, int attackerPeerId)
    {
        if (!_playerStates.TryGetValue(id, out var state))
            return;

        if (TrackBuilder.Instance != null && TrackBuilder.Instance.IsPeerBeingRepaired(id))
            return;

        Kart targetKart = _playerKarts.GetValueOrDefault(id);
        if (attackerPeerId > 0 && attackerPeerId != id && targetKart != null && GodotObject.IsInstanceValid(targetKart))
            targetKart.RecordAttacker(attackerPeerId);

        int effectiveDamage = state.HasArmorPlating ? Mathf.Max(1, Mathf.RoundToInt(damage * 0.75f)) : damage;
        if (effectiveDamage > 0 && IsInstanceValid(targetKart))
            effectiveDamage = Mathf.Max(1, Mathf.RoundToInt(effectiveDamage * targetKart.DamageScale));
        if (effectiveDamage > 0)
            RecordCrashForSurge(id);

        state.Health = Mathf.Max(0, state.Health - effectiveDamage);
        SyncPlayerState(id, state.Score, state.Money, state.Health);

        if (state.Health <= 0)
        {
            Vector3 wreckPos = targetKart != null && GodotObject.IsInstanceValid(targetKart) ? targetKart.GlobalPosition : Vector3.Zero;
            CustomerData? stolenPassenger = targetKart != null && GodotObject.IsInstanceValid(targetKart) ? targetKart.ActivePassenger : null;
            int creditedPeerId = attackerPeerId;
            if (targetKart != null && GodotObject.IsInstanceValid(targetKart) && targetKart.TryGetRecentAttacker(out int recentAttacker))
                creditedPeerId = recentAttacker;

            targetKart?.BroadcastDestroyedAudio();

            bool humanAttacker = creditedPeerId > 0 && GetKart(creditedPeerId)?.IsAI == false;
            if (id == InterceptorPeerId && targetKart?.IsAI == true)
            {
                if (humanAttacker)
                {
                    _playerKarts.GetValueOrDefault(creditedPeerId)?.RecordBrawlEvent();
                    TaxiMode.Instance?.OnRivalWrecked(id, creditedPeerId, wreckPos, stolenPassenger);
                }
                else
                {
                    // No player credit for environment/AI-caused interceptor wrecks.
                    TaxiMode.Instance?.OnRivalWrecked(id, 0, wreckPos, stolenPassenger);
                }
                DespawnMetroInterceptor();
                return;
            }

            RespawnAtDepot(id);

            if (GodotObject.IsInstanceValid(targetKart) && targetKart.IsAI)
            {
                targetKart.ApplyStun(4.0f);
                if (humanAttacker)
                {
                    _playerKarts.GetValueOrDefault(creditedPeerId)?.RecordBrawlEvent();
                    TaxiMode.Instance?.OnRivalWrecked(id, creditedPeerId, wreckPos, stolenPassenger);
                }
            }
        }
    }

    public void NotifyBailout(int id)
    {
        ResetSurgeOnBailout(id);
        if (_playerStates.TryGetValue(id, out var state))
        {
            SyncPlayerState(id, state.Score, state.Money, state.Health);
        }
        _playerKarts.GetValueOrDefault(id)?.BroadcastPassengerBailoutAudio();
        GD.Print($"Passenger bailed out for peer {id}!");
    }

    private float FareBaseMultiplier(int id, int mastery, int district, bool permit, bool hustle)
    {
        float districtRate = DistrictRules.DistrictFareMultiplier(district, permit);
        return (hustle ? 1.15f : 1.0f) * GetSurgeMultiplier(id)
            * (1.0f + CabPerkRules.MasteryPayoutBonus(mastery)) * districtRate;
    }

    // The HUD uses the same rounding and multipliers as settlement without consuming
    // the driver's timed perk, style points or brawl events or reading the save per frame.
    public int QuotePickup(Kart kart, PickupZone zone, int mastery, bool permit)
    {
        int id = kart.OwnerPeerId;
        bool hustle = kart.VehicleOption == 0 && _playerStates.TryGetValue(id, out var state) && state.HustleSecondsRemaining > 0f;
        if (zone.Offer is { Fixed: true } fixedFare)
            return Mathf.RoundToInt(fixedFare.Price * (hustle ? 1.15f : 1));
        float rate = FareBaseMultiplier(id, mastery, zone.DistrictIndex, permit, hustle);
        return FareRules.QuoteBaseFare((int)zone.Distance, zone.GroupSize,
            zone.Archetype == CustomerArchetype.VIP, zone.IsGolden,
            zone.IsRescuedFare ? ProgressionRules.RescuedFareMultiplier : 1.0f, rate, zone.Offer?.Price ?? 0);
    }

    // Preview only the guaranteed base component. Never consume a tip or perk on a HUD refresh.
    internal int QuoteActiveBase(Kart kart, CustomerData passenger)
    {
        var taxi = TaxiMode.Instance;
        int mastery = taxi?.MasteryForCab(kart.VehicleOption) ?? 1;
        bool permit = taxi?.HasLocalPermitForDistrict(passenger.DistrictIndex) ?? false;
        bool hustle = kart.HasMeterHustleActive;
        if (passenger.Offer is { Fixed: true } fixedFare)
            return Mathf.RoundToInt(fixedFare.Price * (hustle ? 1.15f : 1));
        float rate = FareBaseMultiplier(kart.OwnerPeerId, mastery, passenger.DistrictIndex, permit, hustle);
        return FareRules.QuoteBaseFare((int)passenger.Distance, passenger.GroupSize,
            passenger.Archetype == CustomerArchetype.VIP, passenger.IsGolden,
            passenger.RescuedMultiplier > 0 ? passenger.RescuedMultiplier : 1.0f, rate, passenger.Offer?.Price ?? 0);
    }

    public FarePayoutBreakdown AwardFarePayout(int id)
    {
        if (!_playerKarts.TryGetValue(id, out Kart kart) || !kart.ActivePassenger.HasValue) return default;

        var passenger = kart.ActivePassenger.Value;
        int brawlEvents = kart.ConsumeBrawlEvents();
        float rescuedMult = passenger.RescuedMultiplier > 0.0f ? passenger.RescuedMultiplier : 1.0f;

        PlayerState state = _playerStates.GetValueOrDefault(id);
        int vehicleOption = kart.VehicleOption;
        var taxi = TaxiMode.Instance;
        int masteryLevel = taxi?.MasteryForCab(vehicleOption) ?? 1;
        bool hasDistrictPermit = taxi?.HasLocalPermitForDistrict(passenger.DistrictIndex) ?? false;
        float districtTipMult = DistrictRules.DistrictTipMultiplier(passenger.DistrictIndex, hasDistrictPermit);

        float baseMult = FareBaseMultiplier(id, masteryLevel, passenger.DistrictIndex, hasDistrictPermit, kart.HasMeterHustleActive);
        float thrillTipMult = vehicleOption == 2 ? 2.5f : 2.0f;
        float vipCleanMult = vehicleOption == 4 ? 1.25f : 1.0f;
        float battleScarredRate = CabPerkRules.ComputeBattleScarredTipBonus(vehicleOption, state?.Health ?? 100);
        int scaledRawTip = Mathf.RoundToInt(kart.ConsumeStyleTip() * districtTipMult);

        var (scoreYield, cleanDrivingBonus, styleTip, damagePenalty, finalPayout) = FareRules.CalculateWithModifiers(
            (int)passenger.Distance,
            passenger.GroupSize,
            scaledRawTip,
            kart.PanicMeter,
            passenger.Archetype == CustomerArchetype.VIP,
            passenger.Archetype == CustomerArchetype.ThrillSeeker,
            brawlEvents,
            rescuedMult,
            baseMult,
            thrillTipMult,
            vipCleanMult,
            battleScarredRate, passenger.IsGolden, passenger.Offer?.Price ?? 0);
        // Battle-scarred bonuses and brawl tips aren't drift earnings.
        int driftTip = FareRules.DriftTip(scaledRawTip, passenger.Archetype == CustomerArchetype.ThrillSeeker, thrillTipMult);
        if (passenger.Offer is { Fixed: true })
        {
            scoreYield = finalPayout = QuoteActiveBase(kart, passenger);
            cleanDrivingBonus = damagePenalty = styleTip = driftTip = 0;
        }
        int serviceTip = id == 1 && taxi != null ? taxi.SettleService(kart, passenger.Offer) : 0;
        finalPayout += serviceTip;
        if (id == 1 && IsDailyCity)
            finalPayout = Mathf.RoundToInt(finalPayout * DailyCityRules.RewardMultiplier);
        FarePayoutBreakdown breakdown = new(scoreYield, cleanDrivingBonus, styleTip, damagePenalty, finalPayout,
            passenger.IsGolden, passenger.IsGolden ? driftTip * 2 : driftTip, serviceTip);
        kart.BroadcastFareCompletedAudio();
        kart.SetLastFarePayout(breakdown);

        if (state != null)
        {
            if (state.ActiveSkills.Contains("surge_meter") && !state.FareCrashed && kart.PanicMeter < 25.0f)
                state.SurgeStreak = Mathf.Min(3, state.SurgeStreak + 1);
            else if (state.ActiveSkills.Contains("surge_meter"))
                state.SurgeStreak = 0;

            state.FareCrashed = false;
            if (IsSoloSession()) state.HustleSecondsRemaining = 15f;
            else state.LastDropoffMs = Time.GetTicksMsec();
            state.Money += finalPayout;
            state.Score += finalPayout;
            SyncPlayerState(id, state.Score, state.Money, state.Health);

            TaxiMode.Instance?.RecordFareDelivered(id, passenger, breakdown, kart.PanicMeter);
            TaxiMode.Instance?.AddCashScore(id, finalPayout);
        }

        GD.Print($"Peer {id} completed taxi run! Payout: {finalPayout} (Base: {scoreYield}, Clean: {cleanDrivingBonus}, Style: {styleTip}, Penalty: {damagePenalty})");
        return breakdown;
    }

    public class PlayerState
    {
        public int Score;
        public int Money;
        public int Health = 100;
        public int MaxHealth = 100;
        public readonly HashSet<string> ActiveSkills = new(System.StringComparer.Ordinal);
        public bool HasArmorPlating => ActiveSkills.Contains("armor_plating");
        public bool HasFareRadar => ActiveSkills.Contains("fare_radar");
        public int NitrousCharges;
        public Weapon CurrentWeapon;
        public int SurgeStreak;
        public bool FareCrashed;
        public bool AutoFlareAvailable;
        public float DriftCapacitorSeconds;
        public readonly Queue<CustomerData> TrunkFares = new();
        public ulong LastDropoffMs;
        public int PitRerolls;
        public int PassiveInstallsThisPit;
        public bool NextFareReserved;
        public bool RushAccepted;
        public float HustleSecondsRemaining;
    }

    /// <summary>
    /// Publishes a player's replicated state. Callers pass the score/money/health they just
    /// changed; the rest is read from the stored state so clients also receive armor,
    /// nitrous, fare radar, active skills, and the equipped weapon. Without a peer this applies locally.
    /// </summary>
    public void SyncPlayerState(int id, int score, int money, int health)
    {
        if (!_playerStates.TryGetValue(id, out var state))
            return;

        // Keep the authoritative weapon instance. Reconstructing it from the
        // HUD packet reset Mk.II damage and magazine size after every payout.
        state.Score = score;
        state.Money = money;
        state.Health = health;
        if (!HasActiveNetworkPeer() || !Multiplayer.IsServer()) return;

        SendDriverState(id, state);
    }

    private void SendDriverState(int id, PlayerState state, int recipient = 0)
    {
        var weapon = state.CurrentWeapon;
        Variant[] values = { id, state.Score, state.Money, state.Health, state.HasArmorPlating,
            state.NitrousCharges, state.HasFareRadar, weapon == null ? -1 : (int)weapon.Class,
            weapon?.Ammo ?? 0, weapon?.WeaponId ?? "", string.Join(",", state.ActiveSkills),
            weapon?.Tier ?? 1, weapon?.MaxAmmo ?? 0, weapon?.Reserve ?? 0 };
        if (recipient != 0)
            RpcId(recipient, nameof(SyncPlayerStateRpc), values);
        else
            SendToDrivers(this, nameof(SyncPlayerStateRpc), values);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void SyncPlayerStateRpc(int id, int score, int money, int health, bool armor, int nitrous, bool radar, int weaponClass, int weaponAmmo, string weaponId, string activeSkillsCsv, int weaponTier, int maxAmmo, int weaponReserve = 0)
    {
        if (!_playerStates.ContainsKey(id))
            _playerStates[id] = new PlayerState();

        var state = _playerStates[id];
        state.Score = score;
        state.Money = money;
        state.Health = health;
        state.ActiveSkills.Clear();
        if (!string.IsNullOrWhiteSpace(activeSkillsCsv))
        {
            foreach (string rawSkill in activeSkillsCsv.Split(',', System.StringSplitOptions.RemoveEmptyEntries | System.StringSplitOptions.TrimEntries))
                state.ActiveSkills.Add(rawSkill);
        }
        if (armor) state.ActiveSkills.Add("armor_plating");
        if (radar) state.ActiveSkills.Add("fare_radar");
        state.NitrousCharges = nitrous;
        state.CurrentWeapon = weaponClass < 0 ? null : new Weapon
        {
            Class = (WeaponClass)weaponClass, Ammo = weaponAmmo, WeaponId = weaponId ?? "",
            Tier = weaponTier, MaxAmmo = maxAmmo, Reserve = Mathf.Max(0, weaponReserve)
        };
    }

    // --- Customer archetypes + data structures ---

    public enum CustomerDistance { Near, Moderate, Far }
    public enum CustomerWealth { Low, Medium, High }
    public enum CustomerArchetype { Standard, VIP, ThrillSeeker, Commuter }

    public struct CustomerData
    {
        internal FareOffer Offer;
        public int Appearance; // cosmetic continuity from curb to seat
        public CustomerDistance Distance;
        public CustomerWealth Wealth;
        public CustomerArchetype Archetype;
        public int MaxAcceptableDamage;
        public int GroupSize;
        public float LoadTime; // 5-10s
        public float RescuedMultiplier;
        public bool IsGolden;
        public int DistrictIndex;
    }

    // --- Weapon classes + inventory ---

    public enum WeaponClass { Rocket, Assault, Special }

    public class Weapon
    {
        public WeaponClass Class;
        public int Ammo;
        public int Reserve;
        public int MaxAmmo = 6;
        public int Tier = 1;
        public string WeaponId = "";
        public bool IsDepleted => Ammo <= 0 && Reserve <= 0;
        public string DisplayName => !string.IsNullOrEmpty(WeaponId)
            ? WeaponCatalog.GetShortLabel(WeaponId)
            : Class == WeaponClass.Rocket ? "ROCKET" : Class == WeaponClass.Assault ? "ASSAULT" : "SPECIAL";
    }

    public bool ShouldSpawnWeapon(Vector3 pos, float depotDistThreshold = 30f)
    {
        return pos.Length() > depotDistThreshold;
    }

    public void AwardPayout(int id, int amount)
    {
        if (_playerStates.TryGetValue(id, out var state))
        {
            state.Money += amount;
            state.Score += amount;
            SyncPlayerState(id, state.Score, state.Money, state.Health);
        }
    }

    // Armor and light impacts can leave damaged panels at full HP. Both the
    // shop and the pit menu quote the same eligibility as settlement.
    internal bool NeedsRepair(int id)
    {
        if (!_playerStates.TryGetValue(id, out var state)) return false;
        if (state.Health < state.MaxHealth) return true;
        var kart = GetKart(id);
        return IsInstanceValid(kart) && (kart.GetMissingPanels() != 0 || kart.GetCabDents() != Vector4.Zero);
    }

    public bool TryPurchaseRepair(int id, int cost)
    {
        if (cost >= 0 && _playerStates.TryGetValue(id, out var state) && state.Money >= cost && NeedsRepair(id))
        {
            state.Money -= cost;
            state.Health = state.MaxHealth;
            _playerKarts.GetValueOrDefault(id)?.RestoreCab();
            SyncPlayerState(id, state.Score, state.Money, state.Health);
            if (Multiplayer.IsServer() && id == 1)
                TaxiMode.Instance?.RecordPaidRepair(id);
            return true;
        }
        return false;
    }

    public bool HasSkill(int id, string skillId)
        => !string.IsNullOrEmpty(skillId) && _playerStates.TryGetValue(id, out var state) && state.ActiveSkills.Contains(skillId);

    public bool CanInstallPassive(int id)
    {
        if (!_playerStates.TryGetValue(id, out var state))
            return false;
        int installCap = state.RushAccepted ? 2 : 1;
        if (IsSoloPitStopActive() && state.PassiveInstallsThisPit >= installCap)
            return false;
        return true;
    }

    public float HustleSecondsLeft(int id)
    {
        return _playerStates.TryGetValue(id, out var state) ? Mathf.Max(0f, state.HustleSecondsRemaining) : 0f;
    }

    public bool ReserveNextFare(int id)
    {
        if (!_playerStates.TryGetValue(id, out var state))
            return false;
        if (!IsSoloPitStopActive() || !TaxiMode.Instance.DispatchEnabled || id != 1)
            return false;
        if (state.NextFareReserved)
            return false;
        if (state.RushAccepted)
            return false;
        const int cost = 250;
        if (state.Money < cost)
            return false;

        state.Money -= cost;
        state.NextFareReserved = true;
        SyncPlayerState(id, state.Score, state.Money, state.Health);
        return true;
    }

    public bool HasReservation(int id)
    {
        return _playerStates.TryGetValue(id, out var state) && state.NextFareReserved;
    }

    public bool ConsumeReservation(int id)
    {
        if (!_playerStates.TryGetValue(id, out var state) || !state.NextFareReserved)
            return false;
        state.NextFareReserved = false;
        return true;
    }

    public bool TryAcceptRush(int id)
    {
        if (!_playerStates.TryGetValue(id, out var state))
            return false;
        if (id != 1)
            return false;
        if (!IsSoloPitStopActive() || TaxiMode.Instance?.DispatchEnabled != true)
            return false;
        if (state.PassiveInstallsThisPit != 1)
            return false;
        if (state.NextFareReserved || state.RushAccepted)
            return false;

        state.RushAccepted = true;
        return true;
    }

    public bool HasRush(int id)
    {
        return _playerStates.TryGetValue(id, out var state) && state.RushAccepted;
    }

    public bool ConsumeRush(int id)
    {
        if (!_playerStates.TryGetValue(id, out var state) || !state.RushAccepted)
            return false;
        state.RushAccepted = false;
        return true;
    }

    public bool TrySwapPassive(int id, string oldSkillId, string newSkillId)
    {
        if (!_playerStates.TryGetValue(id, out var state))
            return false;
        if (!IsSoloPitStopActive())
            return false;
        if (GetPassiveSkillCount(id) < SkillCatalog.MaxPassiveSkillsPerRun)
            return false;
        int swapCap = state.RushAccepted ? 2 : 1;
        if (state.PassiveInstallsThisPit >= swapCap)
            return false;

        var oldDef = SkillCatalog.Find(oldSkillId);
        var newDef = SkillCatalog.Find(newSkillId);
        if (oldDef == null || newDef == null)
            return false;
        if (oldDef.Value.Consumable || newDef.Value.Consumable)
            return false;
        if (string.Equals(oldDef.Value.Id, newDef.Value.Id, System.StringComparison.Ordinal))
            return false;
        if (!state.ActiveSkills.Contains(oldDef.Value.Id))
            return false;
        if (state.ActiveSkills.Contains(newDef.Value.Id))
            return false;

        // Atomic swap: remove old, clear its side effects, add new, apply new side effects.
        state.ActiveSkills.Remove(oldDef.Value.Id);
        ReconcilePassiveRemoval(state, oldDef.Value.Id);

        state.ActiveSkills.Add(newDef.Value.Id);
        ApplyPassiveInstallSideEffects(state, newDef.Value.Id);

        state.PassiveInstallsThisPit++;
        SyncPlayerState(id, state.Score, state.Money, state.Health);
        return true;
    }

    private static void ApplyPassiveInstallSideEffects(PlayerState state, string skillId)
    {
        if (string.Equals(skillId, "auto_flare", System.StringComparison.Ordinal))
            state.AutoFlareAvailable = true;
    }

    private static void ReconcilePassiveRemoval(PlayerState state, string skillId)
    {
        switch (skillId)
        {
            case "auto_flare":
                state.AutoFlareAvailable = false;
                break;
            case "surge_meter":
                state.SurgeStreak = 0;
                state.FareCrashed = false;
                break;
            case "double_fare_rig":
                state.TrunkFares.Clear();
                break;
        }
    }

    // Compare with a sorted snapshot from GetActiveSkills without copying the
    // set or assuming that an unchanged skill count means identical skills.
    internal bool HasSameSkills(int id, string[] snapshot)
    {
        if (!_playerStates.TryGetValue(id, out var state)) return snapshot.Length == 0;
        if (snapshot.Length != state.ActiveSkills.Count) return false;
        foreach (var skill in snapshot)
            if (!state.ActiveSkills.Contains(skill)) return false;
        return true;
    }

    public string[] GetActiveSkills(int id)
    {
        if (!_playerStates.TryGetValue(id, out var state) || state.ActiveSkills.Count == 0)
            return System.Array.Empty<string>();
        var list = new string[state.ActiveSkills.Count];
        state.ActiveSkills.CopyTo(list);
        System.Array.Sort(list, System.StringComparer.Ordinal);
        return list;
    }

    public int GetPassiveSkillCount(int id)
    {
        if (!_playerStates.TryGetValue(id, out var state))
            return 0;
        int count = 0;
        foreach (string skill in state.ActiveSkills)
        {
            if (SkillCatalog.IsPassive(skill))
                count++;
        }
        return count;
    }

    public float GetSurgeMultiplier(int id)
    {
        if (!_playerStates.TryGetValue(id, out var state) || !state.ActiveSkills.Contains("surge_meter"))
            return 1.0f;
        return SkillCatalog.SurgeMultiplier(state.SurgeStreak);
    }

    public int GetPitRerollCount(int id) => _playerStates.TryGetValue(id, out var state) ? state.PitRerolls : 0;

    public bool TryPurchaseSkill(int id, string skillId, int costOverride = -1)
    {
        var def = SkillCatalog.Find(skillId);
        if (def == null || !_playerStates.TryGetValue(id, out var state))
            return false;

        int cost = costOverride >= 0 ? costOverride : def.Value.Cost;
        if (state.Money < cost)
            return false;

        if (def.Value.Id == "nitrous_pack")
        {
            if (state.NitrousCharges >= 3)
                return false;
            state.Money -= cost;
            state.NitrousCharges = Mathf.Min(3, state.NitrousCharges + 3);
        }
        else
        {
            if (state.ActiveSkills.Contains(def.Value.Id))
                return false;
            if (GetPassiveSkillCount(id) >= SkillCatalog.MaxPassiveSkillsPerRun)
                return false;
            int installCap = state.RushAccepted ? 2 : 1;
            if (IsSoloPitStopActive() && state.PassiveInstallsThisPit >= installCap)
                return false;
            state.Money -= cost;
            state.ActiveSkills.Add(def.Value.Id);
            if (def.Value.Id == "auto_flare")
                state.AutoFlareAvailable = true;
            if (IsSoloPitStopActive())
                state.PassiveInstallsThisPit++;
        }

        RunRecordManager.RecordSkillDraftPurchased();
        SyncPlayerState(id, state.Score, state.Money, state.Health);
        return true;
    }

    public bool TryRerollPitStop(int id)
    {
        if (!CanInstallPassive(id) || !_playerStates.TryGetValue(id, out var state) || state.Money < SkillCatalog.RerollCost)
            return false;

        state.Money -= SkillCatalog.RerollCost;
        state.PitRerolls++;
        SyncPlayerState(id, state.Score, state.Money, state.Health);
        return true;
    }

    public bool TryConsumeAutoFlare(int id)
    {
        if (_playerStates.TryGetValue(id, out var state) && state.ActiveSkills.Contains("auto_flare") && state.AutoFlareAvailable)
        {
            state.AutoFlareAvailable = false;
            return true;
        }
        return false;
    }

    public bool CanQueueTrunkFare(int id)
        => _playerStates.TryGetValue(id, out var state) && state.ActiveSkills.Contains("double_fare_rig") && state.TrunkFares.Count == 0;

    public int GetTrunkFareCount(int id)
        => _playerStates.TryGetValue(id, out var state) ? state.TrunkFares.Count : 0;

    public bool TryQueueTrunkFare(int id, CustomerData fare)
    {
        if (!CanQueueTrunkFare(id))
            return false;
        _playerStates[id].TrunkFares.Enqueue(fare);
        return true;
    }

    public bool TryDequeueTrunkFare(int id, out CustomerData fare)
    {
        if (_playerStates.TryGetValue(id, out var state) && state.TrunkFares.Count > 0)
        {
            fare = state.TrunkFares.Dequeue();
            return true;
        }
        fare = default;
        return false;
    }

    public void RecordCrashForSurge(int id)
    {
        if (_playerStates.TryGetValue(id, out var state))
        {
            state.FareCrashed = true;
            state.SurgeStreak = 0;
        }
    }

    public void ResetSurgeOnBailout(int id)
    {
        if (_playerStates.TryGetValue(id, out var state))
        {
            state.SurgeStreak = 0;
            state.FareCrashed = true;
        }
    }

    public bool ConsumeMeterHustleBonus(int id)
    {
        Kart kart = _playerKarts.GetValueOrDefault(id);
        if (kart == null || kart.VehicleOption != 0)
            return false;

        if (_playerStates.TryGetValue(id, out var state) && state.HustleSecondsRemaining > 0f)
        {
            state.HustleSecondsRemaining = 0f;
            state.LastDropoffMs = 0;
            return true;
        }

        // Legacy fallback for non-timer contexts.
        if (_playerStates.TryGetValue(id, out state) && state.LastDropoffMs > 0)
        {
            ulong elapsed = Time.GetTicksMsec() - state.LastDropoffMs;
            state.LastDropoffMs = 0;
            return elapsed <= 15000;
        }
        return false;
    }

    public bool TryPurchaseArmor(int id, int cost) => TryPurchaseSkill(id, "armor_plating", cost);
    public bool TryPurchaseNitrous(int id, int cost) => TryPurchaseSkill(id, "nitrous_pack", cost);
    public bool TryPurchaseRadar(int id, int cost) => TryPurchaseSkill(id, "fare_radar", cost);

    public bool TryGrantNitrous(int id, int amount, int maxCharges = 3)
    {
        if (amount <= 0 || !_playerStates.TryGetValue(id, out var state))
            return false;

        int next = Mathf.Min(maxCharges, state.NitrousCharges + amount);
        if (next == state.NitrousCharges)
            return false;

        state.NitrousCharges = next;
        SyncPlayerState(id, state.Score, state.Money, state.Health);
        return true;
    }

    public bool HasArmorPlating(int id) => HasSkill(id, "armor_plating");
    public int GetNitrousCharges(int id) => _playerStates.TryGetValue(id, out var state) ? state.NitrousCharges : 0;
    public bool HasFareRadar(int id) => HasSkill(id, "fare_radar");

    public bool TryUseNitrousCharge(int id)
    {
        if (_playerStates.TryGetValue(id, out var state) && state.NitrousCharges > 0)
        {
            state.NitrousCharges--;
            return true;
        }
        return false;
    }

    public Weapon GetPlayerWeapon(int id) => _playerStates.TryGetValue(id, out var state) ? state.CurrentWeapon : null;

    public bool HasPlayerWeapon(int id) => GetPlayerWeapon(id) != null;

    /// <summary>
    /// Authority-side weapon change. The broadcast carries the weapon and its ammo so clients
    /// stop guessing what the owner is holding.
    /// </summary>
    public void SetPlayerWeapon(int id, Weapon weapon)
    {
        if (_playerStates.TryGetValue(id, out var state))
            state.CurrentWeapon = weapon;

        SyncWeaponState(id);
    }

    /// <summary>
    /// Republishes the stored weapon and ammo after an authority-side change that only spends
    /// a round, so clients track the magazine instead of counting their own shots.
    /// </summary>
    public void SyncWeaponState(int id)
    {
        if (_playerStates.TryGetValue(id, out var state))
            SyncPlayerState(id, state.Score, state.Money, state.Health);
    }

    public bool TryPurchaseAmmo(int id, int cost)
    {
        if (cost < 0 || !_playerStates.TryGetValue(id, out var state) || state.CurrentWeapon == null || state.Money < cost)
            return false;
        int maxAmmo = Mathf.Max(state.CurrentWeapon.MaxAmmo, state.CurrentWeapon.Ammo);
        int maxReserve = WeaponRules.Resolve(state.CurrentWeapon.WeaponId, state.CurrentWeapon.Tier).ReserveAmmo;
        if (state.CurrentWeapon.Ammo >= maxAmmo && state.CurrentWeapon.Reserve >= maxReserve)
            return false;
        state.Money -= cost;
        state.CurrentWeapon.Ammo = maxAmmo;
        state.CurrentWeapon.Reserve = Mathf.Max(state.CurrentWeapon.Reserve, maxReserve);
        SyncWeaponState(id);
        return true;
    }

    public bool TryPurchaseAmmo(int id, Weapon w, int cost) => TryPurchaseAmmo(id, cost);

    public bool EquipCraftedWeapon(int id, string weaponId, int tier)
    {
        if (!_playerStates.TryGetValue(id, out var state))
            return false;
        var def = WeaponCatalog.Find(weaponId);
        if (def == null)
            return false;
        int clampedTier = Mathf.Clamp(tier, 1, 2);
        ResolvedWeaponStats stats = WeaponRules.Resolve(def.Value.Id, clampedTier);
        int baseAmmo = Mathf.Max(1, stats.MagazineSize);
        state.CurrentWeapon = new Weapon
        {
            Class = WeaponClass.Special,
            WeaponId = def.Value.Id,
            Tier = clampedTier,
            Ammo = baseAmmo,
            MaxAmmo = baseAmmo,
            Reserve = Mathf.Max(0, stats.ReserveAmmo)
        };
        SyncWeaponState(id);
        return true;
    }

    /// <summary>
    /// Generic authority-side equip for pickup/drop/combat tooling. Economy-gated
    /// crafting keeps using EquipCraftedWeapon; this method only fills the resolved
    /// magazine/reserve and emits the normal replicated weapon state.
    /// </summary>
    public bool EquipWeapon(int id, string weaponId, int tier = 1)
    {
        if (!_playerStates.TryGetValue(id, out var state) || !WeaponRules.IsKnown(weaponId))
            return false;
        int clampedTier = Mathf.Clamp(tier, 1, 2);
        ResolvedWeaponStats stats = WeaponRules.Resolve(weaponId, clampedTier);
        WeaponClass weaponClass = stats.Id == WeaponCatalog.ProblemRpg
            ? WeaponClass.Rocket
            : stats.WieldStyle == WeaponWieldStyle.CabGadget
                ? WeaponClass.Special
                : WeaponClass.Assault;
        state.CurrentWeapon = new Weapon
        {
            Class = weaponClass,
            WeaponId = stats.Id,
            Tier = clampedTier,
            Ammo = Mathf.Max(1, stats.MagazineSize),
            MaxAmmo = Mathf.Max(1, stats.MagazineSize),
            Reserve = Mathf.Max(0, stats.ReserveAmmo)
        };
        SyncWeaponState(id);
        return true;
    }

    public bool AddNudgeCharge(int id)
    {
        if (!_playerStates.TryGetValue(id, out var state))
            return false;

        if (state.CurrentWeapon != null &&
            !state.CurrentWeapon.IsDepleted &&
            state.CurrentWeapon.WeaponId == "emp_shunt")
        {
            return false;
        }

        state.CurrentWeapon = new Weapon
        {
            Class = WeaponClass.Special,
            WeaponId = "emp_shunt",
            Ammo = 1
        };
        SyncWeaponState(id);
        _playerKarts.GetValueOrDefault(id)?.TriggerSpeechBubble("ARMED: EMP SHUNT [1]");
        return true;
    }

    public void EnsureGunnerWeapon(int id)
    {
        if (!_playerStates.TryGetValue(id, out var state))
            return;

        if (state.CurrentWeapon != null && !state.CurrentWeapon.IsDepleted)
            return;

        bool preferRpg = (id + (TaxiMode.Instance?.ShiftNumber ?? 1)) % 2 == 0;
        string weaponId = preferRpg ? WeaponCatalog.ProblemRpg : WeaponCatalog.RattleMg;
        ResolvedWeaponStats stats = WeaponRules.Resolve(weaponId, 1);
        state.CurrentWeapon = new Weapon
        {
            Class = preferRpg ? WeaponClass.Rocket : WeaponClass.Assault,
            WeaponId = weaponId,
            Tier = 1,
            Ammo = stats.MagazineSize,
            MaxAmmo = stats.MagazineSize,
            Reserve = stats.ReserveAmmo
        };
        SyncWeaponState(id);
    }
}
