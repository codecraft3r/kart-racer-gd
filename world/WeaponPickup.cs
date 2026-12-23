using Godot;
using System;

public partial class WeaponPickup : Area3D
{
    [Export] public GameManager.WeaponClass WeaponType = GameManager.WeaponClass.Rocket;
    [Export] public string WeaponId = string.Empty;
    [Export] public int StartingAmmo = 3;
    [Export] public float RespawnTimeSeconds = 15.0f;

    private Node3D _visual;
    private CollisionShape3D _collisionShape;
    private bool _isAvailable = true;
    private float _respawnTimer;

    public override void _Ready()
    {
        Monitoring = true;
        Monitorable = false;
        CollisionLayer = 0;
        CollisionMask = 1; // Detect karts

        _collisionShape = new CollisionShape3D { Name = "CollisionShape" };
        var box = new BoxShape3D { Size = new Vector3(2.8f, 2.5f, 2.8f) };
        _collisionShape.Shape = box;
        AddChild(_collisionShape);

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
        if (_visual != null)
            _visual.Visible = available;
        SetDeferred(PropertyName.Monitoring, available);
        _respawnTimer = available ? 0.0f : RespawnTimeSeconds;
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
            var newWeapon = new GameManager.Weapon
            {
                Class = ClassFor(pickupId),
                WeaponId = pickupId,
                Tier = 1,
                Ammo = ammo,
                MaxAmmo = ammo,
                Reserve = stats.ReserveAmmo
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
