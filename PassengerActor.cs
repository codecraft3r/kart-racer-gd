using Godot;


/// <summary>
/// GPU-animated passenger used for pickup, ride, and drop-off presentation.
/// The gameplay passenger remains authoritative in Kart; this node only makes its state visible.
/// </summary>
public partial class PassengerActor : Node3D
{
	private Node3D _art;
	private static readonly StringName FrameParameter = "frame";
	private ShaderMaterial _animMaterial;
	private Vector3 _start;
	private Vector3 _target;
	private Transform3D _curbTransform;
	private float _boardingProgress;
	private float _phase;
	private bool _isBoarding;
	private bool _isExiting;
	internal bool Waving { get; set; }

	internal void Brace(float tilt)
	{
		if (_art != null && !_isExiting)
			_art.Rotation = new Vector3(0, 0, AccessibilitySettings.ReducedMotion ? 0 : Mathf.Clamp(tilt, -.15f, .15f));
	}
	private Color _fareColor = Colors.White;
	private string _defaultTagText = "";

	public void Build(Color color, string labelText, float phaseOffset = 0.0f, int appearance = 0)
	{
		_phase = phaseOffset;
		_fareColor = color;
		_defaultTagText = labelText;
		_curbTransform = Transform;
		_art = new Node3D { Name = "PassengerArt" };
		AddChild(_art);

		int seed = appearance == 0 ? (int)(GetInstanceId() % 100003UL) : appearance;
		_phase += (seed % 59) * .13f;
		var body = CrowdBody.Make(seed % 6, Color.FromHsv(((seed * 29) % 73) / 73f, .68f, .94f), ((seed * 13) % 31) / 30f, false);
		_animMaterial = body.material;
		_art.AddChild(new MeshInstance3D { Name = "Rider", Mesh = body.mesh, MaterialOverride = body.material });
		var tag = new Label3D
		{
			Name = "PassengerTag",
			Text = labelText,
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			NoDepthTest = true,
			PixelSize = 0.010f,
			FontSize = 40,
			OutlineSize = 8,
			OutlineModulate = new Color(0.05f, 0.02f, 0.06f, 0.95f),
			Modulate = color,
			Position = new Vector3(0, 2.08f, 0)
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
			var tag = _art?.GetNodeOrNull<Label3D>("PassengerTag");
			if (tag != null)
			{
				tag.Text = Mathf.PosMod(_phase, 1.0f) > 0.5f ? "HEY!" : "TAXI!";
				tag.Modulate = new Color(1.0f, 0.45f, 0.82f);
				tag.Visible = true;
			}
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
		if (_art != null) { _art.Position = Vector3.Zero; _art.Rotation = Vector3.Zero; }
		var tag = _art?.GetNodeOrNull<Label3D>("PassengerTag");
		if (tag != null)
		{
			tag.Text = _defaultTagText;
			tag.Modulate = _fareColor;
			tag.Visible = !string.IsNullOrEmpty(_defaultTagText);
		}
	}

	internal void TakeSeat(int cab)
	{
		// The starter has an open cockpit with the driver at x=+0.29.
		// Other cabins share the same passenger side but have lower roof lines.
		float size = cab == 0 ? 0.78f : cab == 3 ? 0.49f : 0.57f;
		Scale = Vector3.One * size;
		Position = new Vector3(-0.32f, cab == 0 ? -0.25f : 0.06f, cab == 0 ? 0.025f : 0.12f);
		_art.Position = Vector3.Zero;
		_art.Rotation = Vector3.Zero;
		_art.GetNode<Label3D>("PassengerTag").Visible = false;
		_animMaterial.SetShaderParameter(FrameParameter, 48f);
		SetProcess(false);
	}

	public void ExitFrom(Kart kart)
	{
		_animMaterial.SetShaderParameter(FrameParameter, 10f);
		SetProcess(true);
		_art.Rotation = Vector3.Zero;
		_isExiting = true;
		var tag = _art?.GetNodeOrNull<Label3D>("PassengerTag");
		if (tag != null)
		{
			tag.Text = Mathf.PosMod(_phase, 1.0f) > 0.5f ? "NICE!" : "THANKS!";
			tag.Visible = true;
			tag.Modulate = new Color(1.0f, 0.85f, 0.25f);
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
		bool still = AccessibilitySettings.ReducedMotion;
		float cycle = Mathf.PosMod(time, 8f);
		float frame = still ? 0f : walking ? 24f + Mathf.PosMod(time * 13f, 10f)
			: Waving ? 34f + Mathf.PosMod(time * 7f, 14f)
			: cycle < 2f && _defaultTagText == "HAIL" ? 34f + cycle * 7f
			: Mathf.PosMod(cycle * 5f, 10f);
		_animMaterial?.SetShaderParameter(FrameParameter, frame);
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

}
