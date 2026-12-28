using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Scene-level owner for the surviving combat slice. It wires the local driver's
/// stance and aim rig to the shared weapon runtime, damage service, pooled shots
/// and HUD. GameManager creates one child; Kart keeps its existing physics and
/// game-facing methods and delegates new weapon actions here.
/// </summary>
public partial class CombatDirector : Node
{
    public static CombatDirector Instance { get; private set; }

    public DamageService Damage { get; private set; }
    public BlastResolver Blasts { get; private set; }
    public ProjectilePool Projectiles { get; private set; }
    public DestructibleWorld Destructibles { get; private set; }
    public AimSolver Aim { get; private set; }
    public CombatHud Hud { get; private set; }
    public StanceController LocalStance => _stance;
    public AimSolution CurrentAimSolution => _solution;
    public int ShotCount { get; private set; }
    public int AiShotCount { get; private set; }
    public Vector3 LastAiAimPoint { get; private set; }
    public float LastAiAimErrorDegrees { get; private set; }
    public bool LastAiShotHandledBySharedPath { get; private set; }
    public int LastAiShooterPeerId { get; private set; } = -1;
    public int LastAiTargetPeerId { get; private set; } = -1;
    public string LastAiDeclineReason { get; private set; } = string.Empty;

    public int GetShotCount() => ShotCount;
    public int GetAiShotCount() => AiShotCount;
    public Vector3 GetLastAiAimPoint() => LastAiAimPoint;
    public float GetLastAiAimErrorDegrees() => LastAiAimErrorDegrees;
    public bool GetLastAiShotHandledBySharedPath() => LastAiShotHandledBySharedPath;
    public int GetLastAiShooterPeerId() => LastAiShooterPeerId;
    public int GetLastAiTargetPeerId() => LastAiTargetPeerId;
    public string GetLastAiDeclineReason() => LastAiDeclineReason;
    public int GetLocalStanceKind() => _stance != null ? (int)_stance.CurrentStance : (int)CombatStance.Driving;
    public bool HasActiveDriverActor() => _localActor != null && GodotObject.IsInstanceValid(_localActor) && _localActor.IsActive;
    public Vector3 GetActiveDriverPosition() => _localActor != null && GodotObject.IsInstanceValid(_localActor) ? _localActor.GlobalPosition : Vector3.Zero;
    public float GetActiveDriverYaw() => _localActor != null && GodotObject.IsInstanceValid(_localActor) ? _localActor.GlobalRotation.Y : 0.0f;
    public float GetLocalAimYaw() => _aimYaw;
    public void SetLocalAimYaw(float yaw) { _aimYaw = yaw; _aimPitch = 0.0f; _aimInitialized = true; _aimInput.ClearOverride(); }
    public void SetLocalAimAngles(float yaw, float pitch)
    {
        _aimYaw = yaw;
        _aimPitch = Mathf.Clamp(pitch, AimPitchMin, AimPitchMax);
        _aimInitialized = true;
        // Keep the explicit test/helper aim stable long enough for scripted shots.
        _aimInput.SuspendAssist(2.0f);
    }
    public int GetAimInputMode() => (int)_aimInput.Mode;
    /// <summary>GDScript-callable control centre for input tests and rendered galleries.</summary>
    public Vector2 GetTouchControlCenter(int kind)
    {
        Vector2 size = GetViewport()?.GetVisibleRect().Size ?? Vector2.Zero;
        _touchControls.EnsureLayout(size);
        Rect2 rect = (CombatTouchControls.ControlKind)kind switch
        {
            CombatTouchControls.ControlKind.Fire => _touchControls.FireRect,
            CombatTouchControls.ControlKind.ExitCab => _touchControls.ExitRect,
            CombatTouchControls.ControlKind.Reload => _touchControls.ReloadRect,
            CombatTouchControls.ControlKind.Gadget => _touchControls.GadgetRect,
            _ => default,
        };
        return rect.GetCenter();
    }
    public int GetBreakableCount() => Destructibles != null ? Destructibles.RegisteredPropCount : 0;
    public int GetBrokenBreakableCount() => Destructibles != null ? Destructibles.BrokenPropCount : 0;
    public int GetActiveDebrisCount() => Destructibles != null ? Destructibles.ActiveDebrisCount : 0;

    // Read-only network state used by the two-instance smoke and diagnostics.
    public int GetPeerStanceKind(int peerId)
        => _peerCombat.TryGetValue(peerId, out PeerCombat pc) && pc.Stance != null && GodotObject.IsInstanceValid(pc.Stance)
            ? (int)pc.Stance.CurrentStance
            : -1;
    public int GetPeerMagazine(int peerId) => _game?.GetPlayerWeapon(peerId)?.Ammo ?? -1;
    public int GetPeerReserve(int peerId) => _game?.GetPlayerWeapon(peerId)?.Reserve ?? -1;
    public int GetPeerDriverHealth(int peerId)
        => _peerCombat.TryGetValue(peerId, out PeerCombat pc) && pc.Actor != null && GodotObject.IsInstanceValid(pc.Actor)
            ? pc.Actor.Health
            : -1;
    public float GetPeerAimYaw(int peerId)
        => _peerCombat.TryGetValue(peerId, out PeerCombat pc) ? pc.AimYaw : 0.0f;
    public float GetPeerAimPitch(int peerId)
        => _peerCombat.TryGetValue(peerId, out PeerCombat pc) ? pc.AimPitch : 0.0f;
    public bool HasPeerCombat(int peerId) => _peerCombat.ContainsKey(peerId);
    public bool HasPeerDriverActor(int peerId)
        => _peerCombat.TryGetValue(peerId, out PeerCombat pc) && pc.Actor != null
           && GodotObject.IsInstanceValid(pc.Actor) && pc.Actor.IsActive;
    public Vector3 GetPeerDriverPosition(int peerId)
        => _peerCombat.TryGetValue(peerId, out PeerCombat pc) && pc.Actor != null && GodotObject.IsInstanceValid(pc.Actor)
            ? pc.Actor.GlobalPosition
            : Vector3.Zero;
    public float GetPeerDriverYaw(int peerId)
        => _peerCombat.TryGetValue(peerId, out PeerCombat pc) && pc.Actor != null && GodotObject.IsInstanceValid(pc.Actor)
            ? pc.Actor.GlobalRotation.Y
            : 0.0f;
    public bool HasPeerDriverTarget(int peerId)
        => _peerCombat.TryGetValue(peerId, out PeerCombat pc) && pc.HasReplicatedDriverTarget;
    public Vector3 GetPeerDriverTarget(int peerId)
        => _peerCombat.TryGetValue(peerId, out PeerCombat pc) ? pc.ReplicatedDriverTarget : Vector3.Zero;
    public float GetPeerDriverTargetYaw(int peerId)
        => _peerCombat.TryGetValue(peerId, out PeerCombat pc) ? pc.ReplicatedDriverYaw : 0.0f;
    public int GetPeerDriverMoveSequence(int peerId)
        => _peerCombat.TryGetValue(peerId, out PeerCombat pc) ? pc.LastAppliedDriverMoveSequence : -1;
    public int ActiveOilReplicaCount => CountOilHazards(visualOnly: true);
    public int ActiveOilHazardCount => CountOilHazards(visualOnly: false);
    public int GetActiveOilReplicaCount() => ActiveOilReplicaCount;
    public int GetActiveOilHazardCount() => ActiveOilHazardCount;

    private int CountOilHazards(bool visualOnly)
    {
        Node root = GetTree()?.CurrentScene ?? this;
        if (root == null || !GodotObject.IsInstanceValid(root))
            return 0;
        int count = 0;
        CountOilHazardsRecursive(root, visualOnly, ref count);
        return count;
    }

    private static void CountOilHazardsRecursive(Node node, bool visualOnly, ref int count)
    {
        if (node is OilSlickHazard hazard && GodotObject.IsInstanceValid(hazard) && hazard.VisualOnly == visualOnly)
            count++;
        Godot.Collections.Array<Node> children = node.GetChildren();
        for (int i = 0; i < children.Count; i++)
            CountOilHazardsRecursive(children[i], visualOnly, ref count);
    }

    private const float AimMouseSensitivity = 0.0026f;
    private const float AimPitchSensitivity = 0.0022f;
    private const float AimPitchMin = -0.55f;
    private const float AimPitchMax = 0.65f;
    private const float GunOutYawLimit = 1.22f;
    private const float AimRefreshSeconds = 1.0f / 30.0f;

    private GameManager _game;
    private Kart _localKart;
    private readonly List<int> _tickPeerIds = new();
    private readonly List<int> _serverPeerIds = new();
    private readonly List<int> _clientPeerIds = new();
    private readonly List<int> _targetPeerIds = new();
    private readonly List<int> _acquirePeerIds = new();
    private readonly List<int> _pulsePeerIds = new();
    private static readonly StringName CombatPickupsGroup = new("combat_pickups");
    // Cached action names: the string -> StringName conversion allocates on every
    // call, so the per-tick input reads must pass prebuilt names.
    private static readonly StringName AimAction = new("aim_weapon");
    private static readonly StringName FireAction = new("fire_weapon");
    private static readonly StringName ExitAction = new("leave_vehicle");
    private static readonly StringName GadgetAction = new("use_gadget");
    private static readonly StringName ReloadAction = new("reload_weapon");
    private static readonly StringName MoveLeftAction = new("move_left");
    private static readonly StringName MoveRightAction = new("move_right");
    private static readonly StringName MoveBackwardAction = new("move_backward");
    private static readonly StringName MoveForwardAction = new("move_forward");
    private static readonly StringName AimLeftAction = new("aim_left");
    private static readonly StringName AimRightAction = new("aim_right");
    private static readonly StringName AimUpAction = new("aim_up");
    private static readonly StringName AimDownAction = new("aim_down");
    private DriverRig _localRig;
    private DriverActor _localActor;
    private StanceController _stance;
    private CombatHud _hud;
    private readonly ShotResolver _shotResolver = new();
    private readonly Dictionary<int, WeaponRuntime> _runtimes = new();
    private readonly AimTarget[] _targets = new AimTarget[AimSolver.MaxCandidates];
    private Godot.Collections.Array<Node> _pickupCache;
    private int _pickupCacheCount = -1;
    private int _targetCount;
    private int _shotSequence;
    private int _currentTargetRoot = -1;
    private int _currentTargetPart = -1;
    private AimSolution _solution;
    private float _aimYaw;
    private float _aimPitch;
    private float _aimRefreshTimer;
    private bool _aimInitialized;
    private readonly CombatAimInput _aimInput = new();
    private CombatVfx _combatVfx;
    private CombatFeedback _combatFeedback;
    private readonly CombatTouchControls _touchControls = new();
    private Vector2 _touchAimLast;
    private bool _touchFirePressed;
    private bool _touchReloadPressed;
    private bool _touchGadgetPressed;
    private bool _capturedPointer;
    private bool _uiBlocking;
    private bool _lastFireHeld;
    private bool _lastFirePressed;
    private bool _wasGadgetDown;
    private bool _gadgetPressedForRuntime;
    private int _gadgetCooldownPeer = -1;
    private float _gadgetCooldown;
    private bool _initialized;
    private bool _servicesReady;
    private bool _streetBreakablesSpawned;

    // --- live-network combat bridge (never allocated in solo/offline) ---
    private sealed class PeerCombat
    {
        public int PeerId;
        public Kart Kart;
        public DriverRig Rig;
        public DriverActor Actor;
        public StanceController Stance;
        public bool SharedLocalStance;
        public float AimYaw;
        public float AimPitch;
        public int StanceGeneration;
        public bool QuickFireReleasePending;
        public CombatStance LastBroadcastStance = (CombatStance)(-1);
        public bool LastBroadcastDriverActive;
        public string LastBroadcastWeaponId = string.Empty;
        public bool LastBroadcastAutomatic;
        public int LastDriverHealth = -1;
        public int LastAppliedStanceGeneration = -1;
        public int LastAppliedDriverMoveSequence = -1;
        public Vector3 ReplicatedDriverTarget;
        public float ReplicatedDriverYaw;
        public bool HasReplicatedDriverTarget;
    }

    private NetworkCombatBridge _network;
    private readonly CityCombatBridgeBinding _cityBridgeBinding = new();
    private readonly Dictionary<int, PeerCombat> _peerCombat = new();
    private bool _netLastAim;
    private bool _netLastFire;
    private bool _netLastExit;
    private bool _netLastGadget;
    private Vector2 _netLastMove;
    private float _netAimSendTimer;
    private int _localWeaponGeneration;

    public override void _Ready()
    {
        Instance = this;
    }

    public override void _ExitTree()
    {
        ReleasePointerCapture();
        if (_stance != null)
        {
            _stance.StanceChanged -= OnLocalStanceChanged;
            _stance.ShotRequested -= OnLocalShotRequested;
            _stance.CabPenaltyRequested -= OnLocalCabPenaltyRequested;
        }
        if (Projectiles != null)
        {
            Projectiles.ProjectileImpact -= OnProjectileImpact;
            Projectiles.BlastResolved -= OnBlastResolved;
        }
        _combatFeedback?.Detach();
        _combatFeedback?.Dispose();
        _combatFeedback = null;
        _combatVfx = null;
        _cityBridgeBinding.Dispose();
        _shotResolver.Dispose();
        DestructibleProp.ReleaseFallbackCache();
        StreetBreakableKit.ReleaseCaches();
        if (Instance == this)
            Instance = null;
    }

    public void Initialize(GameManager game)
    {
        if (_initialized)
            return;
        _initialized = true;
        _game = game;
    }

    private void EnsureDestructibleWorld()
    {
        if (Destructibles != null && GodotObject.IsInstanceValid(Destructibles))
            return;
        Destructibles = new DestructibleWorld { Name = "DestructibleWorld" };
        AddChild(Destructibles);
    }

    /// <summary>
    /// Builds combat-only services, the driver rig, and HUD on the first combat
    /// input. Ordinary driving and Endless Road keep the baseline scene graph and
    /// do not pay for hidden weapons, pooled projectiles or target solvers.
    /// </summary>
    private void EnsureCombatServices()
    {
        if (_servicesReady)
            return;
        _servicesReady = true;
        Damage = new DamageService { Name = "DamageService" };
        AddChild(Damage);
        Damage.Initialize();

        Blasts = new BlastResolver { Name = "BlastResolver", DamageService = Damage };
        AddChild(Blasts);
        Blasts.Initialize();

        Projectiles = new ProjectilePool
        {
            Name = "ProjectilePool",
            DamageService = Damage,
            BlastResolver = Blasts
        };
        AddChild(Projectiles);
        Projectiles.Initialize();
        Projectiles.ProjectileImpact += OnProjectileImpact;
        Projectiles.BlastResolved += OnBlastResolved;

        _combatVfx = new CombatVfx { Name = "CombatVfx" };
        AddChild(_combatVfx);
        _combatFeedback = new CombatFeedback(_combatVfx);
        _combatFeedback.Attach(_shotResolver, Projectiles);
        _combatFeedback.IsLocalSourcePeer = peerId => _localKart != null && GodotObject.IsInstanceValid(_localKart) && peerId == _localKart.OwnerPeerId;
        _combatFeedback.LocalHitConfirmed = lethal => _hud?.ConfirmHit(lethal);

        Aim = new AimSolver { Name = "AimSolver" };
        AddChild(Aim);

        _hud = new CombatHud { Name = "CombatHud" };
        AddChild(_hud);
        _hud.SetTouchControls(_touchControls);
        Hud = _hud;

        _localRig = new DriverRig { Name = "LocalDriverRig" };
        AddChild(_localRig);

        _localActor = new DriverActor { Name = "LocalDriverActor" };
        _localActor.AssignDamageRootId(1001);
        AddChild(_localActor);

        _stance = new StanceController { Name = "LocalStance" };
        AddChild(_stance);
        _stance.Configure(null, _localRig, _localActor, null, null);
        _stance.StanceChanged += OnLocalStanceChanged;
        _stance.ShotRequested += OnLocalShotRequested;
        _stance.CabPenaltyRequested += OnLocalCabPenaltyRequested;
        if (_localKart != null && GodotObject.IsInstanceValid(_localKart))
        {
            _localActor.AssignDamageRootId(_localKart.OwnerPeerId + 1000);
            _stance.Configure(_localKart, _localRig, _localActor, null, null);
            _localKart.CombatStance = _stance;
        }
    }

    /// <summary>Called by the UI shell when pause/menu screens start or stop blocking input.</summary>
    public void SetUiBlocking(bool blocking)
    {
        _uiBlocking = blocking;
        if (blocking)
        {
            _stance?.SetAimHeld(false);
            _stance?.SetFireHeld(false);
            _stance?.SetExitHeld(false);
            ClearTouchControlState();
            _hud?.HideCombat();
            ReleasePointerCapture();
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut || what == NotificationWMWindowFocusOut)
        {
            ClearTouchControlState();
            if (_stance != null && GodotObject.IsInstanceValid(_stance))
            {
                _stance.SetAimHeld(false);
                _stance.SetFireHeld(false);
                _stance.SetExitHeld(false);
            }
            ReleasePointerCapture();
        }
    }

    private void ClearTouchControlState()
    {
        _touchControls.ClearPointers();
        _touchFirePressed = false;
        _touchReloadPressed = false;
        _touchGadgetPressed = false;
    }

    public void ReleasePointerCapture()
    {
        if (!_capturedPointer)
            return;
        _capturedPointer = false;
        if (!IsHeadless())
            Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    /// <summary>Clears transient pools and restores street breakables for a new run/shift.</summary>
    public void ResetCombatRound()
    {
        Projectiles?.ClearAll();
        _combatFeedback?.Clear();
        _combatVfx?.Clear();
        _peerCombat.Clear();
        // Reset bridge channels before the world reset so the resulting sparse
        // deltas still reach connected clients. Break revisions stay monotonic
        // on the server; a client clears its own ledger before rejoining.
        _network?.ResetNetworkState();
        if (Destructibles != null && GodotObject.IsInstanceValid(Destructibles))
        {
            Destructibles.Visible = true;
            Destructibles.ResetAll();
        }
        // Both peers reset on a new run/shift; untouched buildings keep their
        // original instances and no per-building reset cost is paid.
        TrackBuilder.Instance?.CityBlockDestruction?.ResetAll();
        TrackBuilder.Instance?.LandmarkDestruction?.ResetAll();
        _currentTargetRoot = -1;
        _currentTargetPart = -1;
        _solution = default;
        _pickupCache = null;
        _pickupCacheCount = -1;
        _aimInput.ClearOverride();
        _touchControls.ClearPointers();
        _touchFirePressed = false;
        _touchReloadPressed = false;
        _touchGadgetPressed = false;
        _wasGadgetDown = false;
        _lastFireHeld = false;
        _netLastAim = false;
        _netLastFire = false;
        _netLastExit = false;
        _netLastGadget = false;
        _netLastMove = Vector2.Zero;
        _netAimSendTimer = 0.0f;
        _hud?.ClearHitConfirmation();
    }

    /// <summary>Adds one authored street prop through the live chunk/world registry.</summary>
    public DestructibleProp SpawnWorldBreakable(StreetBreakableKind kind, Vector3 position, float yawDegrees = 0.0f)
    {
        EnsureDestructibleWorld();
        position.Y = Mathf.Max(position.Y, 0.08f);
        DestructibleProp prop = StreetBreakableKit.Build(
            kind,
            position,
            new Vector3(0.0f, yawDegrees, 0.0f),
            null,
            Destructibles);
        prop.Name = $"World_{kind}_{Destructibles.RegisteredPropCount:00}";
        Destructibles.AddChild(prop);
        return prop;
    }

    public bool HandlesLocalWeaponInput(int peerId)
    {
        if (_uiBlocking)
            return false;
        if (_localKart == null || !GodotObject.IsInstanceValid(_localKart) || _localKart.OwnerPeerId != peerId)
            return false;
        // Live play routes handheld combat through the bridge; returning true stops
        // the legacy fire path from running in parallel. Solo keeps the local path.
        if (HasLiveNetworkPeer())
            return EnsureNetworkBridge() != null;
        return true;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_localKart == null || !GodotObject.IsInstanceValid(_localKart))
            return;

        if (@event is InputEventMouseMotion motion)
        {
            if (!_capturedPointer)
                return;
            if (_aimInput.ApplyMouseMotion(motion.Relative, ref _aimYaw, ref _aimPitch, AimPitchMin, AimPitchMax))
                _aimInitialized = true;
            GetViewport()?.SetInputAsHandled();
            return;
        }

        if (@event is InputEventScreenTouch touch)
        {
            if (!touch.Pressed)
            {
                CombatTouchControls.ControlKind released = _touchControls.Release(touch.Index);
                if (released == CombatTouchControls.ControlKind.AimZone)
                {
                    // no-op: aim pointer ownership cleared by helper
                }
                return;
            }

            if (_uiBlocking || !LocalInputAllowed())
                return;

            Viewport viewport = GetViewport();
            Vector2 size = viewport != null ? viewport.GetVisibleRect().Size : Vector2.Zero;
            _touchControls.NoteTouchObserved();
            _hud?.SetTouchControls(_touchControls);
            CombatTouchControls.ControlKind kind = _touchControls.Press(touch.Index, touch.Position, size);
            switch (kind)
            {
                case CombatTouchControls.ControlKind.AimZone:
                    _touchAimLast = touch.Position;
                    _aimInput.NotifyTouch();
                    break;
                case CombatTouchControls.ControlKind.Fire:
                    _touchFirePressed = true;
                    break;
                case CombatTouchControls.ControlKind.Reload:
                    _touchReloadPressed = true;
                    break;
                case CombatTouchControls.ControlKind.Gadget:
                    _touchGadgetPressed = true;
                    break;
            }
            if (kind != CombatTouchControls.ControlKind.None)
                GetViewport()?.SetInputAsHandled();
            return;
        }

        if (@event is InputEventScreenDrag drag && _touchControls.IsAimPointer(drag.Index))
        {
            if (_uiBlocking || !LocalInputAllowed())
                return;
            Vector2 relative = drag.Relative;
            if (relative.LengthSquared() < 0.0001f)
                relative = drag.Position - _touchAimLast;
            _touchAimLast = drag.Position;
            if (_aimInput.ApplyTouchDrag(relative, ref _aimYaw, ref _aimPitch, AimPitchMin, AimPitchMax))
                _aimInitialized = true;
            GetViewport()?.SetInputAsHandled();
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        using var perf = PerfProbe.Measure(PerfHotspot.CombatTick);
        if (!_initialized || _game == null)
            return;
        float dt = (float)delta;
        EnsureLocalBinding();
        NetworkCombatBridge bridge = EnsureNetworkBridge();
        bool networked = bridge != null;
        bool networkServer = !networked || Multiplayer.IsServer();
        if (networked)
            _cityBridgeBinding.TryBind(bridge, TrackBuilder.Instance?.CityBlockDestruction, TrackBuilder.Instance?.LandmarkDestruction);
        if (Destructibles != null && GodotObject.IsInstanceValid(Destructibles))
        {
            bool endlessActive = EndlessRoadMode.Instance != null
                && EndlessRoadMode.Instance.State != EndlessRoadMode.RunState.Idle;
            Destructibles.Visible = !endlessActive;
        }
        if (_localKart == null || !GodotObject.IsInstanceValid(_localKart))
        {
            _hud?.HideCombat();
            ReleasePointerCapture();
            return;
        }
        SpawnStreetBreakablesIfNeeded();
        bool controls = LocalInputAllowed();
        bool touchAimHeld = controls && _touchControls.AimPointerActive;
        bool touchFireHeld = controls && _touchControls.FireHeld;
        bool touchExitHeld = controls && _touchControls.ExitHeld;
        bool touchFirePressed = controls && _touchFirePressed;
        bool touchReloadPressed = controls && _touchReloadPressed;
        bool touchGadgetPressed = controls && _touchGadgetPressed;

        if (!_servicesReady)
        {
            bool wantsCombat = controls &&
                (Input.IsActionPressed(AimAction) || Input.IsActionPressed(FireAction)
                 || Input.IsActionJustPressed(FireAction) || Input.IsActionPressed(ExitAction)
                 || Input.IsActionPressed(GadgetAction) || Input.IsActionJustPressed(ReloadAction)
                 || touchAimHeld || touchFireHeld || touchExitHeld
                 || touchFirePressed || touchReloadPressed || touchGadgetPressed);
            if (!wantsCombat)
                return;
            EnsureCombatServices();
        }

        TickRuntimes(dt);
        if (_stance == null)
            return;

        bool aimHeld = controls && (Input.IsActionPressed(AimAction) || touchAimHeld);
        bool fireHeld = controls && (Input.IsActionPressed(FireAction) || touchFireHeld);
        bool firePressed = controls && (Input.IsActionJustPressed(FireAction) || touchFirePressed);
        bool exitHeld = controls && (Input.IsActionPressed(ExitAction) || touchExitHeld);
        bool gadgetHeld = controls && (Input.IsActionPressed(GadgetAction) || touchGadgetPressed);
        bool reloadPressed = controls && (Input.IsActionJustPressed(ReloadAction) || touchReloadPressed);
        // One-shot touch edges are consumed after being folded into this tick's inputs.
        _touchFirePressed = false;
        _touchReloadPressed = false;
        _touchGadgetPressed = false;
        Vector2 move = controls
            ? new Vector2(Input.GetAxis(MoveLeftAction, MoveRightAction), Input.GetAxis(MoveBackwardAction, MoveForwardAction))
            : Vector2.Zero;

        WeaponRuntime runtime = GetRuntimeForPeer(_localKart.OwnerPeerId, out GameManager.Weapon weapon, out ResolvedWeaponStats stats);
        _localWeaponGeneration = WeaponGenerationKey(weapon);
        bool hasGadgetWeapon = stats != null && runtime != null && runtime.IsEquipped && stats.WieldStyle == WeaponWieldStyle.CabGadget;
        bool gadgetUsedThisTick = false;

        if (!controls || hasGadgetWeapon)
        {
            // Cab gadgets are fired through the legacy-compatible direct entry while
            // the driver remains seated. Handheld Gun-Out/Street is driven by stance events.
            if (networkServer)
            {
                _stance.SetAimHeld(false);
                _stance.SetExitHeld(exitHeld);
                _stance.SetMoveInput(Vector2.Zero);
            }
            bool triggerDown = fireHeld || gadgetHeld;
            if (controls && hasGadgetWeapon && triggerDown && !_wasGadgetDown && networkServer)
            {
                // Deployables must use the shared gadget path so a host's Oil Slick is
                // broadcast through the authoritative spawn event; other legacy gadgets
                // keep their existing direct entry.
                if (stats.FireMode == WeaponFireMode.Deployable)
                {
                    if (runtime.TryConsumeShot(true, true))
                        FireGadget(_localKart, runtime, stats);
                }
                else
                {
                    _localKart.FireWeapon();
                }
                gadgetUsedThisTick = true;
                _gadgetPressedForRuntime = true;
            }
            _wasGadgetDown = triggerDown;
            if (networkServer)
            {
                _stance.SetFireHeld(false);
                _lastFireHeld = false;
                _lastFirePressed = false;
            }
        }
        else
        {
            _wasGadgetDown = false;
            _aimInput.Tick(dt);

            if (!_aimInitialized || _stance.CurrentStance == CombatStance.Driving && !aimHeld && !fireHeld)
            {
                _aimInitialized = true;
                _aimYaw = KartYaw(_localKart);
                _aimPitch = 0.0f;
                _aimInput.ClearOverride();
                _currentTargetRoot = -1;
                _currentTargetPart = -1;
            }

            bool combatAimContext = aimHeld || fireHeld || firePressed || _stance.CurrentStance != CombatStance.Driving;
            if (controls && combatAimContext)
            {
                Vector2 stick = Input.GetVector(AimLeftAction, AimRightAction, AimUpAction, AimDownAction);
                if (_aimInput.ApplyStick(stick, dt, ref _aimYaw, ref _aimPitch, AimPitchMin, AimPitchMax))
                    _aimInitialized = true;
            }

            if (runtime != null && runtime.IsEquipped)
            {
                string weaponId = stats.Id;
                if (!string.Equals(weaponId, _lastDisplayedWeaponId, StringComparison.Ordinal) || stats.Automatic != _lastWeaponAutomatic)
                {
                    _lastDisplayedWeaponId = weaponId;
                    _lastWeaponAutomatic = stats.Automatic;
                    _stance.SetWeapon(weaponId, stats.Automatic);
                }
            }
            else if (!string.IsNullOrEmpty(_lastDisplayedWeaponId))
            {
                _lastDisplayedWeaponId = string.Empty;
                _lastWeaponAutomatic = false;
                _stance.SetWeapon(string.Empty, false);
            }

            Vector3 aimDir = ComputeAimDirection(aimHeld || _stance.CurrentStance != CombatStance.Driving);
            if (networkServer)
            {
                _stance.SetAimHeld(aimHeld || _stance.CurrentStance == CombatStance.StreetStance);
                _stance.SetFireHeld(fireHeld);
                _stance.SetExitHeld(exitHeld);
                _stance.SetMoveInput(move);
                if (reloadPressed && runtime != null && runtime.IsEquipped)
                {
                    if (runtime.TryStartReload(manual: true))
                        SyncRuntimeToAuthority(_localKart.OwnerPeerId, runtime);
                }
                _lastFireHeld = fireHeld;
                _lastFirePressed = firePressed;
            }
            // Aim is presentation for the local driver on every peer, including the
            // client whose stance is replicated from the server.
            _stance.SetAimDirection(aimDir);
        }

        if (networked && !networkServer)
            SubmitLocalIntents(aimHeld, fireHeld, firePressed, exitHeld, gadgetHeld, reloadPressed, move, dt);

        ResolvedWeaponStats displayStats = stats ?? new ResolvedWeaponStats();
        bool canShowCombat = controls && !_uiBlocking && runtime != null && runtime.IsEquipped
            && (stats.WieldStyle == WeaponWieldStyle.Handheld || _stance.CurrentStance != CombatStance.Driving);
        bool aimingOrStreet = controls && (_stance.CurrentStance is CombatStance.GunOut or CombatStance.StreetStance or CombatStance.KnockedDown || aimHeld);
        if (canShowCombat)
        {
            if (aimingOrStreet || _lastFireHeld || firePressed)
                UpdateAimSolution(dt, runtime, displayStats, !hasGadgetWeapon);
            else
                _solution = ResetFreeAim(displayStats);

            bool street = _stance.CurrentStance is CombatStance.StreetStance or CombatStance.ReturnDash or CombatStance.KnockedDown;
            Vector3 cameraAnchor = street && _localActor != null && GodotObject.IsInstanceValid(_localActor) && _localActor.IsActive
                ? _localActor.GlobalPosition + Vector3.Up * 1.35f
                : _localKart.GlobalPosition + Vector3.Up * 1.15f;
            Vector3 viewAim = _solution.AimPoint - _solution.EyeOrigin;
            if (viewAim.LengthSquared() < 0.001f)
                viewAim = ComputeAimDirection(true);
            (GetViewport()?.GetCamera3D() as TrackCamera)?.SetCombatView(aimingOrStreet, viewAim, cameraAnchor, street);

            int gadgetCharges = hasGadgetWeapon ? runtime.Magazine : 0;
            float gadgetCooldown = hasGadgetWeapon ? Mathf.Clamp(1.0f - runtime.CooldownRemainingSeconds / Mathf.Max(0.01f, stats.FireIntervalSeconds), 0.0f, 1.0f) : 0.0f;
            _hud?.ShowCombat(
                in _solution,
                displayStats,
                runtime != null ? runtime.Magazine : 0,
                runtime != null ? runtime.Reserve : 0,
                gadgetCharges,
                gadgetCooldown,
                _stance.CurrentStance,
                runtime != null && runtime.IsReloading,
                runtime != null ? runtime.CurrentSpreadDegrees(displayStats.SpreadDegrees) : displayStats.SpreadDegrees);
        }
        else
        {
            _solution = ResetFreeAim(displayStats);
            _hud?.HideCombat();
            (GetViewport()?.GetCamera3D() as TrackCamera)?.SetCombatView(false, Vector3.Forward, _localKart.GlobalPosition, false);
        }

        UpdatePointerCapture(controls, aimHeld);
        _gadgetPressedForRuntime = false;
        _ = gadgetUsedThisTick;
    }

    private string _lastDisplayedWeaponId = string.Empty;
    private bool _lastWeaponAutomatic;

    /// <summary>
    /// Client-side intent edges. The server owns stance transitions, cadence and ammo;
    /// this only forwards pressed/released state and throttled aim.
    /// </summary>
    private void SubmitLocalIntents(bool aimHeld, bool fireHeld, bool firePressed, bool exitHeld, bool gadgetHeld,
        bool reloadPressed, Vector2 move, float dt)
    {
        if (_network == null)
            return;
        _network.SetLocalAim(_aimYaw, _aimPitch);
        _network.SetLocalWeaponGeneration(_localWeaponGeneration);

        if (aimHeld != _netLastAim)
        {
            _network.SubmitLocalIntent(aimHeld ? CombatIntentKind.AimHeld : CombatIntentKind.AimReleased);
            _netLastAim = aimHeld;
        }
        if (fireHeld != _netLastFire)
        {
            _network.SubmitLocalIntent(fireHeld ? CombatIntentKind.TriggerPressed : CombatIntentKind.TriggerReleased);
            _netLastFire = fireHeld;
            if (fireHeld)
                _stance?.NotifyShotFired();
        }
        if (exitHeld != _netLastExit)
        {
            _network.SubmitLocalIntent(exitHeld ? CombatIntentKind.ExitHeld : CombatIntentKind.ExitReleased);
            _netLastExit = exitHeld;
        }
        if (gadgetHeld && !_netLastGadget)
            _network.SubmitLocalIntent(CombatIntentKind.Gadget);
        _netLastGadget = gadgetHeld;
        if (reloadPressed)
            _network.SubmitLocalIntent(CombatIntentKind.Reload);
        if (move != _netLastMove)
        {
            _network.SubmitLocalIntent(CombatIntentKind.MoveInput, move.X, move.Y);
            _netLastMove = move;
        }

        _netAimSendTimer -= dt;
        if (_netAimSendTimer <= 0.0f)
        {
            _netAimSendTimer = 1.0f / 30.0f;
            _network.SubmitLocalAim();
        }
        _ = firePressed;
    }

    private void EnsureLocalBinding()
    {
        // In a live session each peer owns exactly one kart: the host is peer 1 and a
        // client is its own unique id. Solo keeps the authored kart as player 1.
        int localId = HasNetworkPeerConfigured() ? Multiplayer.GetUniqueId() : 1;
        Kart candidate = _game?.GetKart(localId);
        if (candidate == null && GetTree()?.CurrentScene != null)
        {
            Kart sceneKart = GetTree().CurrentScene.GetNodeOrNull<Kart>("Kart");
            if (sceneKart != null && sceneKart.OwnerPeerId == localId)
                candidate = sceneKart;
        }
        if (candidate == _localKart && candidate != null && GodotObject.IsInstanceValid(candidate))
        {
            if (_servicesReady && _stance != null)
                EnsureSharedLocalPeerCombat(candidate);
            return;
        }

        if (_localKart != null && GodotObject.IsInstanceValid(_localKart))
            _localKart.CombatStance = null;
        _localKart = candidate;
        _aimInitialized = false;
        _currentTargetRoot = -1;
        _currentTargetPart = -1;
        _lastDisplayedWeaponId = string.Empty;
        _wasGadgetDown = false;
        if (_localKart == null || !_servicesReady || _stance == null)
            return;

        EnsureSharedLocalPeerCombat(_localKart);
        _localActor.AssignDamageRootId(_localKart.OwnerPeerId + 1000);
        _stance.Configure(_localKart, _localRig, _localActor, null, null);
        _localKart.CombatStance = _stance;
    }

    /// <summary>
    /// A network event can arrive between kart spawn and the director's next tick,
    /// creating a non-shared replica for the local peer. Replace that replica so the
    /// director, camera and HUD use the same on-foot actor/stance as replication.
    /// </summary>
    private void EnsureSharedLocalPeerCombat(Kart localKart)
    {
        if (localKart == null || !GodotObject.IsInstanceValid(localKart) || _stance == null)
            return;
        int localId = localKart.OwnerPeerId;
        if (!_peerCombat.TryGetValue(localId, out PeerCombat existing) || existing.SharedLocalStance
            || existing.Kart != localKart)
            return;
        _peerCombat.Remove(localId);
        if (existing.Actor != null && GodotObject.IsInstanceValid(existing.Actor))
            existing.Actor.QueueFree();
        if (existing.Rig != null && GodotObject.IsInstanceValid(existing.Rig))
            existing.Rig.QueueFree();
        if (existing.Stance != null && GodotObject.IsInstanceValid(existing.Stance))
            existing.Stance.QueueFree();
    }

    private bool LocalInputAllowed()
    {
        if (_uiBlocking || _localKart == null || !GodotObject.IsInstanceValid(_localKart))
            return false;
        if (!_localKart.ControlsEnabled || _localKart.IsAI || !_localKart.IsLocalPlayer)
            return false;
        return true;
    }

    private bool CombatInputActive()
    {
        if (!LocalInputAllowed() || _stance == null || !GodotObject.IsInstanceValid(_stance))
            return false;
        return _stance.CurrentStance != CombatStance.Driving
            || Input.IsActionPressed(AimAction)
            || Input.IsActionPressed(FireAction)
            || Input.IsActionJustPressed(FireAction);
    }

    private bool IsTouchInAimZone(Vector2 position)
    {
        Viewport viewport = GetViewport();
        if (viewport == null)
            return false;
        Vector2 size = viewport.GetVisibleRect().Size;
        if (size.X <= 0.0f)
            return false;
        return position.X >= size.X * 0.45f;
    }

    private bool HasLiveNetworkPeer() => NetworkCombatBridge.HasLiveNetworkPeer(this);

    private bool HasNetworkPeerConfigured()
        => Multiplayer.HasMultiplayerPeer() && Multiplayer.MultiplayerPeer is not OfflineMultiplayerPeer;

    public NetworkCombatBridge NetworkBridge => _network;

    /// <summary>
    /// Creates the one bridge node for a live session. Solo/offline returns null and
    /// keeps the exact baseline scene graph.
    /// </summary>
    public NetworkCombatBridge EnsureNetworkBridge()
    {
        if (!HasLiveNetworkPeer())
            return null;
        if (_network != null && GodotObject.IsInstanceValid(_network))
            return _network;

        EnsureCombatServices();
        _network = new NetworkCombatBridge { Name = "NetworkCombatBridge" };
        AddChild(_network);
        _network.Initialize(this, _game);
        _cityBridgeBinding.TryBind(_network, TrackBuilder.Instance?.CityBlockDestruction, TrackBuilder.Instance?.LandmarkDestruction);
        return _network;
    }

    private static Basis BasisFromYaw(float yaw) => new(Vector3.Up, yaw);

    /// <summary>
    /// Returns the stance/rig/actor trio for a peer. The local peer reuses the
    /// director's existing stance; remote peers get theirs under their kart.
    /// </summary>
    private PeerCombat EnsurePeerCombat(int peerId)
    {
        if (_game == null)
            return null;
        Kart kart = _game.GetKart(peerId);
        if (kart == null || !GodotObject.IsInstanceValid(kart))
            return null;
        if (_peerCombat.TryGetValue(peerId, out PeerCombat existing))
        {
            if (existing.Kart == kart && existing.Stance != null && GodotObject.IsInstanceValid(existing.Stance))
                return existing;
            _peerCombat.Remove(peerId);
        }

        var pc = new PeerCombat { PeerId = peerId, Kart = kart };
        bool shared = _localKart == kart && _stance != null;
        if (shared)
        {
            pc.Rig = _localRig;
            pc.Actor = _localActor;
            pc.Stance = _stance;
            pc.SharedLocalStance = true;
        }
        else
        {
            pc.Rig = new DriverRig { Name = $"DriverRig_{peerId}" };
            kart.AddChild(pc.Rig);
            pc.Actor = new DriverActor { Name = $"DriverActor_{peerId}" };
            pc.Actor.AssignDamageRootId(peerId + 1000);
            kart.AddChild(pc.Actor);
            pc.Stance = new StanceController { Name = $"Stance_{peerId}" };
            kart.AddChild(pc.Stance);
            pc.Stance.Configure(kart, pc.Rig, pc.Actor, null, null);
            kart.CombatStance = pc.Stance;
        }

        bool authority = !HasLiveNetworkPeer() || Multiplayer.IsServer();
        if (pc.Actor != null && GodotObject.IsInstanceValid(pc.Actor))
            pc.Actor.SimulationEnabled = authority;
        if (pc.Stance != null && GodotObject.IsInstanceValid(pc.Stance))
            pc.Stance.ReplicatedPresentation = !authority;

        if (authority && !pc.SharedLocalStance)
            pc.Stance.ShotRequested += () => OnServerPeerShotRequested(pc);
        _peerCombat[peerId] = pc;
        return pc;
    }

    internal void ForgetPeerCombat(int peerId) => _peerCombat.Remove(peerId);

    // --- server side -------------------------------------------------------

    internal void TickNetworkServerPeers(float dt, float clock)
    {
        _ = clock;
        if (!Multiplayer.IsServer() || _game == null)
            return;

        _game.FillRegisteredPlayerIds(_serverPeerIds);
        for (int i = 0; i < _serverPeerIds.Count; i++)
        {
            int id = _serverPeerIds[i];
            Kart peerKart = _game.GetKart(id);
            // Player combat only: AI and the Interceptor keep their legacy vehicle path.
            if (peerKart == null || peerKart.IsAI)
                continue;
            PeerCombat pc = EnsurePeerCombat(id);
            if (pc == null)
                continue;

            if (pc.QuickFireReleasePending)
            {
                pc.Stance.SetFireHeld(false);
                pc.QuickFireReleasePending = false;
            }

            WeaponRuntime runtime = GetRuntimeForPeer(id, out GameManager.Weapon weapon, out ResolvedWeaponStats stats);
            _network?.SetPeerWeaponGeneration(id, WeaponGenerationKey(weapon));

            CombatStance stance = pc.Stance?.CurrentStance ?? CombatStance.Driving;
            if (pc.Stance != null && GodotObject.IsInstanceValid(pc.Stance) && stats != null
                && (pc.LastBroadcastWeaponId != stats.Id || pc.LastBroadcastAutomatic != stats.Automatic))
            {
                pc.LastBroadcastWeaponId = stats.Id;
                pc.LastBroadcastAutomatic = stats.Automatic;
                pc.Stance.SetWeapon(stats.Id, stats.Automatic);
            }
            else if (pc.Stance != null && GodotObject.IsInstanceValid(pc.Stance)
                     && stats == null && pc.LastBroadcastWeaponId.Length > 0)
            {
                pc.LastBroadcastWeaponId = string.Empty;
                pc.LastBroadcastAutomatic = false;
                pc.Stance.SetWeapon(string.Empty, false);
            }
            if (pc.Stance != null && GodotObject.IsInstanceValid(pc.Stance))
            {
                float aimYaw = pc.AimYaw;
                if (stance == CombatStance.GunOut && GodotObject.IsInstanceValid(pc.Kart))
                {
                    // Same window arc the local aim path enforces: a shot never
                    // travels through the shooter's own cab.
                    float kartYaw = KartYaw(pc.Kart);
                    float relative = Mathf.Wrap(aimYaw - kartYaw, -Mathf.Pi, Mathf.Pi);
                    aimYaw = kartYaw + Mathf.Clamp(relative, -GunOutYawLimit, GunOutYawLimit);
                }
                float cosPitch = Mathf.Cos(pc.AimPitch);
                Vector3 aim = new(
                    Mathf.Sin(aimYaw) * cosPitch,
                    Mathf.Sin(pc.AimPitch),
                    Mathf.Cos(aimYaw) * cosPitch);
                if (aim.LengthSquared() > 0.001f)
                {
                    aim = aim.Normalized();
                    pc.Stance.SetAimDirection(aim);
                    pc.Stance.SetAimTargetPoint(pc.Stance.MuzzleWorldPosition + aim * 40.0f);
                }
            }

            bool driverActive = pc.Actor != null && GodotObject.IsInstanceValid(pc.Actor) && pc.Actor.IsActive;
            if (stance != pc.LastBroadcastStance || driverActive != pc.LastBroadcastDriverActive)
            {
                pc.LastBroadcastStance = stance;
                pc.LastBroadcastDriverActive = driverActive;
                pc.StanceGeneration++;
                float yaw = driverActive ? pc.Actor.GlobalRotation.Y : pc.AimYaw;
                Vector3 position = driverActive ? pc.Actor.GlobalPosition : Vector3.Zero;
                _network?.BroadcastStance(id, pc.StanceGeneration, stance, driverActive, yaw, position);
            }

            if (driverActive && pc.Actor.Health != pc.LastDriverHealth)
            {
                pc.LastDriverHealth = pc.Actor.Health;
                _network?.BroadcastDriverHealth(id, pc.Actor.Health, pc.Actor.IsKnockedDown);
            }

            _network?.TickPeerBroadcast(
                id,
                runtime?.Magazine ?? 0,
                runtime?.Reserve ?? 0,
                stats?.Id ?? string.Empty,
                driverActive ? pc.Actor.GlobalPosition : Vector3.Zero,
                driverActive ? pc.Actor.GlobalRotation.Y : 0.0f,
                driverActive,
                dt);
        }
    }

    internal void ApplyServerIntent(int peerId, CombatIntentPacket packet)
    {
        if (!Multiplayer.IsServer())
            return;
        PeerCombat pc = EnsurePeerCombat(peerId);
        if (pc == null || pc.Stance == null || !GodotObject.IsInstanceValid(pc.Stance))
            return;

        if (CombatIntentValidator.IsAimValid(packet.AimYaw, packet.AimPitch))
        {
            pc.AimYaw = packet.AimYaw;
            pc.AimPitch = Mathf.Clamp(packet.AimPitch, AimPitchMin, AimPitchMax);
        }

        switch (packet.Kind)
        {
            case CombatIntentKind.AimHeld:
                pc.Stance.SetAimHeld(true);
                break;
            case CombatIntentKind.AimReleased:
                pc.Stance.SetAimHeld(false);
                break;
            case CombatIntentKind.QuickFire:
                pc.Stance.SetFireHeld(true);
                pc.QuickFireReleasePending = true;
                break;
            case CombatIntentKind.TriggerPressed:
                pc.Stance.SetFireHeld(true);
                break;
            case CombatIntentKind.TriggerReleased:
                pc.Stance.SetFireHeld(false);
                break;
            case CombatIntentKind.ExitHeld:
                pc.Stance.SetExitHeld(true);
                break;
            case CombatIntentKind.ExitReleased:
                pc.Stance.SetExitHeld(false);
                break;
            case CombatIntentKind.MoveInput:
                pc.Stance.SetMoveInput(new Vector2(packet.MoveX, packet.MoveY));
                break;
            case CombatIntentKind.Reload:
            {
                WeaponRuntime runtime = GetRuntimeForPeer(peerId, out _, out _);
                if (runtime != null && runtime.TryStartReload(manual: true))
                    _network?.BroadcastAmmo(peerId, runtime.Magazine, runtime.Reserve, runtime.Stats.Id);
                break;
            }
            case CombatIntentKind.Gadget:
                ServerPeerGadget(pc);
                break;
            case CombatIntentKind.AimState:
                pc.AimYaw = packet.AimYaw;
                pc.AimPitch = packet.AimPitch;
                break;
        }
    }

    internal void ApplyServerAim(int peerId, float yaw, float pitch)
    {
        PeerCombat pc = EnsurePeerCombat(peerId);
        if (pc == null)
            return;
        pc.AimYaw = float.IsFinite(yaw) ? yaw : 0.0f;
        pc.AimPitch = Mathf.Clamp(float.IsFinite(pitch) ? pitch : 0.0f, AimPitchMin, AimPitchMax);
    }

    private void ServerPeerGadget(PeerCombat pc)
    {
        if (pc == null)
            return;
        WeaponRuntime runtime = GetRuntimeForPeer(pc.PeerId, out _, out ResolvedWeaponStats stats);
        if (runtime == null || stats == null || stats.WieldStyle != WeaponWieldStyle.CabGadget)
            return;
        if (!runtime.TryConsumeShot(true, true))
            return;
        FireGadget(pc.Kart, runtime, stats);
        _network?.BroadcastGadget(pc.PeerId, stats.Id, true);
        _network?.BroadcastAmmo(pc.PeerId, runtime.Magazine, runtime.Reserve, stats.Id);
    }

    private void OnServerPeerShotRequested(PeerCombat pc)
    {
        if (!Multiplayer.IsServer() || pc == null || pc.SharedLocalStance)
            return;
        float cosPitch = Mathf.Cos(pc.AimPitch);
        Vector3 aim = new(
            Mathf.Sin(pc.AimYaw) * cosPitch,
            Mathf.Sin(pc.AimPitch),
            Mathf.Cos(pc.AimYaw) * cosPitch);
        if (aim.LengthSquared() < 0.001f)
            aim = pc.Kart.GlobalTransform.Basis.Z;
        aim = aim.Normalized();
        TryFireAuthoritative(pc.Kart, pc.Stance, pc.Stance.MuzzleWorldPosition + aim * 40.0f, aim, recordLocalFeedback: false);
    }

    private static int WeaponGenerationKey(GameManager.Weapon weapon)
    {
        if (weapon == null)
            return 0;
        int code = CombatWeaponCodec.CodeOf(WeaponCatalog.CanonicalId(weapon.WeaponId));
        return ((Mathf.Clamp(weapon.Tier, 1, 2) & 0xF) << 8) | (code & 0xFF);
    }

    // --- client side -------------------------------------------------------

    internal void TickNetworkClientPeers(float dt)
    {
        if (Multiplayer.IsServer() || _game == null)
            return;
        EnsureLocalBinding();
        _game.FillRegisteredPlayerIds(_clientPeerIds);
        for (int i = 0; i < _clientPeerIds.Count; i++)
        {
            int id = _clientPeerIds[i];
            Kart peerKart = _game.GetKart(id);
            if (peerKart == null || peerKart.IsAI)
                continue;
            PeerCombat pc = EnsurePeerCombat(id);
            if (pc?.Actor == null || !GodotObject.IsInstanceValid(pc.Actor)
                || !pc.Actor.IsActive || !pc.HasReplicatedDriverTarget)
                continue;
            float blend = 1.0f - Mathf.Exp(-18.0f * Mathf.Max(0.0001f, dt));
            Vector3 position = pc.Actor.GlobalPosition.Lerp(pc.ReplicatedDriverTarget, blend);
            float yaw = Mathf.LerpAngle(pc.Actor.GlobalRotation.Y, pc.ReplicatedDriverYaw, blend);
            pc.Actor.ApplyReplicatedTransform(position, yaw);
        }
    }

    internal void ApplyReplicatedEvent(CombatEventPacket packet)
    {
        switch (packet.Kind)
        {
            case CombatEventKind.Stance:
                ApplyReplicatedStance(packet);
                break;
            case CombatEventKind.Ammo:
                ApplyReplicatedAmmo(packet);
                break;
            case CombatEventKind.DriverHealth:
                ApplyReplicatedDriverHealth(packet);
                break;
            case CombatEventKind.DriverMove:
                ApplyReplicatedDriverMove(packet);
                break;
            case CombatEventKind.Shot:
                ApplyReplicatedShot(packet);
                break;
            case CombatEventKind.Blast:
                ApplyReplicatedBlast(packet);
                break;
            case CombatEventKind.Gadget:
                ApplyReplicatedGadget(packet);
                break;
        }
    }

    private void ApplyReplicatedStance(CombatEventPacket packet)
    {
        if (!Multiplayer.IsServer() && HasLiveNetworkPeer() && packet.PeerId == Multiplayer.GetUniqueId())
            EnsureLocalBinding();
        PeerCombat pc = EnsurePeerCombat(packet.PeerId);
        if (pc == null)
            return;
        if (pc.LastAppliedStanceGeneration >= 0
            && !CombatSequenceWindow.IsNewer(packet.Sequence, pc.LastAppliedStanceGeneration))
            return;
        pc.LastAppliedStanceGeneration = packet.Sequence;

        CombatStance stance = packet.Stance;
        pc.Stance?.ApplyReplicatedStance(stance);
        bool driverActive = packet.FlagBit(0)
            && stance is CombatStance.StreetStance or CombatStance.ReturnDash or CombatStance.KnockedDown;
        if (pc.Actor != null && GodotObject.IsInstanceValid(pc.Actor))
        {
            if (driverActive)
            {
                Vector3 position = new(packet.X, packet.Y, packet.Z);
                if (!pc.Actor.IsActive)
                    pc.Actor.Activate(new Transform3D(BasisFromYaw(packet.AimX), position));
                else
                    pc.Actor.ApplyReplicatedTransform(position, packet.AimX);
                pc.ReplicatedDriverTarget = position;
                pc.ReplicatedDriverYaw = packet.AimX;
                pc.HasReplicatedDriverTarget = true;
            }
            else
            {
                pc.HasReplicatedDriverTarget = false;
                if (pc.Actor.IsActive)
                    pc.Actor.Deactivate();
            }
        }
    }

    private void ApplyReplicatedAmmo(CombatEventPacket packet)
    {
        GameManager.Weapon weapon = _game?.GetPlayerWeapon(packet.PeerId);
        WeaponRuntime runtime = GetRuntimeForPeer(packet.PeerId, out _, out ResolvedWeaponStats stats);
        int capacity = runtime?.Stats.MagazineSize ?? stats?.MagazineSize ?? Mathf.Max(0, weapon?.MaxAmmo ?? 0);
        int magazine = CombatStateClamp.Magazine(packet.ValueA, capacity);
        int reserve = CombatStateClamp.Reserve(packet.ValueB);
        if (weapon != null)
        {
            weapon.Ammo = magazine;
            weapon.Reserve = reserve;
            if (capacity > 0)
                weapon.MaxAmmo = capacity;
        }
        runtime?.SyncAmmoState(magazine, reserve);
    }

    private void ApplyReplicatedDriverHealth(CombatEventPacket packet)
    {
        PeerCombat pc = EnsurePeerCombat(packet.PeerId);
        if (pc?.Actor == null || !GodotObject.IsInstanceValid(pc.Actor))
            return;
        pc.Actor.SetReplicatedHealth(CombatStateClamp.Health(packet.ValueA, DriverActor.MaxHealthValue));
        pc.Actor.ApplyReplicatedKnockdown(packet.FlagBit(0));
    }

    private void ApplyReplicatedDriverMove(CombatEventPacket packet)
    {
        PeerCombat pc = EnsurePeerCombat(packet.PeerId);
        if (pc == null || pc.Actor == null || !GodotObject.IsInstanceValid(pc.Actor) || !pc.Actor.IsActive)
            return;
        if (pc.LastAppliedDriverMoveSequence >= 0
            && !CombatSequenceWindow.IsNewer(packet.Sequence, pc.LastAppliedDriverMoveSequence))
            return;
        pc.LastAppliedDriverMoveSequence = packet.Sequence;
        pc.ReplicatedDriverTarget = new Vector3(packet.X, packet.Y, packet.Z);
        pc.ReplicatedDriverYaw = packet.AimX;
        pc.HasReplicatedDriverTarget = true;
    }

    private void ApplyReplicatedShot(CombatEventPacket packet)
    {
        PeerCombat pc = _peerCombat.TryGetValue(packet.PeerId, out PeerCombat found) ? found : EnsurePeerCombat(packet.PeerId);
        Vector3 muzzle = new(packet.X, packet.Y, packet.Z);
        Vector3 aim = new(packet.AimX, packet.AimY, packet.AimZ);
        Vector3 direction = aim - muzzle;
        if (direction.LengthSquared() > 0.001f)
        {
            direction = direction.Normalized();
            pc?.Stance?.SetAimDirection(direction);
            pc?.Rig?.SetAim(direction);
        }
        else
        {
            direction = Vector3.Forward;
        }
        if (pc?.Rig != null && GodotObject.IsInstanceValid(pc.Rig))
            pc.Rig.ShowMuzzleFlash();
        int fireMode = (packet.Flags >> 1) & 0x7;
        bool projectile = fireMode is (int)WeaponFireMode.Projectile or (int)WeaponFireMode.Lobbed;
        string weaponId = CombatWeaponCodec.IdOf(packet.WeaponCode);
        if (!projectile)
        {
            EnsureCombatServices();
            _combatFeedback?.ReplayHitscan(muzzle, aim, -direction, 1, CombatSurface.Generic, DamageType.Ballistic);
        }
        else if (!Multiplayer.IsServer())
        {
            // Host simulates real ProjectilePool actors; remote clients render a
            // deterministic visual-only ghost from the authoritative shot event.
            EnsureCombatServices();
            _combatFeedback?.ReplayProjectile(muzzle, aim, weaponId, packet.Sequence);
        }

        AudioManager.Cue cue = weaponId is WeaponCatalog.ProblemRpg or WeaponCatalog.PinballGl
            ? AudioManager.Cue.RocketLaunch
            : AudioManager.Cue.AssaultFire;
        AudioManager.Instance?.PlayWorld(cue, muzzle, 0.0f, (float)GD.RandRange(0.95, 1.06), 90.0f);
    }

    private void ApplyReplicatedBlast(CombatEventPacket packet)
    {
        Vector3 origin = new(packet.X, packet.Y, packet.Z);
        EnsureCombatServices();
        _combatFeedback?.DespawnProjectileByShot(packet.Sequence);
        _combatFeedback?.ReplayBlast(origin);
        AudioManager.Instance?.PlayWorld(AudioManager.Cue.Explosion, origin, 1.2f, (float)GD.RandRange(0.93, 1.07), 120.0f);
        if (_localKart != null && GodotObject.IsInstanceValid(_localKart)
            && _localKart.GlobalPosition.DistanceSquaredTo(origin) < 28.0f * 28.0f)
        {
            (GetViewport()?.GetCamera3D() as TrackCamera)?.AddTrauma(0.45f);
        }
    }

    private void ApplyReplicatedGadget(CombatEventPacket packet) => ApplyReplicatedGadgetEvent(packet);

    /// <summary>Test hook: applies a gadget event using the same path as replication.</summary>
    internal void ApplyReplicatedGadgetForTest(CombatEventPacket packet, bool forceReplicaForTest = false)
        => ApplyReplicatedGadgetEvent(packet, forceReplicaForTest);

    private void ApplyReplicatedGadgetEvent(CombatEventPacket packet, bool forceReplicaForTest = false)
    {
        Kart kart = _game?.GetKart(packet.PeerId);
        if (kart == null || !GodotObject.IsInstanceValid(kart))
            return;
        string weaponId = CombatWeaponCodec.IdOf(packet.WeaponCode);
        // Pulse gadgets do not broadcast a separate Blast event; show their radial VFX here.
        if (packet.ValueA > 0 && IsPulseGadget(weaponId))
        {
            EnsureCombatServices();
            _combatFeedback?.ReplayBlast(kart.GlobalPosition + Vector3.Up * 0.5f);
        }
        if (packet.ValueA > 0 && string.Equals(weaponId, WeaponCatalog.OilSlick, StringComparison.Ordinal))
            TrySpawnReplicatedOilSlick(packet, kart, forceReplicaForTest);
        AudioManager.Instance?.PlayWorld(AudioManager.Cue.Warning, kart.GlobalPosition, 0.0f, 1.2f, 80.0f);
    }

    /// <summary>Pulse gadgets share the gadget packet and replay their radial blast VFX on clients.</summary>
    public static bool IsPulseGadget(string weaponId)
        => string.Equals(weaponId, WeaponCatalog.EmpHorn, StringComparison.Ordinal)
           || string.Equals(weaponId, WeaponCatalog.EmpShunt, StringComparison.Ordinal);

    internal void TrySpawnReplicatedOilSlickForTest(CombatEventPacket packet, bool forceReplicaForTest = true)
        => TrySpawnReplicatedOilSlick(packet, shooter: null, forceReplicaForTest: forceReplicaForTest);

    private void TrySpawnReplicatedOilSlick(CombatEventPacket packet, Kart shooter, bool forceReplicaForTest = false)
    {
        // Server owns the real hazard; clients render a visual-only replica.
        if (!forceReplicaForTest && Multiplayer.IsServer())
            return;
        if (!CombatEventPacket.IsValidGadgetPayload(packet.X, packet.Y, packet.Z, packet.AimX))
            return;
        if (packet.AimX <= 0.0f || packet.AimX > 64.0f)
            return;
        Vector3 origin = new(packet.X, packet.Y, packet.Z);
        if (!IsFiniteOrigin(origin))
            return;
        Node parent = GetTree()?.CurrentScene ?? shooter?.GetParent() ?? this;
        if (parent == null || !GodotObject.IsInstanceValid(parent))
            return;
        var hazard = new OilSlickHazard
        {
            OwnerPeerId = packet.PeerId,
            Damage = 0,
            Radius = Mathf.Clamp(packet.AimX, 0.5f, 64.0f),
            VisualOnly = true
        };
        parent.AddChild(hazard);
        hazard.GlobalPosition = origin;
    }

    private static bool IsFiniteOrigin(Vector3 v)
        => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z)
           && MathF.Abs(v.X) < 100000.0f && MathF.Abs(v.Y) < 10000.0f && MathF.Abs(v.Z) < 100000.0f;

    /// <summary>
    /// Applies a replicated break entry. Returns false when the target does not exist
    /// yet (late join before the prop spawned), so the bridge can defer it.
    /// </summary>
    internal bool ApplyReplicatedBreak(int index, int stage, bool broken, int healthBucket)
    {
        DestructibleWorld world = Destructibles;
        if (world == null || !GodotObject.IsInstanceValid(world) || world.GetRegisteredProp(index) == null)
            return false;
        world.ApplyReplicaState(index, stage, broken, healthBucket);
        return true;
    }

    internal void SendPeerCombatSnapshotTo(int peerId)
    {
        if (!Multiplayer.IsServer() || _network == null)
            return;
        foreach (PeerCombat pc in _peerCombat.Values)
        {
            if (pc?.Kart == null || !GodotObject.IsInstanceValid(pc.Kart))
                continue;
            WeaponRuntime runtime = GetRuntimeForPeer(pc.PeerId, out _, out ResolvedWeaponStats stats);
            bool driverActive = pc.Actor != null && GodotObject.IsInstanceValid(pc.Actor) && pc.Actor.IsActive;
            CombatStance stance = pc.Stance?.CurrentStance ?? CombatStance.Driving;
            pc.StanceGeneration++;
            _network.SendEventTo(peerId, CombatEventPacket.StanceEvent(
                pc.PeerId, pc.StanceGeneration, stance, driverActive,
                driverActive ? pc.Actor.GlobalRotation.Y : pc.AimYaw,
                driverActive ? pc.Actor.GlobalPosition.X : 0.0f,
                driverActive ? pc.Actor.GlobalPosition.Y : 0.0f,
                driverActive ? pc.Actor.GlobalPosition.Z : 0.0f), reliable: true);
            _network.SendEventTo(peerId, CombatEventPacket.AmmoEvent(
                pc.PeerId, runtime?.Magazine ?? 0, runtime?.Reserve ?? 0,
                CombatWeaponCodec.CodeOf(stats?.Id ?? string.Empty)), reliable: true);
            if (pc.Actor != null && GodotObject.IsInstanceValid(pc.Actor))
            {
                _network.SendEventTo(peerId, CombatEventPacket.DriverHealthEvent(
                    pc.PeerId, pc.Actor.Health, pc.Actor.IsKnockedDown), reliable: true);
            }
        }
        _cityBridgeBinding.SendSnapshotTo(peerId);
    }

    private void TickRuntimes(float dt)
    {
        if (_game == null)
            return;
        // A live client mirrors magazine/reserve from server events; ticking its own
        // runtime would auto-reload and spend reserve behind the authority's back.
        bool networkClient = _network != null && HasLiveNetworkPeer() && !Multiplayer.IsServer();
        _game.FillRegisteredPlayerIds(_tickPeerIds);
        for (int i = 0; i < _tickPeerIds.Count; i++)
        {
            int id = _tickPeerIds[i];
            WeaponRuntime runtime = GetRuntimeForPeer(id, out _, out _);
            if (runtime == null || !runtime.IsEquipped)
                continue;
            if (networkClient)
                continue;
            runtime.Tick(dt);
            SyncRuntimeToAuthority(id, runtime);
        }
        if (networkClient)
        {
            if (_gadgetCooldown > 0.0f)
                _gadgetCooldown = Mathf.Max(0.0f, _gadgetCooldown - dt);
            return;
        }
        if (_localKart != null && GodotObject.IsInstanceValid(_localKart))
        {
            WeaponRuntime local = GetRuntimeForPeer(_localKart.OwnerPeerId, out _, out _);
            if (local != null && local.IsEquipped)
            {
                bool held = _lastFireHeld && LocalInputAllowed();
                local.UpdateHeldState(held);
            }
        }
        if (_gadgetCooldown > 0.0f)
            _gadgetCooldown = Mathf.Max(0.0f, _gadgetCooldown - dt);
    }

    private WeaponRuntime GetRuntimeForPeer(int peerId, out GameManager.Weapon weapon, out ResolvedWeaponStats stats)
    {
        weapon = _game?.GetPlayerWeapon(peerId);
        _runtimes.TryGetValue(peerId, out WeaponRuntime runtime);
        // Only the server (or a solo process) may author ammo back into the shared Weapon.
        bool canAuthor = !HasLiveNetworkPeer() || Multiplayer.IsServer();
        stats = null;
        if (weapon == null || weapon.IsDepleted)
        {
            if (runtime != null && runtime.IsEquipped)
                runtime.Equip(new ResolvedWeaponStats());
            return runtime;
        }

        int tier = Mathf.Clamp(weapon.Tier, 1, 2);
        // Steady state: the runtime already holds the immutable snapshot for this
        // weapon+tier, so reuse it instead of rebuilding it every tick.
        if (runtime != null && runtime.IsEquipped && runtime.Stats.Tier == tier
            && string.Equals(weapon.WeaponId, runtime.Stats.Id, StringComparison.Ordinal))
        {
            stats = runtime.Stats;
        }
        else
        {
            string id = WeaponCatalog.CanonicalId(weapon.WeaponId);
            bool known = WeaponRules.IsKnown(id);
            if (!known)
            {
                id = weapon.Class switch
                {
                    GameManager.WeaponClass.Rocket => WeaponCatalog.ProblemRpg,
                    GameManager.WeaponClass.Assault => WeaponCatalog.RattleMg,
                    _ => WeaponCatalog.EmpShunt
                };
            }
            if (string.IsNullOrEmpty(weapon.WeaponId) || !known)
            {
                weapon.WeaponId = id;
                if (weapon.Tier < 1 || weapon.Tier > 2)
                    weapon.Tier = 1;
            }
            stats = WeaponRules.Resolve(id, tier);
        }
        if (runtime == null)
        {
            runtime = new WeaponRuntime();
            _runtimes[peerId] = runtime;
        }

        if (!runtime.IsEquipped || !string.Equals(runtime.Stats.Id, stats.Id, StringComparison.Ordinal) || runtime.Stats.Tier != stats.Tier)
        {
            runtime.Equip(stats);
            // Pickups and crafted weapons may arrive with a custom magazine; mirror the
            // authority packet when it differs from a fresh equip.
            if (weapon.Ammo != runtime.Magazine || weapon.Reserve != runtime.Reserve)
            {
                if (weapon.Ammo == runtime.Magazine && weapon.Reserve == runtime.Reserve)
                    return runtime;
                if (weapon.Ammo <= 0 && weapon.Reserve <= 0)
                {
                    if (canAuthor)
                    {
                        weapon.Ammo = runtime.Magazine;
                        weapon.MaxAmmo = stats.MagazineSize;
                        weapon.Reserve = runtime.Reserve;
                    }
                }
                else
                {
                    runtime.SyncAmmoState(weapon.Ammo, weapon.Reserve);
                }
            }
        }
        else if (weapon.Ammo != runtime.Magazine || weapon.Reserve != runtime.Reserve)
        {
            // External purchases, regrant events, and network updates arrive through the
            // authoritative Weapon object. Mirror them without resetting cooldown/bloom.
            if (weapon.Ammo <= 0 && weapon.Reserve <= 0)
                runtime.Equip(stats);
            runtime.SyncAmmoState(weapon.Ammo, weapon.Reserve);
            if (weapon.Ammo == 0 && weapon.Reserve == 0 && !runtime.IsEmpty && canAuthor)
            {
                weapon.Ammo = runtime.Magazine;
                weapon.Reserve = runtime.Reserve;
            }
        }
        weapon.MaxAmmo = stats.MagazineSize;
        return runtime;
    }

    private void SyncRuntimeToAuthority(int peerId, WeaponRuntime runtime)
    {
        if (HasLiveNetworkPeer() && !Multiplayer.IsServer())
            return;
        GameManager.Weapon weapon = _game?.GetPlayerWeapon(peerId);
        if (weapon == null || runtime == null || !runtime.IsEquipped)
            return;
        if (weapon.Ammo == runtime.Magazine && weapon.Reserve == runtime.Reserve)
            return;
        weapon.Ammo = runtime.Magazine;
        weapon.Reserve = runtime.Reserve;
        weapon.MaxAmmo = runtime.Stats.MagazineSize;
        if (runtime.IsEmpty)
        {
            _game.SetPlayerWeapon(peerId, null);
        }
        else
        {
            _game.SyncWeaponState(peerId);
        }
    }

    private Vector3 ComputeAimDirection(bool combatAiming)
    {
        float cosPitch = Mathf.Cos(_aimPitch);
        float yaw = _aimYaw;
        if (_localKart != null && GodotObject.IsInstanceValid(_localKart) && _stance != null && _stance.CurrentStance != CombatStance.StreetStance)
        {
            float kartYaw = KartYaw(_localKart);
            float relative = Mathf.Wrap(yaw - kartYaw, -Mathf.Pi, Mathf.Pi);
            relative = Mathf.Clamp(relative, -GunOutYawLimit, GunOutYawLimit);
            yaw = kartYaw + relative;
        }
        Vector3 direction = new(
            Mathf.Sin(yaw) * cosPitch,
            Mathf.Sin(_aimPitch),
            Mathf.Cos(yaw) * cosPitch);
        return direction.LengthSquared() > 0.0001f ? direction.Normalized() : Vector3.Forward;
    }

    private static float KartYaw(Kart kart)
    {
        Vector3 forward = kart.GlobalTransform.Basis.Z;
        forward.Y = 0.0f;
        if (forward.LengthSquared() < 0.0001f)
            return 0.0f;
        forward = forward.Normalized();
        return Mathf.Atan2(forward.X, forward.Z);
    }

    private AimSolution ResetFreeAim(ResolvedWeaponStats stats)
    {
        Vector3 forward = ComputeAimDirection(false);
        Camera3D camera = GetViewport()?.GetCamera3D();
        Vector3 eye = camera != null ? camera.GlobalPosition : (_localKart != null ? _localKart.GlobalPosition + Vector3.Up * 1.2f : Vector3.Zero);
        Vector3 muzzle = _stance != null ? _stance.MuzzleWorldPosition : eye;
        float range = stats != null ? stats.RangeMeters : 60.0f;
        return new AimSolution
        {
            EyeOrigin = eye,
            MuzzleOrigin = muzzle,
            AimPoint = eye + forward * range,
            TargetPoint = eye + forward * range,
            Distance = range,
            Reticle = ReticleState.None,
            TargetRootId = -1,
            TargetPartId = -1
        };
    }

    private void UpdateAimSolution(float dt, WeaponRuntime runtime, ResolvedWeaponStats stats, bool allowAssist)
    {
        _aimRefreshTimer -= dt;
        Camera3D camera = GetViewport()?.GetCamera3D();
        Vector3 eye = camera != null ? camera.GlobalPosition : _localKart.GlobalPosition + Vector3.Up * 1.4f;
        Vector3 forward = ComputeAimDirection(true);
        Vector3 muzzle = _stance != null && GodotObject.IsInstanceValid(_stance) ? _stance.MuzzleWorldPosition : _localKart.GlobalPosition + Vector3.Up;
        if (_aimRefreshTimer > 0.0f && _solution.EyeOrigin.DistanceSquaredTo(eye) < 16.0f)
        {
            // Keep the last solution's target while the camera/muzzle remain close; the
            // solver runs at 30 Hz instead of allocating ray results every render tick.
            Vector3 solvedDirection = (_solution.AimPoint - eye);
            if (solvedDirection.LengthSquared() > 0.01f)
            {
                Vector3 shotDir = (_solution.AimPoint - muzzle);
                _stance?.SetAimDirection(shotDir.LengthSquared() > 0.001f ? shotDir.Normalized() : forward);
            }
            return;
        }
        _aimRefreshTimer = AimRefreshSeconds;

        if (allowAssist && !_aimInput.AssistSuspended && _currentTargetRoot < 0 && TryAutoAcquireAim(eye))
            forward = ComputeAimDirection(true);

        RefreshTargets();
        var query = new AimQuery(eye, forward, muzzle, _aimInput.Mode, allowAssist && !_aimInput.AssistSuspended, _targets, _targetCount, _localKart.DamageRootId, _localKart);
        bool hasCurrent = _currentTargetRoot >= 0 && _game != null && _game.GetKart(_currentTargetRoot) != null;
        float distanceToCurrent = hasCurrent ? eye.DistanceTo(_game.GetKart(_currentTargetRoot).GlobalPosition) : 0.0f;
        _solution = Aim.Solve(stats, in query, distanceToCurrent, hasCurrent, _currentTargetRoot, _currentTargetPart);
        if (_solution.HasTarget)
        {
            _currentTargetRoot = _solution.TargetRootId;
            _currentTargetPart = _solution.TargetPartId;
        }
        else if (!_solution.IsBlocked)
        {
            _currentTargetRoot = -1;
            _currentTargetPart = -1;
        }
        Vector3 shotDirection = _solution.AimPoint - muzzle;
        if (shotDirection.LengthSquared() > 0.001f)
            _stance?.SetAimDirection(shotDirection.Normalized());
        _stance?.SetAimTargetPoint(_solution.AimPoint);
    }

    private void RefreshTargets()
    {
        _targetCount = 0;
        if (_game == null || _localKart == null)
            return;
        int localPeer = _localKart.OwnerPeerId;
        _game.FillRegisteredPlayerIds(_targetPeerIds);
        for (int i = 0; i < _targetPeerIds.Count; i++)
        {
            int id = _targetPeerIds[i];
            if (id == localPeer || _targetCount >= _targets.Length)
                continue;
            Kart other = _game.GetKart(id);
            if (other == null || !GodotObject.IsInstanceValid(other) || other == _localKart || other.IsLocalPlayer)
                continue;
            if (_game.GetPlayerHealth(id) <= 0)
                continue;
            // The cab collision box is centred roughly 0.2 m above the RigidBody
            // origin and is only ~0.8 m tall. Aiming at a visual roof height sends
            // hitscan rays over the body; use the collider's mid-hull here.
            Vector3 point = other.GlobalPosition + Vector3.Up * 0.28f;
            _targets[_targetCount++] = new AimTarget(
                other,
                point,
                other.LinearVelocity,
                other.DamageRootId,
                0,
                hostile: true,
                breakable: false,
                friendly: false,
                radius: 1.35f);
        }
        if (Destructibles != null)
        {
            IReadOnlyList<DestructibleProp> props = Destructibles.RegisteredProps;
            for (int i = 0; i < props.Count && _targetCount < _targets.Length; i++)
            {
                DestructibleProp prop = props[i];
                if (prop == null || !GodotObject.IsInstanceValid(prop) || prop.IsBroken)
                    continue;
                Vector3 delta = prop.GlobalPosition - _localKart.GlobalPosition;
                if (delta.LengthSquared() > 42.0f * 42.0f || delta.LengthSquared() < 1.0f)
                    continue;
                float radius = prop.Profile != null ? Mathf.Max(0.35f, prop.Profile.SizeRadius) : 0.45f;
                Vector3 point = prop.GlobalPosition + Vector3.Up * Mathf.Max(0.45f, radius * 0.75f);
                _targets[_targetCount++] = new AimTarget(
                    prop,
                    point,
                    Vector3.Zero,
                    prop.DamageRootId,
                    0,
                    hostile: false,
                    breakable: true,
                    friendly: false,
                    radius: radius);
            }
        }
        SceneTree tree = GetTree();
        if (_targetCount < _targets.Length && tree != null)
        {
            int pickupGroupCount = tree.GetNodeCountInGroup(CombatPickupsGroup);
            if (pickupGroupCount > 0)
                FillPickupTargets(tree, pickupGroupCount);
        }
    }

    /// <summary>
    /// Reuses the last group snapshot while its membership is unchanged, because
    /// GetNodesInGroup builds a fresh array on every call. The group count and the
    /// per-entry validity check refresh the cache as soon as a pickup spawns, leaves
    /// or is freed; availability changes are still checked per entry below.
    /// </summary>
    private Godot.Collections.Array<Node> CachedPickupNodes(SceneTree tree, int groupCount)
    {
        if (_pickupCache == null || groupCount != _pickupCacheCount || !PickupCacheValid())
        {
            _pickupCache = tree.GetNodesInGroup(CombatPickupsGroup);
            _pickupCacheCount = groupCount;
        }
        return _pickupCache;
    }

    private bool PickupCacheValid()
    {
        Godot.Collections.Array<Node> cache = _pickupCache;
        if (cache == null || cache.Count != _pickupCacheCount)
            return false;
        for (int i = 0; i < cache.Count; i++)
        {
            if (!GodotObject.IsInstanceValid(cache[i]))
                return false;
        }
        return true;
    }

    private void FillPickupTargets(SceneTree tree, int groupCount)
    {
        Godot.Collections.Array<Node> pickups = CachedPickupNodes(tree, groupCount);
        for (int i = 0; i < pickups.Count && _targetCount < _targets.Length; i++)
        {
            Node3D aimNode = null;
            IDamageReceiver receiver = null;
            float aimHeight = 0.9f;
            float radius = 0.9f;
            if (pickups[i] is WeaponPickup weaponPickup && GodotObject.IsInstanceValid(weaponPickup)
                && weaponPickup.IsInsideTree() && weaponPickup.IsAvailableForPickup())
            {
                aimNode = weaponPickup;
                receiver = weaponPickup;
            }
            else if (pickups[i] is BumperCrate bumper && GodotObject.IsInstanceValid(bumper)
                && bumper.IsInsideTree() && bumper.IsAvailable)
            {
                aimNode = bumper;
                receiver = bumper;
                aimHeight = 1.0f;
                radius = 1.0f;
            }
            if (aimNode == null || receiver == null)
                continue;
            Vector3 delta = aimNode.GlobalPosition - _localKart.GlobalPosition;
            if (delta.LengthSquared() > 45.0f * 45.0f || delta.LengthSquared() < 1.0f)
                continue;
            Vector3 point = aimNode.GlobalPosition + Vector3.Up * aimHeight;
            _targets[_targetCount++] = new AimTarget(
                aimNode,
                point,
                Vector3.Zero,
                receiver.DamageRootId,
                0,
                hostile: false,
                breakable: true,
                friendly: false,
                radius: radius);
        }
    }

    /// <summary>Seeds a readable set of street fixtures beside the start and at city crossings.</summary>
    private void SpawnStreetBreakablesIfNeeded()
    {
        if (_streetBreakablesSpawned || TrackBuilder.Instance == null)
            return;
        if (EndlessRoadMode.Instance != null && EndlessRoadMode.Instance.State != EndlessRoadMode.RunState.Idle)
            return;
        IReadOnlyList<Vector3> intersections = TrackBuilder.Instance.IntersectionPositions;
        Transform3D start = TrackBuilder.Instance.GetCoastalStart();
        if (intersections.Count == 0 && start.Origin.LengthSquared() < 0.01f)
            return;
        _streetBreakablesSpawned = true;
        EnsureDestructibleWorld();
        Basis basis = start.Basis.Orthonormalized();
        Vector3 lateral = basis.X.Normalized();
        Vector3 forward = basis.Z.Normalized();
        Vector3 startPos = start.Origin;
        SpawnBreakable(StreetBreakableKind.Hydrant, startPos + lateral * 8.6f + forward * 8.0f, 0.0f);
        SpawnBreakable(StreetBreakableKind.NeonSign, startPos + lateral * 8.8f + forward * 14.0f, -90.0f);
        SpawnBreakable(StreetBreakableKind.WeaponCrate, startPos - lateral * 8.4f + forward * 9.0f, 18.0f);
        SpawnBreakable(StreetBreakableKind.ShopWindow, startPos + lateral * 9.2f + forward * 11.0f, -90.0f);
        SpawnBreakable(StreetBreakableKind.Storefront, startPos + lateral * 9.6f + forward * 8.5f, -90.0f);
        SpawnBreakable(StreetBreakableKind.BuildingFacade, startPos + lateral * 9.8f + forward * 21.0f, -90.0f);

        int placed = 0;
        StreetBreakableKind[] kinds =
        {
            StreetBreakableKind.Hydrant, StreetBreakableKind.CafeChair, StreetBreakableKind.Planter,
            StreetBreakableKind.WeaponCrate, StreetBreakableKind.StreetLamp
        };
        foreach (Vector3 intersection in intersections)
        {
            if (placed >= 6 || intersection.LengthSquared() < 35.0f * 35.0f)
                continue;
            Vector3 side = (placed & 1) == 0 ? new Vector3(3.2f, 0.0f, 2.8f) : new Vector3(-3.2f, 0.0f, -2.8f);
            SpawnBreakable(kinds[placed % kinds.Length], intersection + side + Vector3.Up * 0.08f, placed * 37.0f);
            placed++;
        }
    }

    private void SpawnBreakable(StreetBreakableKind kind, Vector3 position, float yawDegrees)
    {
        if (Destructibles == null)
            return;
        position.Y = Mathf.Max(position.Y, 0.08f);
        DestructibleProp prop = StreetBreakableKit.Build(
            kind,
            position,
            new Vector3(0.0f, yawDegrees, 0.0f),
            null,
            Destructibles);
        prop.Name = $"Street_{kind}_{Destructibles.RegisteredPropCount:00}";
        Destructibles.AddChild(prop);
    }

    /// <summary>
    /// Soft first-target acquisition when entering aim or after the previous target
    /// is gone. It selects a hostile cab near the forward direction and drops the
    /// camera ray from hood height to the actual hull centre; any mouse motion sets
    /// manual override so free aim is never fought.
    /// </summary>
    private bool TryAutoAcquireAim(Vector3 eye)
    {
        if (_game == null || _localKart == null)
            return false;
        Vector3 flatForward = ComputeAimDirection(false);
        flatForward.Y = 0.0f;
        if (flatForward.LengthSquared() < 0.0001f)
            return false;
        flatForward = flatForward.Normalized();
        float cosLimit = Mathf.Cos(Mathf.DegToRad(35.0f));
        float bestScore = float.MaxValue;
        Vector3 bestDirection = Vector3.Zero;
        bool found = false;
        _game.FillRegisteredPlayerIds(_acquirePeerIds);
        for (int i = 0; i < _acquirePeerIds.Count; i++)
        {
            int id = _acquirePeerIds[i];
            if (id == _localKart.OwnerPeerId || _game.GetPlayerHealth(id) <= 0)
                continue;
            Kart other = _game.GetKart(id);
            if (other == null || !GodotObject.IsInstanceValid(other) || other.IsLocalPlayer)
                continue;
            Vector3 toTarget = other.GlobalPosition + Vector3.Up * 0.28f - eye;
            float distance = toTarget.Length();
            if (distance < 2.0f || distance > 55.0f)
                continue;
            Vector3 flat = new(toTarget.X, 0.0f, toTarget.Z);
            if (flat.LengthSquared() < 0.01f)
                continue;
            flat = flat.Normalized();
            float dot = flatForward.Dot(flat);
            if (dot < cosLimit)
                continue;
            float angle = Mathf.Acos(Mathf.Clamp(dot, -1.0f, 1.0f));
            float score = angle * 1.4f + distance * 0.015f;
            if (score < bestScore)
            {
                bestScore = score;
                bestDirection = toTarget / distance;
                found = true;
            }
        }
        if (!found && Destructibles != null)
        {
            float propCosLimit = Mathf.Cos(Mathf.DegToRad(30.0f));
            IReadOnlyList<DestructibleProp> props = Destructibles.RegisteredProps;
            for (int i = 0; i < props.Count; i++)
            {
                DestructibleProp prop = props[i];
                if (prop == null || !GodotObject.IsInstanceValid(prop) || prop.IsBroken)
                    continue;
                float radius = prop.Profile != null ? Mathf.Max(0.35f, prop.Profile.SizeRadius) : 0.45f;
                Vector3 toTarget = prop.GlobalPosition + Vector3.Up * Mathf.Max(0.45f, radius * 0.75f) - eye;
                float distance = toTarget.Length();
                if (distance < 1.5f || distance > 35.0f)
                    continue;
                Vector3 flat = new(toTarget.X, 0.0f, toTarget.Z);
                if (flat.LengthSquared() < 0.01f)
                    continue;
                flat = flat.Normalized();
                float dot = flatForward.Dot(flat);
                if (dot < propCosLimit)
                    continue;
                float angle = Mathf.Acos(Mathf.Clamp(dot, -1.0f, 1.0f));
                float score = angle * 1.4f + distance * 0.03f;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestDirection = toTarget / distance;
                    found = true;
                }
            }
        }
        if (!found)
            return false;
        _aimYaw = Mathf.Atan2(bestDirection.X, bestDirection.Z);
        _aimPitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(bestDirection.Y, -1.0f, 1.0f)), AimPitchMin, AimPitchMax);
        return true;
    }

    private void OnLocalStanceChanged(CombatStance next)
    {
        if (next == CombatStance.Driving)
        {
            _currentTargetRoot = -1;
            _currentTargetPart = -1;
            _aimRefreshTimer = 0.0f;
        }
        else if (next is CombatStance.GunOut or CombatStance.StreetStance)
        {
            _currentTargetRoot = -1;
            _currentTargetPart = -1;
            _aimRefreshTimer = 0.0f;
            _aimInput.ClearOverride();
        }
    }

    private void OnLocalShotRequested()
    {
        if (_localKart == null || !GodotObject.IsInstanceValid(_localKart) || _uiBlocking)
            return;
        // Live clients only send intent; the server stance owns the shot.
        if (_network != null && !Multiplayer.IsServer())
            return;
        TryFireLocalHandheld(_localKart, _solution, viewAimForFire: true);
    }

    /// <summary>
    /// Safety net for legacy callers that still reach Kart.FireWeapon in a live
    /// session. Returns true when the bridge took ownership of the request.
    /// </summary>
    public bool TryHandleNetworkFire(Kart kart)
    {
        if (kart == null || !GodotObject.IsInstanceValid(kart) || !HasLiveNetworkPeer())
            return false;
        NetworkCombatBridge bridge = EnsureNetworkBridge();
        if (bridge == null)
            return false;

        if (Multiplayer.IsServer())
        {
            if (kart.IsAI || _game?.GetKart(kart.OwnerPeerId) != kart)
                return false;
            WeaponRuntime runtime = GetRuntimeForPeer(kart.OwnerPeerId, out _, out ResolvedWeaponStats stats);
            if (runtime == null || stats == null || stats.WieldStyle != WeaponWieldStyle.Handheld)
                return false;
            return TryFireAuthoritative(kart, kart.CombatStance, Vector3.Zero, Vector3.Zero, kart == _localKart);
        }

        if (kart.OwnerPeerId != Multiplayer.GetUniqueId())
            return true;
        bridge.SetLocalAim(_aimYaw, _aimPitch);
        bridge.SubmitLocalIntent(CombatIntentKind.TriggerPressed);
        bridge.SubmitLocalIntent(CombatIntentKind.TriggerReleased);
        return true;
    }

    /// <summary>
    /// One authoritative shot for any owned kart. Ammo, hit resolution and damage
    /// all run here on the server; clients only receive the resulting events.
    /// </summary>
    private bool TryFireAuthoritative(Kart shooter, StanceController stance, Vector3 aimPoint, Vector3 direction, bool recordLocalFeedback)
    {
        if (shooter == null || !GodotObject.IsInstanceValid(shooter) || !Multiplayer.IsServer())
            return false;
        WeaponRuntime runtime = GetRuntimeForPeer(shooter.OwnerPeerId, out _, out ResolvedWeaponStats stats);
        if (runtime == null || stats == null || !runtime.IsEquipped || stats.WieldStyle == WeaponWieldStyle.CabGadget)
            return false;

        Vector3 muzzle = stance != null && GodotObject.IsInstanceValid(stance)
            ? stance.MuzzleWorldPosition
            : shooter.GlobalPosition + Vector3.Up * 0.95f;
        if (direction.LengthSquared() < 0.001f)
            direction = shooter.GlobalTransform.Basis.Z;
        direction = direction.Normalized();
        if (aimPoint.LengthSquared() < 0.001f)
            aimPoint = muzzle + direction * Mathf.Max(5.0f, stats.RangeMeters);

        if (!runtime.TryConsumeShot(true, true))
            return false;
        return ExecuteShot(shooter, runtime, stats, muzzle, aimPoint, direction,
            runtime.CurrentSpreadDegrees(BaseSpread(stats)), recordLocalFeedback);
    }

    private void OnLocalCabPenaltyRequested(int damage, float stunSeconds)
    {
        if (_localKart == null || !GodotObject.IsInstanceValid(_localKart))
            return;
        _localKart.ApplyDamage(new HitInfo
        {
            Damage = Mathf.Max(0, damage),
            Type = DamageType.Fall,
            WeaponId = "knockdown",
            SourceActorId = 0,
            SourcePeerId = 0,
            DamageRootId = _localKart.DamageRootId,
            PartId = -1
        });
        if (stunSeconds > 0.0f)
            _localKart.ApplyStun(stunSeconds);
    }

    private bool TryFireLocalHandheld(Kart shooter, AimSolution solution, bool viewAimForFire)
    {
        WeaponRuntime runtime = GetRuntimeForPeer(shooter.OwnerPeerId, out _, out ResolvedWeaponStats stats);
        if (runtime == null || stats == null || stats.WieldStyle != WeaponWieldStyle.Handheld)
            return false;
        bool consumed = runtime.TryConsumeShot(true, true);
        if (!consumed)
            return false;
        Vector3 muzzle = _stance != null ? _stance.MuzzleWorldPosition : shooter.GlobalPosition + Vector3.Up * 1.2f;
        Vector3 aimPoint = solution.AimPoint;
        if (solution.MuzzleBlocked || solution.IsBlocked && !solution.HasTarget && solution.AimPoint.DistanceSquaredTo(muzzle) < 2.0f)
        {
            // Keep the consumed round? No: a blocked muzzle should not spend ammunition.
            runtime.SyncAmmoState(runtime.Magazine + 1, runtime.Reserve);
            return false;
        }
        Vector3 direction = aimPoint - muzzle;
        if (direction.LengthSquared() < 0.001f)
            direction = ComputeAimDirection(true);
        direction = direction.Normalized();
        return ExecuteShot(shooter, runtime, stats, muzzle, aimPoint, direction, runtime.CurrentSpreadDegrees(BaseSpread(stats)), recordLocalFeedback: true);
    }

    /// <summary>
    /// Shared AI/offline Rival firing entry. Uses the shooter's real runtime/stats and the
    /// existing ExecuteShot pipeline (falloff, spread, pellets, projectiles, blasts, damage).
    /// Solo/offline and host-server AI use this path; live network clients and Interceptor legacy
    /// callers should not route here.
    /// </summary>
    public bool TryFireAIRival(Kart shooter, Vector3 targetPoint, Vector3 targetVelocity, float aimErrorDegrees, int targetPeerId = -1)
    {
        LastAiShotHandledBySharedPath = false;
        LastAiDeclineReason = string.Empty;
        LastAiShooterPeerId = shooter?.OwnerPeerId ?? -1;
        LastAiTargetPeerId = targetPeerId;
        if (shooter == null || !GodotObject.IsInstanceValid(shooter) || _game == null)
        {
            LastAiDeclineReason = "invalid_shooter";
            return false;
        }
        if (HasLiveNetworkPeer() && !Multiplayer.IsServer())
        {
            LastAiDeclineReason = "network_client";
            return false;
        }
        EnsureCombatServices();

        WeaponRuntime runtime = GetRuntimeForPeer(shooter.OwnerPeerId, out _, out ResolvedWeaponStats stats);
        if (runtime == null || stats == null || !runtime.IsEquipped || stats.WieldStyle != WeaponWieldStyle.Handheld)
        {
            LastAiDeclineReason = "no_handheld";
            return false;
        }
        if (runtime.IsReloading || runtime.CooldownRemainingSeconds > 0.0001f)
        {
            LastAiDeclineReason = runtime.IsReloading ? "reloading" : "cooldown";
            return false;
        }
        if (runtime.Magazine <= 0)
        {
            if (runtime.Reserve > 0)
            {
                runtime.TryStartReload(manual: false);
                LastAiDeclineReason = "reloading";
            }
            else
            {
                LastAiDeclineReason = "depleted";
            }
            return false;
        }

        Vector3 muzzle = ComputeAIGunOutMuzzle(shooter, stats);
        Vector3 flatForward = shooter.GlobalTransform.Basis.Z;
        flatForward.Y = 0.0f;
        if (flatForward.LengthSquared() < 0.0001f)
            flatForward = Vector3.Forward;
        flatForward = flatForward.Normalized();

        Vector3 toTarget = targetPoint - muzzle;
        float distance = toTarget.Length();
        if (distance < 0.5f)
        {
            LastAiDeclineReason = "target_too_close";
            return false;
        }

        Vector3 aimPoint = targetPoint;
        if (stats.FireMode is WeaponFireMode.Projectile or WeaponFireMode.Lobbed)
        {
            float leadTime = AimSolver.ComputeLeadTime(distance, Mathf.Max(0.001f, stats.ProjectileSpeed));
            aimPoint = targetPoint + targetVelocity * leadTime;
        }
        else
        {
            // Small hitscan correction for moving targets, bounded so it stays readable.
            float t = Mathf.Clamp(distance / Mathf.Max(1.0f, stats.RangeMeters), 0.0f, 1.0f);
            float correction = Mathf.Lerp(0.08f, 0.02f, t);
            aimPoint = targetPoint + targetVelocity * correction;
        }

        Vector3 desiredDir = aimPoint - muzzle;
        if (desiredDir.LengthSquared() < 0.0001f)
        {
            LastAiDeclineReason = "bad_direction";
            return false;
        }
        desiredDir = desiredDir.Normalized();

        if (!IsDirectionWithinAIGunOutArc(shooter, desiredDir, out Vector3 clampedDir))
        {
            LastAiDeclineReason = "outside_window_arc";
            LastAiAimPoint = muzzle + desiredDir * distance;
            LastAiAimErrorDegrees = aimErrorDegrees;
            return false;
        }

        Vector3 erroredDir = ApplyDeterministicAimError(clampedDir, aimErrorDegrees, shooter.OwnerPeerId, _shotSequence + 1);
        if (!IsDirectionWithinAIGunOutArc(shooter, erroredDir, out erroredDir))
        {
            LastAiDeclineReason = "outside_window_arc";
            LastAiAimPoint = muzzle + erroredDir * distance;
            LastAiAimErrorDegrees = aimErrorDegrees;
            return false;
        }

        if (IsAIMuzzleBlocked(shooter, muzzle, muzzle + erroredDir * Mathf.Min(distance, stats.RangeMeters), targetPeerId))
        {
            LastAiDeclineReason = "muzzle_blocked";
            LastAiAimPoint = muzzle + erroredDir * distance;
            LastAiAimErrorDegrees = aimErrorDegrees;
            return false;
        }

        // AI attempts are fresh trigger pulls; cadence is enforced by the controller
        // and weapon cooldown. Without clearing the held edge, non-automatic weapons
        // consume once and every later retry reports consume_failed.
        runtime.UpdateHeldState(false);
        if (!runtime.TryConsumeShot(true, true))
        {
            LastAiDeclineReason = "consume_failed";
            return false;
        }

        Vector3 finalAimPoint = muzzle + erroredDir * Mathf.Clamp(distance, 1.0f, Mathf.Max(1.0f, stats.RangeMeters));
        if (stats.FireMode is WeaponFireMode.Projectile or WeaponFireMode.Lobbed)
            finalAimPoint = muzzle + erroredDir * Mathf.Clamp((aimPoint - muzzle).Length(), 1.0f, Mathf.Max(1.0f, stats.RangeMeters));

        LastAiAimPoint = finalAimPoint;
        LastAiAimErrorDegrees = aimErrorDegrees;
        bool fired = ExecuteShot(shooter, runtime, stats, muzzle, finalAimPoint, erroredDir, runtime.CurrentSpreadDegrees(BaseSpread(stats)), recordLocalFeedback: false);
        LastAiShotHandledBySharedPath = fired;
        LastAiDeclineReason = fired ? string.Empty : "execute_failed";
        if (fired)
            AiShotCount++;
        return fired;
    }

    internal static Vector3 ComputeAIGunOutMuzzle(Kart shooter, ResolvedWeaponStats stats)
    {
        Transform3D t = shooter.GlobalTransform;
        // Gunner side is the left/driver side (-X local). Place muzzle outside the window.
        Vector3 muzzle = t.Origin + t.Basis.X * -0.74f + t.Basis.Y * 1.16f + t.Basis.Z * 0.28f;
        if (stats != null && stats.FireMode == WeaponFireMode.Lobbed)
            muzzle += t.Basis.Y * 0.08f;
        return muzzle;
    }

    public static Vector3 ComputeAILeadAimPoint(Vector3 muzzle, Vector3 targetPoint, Vector3 targetVelocity, ResolvedWeaponStats stats)
    {
        if (stats == null)
            return targetPoint;
        float distance = (targetPoint - muzzle).Length();
        if (stats.FireMode is WeaponFireMode.Projectile or WeaponFireMode.Lobbed)
        {
            float leadTime = AimSolver.ComputeLeadTime(distance, Mathf.Max(0.001f, stats.ProjectileSpeed));
            return targetPoint + targetVelocity * leadTime;
        }

        float t = Mathf.Clamp(distance / Mathf.Max(1.0f, stats.RangeMeters), 0.0f, 1.0f);
        float correction = Mathf.Lerp(0.08f, 0.02f, t);
        return targetPoint + targetVelocity * correction;
    }

    internal static bool IsDirectionWithinAIGunOutArc(Kart shooter, Vector3 direction, out Vector3 clampedDirection)
    {
        clampedDirection = direction;
        if (shooter == null || !GodotObject.IsInstanceValid(shooter))
            return false;
        Vector3 forward = shooter.GlobalTransform.Basis.Z;
        Vector3 right = shooter.GlobalTransform.Basis.X;
        return IsWithinGunOutArc(forward, right, direction, out clampedDirection);
    }

    /// <summary>
    /// Pure arc check for Gun-Out: gunner side is left (-right). Allowed front/side arc is
    /// ±60° from forward; shots that would pass through the cab/right side are rejected.
    /// </summary>
    public static bool IsWithinGunOutArc(Vector3 forward, Vector3 right, Vector3 direction, out Vector3 clampedDirection)
    {
        clampedDirection = direction;
        Vector3 dir = direction;
        float originalY = dir.Y;
        dir.Y = 0.0f;
        if (dir.LengthSquared() < 0.0001f)
        {
            dir = forward;
            dir.Y = 0.0f;
        }
        if (dir.LengthSquared() < 0.0001f)
            dir = Vector3.Forward;
        dir = dir.Normalized();

        Vector3 flatForward = forward;
        flatForward.Y = 0.0f;
        if (flatForward.LengthSquared() < 0.0001f)
            flatForward = Vector3.Forward;
        flatForward = flatForward.Normalized();
        Vector3 flatRight = right;
        flatRight.Y = 0.0f;
        if (flatRight.LengthSquared() < 0.0001f)
            flatRight = Vector3.Right;
        flatRight = flatRight.Normalized();

        // angleFromForward: negative = left (gunner side), positive = right (through cab).
        float angleFromForward = Mathf.Atan2(dir.Dot(flatRight), dir.Dot(flatForward));
        const float arc = Mathf.Pi / 3.0f; // 60 degrees
        bool inArc = angleFromForward >= -arc && angleFromForward <= arc;
        bool pointsIntoCab = angleFromForward > 0.18f; // right side beyond small tolerance
        if (!inArc || pointsIntoCab)
        {
            // Never clamp a rejected cab-side shot back toward the cab; straight
            // ahead or the left/gunner side are the safe edges of the window arc.
            float clampedAngle = Mathf.Clamp(angleFromForward, -arc, 0f);
            Basis yaw = new(Vector3.Up, clampedAngle);
            clampedDirection = (yaw * flatForward).Normalized();
            clampedDirection.Y = Mathf.Clamp(originalY, -0.35f, 0.45f);
            clampedDirection = clampedDirection.Normalized();
            return false;
        }

        clampedDirection = dir;
        clampedDirection.Y = Mathf.Clamp(originalY, -0.35f, 0.45f);
        clampedDirection = clampedDirection.Normalized();
        return true;
    }

    public static Vector3 ApplyDeterministicAimError(Vector3 direction, float errorDegrees, int shooterPeerId, int shotSequence)
    {
        if (Mathf.Abs(errorDegrees) <= 0.001f)
            return direction.Normalized();
        uint seed = unchecked((uint)shooterPeerId * 2654435761u ^ (uint)shotSequence * 1013904223u ^ 0x9E3779B9u);
        float u1 = Hash01(seed);
        float u2 = Hash01(seed ^ 0xA511E9B3u);
        float yawOffset = (u1 * 2.0f - 1.0f) * Mathf.DegToRad(errorDegrees);
        float pitchOffset = (u2 * 2.0f - 1.0f) * Mathf.DegToRad(errorDegrees * 0.35f);
        Basis yaw = new(Vector3.Up, yawOffset);
        Vector3 rotated = (yaw * direction).Normalized();
        Vector3 right = rotated.Cross(Vector3.Up);
        if (right.LengthSquared() < 0.0001f)
            right = Vector3.Right;
        right = right.Normalized();
        rotated = (new Basis(right, pitchOffset) * rotated).Normalized();
        return rotated;
    }

    private static float Hash01(uint x)
    {
        x ^= x >> 16;
        x *= 0x7feb352du;
        x ^= x >> 15;
        x *= 0x846ca68bu;
        x ^= x >> 16;
        return (x & 0x00FFFFFFu) / 16777215.0f;
    }

    private bool IsAIMuzzleBlocked(Kart shooter, Vector3 muzzle, Vector3 targetPoint, int targetRootId = -1)
    {
        PhysicsDirectSpaceState3D space = shooter?.GetWorld3D()?.DirectSpaceState;
        if (space == null)
            return false;
        var query = PhysicsRayQueryParameters3D.Create(muzzle, targetPoint);
        query.CollideWithAreas = false;
        query.CollideWithBodies = true;
        query.CollisionMask = 1u;
        var exclude = new Godot.Collections.Array<Rid>();
        if (shooter != null && GodotObject.IsInstanceValid(shooter))
            exclude.Add(shooter.GetRid());
        query.Exclude = exclude;
        var hit = space.IntersectRay(query);
        if (hit.Count == 0)
            return false;
        Variant colliderVar = hit["collider"];
        GodotObject collider = colliderVar.VariantType == Variant.Type.Object ? colliderVar.AsGodotObject() : null;
        if (collider is Node node)
        {
            // Ignore the shooter's own rig/children and damage root; block on world/other vehicles.
            if (shooter != null && (node == shooter || shooter.IsAncestorOf(node)))
                return false;
            if (node is IDamageReceiver dr && shooter != null && dr.DamageRootId == shooter.DamageRootId)
                return false;
            if (targetRootId >= 0 && node is IDamageReceiver targetReceiver && targetReceiver.DamageRootId == targetRootId)
                return false;
        }
        // Any other hit between muzzle and target point means cover blocks the shot.
        Vector3 pos = hit["position"].AsVector3();
        return pos.DistanceSquaredTo(targetPoint) > 0.35f * 0.35f;
    }

    /// <summary>
    /// Public entry used by Kart.FireWeapon/TriggerGunnerShot. It fires the weapon
    /// through the shared pipeline when this slice owns it, and returns false for
    /// legacy-only gadgets so their existing code can run.
    /// </summary>
    public bool TryFireDirect(Kart shooter)
    {
        if (shooter == null || !GodotObject.IsInstanceValid(shooter) || _game == null)
            return false;
        EnsureCombatServices();
        WeaponRuntime runtime = GetRuntimeForPeer(shooter.OwnerPeerId, out _, out ResolvedWeaponStats stats);
        if (runtime == null || stats == null || !runtime.IsEquipped)
            return false;
        if (stats.Id == WeaponCatalog.EmpShunt)
        {
            if (!runtime.TryConsumeShot(true, true))
                return false;
            FireGadget(shooter, runtime, stats);
            return true;
        }
        if (stats.WieldStyle != WeaponWieldStyle.Handheld)
            return false;
        Vector3 direction = shooter.GlobalTransform.Basis.Z.Normalized();
        if (shooter == _localKart && _aimInitialized)
            direction = ComputeAimDirection(true);
        Vector3 muzzle = shooter == _localKart && _stance != null
            ? _stance.MuzzleWorldPosition
            : shooter.GlobalPosition + Vector3.Up * 0.95f + direction * 1.25f;
        Vector3 aimPoint = muzzle + direction * Mathf.Max(5.0f, stats.RangeMeters);
        if (!runtime.TryConsumeShot(true, true))
            return false;
        return ExecuteShot(shooter, runtime, stats, muzzle, aimPoint, direction, BaseSpread(stats), recordLocalFeedback: shooter == _localKart);
    }

    private static float BaseSpread(ResolvedWeaponStats stats)
    {
        if (stats == null)
            return 0.0f;
        return stats.SpreadDegrees;
    }

    private bool ExecuteShot(
        Kart shooter,
        WeaponRuntime runtime,
        ResolvedWeaponStats stats,
        Vector3 muzzle,
        Vector3 aimPoint,
        Vector3 direction,
        float spreadDegrees,
        bool recordLocalFeedback)
    {
        int shotId = ++_shotSequence;
        uint seed = unchecked((uint)(shotId * 747796405) + 2891336453u);
        int shooterActorId = shooter.OwnerPeerId;
        bool lobbed = stats.FireMode == WeaponFireMode.Lobbed;
        if (lobbed)
        {
            // Solve the low fixed-speed arc to the reticle landing point. This keeps
            // Pinball's landing preview honest instead of always throwing ~30 m.
            Vector3 toLanding = aimPoint - muzzle;
            Vector3 flat = new(toLanding.X, 0.0f, toLanding.Z);
            float horizontalDistance = flat.Length();
            if (horizontalDistance < 0.5f)
            {
                flat = direction;
                flat.Y = 0.0f;
                horizontalDistance = 1.0f;
            }
            flat = flat.LengthSquared() > 0.001f ? flat.Normalized() : shooter.GlobalTransform.Basis.Z.Normalized();
            float speed = Mathf.Max(4.0f, stats.ProjectileSpeed > 0.0f ? stats.ProjectileSpeed : 24.0f);
            float gravity = 18.0f;
            float clampedDistance = Mathf.Clamp(horizontalDistance, 1.0f, Mathf.Max(1.0f, stats.RangeMeters));
            float dy = Mathf.Clamp(toLanding.Y, -12.0f, 18.0f);
            float v2 = speed * speed;
            float discriminant = v2 * v2 - gravity * (gravity * clampedDistance * clampedDistance + 2.0f * dy * v2);
            float launchRadians = discriminant >= 0.0f
                ? Mathf.Atan((v2 - Mathf.Sqrt(discriminant)) / (gravity * clampedDistance))
                : Mathf.DegToRad(42.0f);
            // Low-speed tactical lobs often need a near-flat or slightly downward
            // launch from shoulder height when the landing point is close.
            launchRadians = Mathf.Clamp(launchRadians, Mathf.DegToRad(-15.0f), Mathf.DegToRad(68.0f));
            direction = (flat * Mathf.Cos(launchRadians) + Vector3.Up * Mathf.Sin(launchRadians)).Normalized();
            aimPoint = muzzle + direction * Mathf.Max(8.0f, Mathf.Min(stats.RangeMeters, horizontalDistance));
        }
        var request = new FireRequest
        {
            Stats = stats,
            ShooterActorId = shooterActorId,
            ShooterPeerId = shooter.OwnerPeerId,
            MuzzleOrigin = muzzle,
            AimPoint = aimPoint,
            Direction = direction,
            SpreadDegrees = spreadDegrees,
            ShotId = shotId,
            Seed = seed,
            ShooterNode = shooter,
            IgnoreRootId = shooter.DamageRootId
        };

        if (stats.WieldStyle == WeaponWieldStyle.CabGadget || stats.FireMode is WeaponFireMode.Pulse or WeaponFireMode.Deployable)
        {
            FireGadget(shooter, runtime, stats);
            return true;
        }

        if (stats.FireMode == WeaponFireMode.Hitscan)
        {
            bool confirm = recordLocalFeedback && _combatFeedback != null;
            if (confirm)
                _combatFeedback.ConfirmHitscanImpacts = true;
            ShotResolver.ShotResolveResult result = _shotResolver.ResolveHitscan(shooter.GetWorld3D(), in request, Damage);
            if (confirm)
                _combatFeedback.ConfirmHitscanImpacts = false;
            if (result.RootsHit > 0)
                shooter.RecordBrawlEvent();
            AudioManager.Instance?.PlayWorld(AudioManager.Cue.AssaultFire,
                shooter.GlobalPosition, stats.PelletCount > 1 ? 0.2f : -1.0f,
                (float)GD.RandRange(0.96, 1.06), 90.0f);
        }
        else
        {
            ProjectilePool.ProjectileHandle handle = Projectiles.Launch(in request);
            if (!handle.IsValid)
            {
                runtime.SyncAmmoState(runtime.Magazine + 1, runtime.Reserve);
                return false;
            }
            AudioManager.Instance?.PlayWorld(stats.Id == WeaponCatalog.MagnetHarpoon ? AudioManager.Cue.AssaultFire : AudioManager.Cue.RocketLaunch,
                muzzle, 1.0f, (float)GD.RandRange(0.95, 1.05), 120.0f);
            if (stats.Id == WeaponCatalog.ProblemRpg && !shooter.IsAI && Multiplayer.IsServer())
                TaxiMode.Instance?.RecordRocketFired(shooter.OwnerPeerId);
        }

        ShotCount++;
        if (recordLocalFeedback && shooter == _localKart)
        {
            _stance?.NotifyShotFired();
        }
        SyncRuntimeToAuthority(shooter.OwnerPeerId, runtime);
        if (_network != null && Multiplayer.IsServer() && !shooter.IsAI)
        {
            _network.BroadcastShot(shooter.OwnerPeerId, shotId, stats.Id, muzzle, aimPoint, (byte)stats.FireMode);
            _network.BroadcastAmmo(shooter.OwnerPeerId, runtime.Magazine, runtime.Reserve, stats.Id);
        }
        return true;
    }

    private void FireGadget(Kart shooter, WeaponRuntime runtime, ResolvedWeaponStats stats)
    {
        int shotId = ++_shotSequence;
        var request = new FireRequest
        {
            Stats = stats,
            ShooterActorId = shooter.OwnerPeerId,
            ShooterPeerId = shooter.OwnerPeerId,
            MuzzleOrigin = shooter.GlobalPosition + Vector3.Up * 0.7f,
            AimPoint = shooter.GlobalPosition,
            Direction = Vector3.Up,
            ShotId = shotId,
            Seed = (uint)Mathf.Max(1, shotId),
            ShooterNode = shooter,
            IgnoreRootId = shooter.DamageRootId
        };

        int rootsApplied = 0;
        int totalDamage = 0;
        Vector3 deployOrigin = default;
        float deployRadius = 0.0f;
        if (stats.FireMode == WeaponFireMode.Deployable)
        {
            deployRadius = stats.BlastRadiusMeters > 0.0f ? stats.BlastRadiusMeters : stats.RangeMeters;
            deployOrigin = shooter.GlobalPosition - shooter.GlobalTransform.Basis.Z * 2.8f;
            deployOrigin.Y = Mathf.Max(0.05f, shooter.GlobalPosition.Y - 0.45f);
            var hazard = new OilSlickHazard
            {
                OwnerPeerId = shooter.OwnerPeerId,
                Damage = stats.DirectDamage,
                Radius = deployRadius,
                StunSeconds = 2.2f
            };
            Node parent = GetTree()?.CurrentScene ?? shooter.GetParent();
            parent?.AddChild(hazard);
            hazard.GlobalPosition = deployOrigin;
        }
        else if (stats.FireMode == WeaponFireMode.Pulse)
        {
            FirePulse(shooter, stats, shotId);
            _combatFeedback?.ReplayBlast(shooter.GlobalPosition + Vector3.Up * 0.5f);
            AudioManager.Instance?.PlayWorld(AudioManager.Cue.Explosion, shooter.GlobalPosition, -3.0f, 1.35f, 80.0f);
        }
        else
        {
            Vector3 origin = shooter.GlobalPosition + Vector3.Up * 0.5f;
            BlastResolver.BlastResult result = Blasts.Explode(
                shooter.GetWorld3D(), origin, stats, request, Damage, 999, shooter.DamageRootId);
            rootsApplied = result.RootsApplied;
            totalDamage = result.TotalDamageApplied;
            if (result.RootsApplied > 0)
                shooter.RecordBrawlEvent();
            _combatFeedback?.ReplayBlast(origin);
            AudioManager.Instance?.PlayWorld(AudioManager.Cue.Explosion, shooter.GlobalPosition, -3.0f, 1.35f, 80.0f);
        }
        ShotCount++;
        SyncRuntimeToAuthority(shooter.OwnerPeerId, runtime);
        if (_network != null && Multiplayer.IsServer() && !shooter.IsAI)
        {
            _network.BroadcastGadget(shooter.OwnerPeerId, stats.Id, true, deployOrigin, deployRadius);
            if (stats.FireMode is not (WeaponFireMode.Pulse or WeaponFireMode.Deployable))
            {
                _network.BroadcastBlast(shooter.OwnerPeerId, shotId, stats.Id,
                    shooter.GlobalPosition + Vector3.Up * 0.5f, rootsApplied, totalDamage);
            }
            _network.BroadcastAmmo(shooter.OwnerPeerId, runtime.Magazine, runtime.Reserve, stats.Id);
        }
    }

    /// <summary>
    /// Radial cab gadgets read the authoritative Kart registry instead of a physics
    /// overlap. That keeps the pulse responsive on the same tick a target moves or
    /// spawns and makes it usable by scripted checks without waiting for Jolt sync.
    /// </summary>
    private void FirePulse(Kart shooter, ResolvedWeaponStats stats, int shotId)
    {
        if (_game == null || shooter == null || stats == null)
            return;
        float radius = stats.BlastRadiusMeters > 0.0f ? stats.BlastRadiusMeters : stats.RangeMeters;
        int damage = stats.DirectDamage > 0 ? stats.DirectDamage : stats.BlastCenterDamage;
        int hits = 0;
        Vector3 origin = shooter.GlobalPosition + Vector3.Up * 0.5f;
        _game.FillRegisteredPlayerIds(_pulsePeerIds);
        for (int i = 0; i < _pulsePeerIds.Count; i++)
        {
            int id = _pulsePeerIds[i];
            if (id == shooter.OwnerPeerId)
                continue;
            Kart target = _game.GetKart(id);
            if (target == null || !GodotObject.IsInstanceValid(target) || target == shooter)
                continue;
            Vector3 delta = target.GlobalPosition - shooter.GlobalPosition;
            delta.Y = 0.0f;
            if (delta.LengthSquared() > radius * radius)
                continue;
            Vector3 direction = delta.LengthSquared() > 0.001f ? delta.Normalized() : Vector3.Up;
            var hit = new HitInfo
            {
                Origin = origin,
                ImpactPoint = target.GlobalPosition + Vector3.Up * 0.5f,
                Normal = -direction,
                Direction = direction,
                TargetVelocity = target.LinearVelocity,
                Impulse = stats.Impulse,
                SelfDamageScale = 1.0f,
                Damage = damage,
                Type = DamageType.Shock,
                SourceActorId = shooter.OwnerPeerId,
                SourcePeerId = shooter.OwnerPeerId,
                WeaponId = stats.Id,
                ShotId = shotId,
                DamageRootId = target.DamageRootId,
                PartId = -1,
                FromBlast = true
            };
            DamageResult result = Damage.ApplyHit(target, in hit, shooter.DamageRootId, dedupe: false);
            if (result.Applied)
            {
                hits++;
                if (stats.Id == WeaponCatalog.EmpHorn)
                    target.ApplyStun(2.5f);
            }
        }
        if (hits > 0)
            shooter.RecordBrawlEvent();
    }

    private void OnProjectileImpact(ProjectilePool.ProjectileImpactEvent evt)
    {
        if (evt.DamageResult.Applied && evt.SourcePeerId > 0)
            _game?.GetKart(evt.SourcePeerId)?.RecordBrawlEvent();
        if (_network != null && Multiplayer.IsServer() && evt.SourcePeerId > 0
            && _game?.GetKart(evt.SourcePeerId) is { IsAI: false })
        {
            _network.BroadcastBlast(evt.SourcePeerId, evt.ShotId, evt.WeaponId, evt.ImpactPoint,
                evt.DamageResult.Applied ? 1 : 0, evt.DamageResult.AppliedDamage);
        }
        if (evt.DamageResult.Applied && evt.WeaponId == WeaponCatalog.MagnetHarpoon
            && evt.SourcePeerId > 0 && evt.Collider is Kart target && target.OwnerPeerId != evt.SourcePeerId)
        {
            Kart source = _game?.GetKart(evt.SourcePeerId);
            if (source != null && GodotObject.IsInstanceValid(source))
            {
                Vector3 pull = source.GlobalPosition - target.GlobalPosition;
                pull.Y = 0.0f;
                if (pull.LengthSquared() > 0.01f)
                    target.ApplyCentralImpulse(pull.Normalized() * 2.0f * target.Mass);
                target.ApplyEmpSlow(2.0f);
                GameManager.Weapon sourceWeapon = _game.GetPlayerWeapon(evt.SourcePeerId);
                int tier = sourceWeapon?.Tier ?? 1;
                int bounty = tier >= 2 ? WeaponCatalog.HarpoonCashBountyMk2 : WeaponCatalog.HarpoonCashBountyMk1;
                _game.AwardPayout(evt.SourcePeerId, bounty);
                TaxiMode.Instance?.AddCashScore(evt.SourcePeerId, bounty);
                RunRecordManager.AwardResources(WeaponCatalog.HarpoonScrapBounty, 0, 0);
                source.TriggerSpeechBubble($"HARPOON +${bounty}!");
            }
        }
        _ = evt.ShotId;
    }

    private void OnBlastResolved(ProjectilePool.BlastResolvedEvent evt)
    {
        AudioManager.Instance?.PlayWorld(AudioManager.Cue.Explosion, evt.Origin, 1.2f, (float)GD.RandRange(0.93, 1.07), 120.0f);
        bool hasLocalKart = _localKart != null && GodotObject.IsInstanceValid(_localKart);
        if (hasLocalKart && _localKart.GlobalPosition.DistanceSquaredTo(evt.Origin) < 28.0f * 28.0f)
        {
            (GetViewport()?.GetCamera3D() as TrackCamera)?.AddTrauma(0.45f);
        }
        int sourcePeer = evt.SourcePeerId;
        if (_network != null && Multiplayer.IsServer() && sourcePeer <= 0)
            sourcePeer = _network.SourcePeerForShot(evt.ShotId);
        bool localBlast = hasLocalKart && IsLocalBlastSource(_localKart.OwnerPeerId, sourcePeer);
        if (_network != null && Multiplayer.IsServer() && _game?.GetKart(sourcePeer) is { IsAI: false })
        {
            _network.BroadcastBlast(sourcePeer, evt.ShotId, evt.WeaponId, evt.Origin, evt.RootsApplied, evt.TotalDamageApplied);
        }
        if (localBlast && evt.RootsApplied > 0)
            _hud?.ConfirmHit(false);
    }

    /// <summary>Pure source filter for blast hit confirmation (player vs Rival/unknown).</summary>
    public static bool IsLocalBlastSource(int localPeerId, int sourcePeerId)
        => localPeerId > 0 && sourcePeerId > 0 && localPeerId == sourcePeerId;

    private void UpdatePointerCapture(bool controls, bool aimHeld)
    {
        bool wantCapture = controls && !_uiBlocking && _stance != null
            && (_stance.CurrentStance is CombatStance.StreetStance or CombatStance.KnockedDown
                || (_stance.CurrentStance == CombatStance.GunOut && aimHeld));
        if (wantCapture == _capturedPointer)
            return;
        _capturedPointer = wantCapture;
        if (!IsHeadless())
            Input.MouseMode = wantCapture ? Input.MouseModeEnum.Captured : Input.MouseModeEnum.Visible;
    }

    private static bool IsHeadless()
    {
        return DisplayServer.GetName().Contains("headless", StringComparison.OrdinalIgnoreCase);
    }
}
