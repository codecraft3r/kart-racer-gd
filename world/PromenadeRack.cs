using Godot;

/// <summary>
/// Low-poly beach bike rack island: a dark concrete pad, a cream U-rack,
/// and two upright cruiser bikes with chunky 10-sided wheels. One unshaded
/// vertex-color surface using the shared HighwayBeacons material. No nodes,
/// no assets; the caller places the returned mesh off course.
/// </summary>
internal static class PromenadeRack
{
    internal static ArrayMesh Build()
    {
        using var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        Color concrete = new(0.24f, 0.24f, 0.26f);
        Color concreteTop = new(0.32f, 0.32f, 0.34f);
        Color rack = new(0.93f, 0.90f, 0.82f);
        Color rackShade = new(0.78f, 0.75f, 0.68f);

        Color teal = new(0.16f, 0.74f, 0.70f);
        Color tealDark = new(0.10f, 0.52f, 0.50f);
        Color coral = new(0.96f, 0.42f, 0.40f);
        Color coralDark = new(0.74f, 0.28f, 0.30f);
        Color cream = new(0.96f, 0.93f, 0.84f);
        Color creamDark = new(0.82f, 0.78f, 0.68f);
        Color wheel = new(0.13f, 0.13f, 0.15f);
        Color wheelLite = new(0.22f, 0.22f, 0.24f);
        Color hub = new(0.78f, 0.78f, 0.76f);
        Color seat = new(0.34f, 0.28f, 0.24f);
        Color grip = new(0.20f, 0.20f, 0.22f);

        // Concrete parking pad (flattened island), centered at origin, Y=0 ground.
        // Footprint 1.90 x 1.50 m, inside the 2.2 x 2.1 m budget.
        AddBox(st, new Vector3(-0.95f, 0.00f, -0.75f), new Vector3(0.95f, 0.06f, 0.75f),
            concrete, concreteTop, concrete);

        // Two U-rack hoops along the centerline.
        AddRackHoop(st, -0.38f, rack, rackShade);
        AddRackHoop(st, 0.38f, rack, rackShade);

        // Two visually distinct upright cruiser bikes.
        // Bike A: teal frame, cream accents, front basket, faces +Z.
        AddBike(st, new Vector3(-0.42f, 0.06f, 0.0f), facingPositiveZ: true,
            frame: teal, frameDark: tealDark, accent: cream, accentDark: creamDark,
            wheel: wheel, wheelLite: wheelLite, hub: hub, seat: seat, grip: grip,
            hasBasket: true);

        // Bike B: coral frame, cream accents, rear parcel shelf, faces -Z.
        AddBike(st, new Vector3(0.42f, 0.06f, 0.0f), facingPositiveZ: false,
            frame: coral, frameDark: coralDark, accent: cream, accentDark: creamDark,
            wheel: wheel, wheelLite: wheelLite, hub: hub, seat: seat, grip: grip,
            hasBasket: false);

        st.Index();
        ArrayMesh mesh = st.Commit();
        mesh.SurfaceSetMaterial(0, HighwayBeacons.SignalMaterial);
        return mesh;
    }

    private static void AddRackHoop(SurfaceTool st, float x, Color main, Color shade)
    {
        const float yBase = 0.06f;
        const float yTop = 0.90f;
        const float postHalf = 0.045f;
        const float zA = -0.16f;
        const float zB = 0.16f;

        // Two uprights.
        AddBox(st,
            new Vector3(x - postHalf, yBase, zA - postHalf),
            new Vector3(x + postHalf, yTop, zA + postHalf),
            shade, main, shade);
        AddBox(st,
            new Vector3(x - postHalf, yBase, zB - postHalf),
            new Vector3(x + postHalf, yTop, zB + postHalf),
            shade, main, shade);
        // Top bar connecting uprights.
        AddBox(st,
            new Vector3(x - postHalf, yTop - postHalf * 2f, zA - postHalf),
            new Vector3(x + postHalf, yTop, zB + postHalf),
            shade, main, main);
    }

    private static void AddBike(
        SurfaceTool st,
        Vector3 origin,
        bool facingPositiveZ,
        Color frame, Color frameDark, Color accent, Color accentDark,
        Color wheel, Color wheelLite, Color hub, Color seat, Color grip,
        bool hasBasket)
    {
        // Local bike axes: X = width, Y = up, Z = forward (direction bike faces).
        int dir = facingPositiveZ ? 1 : -1;
        float zFront = dir * 0.40f;
        float zRear = -dir * 0.36f;
        float wheelR = 0.28f;
        float wheelY = wheelR;
        float tireHalfW = 0.045f;

        // Wheels (10-sided), chunky discs.
        AddWheel(st, origin + new Vector3(0f, wheelY, zFront), wheelR, tireHalfW, wheel, wheelLite, hub);
        AddWheel(st, origin + new Vector3(0f, wheelY, zRear), wheelR, tireHalfW, wheel, wheelLite, hub);

        // Fender arcs (stylized chunky slabs over wheels) for cruiser silhouette.
        AddBox(st,
            origin + new Vector3(-0.055f, wheelY + wheelR - 0.02f, zFront - 0.16f),
            origin + new Vector3(0.055f, wheelY + wheelR + 0.04f, zFront + 0.16f),
            accentDark, accent, accentDark);
        AddBox(st,
            origin + new Vector3(-0.055f, wheelY + wheelR - 0.02f, zRear - 0.16f),
            origin + new Vector3(0.055f, wheelY + wheelR + 0.04f, zRear + 0.16f),
            accentDark, accent, accentDark);

        // Step-through cruiser frame: low backbone + seat tube + head tube + stays.
        // Backbone (low, runs along bike).
        AddBox(st,
            origin + new Vector3(-0.04f, 0.40f, zRear + 0.02f),
            origin + new Vector3(0.04f, 0.50f, zFront - 0.02f),
            frameDark, frame, frameDark);
        // Down/forward brace rising to head tube.
        AddBox(st,
            origin + new Vector3(-0.04f, 0.48f, zFront - 0.14f),
            origin + new Vector3(0.04f, 0.90f, zFront - 0.04f),
            frameDark, frame, frame);
        // Seat tube / post.
        AddBox(st,
            origin + new Vector3(-0.04f, 0.48f, zRear + 0.06f),
            origin + new Vector3(0.04f, 0.86f, zRear + 0.16f),
            frameDark, frame, frameDark);
        // Rear lower stay (connects rear axle area to seat tube base).
        AddBox(st,
            origin + new Vector3(-0.035f, 0.30f, zRear - 0.02f),
            origin + new Vector3(0.035f, 0.40f, zRear + 0.16f),
            frameDark, frameDark, frame);
        // Front fork (chunky).
        AddBox(st,
            origin + new Vector3(-0.045f, 0.28f, zFront - 0.04f),
            origin + new Vector3(0.045f, 0.92f, zFront + 0.04f),
            accentDark, accent, accentDark);

        // Handlebars: upright cruiser bar.
        AddBox(st,
            origin + new Vector3(-0.04f, 0.90f, zFront - 0.03f),
            origin + new Vector3(0.04f, 1.02f, zFront + 0.03f),
            frameDark, frame, frame);
        AddBox(st,
            origin + new Vector3(-0.26f, 1.00f, zFront - 0.04f),
            origin + new Vector3(0.26f, 1.06f, zFront + 0.04f),
            frame, frame, frameDark);
        // Grips.
        AddBox(st,
            origin + new Vector3(-0.28f, 0.99f, zFront - 0.05f),
            origin + new Vector3(-0.20f, 1.07f, zFront + 0.05f),
            grip, grip, grip);
        AddBox(st,
            origin + new Vector3(0.20f, 0.99f, zFront - 0.05f),
            origin + new Vector3(0.28f, 1.07f, zFront + 0.05f),
            grip, grip, grip);

        // Seat.
        AddBox(st,
            origin + new Vector3(-0.09f, 0.86f, zRear + 0.02f),
            origin + new Vector3(0.09f, 0.92f, zRear + 0.24f),
            seat, seat, seat);

        // Crank / chain guard hint (chunky block) to sell cruiser silhouette.
        AddBox(st,
            origin + new Vector3(-0.05f, 0.24f, -0.08f),
            origin + new Vector3(0.05f, 0.42f, 0.14f),
            frameDark, frameDark, frameDark);

        if (hasBasket)
        {
            // Front basket (cream) - distinct visual.
            float bz = zFront + dir * 0.07f;
            AddBox(st,
                origin + new Vector3(-0.16f, 0.94f, bz - 0.14f),
                origin + new Vector3(0.16f, 1.12f, bz + 0.14f),
                accentDark, accent, accent);
            // Basket rim.
            AddBox(st,
                origin + new Vector3(-0.17f, 1.10f, bz - 0.15f),
                origin + new Vector3(0.17f, 1.14f, bz + 0.15f),
                accent, accent, accentDark);
        }
        else
        {
            // Rear parcel shelf (cream) - distinct visual.
            AddBox(st,
                origin + new Vector3(-0.14f, 0.72f, zRear - dir * 0.10f - 0.14f),
                origin + new Vector3(0.14f, 0.76f, zRear - dir * 0.10f + 0.14f),
                accentDark, accent, accent);
            // Shelf supports.
            AddBox(st,
                origin + new Vector3(-0.12f, 0.56f, zRear - dir * 0.06f - 0.02f),
                origin + new Vector3(-0.09f, 0.72f, zRear - dir * 0.06f + 0.02f),
                accentDark, accentDark, accentDark);
            AddBox(st,
                origin + new Vector3(0.09f, 0.56f, zRear - dir * 0.06f - 0.02f),
                origin + new Vector3(0.12f, 0.72f, zRear - dir * 0.06f + 0.02f),
                accentDark, accentDark, accentDark);
        }
    }

    private static void AddWheel(
        SurfaceTool st,
        Vector3 center,
        float radius,
        float halfWidth,
        Color tire,
        Color tireLite,
        Color hub)
    {
        const int sides = 10;
        // Wheel is a disc in the YZ plane, extruded along X.
        for (int i = 0; i < sides; i++)
        {
            float a0 = Mathf.Tau * i / sides;
            float a1 = Mathf.Tau * (i + 1) / sides;
            float c0 = Mathf.Cos(a0);
            float s0 = Mathf.Sin(a0);
            float c1 = Mathf.Cos(a1);
            float s1 = Mathf.Sin(a1);

            // Outer rim points on the YZ circle.
            Vector3 o0 = new(0f, c0 * radius, s0 * radius);
            Vector3 o1 = new(0f, c1 * radius, s1 * radius);
            Vector3 i0 = new(0f, c0 * radius * 0.55f, s0 * radius * 0.55f);
            Vector3 i1 = new(0f, c1 * radius * 0.55f, s1 * radius * 0.55f);

            Vector3 l = new(-halfWidth, 0f, 0f);
            Vector3 r = new(halfWidth, 0f, 0f);

            // Outer tire tread (cylindrical strip).
            Color shade = (i % 2 == 0) ? tire : tireLite;
            Quad(st, center + l + o0, center + l + o1, center + r + o1, center + r + o0, shade);

            // Side faces (left and right disc rings) to give the wheel volume.
            Quad(st, center + l + o0, center + l + i0, center + l + i1, center + l + o1, tire);
            Quad(st, center + r + o1, center + r + i1, center + r + i0, center + r + o0, tire);

            // Inner hub disc (filled to center).
            Tri(st, center + l + i0, center + l, center + l + i1, hub);
            Tri(st, center + r + i1, center + r, center + r + i0, hub);
        }
    }

    private static void AddBox(SurfaceTool st, Vector3 min, Vector3 max, Color side, Color top, Color front)
    {
        Vector3 p000 = new(min.X, min.Y, min.Z);
        Vector3 p100 = new(max.X, min.Y, min.Z);
        Vector3 p110 = new(max.X, max.Y, min.Z);
        Vector3 p010 = new(min.X, max.Y, min.Z);
        Vector3 p001 = new(min.X, min.Y, max.Z);
        Vector3 p101 = new(max.X, min.Y, max.Z);
        Vector3 p111 = new(max.X, max.Y, max.Z);
        Vector3 p011 = new(min.X, max.Y, max.Z);

        // +X
        Quad(st, p100, p101, p111, p110, side);
        // -X
        Quad(st, p001, p000, p010, p011, side);
        // +Y
        Quad(st, p010, p110, p111, p011, top);
        // -Y
        Quad(st, p001, p101, p100, p000, side);
        // +Z
        Quad(st, p101, p001, p011, p111, front);
        // -Z
        Quad(st, p000, p100, p110, p010, front);
    }

    private static void Quad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
    {
        st.SetColor(color); st.AddVertex(a);
        st.SetColor(color); st.AddVertex(b);
        st.SetColor(color); st.AddVertex(c);
        st.SetColor(color); st.AddVertex(a);
        st.SetColor(color); st.AddVertex(c);
        st.SetColor(color); st.AddVertex(d);
    }

    private static void Tri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Color color)
    {
        st.SetColor(color); st.AddVertex(a);
        st.SetColor(color); st.AddVertex(b);
        st.SetColor(color); st.AddVertex(c);
    }
}
