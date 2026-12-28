using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Small foreground framing clusters that give the camera near-field anchors
/// without adding gameplay collision or per-frame work. All pieces are shared
/// meshes submitted as MultiMeshes.
/// </summary>
internal static class ForegroundFraming
{
    private static ArrayMesh _planter;
    private static ArrayMesh _hydrant;
    private static ArrayMesh _sign;
    private static ArrayMesh _lamp;
    private static ArrayMesh _shelter;
    private static StandardMaterial3D _propMaterial;
    private static StandardMaterial3D _lampMaterial;

    internal static void AddDefaultCity(Node3D parent, IReadOnlyList<Vector3> intersections, float minX, float maxX, float minZ, float maxZ, float trackWidth)
    {
        EnsureAssets();
        var planters = new List<Transform3D>();
        var hydrants = new List<Transform3D>();
        var signs = new List<Transform3D>();
        var lamps = new List<Transform3D>();
        var palms = new List<Transform3D>();
        var shelters = new List<Transform3D>();

        // Pick a small, deterministic set of corners near the playable centre.
        Vector3 center = new((minX + maxX) * 0.5f, 0f, (minZ + maxZ) * 0.5f);
        var picks = new List<Vector3>();
        foreach (Vector3 p in intersections)
        {
            Vector3 flat = new(p.X, 0f, p.Z);
            if (Mathf.Abs(flat.X - center.X) > 70f || Mathf.Abs(flat.Z - center.Z) > 55f) continue;
            picks.Add(flat);
        }
        picks.Sort((a, b) => a.DistanceSquaredTo(center).CompareTo(b.DistanceSquaredTo(center)));
        int limit = Mathf.Min(picks.Count, 10);
        float offset = trackWidth * 0.5f + 2.6f;
        for (int i = 0; i < limit; i++)
        {
            Vector3 p = picks[i];
            int corner = i % 4;
            float sx = (corner == 0 || corner == 2) ? -offset : offset;
            float sz = (corner < 2) ? -offset : offset;
            Vector3 anchor = new(p.X + sx, 0f, p.Z + sz);
            // Keep clusters on the sidewalk, not in the road.
            if (anchor.X < minX + 2f || anchor.X > maxX - 2f || anchor.Z < minZ + 2f || anchor.Z > maxZ - 2f)
                continue;
            AddCluster(i, anchor, sx, sz, planters, hydrants, signs, lamps, palms, shelters);
        }

        Flush(parent, "FramingDefault", planters, hydrants, signs, lamps, palms, shelters);
    }

    internal static void AddVancouver(Node3D parent, VancouverMap map)
    {
        EnsureAssets();
        var planters = new List<Transform3D>();
        var hydrants = new List<Transform3D>();
        var signs = new List<Transform3D>();
        var lamps = new List<Transform3D>();
        var palms = new List<Transform3D>();
        var shelters = new List<Transform3D>();

        // Frame the spawn corridor and a few nearby intersections.
        Vector3 spawn = new(map.Spawn.X, 0f, map.Spawn.Z);
        var picks = new List<Vector3> { spawn };
        int step = Mathf.Max(1, map.Intersections.Count / 10);
        for (int i = 0; i < map.Intersections.Count && picks.Count < 12; i += step)
        {
            Vector3 p = map.Nodes[map.Intersections[i]];
            Vector3 flat = new(p.X, 0f, p.Z);
            if (flat.DistanceSquaredTo(spawn) > 260f * 260f) continue;
            bool near = false;
            foreach (Vector3 e in picks) { if (e.DistanceSquaredTo(flat) < 35f * 35f) { near = true; break; } }
            if (!near) picks.Add(flat);
        }

        for (int i = 0; i < picks.Count; i++)
        {
            Vector3 p = picks[i];
            Vector2 dir = RoadOutward(map, p);
            if (dir.LengthSquared() < 0.01f) dir = new Vector2(1, 0);
            Vector3 anchor = p + new Vector3(dir.X, 0f, dir.Y) * 7.5f;
            AddCluster(i + 100, anchor, dir.X, dir.Y, planters, hydrants, signs, lamps, palms, shelters);
        }

        Flush(parent, "FramingVancouver", planters, hydrants, signs, lamps, palms, shelters);
    }

    private static void AddCluster(int seed, Vector3 anchor, float sx, float sz,
        List<Transform3D> planters, List<Transform3D> hydrants, List<Transform3D> signs,
        List<Transform3D> lamps, List<Transform3D> palms, List<Transform3D> shelters)
    {
        float yaw = Mathf.Atan2(sx, sz);
        Basis face = new(Vector3.Up, yaw);
        int kind = Mathf.Abs(seed) % 4;
        // Shared small cluster recipes; no collision, no lights.
        switch (kind)
        {
            case 0: // palm pair + planter
                palms.Add(new Transform3D(new Basis(Vector3.Up, yaw * 0.7f) * Basis.FromScale(Vector3.One * 0.95f), anchor + new Vector3(-1.2f, 0f, -0.4f)));
                palms.Add(new Transform3D(new Basis(Vector3.Up, yaw * 0.7f + 0.5f) * Basis.FromScale(Vector3.One * 1.1f), anchor + new Vector3(1.1f, 0f, 0.5f)));
                planters.Add(new Transform3D(face, anchor + new Vector3(0f, 0f, 1.2f)));
                break;
            case 1: // lamp + bus stop + hydrant
                lamps.Add(new Transform3D(face, anchor));
                shelters.Add(new Transform3D(face * new Basis(Vector3.Up, Mathf.Pi), anchor + face * new Vector3(2.4f, 0.035f, 0.2f)));
                hydrants.Add(new Transform3D(face, anchor + face * new Vector3(-1.8f, 0f, 0.8f)));
                break;
            case 2: // sign + planter grouping
                signs.Add(new Transform3D(face, anchor));
                planters.Add(new Transform3D(face, anchor + face * new Vector3(1.5f, 0f, 0.2f)));
                planters.Add(new Transform3D(face * new Basis(Vector3.Up, 0.4f), anchor + face * new Vector3(-1.4f, 0f, -0.1f)));
                hydrants.Add(new Transform3D(face, anchor + face * new Vector3(0.8f, 0f, -1.1f)));
                break;
            default: // lamp + palm + planter
                lamps.Add(new Transform3D(face, anchor + face * new Vector3(-1.0f, 0f, 0f)));
                palms.Add(new Transform3D(new Basis(Vector3.Up, yaw + 0.2f) * Basis.FromScale(Vector3.One * 1.0f), anchor + face * new Vector3(1.3f, 0f, 0.3f)));
                planters.Add(new Transform3D(face, anchor + face * new Vector3(0.1f, 0f, 1.4f)));
                break;
        }
    }

    private static Vector2 RoadOutward(VancouverMap map, Vector3 point)
    {
        // Bias away from the nearest road centerline so clusters sit on curb side.
        float best = float.MaxValue;
        Vector2 bestDir = Vector2.Right;
        for (int i = 0; i < map.Roads.Count; i++)
        {
            VancouverMap.Road road = map.Roads[i];
            Vector2[] pts = road.Points;
            for (int j = 0; j + 1 < pts.Length; j++)
            {
                Vector2 a = pts[j];
                Vector2 b = pts[j + 1];
                Vector2 ab = b - a;
                float lenSq = ab.LengthSquared();
                if (lenSq < 0.001f) continue;
                float t = Mathf.Clamp(((point.X - a.X) * ab.X + (point.Z - a.Y) * ab.Y) / lenSq, 0f, 1f);
                Vector2 proj = a + ab * t;
                Vector2 delta = new(point.X - proj.X, point.Z - proj.Y);
                float d = delta.LengthSquared();
                if (d < best)
                {
                    best = d;
                    bestDir = d > 0.001f ? delta.Normalized() : new Vector2(-ab.Y, ab.X).Normalized();
                }
            }
            if (i > 200 && best < 4f) break; // cheap early-out near spawn
        }
        return bestDir;
    }

    private static void Flush(Node3D parent, string prefix,
        List<Transform3D> planters, List<Transform3D> hydrants, List<Transform3D> signs,
        List<Transform3D> lamps, List<Transform3D> palms, List<Transform3D> shelters)
    {
        AddBatch(parent, prefix + "_Planters", _planter, _propMaterial, planters);
        AddBatch(parent, prefix + "_Hydrants", _hydrant, _propMaterial, hydrants);
        AddBatch(parent, prefix + "_Signs", _sign, _propMaterial, signs);
        AddBatch(parent, prefix + "_Lamps", _lamp, _lampMaterial, lamps);
        _shelter ??= CurbFurniture.BuildShelter();
        AddBatch(parent, prefix + "_BusStops", _shelter, null, shelters);
        if (palms.Count > 0)
            DistantSkyline.AddPalmBand(parent, prefix + "_Palms", palms, ComputeBounds(palms, 18f));
    }

    private static void AddBatch(Node3D parent, string name, ArrayMesh mesh, Material material, List<Transform3D> transforms)
    {
        if (transforms.Count == 0) return;
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            InstanceCount = transforms.Count,
            Mesh = mesh
        };
        for (int i = 0; i < transforms.Count; i++) mm.SetInstanceTransform(i, transforms[i]);
        parent.AddChild(new MultiMeshInstance3D
        {
            Name = name,
            Multimesh = mm,
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    private static Aabb ComputeBounds(List<Transform3D> transforms, float height)
    {
        Vector3 min = new(float.PositiveInfinity, 0f, float.PositiveInfinity);
        Vector3 max = new(float.NegativeInfinity, height, float.NegativeInfinity);
        foreach (Transform3D t in transforms)
        {
            Vector3 p = t.Origin;
            min.X = Mathf.Min(min.X, p.X - 2f); min.Z = Mathf.Min(min.Z, p.Z - 2f);
            max.X = Mathf.Max(max.X, p.X + 2f); max.Z = Mathf.Max(max.Z, p.Z + 2f);
        }
        Vector3 size = max - min;
        return new Aabb(min, size);
    }

    private static void EnsureAssets()
    {
        _propMaterial ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.85f,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        _lampMaterial ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.7f,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        _planter ??= BuildPlanter();
        _hydrant ??= BuildHydrant();
        _sign ??= BuildSign();
        _lamp ??= BuildLamp();
    }

    private static ArrayMesh BuildPlanter()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        Color concrete = new(0.58f, 0.56f, 0.54f);
        Color soil = new(0.24f, 0.18f, 0.14f);
        Color leaf = new(0.18f, 0.52f, 0.28f);
        Box(st, new Vector3(-0.55f, 0f, -0.35f), new Vector3(0.55f, 0.45f, 0.35f), concrete);
        Box(st, new Vector3(-0.45f, 0.40f, -0.26f), new Vector3(0.45f, 0.52f, 0.26f), soil);
        // Simple leaf mass.
        Box(st, new Vector3(-0.28f, 0.50f, -0.22f), new Vector3(0.28f, 0.92f, 0.22f), leaf);
        Box(st, new Vector3(-0.18f, 0.88f, -0.14f), new Vector3(0.18f, 1.10f, 0.14f), leaf * 1.05f);
        st.Index();
        return st.Commit();
    }

    private static ArrayMesh BuildHydrant()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        Color red = new(0.82f, 0.20f, 0.18f);
        Color metal = new(0.72f, 0.72f, 0.74f);
        Box(st, new Vector3(-0.12f, 0f, -0.12f), new Vector3(0.12f, 0.55f, 0.12f), red);
        Box(st, new Vector3(-0.20f, 0.34f, -0.08f), new Vector3(0.20f, 0.44f, 0.08f), red);
        Box(st, new Vector3(-0.08f, 0.55f, -0.08f), new Vector3(0.08f, 0.68f, 0.08f), metal);
        st.Index();
        return st.Commit();
    }

    private static ArrayMesh BuildSign()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        Color pole = new(0.28f, 0.28f, 0.30f);
        Color face = new(0.14f, 0.42f, 0.34f);
        Color accent = new(0.92f, 0.82f, 0.44f);
        Box(st, new Vector3(-0.05f, 0f, -0.05f), new Vector3(0.05f, 2.2f, 0.05f), pole);
        Box(st, new Vector3(-0.55f, 1.55f, -0.04f), new Vector3(0.55f, 2.05f, 0.04f), face);
        Box(st, new Vector3(-0.45f, 1.65f, -0.05f), new Vector3(0.45f, 1.73f, 0.05f), accent);
        st.Index();
        return st.Commit();
    }

    private static ArrayMesh BuildLamp()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        Color pole = new(0.20f, 0.21f, 0.22f);
        Color head = new(0.92f, 0.86f, 0.72f);
        Box(st, new Vector3(-0.06f, 0f, -0.06f), new Vector3(0.06f, 3.2f, 0.06f), pole);
        Box(st, new Vector3(-0.28f, 3.05f, -0.16f), new Vector3(0.28f, 3.22f, 0.16f), pole);
        Box(st, new Vector3(-0.22f, 2.94f, -0.12f), new Vector3(0.22f, 3.05f, 0.12f), head);
        st.Index();
        return st.Commit();
    }

    private static void Box(SurfaceTool st, Vector3 min, Vector3 max, Color color)
    {
        // Minimal 6-face box (24 verts) for small prop silhouettes.
        AddQuad(st, new Vector3(min.X, min.Y, min.Z), new Vector3(max.X, min.Y, min.Z), new Vector3(max.X, max.Y, min.Z), new Vector3(min.X, max.Y, min.Z), color); // front
        AddQuad(st, new Vector3(max.X, min.Y, max.Z), new Vector3(min.X, min.Y, max.Z), new Vector3(min.X, max.Y, max.Z), new Vector3(max.X, max.Y, max.Z), color); // back
        AddQuad(st, new Vector3(min.X, min.Y, max.Z), new Vector3(min.X, min.Y, min.Z), new Vector3(min.X, max.Y, min.Z), new Vector3(min.X, max.Y, max.Z), color); // left
        AddQuad(st, new Vector3(max.X, min.Y, min.Z), new Vector3(max.X, min.Y, max.Z), new Vector3(max.X, max.Y, max.Z), new Vector3(max.X, max.Y, min.Z), color); // right
        AddQuad(st, new Vector3(min.X, max.Y, min.Z), new Vector3(max.X, max.Y, min.Z), new Vector3(max.X, max.Y, max.Z), new Vector3(min.X, max.Y, max.Z), color); // top
        AddQuad(st, new Vector3(min.X, min.Y, max.Z), new Vector3(max.X, min.Y, max.Z), new Vector3(max.X, min.Y, min.Z), new Vector3(min.X, min.Y, min.Z), color); // bottom
    }

    private static void AddQuad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
    {
        Vector3 n = (b - a).Cross(c - a).Normalized();
        st.SetColor(color); st.SetNormal(n); st.AddVertex(a);
        st.SetColor(color); st.SetNormal(n); st.AddVertex(b);
        st.SetColor(color); st.SetNormal(n); st.AddVertex(c);
        st.SetColor(color); st.SetNormal(n); st.AddVertex(a);
        st.SetColor(color); st.SetNormal(n); st.AddVertex(c);
        st.SetColor(color); st.SetNormal(n); st.AddVertex(d);
    }
}
