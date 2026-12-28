using Godot;
using System.IO;
using System.IO.Compression;

// Vertex animation textures baked from the Quaternius rigs. Each model has
// one indexed surface, independent of outfit, skin tone and playback phase.
internal static class CrowdBody
{
    private sealed record Body(ArrayMesh Mesh, ImageTexture Frames);
    private static readonly Body[] Bodies = new Body[6];
    private static Shader _shader;
    private static readonly ShaderMaterial[] Promenade = new ShaderMaterial[3];
    internal static (Mesh mesh, ShaderMaterial material) Bystander(int group)
    {
        int style = group + 2;
        if (Promenade[group] == null)
        {
            Promenade[group] = Make(style, Colors.White, .5f, false).material;
            Promenade[group].SetShaderParameter("bystander", true);
            SetMotion(AccessibilitySettings.ReducedMotion);
        }
        return (Load(style).Mesh, Promenade[group]);
    }
    internal static void SetMotion(bool reduced)
    {
        foreach (var mat in Promenade) mat?.SetShaderParameter("motion", !reduced);
    }
    private static Body Load(int style)
    {
        if (Bodies[style] != null) return Bodies[style];
        using var file = Godot.FileAccess.Open($"res://assets/people/body{style}.bin", Godot.FileAccess.ModeFlags.Read);
        using var stream = new MemoryStream(file.GetBuffer((long)file.GetLength()));
        using var reader = new BinaryReader(new GZipStream(stream, CompressionMode.Decompress));
        int count = reader.ReadInt32(), size = reader.ReadInt32();
        var colors = new Color[count];
        var indices = new int[size];
        for (int i = 0; i < count; i++)
            colors[i] = Color.Color8(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte());
        for (int i = 0; i < size; i++) indices[i] = reader.ReadUInt16();
        // Each frame contains one row of positions and one row of normals.
        var bytes = reader.ReadBytes(count * 98 * 8);
        var vertices = new Vector3[count];
        for (int i = 0; i < count; i++)
            vertices[i] = new Vector3((float)System.BitConverter.ToHalf(bytes, i*8),
                (float)System.BitConverter.ToHalf(bytes, i*8+2), (float)System.BitConverter.ToHalf(bytes, i*8+4));
        using var image = Image.CreateFromData(count, 98, false, Image.Format.Rgbah, bytes);
        using var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Color] = colors;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        var mesh = new ArrayMesh { CustomAabb = new Aabb(-.95f,-.2f,-.9f,1.9f,2.4f,1.8f) };
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return Bodies[style] = new Body(mesh, ImageTexture.CreateFromImage(image));
    }

    internal static (Mesh mesh, ShaderMaterial material) Make(int style, Color tint, float complexion, bool street)
    {
        Body body = Load(style);
        _shader ??= new Shader { Code = """
            shader_type spatial;
            render_mode unshaded;
            #include "res://assets/shader/surface_detail.gdshaderinc"
            varying vec2 rest_uv;
            uniform sampler2D poses : filter_nearest, repeat_disable;
            uniform vec3 coat : source_color;
            uniform float complexion;
            uniform bool street;
            uniform float walk_clock;
            uniform bool bystander;
            uniform bool motion;
            uniform float frame;
            void vertex() {
                // Project before sampling the pose so threads follow the garment.
                rest_uv = vec2(VERTEX.x + VERTEX.z, VERTEX.y);
                float f = frame;
                float tone = complexion;
                vec3 cloth = coat;
                if (street || bystander) tone = fract(float(INSTANCE_ID)*0.381+0.21);
                if (street) {
                    float strip = floor(float(INSTANCE_ID)/2.);
                    f = 10. + mod(walk_clock*(10.6 + strip*.49) + tone*14.,14.);
                    cloth = mix(vec3(.16,.66,.68),vec3(.99,.42,.21),tone);
                }
                if (bystander) {
                    f = mod((motion ? TIME*4.6 : 0.) + tone*10.,10.);
                    cloth = mix(vec3(.19,.46,.60),vec3(.97,.40,.22),fract(tone*3.6));
                }
                int first = int(f);
                int next = first+1;
                if (next == 10) next=0;
                if (next == 24) next=10;
                if (next == 34) next=24;
                if (next == 48) next=34;
                if (first == 48) next=48;
                ivec2 a = ivec2(VERTEX_ID,first*2);
                ivec2 b = ivec2(VERTEX_ID,next*2);
                VERTEX = mix(texelFetch(poses,a,0).xyz,texelFetch(poses,b,0).xyz,fract(f));
                NORMAL = normalize(mix(texelFetch(poses,a+ivec2(0,1),0).xyz,texelFetch(poses,b+ivec2(0,1),0).xyz,fract(f)));
                float id = round(COLOR.a*255.0);
                vec3 rgb = COLOR.rgb;
                if (id == 1.0) rgb = mix(vec3(.38,.20,.14),vec3(1.,.81,.66),tone);
                if (id == 2.0) rgb *= .6 + fract(tone*7.)*1.1;
                if (id == 3.0) rgb = mix(rgb,cloth,.6);
                vec3 n = normalize(mat3(MODEL_MATRIX) * NORMAL);
                float key = max(0.,dot(n,normalize(vec3(.45,.85,.55))));
                vec3 shade = vec3(.54,.50,.60) + key*vec3(.49,.48,.39);
                COLOR = vec4(rgb*shade, float(id == 3.0));
            }
            void fragment() {
                ALBEDO = COLOR.rgb;
                if (COLOR.a > .5) ALBEDO *= sample_surface(rest_uv).a;
            }
            """ };
        var mat = new ShaderMaterial { Shader = _shader };
        SurfaceDetail.Canvas.Bind(mat);
        mat.SetShaderParameter("poses",body.Frames);
        mat.SetShaderParameter("coat",tint);
        mat.SetShaderParameter("complexion",complexion);
        mat.SetShaderParameter("street",street);
        return (body.Mesh,mat);
    }
}
