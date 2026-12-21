using Godot;

/// <summary>One cached pavement decal for each interaction radius, with no texture or extra pass.</summary>
internal static class DispatchMark
{
    private static ArrayMesh _fare, _destination, _depot;

    internal static ArrayMesh Pickup => _fare ??= Build(5);
    internal static ArrayMesh Dropoff => _destination ??= Build(6);
    internal static ArrayMesh Depot => _depot ??= Build(8, true);

    private static ArrayMesh Build(float radius, bool depot = false)
    {
        const int steps = 64;
        const float span = Mathf.Tau / steps;
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);

        void Stripe(Vector3 start, Vector3 end, float outside, float inside)
        {
            surface.AddVertex(start * outside);
            surface.AddVertex(end * outside);
            surface.AddVertex(start * inside);
            surface.AddVertex(start * inside);
            surface.AddVertex(end * outside);
            surface.AddVertex(end * inside);
        }

        for (int i = 0; i < steps; i++)
        {
            Vector3 a = new(Mathf.Cos(span * i), 0, Mathf.Sin(span * i));
            Vector3 b = new(Mathf.Cos(span * (i + 1)), 0, Mathf.Sin(span * (i + 1)));
            // The outside stroke is the edge of the trigger. Four heavier arcs
            // point inwards. The depot's broken line keeps its exit lanes clear.
            int segment = (i + 8) % 16;
            if (depot && (segment is >= 4 and < 12)) continue;
            Stripe(a, b, radius, radius - .13f);
            if (segment is >= 6 and < 10)
                Stripe(a, b, radius - .21f, radius - .53f);
            else if (segment % 2 == 0)
                Stripe(a, b, radius - .21f, radius - .36f);
        }

        surface.Index();
        return surface.Commit();
    }
}
