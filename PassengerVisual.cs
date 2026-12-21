using Godot;

/// <summary>
/// Procedural low-poly passenger body shared by the pickup, in-cab and drop-off
/// presentations. The actor previously drew a capsule plus a sphere, which read as a
/// placeholder; this builds a grounded, recognisable silhouette out of boxes so it
/// matches the game's blocky cab and city art.
/// Meshes are shared between passengers; only the clothing material is per-passenger.
/// </summary>
public sealed class PassengerRig
{
    public Node3D LeftLeg;
    public Node3D RightLeg;
    public Node3D LeftArm;
    public Node3D RightArm;

    /// <summary>Distance from the feet to the top of the head, for label placement.</summary>
    public const float Height = 1.56f;
}

public static class PassengerVisual
{
    private static readonly BoxMesh TorsoMesh = new() { Size = new Vector3(0.34f, 0.46f, 0.20f) };
    private static readonly BoxMesh HipsMesh = new() { Size = new Vector3(0.29f, 0.11f, 0.19f) };
    private static readonly BoxMesh NeckMesh = new() { Size = new Vector3(0.10f, 0.07f, 0.10f) };
    private static readonly BoxMesh HeadMesh = new() { Size = new Vector3(0.225f, 0.24f, 0.21f) };
    private static readonly BoxMesh HairMesh = new() { Size = new Vector3(0.235f, 0.075f, 0.22f) };
    private static readonly BoxMesh EyeMesh = new() { Size = new Vector3(0.035f, 0.045f, 0.012f) };
    private static readonly BoxMesh LegMesh = new() { Size = new Vector3(0.115f, 0.72f, 0.135f) };
    private static readonly BoxMesh ArmMesh = new() { Size = new Vector3(0.095f, 0.42f, 0.105f) };
    private static readonly BoxMesh HandMesh = new() { Size = new Vector3(0.085f, 0.09f, 0.095f) };
    private static readonly BoxMesh ShoeMesh = new() { Size = new Vector3(0.135f, 0.07f, 0.225f) };

    private static readonly Color SkinTone = new(0.88f, 0.60f, 0.46f);

    /// <summary>Adds the body to <paramref name="parent"/> and returns the swingable pivots.</summary>
    public static PassengerRig Build(Node3D parent, Color clothing)
    {
        var rig = new PassengerRig();

        StandardMaterial3D cloth = Lit(clothing, 0.05f);
        StandardMaterial3D trouser = Lit(clothing.Darkened(0.45f), 0.0f);
        StandardMaterial3D skin = Lit(SkinTone, 0.0f);
        StandardMaterial3D dark = Lit(new Color(0.08f, 0.07f, 0.12f), 0.0f);

        AddPart(parent, TorsoMesh, cloth, new Vector3(0, 1.01f, 0));
        AddPart(parent, HipsMesh, trouser, new Vector3(0, 0.76f, 0));
        AddPart(parent, NeckMesh, skin, new Vector3(0, 1.27f, 0));

        // Head, hair cap and eyes: the eyes are what stop the head reading as a ball.
        AddPart(parent, HeadMesh, skin, new Vector3(0, 1.41f, 0));
        AddPart(parent, HairMesh, dark, new Vector3(0, 1.525f, -0.005f));
        AddPart(parent, EyeMesh, dark, new Vector3(-0.055f, 1.44f, 0.107f));
        AddPart(parent, EyeMesh, dark, new Vector3(0.055f, 1.44f, 0.107f));

        // Legs and shoes hang from hip pivots, arms from shoulder pivots, so they can swing.
        rig.LeftLeg = AddPivot(parent, new Vector3(-0.075f, 0.78f, 0));
        AddPart(rig.LeftLeg, LegMesh, trouser, new Vector3(0, -0.36f, 0));
        AddPart(rig.LeftLeg, ShoeMesh, dark, new Vector3(0, -0.745f, 0.03f));

        rig.RightLeg = AddPivot(parent, new Vector3(0.075f, 0.78f, 0));
        AddPart(rig.RightLeg, LegMesh, trouser, new Vector3(0, -0.36f, 0));
        AddPart(rig.RightLeg, ShoeMesh, dark, new Vector3(0, -0.745f, 0.03f));

        rig.LeftArm = AddPivot(parent, new Vector3(-0.215f, 1.22f, 0));
        AddPart(rig.LeftArm, ArmMesh, cloth, new Vector3(0, -0.21f, 0));
        AddPart(rig.LeftArm, HandMesh, skin, new Vector3(0, -0.445f, 0));

        rig.RightArm = AddPivot(parent, new Vector3(0.215f, 1.22f, 0));
        AddPart(rig.RightArm, ArmMesh, cloth, new Vector3(0, -0.21f, 0));
        AddPart(rig.RightArm, HandMesh, skin, new Vector3(0, -0.445f, 0));

        return rig;
    }

    /// <summary>Swings the limbs: a full stride while boarding or leaving, a small idle sway otherwise.</summary>
    public static void Animate(PassengerRig rig, float time, bool walking)
    {
        if (rig == null)
            return;

        float swing = Mathf.Sin(time * (walking ? 11.0f : 1.8f)) * (walking ? 0.62f : 0.05f);
        if (rig.LeftLeg != null) rig.LeftLeg.Rotation = new Vector3(swing, 0, 0);
        if (rig.RightLeg != null) rig.RightLeg.Rotation = new Vector3(-swing, 0, 0);
        if (rig.LeftArm != null) rig.LeftArm.Rotation = new Vector3(-swing * 0.75f, 0, 0);
        if (rig.RightArm != null) rig.RightArm.Rotation = new Vector3(swing * 0.75f, 0, 0);
    }

    private static Node3D AddPivot(Node3D parent, Vector3 position)
    {
        var pivot = new Node3D { Position = position };
        parent.AddChild(pivot);
        return pivot;
    }

    private static void AddPart(Node3D parent, Mesh mesh, Material material, Vector3 position)
    {
        parent.AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = material, Position = position });
    }

    private static StandardMaterial3D Lit(Color color, float emission)
    {
        var material = new StandardMaterial3D { AlbedoColor = color, Roughness = 0.85f };
        if (emission > 0.0f)
        {
            material.EmissionEnabled = true;
            material.Emission = color * emission;
        }
        return material;
    }
}
