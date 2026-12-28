using Godot;

/// <summary>
/// Pooled, purely cosmetic cab debris. Pieces are plain meshes simulated on the
/// main thread, so <see cref="Throw"/> is safe to call from a physics callback:
/// it never creates nodes, touches the physics server or adds lights.
/// </summary>
internal partial class CabDebris : Node3D
{
    private const int MaxPieces = 6;
    private const float Gravity = 22.0f;
    private const float MetalLifetime = 2.0f;
    private const float GlassLifetime = 1.6f;

    private sealed class Piece
    {
        public MeshInstance3D Node;
        public Basis Basis;
        public Vector3 Position;
        public Vector3 Velocity;
        public Vector3 SpinAxis = Vector3.Right;
        public float SpinSpeed;
        public float GroundY;
        public float Radius;
        public float Age;
        public float Life;
        public float GravityScale;
        public float Restitution;
        public float Drag;
        public bool Active;
    }

    private Piece[] _pieces;
    private Mesh _shards;
    private int _nextPiece;

    private readonly RandomNumberGenerator _random = new();

    public override void _Ready()
    {
        // Cosmetic debris freezes with the game; Clear() handles resets.
        ProcessMode = ProcessModeEnum.Pausable;
        _random.Randomize();
        _shards = GlassSpray.Build();

        if (_pieces == null)
        {
            _pieces = new Piece[MaxPieces];
            for (int i = 0; i < _pieces.Length; i++)
            {
                var node = new MeshInstance3D
                {
                    Name = $"CabDebrisPiece{i}",
                    Visible = false,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                };
                AddChild(node);
                // Debris must not follow the kart, especially while it tumbles.
                node.TopLevel = true;
                _pieces[i] = new Piece { Node = node };
            }
        }

        SetProcess(false);
    }

    /// <summary>
    /// Launches one pooled piece. <paramref name="source"/> is the world pose of
    /// the piece's pivot, <paramref name="velocity"/> the inherited vehicle
    /// velocity and <paramref name="away"/> a world-space unit direction.
    /// </summary>
    public void Throw(Mesh mesh, Material material, Transform3D source, Vector3 velocity, Vector3 away, float speed, bool glass, Vector3 inheritedSpin = default)
    {
        // Called from _IntegrateForces: never build or free nodes here.
        if (mesh == null || _pieces == null)
            return;

        Piece piece = _pieces[_nextPiece];
        _nextPiece = (_nextPiece + 1) % _pieces.Length;

        Vector3 launchAway = away.LengthSquared() > 0.0001f ? away.Normalized() : Vector3.Up;
        float launchSpeed = Mathf.Clamp(speed, 0.0f, 30.0f) * 0.42f;
        Vector3 jitter = new Vector3(_random.Randf() - 0.5f, _random.Randf() * 0.5f, _random.Randf() - 0.5f)
            * (glass ? 1.2f : 0.6f);
        Vector3 axis = new Vector3(_random.Randf() - 0.5f, _random.Randf() - 0.5f, _random.Randf() - 0.5f);

        piece.Node.Mesh = glass ? _shards : mesh;
        piece.Node.MaterialOverride = material;
        piece.Node.Visible = true;
        piece.Basis = source.Basis;
        piece.Position = source.Origin;
        piece.Velocity = velocity + launchAway * launchSpeed + Vector3.Up * (glass ? 2.2f : 1.35f) + jitter;
        piece.SpinAxis = axis.LengthSquared() > 0.0001f ? axis.Normalized() : Vector3.Right;
        piece.SpinSpeed = Mathf.Clamp(speed * 0.55f + _random.Randf() * 4.0f, 2.5f, 22.0f) * (glass ? 1.5f : 1.0f);
        if (inheritedSpin != Vector3.Zero)
        {
            Vector3 combined = piece.SpinAxis * piece.SpinSpeed + inheritedSpin;
            piece.SpinSpeed = combined.Length();
            if (piece.SpinSpeed > .001f) piece.SpinAxis = combined / piece.SpinSpeed;
        }
        // Cosmetic fragments only live for two seconds. Keep the local road
        // plane at launch, without per-fragment queries against cars or props.
        piece.GroundY = GlobalPosition.Y - .21f;
        piece.Radius = glass ? 0.05f : 0.13f;
        piece.Age = 0.0f;
        piece.Life = glass ? GlassLifetime : MetalLifetime;
        piece.GravityScale = glass ? 0.55f : 1.0f;
        piece.Restitution = glass ? 0.30f : 0.20f;
        piece.Drag = glass ? 0.85f : 0.12f;
        piece.Active = true;
        piece.Node.GlobalTransform = new Transform3D(glass ? piece.Basis.Scaled(Vector3.One * .2f) : piece.Basis, piece.Position);
        SetProcess(true);
    }

    /// <summary>Stops every piece. Call on round reset, vehicle option change or teardown.</summary>
    public void Clear()
    {
        if (_pieces != null)
        {
            for (int i = 0; i < _pieces.Length; i++)
                Deactivate(_pieces[i]);
        }
        _nextPiece = 0;
        SetProcess(false);
    }

    public override void _Process(double delta)
    {
        if (_pieces == null)
            return;

        float dt = (float)delta;
        if (dt <= 0.0f)
            return;

        int active = 0;
        for (int i = 0; i < _pieces.Length; i++)
        {
            Piece piece = _pieces[i];
            if (!piece.Active)
                continue;

            piece.Age += dt;
            if (piece.Age >= piece.Life)
            {
                Deactivate(piece);
                continue;
            }

            piece.Velocity.Y -= Gravity * piece.GravityScale * dt;
            piece.Velocity -= piece.Velocity * (piece.Drag * dt);
            piece.Position += piece.Velocity * dt;

            {
                float floor = piece.GroundY + piece.Radius;
                if (piece.Position.Y <= floor)
                {
                    piece.Position.Y = floor;
                    if (piece.Velocity.Y < 0.0f)
                    {
                        float impact = -piece.Velocity.Y;
                        piece.Velocity.Y = impact * piece.Restitution;
                        piece.Velocity.X *= 0.68f;
                        piece.Velocity.Z *= 0.68f;
                        piece.SpinSpeed *= 0.72f;
                        if (piece.Velocity.Y < 0.55f)
                            piece.Velocity.Y = 0.0f;
                    }
                    else if (piece.Velocity.Y <= 0.05f)
                    {
                        // Settled: slide to a stop instead of buzzing on the ground.
                        piece.Velocity.Y = 0.0f;
                        float decel = 8.0f * dt;
                        piece.Velocity.X = Mathf.MoveToward(piece.Velocity.X, 0.0f, decel);
                        piece.Velocity.Z = Mathf.MoveToward(piece.Velocity.Z, 0.0f, decel);
                        piece.SpinSpeed = Mathf.MoveToward(piece.SpinSpeed, 0.0f, 9.0f * dt);
                    }
                }
            }

            if (piece.SpinSpeed > 0.01f)
            {
                piece.Basis = piece.Basis.Rotated(piece.SpinAxis, piece.SpinSpeed * dt);
                piece.SpinSpeed = Mathf.MoveToward(piece.SpinSpeed, 0.0f, 2.0f * dt);
            }

            // Ease the piece out: full size for the first frames, gone at end of life.
            float remain = 1.0f - piece.Age / piece.Life;
            float shrink = remain * remain * (3.0f - 2.0f * remain);
            // Fan shards out from the origin before the cluster falls away.
            if (piece.Node.Mesh == _shards)
                shrink *= Mathf.Lerp(.2f, 1.32f, Mathf.Min(piece.Age * 4f, 1f));
            piece.Node.GlobalTransform = new Transform3D(piece.Basis.Scaled(Vector3.One * shrink), piece.Position);
            active++;
        }

        if (active == 0)
            SetProcess(false);
    }

    public override void _ExitTree()
    {
        Clear();
    }

    private static void Deactivate(Piece piece)
    {
        if (piece == null || !piece.Active)
            return;

        piece.Active = false;
        if (GodotObject.IsInstanceValid(piece.Node))
        {
            piece.Node.Visible = false;
            piece.Node.Mesh = null;
            piece.Node.MaterialOverride = null;
        }
    }
}
