using Godot;
using System.Collections.Generic;

/// <summary>
/// Lazy shared visual batch for Rival Gun-Out poses. One node + two MultiMesh instances
/// (body, gun) = 3 persistent nodes total, no per-rival nodes/shots.
/// </summary>
public partial class RivalGunOutBatch : Node3D
{
    public static RivalGunOutBatch Instance { get; private set; }

    private sealed class Slot
    {
        public int PeerId;
        public int Index;
        public float FlashSeconds;
        public bool Visible;
    }

    private readonly Dictionary<int, Slot> _slots = new();
    private readonly List<int> _slotPeers = new();
    private MultiMeshInstance3D _body;
    private MultiMeshInstance3D _gun;
    private MultiMeshInstance3D _flash;
    private bool _built;

    private const int MaxSlots = 12;
    private const float BodyWidth = 0.32f;
    private const float BodyHeight = 0.42f;
    private const float BodyDepth = 0.22f;
    private const float GunWidth = 0.09f;
    private const float GunHeight = 0.09f;
    private const float GunDepth = 0.62f;

    public static RivalGunOutBatch GetOrCreate(Node context)
    {
        if (Instance != null && GodotObject.IsInstanceValid(Instance))
            return Instance;
        if (context == null || !GodotObject.IsInstanceValid(context))
            return null;
        var tree = context.GetTree();
        Node parent = tree?.CurrentScene ?? context;
        if (parent == null || !GodotObject.IsInstanceValid(parent))
            return null;
        var batch = new RivalGunOutBatch { Name = "RivalGunOutBatch" };
        parent.AddChild(batch);
        return batch;
    }

    public override void _Ready()
    {
        Instance = this;
        EnsureBuilt();
        SetProcess(false);
    }

    public override void _ExitTree()
    {
        if (Instance == this)
            Instance = null;
    }

    public void SetPose(int peerId, Transform3D kartTransform, Vector3 aimPoint, bool visible)
    {
        EnsureBuilt();
        if (!visible)
        {
            Clear(peerId);
            return;
        }

        Slot slot = GetOrCreateSlot(peerId);
        slot.Visible = true;
        Vector3 forward = (aimPoint - kartTransform.Origin);
        forward.Y = 0.0f;
        if (forward.LengthSquared() < 0.001f)
            forward = kartTransform.Basis.Z;
        forward = forward.Normalized();

        Vector3 flatForward = kartTransform.Basis.Z;
        flatForward.Y = 0.0f;
        if (flatForward.LengthSquared() < 0.001f)
            flatForward = Vector3.Forward;
        flatForward = flatForward.Normalized();
        Vector3 flatRight = kartTransform.Basis.X;
        flatRight.Y = 0.0f;
        if (flatRight.LengthSquared() < 0.001f)
            flatRight = Vector3.Right;
        flatRight = flatRight.Normalized();

        // Clamp to gunner window arc (left side, front/side through ±60°).
        float angle = Mathf.Atan2(-forward.Dot(flatRight), forward.Dot(flatForward));
        const float arc = Mathf.Pi / 3.0f;
        angle = Mathf.Clamp(angle, -arc, 0.18f);
        Basis aimYaw = new(Vector3.Up, angle);
        Vector3 clampedForward = (aimYaw * flatForward).Normalized();

        Vector3 windowPos = kartTransform.Origin + kartTransform.Basis.X * -0.62f + kartTransform.Basis.Y * 1.14f + kartTransform.Basis.Z * 0.08f;
        Vector3 up = Vector3.Up;
        Basis bodyBasis = BasisFromForward(clampedForward, up);
        // Torso leans slightly outward.
        bodyBasis = bodyBasis.Rotated(clampedForward, -0.12f);
        Transform3D bodyTransform = new Transform3D(bodyBasis, windowPos);
        _body.Multimesh.SetInstanceTransform(slot.Index, bodyTransform);

        Vector3 gunPos = windowPos + clampedForward * 0.38f + up * -0.02f;
        Basis gunBasis = BasisFromForward(clampedForward, up);
        Transform3D gunTransform = new Transform3D(gunBasis, gunPos);
        _gun.Multimesh.SetInstanceTransform(slot.Index, gunTransform);

        if (slot.FlashSeconds <= 0.0f)
            _flash.Multimesh.SetInstanceTransform(slot.Index, HiddenTransform());
    }

    public void NotifyShotFired(int peerId, Vector3 aimPoint)
    {
        EnsureBuilt();
        if (!_slots.TryGetValue(peerId, out Slot slot) || !slot.Visible)
            return;
        slot.FlashSeconds = 0.06f;
        Transform3D gun = _gun.Multimesh.GetInstanceTransform(slot.Index);
        Vector3 origin = gun.Origin + gun.Basis.Z * (GunDepth * 0.5f + 0.08f);
        Basis basis = gun.Basis;
        _flash.Multimesh.SetInstanceTransform(slot.Index, new Transform3D(basis, origin));
        SetProcess(true);
    }

    public void Clear(int peerId)
    {
        if (!_built || !_slots.TryGetValue(peerId, out Slot slot))
            return;
        slot.Visible = false;
        slot.FlashSeconds = 0.0f;
        _body.Multimesh.SetInstanceTransform(slot.Index, HiddenTransform());
        _gun.Multimesh.SetInstanceTransform(slot.Index, HiddenTransform());
        _flash.Multimesh.SetInstanceTransform(slot.Index, HiddenTransform());
    }

    public int ActiveCount
    {
        get
        {
            int count = 0;
            foreach (Slot slot in _slots.Values)
                if (slot.Visible) count++;
            return count;
        }
    }

    public override void _Process(double delta)
    {
        if (!_built)
        {
            SetProcess(false);
            return;
        }
        float dt = (float)delta;
        bool any = false;
        foreach (Slot slot in _slots.Values)
        {
            if (slot.FlashSeconds <= 0.0f)
                continue;
            slot.FlashSeconds -= dt;
            if (slot.FlashSeconds <= 0.0f)
            {
                slot.FlashSeconds = 0.0f;
                if (_flash?.Multimesh != null)
                    _flash.Multimesh.SetInstanceTransform(slot.Index, HiddenTransform());
            }
            else
            {
                any = true;
            }
        }
        if (!any)
            SetProcess(false);
    }

    private Slot GetOrCreateSlot(int peerId)
    {
        if (_slots.TryGetValue(peerId, out Slot existing))
            return existing;
        int index = _slotPeers.Count;
        if (index >= MaxSlots)
            index = MaxSlots - 1;
        var slot = new Slot { PeerId = peerId, Index = index, Visible = false };
        _slots[peerId] = slot;
        if (_slotPeers.Count < MaxSlots)
            _slotPeers.Add(peerId);
        return slot;
    }

    private void EnsureBuilt()
    {
        if (_built)
            return;
        _built = true;

        _body = CreatePart("Body", new BoxMesh { Size = new Vector3(BodyWidth, BodyHeight, BodyDepth) }, new Color(0.18f, 0.20f, 0.24f, 0.95f));
        _gun = CreatePart("Gun", new BoxMesh { Size = new Vector3(GunWidth, GunHeight, GunDepth) }, new Color(0.55f, 0.55f, 0.58f, 0.95f));
        _flash = CreatePart("Flash", new BoxMesh { Size = new Vector3(0.14f, 0.14f, 0.18f) }, new Color(1.0f, 0.85f, 0.35f, 0.9f), unshaded: true);
        AddChild(_body);
        AddChild(_gun);
        AddChild(_flash);

        for (int i = 0; i < MaxSlots; i++)
        {
            _body.Multimesh.SetInstanceTransform(i, HiddenTransform());
            _gun.Multimesh.SetInstanceTransform(i, HiddenTransform());
            _flash.Multimesh.SetInstanceTransform(i, HiddenTransform());
        }
    }

    private static MultiMeshInstance3D CreatePart(string name, Mesh mesh, Color color, bool unshaded = false)
    {
        var mat = new StandardMaterial3D
        {
            AlbedoColor = color,
            Roughness = 0.8f,
            Metallic = 0.1f,
            ShadingMode = unshaded ? BaseMaterial3D.ShadingModeEnum.Unshaded : BaseMaterial3D.ShadingModeEnum.PerPixel
        };
        if (unshaded)
        {
            mat.EmissionEnabled = true;
            mat.Emission = new Color(color.R, color.G, color.B);
            mat.EmissionEnergyMultiplier = 1.5f;
        }
        mesh.SurfaceSetMaterial(0, mat);
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = mesh,
            InstanceCount = MaxSlots,
            VisibleInstanceCount = MaxSlots
        };
        return new MultiMeshInstance3D { Name = name, Multimesh = mm, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }

    private static Basis BasisFromForward(Vector3 forward, Vector3 up)
    {
        Vector3 z = forward.LengthSquared() > 0.0001f ? forward.Normalized() : Vector3.Back;
        Vector3 x = up.Cross(z);
        if (x.LengthSquared() < 0.0001f)
            x = Vector3.Right;
        x = x.Normalized();
        Vector3 y = z.Cross(x);
        return new Basis(x, y, z);
    }

    private static Transform3D HiddenTransform()
    {
        return new Transform3D(Basis.Identity.Scaled(Vector3.Zero), new Vector3(0, -9999f, 0));
    }
}
