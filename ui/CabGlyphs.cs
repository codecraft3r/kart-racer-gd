using Godot;

internal static class CabGlyphs
{
	internal static void Draw(Control owner, string id, Vector2 center, float size, Color tint)
	{
		if (owner == null || size <= 0f || string.IsNullOrEmpty(id))
			return;

		float s = size;
		float w = Mathf.Clamp(s * 0.1f, 1f, 4f);
		float r = s * 0.5f - w * 0.6f;

		switch (id.Trim().ToLowerInvariant())
		{
			case "play":
			{
				var tri = new[]
				{
					center + new Vector2(-r * 0.45f, -r * 0.72f),
					center + new Vector2(r * 0.78f, 0f),
					center + new Vector2(-r * 0.45f, r * 0.72f),
					center + new Vector2(-r * 0.45f, -r * 0.72f)
				};
				owner.DrawPolyline(tri, tint, w, true);
				break;
			}
			case "retry":
			{
				float a0 = 0.55f;
				float a1 = Mathf.Tau - 0.55f;
				float rr = r * 0.68f;
				owner.DrawArc(center, rr, a0, a1, 20, tint, w, true);
				Vector2 tip = center + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * rr;
				Vector2 tan = new Vector2(-Mathf.Sin(a1), Mathf.Cos(a1)); // forward (clockwise on screen)
				Vector2 norm = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)); // outward
				float ah = r * 0.34f;
				owner.DrawPolyline(new[]
				{
					tip - tan * ah + norm * (ah * 0.55f),
					tip,
					tip - tan * ah - norm * (ah * 0.55f)
				}, tint, w, true);
				break;
			}
			case "gear":
			{
				float ro = r * 0.62f;
				float ri = r * 0.28f;
				owner.DrawArc(center, ro, 0f, Mathf.Tau, 24, tint, w, true);
				owner.DrawArc(center, ri, 0f, Mathf.Tau, 14, tint, w, true);
				for (int i = 0; i < 6; i++)
				{
					float a = i * Mathf.Tau / 6f;
					Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
					owner.DrawLine(center + d * (ro - w * 0.1f), center + d * (r * 0.88f), tint, w, true);
				}
				break;
			}
			case "trophy":
			{
				float top = center.Y - r * 0.72f;
				float cupB = center.Y + r * 0.12f;
				float left = center.X - r * 0.55f;
				float right = center.X + r * 0.55f;
				var bowl = new[]
				{
					new Vector2(left, top),
					new Vector2(left, cupB - r * 0.1f),
					new Vector2(center.X - r * 0.15f, cupB),
					new Vector2(center.X - r * 0.15f, cupB + r * 0.28f),
					new Vector2(center.X - r * 0.45f, cupB + r * 0.38f),
					new Vector2(center.X + r * 0.45f, cupB + r * 0.38f),
					new Vector2(center.X + r * 0.15f, cupB + r * 0.28f),
					new Vector2(center.X + r * 0.15f, cupB),
					new Vector2(right, cupB - r * 0.1f),
					new Vector2(right, top),
					new Vector2(left, top)
				};
				owner.DrawPolyline(bowl, tint, w, true);
				owner.DrawLine(new Vector2(center.X - r * 0.6f, cupB + r * 0.62f), new Vector2(center.X + r * 0.6f, cupB + r * 0.62f), tint, w, true);
				owner.DrawArc(new Vector2(left, top + r * 0.3f), r * 0.2f, Mathf.Pi * 0.5f, Mathf.Pi * 1.5f, 8, tint, w, true);
				owner.DrawArc(new Vector2(right, top + r * 0.3f), r * 0.2f, -Mathf.Pi * 0.5f, Mathf.Pi * 0.5f, 8, tint, w, true);
				break;
			}
			case "road":
			{
				float topY = center.Y - r * 0.78f;
				float botY = center.Y + r * 0.78f;
				var road = new[]
				{
					new Vector2(center.X - r * 0.22f, topY),
					new Vector2(center.X + r * 0.22f, topY),
					new Vector2(center.X + r * 0.82f, botY),
					new Vector2(center.X - r * 0.82f, botY),
					new Vector2(center.X - r * 0.22f, topY)
				};
				owner.DrawPolyline(road, tint, w, true);
				owner.DrawLine(new Vector2(center.X, center.Y - r * 0.45f), new Vector2(center.X, center.Y - r * 0.05f), tint, w, true);
				owner.DrawLine(new Vector2(center.X, center.Y + r * 0.15f), new Vector2(center.X, center.Y + r * 0.58f), tint, w, true);
				break;
			}
			case "flag":
			{
				float poleX = center.X - r * 0.55f;
				float topY = center.Y - r * 0.78f;
				float botY = center.Y + r * 0.78f;
				owner.DrawLine(new Vector2(poleX, topY), new Vector2(poleX, botY), tint, w, true);
				float fx = poleX;
				float fy = topY + w * 0.2f;
				float fw = r * 1.15f;
				float fh = r * 0.72f;
				owner.DrawRect(new Rect2(fx, fy, fw, fh), tint, false, w);
				int cols = 3;
				int rows = 2;
				float cw = fw / cols;
				float ch = fh / rows;
				for (int row = 0; row < rows; row++)
					for (int col = 0; col < cols; col++)
						if (((row + col) & 1) == 0)
							owner.DrawRect(new Rect2(fx + col * cw, fy + row * ch, cw, ch), tint);
				break;
			}
			case "car":
			{
				float topY = center.Y - r * 0.72f;
				float roofY = center.Y - r * 0.22f;
				float botY = center.Y + r * 0.48f;
				float lx = center.X - r * 0.78f;
				float rx = center.X + r * 0.78f;
				float il = center.X - r * 0.45f;
				float ir = center.X + r * 0.45f;
				var body = new[]
				{
					new Vector2(il, topY), new Vector2(ir, topY),
					new Vector2(ir, roofY), new Vector2(rx, roofY),
					new Vector2(rx, botY), new Vector2(lx, botY),
					new Vector2(lx, roofY), new Vector2(il, roofY),
					new Vector2(il, topY)
				};
				owner.DrawPolyline(body, tint, w, true);
				owner.DrawRect(new Rect2(center.X - r * 0.22f, topY - r * 0.18f, r * 0.44f, r * 0.18f), tint, false, w);
				owner.DrawRect(new Rect2(lx + r * 0.1f, roofY + r * 0.16f, r * 0.24f, r * 0.16f), tint, false, Mathf.Max(1f, w * 0.75f));
				owner.DrawRect(new Rect2(rx - r * 0.34f, roofY + r * 0.16f, r * 0.24f, r * 0.16f), tint, false, Mathf.Max(1f, w * 0.75f));
				owner.DrawLine(new Vector2(lx + r * 0.1f, botY), new Vector2(lx + r * 0.1f, botY + r * 0.18f), tint, w, true);
				owner.DrawLine(new Vector2(rx - r * 0.1f, botY), new Vector2(rx - r * 0.1f, botY + r * 0.18f), tint, w, true);
				owner.DrawLine(new Vector2(lx + r * 0.02f, botY + r * 0.18f), new Vector2(lx + r * 0.34f, botY + r * 0.18f), tint, w, true);
				owner.DrawLine(new Vector2(rx - r * 0.34f, botY + r * 0.18f), new Vector2(rx - r * 0.02f, botY + r * 0.18f), tint, w, true);
				break;
			}
			case "timer":
			{
				float rr = r * 0.68f;
				Vector2 cc = center + new Vector2(0f, r * 0.1f);
				owner.DrawArc(cc, rr, 0f, Mathf.Tau, 24, tint, w, true);
				owner.DrawLine(cc + new Vector2(0f, -rr), cc + new Vector2(0f, -rr - r * 0.2f), tint, w, true);
				owner.DrawLine(cc + new Vector2(-r * 0.15f, -rr - r * 0.2f), cc + new Vector2(r * 0.15f, -rr - r * 0.2f), tint, w, true);
				Vector2 sb = cc + new Vector2(rr * 0.72f, -rr * 0.72f);
				owner.DrawLine(sb, sb + new Vector2(r * 0.14f, -r * 0.14f), tint, w, true);
				owner.DrawLine(cc, cc + new Vector2(0f, -rr * 0.52f), tint, w, true);
				owner.DrawLine(cc, cc + new Vector2(rr * 0.38f, 0f), tint, w, true);
				break;
			}
			case "hp":
			{
				var shield = new[]
				{
					center + new Vector2(-r * 0.65f, -r * 0.72f),
					center + new Vector2(r * 0.65f, -r * 0.72f),
					center + new Vector2(r * 0.65f, -r * 0.05f),
					center + new Vector2(0f, r * 0.82f),
					center + new Vector2(-r * 0.65f, -r * 0.05f),
					center + new Vector2(-r * 0.65f, -r * 0.72f)
				};
				owner.DrawPolyline(shield, tint, w, true);
				break;
			}
			case "cash":
			{
				owner.DrawArc(center, r * 0.72f, 0f, Mathf.Tau, 24, tint, w, true);
				owner.DrawLine(center + new Vector2(0f, -r * 0.42f), center + new Vector2(0f, r * 0.42f), tint, w, true);
				owner.DrawLine(center + new Vector2(-r * 0.22f, -r * 0.18f), center + new Vector2(r * 0.2f, -r * 0.18f), tint, w, true);
				owner.DrawLine(center + new Vector2(-r * 0.2f, r * 0.18f), center + new Vector2(r * 0.22f, r * 0.18f), tint, w, true);
				owner.DrawLine(center + new Vector2(-r * 0.22f, -r * 0.18f), center + new Vector2(-r * 0.22f, 0f), tint, w, true);
				owner.DrawLine(center + new Vector2(r * 0.22f, 0f), center + new Vector2(r * 0.22f, r * 0.18f), tint, w, true);
				owner.DrawLine(center + new Vector2(-r * 0.22f, 0f), center + new Vector2(r * 0.22f, 0f), tint, w, true);
				break;
			}
			case "pin":
			{
				float rr = r * 0.42f;
				Vector2 cc = center + new Vector2(0f, -r * 0.18f);
				owner.DrawArc(cc, rr, Mathf.Pi * 0.82f, Mathf.Tau + Mathf.Pi * 0.18f, 20, tint, w, true);
				Vector2 left = cc + new Vector2(Mathf.Cos(Mathf.Pi * 0.82f), Mathf.Sin(Mathf.Pi * 0.82f)) * rr;
				Vector2 right = cc + new Vector2(Mathf.Cos(Mathf.Tau + Mathf.Pi * 0.18f), Mathf.Sin(Mathf.Tau + Mathf.Pi * 0.18f)) * rr;
				Vector2 tip = center + new Vector2(0f, r * 0.82f);
				owner.DrawPolyline(new[] { left, tip, right }, tint, w, true);
				owner.DrawArc(cc, rr * 0.35f, 0f, Mathf.Tau, 12, tint, w, true);
				break;
			}
			case "star":
			{
				var pts = new Vector2[11];
				float outer = r * 0.82f;
				float inner = r * 0.36f;
				for (int i = 0; i < 10; i++)
				{
					float a = -Mathf.Pi * 0.5f + i * Mathf.Tau / 10f;
					float rad = (i % 2 == 0) ? outer : inner;
					pts[i] = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * rad;
				}
				pts[10] = pts[0];
				owner.DrawPolyline(pts, tint, w, true);
				break;
			}
			case "quit":
			{
				float left = center.X - r * 0.72f;
				float right = center.X + r * 0.15f;
				float top = center.Y - r * 0.75f;
				float bot = center.Y + r * 0.75f;
				var door = new[]
				{
					new Vector2(right, top),
					new Vector2(left, top),
					new Vector2(left, bot),
					new Vector2(right, bot)
				};
				owner.DrawPolyline(door, tint, w, true);
				float ay = center.Y + r * 0.05f;
				owner.DrawLine(new Vector2(center.X - r * 0.1f, ay), new Vector2(center.X + r * 0.78f, ay), tint, w, true);
				owner.DrawPolyline(new[]
				{
					new Vector2(center.X + r * 0.45f, ay - r * 0.28f),
					new Vector2(center.X + r * 0.78f, ay),
					new Vector2(center.X + r * 0.45f, ay + r * 0.28f)
				}, tint, w, true);
				break;
			}
			case "team":
			{
				DrawPerson(owner, center + new Vector2(-r * 0.26f, r * 0.06f), r * 0.58f, w, tint * new Color(1, 1, 1, 0.72f));
				DrawPerson(owner, center + new Vector2(r * 0.24f, 0f), r * 0.64f, w, tint);
				break;
			}
			case "garage":
			{
				Vector2 a = center + new Vector2(-r * 0.58f, r * 0.58f);
				Vector2 b = center + new Vector2(r * 0.12f, -r * 0.12f);
				owner.DrawLine(a, b, tint, w, true);
				owner.DrawLine(a + new Vector2(-r * 0.12f, -r * 0.12f), a + new Vector2(r * 0.12f, r * 0.12f), tint, w, true);
				Vector2 d = (b - a).Normalized();
				Vector2 n = new Vector2(-d.Y, d.X);
				Vector2 jaw = b + d * (r * 0.2f);
				owner.DrawPolyline(new[]
				{
					b + n * (r * 0.24f),
					jaw + n * (r * 0.2f),
					jaw,
					jaw - n * (r * 0.2f),
					b - n * (r * 0.24f)
				}, tint, w, true);
				owner.DrawArc(b, r * 0.24f, Mathf.Atan2(-n.Y, -n.X), Mathf.Atan2(n.Y, n.X), 8, tint, w, true);
				break;
			}
		}
	}

	private static void DrawPerson(Control owner, Vector2 center, float r, float w, Color tint)
	{
		float hr = r * 0.28f;
		Vector2 head = center + new Vector2(0f, -r * 0.45f);
		owner.DrawArc(head, hr, 0f, Mathf.Tau, 14, tint, w, true);
		owner.DrawArc(center + new Vector2(0f, r * 0.55f), r * 0.52f, Mathf.Pi * 1.08f, Mathf.Pi * 1.92f, 10, tint, w, true);
	}
}
