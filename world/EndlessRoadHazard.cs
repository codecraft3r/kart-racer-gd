using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Burnout Paradise-style road hazards: oil slicks, fire strips, ramp wedges.
/// Thin, readable shapes — huge payoff if you drift over a slick or hit a ramp.
/// </summary>
public partial class EndlessRoadHazard : Area3D
{
    public enum HazardKind { OilSlick, FireStrip, Ramp }

    [Export] public HazardKind Kind = HazardKind.OilSlick;

    private MeshInstance3D _mesh;
    private Label3D _label;

    // Shared, single-surface, solid vertex-colored meshes (built once per kind).
    private static ArrayMesh _oilMesh;
    private static ArrayMesh _fireMesh;
    private static ArrayMesh _rampMesh;

    public void Configure(HazardKind kind)
    {
        Kind = kind;
        BuildVisual();
    }

    public override void _Ready()
    {
        Monitoring = true;
        SetDeferred(Area3D.PropertyName.Monitorable, false);
        CollisionLayer = 0;
        CollisionMask = 1;
        if (_mesh == null) BuildVisual();
        BodyEntered += OnBodyEntered;
    }

    private void BuildVisual()
    {
        foreach (Node c in GetChildren())
            if (c.Name == "HazardMesh" || c.Name == "HazardCol" || c.Name == "HazardLight" || c.Name == "HazardLabel")
                c.QueueFree();
        Vector3 size;
        Color labelColor;
        float y;
        switch (Kind)
        {
            case HazardKind.FireStrip:
                size = new Vector3(2.2f, 0.08f, 5.0f); labelColor = new Color(1.0f, 0.45f, 0.1f); y = 0.06f; break;
            case HazardKind.Ramp:
                size = new Vector3(2.6f, 0.55f, 4.0f); labelColor = new Color(1.0f, 0.92f, 0.2f); y = 0.28f; break;
            default:
                size = new Vector3(2.4f, 0.06f, 4.5f); labelColor = new Color(0.75f, 0.9f, 1.0f); y = 0.04f; break;
        }
        _mesh = new MeshInstance3D { Name = "HazardMesh", Layers = 2, Mesh = GetMesh(Kind, size), Position = new Vector3(0, y, 0) };
        _mesh.MaterialOverride = HighwayBeacons.SignalMaterial;
        _mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        AddChild(_mesh);
        AddChild(new CollisionShape3D { Name = "HazardCol", Shape = new BoxShape3D { Size = size }, Position = new Vector3(0, y, 0) });
        if (Kind == HazardKind.FireStrip)
            AddChild(new OmniLight3D { Name = "HazardLight", LightCullMask = 4, LightColor = new Color(1.0f, 0.35f, 0.08f), LightEnergy = 0.7f, OmniRange = 5.0f, ShadowEnabled = false, Position = new Vector3(0, 0.7f, 0) });

        string text = Kind switch
        {
            HazardKind.FireStrip => "FIRE",
            HazardKind.Ramp => "JUMP",
            _ => "OIL"
        };
        _label = new Label3D
        {
            Name = "HazardLabel",
            Layers = 2,
            Text = text,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = false,
            FontSize = 14,
            Modulate = labelColor,
            Position = new Vector3(0.0f, Kind == HazardKind.Ramp ? 1.0f : 0.52f, 0.0f)
        };
        AddChild(_label);
    }

    private static ArrayMesh GetMesh(HazardKind kind, Vector3 size)
    {
        switch (kind)
        {
            case HazardKind.FireStrip:
                if (_fireMesh == null) _fireMesh = BuildFireStripMesh(size);
                return _fireMesh;
            case HazardKind.Ramp:
                if (_rampMesh == null) _rampMesh = BuildRampMesh(size);
                return _rampMesh;
            default:
                if (_oilMesh == null) _oilMesh = BuildOilSlickMesh(size);
                return _oilMesh;
        }
    }

    // --- Mesh builders (single-surface, vertex colored) ---

    private static ArrayMesh BuildOilSlickMesh(Vector3 size)
    {
        var v = new List<Vector3>(128);
        var n = new List<Vector3>(128);
        var c = new List<Color>(128);
        float hx = size.X * 0.5f, hy = size.Y * 0.5f, hz = size.Z * 0.5f;

        Color oilDark = new Color(0.08f, 0.07f, 0.13f);
        Color oilPurple = new Color(0.28f, 0.12f, 0.42f);
        Color oilTeal = new Color(0.10f, 0.55f, 0.50f);
        Color oilGreen = new Color(0.25f, 0.55f, 0.18f);
        Color warnYellow = new Color(1.0f, 0.88f, 0.12f);
        Color warnBlack = new Color(0.10f, 0.09f, 0.08f);

        // Base slab (dark oil body).
        AddBox(v, n, c, new Vector3(hx, hy, hz), oilDark, oilDark);

        // Iridescent sheen bands on top surface (slightly raised).
        float top = hy + 0.004f;
        AddQuad(v, n, c,
            new Vector3(-hx * 0.95f, top, -hz * 0.75f), new Vector3(hx * 0.95f, top, -hz * 0.75f),
            new Vector3(hx * 0.95f, top, -hz * 0.35f), new Vector3(-hx * 0.95f, top, -hz * 0.35f), oilPurple);
        AddQuad(v, n, c,
            new Vector3(-hx * 0.95f, top, -hz * 0.35f), new Vector3(hx * 0.95f, top, -hz * 0.35f),
            new Vector3(hx * 0.95f, top, 0.05f), new Vector3(-hx * 0.95f, top, 0.05f), oilTeal);
        AddQuad(v, n, c,
            new Vector3(-hx * 0.95f, top, 0.05f), new Vector3(hx * 0.95f, top, 0.05f),
            new Vector3(hx * 0.95f, top, hz * 0.45f), new Vector3(-hx * 0.95f, top, hz * 0.45f), oilGreen);
        AddQuad(v, n, c,
            new Vector3(-hx * 0.95f, top, hz * 0.45f), new Vector3(hx * 0.95f, top, hz * 0.45f),
            new Vector3(hx * 0.95f, top, hz * 0.78f), new Vector3(-hx * 0.95f, top, hz * 0.78f), oilPurple);

        // Warning border stripes on top (yellow/black arcade hazard marks).
        float bt = hy + 0.008f;
        float bw = hx * 0.18f;
        // Left and right warning rails.
        AddQuad(v, n, c, new Vector3(-hx, bt, -hz), new Vector3(-hx + bw, bt, -hz), new Vector3(-hx + bw, bt, hz), new Vector3(-hx, bt, hz), warnYellow);
        AddQuad(v, n, c, new Vector3(hx - bw, bt, -hz), new Vector3(hx, bt, -hz), new Vector3(hx, bt, hz), new Vector3(hx - bw, bt, hz), warnYellow);
        // Diagonal caution slashes on rails.
        for (int i = 0; i < 4; i++)
        {
            float z0 = -hz + 0.15f + i * (hz * 2f / 4f);
            float z1 = z0 + 0.35f;
            float zMid = (z0 + z1) * 0.5f;
            // left rail slash
            AddQuad(v, n, c,
                new Vector3(-hx + 0.02f, bt + 0.002f, z0), new Vector3(-hx + bw - 0.02f, bt + 0.002f, zMid),
                new Vector3(-hx + bw - 0.02f, bt + 0.002f, z1), new Vector3(-hx + 0.02f, bt + 0.002f, zMid + 0.12f), warnBlack);
            // right rail slash
            AddQuad(v, n, c,
                new Vector3(hx - bw + 0.02f, bt + 0.002f, zMid), new Vector3(hx - 0.02f, bt + 0.002f, z0),
                new Vector3(hx - 0.02f, bt + 0.002f, zMid + 0.12f), new Vector3(hx - bw + 0.02f, bt + 0.002f, z1), warnBlack);
        }

        // Central warning diamond (arcade "slip" mark), aimed along travel.
        float dt = hy + 0.010f;
        float dw = hx * 0.32f;
        float dl = hz * 0.28f;
        AddQuad(v, n, c,
            new Vector3(0f, dt, -dl), new Vector3(dw, dt, 0f),
            new Vector3(0f, dt, dl), new Vector3(-dw, dt, 0f), warnYellow);
        float iw = dw * 0.55f;
        float il = dl * 0.55f;
        AddQuad(v, n, c,
            new Vector3(0f, dt + 0.002f, -il), new Vector3(iw, dt + 0.002f, 0f),
            new Vector3(0f, dt + 0.002f, il), new Vector3(-iw, dt + 0.002f, 0f), oilDark);

        return BuildMesh(v, n, c);
    }

    private static ArrayMesh BuildFireStripMesh(Vector3 size)
    {
        var v = new List<Vector3>(160);
        var n = new List<Vector3>(160);
        var c = new List<Color>(160);
        float hx = size.X * 0.5f, hy = size.Y * 0.5f, hz = size.Z * 0.5f;

        Color ember = new Color(0.35f, 0.08f, 0.02f);
        Color hotRed = new Color(0.95f, 0.18f, 0.03f);
        Color orange = new Color(1.0f, 0.45f, 0.05f);
        Color yellow = new Color(1.0f, 0.86f, 0.18f);
        Color darkBand = new Color(0.18f, 0.05f, 0.02f);

        // Base slab.
        AddBox(v, n, c, new Vector3(hx, hy, hz), ember, darkBand);

        // Flame-like bands on top (alternating hot/cool, zigzag edges suggested by color blocks).
        float top = hy + 0.004f;
        int bands = 6;
        float bandLen = (hz * 2f) / bands;
        for (int i = 0; i < bands; i++)
        {
            float z0 = -hz + i * bandLen;
            float z1 = z0 + bandLen;
            float mid = (z0 + z1) * 0.5f;
            bool hot = (i % 2 == 0);
            Color baseCol = hot ? hotRed : orange;
            Color tipCol = hot ? yellow : orange;

            // Main band.
            AddQuad(v, n, c,
                new Vector3(-hx * 0.92f, top, z0 + 0.03f), new Vector3(hx * 0.92f, top, z0 + 0.03f),
                new Vector3(hx * 0.92f, top, z1 - 0.03f), new Vector3(-hx * 0.92f, top, z1 - 0.03f), baseCol);

            // Flame tongue (diamond/chevron pointing +Z) for legible "fire" read.
            float tw = hx * (hot ? 0.62f : 0.42f);
            float tl = bandLen * 0.38f;
            AddQuad(v, n, c,
                new Vector3(0f, top + 0.003f, mid - tl), new Vector3(tw, top + 0.003f, mid),
                new Vector3(0f, top + 0.003f, mid + tl), new Vector3(-tw, top + 0.003f, mid), tipCol);

            // Hot core.
            float cw = tw * 0.45f;
            float cl = tl * 0.45f;
            AddQuad(v, n, c,
                new Vector3(0f, top + 0.005f, mid - cl), new Vector3(cw, top + 0.005f, mid),
                new Vector3(0f, top + 0.005f, mid + cl), new Vector3(-cw, top + 0.005f, mid), hot ? new Color(1.0f, 0.95f, 0.55f) : yellow);
        }

        // Side warning stripes (readable from low camera angles).
        AddStripedSide(v, n, c, hx, hy, hz, true, warnA: orange, warnB: darkBand);
        AddStripedSide(v, n, c, hx, hy, hz, false, warnA: orange, warnB: darkBand);

        // End caps accent.
        AddQuad(v, n, c,
            new Vector3(-hx, hy + 0.003f, -hz), new Vector3(hx, hy + 0.003f, -hz),
            new Vector3(hx, hy + 0.003f, -hz + 0.18f), new Vector3(-hx, hy + 0.003f, -hz + 0.18f), yellow);
        AddQuad(v, n, c,
            new Vector3(-hx, hy + 0.003f, hz - 0.18f), new Vector3(hx, hy + 0.003f, hz - 0.18f),
            new Vector3(hx, hy + 0.003f, hz), new Vector3(-hx, hy + 0.003f, hz), yellow);

        return BuildMesh(v, n, c);
    }

    private static ArrayMesh BuildRampMesh(Vector3 size)
    {
        var v = new List<Vector3>(160);
        var n = new List<Vector3>(160);
        var c = new List<Color>(160);
        float hx = size.X * 0.5f, hy = size.Y * 0.5f, hz = size.Z * 0.5f;

        Color rampBody = new Color(0.20f, 0.20f, 0.22f);
        Color rampDark = new Color(0.12f, 0.12f, 0.14f);
        Color rampAccent = new Color(0.95f, 0.82f, 0.16f);
        Color chevronWhite = new Color(0.96f, 0.96f, 0.92f);
        Color edgeRed = new Color(0.88f, 0.22f, 0.10f);

        // Wedge ramp: low at -Z, high at +Z (drive up toward +Z).
        // Bottom.
        AddQuad(v, n, c,
            new Vector3(-hx, -hy, -hz), new Vector3(-hx, -hy, hz),
            new Vector3(hx, -hy, hz), new Vector3(hx, -hy, -hz), rampDark);
        // Front face (+Z, tall).
        AddQuad(v, n, c,
            new Vector3(-hx, -hy, hz), new Vector3(hx, -hy, hz),
            new Vector3(hx, hy, hz), new Vector3(-hx, hy, hz), rampBody);
        // Slope/top surface (rises toward +Z).
        AddQuad(v, n, c,
            new Vector3(-hx, -hy, -hz), new Vector3(-hx, hy, hz),
            new Vector3(hx, hy, hz), new Vector3(hx, -hy, -hz), rampBody);
        // Left side.
        AddTri(v, n, c, new Vector3(-hx, -hy, -hz), new Vector3(-hx, -hy, hz), new Vector3(-hx, hy, hz), rampDark);
        // Right side.
        AddTri(v, n, c, new Vector3(hx, -hy, -hz), new Vector3(hx, hy, hz), new Vector3(hx, -hy, hz), rampDark);


        // Chevrons on slope, aimed toward +Z (forward/up the ramp).
        Vector3 slopeN = new Vector3(0f, hz, -hy).Normalized();
        float eps = 0.012f;
        float[] centers = { 0.18f, 0.46f, 0.74f };
        for (int i = 0; i < centers.Length; i++)
        {
            float tC = centers[i];
            Color col = (i == 1) ? chevronWhite : rampAccent;
            AddChevronOnSlope(v, n, c, hx, hy, hz, slopeN, eps, tC, hx * 0.72f, 0.11f, 0.045f, col);
        }

        // Front lip marker (high-contrast launch edge).
        AddQuadOnSlope(v, n, c, hx, hy, hz, slopeN, eps,
            -hx * 0.9f, 0.93f, hx * 0.9f, 0.93f, hx * 0.9f, 0.99f, -hx * 0.9f, 0.99f, edgeRed);

        // Back entry marker.
        AddQuadOnSlope(v, n, c, hx, hy, hz, slopeN, eps,
            -hx * 0.9f, 0.02f, hx * 0.9f, 0.02f, hx * 0.9f, 0.08f, -hx * 0.9f, 0.08f, rampAccent);

        return BuildMesh(v, n, c);
    }

    // --- Geometry helpers ---

    private static void AddBox(List<Vector3> v, List<Vector3> n, List<Color> c, Vector3 half, Color topColor, Color sideColor)
    {
        float hx = half.X, hy = half.Y, hz = half.Z;
        // Top
        AddQuad(v, n, c, new Vector3(-hx, hy, -hz), new Vector3(-hx, hy, hz), new Vector3(hx, hy, hz), new Vector3(hx, hy, -hz), topColor);
        // Bottom
        AddQuad(v, n, c, new Vector3(-hx, -hy, -hz), new Vector3(hx, -hy, -hz), new Vector3(hx, -hy, hz), new Vector3(-hx, -hy, hz), sideColor);
        // Front (+Z)
        AddQuad(v, n, c, new Vector3(-hx, -hy, hz), new Vector3(hx, -hy, hz), new Vector3(hx, hy, hz), new Vector3(-hx, hy, hz), sideColor);
        // Back (-Z)
        AddQuad(v, n, c, new Vector3(hx, -hy, -hz), new Vector3(-hx, -hy, -hz), new Vector3(-hx, hy, -hz), new Vector3(hx, hy, -hz), sideColor);
        // Right (+X)
        AddQuad(v, n, c, new Vector3(hx, -hy, hz), new Vector3(hx, -hy, -hz), new Vector3(hx, hy, -hz), new Vector3(hx, hy, hz), sideColor);
        // Left (-X)
        AddQuad(v, n, c, new Vector3(-hx, -hy, -hz), new Vector3(-hx, -hy, hz), new Vector3(-hx, hy, hz), new Vector3(-hx, hy, -hz), sideColor);
    }

    private static void AddStripedSide(List<Vector3> v, List<Vector3> n, List<Color> c,
        float hx, float hy, float hz, bool rightSide, Color warnA, Color warnB)
    {
        float x = rightSide ? hx + 0.002f : -hx - 0.002f;
        int stripes = 5;
        float bandLen = (hz * 2f) / stripes;
        for (int i = 0; i < stripes; i++)
        {
            float z0 = -hz + i * bandLen;
            float z1 = z0 + bandLen;
            Color col = (i % 2 == 0) ? warnA : warnB;
            if (rightSide)
                AddQuad(v, n, c,
                    new Vector3(x, -hy, z0), new Vector3(x, -hy, z1),
                    new Vector3(x, hy, z1), new Vector3(x, hy, z0), col);
            else
                AddQuad(v, n, c,
                    new Vector3(x, -hy, z1), new Vector3(x, -hy, z0),
                    new Vector3(x, hy, z0), new Vector3(x, hy, z1), col);
        }
    }


    private static void AddChevronOnSlope(List<Vector3> v, List<Vector3> n, List<Color> c,
        float hx, float hy, float hz, Vector3 slopeN, float eps,
        float tCenter, float width, float thickness, float arm, Color color)
    {
        // Chevron pointing toward +Z (larger t). Built as two arms in slope (x,t) space.
        float tTip = tCenter + thickness;
        float tTail = tCenter - thickness;
        float halfW = width * 0.5f;
        float midX = arm * 0.5f;

        // Left arm: outer edge (-halfW,tTail) -> (-midX,tTip) -> (0,tTip-arm*0.3f) -> (-halfW+arm,tTail)
        // Simpler: represent each arm as a quad.
        // Left arm quad
        AddQuadOnSlope(v, n, c, hx, hy, hz, slopeN, eps,
            -halfW, tTail,
            -midX, tTip,
            0f, tTip - arm,
            -halfW + arm, tTail, color);
        // Right arm quad
        AddQuadOnSlope(v, n, c, hx, hy, hz, slopeN, eps,
            halfW - arm, tTail,
            0f, tTip - arm,
            midX, tTip,
            halfW, tTail, color);
    }

    private static void AddQuadOnSlope(List<Vector3> v, List<Vector3> n, List<Color> c,
        float hx, float hy, float hz, Vector3 slopeN, float eps,
        float x0, float t0, float x1, float t1, float x2, float t2, float x3, float t3, Color color)
    {
        // Map slope-space (x,t) to 3D. t=0 at back-bottom (-hz,-hy), t=1 at front-top (+hz,+hy).
        Vector3 p0 = SlopePoint(x0, t0, hy, hz, slopeN, eps);
        Vector3 p1 = SlopePoint(x1, t1, hy, hz, slopeN, eps);
        Vector3 p2 = SlopePoint(x2, t2, hy, hz, slopeN, eps);
        Vector3 p3 = SlopePoint(x3, t3, hy, hz, slopeN, eps);
        // Ensure winding faces outward along slope normal.
        AddQuad(v, n, c, p0, p1, p2, p3, color);
        _ = hx;
    }

    private static Vector3 SlopePoint(float x, float t, float hy, float hz, Vector3 slopeN, float eps)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        Vector3 p = new Vector3(x, -hy + t * 2f * hy, -hz + t * 2f * hz);
        return p + slopeN * eps;
    }

    private static void AddQuad(List<Vector3> v, List<Vector3> n, List<Color> c,
        Vector3 a, Vector3 b, Vector3 d, Vector3 e, Color color)
    {
        // Quad a,b,d,e as two triangles (a,b,d) and (a,d,e)
        AddTri(v, n, c, a, b, d, color);
        AddTri(v, n, c, a, d, e, color);
    }

    private static void AddTri(List<Vector3> v, List<Vector3> n, List<Color> c,
        Vector3 a, Vector3 b, Vector3 d, Color color)
    {
        Vector3 normal = (b - a).Cross(d - a);
        if (normal.LengthSquared() < 0.000001f)
            normal = Vector3.Up;
        else
            normal = normal.Normalized();
        v.Add(a); v.Add(b); v.Add(d);
        n.Add(normal); n.Add(normal); n.Add(normal);
        c.Add(color); c.Add(color); c.Add(color);
    }

    private static ArrayMesh BuildMesh(List<Vector3> v, List<Vector3> n, List<Color> c)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = v.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = n.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = c.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    private void OnBodyEntered(Node body)
    {
        if (body is not Kart kart) return;
        if (Multiplayer.HasMultiplayerPeer() && !Multiplayer.IsServer()) return;
        var mode = EndlessRoadMode.Instance;
        if (mode == null || mode.State != EndlessRoadMode.RunState.Running) return;
        switch (Kind)
        {
            case HazardKind.OilSlick:
                // Oversteer nudge + tiny score for holding drift through it.
                kart.ApplyCentralImpulse(new Vector3((float)GD.RandRange(-1.0, 1.0), 0, 0) * 140.0f);
                mode.AddBonusScore(20);
                break;
            case HazardKind.FireStrip:
                mode.ApplyImpact(Kart.ImpactSeverity.Bump);
                mode.AddBonusScore(10);
                break;
            case HazardKind.Ramp:
                kart.ApplyCentralImpulse(Vector3.Up * 420.0f + kart.GlobalTransform.Basis.Z * 90.0f);
                mode.AddBonusScore(85);
                AudioManager.Instance?.PlayLocal(AudioManager.Cue.CollisionLight, -4.0f, 1.15f);
                break;
        }
    }
}
