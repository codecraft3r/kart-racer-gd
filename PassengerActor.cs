using Godot;
using System.Collections.Generic;

/// <summary>
/// Lightweight procedural passenger used for pickup, ride, and drop-off presentation.
/// The gameplay passenger remains authoritative in Kart; this node only makes its state visible.
/// </summary>
public partial class PassengerActor : Node3D
{
	private Node3D _art;
	private static readonly StringName SwingParameter = "swing";
	private ShaderMaterial _animMaterial;
	private Vector3 _start;
	private Vector3 _target;
	private Transform3D _curbTransform;
	private float _boardingProgress;
	private float _phase;
	private bool _isBoarding;
	private bool _isExiting;

	public void Build(Color color, string labelText, float phaseOffset = 0.0f)
	{
		_phase = phaseOffset;
		_curbTransform = Transform;
		_art = new Node3D { Name = "PassengerArt" };
		AddChild(_art);

		// The tourist body is built as one shared cached indexed mesh per bounded style
		// variation. Limb swing is driven by shader UV/pivot encoding, so each fare is one
		// MeshInstance3D (plus the tag) instead of per-limb nodes.
		_animMaterial = TouristVisual.Build(_art, color, labelText, phaseOffset);
		var tag = new Label3D
		{
			Name = "PassengerTag",
			Text = labelText,
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			NoDepthTest = true,
			PixelSize = 0.009f,
			FontSize = 38,
			OutlineSize = 4,
			Modulate = color,
			Position = new Vector3(0, PassengerRig.Height + 0.18f, 0)
		};
		tag.Font = GD.Load<Font>("res://assets/fonts/VT323-Regular.ttf");
		_art.AddChild(tag);
	}

	public void SetBoarding(Kart kart, float progress)
	{
		if (kart == null || !GodotObject.IsInstanceValid(kart)) return;
		if (!_isBoarding)
		{
			_isBoarding = true;
			_start = GlobalPosition;
		}
		_boardingProgress = progress;
		if (progress < 0.9f)
			Visible = true;
		_target = kart.GlobalPosition - kart.GlobalTransform.Basis.X * 0.72f + kart.GlobalTransform.Basis.Z * 0.1f;
	}

	/// <summary>Returns a waiting passenger to its original curb pose so the pickup can restart.</summary>
	public void ResetToCurb()
	{
		_isBoarding = false;
		_isExiting = false;
		_boardingProgress = 0.0f;
		Transform = _curbTransform;
		Visible = true;
	}

	internal void TakeSeat(int cab)
	{
		// The starter has an open cockpit with the driver at x=+0.29.
		// Other cabins share the same passenger side but have lower roof lines.
		float size = cab == 0 ? 0.85f : cab == 3 ? 0.49f : 0.57f;
		Scale = Vector3.One * size;
		Position = new Vector3(-0.32f, cab == 0 ? -0.11f : 0.13f, cab == 0 ? 0.025f : 0.12f);
		_art.GetNode<Label3D>("PassengerTag").Visible = false;
		_animMaterial.SetShaderParameter("seated", true);
		SetProcess(false);
	}

	public void ExitFrom(Kart kart)
	{
		_animMaterial.SetShaderParameter("seated", false);
		SetProcess(true);
		_isExiting = true;
		var tag = _art?.GetNodeOrNull<Label3D>("PassengerTag");
		if (tag != null)
		{
			tag.Text = "THANKS!";
			tag.Visible = true;
			tag.Modulate = new Color(1.0f, 0.82f, 0.2f);
		}
		_start = GlobalPosition;
		// ReleaseCabinPassenger places us outside the negative-X door. Keep walking
		// out on that side even if the driver pulls away during the animation.
		_target = _start - kart.GlobalBasis.X * 3.0f - kart.GlobalBasis.Z * 0.5f;
	}

	public override void _Process(double delta)
	{
		float time = (float)Time.GetTicksMsec() * 0.001f + _phase;
		bool walking = _isBoarding || _isExiting;
		float swing = Mathf.Sin(time * (walking ? 11.0f : 1.8f)) * (walking ? 0.62f : 0.05f);
		// Per-passenger state only: one material uniform set, no per-frame allocations.
		_animMaterial?.SetShaderParameter(SwingParameter, swing);
		if (_art != null)
		{
			float stride = walking ? Mathf.Abs(Mathf.Sin(time * 11.0f)) * 0.022f : Mathf.Sin(time * 2.4f) * 0.012f;
			_art.Position = new Vector3(0, stride, 0);
		}

		if (_isBoarding)
		{
			float t = Mathf.SmoothStep(0.0f, 1.0f, Mathf.Clamp(_boardingProgress * 1.25f, 0.0f, 1.0f));
			GlobalPosition = _start.Lerp(_target, t);
			if (GlobalPosition.DistanceSquaredTo(_target) > 0.001f)
				LookAt(_target, Vector3.Up, true);
			if (_boardingProgress >= 0.9f)
				Visible = false;
		}
		else if (_isExiting)
		{
			GlobalPosition = GlobalPosition.MoveToward(_target, (float)delta * 3.3f);
			if (GlobalPosition.DistanceSquaredTo(_target) < 0.15f * 0.15f)
				QueueFree();
			else
				LookAt(_target, Vector3.Up, true);
		}
	}

	/// <summary>
	/// In-file tourist body builder. The whole tourist (body, hat, shades, limbs) is baked
	/// into one vertex-coloured indexed surface with UV-encoded limb pivots. A shared mesh is
	/// cached per bounded style variation; each passenger gets one ShaderMaterial for swing.
	/// </summary>
	private static class TouristVisual
	{
		private const int LimbBody = 0;
		private const int LimbLeftLeg = 1;
		private const int LimbRightLeg = 2;
		private const int LimbLeftArm = 3;
		private const int LimbRightArm = 4;
		private const int MaxCacheEntries = 96;

		private static readonly Color Gold = new(0.95f, 0.72f, 0.25f);
		private static readonly Color Straw = new(0.87f, 0.74f, 0.45f);
		private static readonly Color Ink = new(0.07f, 0.06f, 0.10f);

		// A warm, readable range rather than one repeated mannequin tone.
		private static readonly Color[] SkinTones =
		{
			new Color(0.97f, 0.79f, 0.66f),
			new Color(0.90f, 0.68f, 0.50f),
			new Color(0.79f, 0.55f, 0.37f),
			new Color(0.61f, 0.39f, 0.25f),
			new Color(0.42f, 0.26f, 0.17f),
			new Color(0.30f, 0.18f, 0.12f),
		};

		private static readonly Color[] HairColors =
		{
			new Color(0.09f, 0.07f, 0.06f),
			new Color(0.25f, 0.14f, 0.08f),
			new Color(0.47f, 0.30f, 0.13f),
			new Color(0.72f, 0.61f, 0.40f),
			new Color(0.74f, 0.74f, 0.72f),
			new Color(0.37f, 0.11f, 0.09f),
		};

		private static readonly Color[] ShoeColors =
		{
			new Color(0.95f, 0.94f, 0.90f),
			new Color(0.54f, 0.35f, 0.19f),
			new Color(0.09f, 0.08f, 0.11f),
		};

		private static readonly Dictionary<long, ArrayMesh> MeshCache = new();
		private static readonly Queue<long> Keys = new();
		private static Shader _passengerShader;

		private sealed class Style
		{
			public int Archetype;
			public Color Skin;
			public Color Hair;
			public Color Shirt;
			public Color Shorts;
			public Color Accent;
			public Color Shoe;
			public int SkinIndex;
			public int HairIndex;
			public int ShoeIndex;
		}

		public static ShaderMaterial Build(Node3D parent, Color fareColor, string label, float phase)
		{
			int seed = StableHash(label, fareColor, phase);
			int skinIndex = PositiveMod(seed / 5, SkinTones.Length);
			int hairIndex = PositiveMod(seed / 11, HairColors.Length);
			int shoeIndex = PositiveMod(seed / 13, ShoeColors.Length);
			var style = new Style
			{
				Archetype = PositiveMod(seed, 4),
				Skin = SkinTones[skinIndex],
				Hair = HairColors[hairIndex],
				Shirt = TunedColor(fareColor, seed, 0.0f),
				Shorts = TunedColor(fareColor, seed, 0.47f),
				Accent = TunedColor(fareColor, seed, 0.72f + PositiveMod(seed, 5) * 0.018f),
				Shoe = ShoeColors[shoeIndex],
				SkinIndex = skinIndex,
				HairIndex = hairIndex,
				ShoeIndex = shoeIndex,
			};

			ArrayMesh mesh = GetOrBuildMesh(style);
			var material = new ShaderMaterial
			{
				Shader = _passengerShader ??= GD.Load<Shader>("res://assets/shader/passenger.gdshader"),
			};
			material.SetShaderParameter(SwingParameter, 0.0f);

			parent.AddChild(new MeshInstance3D
			{
				Name = "TouristBody",
				Mesh = mesh,
				MaterialOverride = material,
			});
			return material;
		}

		private static ArrayMesh GetOrBuildMesh(Style s)
		{
			long key = MakeKey(s);
			if (MeshCache.TryGetValue(key, out ArrayMesh cached) && GodotObject.IsInstanceValid(cached))
				return cached;

			if (MeshCache.Count >= MaxCacheEntries)
				MeshCache.Remove(Keys.Dequeue());

			using var st = new SurfaceTool();
			st.Begin(Mesh.PrimitiveType.Triangles);

			AddBody(st, s);
			AddHead(st, s);
			AddHair(st, s);
			AddHat(st, s);
			AddShades(st, s);
			AddLimbs(st, s);

			st.Index();
			ArrayMesh mesh = st.Commit();
			MeshCache[key] = mesh;
			Keys.Enqueue(key);
			return mesh;
		}

		private static long MakeKey(Style s)
		{
			long k = s.Archetype & 3;
			k |= (long)(s.SkinIndex & 7) << 2;
			k |= (long)(s.HairIndex & 7) << 5;
			k |= (long)(s.ShoeIndex & 3) << 8;
			k |= (long)Q4(s.Shirt) << 10;
			k |= (long)Q4(s.Shorts) << 22;
			k |= (long)Q4(s.Accent) << 34;
			return k;
		}

		private static int Q4(Color c)
		{
			int r = Mathf.Clamp(Mathf.RoundToInt(c.R * 15.0f), 0, 15);
			int g = Mathf.Clamp(Mathf.RoundToInt(c.G * 15.0f), 0, 15);
			int b = Mathf.Clamp(Mathf.RoundToInt(c.B * 15.0f), 0, 15);
			return (r << 8) | (g << 4) | b;
		}

		private static void AddBody(SurfaceTool st, Style s)
		{
			switch (s.Archetype)
			{
				case 0: AddSightseer(st, s); break;
				case 1: AddDiva(st, s); break;
				case 2: AddCruiser(st, s); break;
				default: AddRetiree(st, s); break;
			}
		}

		// Slim, practical sightseer: high-waisted shorts, tucked shirt, fanny pack.
		private static void AddSightseer(SurfaceTool st, Style s)
		{
			AddBox(st, new Vector3(0, 0.885f, 0), new Vector3(0.285f, 0.15f, 0.185f), s.Shorts);
			AddBox(st, new Vector3(-0.073f, 0.805f, 0), new Vector3(0.125f, 0.075f, 0.175f), s.Shorts);
			AddBox(st, new Vector3(0.073f, 0.805f, 0), new Vector3(0.125f, 0.075f, 0.175f), s.Shorts);
			AddBox(st, new Vector3(0, 0.958f, 0), new Vector3(0.30f, 0.028f, 0.195f), s.Accent);
			AddBox(st, new Vector3(0, 1.02f, 0), new Vector3(0.275f, 0.12f, 0.17f), s.Shirt);
			AddBox(st, new Vector3(0, 1.145f, 0), new Vector3(0.315f, 0.15f, 0.18f), s.Shirt);
			AddBox(st, new Vector3(-0.185f, 1.21f, 0), new Vector3(0.075f, 0.055f, 0.155f), s.Shirt);
			AddBox(st, new Vector3(0.185f, 1.21f, 0), new Vector3(0.075f, 0.055f, 0.155f), s.Shirt);
			AddBox(st, new Vector3(-0.205f, 1.155f, 0), new Vector3(0.095f, 0.10f, 0.15f), s.Shirt);
			AddBox(st, new Vector3(0.205f, 1.155f, 0), new Vector3(0.095f, 0.10f, 0.15f), s.Shirt);
			AddBox(st, new Vector3(0, 1.243f, 0.01f), new Vector3(0.11f, 0.03f, 0.10f), s.Accent);
			AddBox(st, new Vector3(0, 1.06f, 0.092f), new Vector3(0.018f, 0.20f, 0.008f), s.Accent);
			AddBox(st, new Vector3(0, 0.952f, 0.115f), new Vector3(0.16f, 0.06f, 0.05f), s.Accent);
			AddBox(st, new Vector3(0, 0.952f, 0.143f), new Vector3(0.11f, 0.012f, 0.006f), s.Shorts.Darkened(0.5f));
		}

		// 80s glam: big hair, off-shoulder top, cinched waist and a flared mini skirt.
		private static void AddDiva(SurfaceTool st, Style s)
		{
			AddBox(st, new Vector3(0, 0.855f, 0), new Vector3(0.29f, 0.10f, 0.185f), s.Shorts);
			AddBox(st, new Vector3(0, 0.785f, 0), new Vector3(0.36f, 0.09f, 0.21f), s.Shorts);
			AddBox(st, new Vector3(0, 0.733f, 0), new Vector3(0.43f, 0.045f, 0.23f), s.Accent);
			AddBox(st, new Vector3(0, 0.955f, 0), new Vector3(0.215f, 0.09f, 0.145f), s.Shirt);
			AddBox(st, new Vector3(0, 1.09f, 0), new Vector3(0.30f, 0.19f, 0.18f), s.Shirt);
			AddBox(st, new Vector3(0, 1.215f, 0), new Vector3(0.17f, 0.035f, 0.13f), s.Skin);
			AddBox(st, new Vector3(-0.185f, 1.20f, 0), new Vector3(0.075f, 0.05f, 0.145f), s.Shirt);
			AddBox(st, new Vector3(0.185f, 1.20f, 0), new Vector3(0.075f, 0.05f, 0.145f), s.Shirt);
			AddBox(st, new Vector3(-0.21f, 1.175f, 0), new Vector3(0.105f, 0.095f, 0.16f), s.Shirt);
			AddBox(st, new Vector3(0.21f, 1.175f, 0), new Vector3(0.105f, 0.095f, 0.16f), s.Shirt);
			AddBox(st, new Vector3(0, 1.225f, 0.092f), new Vector3(0.14f, 0.02f, 0.02f), s.Accent);
			AddBox(st, new Vector3(0, 0.94f, 0), new Vector3(0.225f, 0.028f, 0.15f), Gold);
			AddBox(st, new Vector3(-0.111f, 1.335f, 0), new Vector3(0.012f, 0.06f, 0.012f), Gold);
			AddBox(st, new Vector3(0.111f, 1.335f, 0), new Vector3(0.012f, 0.06f, 0.012f), Gold);
			AddBox(st, new Vector3(0.31f, 0.87f, 0), new Vector3(0.10f, 0.14f, 0.05f), s.Accent);
			AddBox(st, new Vector3(0.285f, 1.06f, 0), new Vector3(0.018f, 0.30f, 0.018f), s.Accent);
		}

		// Broad cruise dad: open camp shirt over a tank, board shorts and a camera.
		private static void AddCruiser(SurfaceTool st, Style s)
		{
			AddBox(st, new Vector3(0, 0.875f, 0), new Vector3(0.32f, 0.17f, 0.19f), s.Shorts);
			AddBox(st, new Vector3(-0.083f, 0.785f, 0), new Vector3(0.145f, 0.08f, 0.18f), s.Shorts);
			AddBox(st, new Vector3(0.083f, 0.785f, 0), new Vector3(0.145f, 0.08f, 0.18f), s.Shorts);
			AddBox(st, new Vector3(0, 0.935f, 0.10f), new Vector3(0.10f, 0.015f, 0.01f), s.Accent);
			AddBox(st, new Vector3(0, 1.06f, 0), new Vector3(0.255f, 0.22f, 0.165f), s.Accent);
			AddBox(st, new Vector3(0, 1.10f, -0.09f), new Vector3(0.335f, 0.28f, 0.03f), s.Shirt);
			AddBox(st, new Vector3(-0.115f, 1.10f, 0.015f), new Vector3(0.085f, 0.28f, 0.175f), s.Shirt);
			AddBox(st, new Vector3(0.115f, 1.10f, 0.015f), new Vector3(0.085f, 0.28f, 0.175f), s.Shirt);
			AddBox(st, new Vector3(-0.185f, 1.205f, 0), new Vector3(0.08f, 0.06f, 0.17f), s.Shirt);
			AddBox(st, new Vector3(0.185f, 1.205f, 0), new Vector3(0.08f, 0.06f, 0.17f), s.Shirt);
			AddBox(st, new Vector3(-0.21f, 1.15f, 0), new Vector3(0.10f, 0.13f, 0.16f), s.Shirt);
			AddBox(st, new Vector3(0.21f, 1.15f, 0), new Vector3(0.10f, 0.13f, 0.16f), s.Shirt);
			AddBox(st, new Vector3(0, 1.20f, 0.075f), new Vector3(0.09f, 0.06f, 0.02f), s.Skin);
			AddBox(st, new Vector3(-0.075f, 1.235f, 0.075f), new Vector3(0.06f, 0.05f, 0.02f), s.Shirt, Roll(-0.3f));
			AddBox(st, new Vector3(0.075f, 1.235f, 0.075f), new Vector3(0.06f, 0.05f, 0.02f), s.Shirt, Roll(0.3f));
			AddBox(st, new Vector3(-0.115f, 1.04f, 0.104f), new Vector3(0.035f, 0.035f, 0.006f), s.Accent);
			AddBox(st, new Vector3(0.115f, 1.13f, 0.104f), new Vector3(0.028f, 0.028f, 0.006f), s.Accent);
			AddBox(st, new Vector3(0.115f, 1.00f, 0.104f), new Vector3(0.022f, 0.022f, 0.006f), s.Accent);
			AddBox(st, new Vector3(0, 1.00f, 0.115f), new Vector3(0.10f, 0.07f, 0.045f), Ink);
			AddBox(st, new Vector3(0, 1.00f, 0.145f), new Vector3(0.05f, 0.05f, 0.025f), new Color(0.04f, 0.05f, 0.07f));
			AddBox(st, new Vector3(-0.06f, 1.13f, 0.10f), new Vector3(0.012f, 0.16f, 0.012f), Ink, Roll(-0.35f));
			AddBox(st, new Vector3(0.06f, 1.13f, 0.10f), new Vector3(0.012f, 0.16f, 0.012f), Ink, Roll(0.35f));
		}

		// Flowing caftan, sash, lei and a big sun hat: the widest, softest silhouette.
		private static void AddRetiree(SurfaceTool st, Style s)
		{
			AddBox(st, new Vector3(0, 1.05f, 0), new Vector3(0.33f, 0.22f, 0.19f), s.Shirt);
			AddBox(st, new Vector3(0, 0.89f, 0), new Vector3(0.30f, 0.14f, 0.19f), s.Shirt);
			AddBox(st, new Vector3(0, 0.80f, 0), new Vector3(0.36f, 0.08f, 0.21f), s.Shirt);
			AddBox(st, new Vector3(0, 0.745f, 0), new Vector3(0.41f, 0.06f, 0.23f), s.Shirt);
			AddBox(st, new Vector3(0, 0.71f, 0), new Vector3(0.42f, 0.02f, 0.235f), s.Accent);
			AddBox(st, new Vector3(0, 0.95f, 0), new Vector3(0.31f, 0.035f, 0.20f), s.Accent);
			AddBox(st, new Vector3(-0.19f, 1.205f, 0), new Vector3(0.08f, 0.06f, 0.16f), s.Shirt);
			AddBox(st, new Vector3(0.19f, 1.205f, 0), new Vector3(0.08f, 0.06f, 0.16f), s.Shirt);
			AddBox(st, new Vector3(-0.225f, 1.10f, 0), new Vector3(0.12f, 0.20f, 0.17f), s.Shirt);
			AddBox(st, new Vector3(0.225f, 1.10f, 0), new Vector3(0.12f, 0.20f, 0.17f), s.Shirt);
			AddBox(st, new Vector3(-0.225f, 0.99f, 0), new Vector3(0.13f, 0.03f, 0.18f), s.Accent);
			AddBox(st, new Vector3(0.225f, 0.99f, 0), new Vector3(0.13f, 0.03f, 0.18f), s.Accent);
			AddBox(st, new Vector3(0, 1.19f, 0.10f), new Vector3(0.10f, 0.09f, 0.02f), s.Skin);
			AddBox(st, new Vector3(0, 1.17f, 0.112f), new Vector3(0.10f, 0.012f, 0.008f), Gold);
			for (int i = 0; i < 8; i++)
			{
				float angle = i * Mathf.Tau / 8.0f;
				Color flower = (i & 1) == 0
					? s.Accent
					: Color.FromHsv(Mathf.PosMod(s.Shirt.H + 0.55f, 1.0f), 0.65f, 0.98f);
				AddBox(st, new Vector3(Mathf.Cos(angle) * 0.125f, 1.235f + Mathf.Sin(i * 1.7f) * 0.006f, Mathf.Sin(angle) * 0.115f + 0.005f),
					new Vector3(0.038f, 0.030f, 0.038f), flower);
			}
		}

		private static void AddHead(SurfaceTool st, Style s)
		{
			Color lip = new(s.Skin.R * 0.82f, s.Skin.G * 0.42f, s.Skin.B * 0.42f);
			AddBox(st, new Vector3(0, 1.27f, 0), new Vector3(0.085f, 0.10f, 0.085f), s.Skin);
			AddBox(st, new Vector3(0, 1.40f, 0.002f), new Vector3(0.19f, 0.19f, 0.18f), s.Skin);
			AddBox(st, new Vector3(0, 1.33f, 0.012f), new Vector3(0.15f, 0.075f, 0.15f), s.Skin);
			AddBox(st, new Vector3(-0.10f, 1.385f, 0), new Vector3(0.018f, 0.045f, 0.035f), s.Skin);
			AddBox(st, new Vector3(0.10f, 1.385f, 0), new Vector3(0.018f, 0.045f, 0.035f), s.Skin);
			AddBox(st, new Vector3(0, 1.365f, 0.10f), new Vector3(0.032f, 0.045f, 0.028f), s.Skin);
			AddBox(st, new Vector3(0, 1.322f, 0.091f), new Vector3(0.045f, 0.012f, 0.008f), lip);
		}

		private static void AddHair(SurfaceTool st, Style s)
		{
			AddBox(st, new Vector3(0, 1.495f, -0.006f), new Vector3(0.205f, 0.06f, 0.19f), s.Hair);
			AddBox(st, new Vector3(0, 1.445f, -0.092f), new Vector3(0.20f, 0.12f, 0.04f), s.Hair);
			AddBox(st, new Vector3(-0.102f, 1.445f, -0.01f), new Vector3(0.018f, 0.10f, 0.14f), s.Hair);
			AddBox(st, new Vector3(0.102f, 1.445f, -0.01f), new Vector3(0.018f, 0.10f, 0.14f), s.Hair);

			switch (s.Archetype)
			{
				case 0: // neat side part
					AddBox(st, new Vector3(-0.045f, 1.518f, 0.045f), new Vector3(0.11f, 0.028f, 0.08f), s.Hair);
					break;
				case 1: // 80s volume
					AddBox(st, new Vector3(-0.125f, 1.47f, -0.01f), new Vector3(0.06f, 0.13f, 0.13f), s.Hair);
					AddBox(st, new Vector3(0.125f, 1.47f, -0.01f), new Vector3(0.06f, 0.13f, 0.13f), s.Hair);
					AddBox(st, new Vector3(0, 1.55f, -0.02f), new Vector3(0.23f, 0.09f, 0.17f), s.Hair);
					AddBox(st, new Vector3(0, 1.50f, -0.12f), new Vector3(0.16f, 0.16f, 0.08f), s.Hair);
					AddBox(st, new Vector3(0.10f, 1.535f, -0.10f), new Vector3(0.08f, 0.10f, 0.08f), s.Hair);
					break;
				case 2: // short and swept
					AddBox(st, new Vector3(0.03f, 1.525f, 0.04f), new Vector3(0.13f, 0.035f, 0.10f), s.Hair);
					AddBox(st, new Vector3(-0.06f, 1.51f, 0.05f), new Vector3(0.06f, 0.025f, 0.07f), s.Hair);
					break;
				default: // updo
					AddBox(st, new Vector3(0, 1.49f, 0.03f), new Vector3(0.19f, 0.05f, 0.15f), s.Hair);
					AddBox(st, new Vector3(0, 1.545f, -0.095f), new Vector3(0.11f, 0.10f, 0.10f), s.Hair);
					break;
			}
		}

		private static void AddHat(SurfaceTool st, Style s)
		{
			switch (s.Archetype)
			{
				case 0: // visor
					AddBox(st, new Vector3(0, 1.506f, 0), new Vector3(0.215f, 0.035f, 0.20f), s.Accent);
					AddBox(st, new Vector3(0, 1.514f, 0.13f), new Vector3(0.27f, 0.02f, 0.17f), s.Accent);
					break;
				case 1: // headband
					AddBox(st, new Vector3(0, 1.508f, 0.012f), new Vector3(0.21f, 0.028f, 0.185f), s.Accent);
					break;
				case 2: // bucket hat
					AddBox(st, new Vector3(0, 1.526f, 0.01f), new Vector3(0.33f, 0.018f, 0.33f), s.Accent);
					AddBox(st, new Vector3(0, 1.56f, 0), new Vector3(0.215f, 0.07f, 0.20f), s.Accent);
					AddBox(st, new Vector3(0, 1.603f, 0), new Vector3(0.18f, 0.03f, 0.17f), s.Accent);
					AddBox(st, new Vector3(0, 1.535f, 0), new Vector3(0.22f, 0.022f, 0.205f), s.Shirt);
					break;
				default: // wide straw brim
					AddBox(st, new Vector3(0, 1.536f, 0), new Vector3(0.47f, 0.02f, 0.47f), Straw);
					AddBox(st, new Vector3(0, 1.575f, 0), new Vector3(0.20f, 0.08f, 0.20f), Straw);
					AddBox(st, new Vector3(0, 1.62f, 0), new Vector3(0.16f, 0.03f, 0.16f), Straw);
					AddBox(st, new Vector3(0, 1.546f, 0), new Vector3(0.21f, 0.025f, 0.21f), s.Shirt);
					break;
			}
		}

		private static void AddShades(SurfaceTool st, Style s)
		{
			Color frame = s.Archetype == 1 ? Gold : Ink;
			Color lens = s.Archetype switch
			{
				1 => new Color(0.35f, 0.05f, 0.16f),
				3 => new Color(0.05f, 0.18f, 0.20f),
				_ => new Color(0.04f, 0.06f, 0.09f),
			};
			const float y = 1.405f;
			const float z = 0.093f;

			switch (s.Archetype)
			{
				case 0: // round shades
					AddBox(st, new Vector3(-0.052f, y, z), new Vector3(0.082f, 0.07f, 0.018f), frame);
					AddBox(st, new Vector3(0.052f, y, z), new Vector3(0.082f, 0.07f, 0.018f), frame);
					AddBox(st, new Vector3(-0.052f, y, z + 0.011f), new Vector3(0.066f, 0.056f, 0.008f), lens);
					AddBox(st, new Vector3(0.052f, y, z + 0.011f), new Vector3(0.066f, 0.056f, 0.008f), lens);
					AddBox(st, new Vector3(0, y + 0.012f, z), new Vector3(0.026f, 0.012f, 0.012f), frame);
					break;
				case 1: // cat-eye
					AddBox(st, new Vector3(-0.055f, y + 0.008f, z), new Vector3(0.09f, 0.052f, 0.018f), frame, Roll(-0.16f));
					AddBox(st, new Vector3(0.055f, y + 0.008f, z), new Vector3(0.09f, 0.052f, 0.018f), frame, Roll(0.16f));
					AddBox(st, new Vector3(-0.055f, y + 0.008f, z + 0.011f), new Vector3(0.074f, 0.038f, 0.008f), lens, Roll(-0.16f));
					AddBox(st, new Vector3(0.055f, y + 0.008f, z + 0.011f), new Vector3(0.074f, 0.038f, 0.008f), lens, Roll(0.16f));
					AddBox(st, new Vector3(0, y + 0.018f, z), new Vector3(0.026f, 0.01f, 0.012f), frame);
					break;
				case 2: // square shades
					AddBox(st, new Vector3(-0.053f, y, z), new Vector3(0.085f, 0.055f, 0.018f), frame);
					AddBox(st, new Vector3(0.053f, y, z), new Vector3(0.085f, 0.055f, 0.018f), frame);
					AddBox(st, new Vector3(-0.053f, y, z + 0.011f), new Vector3(0.071f, 0.042f, 0.008f), lens);
					AddBox(st, new Vector3(0.053f, y, z + 0.011f), new Vector3(0.071f, 0.042f, 0.008f), lens);
					AddBox(st, new Vector3(0, y + 0.006f, z), new Vector3(0.022f, 0.012f, 0.012f), frame);
					break;
				default: // oversized round
					AddBox(st, new Vector3(-0.055f, y, z), new Vector3(0.095f, 0.08f, 0.018f), frame);
					AddBox(st, new Vector3(0.055f, y, z), new Vector3(0.095f, 0.08f, 0.018f), frame);
					AddBox(st, new Vector3(-0.055f, y, z + 0.011f), new Vector3(0.079f, 0.064f, 0.008f), lens);
					AddBox(st, new Vector3(0.055f, y, z + 0.011f), new Vector3(0.079f, 0.064f, 0.008f), lens);
					AddBox(st, new Vector3(0, y + 0.014f, z), new Vector3(0.026f, 0.012f, 0.012f), frame);
					break;
			}

			// Temple arms rest over the ears.
			AddBox(st, new Vector3(-0.101f, y + 0.004f, z - 0.045f), new Vector3(0.008f, 0.01f, 0.09f), frame);
			AddBox(st, new Vector3(0.101f, y + 0.004f, z - 0.045f), new Vector3(0.008f, 0.01f, 0.09f), frame);
		}

		private static void AddLimbs(SurfaceTool st, Style s)
		{
			Vector3 leftLegPivot = new Vector3(-0.082f, 0.88f, 0);
			Vector3 rightLegPivot = new Vector3(0.082f, 0.88f, 0);
			AddLimbBox(st, leftLegPivot, new Vector3(0, -0.39f, 0), new Vector3(0.10f, 0.76f, 0.11f), s.Skin, LimbLeftLeg);
			AddLimbBox(st, leftLegPivot, new Vector3(0, -0.825f, 0.035f), new Vector3(0.115f, 0.11f, 0.21f), s.Shoe, LimbLeftLeg);
			AddLimbBox(st, rightLegPivot, new Vector3(0, -0.39f, 0), new Vector3(0.10f, 0.76f, 0.11f), s.Skin, LimbRightLeg);
			AddLimbBox(st, rightLegPivot, new Vector3(0, -0.825f, 0.035f), new Vector3(0.115f, 0.11f, 0.21f), s.Shoe, LimbRightLeg);

			Vector3 leftArmPivot = new Vector3(-0.215f, 1.205f, 0);
			Vector3 rightArmPivot = new Vector3(0.215f, 1.205f, 0);
			AddLimbBox(st, leftArmPivot, new Vector3(0, -0.17f, 0), new Vector3(0.075f, 0.34f, 0.085f), s.Skin, LimbLeftArm);
			AddLimbBox(st, leftArmPivot, new Vector3(0, -0.365f, 0), new Vector3(0.075f, 0.075f, 0.08f), s.Skin, LimbLeftArm);
			AddLimbBox(st, rightArmPivot, new Vector3(0, -0.17f, 0), new Vector3(0.075f, 0.34f, 0.085f), s.Skin, LimbRightArm);
			AddLimbBox(st, rightArmPivot, new Vector3(0, -0.365f, 0), new Vector3(0.075f, 0.075f, 0.08f), s.Skin, LimbRightArm);
		}

		private static void AddLimbBox(SurfaceTool st, Vector3 pivot, Vector3 localCenter, Vector3 size, Color color, int limbId)
		{
			AddBoxInternal(st, pivot + localCenter, size, color, null, limbId, pivot);
		}

		// Adds one box to the shared surface. Faces are wound clockwise from outside,
		// which is Godot's front-face order, and normals point outwards for lighting.
		private static void AddBox(SurfaceTool st, Vector3 center, Vector3 size, Color color, Basis? rotation = null)
		{
			AddBoxInternal(st, center, size, color, rotation, LimbBody, Vector3.Zero);
		}

		private static void AddBoxInternal(SurfaceTool st, Vector3 center, Vector3 size, Color color, Basis? rotation, int limbId, Vector3 pivot)
		{
			Basis basis = rotation ?? Basis.Identity;
			Vector3 half = size * 0.5f;
			Vector3 x = basis * new Vector3(half.X, 0, 0);
			Vector3 y = basis * new Vector3(0, half.Y, 0);
			Vector3 z = basis * new Vector3(0, 0, half.Z);

			AddQuad(st, center + z, x, y, color, limbId, pivot);
			AddQuad(st, center - z, -x, y, color, limbId, pivot);
			AddQuad(st, center + x, -z, y, color, limbId, pivot);
			AddQuad(st, center - x, z, y, color, limbId, pivot);
			AddQuad(st, center + y, x, -z, color, limbId, pivot);
			AddQuad(st, center - y, x, z, color, limbId, pivot);
		}

		private static void AddQuad(SurfaceTool st, Vector3 center, Vector3 u, Vector3 v, Color color, int limbId, Vector3 pivot)
		{
			Vector3 normal = u.Cross(v).Normalized();
			Vector3 a = center - u - v;
			Vector3 b = center - u + v;
			Vector3 c = center + u + v;
			Vector3 d = center + u - v;
			Vector2 uv = new Vector2(pivot.Z, limbId);
			Vector2 uv2 = new Vector2(pivot.X, pivot.Y);

			st.SetNormal(normal);
			st.SetColor(color);
			st.SetUV(uv);
			st.SetUV2(uv2);
			st.AddVertex(a);
			st.SetNormal(normal);
			st.SetColor(color);
			st.SetUV(uv);
			st.SetUV2(uv2);
			st.AddVertex(b);
			st.SetNormal(normal);
			st.SetColor(color);
			st.SetUV(uv);
			st.SetUV2(uv2);
			st.AddVertex(c);

			st.SetNormal(normal);
			st.SetColor(color);
			st.SetUV(uv);
			st.SetUV2(uv2);
			st.AddVertex(a);
			st.SetNormal(normal);
			st.SetColor(color);
			st.SetUV(uv);
			st.SetUV2(uv2);
			st.AddVertex(c);
			st.SetNormal(normal);
			st.SetColor(color);
			st.SetUV(uv);
			st.SetUV2(uv2);
			st.AddVertex(d);
		}

		private static Basis Roll(float angle) => new Basis(new Vector3(0, 0, 1), angle);

		private static int PositiveMod(int value, int modulo)
		{
			int result = value % modulo;
			return result < 0 ? result + modulo : result;
		}

		// Stable across runs: string.GetHashCode is randomised per process.
		private static int StableHash(string text, Color color, float phase)
		{
			unchecked
			{
				uint hash = 2166136261u;
				if (!string.IsNullOrEmpty(text))
				{
					foreach (char ch in text)
						hash = (hash ^ ch) * 16777619u;
				}
				hash = (hash ^ (uint)Mathf.RoundToInt(color.R * 255.0f)) * 16777619u;
				hash = (hash ^ (uint)Mathf.RoundToInt(color.G * 255.0f)) * 16777619u;
				hash = (hash ^ (uint)Mathf.RoundToInt(color.B * 255.0f)) * 16777619u;
				hash = (hash ^ (uint)Mathf.RoundToInt(phase * 1000.0f)) * 16777619u;
				return (int)(hash & 0x7FFFFFFFu);
			}
		}

		private static Color TunedColor(Color source, int seed, float hueShift)
		{
			float hue = source.S > 0.15f ? source.H : PositiveMod(seed, 360) / 360.0f;
			hue = Mathf.PosMod(hue + hueShift, 1.0f);
			return Color.FromHsv(hue, Mathf.Clamp(source.S, 0.55f, 0.92f), Mathf.Clamp(source.V, 0.72f, 0.98f));
		}
	}
}
