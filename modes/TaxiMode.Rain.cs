using Godot;
using System;
using System.Collections.Generic;

public partial class TaxiMode
{
    private Node3D _rainRoot;
    private bool _rainExpressUsed;

    public Vector3 RainGate { get; private set; } = Vector3.Zero;
    public int RainBonus { get; private set; }
    public string RainHint { get; private set; } = string.Empty;

    public Vector3 RainDirection { get; private set; }
    private float _lastRainDepth;
    private int _rainMetres;

    private void SetupRainRoute(FareOffer fare)
    {
        ClearRainRoute();
        if (!RainShift || fare?.Beat != "gold") return;

        // Prefer a long straight near the middle, away from crossings.
        var points = new List<Vector3> { fare.Origin };
        foreach (Vector3 p in fare.Route)
            if (p.DistanceSquaredTo(points[^1]) > .25f) points.Add(p);
        if (points[^1].DistanceSquaredTo(fare.Destination) > .25f) points.Add(fare.Destination);
        float bestScore = float.MaxValue, cumulative = 0;
        for (int i = 1; i < points.Count; i++)
        {
            Vector3 segment = points[i] - points[i - 1];
            float length = segment.Length();
            float middle = cumulative + length * .5f;
            cumulative += length;
            if (length < 22 || middle < 80 || middle > fare.Metres - 80) continue;
            float score = Mathf.Abs(middle - fare.Metres * .5f) - .1f * length;
            if (score >= bestScore) continue;
            bestScore = score;
            RainDirection = segment.Normalized();
            RainGate = (points[i] + points[i - 1]) * .5f + RainDirection.Cross(Vector3.Up) * 1.75f;
        }
        if (RainGate == Vector3.Zero) return;
        _lastRainDepth = (fare.Origin - RainGate).Dot(RainDirection);
        _rainMetres = -1;
        _rainRoot = new Node3D { Name = "RainRoute" };
        AddChild(_rainRoot);
        _rainRoot.GlobalPosition = RainGate;
        _rainRoot.Rotation = new Vector3(0, Mathf.Atan2(RainDirection.X, RainDirection.Z), 0);
        BuildRainVisuals();
    }

    private void BuildRainVisuals()
    {
        void Place(Mesh mesh, float x, float y, float z) => _rainRoot.AddChild(new MeshInstance3D
        {
            Mesh = mesh, Position = new Vector3(x, y, z),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        static StandardMaterial3D Paint(string hex) => new()
        {
            AlbedoColor = new Color(hex), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        var cone = new CylinderMesh { TopRadius = .065f, BottomRadius = .34f, Height = .9f,
            RadialSegments = 8, Rings = 1, Material = Paint("ff792c") };
        var lamp = new BoxMesh { Size = new Vector3(.17f, .25f, .17f), Material = Paint("fffabb") };
        var bar = new BoxMesh { Size = new Vector3(.1f, .06f, 1.55f), Material = Paint("41edff") };
        for (int side = -1; side <= 1; side += 2)
        for (int i = -2; i <= 2; i++)
        {
            float x = side * (1.95f + .25f * Math.Abs(i));
            Place(cone, x, .45f, i * 3);
            Place(lamp, x, 1, i * 3);
            Place(bar, x - side * .28f, .05f, i * 3);
        }
        var sign = new Label3D { Text = "EXPRESS   +$65", Position = new Vector3(0, 3.4f, 0),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, PixelSize = .016f, FontSize = 44,
            Modulate = new Color("53f6ff"), OutlineSize = 10, VisibilityRangeEnd = 105 };
        _rainRoot.AddChild(sign);
    }

    private void UpdateRainRoute(Kart cab)
    {
        if (_rainExpressUsed || RainGate == Vector3.Zero) return;
        Vector3 relative = cab.GlobalPosition - RainGate;
        float depth = relative.Dot(RainDirection);
        if (_lastRainDepth < 0 && depth >= 0 && depth - _lastRainDepth < 3 && relative.LengthSquared() < 225)
        {
            _rainExpressUsed = true;
            bool express = Mathf.Abs(relative.Dot(RainDirection.Cross(Vector3.Up))) < 1.45f
                && Mathf.Abs(relative.Y) < 2 && cab.LinearVelocity.Dot(RainDirection) >= 10
                && cab.GlobalBasis.Z.Dot(RainDirection) > .75f;
            RainBonus = express ? 65 : 0;
            RainHint = express ? "EXPRESS  •  +$65 at drop-off" : "BYPASS  •  Keep the gear safe";
            if (express) AudioManager.Instance?.RequestAccent(true);
        }
        _lastRainDepth = depth;
        if (_rainExpressUsed) return;
        int metres = Mathf.RoundToInt(relative.Length());
        if (metres == _rainMetres) return;
        _rainMetres = metres;
        RainHint = $"GATE {metres} m  •  36+ km/h  /  +$65";
    }

    private void ClearRainRoute()
    {
        if (IsInstanceValid(_rainRoot))
            _rainRoot.QueueFree();
        _rainRoot = null;
        _rainExpressUsed = false;
        RainGate = RainDirection = Vector3.Zero;
        RainBonus = 0;
        RainHint = string.Empty;
    }
}
