using Godot;

/// The two static edge finishes need only one draw each across the streamed
/// road. The asphalt stays local to each chunk for per-object headlight culling.
internal sealed class HighwayEdges
{
    internal const float ShoulderWidth = 1.25f;
    private const float RailWidth = .35f;
    private const float RailHeight = .9f;

    internal static Vector3 BarrierSize(float length) => new(RailWidth, RailHeight, length);
    internal static Vector3 BarrierCenter(float width, float length, int side)
        => new(side * (width * .5f + ShoulderWidth + RailWidth * .5f), RailHeight * .5f, length * .5f);

    private readonly Node3D _root;
    private readonly MultiMesh _shoulders;
    private readonly MultiMesh _rails;
    private readonly float _length;
    private int _first = -1, _count = -1;

    internal HighwayEdges(Node3D parent, EndlessRoadSettings settings)
    {
        _length = settings.ChunkLength;
        float width = settings.LaneCount * settings.LaneWidth;
        int capacity = settings.ActiveChunksAhead + settings.ActiveChunksBehind + 1;
        _root = new Node3D
        {
            Name = "HighwayEdges", PhysicsInterpolationMode = Node.PhysicsInterpolationModeEnum.Off
        };
        parent.AddChild(_root);
        _shoulders = AddRow("Shoulders", capacity, new Vector3(ShoulderWidth, .05f, _length),
            SurfaceDetail.Sidewalk.Paving(new Color(.08f, .09f, .14f), .9f, .05f), GeometryInstance3D.ShadowCastingSetting.Off);
        _rails = AddRow("Barriers", capacity, BarrierSize(_length),
            SurfaceDetail.Rail.Finish("highway_rail"),
            GeometryInstance3D.ShadowCastingSetting.On);
        for (int i = 0; i < capacity; i++)
        for (int side = -1; side <= 1; side += 2)
        {
            int slot = i * 2 + (side > 0 ? 1 : 0);
            var shoulder = new Vector3(side * (width + ShoulderWidth) * .5f, .01f, _length * .5f);
            var offset = Vector3.Back * (i * _length);
            _shoulders.SetInstanceTransform(slot, new Transform3D(Basis.Identity, shoulder + offset));
            _rails.SetInstanceTransform(slot, new Transform3D(Basis.Identity, BarrierCenter(width, _length, side) + offset));
        }
    }

    private MultiMesh AddRow(string name, int capacity, Vector3 size, Material finish,
        GeometryInstance3D.ShadowCastingSetting shadows)
    {
        var row = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = new BoxMesh { Size = size },
            InstanceCount = capacity * 2
        };
        _root.AddChild(new MultiMeshInstance3D
        {
            Name = name, Multimesh = row, MaterialOverride = finish, CastShadow = shadows
        });
        return row;
    }

    // At launch only the forward sections exist. The ring grows at the first
    // few boundaries, then translates in whole sections without buffer uploads.
    internal void SetRange(int first, int count)
    {
        if (_first != first)
        {
            _first = first;
            _root.Position = Vector3.Back * (first * _length);
        }
        if (_count != count)
        {
            _count = count;
            _rails.VisibleInstanceCount = _shoulders.VisibleInstanceCount = count * 2;
        }
    }

    internal void Release()
    {
        if (!GodotObject.IsInstanceValid(_root)) return;
        _root.Visible = false;
        _root.QueueFree();
    }
}
