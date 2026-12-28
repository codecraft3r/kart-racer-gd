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
        SurfaceDetail.Clearcoat.Bind(_finish);
        _bodywork.MaterialOverride = _finish;
        _looseFinish = null;
        _axles = mesh.GetMeta("axles").AsVector4();
        _finish.SetShaderParameter("axles", _axles);
        ConfigureDoorMount(mesh);
        FitPass();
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

    internal void ApplyLocalStyle(RunRecordManager.RunRecordData data, bool stock = false)
    {
        if (IsAI || _bodywork == null) return;
        string paint = CabLoadout.Selected(data, VehicleOption, Slot.Paint);
        string roof = CabLoadout.Selected(data, VehicleOption, Slot.Topper);
        string glow = CabLoadout.Selected(data, VehicleOption, Slot.Underglow);
        string trail = CabLoadout.Selected(data, VehicleOption, Slot.DriftTrail);
        // Network races use stock handling; a local save cannot grant an advantage.
        bool solo = IsOffline() && !stock;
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

    // A single double-sided ticket clipped to the cab, kept between shifts in this run.
    private MeshInstance3D _arenaPass;
    private void ShowArenaPass(bool earned)
    {
        if (!earned && _arenaPass == null) return;
        if (_arenaPass == null)
        {
            var card = new ImmediateMesh();
            var ink = new StandardMaterial3D { VertexColorUseAsAlbedo = true,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
            card.SurfaceBegin(Mesh.PrimitiveType.Triangles, ink);
            void Point(float x, float y, float z = 0) => card.SurfaceAddVertex(new Vector3(x, y, z));
            void Band(float w, float top, float bottom, string color)
            {
                card.SurfaceSetColor(new Color(color));
                Point(-w,top); Point(w,top); Point(w,bottom);
                Point(-w,top); Point(w,bottom); Point(-w,bottom);
            }
            Band(.012f, .02f, -.04f, "102443");
            Band(.064f, -.04f, -.073f, "ff397c");
            Band(.064f, -.073f, -.196f, "ffcf4a");
            Band(.064f, -.196f, -.218f, "11edf2");
            card.SurfaceSetColor(new Color("14203e"));
            for (int i = 0; i < 10; i++)
            {
                Point(0, -.134f, -.002f);
                for (int k = i; k <= i + 1; k++)
                {
                    float radius = k % 2 == 0 ? .054f : .024f;
                    Point(Mathf.Sin(k * Mathf.Pi / 5) * radius, -.134f + Mathf.Cos(k * Mathf.Pi / 5) * radius, -.002f);
                }
            }
            card.SurfaceEnd();
            _arenaPass = new MeshInstance3D { Name = "MinaBackstagePass", Mesh = card,
                Rotation = new Vector3(0, 0, -.12f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            _visualContainer.AddChild(_arenaPass);
            FitPass();
        }
        if (_arenaPass.Visible != earned) _arenaPass.Visible = earned;
    }

    private void FitPass()
    {
        if (_arenaPass == null || _bodywork?.Mesh == null) return;
        var mount = _bodywork.Mesh.GetMeta("mount").AsVector3();
        _arenaPass.Position = mount + new Vector3(-.1f, -.015f, -.08f);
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

    public int GetLooseDoors() => _panels.LooseDoors;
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
        copy.SetShaderParameter(DoorSwingParam, Vector2.Zero);
        copy.SetShaderParameter(DriveParam, Vector4.Zero);
        return copy;
    }

    private void RefreshPanels()
    {
        if (_finish == null) return;
        SyncDoorHinges();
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
        // Use actual panel strikes, never velocity spikes from a boost or teleport.
        _visualImpactJolt = Mathf.Max(_visualImpactJolt, Mathf.Clamp((impactSpeed - 4f) * .05f, 0f, 1f));
        int lost = _panels.Hit(contact, impactSpeed * DamageScale, ShowTaxiSign || _roof != null);
        // Release from the last visible hinge pose before clearing that pose.
        ThrowPanels(lost, contact, impactSpeed);
        RefreshPanels();
        if (!IsOffline())
            GameManager.Instance?.SendToDrivers(this, nameof(SyncCabDamageRpc), _panels.Missing, _panels.Dents, _panels.LooseDoors, contact, impactSpeed);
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
            _looseFinish.SetShaderParameter(DoorSwingParam, Vector2.Zero);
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
            Vector3 velocity = LinearVelocity;
            Vector3 spin = Vector3.Zero;
            if (part is 5 or 6)
                ReleaseDoor(part, body, pivot, ref source, ref velocity, out spin);
            _debris.Throw(fragment, _looseFinish, source, velocity, direction, speed, part >= 8, spin);
        }
    }

    public void RestoreCab()
    {
        _visualImpactJolt = 0;
        if (_finish == null) return;
        _panels.Reset();
        _debris.Clear();
        RefreshPanels();
        if (!IsOffline() && Multiplayer.IsServer())
            GameManager.Instance?.SendToDrivers(this, nameof(SyncCabDamageRpc), 0, Vector4.Zero, 0, Vector3.Zero, 0f);
    }

    internal void RestoreBodyState(int missing, Vector4 dents, int looseDoors)
    {
        _panels.Restore(missing, dents, looseDoors);
        RefreshPanels();
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void SyncCabDamageRpc(int missing, Vector4 dents, int looseDoors, Vector3 contact, float speed)
    {
        int lost = missing & ~_panels.Missing;
        if (speed > 0) ThrowPanels(lost, contact, speed);
        else _debris?.Clear();
        RestoreBodyState(missing, dents, looseDoors);
    }
}
