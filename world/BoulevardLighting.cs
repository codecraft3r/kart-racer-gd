using Godot;

/// <summary>
/// The whole road grid shares one small world-space light map. Fixed street
/// lamps occupy RGB, sunset palm shadows occupy A. Only the cabs and gameplay
/// beacons need real lights, so moving the camera across an intersection no
/// longer changes the shader specialization for every lamp in the block.
/// </summary>
internal sealed class BoulevardLighting
{
    private const int Size = 512;
    private readonly byte[] _pixels = new byte[Size * Size * 4];
    private readonly Vector2 _origin;
    private readonly float _scale;
    private readonly MultiMesh _glows;

    internal BoulevardLighting(Vector2 corner, Vector2 extent, int count)
    {
        _origin = corner - Vector2.One;
        _scale = Size / (Mathf.Max(extent.X, extent.Y) + 2f);
        if (count <= 0) return;
        _glows = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = new QuadMesh { Size = new Vector2(3.6f, 2.8f), Material = GlowMaterial() },
            InstanceCount = count
        };
    }

    internal void Lamp(int index, Vector3 head, Vector3 direction, Color color, float energy, float range)
    {
        _glows.SetInstanceTransform(index, new Transform3D(Basis.Identity, head - Vector3.Up * .17f));
        _glows.SetInstanceColor(index, new Color(color, Mathf.Clamp(energy * .48f, 0, .78f)));
        if (energy <= 0 || range <= 0) return;
        float radius = Mathf.Clamp(range * .59f, 1f, 20f);
        Wash(head + direction * 2.2f, Vector2.Right, radius, radius, color, energy * 168f);
    }

    internal void Facade(Transform3D building, int kind)
    {
        Vector3 normal = -building.Basis.Z.Normalized();
        Vector2 axis = new Vector2(normal.X, normal.Z);
        Vector3 entrance = building.Origin - building.Basis.Z * (kind is 3 or 4 ? 5f : 6f);
        Color edge = kind % 2 == 0 ? new Color("e83483") : new Color("33c6d2");
        // Keep the cyan/magenta edge as an accent and let the amber entrance
        // wash carry the inviting pool on the road and forecourt.
        Wash(entrance + normal * 3.2f, axis, 6.8f, 4.5f, edge, 116f);
        Wash(entrance + normal * 2.1f, axis, 4.8f, 2.55f, new Color("ffaa61"), 126f);
    }

    private void Wash(Vector3 world, Vector2 axis, float length, float width, Color tint, float strength)
    {
        Vector2 center = Pixel(world);
        Vector2 major = axis / (length * _scale);
        Vector2 minor = new Vector2(-axis.Y, axis.X) / (width * _scale);
        float reach = Mathf.Max(length, width) * _scale;
        int x1 = Lower(center.X - reach), x2 = Upper(center.X + reach);
        int y1 = Lower(center.Y - reach), y2 = Upper(center.Y + reach);
        for (int y = y1; y <= y2; y++)
        for (int x = x1; x <= x2; x++)
        {
            Vector2 offset = new Vector2(x, y) - center;
            float u = offset.Dot(major), v = offset.Dot(minor);
            float fade = 1f - u * u - v * v;
            if (fade <= 0f) continue;
            float power = fade * fade * fade * strength;
            int k = (y * Size + x) * 4;
            _pixels[k] = Add(_pixels[k], tint.R * power);
            _pixels[k + 1] = Add(_pixels[k + 1], tint.G * power);
            _pixels[k + 2] = Add(_pixels[k + 2], tint.B * power);
        }
    }

    internal void Palm(Transform3D palm)
    {
        // Project away from the dusk sun. The cast is intentionally shorter
        // than the horizon angle implies so a crown stays on its own block.
        Vector2 basePoint = Pixel(palm.Origin);
        float size = _scale * palm.Basis.Y.Length();
        Vector2 crown = basePoint + new Vector2(-5.6f, -11.4f) * size;
        Shade(basePoint, crown, .28f * size, .18f * size, 166);
        float spin = Mathf.Atan2(palm.Basis.X.Z, palm.Basis.X.X);
        for (int i = 0; i < 10; i++)
        {
            var dir = Vector2.FromAngle(spin + Mathf.Tau * i / 10f);
            dir.Y *= 1.54f;
            var tip = crown + dir * ((i % 2 == 0 ? 3.6f : 2.85f) * size);
            Shade(crown, tip, size * .63f, 0, 178);
        }
    }

    private void Shade(Vector2 a, Vector2 b, float start, float end, int opacity)
    {
        Vector2 d = b - a;
        float inv = 1f / Mathf.Max(.001f, d.LengthSquared());
        float pad = Mathf.Max(start, end) + 1.4f;
        int x1 = Lower(Mathf.Min(a.X, b.X) - pad), x2 = Upper(Mathf.Max(a.X, b.X) + pad);
        int y1 = Lower(Mathf.Min(a.Y, b.Y) - pad), y2 = Upper(Mathf.Max(a.Y, b.Y) + pad);
        for (int y = y1; y <= y2; y++)
        for (int x = x1; x <= x2; x++)
        {
            var q = new Vector2(x, y) - a;
            float t = Mathf.Clamp(q.Dot(d) * inv, 0f, 1f);
            float edge = (q - d * t).Length() - Mathf.Lerp(start, end, t);
            int alpha = (int)(Mathf.Clamp(.54f - edge * .55f, 0, 1) * opacity);
            int k = (y * Size + x) * 4 + 3;
            if (alpha > _pixels[k]) _pixels[k] = (byte)alpha;
        }
    }

    internal void Finish(Node3D city, ShaderMaterial road, ShaderMaterial junction)
    {
        using var image = Image.CreateFromData(Size, Size, false, Image.Format.Rgba8, _pixels);
        image.GenerateMipmaps();
        var map = ImageTexture.CreateFromImage(image);
        var bounds = new Vector3(_origin.X, _origin.Y, _scale / Size);
        foreach (var material in new[] { road, junction })
        {
            material.SetShaderParameter("street_light_map", map);
            material.SetShaderParameter("map_bounds", bounds);
        }
        if (_glows != null)
            city.AddChild(new MultiMeshInstance3D
            {
                Name = "TrackLightGlowBatch",
                Multimesh = _glows,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                PhysicsInterpolationMode = Node.PhysicsInterpolationModeEnum.Off
            });
    }

    private static StandardMaterial3D GlowMaterial()
    {
        const int n = 32;
        using var halo = Image.CreateEmpty(n, n, false, Image.Format.Rgba8);
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float r = new Vector2(x - 15.5f, y - 15.5f).Length() / 15.5f;
            float a = Mathf.Max(0f, 1f - r);
            halo.SetPixel(x, y, new Color(1, 1, 1, a * a * a));
        }
        halo.GenerateMipmaps();
        return new StandardMaterial3D
        {
            AlbedoTexture = ImageTexture.CreateFromImage(halo),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
    }

    private Vector2 Pixel(Vector3 pos) => (new Vector2(pos.X, pos.Z) - _origin) * _scale - Vector2.One * .5f;
    private static byte Add(byte a, float b) => (byte)Mathf.Min(255, a + Mathf.RoundToInt(b));
    private static int Lower(float value) => Mathf.Max(0, Mathf.FloorToInt(value));
    private static int Upper(float value) => Mathf.Min(Size - 1, Mathf.CeilToInt(value));
}
