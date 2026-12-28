using Godot;
using System;

public partial class WeaponPickup : Area3D, IDamageReceiver
{
    [Export] public GameManager.WeaponClass WeaponType = GameManager.WeaponClass.Rocket;
    [Export] public string WeaponId = string.Empty;
    [Export] public int StartingAmmo = 3;
    [Export] public float RespawnTimeSeconds = 15.0f;

    private Node3D _visual;
    private CollisionShape3D _collisionShape;
    private StaticBody3D _hitbox;
    private CollisionShape3D _hitShape;
    private bool _isAvailable = true;
    private float _respawnTimer;
    private int _health = 24;
    private int _damageRootId = -1;
    private ContactShadow _contactShadow;

    public int DamageRootId => _damageRootId;
    public int PickupHealth => _health;
    public int GetPickupHealth() => _health;
    public bool IsAvailableForPickup() => _isAvailable;

    public override void _Ready()
    {
        if (DailyCityRules.Has("double_rockets"))
        {
            WeaponType = GameManager.WeaponClass.Rocket;
            WeaponId = WeaponCatalog.ProblemRpg;
        }
        AddToGroup("combat_pickups");
        Monitoring = true;
        SetDeferred(Area3D.PropertyName.Monitorable, false);
        CollisionLayer = 0;
        CollisionMask = 1; // Detect karts

        _collisionShape = new CollisionShape3D { Name = "CollisionShape" };
        var box = new BoxShape3D { Size = new Vector3(2.8f, 2.5f, 2.8f) };
        _collisionShape.Shape = box;
        AddChild(_collisionShape);

        _damageRootId = -Mathf.Abs((int)(GetInstanceId() & 0x7fffffff));
        if (_damageRootId == 0 || _damageRootId == -1)
            _damageRootId = -900000;
        _hitbox = new StaticBody3D
        {
            Name = "PickupHitbox",
            CollisionLayer = 1,
            CollisionMask = 0
        };
        _hitShape = new CollisionShape3D
        {
            Name = "PickupHitShape",
            Shape = new BoxShape3D { Size = new Vector3(1.75f, 1.75f, 1.75f) },
            Position = Vector3.Up * 0.9f
        };
        _hitbox.AddChild(_hitShape);
        AddChild(_hitbox);

        _visual = new Node3D { Name = "Visual" };
        AddChild(_visual);

        string pickupId = ResolveWeaponId();
        string pickupLabel = WeaponCatalog.GetShortLabel(pickupId);
        GameManager.WeaponClass pickupClass = ClassFor(pickupId);
        Color pickupColor = pickupClass switch
        {
            GameManager.WeaponClass.Rocket => new Color(1.0f, 0.12f, 0.45f),
            GameManager.WeaponClass.Assault => new Color(0.1f, 0.88f, 1.0f),
            _ => new Color(1.0f, 0.78f, 0.12f)
        };

        var crateInstance = new MeshInstance3D
        {
            Name = "CrateMesh",
            Mesh = StreetCase.For(pickupClass == GameManager.WeaponClass.Rocket ? 1 : 2),
            Scale = Vector3.One * 1.35f,
            Layers = 2,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = HighwayBeacons.SignalMaterial,
            Position = Vector3.Up * 0.9f
        };
        _visual.AddChild(crateInstance);

        var label = new Label3D
        {
            Name = "WeaponLabel",
            Text = pickupLabel,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Layers = 2,
            VisibilityRangeEnd = 28f,
            FontSize = 32,
            PixelSize = .013f,
            Modulate = pickupColor,
            OutlineModulate = Colors.Black,
            OutlineSize = 6,
            Position = Vector3.Up * 2f
        };
        _visual.AddChild(label);

        BodyEntered += OnBodyEntered;

        _contactShadow = ContactShadow.Create(1.05f, 0.9f);
        AddChild(_contactShadow);
        // Placed at ground level by TrackBuilder; snap once.
        _contactShadow.SnapToFlat(GlobalPosition);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (!_isAvailable)
        {
            // Only the server runs the respawn clock; every other peer waits for the broadcast,
            // so two peers cannot each consume or revive the same crate.
            if (IsAuthority)
            {
                _respawnTimer -= dt;
                if (_respawnTimer <= 0.0f)
                    PublishAvailability(true);
            }
            return;
        }

        if (_visual != null)
        {
            _visual.RotateY(dt * 2.2f);
        }

        // Keep shadow grounded if placement was deferred by the spawner.
        _contactShadow?.SnapToFlat(GlobalPosition);
    }

    private bool IsAuthority => !Multiplayer.HasMultiplayerPeer() || Multiplayer.IsServer();

    /// <summary>
    /// Availability is authority-owned state. The server decides who arms up and when the
    /// crate returns; clients only render the result, so a crate cannot be claimed twice.
    /// </summary>
    private void PublishAvailability(bool available)
    {
        if (Multiplayer.HasMultiplayerPeer())
            Rpc(nameof(SetAvailabilityRpc), available);
        else
            SetAvailability(available);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void SetAvailabilityRpc(bool available)
    {
        SetAvailability(available);
    }

    private void SetAvailability(bool available)
    {
        _isAvailable = available;
        if (available)
            _health = 24;
        if (_visual != null)
            _visual.Visible = available;
        if (_hitShape != null)
            _hitShape.SetDeferred(CollisionShape3D.PropertyName.Disabled, !available);
        SetDeferred(PropertyName.Monitoring, available);
        _respawnTimer = available ? 0.0f : RespawnTimeSeconds;
        if (_contactShadow != null)
        {
            if (available) _contactShadow.SnapToFlat(GlobalPosition);
            else _contactShadow.HideShadow();
        }
    }

    /// <summary>
    /// Weapon crates are real combat props: a shot resolves through the shared
    /// DamageService to this Area, decrements case integrity, and denies the pickup
    /// until its normal authority-owned respawn window. Claiming the crate still
    /// uses the existing BodyEntered path with no duplicated reward path.
    /// </summary>
    public DamageResult ApplyDamage(in HitInfo hit)
    {
        if (!IsAuthority || !_isAvailable || _health <= 0 || hit.Damage <= 0)
            return DamageResult.Ignored(DamageRootId, hit.PartId, CombatSurface.Wood);
        DestructibleProfile profile = DestructibleProfile.Get("pickup_case");
        float multiplier = profile != null ? profile.EffectiveMultiplier(hit.Type) : 1.0f;
        int scaled = Mathf.RoundToInt(hit.Damage * multiplier);
        if (hit.SourceActorId == DamageRootId)
            scaled = Mathf.RoundToInt(scaled * Mathf.Clamp(hit.SelfDamageScale, 0.0f, 2.0f));
        if (scaled <= 0)
            return DamageResult.Rejected(DamageRootId, hit.PartId, CombatSurface.Wood);
        _health = Mathf.Max(0, _health - scaled);
        bool destroyed = _health <= 0;
        if (destroyed)
        {
            AudioManager.Instance?.PlayWorld(AudioManager.Cue.CollisionMedium, GlobalPosition, 0.2f, 1.15f, 70.0f);
            PublishAvailability(false);
        }
        return new DamageResult(true, false, destroyed, scaled, _health, DamageRootId, hit.PartId, CombatSurface.Wood);
    }

    private void OnBodyEntered(Node body)
    {
        if (!_isAvailable || !IsAuthority)
            return;

        if (body is Kart kart)
        {
            int peerId = kart.OwnerPeerId;
            string pickupId = ResolveWeaponId();
            ResolvedWeaponStats stats = WeaponRules.Resolve(pickupId, 1);
            var currentWeapon = GameManager.Instance?.GetPlayerWeapon(peerId);
            if (currentWeapon != null && WeaponCatalog.CanonicalId(currentWeapon.WeaponId) == pickupId && !currentWeapon.IsDepleted)
            {
                // Already carrying max ammo of this weapon
                return;
            }

            int ammo = stats.MagazineSize;
            int reserve = stats.ReserveAmmo;
            if (DailyCityRules.Has("double_rockets"))
            {
                // ORDNANCE SURGE: every crate becomes a six-rocket Problem Solver.
                ammo = 6;
                reserve = 0;
            }
            bool hasOverclocked = GameManager.Instance?.HasSkill(peerId, "overclocked_ordnance") ?? false;
            if (hasOverclocked)
            {
                ammo = SkillCatalog.OverclockedAmmo(ammo, true);
                reserve = SkillCatalog.OverclockedAmmo(reserve, true);
            }
            var newWeapon = new GameManager.Weapon
            {
                Class = ClassFor(pickupId),
                WeaponId = pickupId,
                Tier = 1,
                Ammo = ammo,
                MaxAmmo = ammo,
                Reserve = reserve
            };
            GameManager.Instance?.SetPlayerWeapon(peerId, newWeapon);

            if (kart.IsLocalPlayer)
                AudioManager.Instance?.PlayLocal(AudioManager.Cue.WeaponPickup);
            else
                AudioManager.Instance?.PlayWorld(AudioManager.Cue.WeaponPickup, GlobalPosition);

            string weaponName = stats.DisplayName;
            kart.TriggerSpeechBubble($"ARMED: {weaponName} [{ammo}]");

            PublishAvailability(false);
        }
    }

    private string ResolveWeaponId()
    {
        if (!string.IsNullOrWhiteSpace(WeaponId))
            return WeaponCatalog.CanonicalId(WeaponId);

        return WeaponType switch
        {
            GameManager.WeaponClass.Rocket => WeaponCatalog.ProblemRpg,
            GameManager.WeaponClass.Assault => WeaponCatalog.RattleMg,
            _ => WeaponCatalog.EmpShunt
        };
    }

    private static GameManager.WeaponClass ClassFor(string id)
    {
        return WeaponCatalog.CanonicalId(id) switch
        {
            WeaponCatalog.ProblemRpg => GameManager.WeaponClass.Rocket,
            WeaponCatalog.RattleMg or WeaponCatalog.SideFlak or WeaponCatalog.PinballGl => GameManager.WeaponClass.Assault,
            _ => GameManager.WeaponClass.Special
        };
    }
}
