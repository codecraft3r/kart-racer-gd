using Godot;

internal partial class StreetRadar : Control
{
	private const float WorldRadius = 68f;
	private readonly Vector2[] _chevronPts = new Vector2[4];
	private readonly Vector2[] _chevronOutline = new Vector2[5];
	private readonly Vector2[] _teardrop = new Vector2[10];
	private const int CoastSegments = 48;
	private static readonly Vector2[] CoastCircle = BuildCoastCircle();
	private readonly Vector2[] _coastA = new Vector2[CoastSegments + 4];
	private readonly Vector2[] _coastB = new Vector2[CoastSegments + 4];
	private readonly Vector2[][] _coastDraw = new Vector2[CoastSegments + 5][];
	private readonly Vector2[] _diamond = new Vector2[4];
	private readonly System.Collections.Generic.SortedSet<float> _xs = new();
	private readonly System.Collections.Generic.SortedSet<float> _zs = new();
	private readonly System.Collections.Generic.List<Vector3> _route = new(16);
	private float[] _roadXs = System.Array.Empty<float>();
	private float[] _roadZs = System.Array.Empty<float>();
	private float _carX, _carZ, _heading, _targetX, _targetZ;
	private bool _hasTarget;
	private bool _showRepairs;
	private int _turnDistance;
	private Label _turn;

	internal void SetGuidanceLabel(Label turn)
	{
		_turn = turn;
		_turn.Visible = false;
	}

	private void UpdateTurn(Vector3 pos, Vector3 nose)
	{
		if (_turn == null) return;
		// Look ahead on the same route as the gold road line. Only advertise
		// a corner when approaching it on the correct leg of the grid.
		Vector2 origin = new(pos.X, pos.Z);
		Vector2 heading = new Vector2(nose.X, nose.Z).Normalized();
		int signedDistance = 0;
		for (int i = 0; i + 1 < _route.Count; i++)
		{
			Vector2 corner = new(_route[i].X, _route[i].Z);
			Vector2 approach = corner - origin;
			float distance = approach.Length();
			if (distance < 2f || distance > 65f || approach.Dot(heading) < distance * .74f) break;
			Vector2 after = new(_route[i + 1].X, _route[i + 1].Z);
			Vector2 exit = after - corner;
			if (exit.LengthSquared() < 16f) continue;
			// Facing +Z means +X is the driver's left.
			float side = approach.Cross(exit.Normalized()) / distance;
			if (Mathf.Abs(side) < .8f) continue;
			signedDistance = Mathf.RoundToInt(distance) * (side < 0 ? -1 : 1);
			break;
		}
		if (_turnDistance == signedDistance) return;
		_turnDistance = signedDistance;
		_turn.Visible = signedDistance != 0;
		if (_turn.Visible)
			_turn.Text = signedDistance < 0 ? $"<  LEFT   {-signedDistance} m" : $"RIGHT   {signedDistance} m  >";
	}
	private ulong _next;
	private TrackBuilder _layout;

	public StreetRadar()
	{
		MouseFilter = MouseFilterEnum.Ignore;
	}

	public void SetDrive(Kart kart, TrackBuilder track, Vector3? target)
	{
		if (!IsVisibleInTree() || !IsInstanceValid(kart) || !IsInstanceValid(track)) return;
		ulong now = Time.GetTicksMsec();
		bool rebuild = _layout != track;
		if (!rebuild && now < _next) return;
		_next = now + 45;
		if (rebuild)
		{
			_layout = track;
			_xs.Clear();
			_zs.Clear();
			foreach (var cross in track.IntersectionPositions)
			{
				_xs.Add(cross.X);
				_zs.Add(cross.Z);
			}
			_roadXs = new float[_xs.Count];
			_roadZs = new float[_zs.Count];
			_xs.CopyTo(_roadXs);
			_zs.CopyTo(_roadZs);
		}

		var pos = kart.GlobalPosition;
		var nose = kart.GlobalBasis.Z;
		var heading = Mathf.Atan2(nose.X, -nose.Z);
		var goal = target.GetValueOrDefault();
		bool targetChanged = _hasTarget != target.HasValue || _targetX != goal.X || _targetZ != goal.Z;
		bool moved = Mathf.Abs(_carX - pos.X) + Mathf.Abs(_carZ - pos.Z) >= .16f;
		bool showRepairs = GameManager.Instance?.NeedsRepair(kart.OwnerPeerId) == true;
		if (!rebuild && !targetChanged && !moved && showRepairs == _showRepairs && Mathf.Abs(_heading - heading) < .015f) return;
		if (rebuild || targetChanged || moved)
		{
			if (target.HasValue) track.FillStreetRoute(pos, goal, _route);
			else _route.Clear();
		}
		UpdateTurn(pos, nose);
		_carX = pos.X;
		_carZ = pos.Z;
		_heading = heading;
		_hasTarget = target.HasValue;
		_targetX = goal.X;
		_targetZ = goal.Z;
		_showRepairs = showRepairs;
		QueueRedraw();
	}

	public override void _Draw()
	{
		Vector2 size = Size;
		float r = Mathf.Min(size.X, size.Y) * 0.5f;
		if (r < 8.0f)
			return;

		Vector2 c = size * 0.5f;
		float innerR = r - 2.0f;

		// Ground: navy chart with a lighter city shelf inside the rim.
		DrawCircle(c, innerR, new Color(0.063f, 0.043f, 0.149f, 0.96f));
		DrawCircle(c, innerR * 0.985f, new Color(0.082f, 0.055f, 0.180f, 0.96f));

		// Rotate the map as a single canvas transform. The car stays nose-up.
		DrawSetTransform(c, -_heading, Vector2.One);
		DrawCoast(innerR, _carX, _carZ);
		DrawRoads(innerR, _carX, _carZ);
		DrawRepairShops(innerR);
		if (_hasTarget)
		{
			DrawRoute(innerR);
			if (TaxiMode.Instance is { DispatchEnabled: true } taxi)
			{
				void Pin(Vector3? point, Color ink)
				{
					if (point is not { } at) return;
					var p = new Vector2(at.X - _carX, at.Z - _carZ) * ((innerR - 6f) / WorldRadius);
					p = p.LimitLength(innerR - 15);
					DrawCircle(p, 9, new Color("130f29"));
					DrawCircle(p, 6, ink);
				}
				Pin(taxi.AlternateHail(new Vector3(_targetX, 0, _targetZ)), new Color("ffce45"));
				if (taxi.RequestTurn != Vector3.Zero) Pin(taxi.RequestTurn, new Color("8dffff"));
				Pin(taxi.RivalSignal, new Color("ff435c"));
			}
			DrawTarget(Vector2.Zero, innerR, _carX, _carZ);
		}
		DrawSetTransform(Vector2.Zero, 0, Vector2.One);
		DrawCab(c, 0);
		DrawRim(c, innerR);
		DrawCompassN(c, innerR);
	}

	private void DrawCoast(float r, float carX, float carZ)
	{
		// The real Downtown peninsula is drawn from its OSM road ribbons; the
		// legacy rectangular beach strip does not apply to that chart.
		if (_layout?.VancouverRoadsMap != null) return;
		if (_roadXs.Length == 0 || _roadZs.Length == 0) return;
		float scale = (r - 6.0f) / WorldRadius;
		float radius = r - 4f;
		// Anchor the seawall to the true east bound of the avenue grid and
		// keep the beach inside the true north/south city extent.
		Rect2 beach = _layout.BeachMapBounds;
		float minZ = (beach.Position.Y - carZ) * scale;
		float maxZ = (beach.End.Y - carZ) * scale;
		float shoreX = (beach.Position.X - carX) * scale;
		float sandW = beach.Size.X * scale;
		float step = Mathf.Max(2.4f * scale, 3.0f);

		// Stepped bathymetry. Each band is narrower than the last, so the
		// earlier (warmer) step stays visible as a crisp contour.
		FillCoastBand(shoreX, radius, minZ, maxZ, new Color(0.93f, 0.78f, 0.55f, 0.96f)); // sand
		FillCoastBand(shoreX + sandW, radius, minZ, maxZ, new Color(0.30f, 0.80f, 0.84f, 0.94f)); // shallows
		FillCoastBand(shoreX + sandW + step, radius, minZ, maxZ, new Color(0.12f, 0.58f, 0.72f, 0.94f)); // shelf
		FillCoastBand(shoreX + sandW + step * 2.0f, radius, minZ, maxZ, new Color(0.05f, 0.32f, 0.50f, 0.94f)); // deep

		// Foam seam between the beach and the first cyan step.
		float foamX = shoreX + sandW;
		if (Mathf.Abs(foamX) < radius - 1.0f)
		{
			float chord = Mathf.Sqrt(radius * radius - foamX * foamX);
			float y0 = Mathf.Max(minZ, -chord);
			float y1 = Mathf.Min(maxZ, chord);
			if (y1 - y0 > .5f)
				DrawLine(new Vector2(foamX, y0), new Vector2(foamX, y1),
					new Color(0.78f, 0.96f, 0.95f, 0.72f), 1.1f, true);
		}
	}

	private static Vector2[] BuildCoastCircle()
	{
		var circle = new Vector2[CoastSegments];
		for (int i = 0; i < circle.Length; ++i)
			circle[i] = Vector2.FromAngle(Mathf.Tau * i / circle.Length);
		return circle;
	}

	private void FillCoastBand(float leftX, float radius, float minZ, float maxZ, Color color)
	{
		if (leftX >= radius - .8f || minZ >= radius || maxZ <= -radius) return;
		for (int i = 0; i < CoastSegments; i++)
			_coastA[i] = CoastCircle[i] * radius;
		int count = ClipCoast(_coastA, CoastSegments, _coastB, Vector2.Right, leftX);
		count = ClipCoast(_coastB, count, _coastA, Vector2.Down, minZ);
		count = ClipCoast(_coastA, count, _coastB, Vector2.Up, -maxZ);
		if (count < 3) return;
		var polygon = _coastDraw[count] ??= new Vector2[count];
		System.Array.Copy(_coastB, polygon, count);
		DrawColoredPolygon(polygon, color);
	}

	private static int ClipCoast(Vector2[] input, int count, Vector2[] output, Vector2 normal, float limit)
	{
		if (count == 0) return 0;
		Vector2 prev = input[count - 1];
		float prior = prev.Dot(normal) - limit;
		int size = 0;
		for (int i = 0; i < count; i++)
		{
			Vector2 next = input[i];
			float distance = next.Dot(normal) - limit;
			if ((prior < 0 && distance > 0) || (prior > 0 && distance < 0))
				output[size++] = prev.Lerp(next, prior / (prior - distance));
			if (distance >= 0f)
				output[size++] = next;
			prev = next;
			prior = distance;
		}
		return size;
	}

	private void DrawRoads(float r, float carX, float carZ)
	{
		float scale = (r - 6.0f) / WorldRadius;
		if (_layout?.VancouverRoadsMap is { } vancouverRoads)
		{
			// Plot the actual dissolved street geometry around the cab. The outer
			// stroke gives primary roads weight; a fine inner stroke reads as a
			// printed chart rather than a Cartesian game grid.
			for (int layer = 0; layer < 2; ++layer)
			{
				foreach (VancouverMap.Road road in vancouverRoads)
				{
					Vector2[] pts = road.Points;
					if (pts.Length < 2) continue;
					bool major = road.Class is "primary" or "secondary" or "trunk";
					float w = layer == 0
						? (major ? 3.6f : road.Class == "tertiary" ? 2.6f : 1.8f)
						: (major ? 1.65f : road.Class == "tertiary" ? 1.05f : .70f);
					Color tint = layer == 0
						? new Color(0.075f, 0.11f, 0.22f, 0.98f)
						: major ? new Color("83a6d4") : new Color("526b91");
					for (int i = 0; i + 1 < pts.Length; ++i)
					{
						Vector2 a = new((pts[i].X - carX) * scale, (pts[i].Y - carZ) * scale);
						Vector2 b = new((pts[i + 1].X - carX) * scale, (pts[i + 1].Y - carZ) * scale);
						DrawClippedSegment(a, b, r - 4.0f, w, tint);
					}
				}
			}
			return;
		}
		if (_roadXs.Length == 0 || _roadZs.Length == 0) return;
		float radius = r - 6;
		float minX = (_roadXs[0] - carX) * scale;
		float maxX = (_roadXs[^1] - carX) * scale;
		float minZ = (_roadZs[0] - carZ) * scale;
		float maxZ = (_roadZs[^1] - carZ) * scale;
		// Clip every road both to the circle and to the last junction.
		for (int layer = 0; layer < 2; ++layer)
		{
			float width = layer == 0 ? 10f : 1.8f;
			Color tint = layer == 0 ? new Color("465a7d") : new Color("8ba3c4");
			foreach (float x in _roadXs)
				Street((x - carX) * scale, minZ, maxZ, radius, false, width, tint);
			foreach (float z in _roadZs)
				Street((z - carZ) * scale, minX, maxX, radius, true, width, tint);
		}
	}

	private void Street(float across, float start, float end, float r, bool horizontal, float width, Color color)
	{
		if (Mathf.Abs(across) >= r) return;
		float chord = Mathf.Sqrt(r * r - across * across);
		float a = Mathf.Max(start, -chord), b = Mathf.Min(end, chord);
		if (a >= b) return;
		if (horizontal) DrawLine(new Vector2(a, across), new Vector2(b, across), color, width);
		else DrawLine(new Vector2(across, a), new Vector2(across, b), color, width);
	}

	private void DrawRoute(float r)
	{
		if (_route.Count == 0) return;
		float scale = (r - 6.0f) / WorldRadius;
		float radius = r - 6f;
		Color outline = new Color(0.10f, 0.09f, 0.20f, 0.98f);
		Color line = new Color(1.0f, 0.91f, 0.38f, 1.0f);

		for (int pass = 0; pass < 2; pass++)
		{
			float w = pass == 0 ? 5.4f : 3.0f;
			Color col = pass == 0 ? outline : line;
			Vector2 prev = Vector2.Zero;
			for (int i = 0; i < _route.Count; i++)
			{
				Vector2 next = new((_route[i].X - _carX) * scale, (_route[i].Z - _carZ) * scale);
				if (Mathf.Abs(prev.X - next.X) > 0.001f && Mathf.Abs(prev.Y - next.Y) > 0.001f)
					DrawManhattan(prev, next, radius, w, col, Mathf.Abs(prev.Y - next.Y) < Mathf.Abs(prev.X - next.X));
				else
					DrawClippedSegment(prev, next, radius, w, col);
				prev = next;
			}
		}
	}

	private void DrawManhattan(Vector2 from, Vector2 to, float radius, float width, Color color, bool verticalFirst)
	{
		if (Mathf.Abs(from.X - to.X) <= 0.001f || Mathf.Abs(from.Y - to.Y) <= 0.001f)
		{
			DrawClippedSegment(from, to, radius, width, color);
			return;
		}
		Vector2 corner = verticalFirst ? new Vector2(from.X, to.Y) : new Vector2(to.X, from.Y);
		DrawClippedSegment(from, corner, radius, width, color);
		DrawClippedSegment(corner, to, radius, width, color);
	}

	private void DrawClippedSegment(Vector2 a, Vector2 b, float radius, float width, Color color)
	{
		if (TryClipSegment(a, b, radius, out var from, out var to))
			DrawLine(from, to, color, width, true);
	}

	internal static bool TryClipSegment(Vector2 a, Vector2 b, float r, out Vector2 from, out Vector2 to)
	{
		from = to = default;
		// Long blocks can cross the entire dial with neither end visible.
		// Reject only disjoint bounds, then clip against the actual circle.
		if ((a.X < -r && b.X < -r) || (a.X > r && b.X > r) ||
		    (a.Y < -r && b.Y < -r) || (a.Y > r && b.Y > r)) return false;
		Vector2 d = b - a;
		float lenSq = d.LengthSquared();
		if (lenSq <= 0.0001f) return false;
		// Clip segment to circle |p| <= radius. Solve |a + t*d|^2 <= r^2.
		float dd = lenSq;
		float da = a.Dot(d);
		float aa = a.LengthSquared() - r * r;
		float disc = da * da - dd * aa;
		if (disc < 0f) return false;
		float sqrtDisc = Mathf.Sqrt(disc);
		float t0 = (-da - sqrtDisc) / dd;
		float t1 = (-da + sqrtDisc) / dd;
		if (t1 < 0f || t0 > 1f) return false;
		if (t0 < 0f) t0 = 0f;
		if (t1 > 1f) t1 = 1f;
		if (t1 - t0 <= 0.0001f) return false;
		from = a + d * t0;
		to = a + d * t1;
		return true;
	}

	private void DrawRepairShops(float r)
	{
		if (!_showRepairs || !IsInstanceValid(_layout)) return;
		var shops = _layout.RepairShops;
		if (shops == null || shops.Count == 0) return;
		float scale = (r - 6.0f) / WorldRadius;
		float limit = r - 12.0f;
		Color back = new Color(0.08f, 0.07f, 0.10f, 0.96f);
		Color edge = new Color(0.18f, 0.92f, 0.86f, 0.98f);
		Color glyph = new Color(0.18f, 0.95f, 0.88f, 0.98f);
		Color outline = new Color(0.04f, 0.05f, 0.06f, 0.98f);

		for (int i = 0; i < shops.Count; i++)
		{
			RepairShop shop = shops[i];
			if (shop == null || !GodotObject.IsInstanceValid(shop)) continue;
			Vector3 wp = shop.GlobalPosition;
			Vector2 p = new((wp.X - _carX) * scale, (wp.Z - _carZ) * scale);
			if (p.Length() > limit) continue;
			if (p.Length() < 14.0f) continue;
			if (_hasTarget)
			{
				Vector2 tp = new((_targetX - _carX) * scale, (_targetZ - _carZ) * scale);
				if (p.DistanceSquaredTo(tp) < 144.0f) continue;
			}
			DrawRepairIcon(p, back, edge, glyph, outline);
		}
	}

	private void DrawRepairIcon(Vector2 p, Color back, Color edge, Color glyph, Color outline)
	{
		const float s = 8.5f;
		_diamond[0] = new Vector2(p.X, p.Y - s);
		_diamond[1] = new Vector2(p.X + s, p.Y);
		_diamond[2] = new Vector2(p.X, p.Y + s);
		_diamond[3] = new Vector2(p.X - s, p.Y);
		DrawColoredPolygon(_diamond, back);
		DrawLine(_diamond[0], _diamond[1], edge, 1.2f, true);
		DrawLine(_diamond[1], _diamond[2], edge, 1.2f, true);
		DrawLine(_diamond[2], _diamond[3], edge, 1.2f, true);
		DrawLine(_diamond[3], _diamond[0], edge, 1.2f, true);

		// Spanner: handle + open jaw.
		Vector2 a = p + new Vector2(-2.4f, 2.6f);
		Vector2 b = p + new Vector2(0.8f, -0.6f);
		Vector2 j1 = p + new Vector2(-0.2f, -2.8f);
		Vector2 j2 = p + new Vector2(2.8f, -1.8f);
		Vector2 t1 = p + new Vector2(0.7f, -3.8f);
		Vector2 t2 = p + new Vector2(3.7f, -2.8f);
		DrawLine(a, b, outline, 3.0f, true);
		DrawLine(b, j1, outline, 2.6f, true);
		DrawLine(b, j2, outline, 2.6f, true);
		DrawLine(j1, t1, outline, 2.2f, true);
		DrawLine(j2, t2, outline, 2.2f, true);
		DrawLine(a, b, glyph, 1.8f, true);
		DrawLine(b, j1, glyph, 1.4f, true);
		DrawLine(b, j2, glyph, 1.4f, true);
		DrawLine(j1, t1, glyph, 1.2f, true);
		DrawLine(j2, t2, glyph, 1.2f, true);
	}

	private void DrawTarget(Vector2 c, float r, float carX, float carZ)
	{
		float scale = (r - 6.0f) / WorldRadius;
		Vector2 p = new Vector2(c.X + (_targetX - carX) * scale, c.Y + (_targetZ - carZ) * scale);
		Vector2 d = p - c;
		float dist = d.Length();
		float limit = r - 10.0f;
		bool offMap = dist > limit;
		if (offMap)
		{
			if (dist <= 0.001f)
				return;
			p = c + d * (limit / dist);
		}

		Color pink = new Color(0.655f, 0.957f, 0.196f, 1.0f); // lime = go here
		Color pinkGlow = new Color(0.655f, 0.957f, 0.196f, 0.28f);
		Color outline = new Color(0.063f, 0.043f, 0.149f, 1.0f);

		if (offMap)
		{
			// Edge marker points toward off-map target.
			Vector2 dir = d / dist;
			Vector2 tip = p + dir * 5.0f;
			Vector2 side = new Vector2(-dir.Y, dir.X) * 3.8f;
			_chevronPts[0] = tip;
			_chevronPts[1] = p - dir * 2.2f + side;
			_chevronPts[2] = p - dir * 0.4f;
			_chevronPts[3] = p - dir * 2.2f - side;
			DrawCircle(p, 5.5f, pinkGlow);
			DrawColoredPolygon(_chevronPts, pink);
			_chevronOutline[0] = _chevronPts[0];
			_chevronOutline[1] = _chevronPts[1];
			_chevronOutline[2] = _chevronPts[2];
			_chevronOutline[3] = _chevronPts[3];
			_chevronOutline[4] = _chevronPts[0];
			DrawPolyline(_chevronOutline, outline, 1.1f, true);
			return;
		}

		// Pink teardrop pin with dark hole.
		float s = Mathf.Clamp(r * 0.085f, 4.8f, 7.2f);
		Vector2 top = p + new Vector2(0, -s * 0.35f);
		Vector2 tipDown = p + new Vector2(0, s * 1.45f);
		Vector2 left = p + new Vector2(-s * 0.92f, s * 0.05f);
		Vector2 right = p + new Vector2(s * 0.92f, s * 0.05f);
		DrawCircle(p, s * 1.9f, pinkGlow);
		DrawCircle(top, s * 0.92f, pink);
		_chevronPts[0] = tipDown;
		_chevronPts[1] = left;
		_chevronPts[2] = new Vector2(p.X, top.Y - s * 0.15f);
		_chevronPts[3] = right;
		DrawColoredPolygon(_chevronPts, pink);
		DrawCircle(top, s * 0.34f, new Color(0.07f, 0.07f, 0.16f, 1.0f));
		DrawArc(top, s * 0.92f, Mathf.Pi * 0.82f, Mathf.Pi * 2.18f, 18, outline, 1.4f, true);
		DrawLine(right, tipDown, outline, 1.4f, true);
		DrawLine(tipDown, left, outline, 1.4f, true);
	}

	private void DrawCab(Vector2 c, float heading)
	{
		Color white = new Color(1.0f, 0.97f, 0.90f, 1.0f);
		Color glow = new Color(1.0f, 0.95f, 0.85f, 0.26f);
		Color edge = new Color(0.08f, 0.08f, 0.18f, 1.0f);
		float s = 12f;

		Vector2 nose = Rotate(new Vector2(0.0f, -s), heading);
		Vector2 left = Rotate(new Vector2(-s * 0.72f, s * 0.58f), heading);
		Vector2 right = Rotate(new Vector2(s * 0.72f, s * 0.58f), heading);
		Vector2 notch = Rotate(new Vector2(0.0f, s * 0.18f), heading);

		DrawCircle(c, s * 1.1f, glow);
		_chevronPts[0] = c + nose;
		_chevronPts[1] = c + right;
		_chevronPts[2] = c + notch;
		_chevronPts[3] = c + left;
		DrawColoredPolygon(_chevronPts, white);

		_chevronOutline[0] = c + left;
		_chevronOutline[1] = c + nose;
		_chevronOutline[2] = c + right;
		_chevronOutline[3] = c + notch;
		_chevronOutline[4] = c + left;
		DrawPolyline(_chevronOutline, edge, 2.0f, true);
	}

	private void DrawRim(Vector2 c, float r)
	{
		Color rim = new Color(1.0f, 0.953f, 0.839f, 0.82f); // cream
		Color rimSoft = new Color(0.21f, 0.90f, 1.0f, 0.20f); // cyan glow
		Color rimOuter = new Color(0.063f, 0.043f, 0.149f, 0.98f); // ink
		DrawArc(c, r, 0.0f, Mathf.Tau, 72, rimOuter, 3.5f, true);
		DrawArc(c, r - 1.5f, 0.0f, Mathf.Tau, 72, rim, 2.0f, true);
		DrawArc(c, r - 4.0f, 0.0f, Mathf.Tau, 72, rimSoft, 1.4f, true);
	}

	private void DrawCompassN(Vector2 c, float r)
	{
		Font font = ThemeDB.FallbackFont;
		if (font == null)
			return;

		const int fontSize = 19;
		string label = "N";
		Vector2 textSize = font.GetStringSize(label, HorizontalAlignment.Left, -1, fontSize);
		Vector2 badgeCenter = c + (Vector2.Up * (r - 8f)).Rotated(-_heading);
		Vector2 pos = new Vector2(badgeCenter.X - textSize.X * 0.5f, badgeCenter.Y + textSize.Y * 0.32f);
		DrawCircle(badgeCenter, 12f, new Color(0.063f, 0.043f, 0.149f, 0.96f));
		DrawArc(badgeCenter, 12f, 0.0f, Mathf.Tau, 24, new Color(1.0f, 0.953f, 0.839f, 0.55f), 1.0f, true);
		DrawString(font, pos, label, HorizontalAlignment.Left, -1, fontSize, new Color(1.0f, 0.953f, 0.839f, 0.96f));
	}

	private static Vector2 Rotate(Vector2 v, float angle)
	{
		float cos = Mathf.Cos(angle);
		float sin = Mathf.Sin(angle);
		return new Vector2(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos);
	}
}
