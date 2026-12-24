using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Cached, low-poly driver presentation used by Gun-Out and Street Stance.
///
/// The rig is deliberately data-light: every body part reuses one unit box, one unit
/// cylinder and one unit sphere mesh with shared materials, and each supported weapon is
/// built once at ready time and toggled by visibility. Aiming only rotates three pivots
/// (<see cref="Torso"/>, <see cref="AimPivot"/> and <see cref="WeaponSocket"/>), so no frame
/// allocates and no mesh is rebuilt during play.
///
/// The project's forward axis is +Z (Godot's <c>Vector3.Back</c>). All weapon models and the
/// muzzle anchor point down local +Z.
/// </summary>
public partial class DriverRig : Node3D
{
    /// <summary>Hand/arm pose families from the weapon design: long gun, launcher, utility.</summary>
    public enum WeaponPose
    {
        TwoHanded,
        Launcher,
        OneHanded
    }

    private const string RattleMg = "rattle_mg";
    private const string ProblemRpg = "problem_rpg";
    private const string SideFlak = "side_flak";
    private const string PinballGl = "pinball_gl";
    private const string MagnetHarpoon = "magnet_harpoon";
    private const string GenericWeapon = "generic";

    private static readonly float SeatedYawLimit = Mathf.DegToRad(60.0f);
    private static readonly float StandingYawLimit = Mathf.DegToRad(140.0f);
    private static readonly float SeatedPitchMin = Mathf.DegToRad(-25.0f);
    private static readonly float SeatedPitchMax = Mathf.DegToRad(35.0f);
    private static readonly float StandingPitchMin = Mathf.DegToRad(-50.0f);
    private static readonly float StandingPitchMax = Mathf.DegToRad(60.0f);
    private static readonly Vector3 ProjectForward = new(0.0f, 0.0f, 1.0f);

    private sealed class WeaponModel
    {
        public Node3D Root;
        public Vector3 Muzzle;
        public WeaponPose Pose;
    }

    // Shared primitive meshes and materials. Every DriverRig draws from these caches.
    private static BoxMesh _unitBox;
    private static StandardMaterial3D _skin;
    private static StandardMaterial3D _jacket;
    private static StandardMaterial3D _shirt;
    private static StandardMaterial3D _trousers;
    private static StandardMaterial3D _shoe;
    private static StandardMaterial3D _hat;
    private static StandardMaterial3D _dark;
    private static StandardMaterial3D _gunmetal;
    private static StandardMaterial3D _wood;
    private static StandardMaterial3D _olive;
    private static StandardMaterial3D _accent;
    private static StandardMaterial3D _flash;
    private static StandardMaterial3D _cream;
    private static StandardMaterial3D _weaponAccent;
    private static ShaderMaterial _inkOutline;
    private static ShaderMaterial _outlineMat;

    private readonly Dictionary<string, WeaponModel> _weapons = new();

    private Node3D _torso;
    private Node3D _aimPivot;
    private Node3D _weaponSocket;
    private Node3D _muzzleAnchor;
    private MeshInstance3D _muzzleFlash;
    private Node3D _legs;
    private Node3D _leftArm;
    private Node3D _rightArm;
    private WeaponModel _activeWeapon;

    private CombatStance _stance = CombatStance.Driving;
    private string _weaponId = string.Empty;
    private bool _seated = true;
    private bool _built;
    private float _restYaw;
    private float _torsoYaw;
    private float _aimPitch;
    private float _lean;
    private float _flashTimer;

    /// <summary>Current stance driving the seated/standing silhouette and weapon visibility.</summary>
    public CombatStance Stance => _stance;

    /// <summary>Equipped weapon id; empty means the rig shows an unarmed hand pose.</summary>
    public string WeaponId => _weaponId;

    /// <summary>True when the torso is presented in the seated (window) pose.</summary>
    public bool IsSeated => _seated;

    /// <summary>World-space muzzle point of the current weapon, for shot solving and tracers.</summary>
    public Vector3 MuzzleWorldPosition => _muzzleAnchor != null ? _muzzleAnchor.GlobalPosition : GlobalPosition;

    /// <summary>World direction the weapon currently points (project forward +Z).</summary>
    public Vector3 AimDirectionWorld => _aimPivot != null ? _aimPivot.GlobalTransform.Basis.Z.Normalized() : ProjectForward;

    /// <summary>Pivot carrying torso yaw and lean. Useful for HUD or hit-part binding.</summary>
    public Node3D Torso => _torso;

    /// <summary>Pivot carrying weapon pitch.</summary>
    public Node3D AimPivot => _aimPivot;

    /// <summary>Socket the cached weapon models hang from.</summary>
    public Node3D WeaponSocket => _weaponSocket;

    /// <summary>Anchor for muzzle flash, tracer origin, and hit solving.</summary>
    public Node3D MuzzleAnchor => _muzzleAnchor;

    /// <summary>Height of the aim pivot above the rig origin in the current pose.</summary>
    public float AimPivotLocalHeight => _torso != null && _aimPivot != null
        ? _torso.Position.Y + _aimPivot.Position.Y
        : 0.86f;

    public override void _Ready()
    {
        // Build lazily on the first non-driving stance. A hidden rig must not add
        // ~80 primitive nodes to ordinary driving or the city performance scenario.
        SetProcess(false);
    }

    public override void _Process(double delta)
    {
        if (_flashTimer <= 0.0f)
        {
            SetProcess(false);
            return;
        }

        _flashTimer -= (float)delta;
        if (_flashTimer <= 0.0f && _muzzleFlash != null)
        {
            _muzzleFlash.Visible = false;
            SetProcess(false);
        }
    }

    public override void _ExitTree()
    {
        SetProcess(false);
        _flashTimer = 0.0f;
        if (_muzzleFlash != null)
            _muzzleFlash.Visible = false;
    }

    /// <summary>Chooses the presentation for the current combat stance.</summary>
    public void SetStance(CombatStance stance)
    {
        if (stance == CombatStance.Driving && !_built)
        {
            _stance = stance;
            Visible = false;
            return;
        }
        EnsureBuilt();
        _stance = stance;
        ApplyWeaponModel();
        ApplyStance();
    }

    /// <summary>Shows a cached weapon model. Unknown non-empty ids fall back to a generic weapon; empty id is unarmed.</summary>
    public void SetWeapon(string weaponId)
    {
        _weaponId = weaponId ?? string.Empty;
        if (!_built && _stance == CombatStance.Driving)
            return;
        EnsureBuilt();
        ApplyWeaponModel();
    }

    private void ApplyWeaponModel()
    {
        if (!_built || _muzzleAnchor == null)
            return;

        if (_activeWeapon != null)
            _activeWeapon.Root.Visible = false;
        _activeWeapon = null;

        WeaponModel model = null;
        if (_weaponId.Length > 0)
            _weapons.TryGetValue(_weaponId, out model);
        if (model == null && _weaponId.Length > 0)
            _weapons.TryGetValue(GenericWeapon, out model);

        if (model != null)
        {
            _activeWeapon = model;
            model.Root.Visible = true;
            _muzzleAnchor.Position = model.Muzzle;
        }
        else
        {
            _muzzleAnchor.Position = new Vector3(0.0f, 0.02f, 0.30f);
        }

        ApplyArmPose();
    }

    /// <summary>True when the given weapon id has a cached model on this rig.</summary>
    public bool HasWeaponModel(string weaponId)
    {
        EnsureBuilt();
        return weaponId != null && _weapons.ContainsKey(weaponId);
    }

    /// <summary>
    /// Aims the torso and weapon at a world direction. The torso yaw is clamped to the
    /// stance arc and the weapon pitch to the stance pitch range.
    /// </summary>
    public void SetAim(Vector3 worldDirection)
    {
        if (!_built)
            return;
        if (!worldDirection.IsFinite() || worldDirection.LengthSquared() < 1e-6f)
            return;

        Basis basis = GlobalTransform.Basis.Orthonormalized();
        Vector3 local = basis.Inverse() * worldDirection.Normalized();
        float yaw = Mathf.Atan2(local.X, local.Z);
        float horizontal = Mathf.Sqrt(local.X * local.X + local.Z * local.Z);
        float pitch = Mathf.Atan2(-local.Y, horizontal);
        SetAimLocal(yaw, pitch);
    }

    /// <summary>Aims in rig-local space. Yaw is around +Y, pitch is positive downward.</summary>
    public void SetAimLocal(float yawRadians, float pitchRadians)
    {
        if (!_built)
            return;
        float yawLimit = _seated ? SeatedYawLimit : StandingYawLimit;
        float relative = Mathf.Wrap(yawRadians - _restYaw, -Mathf.Pi, Mathf.Pi);
        _torsoYaw = _restYaw + Mathf.Clamp(relative, -yawLimit, yawLimit);
        _aimPitch = Mathf.Clamp(
            pitchRadians,
            _seated ? SeatedPitchMin : StandingPitchMin,
            _seated ? SeatedPitchMax : StandingPitchMax);
        ApplyAim();
    }

    /// <summary>
    /// Offsets the neutral torso direction. A window-mounted rig can rest facing the
    /// driver's side (about 90 degrees) while keeping the same +/-60 degree seated arc.
    /// </summary>
    public void SetRestYawDegrees(float degrees)
    {
        _restYaw = Mathf.DegToRad(degrees);
        if (!_built)
            return;
        SetAimLocal(_torsoYaw, _aimPitch);
    }

    /// <summary>Torso roll used for cornering or being shoved. Clamped to a readable range.</summary>
    public void SetTorsoLean(float radians)
    {
        _lean = Mathf.Clamp(radians, -0.55f, 0.55f);
        if (!_built)
            return;
        ApplyAim();
    }

    /// <summary>Flashes a short muzzle billboard. No shake, so reduced motion needs no change.</summary>
    public void ShowMuzzleFlash(float seconds = 0.055f)
    {
        EnsureBuilt();
        _flashTimer = Mathf.Max(_flashTimer, seconds);
        if (_muzzleFlash != null)
            _muzzleFlash.Visible = true;
        SetProcess(true);
    }

    // --- construction ---

    private void EnsureBuilt()
    {
        if (_built)
            return;
        _built = true;
        BuildBody();
        BuildWeapons();
        ApplyStance();
    }

    private void BuildBody()
    {
        _legs = new Node3D { Name = "Legs" };
        AddChild(_legs);
        BuildLeg(_legs, -0.10f);
        BuildLeg(_legs, 0.10f);

        _torso = new Node3D { Name = "Torso" };
        AddChild(_torso);

        // Broad-shouldered, tapered workwear silhouette: reads as a driver at chase distance.
        AddBox(_torso, new Vector3(0, -0.03f, 0), new Vector3(0.26f, 0.15f, 0.20f), Trousers); // hips (tapered)
        AddBox(_torso, new Vector3(0, 0.22f, 0), new Vector3(0.44f, 0.40f, 0.28f), Jacket);      // chest (broad)
        AddBox(_torso, new Vector3(0, 0.07f, 0.01f), new Vector3(0.32f, 0.10f, 0.23f), Jacket);   // waist taper
        AddBox(_torso, new Vector3(0, 0.01f, 0.0f), new Vector3(0.38f, 0.04f, 0.24f), Dark);      // belt / hem break
        AddBox(_torso, new Vector3(0, 0.25f, 0.145f), new Vector3(0.18f, 0.28f, 0.02f), Shirt);  // cream chest panel
        AddBox(_torso, new Vector3(0, 0.43f, 0.11f), new Vector3(0.16f, 0.05f, 0.07f), Shirt);   // collar inner
        AddBox(_torso, new Vector3(-0.08f, 0.42f, 0.12f), new Vector3(0.08f, 0.06f, 0.05f), Dark); // dark collar
        AddBox(_torso, new Vector3(0.08f, 0.42f, 0.12f), new Vector3(0.08f, 0.06f, 0.05f), Dark);
        AddBox(_torso, new Vector3(-0.26f, 0.36f, 0.0f), new Vector3(0.16f, 0.14f, 0.20f), Jacket); // broad shoulders
        AddBox(_torso, new Vector3(0.26f, 0.36f, 0.0f), new Vector3(0.16f, 0.14f, 0.20f), Jacket);
        AddBox(_torso, new Vector3(-0.12f, 0.30f, 0.15f), new Vector3(0.07f, 0.04f, 0.02f), Cream); // badge
        AddBox(_torso, new Vector3(0, 0.16f, 0.15f), new Vector3(0.08f, 0.22f, 0.015f), Cream);   // placket stripe

        AddBox(_torso, new Vector3(0, 0.49f, 0.02f), new Vector3(0.13f, 0.10f, 0.13f), Skin);     // neck
        AddBox(_torso, new Vector3(0, 0.62f, 0.03f), new Vector3(0.27f, 0.26f, 0.25f), Skin);     // head
        AddBox(_torso, new Vector3(0, 0.76f, 0.0f), new Vector3(0.31f, 0.10f, 0.30f), Hat);       // cap crown
        AddBox(_torso, new Vector3(0, 0.71f, 0.16f), new Vector3(0.34f, 0.035f, 0.16f), Hat);    // brim
        AddBox(_torso, new Vector3(0, 0.68f, -0.01f), new Vector3(0.30f, 0.05f, 0.28f), Dark);   // cap band
        AddBox(_torso, new Vector3(-0.06f, 0.63f, 0.16f), new Vector3(0.05f, 0.04f, 0.012f), Dark); // eyes
        AddBox(_torso, new Vector3(0.06f, 0.63f, 0.16f), new Vector3(0.05f, 0.04f, 0.012f), Dark);
        AddBox(_torso, new Vector3(0, 0.595f, 0.16f), new Vector3(0.05f, 0.04f, 0.035f), Skin);  // nose
        AddBox(_torso, new Vector3(0, 0.55f, 0.145f), new Vector3(0.08f, 0.02f, 0.02f), Dark);   // mouth

        // Aim pivot stays at the shoulder line; the socket is pushed forward so
        // muzzles clear the cab door in Gun-Out and read clearly in Street Stance.
        _aimPivot = AddPivot(_torso, new Vector3(0, 0.42f, 0.06f));

        // Arms hang from the aim pivot so they pitch with the weapon and keep hands
        // visually connected to the gun in both Gun-Out and Street Stance.
        _rightArm = AddPivot(_aimPivot, new Vector3(0.28f, -0.06f, -0.04f));
        AddBox(_rightArm, new Vector3(0, -0.14f, 0.04f), new Vector3(0.12f, 0.30f, 0.13f), Jacket); // upper arm
        AddBox(_rightArm, new Vector3(0, -0.32f, 0.11f), new Vector3(0.105f, 0.16f, 0.12f), Shirt);  // sleeve/forearm
        AddBox(_rightArm, new Vector3(0, -0.42f, 0.16f), new Vector3(0.10f, 0.09f, 0.12f), Skin);    // grip hand

        _leftArm = AddPivot(_aimPivot, new Vector3(-0.28f, -0.06f, -0.04f));
        AddBox(_leftArm, new Vector3(0, -0.14f, 0.04f), new Vector3(0.12f, 0.30f, 0.13f), Jacket);
        AddBox(_leftArm, new Vector3(0, -0.32f, 0.11f), new Vector3(0.105f, 0.16f, 0.12f), Shirt);
        AddBox(_leftArm, new Vector3(0, -0.42f, 0.16f), new Vector3(0.10f, 0.09f, 0.12f), Skin);

        // Sit the weapon outside the +X shoulder/arm silhouette. In the over-shoulder
        // camera this keeps the long barrel readable against the road instead of
        // being hidden behind the torso while still staying inside the window arc.
        _weaponSocket = AddPivot(_aimPivot, new Vector3(0.30f, -0.10f, 0.42f));

        _muzzleAnchor = new Node3D { Name = "MuzzleAnchor", Position = new Vector3(0, 0.02f, 0.30f) };
        _weaponSocket.AddChild(_muzzleAnchor);

        _muzzleFlash = new MeshInstance3D
        {
            Name = "MuzzleFlash",
            Mesh = UnitBox,
            MaterialOverride = Flash,
            Scale = new Vector3(0.07f, 0.07f, 0.24f),
            Position = new Vector3(0, 0, 0.10f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        _muzzleAnchor.AddChild(_muzzleFlash);
    }

    private static void BuildLeg(Node3D parent, float x)
    {
        Node3D pivot = AddPivot(parent, new Vector3(x, 0.84f, 0));
        AddBox(pivot, new Vector3(0, -0.37f, 0), new Vector3(0.11f, 0.70f, 0.13f), Trousers);
        AddBox(pivot, new Vector3(0, -0.735f, 0.035f), new Vector3(0.13f, 0.07f, 0.22f), Shoe);
    }

    private void BuildWeapons()
    {
        // Rattle MG: 3-mass read = rotary barrel cluster, boxy receiver/canister, stock.
        // ~28% larger silhouette; muzzle anchor preserved.
        AddMergedWeapon(RattleMg, WeaponPose.TwoHanded, new Vector3(0.0f, 0.02f, 0.85f), parts =>
        {
            AddBoxPart(parts, new Vector3(0, 0.01f, 0.14f), new Vector3(0.24f, 0.22f, 0.48f), WpnGunmetal); // receiver mass
            AddBoxPart(parts, new Vector3(0, 0.10f, 0.14f), new Vector3(0.18f, 0.04f, 0.34f), Cream);        // top rail highlight
            AddCylinderPart(parts, new Vector3(-0.06f, -0.01f, 0.58f), 0.050f, 0.62f, WpnDark);              // rotary barrels
            AddCylinderPart(parts, new Vector3(0.06f, -0.01f, 0.58f), 0.050f, 0.62f, WpnDark);
            AddCylinderPart(parts, new Vector3(0.0f, 0.075f, 0.58f), 0.050f, 0.62f, WpnDark);
            AddBoxPart(parts, new Vector3(0, 0.02f, 0.74f), new Vector3(0.24f, 0.22f, 0.06f), WpnGunmetal);  // muzzle brace
            AddBoxPart(parts, new Vector3(-0.18f, -0.03f, 0.10f), new Vector3(0.14f, 0.24f, 0.24f), Cream);   // ammo canister mass
            AddBoxPart(parts, new Vector3(0, -0.16f, 0.10f), new Vector3(0.10f, 0.18f, 0.14f), WpnDark);      // grip
            AddBoxPart(parts, new Vector3(0, -0.02f, -0.20f), new Vector3(0.16f, 0.20f, 0.28f), WpnGunmetal);// stock mass
            AddBoxPart(parts, new Vector3(0, 0.13f, 0.06f), new Vector3(0.03f, 0.03f, 0.18f), WeaponAccent);  // emissive sight accent
        });

        // Problem RPG: 3-mass read = fat tube, front flare/bell, rear grip/exhaust.
        AddMergedWeapon(ProblemRpg, WeaponPose.Launcher, new Vector3(0.0f, 0.03f, 0.84f), parts =>
        {
            AddCylinderPart(parts, new Vector3(0, 0.0f, 0.18f), 0.155f, 1.00f, WpnGunmetal); // fat tube
            AddCylinderPart(parts, new Vector3(0, 0.0f, 0.74f), 0.235f, 0.24f, WpnDark);     // front bell
            AddCylinderPart(parts, new Vector3(0, 0.0f, -0.34f), 0.190f, 0.20f, WpnDark);    // rear exhaust
            AddBoxPart(parts, new Vector3(0, 0.0f, 0.36f), new Vector3(0.32f, 0.32f, 0.07f), WeaponAccent); // emissive band
            AddBoxPart(parts, new Vector3(0, -0.18f, 0.04f), new Vector3(0.10f, 0.20f, 0.18f), Cream);      // grip
            AddBoxPart(parts, new Vector3(0, -0.12f, 0.36f), new Vector3(0.10f, 0.14f, 0.24f), WpnDark);    // foregrip
        });

        // Curbside Special: 3-mass read = twin barrels, receiver body, stock.
        AddMergedWeapon(SideFlak, WeaponPose.TwoHanded, new Vector3(0.0f, 0.015f, 0.71f), parts =>
        {
            AddBoxPart(parts, new Vector3(0, 0.0f, 0.14f), new Vector3(0.24f, 0.18f, 0.44f), WpnGunmetal);  // receiver mass
            AddCylinderPart(parts, new Vector3(-0.075f, 0.02f, 0.50f), 0.070f, 0.54f, WpnDark);             // twin barrels
            AddCylinderPart(parts, new Vector3(0.075f, 0.02f, 0.50f), 0.070f, 0.54f, WpnDark);
            AddBoxPart(parts, new Vector3(0, 0.02f, 0.72f), new Vector3(0.28f, 0.14f, 0.05f), Cream);        // muzzle tie
            AddBoxPart(parts, new Vector3(0, -0.06f, 0.34f), new Vector3(0.20f, 0.14f, 0.24f), Cream);       // pump mass
            AddBoxPart(parts, new Vector3(0, -0.02f, -0.20f), new Vector3(0.16f, 0.22f, 0.32f), WpnGunmetal);// stock mass
            AddBoxPart(parts, new Vector3(0, 0.12f, 0.10f), new Vector3(0.03f, 0.03f, 0.16f), WeaponAccent); // emissive bead
        });

        // Pinball GL: 3-mass read = barrel, big drum, stock.
        AddMergedWeapon(PinballGl, WeaponPose.TwoHanded, new Vector3(0.0f, 0.03f, 0.69f), parts =>
        {
            AddBoxPart(parts, new Vector3(0, 0.02f, 0.10f), new Vector3(0.20f, 0.18f, 0.40f), WpnGunmetal); // receiver
            AddCylinderPart(parts, new Vector3(0, 0.06f, 0.48f), 0.120f, 0.44f, WpnDark);                   // barrel mass
            AddCylinderPart(parts, new Vector3(0, 0.06f, 0.69f), 0.145f, 0.08f, Cream);                      // muzzle ring
            AddCylinderPart(parts, new Vector3(0, -0.14f, 0.10f), 0.215f, 0.24f, WpnDark);                   // big drum mass
            AddBoxPart(parts, new Vector3(0, -0.04f, 0.10f), new Vector3(0.30f, 0.10f, 0.20f), Cream);       // drum frame highlight
            AddBoxPart(parts, new Vector3(0, 0.0f, -0.18f), new Vector3(0.14f, 0.18f, 0.28f), WpnGunmetal); // stock mass
            AddBoxPart(parts, new Vector3(0, 0.17f, 0.08f), new Vector3(0.04f, 0.06f, 0.20f), WeaponAccent); // emissive sight
        });

        // Bounty Hook: 3-mass read = launcher body, forked prongs, coil/rear stock.
        AddMergedWeapon(MagnetHarpoon, WeaponPose.OneHanded, new Vector3(0.0f, 0.03f, 0.84f), parts =>
        {
            AddBoxPart(parts, new Vector3(0, 0.0f, 0.14f), new Vector3(0.18f, 0.20f, 0.50f), WpnGunmetal);   // body mass
            AddBoxPart(parts, new Vector3(0, 0.04f, 0.66f), new Vector3(0.30f, 0.06f, 0.10f), Cream);        // crossbar
            AddBoxPart(parts, new Vector3(-0.14f, 0.04f, 0.80f), new Vector3(0.06f, 0.06f, 0.32f), WpnDark); // forked prongs
            AddBoxPart(parts, new Vector3(0.14f, 0.04f, 0.80f), new Vector3(0.06f, 0.06f, 0.32f), WpnDark);
            AddBoxPart(parts, new Vector3(-0.14f, 0.04f, 0.94f), new Vector3(0.07f, 0.07f, 0.05f), WeaponAccent); // hook tips
            AddBoxPart(parts, new Vector3(0.14f, 0.04f, 0.94f), new Vector3(0.07f, 0.07f, 0.05f), WeaponAccent);
            AddCylinderPart(parts, new Vector3(0, 0.14f, 0.02f), 0.12f, 0.14f, Cream);                       // coil mass
            AddBoxPart(parts, new Vector3(0, -0.14f, 0.02f), new Vector3(0.10f, 0.18f, 0.16f), WpnDark);    // grip
            AddBoxPart(parts, new Vector3(0, -0.02f, -0.16f), new Vector3(0.14f, 0.16f, 0.22f), WpnGunmetal);// rear mass
        });

        // Generic fallback: compact heavy pistol so unknown handheld ids still read as armed.
        AddMergedWeapon(GenericWeapon, WeaponPose.OneHanded, new Vector3(0.0f, 0.02f, 0.58f), parts =>
        {
            AddBoxPart(parts, new Vector3(0, 0.0f, 0.16f), new Vector3(0.15f, 0.16f, 0.44f), WpnGunmetal);
            AddCylinderPart(parts, new Vector3(0, 0.02f, 0.48f), 0.055f, 0.38f, WpnDark);
            AddBoxPart(parts, new Vector3(0, -0.14f, 0.04f), new Vector3(0.09f, 0.18f, 0.14f), WpnDark);
            AddBoxPart(parts, new Vector3(0, 0.0f, -0.12f), new Vector3(0.11f, 0.12f, 0.16f), Cream);
            AddBoxPart(parts, new Vector3(0, 0.10f, 0.12f), new Vector3(0.03f, 0.03f, 0.16f), WeaponAccent);
        });
    }

    /// <summary>
    /// Builds a weapon as a single merged MeshInstance3D (one node) so extra silhouette
    /// detail does not grow the rig's node count. Parts are batched by material into
    /// ArrayMesh surfaces; meshes/materials remain the shared cached resources.
    /// </summary>
    private void AddMergedWeapon(string id, WeaponPose pose, Vector3 muzzle, Action<List<PartSpec>> build)
    {
        var root = new Node3D { Name = $"Weapon_{id}", Visible = false };
        _weaponSocket.AddChild(root);
        var parts = new List<PartSpec>(16);
        build(parts);
        var mesh = BuildMergedMesh(parts);
        var mi = new MeshInstance3D
        {
            Name = "Mesh",
            Mesh = mesh,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        // Assign per-surface materials in the same order surfaces were added.
        var materials = CollectSurfaceMaterials(parts);
        for (int i = 0; i < materials.Count; i++)
            mi.SetSurfaceOverrideMaterial(i, materials[i]);
        // Final surface is the expanded inverted-hull ink outline.
        mi.SetSurfaceOverrideMaterial(materials.Count, OutlineMat);
        root.AddChild(mi);
        _weapons[id] = new WeaponModel { Root = root, Muzzle = muzzle, Pose = pose };
    }

    private readonly struct PartSpec
    {
        public readonly bool IsBox;
        public readonly Vector3 Center;
        public readonly Vector3 Size;
        public readonly Vector3 Rotation;
        public readonly StandardMaterial3D Material;
        public PartSpec(bool isBox, Vector3 center, Vector3 size, Vector3 rotation, StandardMaterial3D material)
        {
            IsBox = isBox;
            Center = center;
            Size = size;
            Rotation = rotation;
            Material = material;
        }
    }

    private static void AddBoxPart(List<PartSpec> parts, Vector3 center, Vector3 size, StandardMaterial3D material)
        => parts.Add(new PartSpec(true, center, size, Vector3.Zero, material));

    private static void AddCylinderPart(List<PartSpec> parts, Vector3 center, float radius, float length, StandardMaterial3D material)
        => parts.Add(new PartSpec(false, center, new Vector3(radius * 2.0f, length, radius * 2.0f), new Vector3(Mathf.Pi * 0.5f, 0, 0), material));

    private static List<StandardMaterial3D> CollectSurfaceMaterials(List<PartSpec> parts)
    {
        var list = new List<StandardMaterial3D>(4);
        for (int i = 0; i < parts.Count; i++)
        {
            var m = parts[i].Material;
            bool found = false;
            for (int j = 0; j < list.Count; j++)
            {
                if (ReferenceEquals(list[j], m)) { found = true; break; }
            }
            if (!found) list.Add(m);
        }
        return list;
    }

    private static ArrayMesh BuildMergedMesh(List<PartSpec> parts)
    {
        var materials = CollectSurfaceMaterials(parts);
        var st = new SurfaceTool();
        var mesh = new ArrayMesh();
        // Normal shaded surfaces.
        for (int mi = 0; mi < materials.Count; mi++)
        {
            var mat = materials[mi];
            st.Begin(Mesh.PrimitiveType.Triangles);
            for (int p = 0; p < parts.Count; p++)
            {
                if (!ReferenceEquals(parts[p].Material, mat))
                    continue;
                AppendPrimitive(st, parts[p], 0.0f);
            }
            st.Commit(mesh);
        }
        // Inverted-hull outline surface (expanded geometry, culled front in material).
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int p = 0; p < parts.Count; p++)
            AppendPrimitive(st, parts[p], 0.032f);
        st.Commit(mesh);
        return mesh;
    }

    private static void AppendPrimitive(SurfaceTool st, PartSpec spec, float expand)
    {
        Basis basis = Basis.FromEuler(spec.Rotation);
        if (spec.IsBox)
        {
            AppendBox(st, basis, spec.Center, spec.Size + Vector3.One * (expand * 2.0f));
            return;
        }

        Vector3 size = spec.Size;
        size.X += expand * 2.0f;
        size.Y += expand * 2.0f;
        size.Z += expand * 2.0f;
        AppendCylinder(st, basis, spec.Center, size);
    }

    private static void AppendBox(SurfaceTool st, Basis basis, Vector3 center, Vector3 size)
    {
        // Unit box [-0.5,0.5] scaled by size, then rotated+translated.
        Vector3 h = size * 0.5f;
        // Each face: normal, then 4 corners (quad as 2 tris)
        Vector3[] normals = new Vector3[6]
        {
            new Vector3(0, 0, 1), new Vector3(0, 0, -1),
            new Vector3(0, 1, 0), new Vector3(0, -1, 0),
            new Vector3(1, 0, 0), new Vector3(-1, 0, 0)
        };
        // 4 local corners per face (CCW winding looking at face)
        Vector3[][] faces = new Vector3[][]
        {
            new [] { new Vector3(-h.X,-h.Y,h.Z), new Vector3(h.X,-h.Y,h.Z), new Vector3(h.X,h.Y,h.Z), new Vector3(-h.X,h.Y,h.Z) },
            new [] { new Vector3(h.X,-h.Y,-h.Z), new Vector3(-h.X,-h.Y,-h.Z), new Vector3(-h.X,h.Y,-h.Z), new Vector3(h.X,h.Y,-h.Z) },
            new [] { new Vector3(-h.X,h.Y,h.Z), new Vector3(h.X,h.Y,h.Z), new Vector3(h.X,h.Y,-h.Z), new Vector3(-h.X,h.Y,-h.Z) },
            new [] { new Vector3(-h.X,-h.Y,-h.Z), new Vector3(h.X,-h.Y,-h.Z), new Vector3(h.X,-h.Y,h.Z), new Vector3(-h.X,-h.Y,h.Z) },
            new [] { new Vector3(h.X,-h.Y,h.Z), new Vector3(h.X,-h.Y,-h.Z), new Vector3(h.X,h.Y,-h.Z), new Vector3(h.X,h.Y,h.Z) },
            new [] { new Vector3(-h.X,-h.Y,-h.Z), new Vector3(-h.X,-h.Y,h.Z), new Vector3(-h.X,h.Y,h.Z), new Vector3(-h.X,h.Y,-h.Z) },
        };
        for (int f = 0; f < 6; f++)
        {
            Vector3 n = (basis * normals[f]).Normalized();
            var q = faces[f];
            // Godot front faces are clockwise seen from outside; reverse the
            // quad's 0-1-2 / 0-2-3 listing so box surfaces are not back-face culled.
            EmitVert(st, basis, center, q[0], n);
            EmitVert(st, basis, center, q[2], n);
            EmitVert(st, basis, center, q[1], n);
            EmitVert(st, basis, center, q[0], n);
            EmitVert(st, basis, center, q[3], n);
            EmitVert(st, basis, center, q[2], n);
        }
    }

    private static void AppendCylinder(SurfaceTool st, Basis basis, Vector3 center, Vector3 size)
    {
        // Unit cylinder along Y, radius 0.5, height 1, 8 segments.
        // size encodes (diameterX, lengthY, diameterZ) as before.
        float rx = size.X * 0.5f;
        float ry = size.Y * 0.5f;
        float rz = size.Z * 0.5f;
        const int segs = 8;
        for (int i = 0; i < segs; i++)
        {
            float a0 = (i / (float)segs) * Mathf.Tau;
            float a1 = ((i + 1) / (float)segs) * Mathf.Tau;
            float c0 = Mathf.Cos(a0);
            float s0 = Mathf.Sin(a0);
            float c1 = Mathf.Cos(a1);
            float s1 = Mathf.Sin(a1);
            // Side quad
            Vector3 p00 = new Vector3(c0 * rx, -ry, s0 * rz);
            Vector3 p01 = new Vector3(c1 * rx, -ry, s1 * rz);
            Vector3 p11 = new Vector3(c1 * rx, ry, s1 * rz);
            Vector3 p10 = new Vector3(c0 * rx, ry, s0 * rz);
            Vector3 n0 = (basis * new Vector3(c0, 0, s0)).Normalized();
            Vector3 n1 = (basis * new Vector3(c1, 0, s1)).Normalized();
            // two tris, flat-ish normal per vert good enough
            EmitVert(st, basis, center, p00, n0);
            EmitVert(st, basis, center, p01, n1);
            EmitVert(st, basis, center, p11, n1);
            EmitVert(st, basis, center, p00, n0);
            EmitVert(st, basis, center, p11, n1);
            EmitVert(st, basis, center, p10, n0);
            // Top cap (y = +ry)
            Vector3 topN = (basis * Vector3.Up).Normalized();
            Vector3 topC = new Vector3(0, ry, 0);
            EmitVert(st, basis, center, topC, topN);
            EmitVert(st, basis, center, p10, topN);
            EmitVert(st, basis, center, p11, topN);
            // Bottom cap (y = -ry)
            Vector3 botN = (basis * Vector3.Down).Normalized();
            Vector3 botC = new Vector3(0, -ry, 0);
            EmitVert(st, basis, center, botC, botN);
            EmitVert(st, basis, center, p01, botN);
            EmitVert(st, basis, center, p00, botN);
        }
    }

    private static void EmitVert(SurfaceTool st, Basis basis, Vector3 center, Vector3 local, Vector3 normal)
    {
        st.SetNormal(normal);
        st.AddVertex(basis * local + center);
    }

    // --- pose ---

    private void ApplyStance()
    {
        if (!_built)
            return;

        _seated = _stance is CombatStance.GunOut or CombatStance.BrakingToExit or CombatStance.Driving;
        Visible = _stance != CombatStance.Driving;
        _legs.Visible = !_seated;
        // Street stance: grounded, slightly crouched and forward. Gun-Out: leaned out of the window.
        if (_stance == CombatStance.StreetStance)
            _torso.Position = new Vector3(0.02f, 0.78f, 0.10f);
        else if (_stance == CombatStance.GunOut)
            _torso.Position = new Vector3(0.08f, 0.48f, 0.10f);
        else
            _torso.Position = _seated ? new Vector3(0, 0.46f, 0) : new Vector3(0, 0.86f, 0);

        _weaponSocket.Visible = _stance is CombatStance.GunOut or CombatStance.StreetStance or CombatStance.ReturnDash;
        // Blade the visible gun outward a little while the shot still solves to the
        // reticle. A straight-ahead barrel collapses to a few pixels from the chase
        // camera; this keeps the held weapon readable without changing fire direction.
        float socketYaw = _stance == CombatStance.StreetStance
            ? 24.0f
            : _stance == CombatStance.GunOut ? 12.0f : 0.0f;
        _weaponSocket.Rotation = new Vector3(0.0f, Mathf.DegToRad(socketYaw), 0.0f);
        ApplyArmPose();
        ApplyAim();
    }

    private void ApplyAim()
    {
        if (_torso == null || _aimPivot == null)
            return;

        float lean = _lean;
        float pitch = _aimPitch;
        float torsoPitch = 0.0f;
        if (_stance == CombatStance.BrakingToExit)
        {
            pitch = -0.85f;
            lean = 0.0f;
        }
        else if (_stance == CombatStance.KnockedDown)
        {
            pitch = 0.25f;
            lean = 1.1f;
        }
        else if (_stance == CombatStance.GunOut)
        {
            // Lean forward/outward out the window so the gun reads as active, not parked.
            torsoPitch = -0.14f;
            lean += 0.16f;
        }
        else if (_stance == CombatStance.StreetStance)
        {
            // Grounded combat crouch: planted, slightly forward.
            torsoPitch = -0.10f;
            lean *= 0.55f;
        }

        _torso.Rotation = new Vector3(torsoPitch, _torsoYaw, lean);
        _aimPivot.Rotation = new Vector3(pitch, 0, 0);
    }

    private void ApplyArmPose()
    {
        if (_leftArm == null || _rightArm == null)
            return;

        if (_stance is CombatStance.Driving)
        {
            _rightArm.Rotation = new Vector3(-0.35f, 0.0f, 0.05f);
            _leftArm.Rotation = new Vector3(-0.35f, 0.0f, -0.05f);
            return;
        }

        if (_stance == CombatStance.BrakingToExit)
        {
            // Aim pivot is forced forward in this stance; compensate so arms brace naturally.
            _rightArm.Rotation = new Vector3(0.45f, 0.0f, 0.08f);
            _leftArm.Rotation = new Vector3(0.45f, 0.0f, -0.08f);
            return;
        }

        if (_stance == CombatStance.KnockedDown)
        {
            // Aim pivot gets a small downward pitch; keep arms splayed/readable.
            _rightArm.Rotation = new Vector3(-0.70f, 0.0f, 0.95f);
            _leftArm.Rotation = new Vector3(-0.70f, 0.0f, -0.95f);
            return;
        }

        if (_activeWeapon == null)
        {
            // Empty-handed ready pose: fists up and readable, no floating weapon grip.
            _rightArm.Rotation = new Vector3(-0.85f, 0.10f, 0.10f);
            _leftArm.Rotation = new Vector3(-0.75f, -0.12f, -0.12f);
            return;
        }

        switch (_activeWeapon.Pose)
        {
            case WeaponPose.TwoHanded:
                // Both hands on the weapon: right rear grip, left supporting the fore-end.
                _rightArm.Rotation = new Vector3(-1.10f, 0.05f, 0.06f);
                _leftArm.Rotation = new Vector3(-1.28f, -0.16f, -0.10f);
                break;
            case WeaponPose.Launcher:
                // Right hand on trigger, left hand bracing under the tube.
                _rightArm.Rotation = new Vector3(-1.18f, 0.04f, 0.06f);
                _leftArm.Rotation = new Vector3(-1.08f, -0.28f, -0.16f);
                break;
            default:
                // One-handed weapon held out clearly; off hand supports the grip/body.
                _rightArm.Rotation = new Vector3(-1.15f, 0.08f, 0.06f);
                _leftArm.Rotation = new Vector3(-0.95f, -0.18f, -0.12f);
                break;
        }
    }

    // --- primitive helpers ---

    private static Node3D AddPivot(Node3D parent, Vector3 position)
    {
        var pivot = new Node3D { Position = position };
        parent.AddChild(pivot);
        return pivot;
    }

    private static MeshInstance3D AddBox(Node3D parent, Vector3 center, Vector3 size, Material material)
    {
        var part = new MeshInstance3D
        {
            Mesh = UnitBox,
            MaterialOverride = material,
            Position = center,
            Scale = size,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        parent.AddChild(part);
        return part;
    }

    private static BoxMesh UnitBox => _unitBox ??= new BoxMesh { Size = Vector3.One };

    private static StandardMaterial3D Skin => _skin ??= Lit(new Color(0.86f, 0.62f, 0.48f));
    // Deep amber work jacket, distinct from taxi yellow.
    private static StandardMaterial3D Jacket => _jacket ??= Lit(new Color(0.74f, 0.46f, 0.18f), 0.03f);
    private static StandardMaterial3D Shirt => _shirt ??= Lit(new Color(0.95f, 0.90f, 0.78f));
    private static StandardMaterial3D Trousers => _trousers ??= Lit(new Color(0.12f, 0.13f, 0.18f));
    private static StandardMaterial3D Shoe => _shoe ??= Lit(new Color(0.06f, 0.05f, 0.07f));
    private static StandardMaterial3D Hat => _hat ??= Lit(new Color(0.10f, 0.10f, 0.13f));
    private static StandardMaterial3D Dark => _dark ??= Lit(new Color(0.08f, 0.08f, 0.10f));
    private static StandardMaterial3D Gunmetal => _gunmetal ??= Lit(new Color(0.20f, 0.22f, 0.25f), 0.35f);
    private static StandardMaterial3D Wood => _wood ??= Lit(new Color(0.36f, 0.22f, 0.12f), 0.0f, false);
    private static StandardMaterial3D Olive => _olive ??= Lit(new Color(0.30f, 0.32f, 0.20f), 0.0f, false);
    private static StandardMaterial3D Accent => _accent ??= Lit(new Color(0.95f, 0.30f, 0.22f), 0.15f);
    // Weapon-only materials (no box-outline next_pass; weapons get geometry outline surfaces).
    private static StandardMaterial3D Cream => _cream ??= Lit(new Color(0.95f, 0.91f, 0.80f), 0.02f, false);
    private static StandardMaterial3D WeaponAccent => _weaponAccent ??= EmissiveLit(new Color(0.18f, 0.85f, 0.78f), new Color(0.18f, 0.85f, 0.78f), 1.8f, false);
    private static StandardMaterial3D WpnDark => LitNoOutline(new Color(0.08f, 0.08f, 0.10f), 0.0f);
    private static StandardMaterial3D WpnGunmetal => LitNoOutline(new Color(0.20f, 0.22f, 0.25f), 0.35f);

    private static StandardMaterial3D Flash => _flash ??= new StandardMaterial3D
    {
        AlbedoColor = new Color(1.0f, 0.82f, 0.35f, 0.9f),
        EmissionEnabled = true,
        Emission = new Color(1.0f, 0.70f, 0.20f) * 2.2f,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
    };

    private static StandardMaterial3D Lit(Color color, float metallic = 0.0f, bool outline = true)
    {
        return new StandardMaterial3D
        {
            AlbedoColor = color,
            Roughness = 0.85f,
            Metallic = metallic,
            NextPass = outline ? InkOutline : null
        };
    }

    private static StandardMaterial3D EmissiveLit(Color color, Color emission, float energy, bool outline = true)
    {
        return new StandardMaterial3D
        {
            AlbedoColor = color,
            Roughness = 0.70f,
            Metallic = 0.10f,
            EmissionEnabled = true,
            Emission = emission,
            EmissionEnergyMultiplier = energy,
            NextPass = outline ? InkOutline : null
        };
    }

    private static StandardMaterial3D LitNoOutline(Color color, float metallic = 0.0f) => Lit(color, metallic, false);

    // Inverted-hull dark ink outline. Expands a unit box uniformly in model space so
    // scaled box parts get a thin, stable outline at low resolution with no extra nodes.
    private static ShaderMaterial InkOutline => _inkOutline ??= new ShaderMaterial
    {
        Shader = new Shader
        {
            Code = @"shader_type spatial;
render_mode unshaded, cull_front;
uniform vec4 ink : source_color = vec4(0.05, 0.04, 0.09, 1.0);
uniform float width : hint_range(0.0, 0.1) = 0.045;
void vertex() {
	VERTEX += sign(VERTEX) * width;
}
void fragment() {
	ALBEDO = ink.rgb;
}"
        }
    };

    // Flat dark material used for merged-weapon outline surfaces (expanded geometry, back faces only).
    private static ShaderMaterial OutlineMat => _outlineMat ??= new ShaderMaterial
    {
        Shader = new Shader
        {
            Code = @"shader_type spatial;
render_mode unshaded, cull_front;
uniform vec4 ink : source_color = vec4(0.05, 0.04, 0.09, 1.0);
void fragment() { ALBEDO = ink.rgb; }"
        }
    };
}
