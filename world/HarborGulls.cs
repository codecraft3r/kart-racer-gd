using Godot;

/// <summary>Three gulls over the pier. Wings and drift share a single opaque draw.</summary>
internal static class HarborGulls
{
    internal static MeshInstance3D Create(Vector3 origin, bool reducedMotion)
    {
        using var builder = new SurfaceTool();
        builder.Begin(Mesh.PrimitiveType.Triangles);
        AddBird(builder, new Vector3(-3.4f, -.15f, 1.5f), 1.03f, .2f);
        AddBird(builder, new Vector3(0f, .85f, 4.2f), 1.13f, 1.8f);
        AddBird(builder, new Vector3(3.6f, -.8f, .2f), .91f, 3.5f);
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shader/harbor_gulls.gdshader") };
        material.SetShaderParameter("motion", reducedMotion ? 0f : 1f);
        return new MeshInstance3D
        {
            Name = "HarborGulls",
            Mesh = builder.Commit(),
            MaterialOverride = material,
            Position = origin,
            ExtraCullMargin = 15,
            // Cheap distance LOD: the flock is a few pixels past this range.
            VisibilityRangeEnd = 260f,
            VisibilityRangeEndMargin = 40f,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
    }

    private static void AddBird(SurfaceTool builder, Vector3 center, float size, float phase)
    {
        var upper = new Color("f8dfb9");
        var lower = new Color("ac8ca0");
        var dark = new Color("492944");
        Vector3 chest = new(0, -.026f, .34f);
        Vector3 tail = new(0, -.037f, -.31f);
        Tri(new(-.13f, 0, 0), chest, new(.13f, 0, 0), lower, upper, lower, 0, 0, 0);
        Tri(tail, new(-.13f, 0, 0), new(.13f, 0, 0), dark, lower, lower, 0, 0, 0);
        for (int sign = -1; sign <= 1; sign += 2)
        {
            var root = new Vector3(sign * .08f, 0, .12f);
            var shoulder = new Vector3(sign * .51f, .16f, .15f);
            var elbow = new Vector3(sign * .57f, .04f, -.19f);
            var point = new Vector3(sign * 1.15f, -.025f, -.065f);
            Tri(root, shoulder, elbow, lower, upper, upper, 0f, .42f, .42f);
            Tri(shoulder, point, elbow, upper, dark, upper, .42f, .95f, .42f);
        }

        void Tri(Vector3 a, Vector3 b, Vector3 c, Color ca, Color cb, Color cc, float ua, float ub, float uc)
        {
            Vertex(a, ca, ua);
            Vertex(b, cb, ub);
            Vertex(c, cc, uc);
        }

        void Vertex(Vector3 point, Color pigment, float flex)
        {
            builder.SetColor(pigment);
            builder.SetUV(new Vector2(flex, phase));
            builder.AddVertex(center + point * size);
        }
    }
}
