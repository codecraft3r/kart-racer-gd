using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Collision-neutral street detail for Downtown Vancouver: low curb strips along
/// gameplay road edges and worn crosswalk bars at gameplay intersections. Built
/// once at map load; no physics, no per-frame cost.
/// </summary>
internal static class VancouverStreetDetail
{
    internal sealed class Result
    {
        public ShaderMaterial Material;
        public int CurbTriangleCount;
        public int CrosswalkTriangleCount;
        public int TriangleCount => CurbTriangleCount + CrosswalkTriangleCount;
        public int DrawCalls;
        public int MeshCount;
        public int MaterialCount;
        public int CrosswalkIntersectionCount;
        public int CrosswalkBarCount;
        public int SkippedIntersections;
        public int RepairBayGapSkips;
        public readonly List<string> NodeNames = new();
    }

    private readonly struct RoadEdgeSample
    {
        public readonly Vector2 Pos;
        public readonly Vector2 Dir; // away from intersection, along road
        public readonly float HalfWidth;
        public readonly float RoadHeight;
        public readonly int ClassCode;
        public readonly float ApproachLength;
        public RoadEdgeSample(Vector2 pos, Vector2 dir, float halfWidth, float roadHeight, int classCode, float approachLength)
        {
            Pos = pos; Dir = dir; HalfWidth = halfWidth; RoadHeight = roadHeight; ClassCode = classCode; ApproachLength = approachLength;
        }
    }

    internal static Result Build(Node3D parent, VancouverMap map, IReadOnlyList<VancouverMap.RepairBay> repairBays)
    {
        var result = new Result();
        if (parent == null || map == null)
            return result;

        var material = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://assets/shader/vancouver_street_detail.gdshader")
        };
        material.SetShaderParameter("atmosphere", 0);
        result.Material = material;
        result.MaterialCount = 1;

        List<Vector2> intersections = new(map.Intersections.Count);
        for (int i = 0; i < map.Intersections.Count; i++)
        {
            int node = map.Intersections[i];
            if (node >= 0 && node < map.Nodes.Count)
            {
                Vector3 n = map.Nodes[node];
                intersections.Add(new Vector2(n.X, n.Z));
            }
        }

        // --- Curbs ---
        var curbSt = new SurfaceTool();
        curbSt.Begin(Mesh.PrimitiveType.Triangles);
        int curbTris = 0;

        for (int r = 0; r < map.Roads.Count; r++)
        {
            VancouverMap.Road road = map.Roads[r];
            if (road.Points == null || road.Points.Length < 2) continue;
            int count = road.Points.Length;
            float half = road.Width * 0.5f;
            int classCode = ClassCode(road.Class);
            float roadY = RoadHeightForClass(classCode);
            Vector2[] normals = ComputeNormals(road.Points);

            for (int i = 0; i + 1 < count; i++)
            {
                Vector2 a = road.Points[i];
                Vector2 b = road.Points[i + 1];
                Vector2 seg = b - a;
                float segLen = seg.Length();
                if (segLen < 1.5f) continue;
                Vector2 dir = seg / segLen;

                // Clip segment against intersection exclusion zones.
                float t0 = 0f;
                float t1 = segLen;
                float clearance = half + 4.6f;
                for (int j = 0; j < intersections.Count; j++)
                {
                    ClipSegmentAgainstCircle(a, dir, segLen, intersections[j], clearance, ref t0, ref t1);
                    if (t1 - t0 < 1.0f) break;
                }
                if (t1 - t0 < 3.5f) continue;

                // Extra trim at actual road endpoints that touch an intersection.
                float endTrim = half + 1.6f;
                if (IsNearAnyIntersection(a, intersections, half + 2.0f)) t0 = Mathf.Max(t0, endTrim);
                if (IsNearAnyIntersection(b, intersections, half + 2.0f)) t1 = Mathf.Min(t1, segLen - endTrim);
                if (t1 - t0 < 3.5f) continue;

                // Subdivide long clipped runs so we can skip repair-bay spans cleanly.
                float run = t1 - t0;
                int steps = Mathf.Clamp(Mathf.CeilToInt(run / 12.0f), 1, 10);
                float step = run / steps;
                for (int s = 0; s < steps; s++)
                {
                    float sa = t0 + s * step;
                    float sb = sa + step;
                    if (sb - sa < 3.2f) continue;
                    Vector2 pa = a + dir * sa;
                    Vector2 pb = a + dir * sb;
                    Vector2 mid = (pa + pb) * 0.5f;
                    if (IsNearRepairBay(mid, repairBays, 15.5f))
                    {
                        result.RepairBayGapSkips++;
                        continue;
                    }

                    Vector2 na = LerpNormal(normals, i, i + 1, sa / segLen);
                    Vector2 nb = LerpNormal(normals, i, i + 1, sb / segLen);

                    // Alternate restrained accent on major roads by block segment index.
                    bool major = classCode <= 2;
                    bool accent = major && (((i * 7 + s + r) % 6) == 0);

                    // Both sides.
                    curbTris += EmitCurbStrip(curbSt, pa, pb, na, nb, half, roadY, classCode, accent, +1);
                    curbTris += EmitCurbStrip(curbSt, pa, pb, na, nb, half, roadY, classCode, accent, -1);
                }
            }
        }

        // --- Crosswalks ---
        var crossSt = new SurfaceTool();
        crossSt.Begin(Mesh.PrimitiveType.Triangles);
        int crossTris = 0;
        int crossIntersections = 0;
        int crossBars = 0;

        for (int ii = 0; ii < map.Intersections.Count; ii++)
        {
            int node = map.Intersections[ii];
            if (node < 0 || node >= map.Nodes.Count) continue;
            Vector2 center = new(map.Nodes[node].X, map.Nodes[node].Z);
            if (IsNearRepairBay(center, repairBays, 18.0f))
            {
                result.SkippedIntersections++;
                continue;
            }

            // Collect approaches: road endpoints near this intersection.
            List<RoadEdgeSample> approaches = new(6);
            for (int ri = 0; ri < map.Roads.Count; ri++)
            {
                VancouverMap.Road road = map.Roads[ri];
                if (road.Points == null || road.Points.Length < 2) continue;
                int last = road.Points.Length - 1;
                TryAddApproach(approaches, road, 0, 1, center);
                TryAddApproach(approaches, road, last, last - 1, center);
            }
            if (approaches.Count == 0)
            {
                result.SkippedIntersections++;
                continue;
            }

            // Dedupe by direction angle.
            List<RoadEdgeSample> unique = new(approaches.Count);
            for (int a = 0; a < approaches.Count; a++)
            {
                float ang = Mathf.Atan2(approaches[a].Dir.Y, approaches[a].Dir.X);
                bool dup = false;
                for (int u = 0; u < unique.Count; u++)
                {
                    float angU = Mathf.Atan2(unique[u].Dir.Y, unique[u].Dir.X);
                    if (Mathf.Abs(Mathf.AngleDifference(angU, ang)) < 0.35f)
                    {
                        dup = true;
                        break;
                    }
                }
                if (dup) continue;
                unique.Add(approaches[a]);
            }

            // Skip degenerate/chaotic junctions.
            if (unique.Count < 2)
            {
                result.SkippedIntersections++;
                continue;
            }

            int useCount = Mathf.Min(2, unique.Count);
            bool placedAny = false;
            float maxHalf = 0f;
            for (int a = 0; a < unique.Count; a++) maxHalf = Mathf.Max(maxHalf, unique[a].HalfWidth);

            for (int a = 0; a < useCount; a++)
            {
                RoadEdgeSample ap = unique[a];
                float setback = maxHalf + 2.4f;
                if (ap.ApproachLength < setback + 7.0f)
                    continue;

                Vector2 crossCenter = center + ap.Dir * setback;
                if (IsNearRepairBay(crossCenter, repairBays, 16.0f))
                    continue;
                if (IsNearOtherIntersection(crossCenter, intersections, ii, maxHalf + 1.8f))
                    continue;

                int bars = 3;
                float barLen = Mathf.Clamp(ap.HalfWidth * 1.3f, 2.2f, ap.HalfWidth * 1.75f);
                float barWidth = 0.58f;
                float gap = 0.56f;
                float total = bars * barWidth + (bars - 1) * gap;
                float start = -total * 0.5f + barWidth * 0.5f;
                Vector2 perp = new(-ap.Dir.Y, ap.Dir.X); // across road
                float y = Mathf.Max(0.098f, ap.RoadHeight + 0.006f);

                bool placed = false;
                for (int b = 0; b < bars; b++)
                {
                    float o = start + b * (barWidth + gap);
                    // Stack the transverse bars along the traffic direction so
                    // they read as a ladder crosswalk instead of three nearly
                    // overlapping full-width stop lines.
                    Vector2 bc = crossCenter + ap.Dir * o;
                    if (IsNearRepairBay(bc, repairBays, 14.5f))
                        continue;
                    float halfBarLen = Mathf.Min(barLen * 0.5f, ap.HalfWidth - 0.45f);
                    if (halfBarLen < 0.8f) continue;
                    EmitCrosswalkBar(crossSt, bc, ap.Dir, perp, halfBarLen, barWidth * 0.5f, y, ap.ClassCode, b);
                    crossTris += 2;
                    crossBars++;
                    placed = true;
                }
                if (placed) placedAny = true;
            }

            if (placedAny) crossIntersections++;
            else result.SkippedIntersections++;
        }

        // Commit meshes.
        if (curbTris > 0)
        {
            curbSt.Index();
            ArrayMesh curbMesh = curbSt.Commit();
            curbMesh.ResourceName = "VancouverStreetCurbs";
            var mi = new MeshInstance3D
            {
                Name = "VancouverStreetCurbs",
                Mesh = curbMesh,
                MaterialOverride = material,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            parent.AddChild(mi);
            result.NodeNames.Add(mi.Name);
            result.MeshCount++;
            result.DrawCalls++;
        }

        if (crossTris > 0)
        {
            crossSt.Index();
            ArrayMesh crossMesh = crossSt.Commit();
            crossMesh.ResourceName = "VancouverStreetCrosswalks";
            var mi = new MeshInstance3D
            {
                Name = "VancouverStreetCrosswalks",
                Mesh = crossMesh,
                MaterialOverride = material,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            parent.AddChild(mi);
            result.NodeNames.Add(mi.Name);
            result.MeshCount++;
            result.DrawCalls++;
        }

        result.CurbTriangleCount = curbTris;
        result.CrosswalkTriangleCount = crossTris;
        result.CrosswalkIntersectionCount = crossIntersections;
        result.CrosswalkBarCount = crossBars;
        return result;
    }

    internal static void ApplyAtmosphere(ShaderMaterial material, int atmosphere)
    {
        material?.SetShaderParameter("atmosphere", atmosphere);
    }

    private static int ClassCode(string cls) => cls switch
    {
        "trunk" => 0, "primary" => 1, "secondary" => 2, "tertiary" => 3, "residential" => 4, _ => 5,
    };

    private static float RoadHeightForClass(int classCode) => 0.089f + (5 - classCode) * 0.0016f;

    private static Vector2[] ComputeNormals(Vector2[] p)
    {
        int count = p.Length;
        Vector2[] normals = new Vector2[count];
        for (int i = 0; i < count; i++)
        {
            Vector2 prev = i > 0 ? (p[i] - p[i - 1]).Normalized() : Vector2.Zero;
            Vector2 next = i + 1 < count ? (p[i + 1] - p[i]).Normalized() : Vector2.Zero;
            Vector2 n0 = prev == Vector2.Zero ? new Vector2(next.Y, -next.X) : new Vector2(prev.Y, -prev.X);
            Vector2 n1 = next == Vector2.Zero ? n0 : new Vector2(next.Y, -next.X);
            Vector2 miter = n0 + n1;
            if (miter.LengthSquared() < 0.01f) miter = n1;
            miter = miter.Normalized();
            float scale = 1f / Mathf.Max(0.40f, miter.Dot(n0));
            normals[i] = miter * scale;
        }
        return normals;
    }

    private static Vector2 LerpNormal(Vector2[] normals, int i0, int i1, float t)
    {
        // Keep normals stable along a segment; use endpoint normals with slight lerp for smoothness.
        Vector2 n = normals[i0].Lerp(normals[i1], Mathf.Clamp(t, 0f, 1f));
        if (n.LengthSquared() < 0.0001f) n = normals[i0];
        return n.Normalized();
    }

    private static bool IsNearAnyIntersection(Vector2 point, List<Vector2> intersections, float radius)
    {
        float r2 = radius * radius;
        for (int i = 0; i < intersections.Count; i++)
        {
            if (point.DistanceSquaredTo(intersections[i]) <= r2) return true;
        }
        return false;
    }

    private static bool IsNearOtherIntersection(Vector2 point, List<Vector2> intersections, int skipIndex, float radius)
    {
        float r2 = radius * radius;
        for (int i = 0; i < intersections.Count; i++)
        {
            if (i == skipIndex) continue;
            if (point.DistanceSquaredTo(intersections[i]) <= r2) return true;
        }
        return false;
    }

    private static void ClipSegmentAgainstCircle(Vector2 a, Vector2 dir, float segLen, Vector2 center, float radius, ref float t0, ref float t1)
    {
        // Find intersection of segment (a + dir*t, t in [0,segLen]) with circle.
        Vector2 oc = a - center;
        float b = 2f * oc.Dot(dir);
        float c = oc.Dot(oc) - radius * radius;
        float disc = b * b - 4f * c;
        if (disc < 0f) return;
        float sqrt = Mathf.Sqrt(disc);
        float ta = (-b - sqrt) * 0.5f;
        float tb = (-b + sqrt) * 0.5f;
        float enter = Mathf.Min(ta, tb);
        float exit = Mathf.Max(ta, tb);
        // Overlap of [t0,t1] with [enter,exit] means "inside circle" -> remove it.
        if (exit < t0 || enter > t1) return;
        // If the circle covers the middle, we keep the larger remaining side.
        bool cutsStart = enter <= t0 && exit >= t0;
        bool cutsEnd = enter <= t1 && exit >= t1;
        if (cutsStart && cutsEnd)
        {
            // Fully inside.
            t0 = 1f; t1 = 0f;
            return;
        }
        if (enter > t0 && exit < t1)
        {
            // Circle punches a hole in the middle: keep the longer side.
            float leftLen = enter - t0;
            float rightLen = t1 - exit;
            if (leftLen >= rightLen) t1 = enter;
            else t0 = exit;
            return;
        }
        if (cutsStart)
        {
            t0 = Mathf.Max(t0, exit);
        }
        else if (cutsEnd)
        {
            t1 = Mathf.Min(t1, enter);
        }
    }

    private static bool IsNearRepairBay(Vector2 point, IReadOnlyList<VancouverMap.RepairBay> repairBays, float radius)
    {
        if (repairBays == null) return false;
        float r2 = radius * radius;
        for (int i = 0; i < repairBays.Count; i++)
        {
            if (point.DistanceSquaredTo(repairBays[i].Position) <= r2)
                return true;
        }
        return false;
    }

    private static void TryAddApproach(List<RoadEdgeSample> approaches, VancouverMap.Road road, int endIndex, int nextIndex, Vector2 center)
    {
        Vector2 end = road.Points[endIndex];
        if (end.DistanceSquaredTo(center) > 5.0f * 5.0f) return;
        Vector2 next = road.Points[nextIndex];
        Vector2 dir = next - end; // away from intersection
        float len = dir.Length();
        if (len < 2.0f) return;
        dir /= len;
        approaches.Add(new RoadEdgeSample(end, dir, road.Width * 0.5f, RoadHeightForClass(ClassCode(road.Class)), ClassCode(road.Class), len));
    }


    private static int EmitCurbStrip(SurfaceTool st, Vector2 pa, Vector2 pb, Vector2 na, Vector2 nb, float half, float roadY,
        int classCode, bool accent, int sideSign)
    {
        // sideSign: +1 uses +normal (right side in map convention), -1 uses -normal.
        float gap = 0.04f;
        float curbWidth = 0.18f;
        float topY = 0.16f;
        float bottomY = Mathf.Max(0.055f, roadY - 0.035f);

        Vector2 innerA = pa + na * (sideSign * (half + gap));
        Vector2 innerB = pb + nb * (sideSign * (half + gap));
        Vector2 outerA = pa + na * (sideSign * (half + gap + curbWidth));
        Vector2 outerB = pb + nb * (sideSign * (half + gap + curbWidth));

        // Slight inset to avoid z-fighting spikes at very sharp miters.
        if (innerA.DistanceSquaredTo(outerA) < 0.001f || innerB.DistanceSquaredTo(outerB) < 0.001f)
            return 0;

        Color topColor = CurbTopColor(classCode, accent, sideSign);
        Color faceColor = CurbFaceColor(classCode, accent);
        Color gutterColor = topColor * 0.72f;
        gutterColor.A = 1f;

        Vector3 ia = new(innerA.X, topY, innerA.Y);
        Vector3 ib = new(innerB.X, topY, innerB.Y);
        Vector3 oa = new(outerA.X, topY, outerA.Y);
        Vector3 ob = new(outerB.X, topY, outerB.Y);
        Vector3 oaBtm = new(outerA.X, bottomY, outerA.Y);
        Vector3 obBtm = new(outerB.X, bottomY, outerB.Y);
        Vector3 iaBtm = new(innerA.X, bottomY, innerA.Y);
        Vector3 ibBtm = new(innerB.X, bottomY, innerB.Y);

        // Top face (up).
        AddQuad(st, ia, ib, ob, oa, Vector3.Up, gutterColor, gutterColor, topColor, topColor);

        // Outer vertical face (away from road).
        Vector3 outward = new(sideSign * na.X, 0f, sideSign * na.Y);
        if (outward.LengthSquared() < 0.0001f) outward = new(sideSign * nb.X, 0f, sideSign * nb.Y);
        outward = outward.Normalized();
        AddQuad(st, oa, ob, obBtm, oaBtm, outward, topColor, topColor, faceColor, faceColor);

        return 4;
    }

    private static void EmitCrosswalkBar(SurfaceTool st, Vector2 center, Vector2 along, Vector2 across, float halfLen, float halfBarWidth, float y,
        int classCode, int barIndex)
    {
        // Rectangle: long across road (across), short along road (along).
        Vector2 p0 = center - across * halfLen - along * halfBarWidth;
        Vector2 p1 = center + across * halfLen - along * halfBarWidth;
        Vector2 p2 = center + across * halfLen + along * halfBarWidth;
        Vector2 p3 = center - across * halfLen + along * halfBarWidth;

        float wear = (barIndex % 2 == 0) ? 1.0f : 0.92f;
        Color c = classCode <= 2 ? new Color(0.68f * wear, 0.69f * wear, 0.70f * wear, 1f)
            : new Color(0.63f * wear, 0.64f * wear, 0.65f * wear, 1f);
        // Slight worn variation.
        if (barIndex == 1 || barIndex == 2)
            c = new Color(c.R * 0.96f, c.G * 0.96f, c.B * 0.97f, 1f);

        Vector3 v0 = new(p0.X, y, p0.Y);
        Vector3 v1 = new(p1.X, y, p1.Y);
        Vector3 v2 = new(p2.X, y, p2.Y);
        Vector3 v3 = new(p3.X, y, p3.Y);
        AddQuad(st, v0, v1, v2, v3, Vector3.Up, c, c, c, c);
    }

    private static void AddQuad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal,
        Color ca, Color cb, Color cc, Color cd)
    {
        st.SetNormal(normal); st.SetColor(ca); st.AddVertex(a);
        st.SetNormal(normal); st.SetColor(cb); st.AddVertex(b);
        st.SetNormal(normal); st.SetColor(cc); st.AddVertex(c);

        st.SetNormal(normal); st.SetColor(ca); st.AddVertex(a);
        st.SetNormal(normal); st.SetColor(cc); st.AddVertex(c);
        st.SetNormal(normal); st.SetColor(cd); st.AddVertex(d);
    }

    private static Color CurbTopColor(int classCode, bool accent, int sideSign)
    {
        if (accent)
        {
            // Restrained cyan/magenta painted segments on major roads only.
            return sideSign > 0
                ? new Color(0.20f, 0.62f, 0.72f, 1f)
                : new Color(0.68f, 0.24f, 0.44f, 1f);
        }

        return classCode switch
        {
            0 => new Color(0.34f, 0.35f, 0.38f, 1f), // trunk: charcoal
            1 => new Color(0.36f, 0.37f, 0.40f, 1f), // primary
            2 => new Color(0.40f, 0.40f, 0.42f, 1f), // secondary
            3 => new Color(0.46f, 0.45f, 0.43f, 1f), // tertiary
            _ => new Color(0.50f, 0.49f, 0.46f, 1f), // residential/service: quiet concrete
        };
    }

    private static Color CurbFaceColor(int classCode, bool accent)
    {
        if (accent)
            return new Color(0.18f, 0.20f, 0.24f, 1f);
        return classCode switch
        {
            0 => new Color(0.20f, 0.21f, 0.24f, 1f),
            1 => new Color(0.22f, 0.23f, 0.26f, 1f),
            2 => new Color(0.24f, 0.25f, 0.27f, 1f),
            3 => new Color(0.30f, 0.30f, 0.30f, 1f),
            _ => new Color(0.34f, 0.33f, 0.31f, 1f),
        };
    }
}
