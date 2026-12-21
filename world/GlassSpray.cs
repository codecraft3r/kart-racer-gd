using Godot;

internal static class GlassSpray
{
    private static ArrayMesh _mesh;

    /// <summary>
    /// Precomputed broken-windshield burst (radius ~0.65m, local origin) for one pooled draw.
    /// </summary>
    public static ArrayMesh Build()
    {
        if (_mesh != null)
            return _mesh;

        // UV.x = coachwork role (4 chrome highlight, 7 unlit), UV.y = part 0.
        static void AddShard(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Color color, float role)
        {
            Vector3 n = (b - a).Cross(c - a);
            float len = n.Length();
            if (len < 0.0001f)
                return;
            n /= len;
            // Reverse winding on the back of the shard.
            void Corner(Vector3 v, Vector3 normal)
            {
                st.SetNormal(normal);
                st.SetUV(new Vector2(role, 0f));
                st.SetColor(color);
                st.AddVertex(v);
            }
            Corner(a, -n);
            Corner(b, -n);
            Corner(c, -n);
            Corner(c, n);
            Corner(b, n);
            Corner(a, n);
        }

        Color violet = new Color(0.34f, 0.17f, 0.52f);
        Color deepViolet = new Color(0.22f, 0.10f, 0.38f);
        Color cyanGlint = new Color(0.28f, 0.90f, 0.96f);
        Color violetCyan = new Color(0.24f, 0.42f, 0.62f);
        Color chromeLite = new Color(0.84f, 0.96f, 1.00f);

        using SurfaceTool st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Assorted irregular crystal shards (8 single + 2 paired facets = 12 triangles).
        AddShard(st, new Vector3(-0.18f, 0.38f, 0.05f), new Vector3(-0.42f, 0.12f, -0.14f), new Vector3(-0.10f, 0.10f, 0.18f), violet, 7f);
        AddShard(st, new Vector3(0.28f, -0.12f, 0.36f), new Vector3(0.52f, -0.28f, 0.12f), new Vector3(0.18f, -0.34f, 0.10f), deepViolet, 7f);
        AddShard(st, new Vector3(0.05f, 0.22f, -0.40f), new Vector3(-0.16f, 0.48f, -0.28f), new Vector3(0.20f, 0.44f, -0.18f), violetCyan, 7f);
        AddShard(st, new Vector3(-0.08f, -0.30f, 0.44f), new Vector3(0.14f, -0.18f, 0.56f), new Vector3(-0.22f, -0.10f, 0.34f), violet, 7f);
        AddShard(st, new Vector3(0.46f, 0.10f, -0.05f), new Vector3(0.30f, 0.34f, 0.12f), new Vector3(0.52f, 0.26f, 0.16f), deepViolet, 7f);
        AddShard(st, new Vector3(-0.34f, -0.26f, -0.22f), new Vector3(-0.50f, -0.08f, -0.34f), new Vector3(-0.18f, -0.02f, -0.42f), violet, 7f);
        AddShard(st, new Vector3(0.06f, 0.54f, 0.08f), new Vector3(-0.10f, 0.40f, -0.06f), new Vector3(0.16f, 0.36f, -0.02f), cyanGlint, 7f);
        AddShard(st, new Vector3(0.02f, -0.46f, -0.10f), new Vector3(0.22f, -0.34f, 0.06f), new Vector3(-0.18f, -0.38f, 0.16f), deepViolet, 7f);

        // Chrome highlight pair: slightly bent crystal facet catches a white edge.
        AddShard(st, new Vector3(0.10f, 0.08f, 0.24f), new Vector3(-0.12f, 0.20f, 0.40f), new Vector3(-0.04f, -0.06f, 0.46f), chromeLite, 4f);
        AddShard(st, new Vector3(0.10f, 0.08f, 0.24f), new Vector3(-0.04f, -0.06f, 0.46f), new Vector3(0.18f, -0.04f, 0.34f), chromeLite, 4f);

        // Second highlight pair, opposite side of the burst.
        AddShard(st, new Vector3(-0.30f, 0.18f, -0.10f), new Vector3(-0.48f, 0.04f, 0.06f), new Vector3(-0.40f, -0.08f, -0.18f), chromeLite, 4f);
        AddShard(st, new Vector3(-0.30f, 0.18f, -0.10f), new Vector3(-0.40f, -0.08f, -0.18f), new Vector3(-0.22f, 0.00f, -0.26f), chromeLite, 4f);

        _mesh = st.Commit();
        return _mesh;
    }
}
