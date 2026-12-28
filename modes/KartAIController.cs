using Godot;
using System;
using System.Collections.Generic;

public partial class KartAIController : Node
{
    private enum RivalGunOutState
    {
        Driving,
        Acquiring,
        Aiming,
        Ducking
    }

    private Kart _kart;
    private float _stuckTimer = 0.0f;
    private float _reverseTimer = 0.0f;
    private float _speechTimer = 0.0f;
    private float _ramTelegraphTimer = 0.0f;
    private float _gunnerCooldown = 1.5f;
    private float _empProximitySeconds = 0.0f;
    private float _strobeAccumulator = 0.0f;
    private readonly List<Vector3> _route = new();
    private int _routeIndex;
    private Vector3 _lastObjective = new(float.PositiveInfinity, 0.0f, float.PositiveInfinity);
    private float _routeRefreshTimer;
    private Label3D _rivalLabel;
    private RivalArchetypeRules.RivalArchetype _lastLabeledArchetype = (RivalArchetypeRules.RivalArchetype)(-1);

    private RivalGunOutState _gunOutState = RivalGunOutState.Driving;
    private float _gunOutReactionTimer;
    private float _gunOutDuckTimer;
    private float _gunOutFireCooldown;
    private float _gunOutBlockedGrace;
    private float _gunOutOutOfRangeGrace;
    private int _gunOutTargetPeerId = -1;
    private Vector3 _gunOutAimPoint;
    private Vector3 _gunOutAimVelocity;
    private float _gunOutAimErrorDegrees = 2.5f;
    private bool _gunOutLastShotFired;
    private string _gunOutLastDeclineReason = string.Empty;
    private WeaponStatsCache _weaponStatsCache;

    private static readonly string[] RamTaunts = { "Nice fare, rookie!", "Outta my way!", "Eat bumper!", "That fare was MINE!" };
    private static readonly string[] IdlePhrases =
    {
        "Outta my way!",
        "This fare is mine!",
        "Beep beep!",
        "Pain Taxi coming through!",
        "Out of my way!",
        "Fasten your seatbelts!"
    };

    public override void _Ready()
    {
        _kart = GetParent<Kart>();
        _speechTimer = (float)GD.RandRange(0.0, 10.0);

        _rivalLabel = new Label3D
        {
            Name = "RivalLabel",
            Text = "RIVAL",
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            Font = GD.Load<Font>("res://assets/fonts/PressStart2P-Regular.ttf"),
            FontSize = 36,
            OutlineSize = 16,
            Modulate = _kart.OwnerPeerId % 2 == 0 ? new Color("9bfaff") : new Color("ffd5d2"),
            OutlineModulate = new Color("091129"),
            Position = new Vector3(0.0f, 2.12f, 0.0f)
        };
        SyncArchetypeLabel();
        CallDeferred(nameof(AttachRivalLabel));
    }

    public override void _ExitTree()
    {
        if (_kart != null && GodotObject.IsInstanceValid(_kart))
            RivalGunOutBatch.Instance?.Clear(_kart.OwnerPeerId);
        // If teardown happens before the deferred attach, queue the orphan for deletion
        // instead of dropping the reference and leaking the Label3D.
        if (_rivalLabel != null && GodotObject.IsInstanceValid(_rivalLabel) && !_rivalLabel.IsInsideTree())
            _rivalLabel.QueueFree();
        _rivalLabel = null;
        _kart = null;
    }

    public void SyncArchetypeLabel()
    {
        if (_kart == null || _rivalLabel == null)
            return;

        _lastLabeledArchetype = _kart.RivalArchetype;
        if ((TaxiMode.Instance?.ShiftNumber ?? 1) <= 1 && _kart.RivalArchetype == RivalArchetypeRules.RivalArchetype.Hustler)
        {
            _rivalLabel.Text = "RIVAL";
            _rivalLabel.Modulate = _kart.OwnerPeerId % 2 == 0 ? new Color("9bfaff") : new Color("ffd5d2");
            return;
        }

        var spec = RivalArchetypeRules.Get(_kart.RivalArchetype);
        _rivalLabel.Text = spec.Label;
        _rivalLabel.Modulate = _kart.RivalArchetype switch
        {
            RivalArchetypeRules.RivalArchetype.Enforcer => new Color("ff5a1f"),
            RivalArchetypeRules.RivalArchetype.Gunner => new Color("f7cb53"),
            RivalArchetypeRules.RivalArchetype.MetroInterceptor => new Color("ff2a55"),
            _ => new Color("19dbe8")
        };
    }

    private void AttachRivalLabel()
    {
        if (_kart == null || !GodotObject.IsInstanceValid(_kart))
        {
            if (_rivalLabel != null && GodotObject.IsInstanceValid(_rivalLabel) && !_rivalLabel.IsInsideTree())
                _rivalLabel.QueueFree();
            _rivalLabel = null;
            return;
        }
        if (_rivalLabel != null && GodotObject.IsInstanceValid(_rivalLabel) && !_rivalLabel.IsInsideTree())
            _kart.AddChild(_rivalLabel);
    }

    public int GetGunOutState() => (int)_gunOutState;
    public int GetGunOutTargetPeerId() => _gunOutTargetPeerId;
    public Vector3 GetGunOutAimPoint() => _gunOutAimPoint;
    public Vector3 GetGunOutAimVelocity() => _gunOutAimVelocity;
    public float GetGunOutAimErrorDegrees() => _gunOutAimErrorDegrees;
    public float GetGunOutFireCooldown() => _gunOutFireCooldown;
    public bool GetGunOutLastShotFired() => _gunOutLastShotFired;
    public string GetGunOutLastDeclineReason() => _gunOutLastDeclineReason;

    public static float GetReactionDelaySeconds(RivalArchetypeRules.RivalArchetype archetype, int ownerPeerId)
    {
        // Deterministic 0.35..0.6 s per rival.
        float t = (Mathf.PosMod(ownerPeerId * 37, 100)) / 100.0f;
        float baseDelay = Mathf.Lerp(0.35f, 0.6f, t);
        return archetype == RivalArchetypeRules.RivalArchetype.Gunner ? Mathf.Max(0.35f, baseDelay - 0.08f) : baseDelay;
    }

    public static float GetFireCadenceSeconds(RivalArchetypeRules.RivalArchetype archetype, string weaponId)
    {
        if (string.Equals(weaponId, WeaponCatalog.ProblemRpg, StringComparison.Ordinal))
            return archetype == RivalArchetypeRules.RivalArchetype.Gunner ? 3.4f : 4.2f;
        if (string.Equals(weaponId, WeaponCatalog.PinballGl, StringComparison.Ordinal))
            return archetype == RivalArchetypeRules.RivalArchetype.Gunner ? 1.8f : 2.4f;
        if (string.Equals(weaponId, WeaponCatalog.SideFlak, StringComparison.Ordinal))
            return archetype == RivalArchetypeRules.RivalArchetype.Gunner ? 1.2f : 1.8f;
        if (string.Equals(weaponId, WeaponCatalog.MagnetHarpoon, StringComparison.Ordinal))
            return archetype == RivalArchetypeRules.RivalArchetype.Gunner ? 1.4f : 2.0f;
        // Rattle MG / default handheld burst cadence.
        return archetype == RivalArchetypeRules.RivalArchetype.Gunner ? 0.22f : 0.55f;
    }

    public static float GetAimErrorDegrees(RivalArchetypeRules.RivalArchetype archetype, float distanceMeters)
    {
        float baseError = archetype == RivalArchetypeRules.RivalArchetype.Gunner ? 2.2f : 4.2f;
        float distancePenalty = Mathf.Clamp((distanceMeters - 12.0f) * 0.08f, 0.0f, 3.5f);
        return baseError + distancePenalty;
    }

    public static bool CanUseGunOut(RivalArchetypeRules.RivalArchetype archetype, GameManager.Weapon weapon)
    {
        if (archetype == RivalArchetypeRules.RivalArchetype.MetroInterceptor)
            return false;
        if (weapon == null || weapon.IsDepleted)
            return false;
        string id = WeaponCatalog.CanonicalId(weapon.WeaponId);
        if (!WeaponRules.IsKnown(id))
            return false;
        ResolvedWeaponStats stats = WeaponRules.Resolve(id, Mathf.Clamp(weapon.Tier, 1, 2));
        return stats != null && stats.WieldStyle == WeaponWieldStyle.Handheld;
    }

    /// <summary>
    /// Reuses the last resolved immutable snapshot for a stable weapon+tier so the
    /// per-physics-tick Gun-Out path does not rebuild it (and its strings) twice.
    /// </summary>
    private ResolvedWeaponStats ResolveWeaponCached(string rawId, int tier, out string canonicalId)
        => _weaponStatsCache.Resolve(rawId, tier, out canonicalId);

    public override void _PhysicsProcess(double delta)
    {
        using var perf = PerfProbe.Measure(PerfHotspot.AiControllerPhysics);
        if (_kart == null || !GodotObject.IsInstanceValid(_kart))
            return;

        if (_kart.RivalArchetype != _lastLabeledArchetype)
            SyncArchetypeLabel();

        if (TaxiMode.Instance == null || !TaxiMode.Instance.MatchActive)
        {
            _kart.SetAIInput(0.0f, 0.0f);
            return;
        }

        if (_kart.StunTimer > 0.0f)
        {
            _kart.SetAIInput(0.0f, 0.0f);
            if (_gunOutState != RivalGunOutState.Driving)
                BeginGunOutDuck(immediate: true);
            else
                RivalGunOutBatch.Instance?.Clear(_kart.OwnerPeerId);
            return;
        }

        float dt = (float)delta;
        var archetype = _kart.RivalArchetype;
        var playerKart = GameManager.Instance?.GetKart(1);
        bool validPlayer = playerKart != null && GodotObject.IsInstanceValid(playerKart);

        // Archetype label flashes for Enforcer telegraph and MetroInterceptor siren
        _strobeAccumulator += dt;
        if (archetype == RivalArchetypeRules.RivalArchetype.MetroInterceptor && _rivalLabel != null)
        {
            bool redPhase = Mathf.Sin(_strobeAccumulator * 14.0f) >= 0.0f;
            _rivalLabel.Modulate = redPhase ? new Color(1.0f, 0.14f, 0.28f) : new Color(0.18f, 0.56f, 1.0f);
        }
        else if (archetype == RivalArchetypeRules.RivalArchetype.Enforcer && _ramTelegraphTimer > 0.0f && _rivalLabel != null)
        {
            bool flash = Mathf.Sin(_strobeAccumulator * 24.0f) >= 0.0f;
            _rivalLabel.Modulate = flash ? Colors.White : new Color(1.0f, 0.22f, 0.08f);
        }

        Vector3 targetPos = Vector3.Zero;
        bool hasPassenger = _kart.ActivePassenger.HasValue;
        bool isRammingPlayer = false;

        if (archetype == RivalArchetypeRules.RivalArchetype.MetroInterceptor && validPlayer)
        {
            targetPos = playerKart.GlobalPosition;
            isRammingPlayer = true;
            float dist = _kart.GlobalPosition.DistanceTo(playerKart.GlobalPosition);
            if (dist <= 6.0f)
            {
                _empProximitySeconds += dt;
                if (_empProximitySeconds >= 2.0f)
                {
                    _empProximitySeconds = 0.0f;
                    playerKart.ApplyEmpSlow(1.5f);
                    _kart.TriggerSpeechBubble("EMP LOCK!");
                }
            }
            else
            {
                _empProximitySeconds = Mathf.Max(0.0f, _empProximitySeconds - dt * 0.5f);
            }
        }
        else if (archetype == RivalArchetypeRules.RivalArchetype.Enforcer && validPlayer)
        {
            float dist = _kart.GlobalPosition.DistanceTo(playerKart.GlobalPosition);
            if (dist < 50.0f || playerKart.ActivePassenger.HasValue)
            {
                targetPos = playerKart.GlobalPosition;
                isRammingPlayer = true;
                if (dist < 22.0f && _ramTelegraphTimer <= 0.0f)
                {
                    _ramTelegraphTimer = 0.75f;
                    _kart.TriggerSpeechBubble("RAM INBOUND!");
                }
            }
            else
            {
                targetPos = playerKart.GlobalPosition;
            }
            _ramTelegraphTimer = Mathf.Max(0.0f, _ramTelegraphTimer - dt);
        }
        else if (archetype == RivalArchetypeRules.RivalArchetype.Gunner && validPlayer)
        {
            Vector3 toMe = _kart.GlobalPosition - playerKart.GlobalPosition;
            toMe.Y = 0.0f;
            float dist = toMe.Length();
            Vector3 radial = dist > 0.1f ? toMe / dist : Vector3.Right;
            Vector3 orbitPos = playerKart.GlobalPosition + radial.Rotated(Vector3.Up, 0.45f) * 24.0f;
            targetPos = dist > 36.0f ? playerKart.GlobalPosition : orbitPos;
            GameManager.Instance?.EnsureGunnerWeapon(_kart.OwnerPeerId);
        }
        else
        {
            // Hustler (default)
            bool shouldFlee = validPlayer
                && ((GameManager.Instance?.GetPlayerHealth(_kart.OwnerPeerId) ?? 100) < 40
                    || GameManager.Instance?.GetPlayerWeapon(1) != null)
                && _kart.GlobalPosition.DistanceTo(playerKart.GlobalPosition) < 22.0f;

            if (shouldFlee)
            {
                Vector3 away = (_kart.GlobalPosition - playerKart.GlobalPosition);
                away.Y = 0.0f;
                away = away.LengthSquared() > 0.1f ? away.Normalized() : Vector3.Forward;
                targetPos = _kart.GlobalPosition + away * 35.0f;
            }
            else if (hasPassenger)
            {
                targetPos = TaxiMode.Instance.GetPlayerDestination(_kart.OwnerPeerId);
            }
            else
            {
                if (validPlayer && playerKart.ActivePassenger.HasValue)
                {
                    float distToPlayer = _kart.GlobalPosition.DistanceTo(playerKart.GlobalPosition);
                    if (distToPlayer < 24.0f)
                    {
                        targetPos = playerKart.GlobalPosition;
                        isRammingPlayer = true;
                        if (GD.Randf() < dt * 0.4f)
                        {
                            _kart.TriggerSpeechBubble(RamTaunts[GD.RandRange(0, RamTaunts.Length - 1)]);
                        }
                    }
                }

                if (!isRammingPlayer)
                {
                    targetPos = TaxiMode.Instance.GetStrategicPickupPosition(_kart.GlobalPosition, _kart.OwnerPeerId);
                }
            }
        }

        if (targetPos == Vector3.Zero)
        {
            _kart.SetAIInput(0.0f, 0.0f);
            return;
        }

        _routeRefreshTimer -= dt;
        Vector3 currentPos = _kart.GlobalPosition;
        float distToTarget = currentPos.DistanceTo(targetPos);

        UpdateGunOut(dt, playerKart, validPlayer);

        if (TrackBuilder.Instance != null &&
            (_routeRefreshTimer <= 0.0f || _lastObjective.DistanceSquaredTo(targetPos) > 1.0f || _routeIndex >= _route.Count))
        {
            TrackBuilder.Instance.FillStreetRoute(currentPos, targetPos, _route);
            _routeIndex = 0;
            _lastObjective = targetPos;
            _routeRefreshTimer = 1.5f;
        }

        Vector3 steeringTarget = targetPos;
        while (_routeIndex < _route.Count)
        {
            steeringTarget = _route[_routeIndex];
            float waypointDistance = currentPos.DistanceTo(steeringTarget);
            bool finalWaypoint = _routeIndex == _route.Count - 1;
            if (waypointDistance > (finalWaypoint ? 3.5f : 5.0f))
                break;
            _routeIndex++;
        }

        if (_routeIndex < _route.Count)
            steeringTarget = _route[_routeIndex];
        else
            steeringTarget = targetPos;

        Vector3 toTargetVec = steeringTarget - currentPos;
        float targetAngle = Mathf.Atan2(toTargetVec.X, toTargetVec.Z);
        float angleDiff = WrapAngle(targetAngle - _kart.Rotation.Y);
        float steer = Mathf.Clamp(-angleDiff * 2.2f, -1.0f, 1.0f);

        float forward = 1.0f;
        if (Mathf.Abs(angleDiff) > 1.05f)
            forward = 0.15f;
        else if (Mathf.Abs(angleDiff) > 0.55f)
            forward = 0.45f;

        if (!isRammingPlayer && archetype == RivalArchetypeRules.RivalArchetype.Hustler && distToTarget < (hasPassenger ? 10.0f : 8.0f))
        {
            Vector3 stoppingVelocity = _kart.LinearVelocity;
            stoppingVelocity.Y = 0.0f;
            float stoppingSpeed = stoppingVelocity.Length();
            forward = distToTarget < 4.0f ? (stoppingSpeed > 0.8f ? -0.35f : 0.0f) : 0.25f;
        }

        Vector3 planarVelocity = _kart.LinearVelocity;
        planarVelocity.Y = 0.0f;
        float speed = planarVelocity.Length();
        if (_reverseTimer > 0.0f)
        {
            _reverseTimer -= dt;
            forward = -0.8f;
        }
        else
        {
            if (forward > 0.1f && speed < 0.6f)
            {
                _stuckTimer += dt;
                if (_stuckTimer > 1.8f)
                {
                    _reverseTimer = 1.2f;
                    _stuckTimer = 0.0f;

                    if (GD.Randf() < 0.5f)
                        _kart.TriggerSpeechBubble("Move it!");
                }
            }
            else
            {
                _stuckTimer = Mathf.Max(0.0f, _stuckTimer - dt);
            }
        }

        _speechTimer += dt;
        if (_speechTimer > 20.0f)
        {
            _speechTimer = 0.0f;
            if (GD.Randf() < 0.35f)
            {
                _kart.TriggerSpeechBubble(IdlePhrases[GD.RandRange(0, IdlePhrases.Length - 1)]);
            }
        }

        _kart.SetAIInput(forward, steer);
    }

    private void UpdateGunOut(float dt, Kart playerKart, bool validPlayer)
    {
        _gunOutLastShotFired = false;
        _gunOutLastDeclineReason = string.Empty;

        if (_kart == null || !GodotObject.IsInstanceValid(_kart))
            return;

        var archetype = _kart.RivalArchetype;
        var weapon = GameManager.Instance?.GetPlayerWeapon(_kart.OwnerPeerId);
        int tier = Mathf.Clamp(weapon?.Tier ?? 1, 1, 2);
        ResolvedWeaponStats stats = ResolveWeaponCached(weapon?.WeaponId, tier, out string weaponId);
        bool canUse = archetype != RivalArchetypeRules.RivalArchetype.MetroInterceptor
            && weapon != null && !weapon.IsDepleted
            && stats != null && stats.WieldStyle == WeaponWieldStyle.Handheld;
        bool offlineOrServer = !Multiplayer.HasMultiplayerPeer() || Multiplayer.MultiplayerPeer is OfflineMultiplayerPeer || Multiplayer.IsServer();
        if (!offlineOrServer)
        {
            // Live network client-side AI does not own firing; keep legacy behavior dormant.
            _gunOutState = RivalGunOutState.Driving;
            _gunOutTargetPeerId = -1;
            RivalGunOutBatch.Instance?.Clear(_kart.OwnerPeerId);
            return;
        }

        if (_kart.StunTimer > 0.0f)
        {
            BeginGunOutDuck();
            return;
        }

        if (!canUse)
        {
            if (_gunOutState != RivalGunOutState.Driving)
                BeginGunOutDuck(immediate: true);
            else
                RivalGunOutBatch.Instance?.Clear(_kart.OwnerPeerId);
            _gunOutTargetPeerId = -1;
            return;
        }

        Kart target = ResolveGunOutTarget(playerKart, validPlayer);
        if (target == null)
        {
            _gunOutOutOfRangeGrace += dt;
            if (_gunOutState != RivalGunOutState.Driving && _gunOutOutOfRangeGrace > 0.35f)
                BeginGunOutDuck();
            else if (_gunOutState == RivalGunOutState.Driving)
                RivalGunOutBatch.Instance?.Clear(_kart.OwnerPeerId);
            _gunOutTargetPeerId = -1;
            TickGunOutDuck(dt);
            return;
        }

        _gunOutTargetPeerId = target.OwnerPeerId;
        _gunOutAimPoint = target.GlobalPosition + Vector3.Up * 0.35f;
        _gunOutAimVelocity = target.LinearVelocity;

        float distance = _kart.GlobalPosition.DistanceTo(target.GlobalPosition);
        float maxRange = stats?.RangeMeters ?? 40.0f;
        float engageRange = Mathf.Min(maxRange + 4.0f, archetype == RivalArchetypeRules.RivalArchetype.Gunner ? 42.0f : 34.0f);
        float minRange = 4.0f;
        if (distance > engageRange || distance < minRange)
        {
            _gunOutOutOfRangeGrace += dt;
            if (_gunOutOutOfRangeGrace > 0.45f)
                BeginGunOutDuck();
            TickGunOutDuck(dt);
            return;
        }

        _gunOutOutOfRangeGrace = 0.0f;

        if (_gunOutState == RivalGunOutState.Driving)
        {
            _gunOutState = RivalGunOutState.Acquiring;
            _gunOutReactionTimer = GetReactionDelaySeconds(archetype, _kart.OwnerPeerId);
            _gunOutAimErrorDegrees = GetAimErrorDegrees(archetype, distance);
            _gunOutBlockedGrace = 0.0f;
            _gunOutDuckTimer = 0.0f;
        }

        if (_gunOutState == RivalGunOutState.Ducking)
        {
            TickGunOutDuck(dt);
            return;
        }

        if (_gunOutState == RivalGunOutState.Acquiring)
        {
            _gunOutReactionTimer -= dt;
            _gunOutAimErrorDegrees = GetAimErrorDegrees(archetype, distance);
            UpdateGunOutVisual(target);
            if (_gunOutReactionTimer > 0.0f)
                return;
            _gunOutState = RivalGunOutState.Aiming;
            _gunOutFireCooldown = archetype == RivalArchetypeRules.RivalArchetype.Gunner ? 0.12f : 0.35f;
        }

        if (_gunOutState != RivalGunOutState.Aiming)
            return;

        _gunOutAimErrorDegrees = GetAimErrorDegrees(archetype, distance);
        UpdateGunOutVisual(target);

        // Keep aiming while in range/LOS; fire on cadence.
        _gunOutFireCooldown -= dt;
        if (_gunOutFireCooldown > 0.0f)
            return;

        bool fired = TryFireGunOut(target, stats);
        _gunOutLastShotFired = fired;
        if (fired)
        {
            _gunOutBlockedGrace = 0.0f;
            _gunOutFireCooldown = GetFireCadenceSeconds(archetype, weaponId);
            _gunOutLastDeclineReason = string.Empty;
            RivalGunOutBatch.Instance?.NotifyShotFired(_kart.OwnerPeerId, CombatDirector.Instance?.LastAiAimPoint ?? _gunOutAimPoint);
        }
        else
        {
            _gunOutLastDeclineReason = CombatDirector.Instance?.GetLastAiDeclineReason() ?? string.Empty;
            if (_gunOutLastDeclineReason == "outside_window_arc" || _gunOutLastDeclineReason == "muzzle_blocked")
            {
                _gunOutBlockedGrace += dt;
                _gunOutFireCooldown = 0.18f;
                if (_gunOutBlockedGrace >= 0.45f)
                    BeginGunOutDuck();
            }
            else if (_gunOutLastDeclineReason == "depleted" || _gunOutLastDeclineReason == "no_handheld")
            {
                BeginGunOutDuck();
            }
            else
            {
                // Reload/cooldown/empty-magazine-with-reserve: hold aim and retry shortly.
                _gunOutFireCooldown = 0.18f;
            }
        }
    }

    private Kart ResolveGunOutTarget(Kart playerKart, bool validPlayer)
    {
        if (!validPlayer || playerKart == null || !GodotObject.IsInstanceValid(playerKart))
            return null;
        if (playerKart == _kart)
            return null;
        if (playerKart.IsAI)
            return null;
        if (playerKart.ActivePassenger.HasValue)
        {
            // Fare actors are not combat targets; hostile player cab still is.
        }
        int health = GameManager.Instance?.GetPlayerHealth(playerKart.OwnerPeerId) ?? 0;
        if (health <= 0)
            return null;
        // Exclude dead/wrecked targets: no health or invalid instance.
        return playerKart;
    }

    private bool TryFireGunOut(Kart target, ResolvedWeaponStats stats)
    {
        if (CombatDirector.Instance == null || _kart == null || target == null)
            return false;
        if (Multiplayer.HasMultiplayerPeer() && Multiplayer.MultiplayerPeer is not OfflineMultiplayerPeer && !Multiplayer.IsServer())
        {
            // Legacy route for live network AI clients is not expected, but keep safe.
            _kart.TriggerGunnerShot();
            return true;
        }

        // Interceptor keeps legacy route if it ever gets here.
        if (_kart.RivalArchetype == RivalArchetypeRules.RivalArchetype.MetroInterceptor)
        {
            _kart.TriggerGunnerShot();
            return true;
        }

        Vector3 aimPoint = target.GlobalPosition + Vector3.Up * 0.34f;
        Vector3 aimVelocity = target.LinearVelocity;
        return CombatDirector.Instance.TryFireAIRival(_kart, aimPoint, aimVelocity, _gunOutAimErrorDegrees, target.OwnerPeerId);
    }

    private void BeginGunOutDuck(bool immediate = false)
    {
        if (_kart == null || !GodotObject.IsInstanceValid(_kart))
            return;
        if (immediate)
        {
            _gunOutState = RivalGunOutState.Driving;
            _gunOutTargetPeerId = -1;
            _gunOutDuckTimer = 0.0f;
            _gunOutReactionTimer = 0.0f;
            _gunOutBlockedGrace = 0.0f;
            _gunOutOutOfRangeGrace = 0.0f;
            RivalGunOutBatch.Instance?.Clear(_kart.OwnerPeerId);
            return;
        }
        if (_gunOutState == RivalGunOutState.Driving)
        {
            RivalGunOutBatch.Instance?.Clear(_kart.OwnerPeerId);
            return;
        }
        // Do not restart an in-progress duck while the out-of-range grace keeps
        // accumulating; the timer must be allowed to finish and return to Driving.
        if (_gunOutState == RivalGunOutState.Ducking)
            return;
        _gunOutState = RivalGunOutState.Ducking;
        _gunOutDuckTimer = 0.18f;
        _gunOutReactionTimer = 0.0f;
        _gunOutBlockedGrace = 0.0f;
    }

    private void TickGunOutDuck(float dt)
    {
        if (_gunOutState != RivalGunOutState.Ducking)
            return;
        _gunOutDuckTimer -= dt;
        if (_gunOutDuckTimer <= 0.0f)
        {
            _gunOutState = RivalGunOutState.Driving;
            _gunOutTargetPeerId = -1;
            RivalGunOutBatch.Instance?.Clear(_kart.OwnerPeerId);
        }
        else
        {
            // Keep last pose briefly while ducking.
            RivalGunOutBatch.GetOrCreate(_kart)?.SetPose(_kart.OwnerPeerId, _kart?.GlobalTransform ?? Transform3D.Identity, _gunOutAimPoint, false);
        }
    }

    private void UpdateGunOutVisual(Kart target)
    {
        if (_kart == null || target == null)
            return;
        RivalGunOutBatch.GetOrCreate(_kart)?.SetPose(_kart.OwnerPeerId, _kart.GlobalTransform, _gunOutAimPoint, true);
    }

    private float WrapAngle(float angle)
    {
        while (angle > Mathf.Pi) angle -= Mathf.Tau;
        while (angle < -Mathf.Pi) angle += Mathf.Tau;
        return angle;
    }
}
