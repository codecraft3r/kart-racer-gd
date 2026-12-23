using Godot;

/// <summary>
/// Iconic streamlined 1930s bay airship for the dusk skyline: a faceted
/// ellipsoid hull in rose and plum fabric panels, gold flank striping, four
/// swept tail fins, twin engine pods with propellers, a gondola and a cream
/// starbolt. One unshaded vertex-colour surface; the caller supplies the
/// double-sided material. Local X is the long axis (22 m), Y up, origin centred.
/// </summary>
internal static class BayAirship
{
    private const int Sides = 10;

    // Hull stations from nose (-X) to tail (+X): (x, radius). Tips close the caps.
    private static readonly (float X, float R)[] Stations =
    {
        (-10.9f, 0.15f),
        (-10.2f, 1.05f),
        (-9.0f, 1.80f),
        (-7.2f, 2.25f),
        (-4.8f, 2.45f),
        (-1.6f, 2.50f),
        (1.8f, 2.42f),
        (4.8f, 2.18f),
        (7.4f, 1.75f),
        (9.4f, 1.15f),
        (10.5f, 0.55f),
        (10.9f, 0.12f)
    };

    private static readonly Color Ink = new(0.10f, 0.05f, 0.16f);
    private static readonly Color Plum = new(0.30f, 0.11f, 0.30f);
    private static readonly Color Magenta = new(0.72f, 0.20f, 0.44f);
    private static readonly Color Pink = new(0.92f, 0.38f, 0.58f);
    private static readonly Color Rose = new(1.0f, 0.58f, 0.70f);
    private static readonly Color Gold = new(1.0f, 0.78f, 0.30f);
    private static readonly Color GoldDim = new(0.76f, 0.48f, 0.15f);
    private static readonly Color Cream = new(1.0f, 0.93f, 0.74f);
    private static readonly Color CreamDim = new(0.85f, 0.72f, 0.48f);
    private static readonly Color Cabin = new(0.18f, 0.10f, 0.22f);
    private static readonly Color CabinDark = new(0.09f, 0.05f, 0.14f);
    private static readonly Color CabinLit = new(0.38f, 0.18f, 0.34f);
    private static readonly Color Window = new(1.0f, 0.80f, 0.42f);

    private const string ShaderPath = "res://assets/shader/bay_airship.gdshader";

    private static ShaderMaterial _material;
    private static bool _motionSet;
    private static bool _reducedMotion;

    // Propeller vertices carry their hub in CUSTOM0.xyz and a phase in .w so
    // the shader can spin each blade pair without extra surfaces or nodes.
    private static bool _tagPropeller;
    private static Color _propellerTag;

    /// <summary>
    /// Shared hover/roll/propeller material. The old unshaded signal material
    /// still renders the same silhouette and colours when used instead.
    /// </summary>
    internal static ShaderMaterial SharedMaterial => EnsureMaterial();

    /// <summary>Reduced-motion hook; safe to call before the material exists.</summary>
    internal static void SetMotion(bool reduced)
    {
        _motionSet = true;
        _reducedMotion = reduced;
        _material?.SetShaderParameter("motion", reduced ? 0f : 1f);
    }

    private static ShaderMaterial EnsureMaterial()
    {
        if (_material != null)
            return _material;
        bool reduced = _motionSet ? _reducedMotion : AccessibilitySettings.ReducedMotion;
        _material = new ShaderMaterial { Shader = GD.Load<Shader>(ShaderPath) };
        _material.SetShaderParameter("motion", reduced ? 0f : 1f);
        return _material;
    }

    /// <summary>
    /// Builds the airship as a single vertex-coloured triangle surface. No
    /// material or normals are authored; UV.x marks propeller vertices and
    /// CUSTOM0 carries their hub and phase for <see cref="SharedMaterial"/>.
    /// The unshaded, double-sided signal material remains a static fallback.
    /// </summary>
    internal static ArrayMesh Build()
    {
        using var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        // CUSTOM0 tags propeller vertices (hub + phase) for the motion shader.
        st.SetCustomFormat(0, SurfaceTool.CustomFormat.RgbaFloat);

        AddHull(st);
        AddFlankStripe(st, 0.075f, Gold, GoldDim, 0.0f);
        AddFlankStripe(st, 0.028f, Cream, CreamDim, 0.16f);
        AddFins(st);
        AddEngines(st);
        AddGondola(st);
        AddStarbolt(st, 1);
        AddStarbolt(st, -1);

        return st.Commit();
    }

    private static void AddHull(SurfaceTool st)
    {
        for (int s = 0; s < Stations.Length - 1; s++)
        {
            (float x0, float r0) = Stations[s];
            (float x1, float r1) = Stations[s + 1];
            for (int i = 0; i < Sides; i++)
            {
                int j = (i + 1) % Sides;
                float a0 = Mathf.Tau * i / Sides;
                float a1 = Mathf.Tau * j / Sides;
                Quad(st,
                    Ring(x0, r0, a0), Ring(x0, r0, a1),
                    Ring(x1, r1, a1), Ring(x1, r1, a0),
                    HullColor(a0, x0, i), HullColor(a1, x0, j),
                    HullColor(a1, x1, j), HullColor(a0, x1, i));
            }
        }

        // Nose and tail caps keep the faceted silhouette closed.
        (float noseX, float noseR) = Stations[0];
        (float tailX, float tailR) = Stations[Stations.Length - 1];
        Vector3 noseTip = new(noseX - 0.10f, 0f, 0f);
        Vector3 tailTip = new(tailX + 0.10f, 0f, 0f);
        for (int i = 0; i < Sides; i++)
        {
            int j = (i + 1) % Sides;
            float a0 = Mathf.Tau * i / Sides;
            float a1 = Mathf.Tau * j / Sides;
            Tri(st, noseTip, Ring(noseX, noseR, a1), Ring(noseX, noseR, a0),
                Rose, HullColor(a1, noseX, j), HullColor(a0, noseX, i));
            Tri(st, tailTip, Ring(tailX, tailR, a0), Ring(tailX, tailR, a1),
                Plum, HullColor(a0, tailX, i), HullColor(a1, tailX, j));
        }
    }

    // Gold and cream stripes wrap the hull just proud of the fabric.
    private static void AddFlankStripe(SurfaceTool st, float halfWidth, Color edge,
        Color core, float equatorOffset)
    {
        const float lift = 0.03f;
        for (int side = -1; side <= 1; side += 2)
        {
            float center = side * (Mathf.Pi * 0.5f - equatorOffset);
            float a0 = center - halfWidth;
            float a1 = center + halfWidth;
            Color c0 = side > 0 ? edge : core;
            Color c1 = side > 0 ? core : edge;
            for (int s = 0; s < Stations.Length - 1; s++)
            {
                (float x0, float r0) = Stations[s];
                (float x1, float r1) = Stations[s + 1];
                Quad(st,
                    Ring(x0, r0 + lift, a0), Ring(x0, r0 + lift, a1),
                    Ring(x1, r1 + lift, a1), Ring(x1, r1 + lift, a0),
                    c0, c1, c1, c0);
            }
        }
    }

    private static void AddFins(SurfaceTool st)
    {
        AddFin(st, new Vector3(7.40f, 1.72f, 0f), new Vector3(10.25f, 0.74f, 0f),
            new Vector3(9.70f, 2.96f, 0f), new Vector3(7.30f, 2.96f, 0f),
            new Vector3(0f, -0.18f, 0f));
        AddFin(st, new Vector3(7.40f, -1.72f, 0f), new Vector3(10.25f, -0.74f, 0f),
            new Vector3(9.70f, -2.96f, 0f), new Vector3(7.30f, -2.96f, 0f),
            new Vector3(0f, 0.18f, 0f));
        AddFin(st, new Vector3(7.40f, 0f, 1.72f), new Vector3(10.25f, 0f, 0.74f),
            new Vector3(9.70f, 0f, 2.96f), new Vector3(7.30f, 0f, 2.96f),
            new Vector3(0f, 0f, -0.18f));
        AddFin(st, new Vector3(7.40f, 0f, -1.72f), new Vector3(10.25f, 0f, -0.74f),
            new Vector3(9.70f, 0f, -2.96f), new Vector3(7.30f, 0f, -2.96f),
            new Vector3(0f, 0f, 0.18f));
    }

    private static void AddFin(SurfaceTool st, Vector3 rootLead, Vector3 rootTrail,
        Vector3 tipTrail, Vector3 tipLead, Vector3 inward)
    {
        Quad(st, rootLead, rootTrail, tipTrail, tipLead, Magenta, Pink, Pink, Rose);
        Quad(st, tipLead, tipTrail, tipTrail + inward, tipLead + inward,
            Cream, Gold, GoldDim, CreamDim);
    }

    private static void AddEngines(SurfaceTool st)
    {
        for (int side = -1; side <= 1; side += 2)
        {
            float z0 = side * 2.10f;
            float z1 = side * 2.86f;
            const float yc = -0.92f;
            const float xa = 1.25f;
            const float xb = 2.95f;
            const float rootHalfY = 0.30f;
            const float tipHalfY = 0.17f;
            float tipXa = xa + 0.26f;
            float tipXb = xb - 0.26f;

            Vector3 rBL = new(xa, yc - rootHalfY, z0);
            Vector3 rBR = new(xb, yc - rootHalfY, z0);
            Vector3 rTR = new(xb, yc + rootHalfY, z0);
            Vector3 rTL = new(xa, yc + rootHalfY, z0);
            Vector3 oBL = new(tipXa, yc - tipHalfY, z1);
            Vector3 oBR = new(tipXb, yc - tipHalfY, z1);
            Vector3 oTR = new(tipXb, yc + tipHalfY, z1);
            Vector3 oTL = new(tipXa, yc + tipHalfY, z1);

            Quad(st, rBL, rBR, oBR, oBL, CabinDark, Cabin, Cabin, CabinDark);
            Quad(st, rTL, rTR, oTR, oTL, CabinLit, Cabin, Cabin, CabinLit);
            Quad(st, rBL, rTL, oTL, oBL, Cabin, CabinLit, Cabin, CabinDark);
            Quad(st, rBR, rTR, oTR, oBR, Cabin, CabinLit, Cabin, CabinDark);
            Quad(st, oBL, oBR, oTR, oTL, Gold, Gold, GoldDim, GoldDim);

            AddPropeller(st, new Vector3((xa + xb) * 0.5f, yc, z1 + side * 0.02f));
        }
    }

    private static void AddPropeller(SurfaceTool st, Vector3 hub)
    {
        // Tag every blade vertex with its hub so the shader can spin the pair
        // around Z in place. The two props run slightly out of phase.
        _tagPropeller = true;
        _propellerTag = new Color(hub.X, hub.Y, hub.Z, hub.Z > 0f ? 0f : 1.7f);

        // Two crossed blades in the plane facing outward along Z.
        Quad(st, hub + new Vector3(-0.05f, -0.52f, 0f), hub + new Vector3(0.05f, -0.52f, 0f),
            hub + new Vector3(0.05f, 0.52f, 0f), hub + new Vector3(-0.05f, 0.52f, 0f),
            CreamDim, CabinDark, Gold, Cream);
        Quad(st, hub + new Vector3(-0.52f, -0.05f, 0f), hub + new Vector3(0.52f, -0.05f, 0f),
            hub + new Vector3(0.52f, 0.05f, 0f), hub + new Vector3(-0.52f, 0.05f, 0f),
            CreamDim, CabinDark, Gold, Cream);

        _tagPropeller = false;
        _propellerTag = default;
    }

    private static void AddGondola(SurfaceTool st)
    {
        (float X, float Top, float Bottom, float HalfW)[] sections =
        {
            (-5.90f, -2.28f, -2.48f, 0.10f),
            (-4.90f, -2.16f, -2.92f, 0.52f),
            (-0.90f, -2.28f, -2.98f, 0.46f)
        };

        for (int s = 0; s < sections.Length - 1; s++)
        {
            (float xa, float ta, float ba, float wa) = sections[s];
            (float xb, float tb, float bb, float wb) = sections[s + 1];
            Vector3 aTL = new(xa, ta, -wa), aTR = new(xa, ta, wa);
            Vector3 aBR = new(xa, ba, wa), aBL = new(xa, ba, -wa);
            Vector3 bTL = new(xb, tb, -wb), bTR = new(xb, tb, wb);
            Vector3 bBR = new(xb, bb, wb), bBL = new(xb, bb, -wb);
            Quad(st, aTL, aTR, bTR, bTL, CabinLit, CabinLit, Cabin, Cabin);
            Quad(st, aBL, aBR, bBR, bBL, CabinDark, CabinDark, Cabin, Cabin);
            Quad(st, aTL, aBL, bBL, bTL, Cabin, CabinDark, CabinDark, Cabin);
            Quad(st, aTR, aBR, bBR, bTR, Cabin, CabinDark, CabinDark, Cabin);
        }

        (float fx, float ft, float fb, float fw) = sections[0];
        (float rx, float rt, float rb, float rw) = sections[sections.Length - 1];
        Quad(st, new Vector3(fx, ft, -fw), new Vector3(fx, ft, fw),
            new Vector3(fx, fb, fw), new Vector3(fx, fb, -fw),
            CabinLit, CabinLit, CabinDark, CabinDark);
        Quad(st, new Vector3(rx, rt, -rw), new Vector3(rx, rt, rw),
            new Vector3(rx, rb, rw), new Vector3(rx, rb, -rw),
            Cabin, Cabin, CabinDark, CabinDark);

        // Lit windows and a gold sill on both flanks.
        for (int side = -1; side <= 1; side += 2)
        {
            float z = side * 0.545f;
            for (int w = 0; w < 3; w++)
            {
                float x0 = -4.42f + w * 0.92f;
                float x1 = x0 + 0.58f;
                Quad(st, new Vector3(x0, -2.57f, z), new Vector3(x0, -2.77f, z),
                    new Vector3(x1, -2.77f, z), new Vector3(x1, -2.57f, z),
                    Window, Window, Cream, CreamDim);
            }
            Quad(st, new Vector3(-4.75f, -2.44f, z), new Vector3(-1.15f, -2.44f, z),
                new Vector3(-1.15f, -2.36f, z), new Vector3(-4.75f, -2.36f, z),
                GoldDim, Gold, Gold, GoldDim);
        }
    }

    private static void AddStarbolt(SurfaceTool st, int side)
    {
        const float cx = 0.85f;
        const float cy = 0.18f;
        float z = side * 2.56f;
        for (int i = 0; i < 8; i++)
        {
            float a0 = Mathf.Tau * i / 8f;
            float a1 = Mathf.Tau * (i + 1) / 8f;
            float r0 = (i & 1) == 0 ? 0.78f : 0.30f;
            float r1 = ((i + 1) & 1) == 0 ? 0.78f : 0.30f;
            Vector3 c = new(cx, cy, z);
            Vector3 p0 = new(cx + Mathf.Cos(a0) * r0, cy + Mathf.Sin(a0) * r0, z);
            Vector3 p1 = new(cx + Mathf.Cos(a1) * r1, cy + Mathf.Sin(a1) * r1, z);
            if (side > 0)
                Tri(st, c, p0, p1, Cream, Cream, CreamDim);
            else
                Tri(st, c, p1, p0, Cream, CreamDim, Cream);
        }
    }

    private static Vector3 Ring(float x, float r, float angle) =>
        new(x, r * Mathf.Cos(angle), r * Mathf.Sin(angle));

    private static Color HullColor(float angle, float x, int segment)
    {
        float t = (Mathf.Cos(angle) + 1f) * 0.5f; // 1 at the top, 0 underneath
        Color c;
        if (t > 0.60f)
            c = Pink.Lerp(Rose, Mathf.InverseLerp(0.60f, 1f, t));
        else if (t > 0.36f)
            c = Magenta.Lerp(Pink, Mathf.InverseLerp(0.36f, 0.60f, t));
        else if (t > 0.14f)
            c = Plum.Lerp(Magenta, Mathf.InverseLerp(0.14f, 0.36f, t));
        else
            c = Ink.Lerp(Plum, Mathf.InverseLerp(0f, 0.14f, t));

        // Dusk falloff: warm nose, shaded tail, faint alternating fabric panels.
        float along = Mathf.Clamp((x + 11f) / 22f, 0f, 1f);
        c = c.Lerp(Cream, (1f - Mathf.SmoothStep(0f, 0.28f, along)) * 0.18f);
        c = c.Lerp(Ink, Mathf.SmoothStep(0.62f, 1f, along) * 0.30f);
        if ((segment & 1) == 1)
            c = c.Darkened(0.06f);
        return c;
    }

    private static void Quad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
        Color ca, Color cb, Color cc, Color cd)
    {
        TaggedVertex(st, a, ca);
        TaggedVertex(st, b, cb);
        TaggedVertex(st, c, cc);
        TaggedVertex(st, a, ca);
        TaggedVertex(st, c, cc);
        TaggedVertex(st, d, cd);
    }

    private static void Tri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c,
        Color ca, Color cb, Color cc)
    {
        TaggedVertex(st, a, ca);
        TaggedVertex(st, b, cb);
        TaggedVertex(st, c, cc);
    }

    private static void TaggedVertex(SurfaceTool st, Vector3 point, Color color)
    {
        st.SetUV(new Vector2(_tagPropeller ? 1f : 0f, 0f));
        st.SetCustom(0, _propellerTag);
        st.SetColor(color);
        st.AddVertex(point);
    }
}
