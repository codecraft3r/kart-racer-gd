using Godot;
using System;

internal partial class ServiceMeter : Control
{
	private const float DesignW = 408f;
	private const float DesignH = 88f;
	private const float Pad = 10f;
	private const float IconBox = 52f;
	private const float BarX = 74f;
	private const float BarY = 58f;
	private const float BarW = 220f;
	private const float BarH = 12f;
	private const int PromptSize = 26;
	private const int KindSize = 20;
	private const int StateSize = 20;
	private const int BonusSize = 26;
	private const int StampCount = 3;

	private static readonly Color Ink = new Color(0.04f, 0.05f, 0.09f, 0.96f);
	private static readonly Color Panel = new Color(0.08f, 0.07f, 0.13f, 0.94f);
	private static readonly Color PanelEdge = new Color(0.98f, 0.82f, 0.34f, 0.88f);
	private static readonly Color PanelInner = new Color(1.0f, 0.95f, 0.86f, 0.10f);
	private static readonly Color Cream = new Color(0.98f, 0.96f, 0.90f, 1.0f);
	private static readonly Color Muted = new Color(0.98f, 0.96f, 0.90f, 0.62f);
	private static readonly Color Gold = new Color(1.0f, 0.82f, 0.30f, 1.0f);
	private static readonly Color Brass = new Color(0.78f, 0.60f, 0.28f, 1.0f);
	private static readonly Color BrassDim = new Color(0.52f, 0.42f, 0.28f, 0.55f);
	private static readonly Color Teal = new Color(0.40f, 0.95f, 0.84f, 1.0f);
	private static readonly Color Red = new Color(1.0f, 0.38f, 0.46f, 1.0f);
	private static readonly Color Track = new Color(0.18f, 0.16f, 0.22f, 1.0f);
	private static readonly Color TrackEdge = new Color(1.0f, 0.96f, 0.90f, 0.16f);
	private static readonly Color Coffee = new Color(0.74f, 0.52f, 0.32f, 1.0f);
	private static readonly Color CoffeeDark = new Color(0.42f, 0.26f, 0.16f, 1.0f);
	private static readonly Color Cup = new Color(0.96f, 0.95f, 0.90f, 0.96f);
	private static readonly Color CupShadow = new Color(0.74f, 0.74f, 0.78f, 0.90f);

	private static readonly Vector2[] PanelPoly =
	{
		new Vector2(0f, 6f), new Vector2(8f, 0f), new Vector2(DesignW, 0f),
		new Vector2(DesignW, DesignH - 8f), new Vector2(DesignW - 8f, DesignH), new Vector2(0f, DesignH)
	};
	private static readonly Vector2[] IconPlate =
	{
		new Vector2(10f, 14f), new Vector2(62f, 14f), new Vector2(62f, 74f), new Vector2(10f, 74f)
	};
	private static readonly Vector2[] StampBase = { new Vector2(0f, 0f), new Vector2(18f, 0f), new Vector2(16f, 14f), new Vector2(-2f, 14f) };
	private static readonly Vector2[] CupPoly =
	{
		new Vector2(-12f, -8f), new Vector2(12f, -8f), new Vector2(9f, 16f), new Vector2(-9f, 16f)
	};
	private static readonly Vector2[] StopOctPoly = new Vector2[8];
	private static readonly Vector2[] QuietBodyPoly = new Vector2[6];
	private static readonly Vector2[] LiquidPoly = new Vector2[4];
	private static readonly Vector2[] StampPoly = new Vector2[4];

	private Font _font;
	private string _kind = "COFFEE";
	private string _prompt = "KEEP THE CUP STEADY";
	private string _state = "OFFERED";
	private string _bonusText = "+$0";
	private float _amount;
	private int _bonus;
	private int _stamps;
	private int _promptFontSize = PromptSize;
	private Font _fallbackFont;
	private string _fitPromptCache;
	private Font _fitFontCache;

	public ServiceMeter()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		CustomMinimumSize = new Vector2(DesignW, DesignH);
		// Fixed local 408x88 at upper right, defaulting below the ride tag area.
		SetAnchorsPreset(LayoutPreset.TopRight);
		OffsetLeft = -(DesignW + 24f);
		OffsetTop = 200f;
		OffsetRight = -24f;
		OffsetBottom = 200f + DesignH;
		Size = new Vector2(DesignW, DesignH);
	}

	private Font GetFont() => _font ?? (_fallbackFont ??= ThemeDB.FallbackFont);

	public void SetService(string kind, string prompt, string state, float amount, int bonus, int stamps, Font font)
	{
		string nextKind = NormalizeKind(kind);
		string nextPrompt = string.IsNullOrWhiteSpace(prompt) ? DefaultPrompt(nextKind) : prompt.Trim();
		string nextState = NormalizeState(state);
		float nextAmount = float.IsFinite(amount) ? Mathf.Clamp(amount, 0f, 1f) : 0f;
		int nextBonus = Math.Max(0, bonus);
		int nextStamps = Mathf.Clamp(stamps, 0, StampCount);

		if (_kind == nextKind && _prompt == nextPrompt && _state == nextState
			&& Mathf.Abs(_amount - nextAmount) < 0.01f && _bonus == nextBonus
			&& _stamps == nextStamps && _font == font)
		{
			return;
		}

		bool refitPrompt = _prompt != nextPrompt || _font != font;
		_kind = nextKind;
		_prompt = nextPrompt;
		_state = nextState;
		_amount = nextAmount;
		_bonus = nextBonus;
		_stamps = nextStamps;
		_font = font;
		_bonusText = _bonus > 0 ? $"+${_bonus}" : "+$0";
		if (refitPrompt)
			FitPrompt();
		if (Visible)
			QueueRedraw();
	}

	public override void _Draw()
	{
		Vector2 size = Size;
		if (size.X <= 1f || size.Y <= 1f)
			return;

		float scale = Mathf.Min(size.X / DesignW, size.Y / DesignH);
		Vector2 offset = new Vector2((size.X - DesignW * scale) * 0.5f, (size.Y - DesignH * scale) * 0.5f);
		DrawSetTransform(offset, 0f, new Vector2(scale, scale));

		DrawColoredPolygon(PanelPoly, Ink);
		DrawPolyline(PanelPoly, PanelEdge, 2.0f, true);
		DrawRect(new Rect2(6f, 6f, DesignW - 12f, DesignH - 12f), PanelInner, false, 1.0f);
		DrawColoredPolygon(IconPlate, Panel);
		DrawPolyline(IconPlate, TrackEdge, 1.0f, true);

		DrawIcon();

		Font font = GetFont();
		Color accent = AccentForState();
		DrawString(font, new Vector2(BarX, 24f), _kind, HorizontalAlignment.Left, 90f, KindSize, Gold);
		DrawString(font, new Vector2(295f, 24f), _state, HorizontalAlignment.Right, 100f, StateSize, accent);
		DrawString(font, new Vector2(BarX, 46f), _prompt, HorizontalAlignment.Left, 226f, _promptFontSize, Cream);

		DrawMeterBar(accent);
		DrawStamps(font);
		DrawBonus(font, accent);

		DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
	}

	private void FitPrompt()
	{
		Font font = GetFont();
		if (_fitPromptCache == _prompt && _fitFontCache == font)
			return;
		_fitPromptCache = _prompt;
		_fitFontCache = font;
		int size = PromptSize;
		while (size > 14 && font.GetStringSize(_prompt, HorizontalAlignment.Left, -1, size).X > 226f)
			size--;
		_promptFontSize = size;
	}

	private void DrawMeterBar(Color accent)
	{
		DrawRect(new Rect2(BarX, BarY, BarW, BarH), Track);
		DrawRect(new Rect2(BarX, BarY, BarW, BarH), TrackEdge, false, 1.0f);
		float fill = Mathf.Clamp(_amount, 0f, 1f) * (BarW - 4f);
		if (fill > 0.5f)
		{
			Color fillColor = _state == "MISSED" ? Red : accent;
			DrawRect(new Rect2(BarX + 2f, BarY + 2f, fill, BarH - 4f), fillColor);
		}
		// Stress/progress notch marks keep the meter readable at a glance.
		for (int i = 1; i < 4; i++)
		{
			float x = BarX + (BarW * i / 4f);
			DrawLine(new Vector2(x, BarY - 2f), new Vector2(x, BarY + BarH + 2f), TrackEdge, 1.0f);
		}
	}

	private void DrawStamps(Font font)
	{
		float baseX = 312f;
		float baseY = 52f;
		for (int i = 0; i < StampCount; i++)
		{
			bool lit = i < _stamps;
			Color color = lit ? Brass : BrassDim;
			Vector2 origin = new Vector2(baseX + i * 24f, baseY);
			for (int p = 0; p < StampBase.Length; p++)
				StampPoly[p] = StampBase[p] + origin;
			DrawColoredPolygon(StampPoly, lit ? new Color(0.28f, 0.20f, 0.09f, 0.90f) : new Color(0.18f, 0.16f, 0.14f, 0.45f));
			DrawPolyline(StampPoly, color, 1.4f, true);
			if (lit)
			{
				DrawLine(origin + new Vector2(2f, 4f), origin + new Vector2(13f, 4f), color, 1.0f);
				DrawLine(origin + new Vector2(1f, 8f), origin + new Vector2(12f, 8f), color, 1.0f);
			}
		}
		DrawString(font, new Vector2(310f, 82f), "FARE STAMPS", HorizontalAlignment.Left, 90f, 15, Muted);
	}

	private void DrawBonus(Font font, Color accent)
	{
		Color bonusColor = _bonus > 0 ? accent : Muted;
		DrawString(font, new Vector2(300f, 46f), _bonusText, HorizontalAlignment.Right, 96f, BonusSize, bonusColor);
	}

	private void DrawIcon()
	{
		Vector2 center = new Vector2(36f, 44f);
		switch (_kind)
		{
			case "COFFEE": DrawCoffeeIcon(center); break;
			case "STOP": DrawStopIcon(center); break;
			case "SLIDE": DrawSlideIcon(center); break;
			case "GEAR": DrawGearIcon(center); break;
			case "CAKE": DrawCakeIcon(center); break;
			case "QUIET": DrawQuietIcon(center); break;
			case "RUSH": case "ESCAPE": DrawEscapeIcon(center); break;
			default: DrawCoffeeIcon(center); break;
		}
	}

	private void DrawCoffeeIcon(Vector2 center)
	{
		float danger = _state == "MISSED" ? 1f : _amount;
		float tilt = AccessibilitySettings.ReducedMotion ? 0f : Mathf.Lerp(-0.08f, 0.70f, danger);
		Vector2 p = center + new Vector2(0f, 4f);
		DrawSetTransform(p, tilt, Vector2.One);
		// Saucer and cup body.
		DrawLine(new Vector2(-16f, 18f), new Vector2(16f, 18f), Muted, 2.0f);
		DrawColoredPolygon(CupPoly, Cup);
		DrawPolyline(CupPoly, CupShadow, 1.5f, true);
		// Coffee surface rises with stress to show "about to spill".
		float level = Mathf.Lerp(5f, -4f, danger);
		LiquidPoly[0] = new Vector2(-10f, level);
		LiquidPoly[1] = new Vector2(10f, level);
		LiquidPoly[2] = new Vector2(9f, 10f);
		LiquidPoly[3] = new Vector2(-9f, 10f);
		DrawColoredPolygon(LiquidPoly, Coffee);
		DrawLine(new Vector2(-9f, level), new Vector2(9f, level), CoffeeDark, 1.5f);
		// Handle.
		DrawArc(new Vector2(12f, 2f), 6f, -1.2f, 1.2f, 8, CupShadow, 1.8f);
		// Spill drops react when stress is high.
		if (danger > 0.55f)
		{
			float spillA = Mathf.InverseLerp(0.55f, 1.0f, danger);
			Color spill = new Color(Coffee.R, Coffee.G, Coffee.B, 0.55f + spillA * 0.45f);
			DrawCircle(new Vector2(16f, -8f - spillA * 2f), 2.0f + spillA * 1.4f, spill);
			DrawCircle(new Vector2(20f, -1f - spillA * 4f), 1.8f + spillA * 1.2f, spill);
			if (danger > 0.82f)
				DrawCircle(new Vector2(23f, 8f), 2.6f, spill);
		}
		// Steam when safe.
		if (danger < 0.55f)
		{
			Color steam = new Color(Cream.R, Cream.G, Cream.B, 0.25f + (1f - danger) * 0.35f);
			DrawArc(new Vector2(-4f, -14f), 3f, 3.3f, 5.8f, 6, steam, 1.2f);
			DrawArc(new Vector2(3f, -17f), 3f, 3.3f, 5.8f, 6, steam, 1.2f);
		}
		DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
	}

	private void DrawStopIcon(Vector2 center)
	{
		// Briefcase/stop-sign hybrid: official stop request.
		float pulse = _state == "EARNED" ? 1f : _amount;
		Color sign = _state == "MISSED" ? Red : (_state == "EARNED" ? Teal : Gold);
		StopOctPoly[0] = new Vector2(center.X - 8f, center.Y - 18f);
		StopOctPoly[1] = new Vector2(center.X + 8f, center.Y - 18f);
		StopOctPoly[2] = new Vector2(center.X + 18f, center.Y - 8f);
		StopOctPoly[3] = new Vector2(center.X + 18f, center.Y + 8f);
		StopOctPoly[4] = new Vector2(center.X + 8f, center.Y + 18f);
		StopOctPoly[5] = new Vector2(center.X - 8f, center.Y + 18f);
		StopOctPoly[6] = new Vector2(center.X - 18f, center.Y + 8f);
		StopOctPoly[7] = new Vector2(center.X - 18f, center.Y - 8f);
		DrawColoredPolygon(StopOctPoly, new Color(sign.R, sign.G, sign.B, 0.18f));
		DrawPolyline(StopOctPoly, sign, 2.0f, true);
		DrawLine(new Vector2(center.X - 8f, center.Y - 2f), new Vector2(center.X + 8f, center.Y - 2f), Cream, 2.2f);
		DrawRect(new Rect2(center.X - 14f, center.Y + 2f, 28f, 14f), new Color(Cream.R, Cream.G, Cream.B, 0.12f));
		DrawRect(new Rect2(center.X - 14f, center.Y + 2f, 28f, 14f), Cream, false, 1.5f);
		DrawRect(new Rect2(center.X - 4f, center.Y + 2f, 8f, 4f), Cream, false, 1.0f);
		// Progress ring shows how close to the stop.
		DrawArc(center, 22f, -Mathf.Pi * 0.5f, -Mathf.Pi * 0.5f + Mathf.Tau * pulse, 20, sign, 2.0f);
	}

	private void DrawSlideIcon(Vector2 center)
	{
		// Camera slide / photo moment: a little camera with a sliding tray.
		float slide = AccessibilitySettings.ReducedMotion ? 0f : Mathf.Lerp(-8f, 8f, _amount);
		Color accent = _state == "MISSED" ? Red : (_state == "EARNED" ? Teal : Gold);
		DrawRect(new Rect2(center.X - 18f, center.Y - 8f, 36f, 24f), new Color(Cream.R, Cream.G, Cream.B, 0.10f));
		DrawRect(new Rect2(center.X - 18f, center.Y - 8f, 36f, 24f), Cream, false, 1.6f);
		DrawRect(new Rect2(center.X - 8f, center.Y - 13f, 16f, 6f), Cream, false, 1.2f);
		DrawCircle(center + new Vector2(0f, 4f), 7f, new Color(accent.R, accent.G, accent.B, 0.22f));
		DrawArc(center + new Vector2(0f, 4f), 7f, 0f, Mathf.Tau, 16, accent, 2.0f);
		DrawCircle(center + new Vector2(0f, 4f), 2.5f, Cream);
		// Sliding film tray reacts to amount.
		DrawRect(new Rect2(center.X - 14f + slide, center.Y + 18f, 20f, 4f), accent);
		DrawLine(new Vector2(center.X - 20f, center.Y + 24f), new Vector2(center.X + 20f, center.Y + 24f), Muted, 1.0f);
		if (_state == "EARNED")
			DrawCircle(new Vector2(center.X + 13f, center.Y - 3f), 2.2f, Teal);
	}

	private void DrawGearIcon(Vector2 center)
	{
		// Gear with stress wobble shown by rotation and warning ticks.
		float stress = _state == "MISSED" ? 1f : _amount;
		float angle = AccessibilitySettings.ReducedMotion ? 0f : Mathf.Lerp(-0.2f, 0.45f, stress);
		Color accent = stress > 0.72f ? Red : (_state == "EARNED" ? Teal : Gold);
		DrawSetTransform(center, angle, Vector2.One);
		for (int i = 0; i < 8; i++)
		{
			float a = i * Mathf.Tau / 8f;
			Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
			DrawRect(new Rect2(dir * 10f - new Vector2(3f, 3f), new Vector2(6f, 6f)), Muted);
		}
		DrawCircle(Vector2.Zero, 11f, new Color(0.20f, 0.19f, 0.24f, 1.0f));
		DrawArc(Vector2.Zero, 11f, 0f, Mathf.Tau, 20, Cream, 2.0f);
		DrawCircle(Vector2.Zero, 4f, accent);
		DrawArc(Vector2.Zero, 15f, -Mathf.Pi * 0.5f, -Mathf.Pi * 0.5f + Mathf.Tau * stress, 24, accent, 2.2f);
		DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
		if (stress > 0.6f)
		{
			DrawLine(new Vector2(center.X + 16f, center.Y - 18f), new Vector2(center.X + 16f, center.Y - 8f), Red, 1.8f);
			DrawCircle(new Vector2(center.X + 16f, center.Y - 5f), 1.2f, Red);
		}
	}

	private void DrawCakeIcon(Vector2 center)
	{
		// Cake tilts as stress rises; intact when earned/safe.
		float stress = _state == "MISSED" ? 1f : _amount;
		float tilt = AccessibilitySettings.ReducedMotion ? 0f : Mathf.Lerp(-0.05f, 0.45f, stress);
		Vector2 p = center + new Vector2(0f, 6f);
		DrawSetTransform(p, tilt, Vector2.One);
		DrawRect(new Rect2(-18f, -2f, 36f, 18f), new Color(0.95f, 0.88f, 0.78f, 1.0f));
		DrawRect(new Rect2(-18f, -2f, 36f, 18f), CoffeeDark, false, 1.4f);
		DrawRect(new Rect2(-18f, -14f, 36f, 12f), new Color(0.98f, 0.84f, 0.86f, 1.0f));
		DrawRect(new Rect2(-18f, -14f, 36f, 12f), CoffeeDark, false, 1.4f);
		// Icing drips.
		for (int i = 0; i < 5; i++)
		{
			float x = -14f + i * 7f;
			DrawLine(new Vector2(x, -2f), new Vector2(x, 2f + (i % 2) * 2f), new Color(0.98f, 0.84f, 0.86f, 1.0f), 2.0f);
		}
		// Candle.
		DrawRect(new Rect2(-2f, -24f, 4f, 10f), Cream);
		Color flame = stress > 0.75f ? Red : Gold;
		DrawCircle(new Vector2(0f, -27f - (1f - stress) * 1.5f), 2.8f, flame);
		if (stress > 0.7f)
		{
			// Sliding slice warns of cake disaster.
			DrawLine(new Vector2(10f, -14f), new Vector2(16f, -20f), Red, 1.5f);
			DrawLine(new Vector2(16f, -20f), new Vector2(20f, -4f), Red, 1.2f);
		}
		DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
	}

	private void DrawQuietIcon(Vector2 center)
	{
		// Speaker with mute slash; quietness degrades as amount rises.
		float noise = _state == "MISSED" ? 1f : _amount;
		Color accent = noise > 0.7f ? Red : (_state == "EARNED" ? Teal : Gold);
		QuietBodyPoly[0] = new Vector2(center.X - 16f, center.Y - 6f);
		QuietBodyPoly[1] = new Vector2(center.X - 6f, center.Y - 6f);
		QuietBodyPoly[2] = new Vector2(center.X + 4f, center.Y - 16f);
		QuietBodyPoly[3] = new Vector2(center.X + 4f, center.Y + 16f);
		QuietBodyPoly[4] = new Vector2(center.X - 6f, center.Y + 6f);
		QuietBodyPoly[5] = new Vector2(center.X - 16f, center.Y + 6f);
		DrawColoredPolygon(QuietBodyPoly, new Color(Cream.R, Cream.G, Cream.B, 0.12f));
		DrawPolyline(QuietBodyPoly, Cream, 1.6f, true);
		// Sound waves grow with noise amount.
		for (int i = 0; i < 3; i++)
		{
			float threshold = i * 0.28f;
			float a = noise > threshold ? Mathf.InverseLerp(threshold, threshold + 0.28f, noise) : 0.15f;
			Color wave = new Color(accent.R, accent.G, accent.B, 0.20f + a * 0.75f);
			DrawArc(new Vector2(center.X + 6f, center.Y), 5f + i * 5f, -0.8f, 0.8f, 8, wave, 1.8f);
		}
		// Mute slash when calm/earned.
		if (noise < 0.45f || _state == "EARNED")
		{
			Color slash = _state == "EARNED" ? Teal : Gold;
			DrawLine(new Vector2(center.X - 12f, center.Y + 14f), new Vector2(center.X + 18f, center.Y - 14f), slash, 2.2f);
		}
	}

	private void DrawEscapeIcon(Vector2 center)
	{
		// Door with an arrow escaping; progress fills toward exit.
		float progress = Mathf.Clamp(_amount, 0f, 1f);
		Color accent = _state == "MISSED" ? Red : (_state == "EARNED" ? Teal : Gold);
		DrawRect(new Rect2(center.X - 16f, center.Y - 18f, 18f, 36f), new Color(Cream.R, Cream.G, Cream.B, 0.08f));
		DrawRect(new Rect2(center.X - 16f, center.Y - 18f, 18f, 36f), Cream, false, 1.6f);
		DrawCircle(new Vector2(center.X - 2f, center.Y + 1f), 1.6f, Gold);
		// Exit arrow grows/brighter with progress.
		float arrowX = center.X - 2f + progress * 8f;
		Color arrow = new Color(accent.R, accent.G, accent.B, 0.45f + progress * 0.55f);
		DrawLine(new Vector2(arrowX, center.Y), new Vector2(arrowX + 18f, center.Y), arrow, 2.4f);
		DrawLine(new Vector2(arrowX + 12f, center.Y - 5f), new Vector2(arrowX + 18f, center.Y), arrow, 2.2f);
		DrawLine(new Vector2(arrowX + 12f, center.Y + 5f), new Vector2(arrowX + 18f, center.Y), arrow, 2.2f);
		// Little runner dot moves with progress.
		DrawCircle(new Vector2(center.X - 8f + progress * 10f, center.Y + 10f), 2.2f, Cream);
		DrawLine(new Vector2(center.X - 8f + progress * 10f, center.Y + 12f), new Vector2(center.X - 10f + progress * 10f, center.Y + 18f), Cream, 1.4f);
		DrawLine(new Vector2(center.X - 8f + progress * 10f, center.Y + 12f), new Vector2(center.X - 4f + progress * 10f, center.Y + 17f), Cream, 1.4f);
	}

	private Color AccentForState()
	{
		return _state switch
		{
			"EARNED" => Teal,
			"MISSED" => Red,
			_ => Gold
		};
	}

	private static string NormalizeKind(string kind)
	{
		if (string.IsNullOrWhiteSpace(kind))
			return "COFFEE";
		string normalized = kind.Trim().ToUpperInvariant();
		return normalized switch
		{
			"COFFEE" or "STOP" or "SLIDE" or "GEAR" or "CAKE" or "QUIET" or "ESCAPE" => normalized,
			_ => normalized
		};
	}

	private static string NormalizeState(string state)
	{
		if (string.IsNullOrWhiteSpace(state))
			return "OFFERED";
		string normalized = state.Trim().ToUpperInvariant();
		return normalized switch
		{
			"OFFERED" or "EARNED" or "MISSED" => normalized,
			_ => "OFFERED"
		};
	}

	private static string DefaultPrompt(string kind)
	{
		return kind switch
		{
			"COFFEE" => "KEEP THE CUP STEADY",
			"STOP" => "MAKE THE CLEAN STOP",
			"SLIDE" => "NAIL THE SMOOTH SLIDE",
			"GEAR" => "HOLD THE GEAR STEADY",
			"CAKE" => "KEEP THE CAKE LEVEL",
			"QUIET" => "KEEP IT QUIET",
			"ESCAPE" => "MAKE THE CLEAN ESCAPE",
			_ => "KEEP IT STEADY"
		};
	}
}
