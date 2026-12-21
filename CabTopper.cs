using Godot;
using System.Collections.Generic;

/// <summary>One reusable, shadowless surface per roof accessory, both on and off the car.</summary>
internal static class CabTopper
{
    private static readonly Dictionary<string, ArrayMesh> Cache = new();
    private static readonly Color Ink = new("141429");
    private static readonly Color Chrome = new("55647e");

    internal static MeshInstance3D Create(string id)
    {
        if (string.IsNullOrEmpty(id) || id == "topper_none") return null;
        if (!Cache.TryGetValue(id, out var mesh))
        {
            using var st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);
            switch (id)
            {
                case "classic_taxi": Lantern(st); break;
                case "neon_fin": Fin(st); break;
                case "interceptor_bar": Interceptor(st); break;
                case "syndicate_siren": Siren(st); break;
                case "holo_crown": Crown(st); break;
                default: return null;
            }
            st.Index();
            mesh = st.Commit();
            Cache.Add(id, mesh);
        }
        return new MeshInstance3D
        {
            Name = "CabTopper", Mesh = mesh, MaterialOverride = HighwayBeacons.SignalMaterial,
            Layers = 2, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
    }

    private static void Quad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
    {
        st.SetColor(color);
        st.AddVertex(a); st.AddVertex(b); st.AddVertex(c);
        st.AddVertex(c); st.AddVertex(d); st.AddVertex(a);
    }

    // Clipped corners, brighter lid and darker cheeks baked into the vertex colors.
    private static void Housing(SurfaceTool st, float width, float depth, float bottom, float top,
        Color color, float center = 0f, float taper = 1f)
    {
        float x = width * .5f, z = depth * .5f, r = Mathf.Min(x, z) * .36f;
        Vector2[] edge = { new(x-r,z), new(-x+r,z), new(-x,z-r), new(-x,-z+r),
            new(-x+r,-z), new(x-r,-z), new(x,-z+r), new(x,z-r) };
        Vector3 P(int i, bool upper) => new(center + edge[i].X * (upper ? taper : 1f),
            upper ? top : bottom, edge[i].Y * (upper ? taper : 1f));
        for (int i = 0; i < 8; i++)
        {
            int j = (i + 1) & 7;
            Color side = (i % 4) switch { 0 => color, 2 => color.Darkened(.26f), _ => color.Darkened(.11f) };
            Quad(st, P(i,false), P(j,false), P(j,true), P(i,true), side);
        }
        for (int i = 1; i < 7; i += 2)
        {
            Quad(st, P(0,true), P(i,true), P(i+1,true), P(i+2,true), color.Lightened(.18f));
            Quad(st, P(0,false), P(i,false), P(i+1,false), P(i+2,false), Ink);
        }
    }

    private static void Lantern(SurfaceTool st)
    {
        Housing(st, .55f,.23f,0,.038f,Ink);
        Housing(st, .51f,.21f,.038f,.207f,new Color("ffdb59"));
        Housing(st, .52f,.215f,.207f,.226f,Ink);
        // Letter strokes are geometry, so the two sides need no font atlases.
        string[] rows = { "111001001010111", "010010101010010", "010011100100010",
            "010010101010010", "010010101010111" };
        foreach (int side in new[] { -1, 1 })
        {
            Vector3 P(int x, int y) => new(side * (x - 7.5f) * .024f, .182f - y * .024f, side * .107f);
            for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < rows[y].Length; x++)
            {
                if (rows[y][x] != '1') continue;
                int a = x;
                while (x + 1 < rows[y].Length && rows[y][x + 1] == '1') x++;
                Quad(st, P(a,y), P(x+1,y), P(x+1,y+1), P(a,y+1), Ink);
            }
        }
    }

    private static void Fin(SurfaceTool st)
    {
        Housing(st,.21f,.43f,0,.045f,Ink);
        Color edge = new("54faff");
        foreach (int s in new[] { -1, 1 })
        {
            float x = s * .043f;
            Quad(st, new(x,.04f,.19f), new(x,.04f,-.17f), new(x,.34f,-.22f), new(x,.34f,-.135f), new Color("144574"));
            Quad(st, new(x,.04f,.19f), new(x,.34f,-.135f), new(x,.34f,-.09f), new(x,.04f,.212f), edge);
        }
        Quad(st, new(-.043f,.04f,-.17f), new(.043f,.04f,-.17f), new(.043f,.34f,-.22f), new(-.043f,.34f,-.22f), edge);
        Quad(st, new(-.043f,.04f,.212f), new(.043f,.04f,.212f), new(.043f,.34f,-.09f), new(-.043f,.34f,-.09f), edge);
        Quad(st, new(-.043f,.34f,-.22f), new(.043f,.34f,-.22f), new(.043f,.34f,-.09f), new(-.043f,.34f,-.09f), edge);
    }

    private static void Interceptor(SurfaceTool st)
    {
        Housing(st,.76f,.19f,0,.044f,Ink);
        Housing(st,.14f,.16f,.044f,.151f,Chrome);
        foreach (int s in new[] { -1, 1 })
        {
            float x = s * .222f;
            Color glass = new(s < 0 ? "ff2441" : "198cff");
            Housing(st,.276f,.156f,.044f,.095f,glass,x);
            Housing(st,.276f,.156f,.095f,.118f,glass.Lightened(.65f),x);
            Housing(st,.276f,.156f,.118f,.15f,glass,x,.88f);
        }
    }

    private static void Siren(SurfaceTool st)
    {
        Housing(st,.38f,.29f,0,.044f,Ink);
        Housing(st,.31f,.267f,.044f,.071f,Chrome);
        Housing(st,.29f,.25f,.071f,.173f,new Color("fa1348"),0,.86f);
        Housing(st,.25f,.215f,.173f,.201f,new Color("ffc3ad"));
        Housing(st,.25f,.215f,.201f,.245f,new Color("fc3565"),0,.65f);
    }

    private static void Crown(SurfaceTool st)
    {
        static Vector3 Rim(int i, float radius, float height)
        {
            float angle = i * Mathf.Tau / 12f;
            return new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);
        }
        static Vector3 Peak(int i, float inset) => i % 2 == 0
            ? Rim(i, .305f - inset, .322f) : Rim(i, .234f - inset, .149f);
        for (int i = 0; i < 12; i++)
        {
            int j = i + 1;
            Quad(st, Rim(i,.18f,0), Rim(j,.18f,0), Rim(j,.18f,.046f), Rim(i,.18f,.046f), new Color("34264e"));
            Quad(st, Rim(i,.208f,.046f), Rim(j,.208f,.046f), Rim(j,.211f,.078f), Rim(i,.211f,.078f), new Color("fff18b"));
            Quad(st, Rim(i,.211f,.078f), Rim(j,.211f,.078f), Rim(j,.212f,.096f), Rim(i,.212f,.096f), new Color("a25318"));
            Quad(st, Rim(i,.212f,.096f), Rim(j,.212f,.096f), Peak(j,0), Peak(i,0),
                i % 2 == 0 ? new Color("ffb809") : new Color("ffe558"));
            Quad(st, Peak(i,0), Peak(j,0), Peak(j,.03f), Peak(i,.03f), new Color("fff8ae"));
            Quad(st, Rim(i,.182f,.096f), Rim(j,.182f,.096f), Peak(j,.03f), Peak(i,.03f), new Color("ee761c"));
        }
    }
}
