using Godot;
using System;

internal partial class NeonStamp : Control
{
    private const int GradientBands = 30;

    private static readonly Color DuskTop = new(0.05f, 0.012f, 0.09f), DuskMid = new(0.18f, 0.03f, 0.22f);
    private static readonly Color DuskGold = new(0.46f, 0.16f, 0.18f), DuskLow = new(0.34f, 0.06f, 0.26f);
    private static readonly Color DuskBase = new(0.05f, 0.012f, 0.08f);
    private static readonly Color HorizonPink = new(0.98f, 0.36f, 0.56f, 0.14f), HorizonGold = new(1.0f, 0.72f, 0.34f, 0.10f);
    private static readonly Color SunPink = new(1.0f, 0.52f, 0.50f, 0.18f), SunStripe = new(0.09f, 0.02f, 0.12f, 0.48f);
    private static readonly Color TowerInk = new(0.045f, 0.012f, 0.07f, 0.80f), TowerRim = new(1.0f, 0.52f, 0.42f, 0.11f);
    private static readonly Color PalmInk = new(0.03f, 0.008f, 0.05f, 0.92f);
    private static readonly Color ScrimInk = new(0.02f, 0.005f, 0.04f, 0.05f), CenterScrim = new(0.03f, 0.01f, 0.05f, 0.22f);
    private static readonly Color MagentaEdge = new(1.0f, 0.18f, 0.64f, 0.92f), GoldEdge = new(1.0f, 0.78f, 0.40f, 0.72f);
    private static readonly float[] FrondAngles = { -128f, -96f, -58f, -18f, 26f };

    private Vector2[] _sun = Array.Empty<Vector2>();
    private Vector2[][] _scrimLayers = Array.Empty<Vector2[]>();
    private Rect2[] _towers = Array.Empty<Rect2>();
    private Vector2[] _leftTrunk = Array.Empty<Vector2>(), _rightTrunk = Array.Empty<Vector2>();
    private Vector2[][] _leftFronds = Array.Empty<Vector2[]>(), _rightFronds = Array.Empty<Vector2[]>();

    public NeonStamp() { MouseFilter = MouseFilterEnum.Ignore; ClipContents = true; }

    public override void _Notification(int what)
    {
        if (what != NotificationResized) return;
        Rebuild();
        QueueRedraw();
    }

    public override void _Draw()
    {
        Vector2 size = Size;
        if (size.X < 24f || size.Y < 24f) return;
        for (int i = 0; i < GradientBands; i++)
            DrawRect(new Rect2(0f, i * size.Y / GradientBands, size.X, size.Y / GradientBands), DuskColorAt((i + 0.5f) / GradientBands));
        if (_sun.Length == 0) return;

        float horizonY = size.Y * 0.70f, sunY = size.Y * 0.12f, sunX = Mathf.Min(size.X, size.Y) * 0.13f;
        for (int i = -6; i <= 6; i++)
        {
            float k = i / 7f;
            DrawRect(new Rect2(0f, horizonY + k * size.Y * 0.09f, size.X, size.Y * 0.09f / 7f + 1f),
                new Color(HorizonPink.R, HorizonPink.G, HorizonPink.B, 0.06f * (1f - Mathf.Abs(k))));
        }
        DrawRect(new Rect2(0f, horizonY - 1f, size.X, 3f), HorizonGold);
        DrawColoredPolygon(_sun, SunPink);
        for (int i = 1; i <= 3; i++)
        {
            float dy = sunY * i * 0.22f;
            float half = sunX * Mathf.Sqrt(1f - Mathf.Pow(dy / sunY, 2f));
            DrawLine(new Vector2(size.X * 0.5f - half, horizonY - dy), new Vector2(size.X * 0.5f + half, horizonY - dy), SunStripe, 2f);
        }
        foreach (Rect2 tower in _towers)
        {
            DrawRect(tower, TowerInk);
            DrawRect(new Rect2(tower.Position, new Vector2(tower.Size.X, 1f)), TowerRim);
        }
        foreach (Vector2[] layer in _scrimLayers)
            DrawColoredPolygon(layer, ScrimInk);
        DrawPalm(_leftTrunk, _leftFronds);
        DrawPalm(_rightTrunk, _rightFronds);
        float scrimMarginX = size.X * 0.08f, scrimMarginY = size.Y * 0.10f;
        DrawRect(new Rect2(scrimMarginX, scrimMarginY, size.X - scrimMarginX * 2f, size.Y - scrimMarginY * 2f), CenterScrim);
        DrawRect(new Rect2(2f, 2f, size.X - 4f, size.Y - 4f), MagentaEdge, false, 2f);
        DrawRect(new Rect2(6f, 6f, size.X - 12f, size.Y - 12f), GoldEdge, false, 1f);
    }

    private void Rebuild()
    {
        Vector2 size = Size;
        _sun = Array.Empty<Vector2>();
        _scrimLayers = Array.Empty<Vector2[]>();
        _towers = Array.Empty<Rect2>();
        _leftTrunk = _rightTrunk = Array.Empty<Vector2>();
        _leftFronds = _rightFronds = Array.Empty<Vector2[]>();
        if (size.X < 24f || size.Y < 24f) return;

        var center = new Vector2(size.X * 0.5f, size.Y * 0.70f);
        _sun = Ellipse(center, new Vector2(Mathf.Min(size.X, size.Y) * 0.13f, size.Y * 0.12f), 180f, 360f);
        _scrimLayers = new Vector2[4][];
        for (int i = 0; i < _scrimLayers.Length; i++)
            _scrimLayers[i] = Ellipse(size * 0.5f, size * (0.35f - i * 0.055f));
        BuildTowers(size);
        BuildPalm(size, true, out _leftTrunk, out _leftFronds);
        BuildPalm(size, false, out _rightTrunk, out _rightFronds);
    }

    private static Color DuskColorAt(float t)
    {
        if (t < 0.52f) return DuskTop.Lerp(DuskMid, Mathf.SmoothStep(0f, 1f, t / 0.52f));
        if (t < 0.72f) return DuskMid.Lerp(DuskGold, Mathf.SmoothStep(0f, 1f, (t - 0.52f) / 0.20f));
        if (t < 0.82f) return DuskGold.Lerp(DuskLow, (t - 0.72f) / 0.10f);
        return DuskLow.Lerp(DuskBase, Mathf.SmoothStep(0f, 1f, (t - 0.82f) / 0.18f));
    }

    private static Vector2[] Ellipse(Vector2 center, Vector2 radius, float startDeg = 0f, float endDeg = 360f)
    {
        int count = Mathf.Max(3, Mathf.CeilToInt(28 * Mathf.Abs(endDeg - startDeg) / 360f));
        var points = new Vector2[count];
        for (int i = 0; i < count; i++)
        {
            float angle = Mathf.DegToRad(Mathf.Lerp(startDeg, endDeg, i / (float)count));
            points[i] = center + new Vector2(Mathf.Cos(angle) * radius.X, Mathf.Sin(angle) * radius.Y);
        }
        return points;
    }

    private void BuildTowers(Vector2 size)
    {
        int count = Mathf.Clamp(Mathf.RoundToInt(size.X / 64f), 4, 14);
        _towers = new Rect2[count];
        for (int i = 0; i < count; i++)
        {
            float h1 = (float)(Math.Abs(Math.Sin(i * 12.9898 + 4.1414) * 43758.5453) % 1.0);
            float h2 = (float)(Math.Abs(Math.Sin(i * 78.233 + 1.7) * 12543.123) % 1.0);
            float width = size.X / count * Mathf.Lerp(0.36f, 0.66f, h1);
            float height = size.Y * Mathf.Lerp(0.035f, 0.115f, h2);
            _towers[i] = new Rect2(size.X * (i + 0.5f) / count - width * 0.5f, size.Y - height, width, height);
        }
    }

    private static void BuildPalm(Vector2 size, bool left, out Vector2[] trunk, out Vector2[][] fronds)
    {
        float inward = left ? 1f : -1f;
        float edgeX = size.X * (left ? 0.022f : 0.978f);
        float crownX = edgeX + inward * size.X * 0.085f;
        float crownY = size.Y * (left ? 0.31f : 0.27f);
        const int steps = 5;
        float baseHalf = size.X * 0.017f, topHalf = size.X * 0.004f;
        trunk = new Vector2[steps * 2];
        for (int i = 0; i < steps; i++)
        {
            float t = i / (float)(steps - 1);
            float x = Mathf.Lerp(edgeX, crownX, Mathf.Pow(t, 1.35f));
            float half = Mathf.Lerp(baseHalf, topHalf, t);
            trunk[i] = new Vector2(x - half, Mathf.Lerp(size.Y, crownY, t));
            trunk[trunk.Length - 1 - i] = new Vector2(x + half, Mathf.Lerp(size.Y, crownY, t));
        }
        float unit = Mathf.Min(size.X, size.Y);
        fronds = new Vector2[FrondAngles.Length][];
        for (int f = 0; f < FrondAngles.Length; f++)
        {
            float angle = Mathf.DegToRad(FrondAngles[f]);
            var dir = new Vector2(Mathf.Cos(angle) * inward, Mathf.Sin(angle));
            var perp = new Vector2(-dir.Y, dir.X);
            float length = unit * (f % 2 == 0 ? 0.115f : 0.145f), width = length * 0.19f;
            Vector2 tip = new(crownX + dir.X * length, crownY + dir.Y * length);
            fronds[f] = new[] { new Vector2(crownX, crownY), tip + perp * width, tip - perp * width };
        }
    }

    private void DrawPalm(Vector2[] trunk, Vector2[][] fronds)
    {
        if (trunk.Length == 0) return;
        DrawColoredPolygon(trunk, PalmInk);
        foreach (Vector2[] frond in fronds)
            DrawColoredPolygon(frond, PalmInk);
    }
}
