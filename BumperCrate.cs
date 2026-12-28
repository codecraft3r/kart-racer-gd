using Godot;

/// <summary>
/// T4 — first combat slice pickup. A cyan double-chevron crate parked at the outer
/// edge of the city (>= 90 m from the depot) that grants the taxi its single
/// carried Nudge Charge. Collecting it hides the crate for 10 s and then puts
/// it back, so the combat loop keeps a steady, readable supply without
/// littering the streets with pickups.
/// </summary>
public partial class BumperCrate : Area3D, IDamageReceiver
{
    public const float RespawnSeconds = 10.0f;
    public static readonly Color CrateColor = new(0.10f, 0.92f, 1.0f, 1.0f);

    private Node3D _visual;
    private CollisionShape3D _hitShape;
    private float _respawnTimer;
    private bool _collected;
    private int _health = 18;
    private int _damageRootId = -1;
    private ContactShadow _contactShadow;

    public bool IsAvailable => !_collected;
    public int DamageRootId => _damageRootId;

    public override void _Ready()
    {
        AddToGroup("combat_pickups");
        Monitoring = true;
        SetDeferred(Area3D.PropertyName.Monitorable, false);
        CollisionLayer = 0;
        CollisionMask = 1;

        var shape = new CollisionShape3D { Name = "CollisionShape" };
        shape.Shape = new BoxShape3D { Size = new Vector3(2.4f, 2.4f, 2.4f) };
        AddChild(shape);

        _damageRootId = -Mathf.Abs((int)(GetInstanceId() & 0x7fffffff));
        if (_damageRootId == 0 || _damageRootId == -1)
            _damageRootId = -900001;
        var hitBody = new StaticBody3D { Name = "BumperHitbox", CollisionLayer = 1, CollisionMask = 0 };
        _hitShape = new CollisionShape3D
        {
            Name = "BumperHitShape",
            Shape = new BoxShape3D { Size = new Vector3(1.9f, 1.9f, 1.9f) },
            Position = Vector3.Up * 1.0f
        };
        hitBody.AddChild(_hitShape);
        AddChild(hitBody);

        _visual = new Node3D { Name = "Visual" };
        AddChild(_visual);

        var box = new MeshInstance3D
        {
            Name = "CrateWireframe",
            Mesh = StreetCase.For(0),
            MaterialOverride = HighwayBeacons.SignalMaterial,
            Scale = Vector3.One * 1.66f,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Layers = 2,
            Position = Vector3.Up * 1.06f
        };
        _visual.AddChild(box);

        _visual.AddChild(new Label3D
        {
            Name = "CrateLabel",
            Text = "NUDGE",
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Layers = 2,
            VisibilityRangeEnd = 28f,
            FontSize = 32,
            PixelSize = .013f,
            OutlineSize = 7,
            Modulate = CrateColor,
            Position = Vector3.Up * 2.32f
        });

        BodyEntered += OnBodyEntered;

        _contactShadow = ContactShadow.Create(1.0f, 0.9f);
        AddChild(_contactShadow);
        _contactShadow.SnapToFlat(GlobalPosition);
    }

    public override void _Process(double delta)
    {
        if (_visual != null && !_collected)
            _visual.RotateY((float)delta * 1.4f);

        if (!_collected)
        {
            _contactShadow?.SnapToFlat(GlobalPosition);
            return;
        }

        _respawnTimer -= (float)delta;
        if (_respawnTimer <= 0.0f)
            SetCollected(false);
    }

    private void OnBodyEntered(Node body)
    {
        if (_collected || body is not Kart kart)
            return;

        if (Multiplayer.HasMultiplayerPeer() && !Multiplayer.IsServer())
            return;

        if (GameManager.Instance?.AddNudgeCharge(kart.OwnerPeerId) != true)
            return;

        SetCollected(true);
        if (!kart.IsAI)
            TaxiMode.Instance?.RecordBumperCrateBroken(kart.OwnerPeerId);
        AudioManager.Instance?.PlayLocal(AudioManager.Cue.WeaponPickup, -2.0f);
    }

    private void SetCollected(bool collected)
    {
        _collected = collected;
        if (!collected)
            _health = 18;
        _respawnTimer = collected ? RespawnSeconds : 0.0f;
        SetDeferred(PropertyName.Monitoring, !collected);
        if (_hitShape != null)
            _hitShape.SetDeferred(CollisionShape3D.PropertyName.Disabled, collected);
        if (_visual != null)
            _visual.Visible = !collected;
        if (_contactShadow != null)
        {
            if (collected) _contactShadow.HideShadow();
            else _contactShadow.SnapToFlat(GlobalPosition);
        }
    }

    public DamageResult ApplyDamage(in HitInfo hit)
    {
        if (_collected || _health <= 0 || hit.Damage <= 0)
            return DamageResult.Ignored(DamageRootId, hit.PartId, CombatSurface.SheetMetal);
        if (Multiplayer.HasMultiplayerPeer() && !Multiplayer.IsServer())
            return DamageResult.Rejected(DamageRootId, hit.PartId, CombatSurface.SheetMetal);
        DestructibleProfile profile = DestructibleProfile.Get("crate");
        float multiplier = profile != null ? profile.EffectiveMultiplier(hit.Type) : 1.0f;
        int scaled = Mathf.RoundToInt(hit.Damage * multiplier);
        if (scaled <= 0)
            return DamageResult.Rejected(DamageRootId, hit.PartId, CombatSurface.SheetMetal);
        _health = Mathf.Max(0, _health - scaled);
        bool destroyed = _health <= 0;
        if (destroyed)
        {
            AudioManager.Instance?.PlayWorld(AudioManager.Cue.CollisionMedium, GlobalPosition, 0.2f, 1.25f, 70.0f);
            SetCollected(true);
        }
        return new DamageResult(true, false, destroyed, scaled, _health, DamageRootId, hit.PartId, CombatSurface.SheetMetal);
    }
}
