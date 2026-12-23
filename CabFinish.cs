using Godot;
using Slot = CosmeticCatalog.CosmeticSlot;

public partial class Kart
{
    private static readonly string[] CoachNames = { "neon", "city", "sport", "future", "luxury", "crown" };
    private static readonly ArrayMesh[] CoachMeshes = new ArrayMesh[CoachNames.Length];
    private static readonly StringName SuspensionParam = new("suspension");
    private Vector3 _lastAxleUp = Vector3.Up;
    private static readonly StringName DriveParam = new("drive");
    private static Shader _coachShader;
    private const int BakedDriverMask = 1 << 25;
    private bool _bakedDriverHidden;
    private readonly CabDamage _panels = new();
    private MeshInstance3D _bodywork, _roof;
    private CabDebris _debris;
    private ShaderMaterial _finish;
    private ShaderMaterial _looseFinish;
    private Vector4 _axles;
    private float _roll;
    private Vector4 _lastDrive;
    private int _engine, _tires, _armor;
    private string _paintId = "", _roofId = "", _trailId = "";
    internal int StyleRevision { get; private set; }
    internal bool BakedDriverHidden => _bakedDriverHidden;
    internal string GlowId { get; private set; } = "";
    internal float DamageScale => 1f - .06f * _armor;

    // This matches the baked module IDs. IDs 20..23 are the wheels.
    private static int HiddenKits(int engine, int tires, int armor)
    {
        int mask = 0;
        for (int tier = 0; tier < 3; tier++)
        {
            if (engine <= tier) mask |= 1 << (12 + tier);
            if (tires <= tier) mask |= 1 << (15 + tier);
            if (armor <= tier) mask |= 1 << (tier == 2 ? 24 : 18 + tier);
        }
        return mask;
    }

    private bool ShowTaxiSign => _roofId == "" && (VehicleOption != 5 || CrownRoofSignVisible);

    private void ApplyVehicleVisual()
    {
        if (_visualContainer == null) return;
        if (_bodywork == null)
        {
            _bodywork = new MeshInstance3D { Name = "VehicleOptionVisual", ExtraCullMargin = .5f };
            _visualContainer.AddChild(_bodywork);
            _debris = new CabDebris { Name = "CabDebris" };
            AddChild(_debris);
        }
        var mesh = CoachMeshes[VehicleOption] ??= GD.Load<ArrayMesh>(
            $"res://assets/coachworks/{CoachNames[VehicleOption]}.res");
        _bodywork.Mesh = mesh;
        _coachShader ??= GD.Load<Shader>("res://assets/shader/coachwork.gdshader");
        _finish = new ShaderMaterial { Shader = _coachShader };
        _bodywork.MaterialOverride = _finish;
        _looseFinish = null;
        _axles = mesh.GetMeta("axles").AsVector4();
        _finish.SetShaderParameter("axles", _axles);
        _roll = 0;
        _lastDrive = default;
        _lastAxleUp = Vector3.Up;
        _engine = _tires = _armor = 0;
        _paintId = _roofId = _trailId = GlowId = "";
        _panels.Reset();
        _debris.Clear();
        _visualContainer.GetNodeOrNull<DrivingVfx>("DrivingVfx")?.SetCosmetics("", "");
        RefreshBodyColor();
        FitRoof();
        RefreshPanels();
        StyleRevision++;
    }

    private void RefreshBodyColor()
    {
        if (_finish == null || IsAI) return;
        var mesh = _bodywork.Mesh;
        Color paint = mesh.GetMeta("paint").AsColor();
        if (VehicleOption == 5)
            paint = CrownPaintIndex switch { 1 => new Color("253961"), 2 => new Color("ffeada"), _ => paint };
        if (CosmeticCatalog.Find(_paintId) is { } livery)
            paint = Color.FromString(livery.HexColor, paint);
        _finish.SetShaderParameter("paint", paint);
        _finish.SetShaderParameter("trim", mesh.GetMeta("trim"));
        _looseFinish = null;
    }

    internal void SetRivalLivery(Color paint, Color trim, Color sign)
    {
        if (_finish == null) return;
        _finish.SetShaderParameter("paint", paint);
        _finish.SetShaderParameter("trim", trim);
        _finish.SetShaderParameter("sign_color", sign);
        _finish.SetShaderParameter("rival", true);
        _looseFinish = null;
    }

    internal void ApplyLocalStyle(RunRecordManager.RunRecordData data)
    {
        if (IsAI || _bodywork == null) return;
        string paint = CabLoadout.Selected(data, VehicleOption, Slot.Paint);
        string roof = CabLoadout.Selected(data, VehicleOption, Slot.Topper);
        string glow = CabLoadout.Selected(data, VehicleOption, Slot.Underglow);
        string trail = CabLoadout.Selected(data, VehicleOption, Slot.DriftTrail);
        // Network races use stock handling; a local save cannot grant an advantage.
        bool solo = IsOffline();
        int engine = solo ? CabUpgradeRules.Level(data, VehicleOption, CabUpgradeRules.Engine) : 0;
        int tires = solo ? CabUpgradeRules.Level(data, VehicleOption, CabUpgradeRules.Tires) : 0;
        int armor = solo ? CabUpgradeRules.Level(data, VehicleOption, CabUpgradeRules.Armor) : 0;
        if ((_paintId, _roofId, GlowId, _trailId, _engine, _tires, _armor) ==
            (paint, roof, glow, trail, engine, tires, armor)) return;
        bool replaceRoof = _roofId != roof;
        (_paintId, _roofId, GlowId, _trailId) = (paint, roof, glow, trail);
        (_engine, _tires, _armor) = (engine, tires, armor);
        ApplyVehicleStats();
        RefreshBodyColor();
        if (replaceRoof) FitRoof();
        _visualContainer.GetNodeOrNull<DrivingVfx>("DrivingVfx")?.SetCosmetics(glow, trail);
        RefreshPanels();
        StyleRevision++;
    }

    private void FitRoof()
    {
        if (_roof != null)
        {
            _visualContainer.RemoveChild(_roof);
            _roof.QueueFree();
        }
        _roof = CabTopper.Create(_roofId);
        if (_roof == null) return;
        _roof.Position = _bodywork.Mesh.GetMeta("mount").AsVector3();
        _visualContainer.AddChild(_roof);
    }

    private void PlantWheels(Basis chassis, Vector3 groundNormal)
    {
        if (_finish == null) return;
        Vector3 up = chassis.Transposed() * groundNormal;
        if (up.DistanceSquaredTo(_lastAxleUp) < 0.0000001f) return;
        _lastAxleUp = up;
        _finish.SetShaderParameter(SuspensionParam, new Basis(new Quaternion(Vector3.Up, up.Normalized())));
    }

    internal void StepWheels(float delta, bool braking, bool boosting)
    {
        if (_finish == null) return;
        float speed = LinearVelocity.Dot(GlobalBasis.Z);
        float steer = Mathf.Clamp(_steeringInput, -1f, 1f);
        _roll = Mathf.PosMod(_roll + delta * speed / (_axles.Y + .21f), Mathf.Tau);
        var drive = new Vector4(_roll, -steer * .37f, braking ? 1f : 0f, boosting ? 1f : 0f);
        if (drive.IsEqualApprox(_lastDrive)) return;
        _lastDrive = drive;
        _finish.SetShaderParameter(DriveParam, drive);
    }

    public int GetMissingPanels() => _panels.Missing;
    public Vector4 GetCabDents() => _panels.Dents;

    private int HiddenPanels(int missing, bool includeBakedDriver = true)
    {
        int mask = missing | HiddenKits((missing & (1 << 2)) != 0 ? 0 : _engine, _tires,
            (missing & (1 << 1)) != 0 ? 0 : _armor);
        if (!ShowTaxiSign) mask |= 1 << 7;
        if (includeBakedDriver && _bakedDriverHidden) mask |= BakedDriverMask;
        return mask;
    }

    /// <summary>
    /// Hide the neon cabriolet's baked seated driver while the shared DriverRig
    /// presents that same character in Gun-Out, Street Stance, return or knockdown.
    /// Other coach meshes have no group-25 vertices, so the flag is inert there.
    /// </summary>
    internal void SetBakedDriverHidden(bool hidden)
    {
        if (_bakedDriverHidden == hidden) return;
        _bakedDriverHidden = hidden;
        RefreshPanels();
    }

    internal ShaderMaterial PreviewFinish(bool damaged)
    {
        // An inspection is private to the showroom. Do not dent the player or
        // carry damage from the previous run into the next car selection.
        var copy = (ShaderMaterial)_finish.Duplicate();
        var sample = new CabDamage();
        if (damaged)
        {
            sample.Hit(new Vector3(.32f, .22f, 1.34f), 24f);
            sample.Hit(new Vector3(.72f, .26f, 0f), 22f);
        }
        copy.SetShaderParameter("dents", sample.Dents);
        copy.SetShaderParameter("missing", HiddenPanels(sample.Missing, includeBakedDriver: false));
        copy.SetShaderParameter(DriveParam, Vector4.Zero);
        return copy;
    }

    private void RefreshPanels()
    {
        if (_finish == null) return;
        int missing = _panels.Missing;
        _finish.SetShaderParameter("missing", HiddenPanels(missing));
        _finish.SetShaderParameter("dents", _panels.Dents);
        if (_roof != null) _roof.Visible = (missing & (1 << 7)) == 0;
    }

    public void ApplyCabImpact(Vector3 worldPoint, float impactSpeed)
    {
        if (_finish == null || !(impactSpeed >= 2.5f) || !float.IsFinite(impactSpeed) ||
            !worldPoint.IsFinite() || (!IsOffline() && !Multiplayer.IsServer())) return;
        Vector3 contact = ToLocal(worldPoint);
        int lost = _panels.Hit(contact, impactSpeed * DamageScale, ShowTaxiSign || _roof != null);
        RefreshPanels();
        ThrowPanels(lost, contact, impactSpeed);
        if (!IsOffline())
            GameManager.Instance?.SendToDrivers(this, nameof(SyncCabDamageRpc), _panels.Missing, _panels.Dents, contact, impactSpeed);
    }

    private void ThrowPanels(int lost, Vector3 contact, float speed)
    {
        if (lost == 0 || _debris == null) return;
        if (!ShowTaxiSign && (lost & (1 << 7)) != 0)
        {
            lost &= ~(1 << 7);
            if (_roof != null)
                _debris.Throw(_roof.Mesh, _roof.MaterialOverride, _roof.GlobalTransform, LinearVelocity,
                    _roof.GlobalBasis.Y, speed * .6f, false);
            if (lost == 0) return;
        }
        // A detached panel is an already-baked subset of the same body. No CPU
        // readback, mesh rebuild, physics body or new material per fragment.
        if (_looseFinish == null)
        {
            _looseFinish = (ShaderMaterial)_finish.Duplicate();
            _looseFinish.SetShaderParameter("dents", Vector4.Zero);
            _looseFinish.SetShaderParameter("missing", 0);
        }
        var mesh = _bodywork.Mesh;
        Transform3D body = _bodywork.GlobalTransform;
        for (int part = 1; part <= 11; part++)
        {
            if ((lost & (1 << part)) == 0) continue;
            Mesh fragment = mesh.GetMeta($"part_{part}").As<Mesh>();
            Vector3 pivot = mesh.GetMeta($"pivot_{part}").AsVector3();
            Vector3 direction = body.Basis * (pivot + contact * .3f);
            var source = new Transform3D(body.Basis, body * pivot);
            _debris.Throw(fragment, _looseFinish, source, LinearVelocity, direction, speed, part >= 8);
        }
    }

    public void RestoreCab()
    {
        if (_finish == null) return;
        _panels.Reset();
        _debris.Clear();
        RefreshPanels();
        if (!IsOffline() && Multiplayer.IsServer())
            GameManager.Instance?.SendToDrivers(this, nameof(SyncCabDamageRpc), 0, Vector4.Zero, Vector3.Zero, 0f);
    }

    internal void RestoreBodyState(int missing, Vector4 dents)
    {
        _panels.Restore(missing, dents);
        RefreshPanels();
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void SyncCabDamageRpc(int missing, Vector4 dents, Vector3 contact, float speed)
    {
        int lost = missing & ~_panels.Missing;
        RestoreBodyState(missing, dents);
        if (speed > 0) ThrowPanels(lost, contact, speed);
        else _debris?.Clear();
    }
}
