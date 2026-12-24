using Godot;

internal partial class FareTicker : Control
{
	private const float DesignW = 286f;
	private const float DesignH = 270f;
	private const float MaxKmh = 200f;
	private const float StartDeg = 142f;
	private const float SweepDeg = 256f;
	private const int BoostSegments = 6;
	private static readonly Vector2 GaugeCenter = new Vector2(143f, 122f);
	private const float ArcRadius = 98f;

	// Taxi-cockpit chrome palette, cached so _Draw allocates no colors.
	private static readonly Color Ink = new Color(0.063f, 0.043f, 0.149f, 0.96f);
	private static readonly Color Aubergine = new Color(0.082f, 0.055f, 0.180f, 0.96f);
	private static readonly Color FaceInner = new Color(0.055f, 0.035f, 0.135f, 0.98f);
	private static readonly Color Track = new Color(0.040f, 0.025f, 0.100f, 0.92f);
	private static readonly Color HousingShadow = new Color(0f, 0f, 0f, 0.34f);
	private static readonly Color Pink = new Color(1.0f, 0.953f, 0.839f, 0.92f); // cream trim (kept name for minimal churn)
	private static readonly Color PinkDim = new Color(1.0f, 0.953f, 0.839f, 0.35f);
	private static readonly Color ChromeLight = new Color(1.0f, 0.98f, 0.92f, 0.90f);
	private static readonly Color BevelShadow = new Color(0.12f, 0.08f, 0.20f, 0.55f);
	private static readonly Color Ivory = new Color(1.0f, 0.953f, 0.839f);
	private static readonly Color Cream = new Color(1.0f, 0.953f, 0.839f);
	private static readonly Color Gold = new Color(1.0f, 0.77f, 0.0f); // cab yellow
	private static readonly Color Cyan = new Color(0.21f, 0.90f, 1.0f);
	private static readonly Color BluePurple = new Color(0.30f, 0.55f, 1.0f);
	private static readonly Color Magenta = new Color(1.0f, 0.31f, 0.39f); // coral accent (role: danger/heat)
	private static readonly Color NeedleGlow = new Color(1.0f, 0.77f, 0.0f, 0.35f);
	private static readonly Color NumberShadow = new Color(0.21f, 0.90f, 1.0f, 0.30f);
	private const string DriveGear = "D";
	private const string ReverseGear = "R";

	// Cached arc geometry (pairs) and matching colors for DrawMultilineColors.
	private static readonly Vector2[] ArcPoints;
	private static readonly Color[] ArcColors;
	// Cached glow underlay: one multiline submission instead of 20 DrawArc calls.
	private static readonly Vector2[] GlowArcPoints;
	private static readonly Color[] GlowArcColors;
	// Cached major/minor tick geometry drawn separately for legibility.
	private static readonly Vector2[] MajorTickPoints;
	private static readonly Color[] MajorTickColors;
	private static readonly Vector2[] MinorTickPoints;
	private static readonly Color[] MinorTickColors;
	// Fixed label anchors, independent of the current speed.
	private static readonly Vector2[] SpeedLabelPositions;

	// Six cached boost ribbon quads (no per-frame array creation) and their seams.
	private static readonly Vector2[][] BoostQuads;
	private static readonly Vector2[] BoostDividerPoints;
	private static readonly Color[] BoostDividerColors;
	// Cached lightning bolt polyline.
	private static readonly Vector2[] BoltPoints;
	// Reused needle diamond.
	private readonly Vector2[] _needlePoints = new Vector2[4];
	private static readonly int[] SpeedLabels = { 0, 40, 80, 120, 160, 200 };
	private static readonly string[] SpeedLabelStrings = { "0", "40", "80", "120", "160", "200" };

	private readonly FontFile _digitFont;
	private readonly FontFile _bodyFont;
	private int _kmh;
	private string _speedText = "0";
	private bool _reversing;
	private float _boostRatio;
	private int _litBoostSegments = -1;
	private bool _hasBoost;
	private bool _dirty = true;
	private double _redrawAccumulator;
	private const double RedrawIntervalSeconds = 0.05; // 20Hz coalesce

	static FareTicker()
	{
		// Arc: 40 segments (80 points).
		const int arcSegments = 40;
		const int glowSegments = 20;
		const int tickCount = 11; // 0,20,...,200
		const int majorCount = 6;  // 0,40,80,120,160,200
		const int minorCount = tickCount - majorCount;
		ArcPoints = new Vector2[arcSegments * 2];
		ArcColors = new Color[arcSegments];
		GlowArcPoints = new Vector2[glowSegments * 2];
		GlowArcColors = new Color[glowSegments];
		MajorTickPoints = new Vector2[majorCount * 2];
		MajorTickColors = new Color[majorCount];
		MinorTickPoints = new Vector2[minorCount * 2];
		MinorTickColors = new Color[minorCount];
		SpeedLabelPositions = new Vector2[SpeedLabels.Length];

		int idx = 0;
		for (int i = 0; i < arcSegments; i++)
		{
			float t0 = i / (float)arcSegments;
			float t1 = (i + 0.86f) / (float)arcSegments; // Small gap reads as a graduated dial.
			ArcPoints[idx] = PointOnArc(t0, ArcRadius);
			ArcPoints[idx + 1] = PointOnArc(t1, ArcRadius);
			Color c0 = ArcColor(t0, Cyan, BluePurple, Magenta);
			Color c1 = ArcColor(t1, Cyan, BluePurple, Magenta);
			ArcColors[idx / 2] = c0.Lerp(c1, .5f);
			idx += 2;
		}

		for (int i = 0; i < glowSegments; i++)
		{
			float t0 = i / (float)glowSegments;
			float t1 = (i + 1) / (float)glowSegments;
			GlowArcPoints[i * 2] = PointOnArc(t0, ArcRadius);
			GlowArcPoints[i * 2 + 1] = PointOnArc(t1, ArcRadius);
			Color gc = ArcColor((t0 + t1) * 0.5f, Cyan, BluePurple, Magenta);
			gc.A = 0.18f;
			GlowArcColors[i] = gc;
		}

		int majorIdx = 0;
		int minorIdx = 0;
		for (int i = 0; i < tickCount; i++)
		{
			float t = i / (float)(tickCount - 1);
			bool major = (i % 2) == 0; // 0,40,80,120,160,200 are majors
			float outer = major ? ArcRadius - 6f : ArcRadius - 7f;
			float inner = major ? ArcRadius - 17f : ArcRadius - 13f;
			Color tc = Ivory;
			tc.A = major ? 1.0f : 0.62f;
			if (major)
			{
				MajorTickPoints[majorIdx] = PointOnArc(t, outer);
				MajorTickPoints[majorIdx + 1] = PointOnArc(t, inner);
				MajorTickColors[majorIdx / 2] = tc;
				majorIdx += 2;
			}
			else
			{
				MinorTickPoints[minorIdx] = PointOnArc(t, outer);
				MinorTickPoints[minorIdx + 1] = PointOnArc(t, inner);
				MinorTickColors[minorIdx / 2] = tc;
				minorIdx += 2;
			}
		}

		for (int i = 0; i < SpeedLabels.Length; i++)
		{
			float t = SpeedLabels[i] / MaxKmh;
			// End labels sit below the number's baseline. Keep the side labels
			// near the rim to leave room for a three-digit speed at full boost.
			Vector2 pos = PointOnArc(t, ArcRadius - 29f);
			if (i is 0 or 5) pos.Y += 6f;
			SpeedLabelPositions[i] = pos + new Vector2(-18f, 6f);
		}

		BoostQuads = new Vector2[BoostSegments][];
		for (int i = 0; i < BoostSegments; i++)
		{
			float u = i / (float)(BoostSegments - 1);
			float x = 61f + i * 21f;
			float y = 232f - u * 4f;
			BoostQuads[i] = new Vector2[4];
			BoostQuads[i][0] = new Vector2(x, y + 12f);
			BoostQuads[i][1] = new Vector2(x + 7f, y);
			BoostQuads[i][2] = new Vector2(x + 24f, y);
			BoostQuads[i][3] = new Vector2(x + 17f, y + 12f);
		}

		BoostDividerPoints = new Vector2[(BoostSegments - 1) * 2];
		BoostDividerColors = new Color[BoostSegments - 1];
		for (int i = 1; i < BoostSegments; i++)
		{
			BoostDividerPoints[(i - 1) * 2] = BoostQuads[i][0];
			BoostDividerPoints[(i - 1) * 2 + 1] = BoostQuads[i][1];
			BoostDividerColors[i - 1] = new Color(0.05f, 0.04f, 0.08f, 0.55f);
		}

		BoltPoints = new[]
		{
			new Vector2(37f, 224f), new Vector2(30f, 238f), new Vector2(36f, 236f),
			new Vector2(32f, 250f), new Vector2(42f, 234f), new Vector2(36f, 236f),
			new Vector2(37f, 224f)
		};
	}

	public FareTicker()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		SetAnchorsPreset(LayoutPreset.BottomRight);
		Size = new Vector2(DesignW, DesignH);
		Position = new Vector2(-(DesignW + 28f), -(DesignH + 28f));
	}

	public FareTicker(FontFile digitFont, FontFile bodyFont) : this()
	{
		_digitFont = digitFont;
		_bodyFont = bodyFont;
	}

	public void SetVelocity(float metersPerSecond, bool reversing)
	{
		float mps = float.IsFinite(metersPerSecond) ? Mathf.Abs(metersPerSecond) : 0f;
		int kmh = Mathf.Clamp(Mathf.RoundToInt(mps * 3.6f), 0, 999);
		if (kmh == _kmh && reversing == _reversing) return;
		_kmh = kmh;
		_reversing = reversing;
		_speedText = kmh.ToString();
		_dirty = true;
	}

	public void SetBoost(float ratio)
	{
		float clamped = float.IsFinite(ratio) ? Mathf.Clamp(ratio, 0f, 1f) : 0f;
		_boostRatio = clamped;
		// Quantize to segment count to avoid redundant redraws between charges.
		int lit = Mathf.Clamp(Mathf.RoundToInt(clamped * BoostSegments), 0, BoostSegments);
		if (_hasBoost && lit == _litBoostSegments) return;
		_hasBoost = true;
		_litBoostSegments = lit;
		_dirty = true;
	}

	public override void _Process(double delta)
	{
		if (!_dirty)
			return;

		_redrawAccumulator += delta;
		if (_redrawAccumulator < RedrawIntervalSeconds)
			return;

		_redrawAccumulator = 0;
		_dirty = false;
		if (IsVisibleInTree())
			QueueRedraw();
	}

	public override void _Draw()
	{
		Vector2 size = Size;
		if (!IsVisibleInTree() || size.X < 8f || size.Y < 8f) return;
		float s = Mathf.Min(size.X / DesignW, size.Y / DesignH);
		Vector2 o = (size - new Vector2(DesignW * s, DesignH * s)) * 0.5f;
		DrawSetTransform(o, 0f, new Vector2(s, s));

		Font digit = _digitFont ?? ThemeDB.FallbackFont;
		Font body = _bodyFont ?? ThemeDB.FallbackFont;

		// Offset housing shadow, dark face and recessed inner well.
		DrawCircle(GaugeCenter + new Vector2(3f, 4f), 112f, HousingShadow);
		DrawCircle(GaugeCenter, 112f, Aubergine);
		DrawCircle(GaugeCenter, 99f, FaceInner);

		// Bold chrome bezel with hot pink neon trim and a lit top-left highlight.
		float startRad = Mathf.DegToRad(StartDeg);
		float endRad = Mathf.DegToRad(StartDeg + SweepDeg);
		DrawArc(GaugeCenter, 111f, startRad, endRad, 64, PinkDim, 5.0f, true);
		DrawArc(GaugeCenter, 111f, startRad, endRad, 64, Pink, 2.4f, true);
		DrawArc(GaugeCenter, 106.5f, startRad, endRad, 64, PinkDim, 1.4f, true);
		DrawArc(GaugeCenter, 112.5f, startRad, Mathf.DegToRad(StartDeg + SweepDeg * 0.5f), 32, ChromeLight, 1.6f, true);
		DrawArc(GaugeCenter, 112.5f, Mathf.DegToRad(StartDeg + SweepDeg * 0.5f), endRad, 32, BevelShadow, 1.6f, true);

		// Dark dial track, then the cached cyan-to-magenta graduation.
		DrawArc(GaugeCenter, ArcRadius, startRad, endRad, 64, Track, 8f, true);
		DrawMultilineColors(GlowArcPoints, GlowArcColors, 8f, true);
		DrawMultilineColors(ArcPoints, ArcColors, 4f, true);

		// Fixed ivory ticks stay legible at any speed.
		DrawMultilineColors(MinorTickPoints, MinorTickColors, 2.5f, true);
		DrawMultilineColors(MajorTickPoints, MajorTickColors, 5f, true);

		if (_kmh > 0)
		{
			float fraction = Mathf.Min(1f, _kmh / MaxKmh);
			float rad = Mathf.DegToRad(StartDeg + fraction * SweepDeg);
			Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
			Vector2 perp = new Vector2(-dir.Y, dir.X);
			Vector2 needle = GaugeCenter + dir * ArcRadius;
			_needlePoints[0] = needle + dir * 8f;
			_needlePoints[1] = needle + perp * 4.5f;
			_needlePoints[2] = needle - dir * 8f;
			_needlePoints[3] = needle - perp * 4.5f;
			DrawCircle(needle, 9f, NeedleGlow);
			DrawColoredPolygon(_needlePoints, Cream);
		}

		// Fixed labels 0/40/80/120/160/200.
		for (int i = 0; i < SpeedLabelStrings.Length; i++)
		{
			string text = SpeedLabelStrings[i];
			Vector2 textPos = SpeedLabelPositions[i];
			DrawStringOutline(body, textPos, text, HorizontalAlignment.Center, 36f, 18, 5, Ink);
			DrawString(body, textPos, text, HorizontalAlignment.Center, 36f, 18, Cream);
		}

		// Big right-slanted cream numerals; shrink at 100+ so three digits stay inside the dial.
		DrawSetTransform(o + new Vector2(GaugeCenter.X, GaugeCenter.Y + 32f) * s, 0f, new Vector2(s, s));
		int speedFontSize = _kmh < 100 ? 83 : 65;
		Vector2 numPos = new Vector2(-100f, 0f);
		DrawStringOutline(digit, numPos, _speedText, HorizontalAlignment.Center, 200f, speedFontSize, 10, Ink);
		DrawString(digit, numPos + new Vector2(3f, 2f), _speedText, HorizontalAlignment.Center, 200f, speedFontSize, NumberShadow);
		DrawString(digit, numPos, _speedText, HorizontalAlignment.Center, 200f, speedFontSize, Cream);
		DrawSetTransform(o, 0f, new Vector2(s, s));

		// Small unit below the readout.
		Vector2 unitPos = new Vector2(GaugeCenter.X - 24f, GaugeCenter.Y + 66f);
		DrawStringOutline(body, unitPos, "KM/H", HorizontalAlignment.Left, -1, 20, 5, Ink);
		DrawString(body, unitPos, "KM/H", HorizontalAlignment.Left, -1, 20, new Color(Ivory.R, Ivory.G, Ivory.B, 0.88f));

		// Integrated six-segment slanted boost ribbon, cyan to magenta.
		DrawRect(new Rect2(22, 215, 176, 43), Ink);
		DrawRect(new Rect2(22, 215, 176, 43), Pink, false, 2f);
		DrawRect(new Rect2(25, 218, 170, 37), PinkDim, false, 1f);
		int lit = Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp(_boostRatio, 0f, 1f) * BoostSegments), 0, BoostSegments);
		for (int i = 0; i < BoostSegments; i++)
		{
			float u = i / (float)(BoostSegments - 1);
			Color c = Cyan.Lerp(Magenta, u);
			c.A = i < lit ? 0.95f : 0.16f;
			DrawColoredPolygon(BoostQuads[i], c);
		}
		DrawMultilineColors(BoostDividerPoints, BoostDividerColors, 1f, true);

		// Gold lightning bolt, one cached polyline.
		DrawPolyline(BoltPoints, Gold, 2.2f, true);

		// D/R gear badge with chrome inner rim.
		string gear = _reversing ? ReverseGear : DriveGear;
		Rect2 badge = new Rect2(207f, 211f, 52f, 48f);
		Color badgeLine = _reversing ? Magenta : Gold;
		DrawRect(badge, Ink);
		DrawRect(badge, badgeLine, false, 2.2f);
		DrawRect(new Rect2(211f, 215f, 44f, 40f), new Color(badgeLine.R, badgeLine.G, badgeLine.B, 0.28f), false, 1f);
		DrawString(digit, new Vector2(207f, 249f), gear, HorizontalAlignment.Center, 52f, 38, badgeLine);

		DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
	}

	private static Vector2 PointOnArc(float t, float radius)
	{
		float angleDeg = StartDeg + Mathf.Clamp(t, 0f, 1f) * SweepDeg;
		float rad = Mathf.DegToRad(angleDeg);
		return GaugeCenter + new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * radius;
	}

	private static Color ArcColor(float t, Color cyan, Color mid, Color magenta)
	{
		// cyan -> blue/purple -> magenta
		if (t < 0.5f)
			return cyan.Lerp(mid, t * 2f);
		return mid.Lerp(magenta, (t - 0.5f) * 2f);
	}
}
