using Godot;

/// Offline Matsynth tiles. Set once on each shared material, including the
/// metre scale so the pattern lines up across separately streamed meshes.
internal readonly record struct SurfaceDetail(string Tile, float Metres)
{
    internal static readonly SurfaceDetail Boulevard = new("worn_asphalt", 2f);
    internal static readonly SurfaceDetail Expressway = new("asphalt_01", 2.08f);
    internal static readonly SurfaceDetail Vancouver = new("asphalt_03", 2.05f);
    internal static readonly SurfaceDetail Sidewalk = new("concrete", 1.56f);
    internal static readonly SurfaceDetail Stucco = new("white_stucco", 2f);
    internal static readonly SurfaceDetail Plaster = new("worn_plaster_wall", 1.8f);
    internal static readonly SurfaceDetail Turf = new("grass_ground", 2.51f);
    internal static readonly SurfaceDetail Sand = new("sand_01", 1.5f);
    internal static readonly SurfaceDetail Deck = new("floorboard", 1.8f);
    internal static readonly SurfaceDetail Bark = new("tree_bark_03", 1f);
    internal static readonly SurfaceDetail Rail = new("brushed_steel", .32f);
    // Slightly enlarged weave and orange peel stay readable at driving distances.
    internal static readonly SurfaceDetail Canvas = new("canvas", .21f);
    internal static readonly SurfaceDetail Clearcoat = new("glaze", .68f);

    internal void Bind(ShaderMaterial material)
    {
        var map = GD.Load<Texture2D>($"res://assets/shader/matsynth/{Tile}.png");
        material.SetShaderParameter("surface_detail", map);
        material.SetShaderParameter("surface_scale", 1f / Metres);
    }

    internal ShaderMaterial Finish(string shader)
    {
        var material = new ShaderMaterial { Shader = GD.Load<Shader>($"res://assets/shader/{shader}.gdshader") };
        Bind(material);
        return material;
    }

    internal ShaderMaterial Paving(Color tint, float roughness, float metallic = 0f)
    {
        var material = Finish("paving");
        material.SetShaderParameter("tint", tint);
        material.SetShaderParameter("roughness", roughness);
        material.SetShaderParameter("metallic", metallic);
        return material;
    }
}
