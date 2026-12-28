using Godot;

// Low-cost street furniture aligned with two straight OSM waterfront blocks.
// Each row uses one mesh and the street-detail material's atmosphere grade.
internal static class WaterfrontDetail
{
    internal static void Build(Node3D parent, Material material)
    {
        Color iron = new("28223b"), brass = new("c87f49"), lamp = new("ffdf8c");
        Color steel = new("6689a9"), aqua = new("51f6fb");
        var lanterns = new KitBrush(9, 30, 4);
        for (int i = 0; i < 5; i++)
        {
            float z = i * 10;
            Box(lanterns, 7, 0, z, .29f, .42f, .29f, iron);
            Box(lanterns, 7, .42f, z, .10f, 2.33f, .10f, iron);
            Box(lanterns, 7, 2.7f, z, .47f, .12f, .47f, brass);
            Box(lanterns, 7, 2.82f, z, .38f, .55f, .38f, lamp);
            Box(lanterns, 7, 3.37f, z, .60f, .12f, .60f, iron);
            Box(lanterns, 7, 3.49f, z, .31f, .13f, .31f, brass);
        }
        // Strings of festival pennants follow the lantern row, above head height.
        Color vermilion = new("ec5548");
        for (int i = 0; i < 40; ++i)
        {
            float y = 3.39f - .33f * Mathf.Sin((i % 10 + .5f) * Mathf.Pi / 10);
            Box(lanterns, 7, y, i + .5f, .045f, .045f, 1.04f, iron);
            // Half alpha tags two-sided fabric in the opaque vertex-color batch.
            Color cloth = new(i % 3 == 0 ? lamp : vermilion, .5f);
            Box(lanterns, 7, y - .36f, i + .5f, .045f, .36f, .46f, cloth);
            Box(lanterns, 7, y - .49f, i + .5f, .045f, .13f, .23f, cloth);
        }
        Place(lanterns, "WaterStreetLanterns", new Vector3(705, 0, -139.67f), -1.845f);

        var rail = new KitBrush(10, 40, 3);
        for (int i = 0; i <= 10; i++)
            Box(rail, 8, 0, i * 4, .16f, 1.18f, .16f, steel);
        Box(rail, 8, .52f, 20, .10f, .08f, 40, iron);
        Box(rail, 8, 1.1f, 20, .18f, .10f, 40, aqua);
        Box(rail, 8, 1.2f, 20, .21f, .06f, 40, steel);
        Box(rail, 8, 1.26f, 17, .13f, 1.88f, .13f, steel);
        Box(rail, 8, 2.6f, 17, 3.8f, 1.05f, .21f, iron);
        Box(rail, 8, 2.52f, 17, 3.8f, .08f, .21f, aqua);
        // Twin ferry shelters behind the railing, striped roofs and timber seating.
        for (int i = 0; i < 2; i++)
        {
            float z = 11 + i * 17;
            foreach (int side in new[] { -1, 1 })
            {
                Box(rail, 10.5f, 0, z + side * 2.35f, .15f, 2.8f, .14f, steel);
                Box(rail, 10.5f, 0, z + side * 1.44f, .45f, .50f, .18f, iron);
            }
            Box(rail, 10.5f, .5f, z, .66f, .12f, 4.0f, brass);
            Box(rail, 10.86f, .7f, z, .10f, .45f, 4f, brass);
            Box(rail, 10.5f, 2.76f, z, 3.5f, .21f, 5.7f, iron);
            Box(rail, 8.74f, 2.77f, z, .06f, .12f, 5.7f, aqua);
            for (int slat = -3; slat <= 3; slat++)
                Box(rail, 10.5f, 2.97f, z + slat * .8f, 3.45f, .09f, .72f, slat % 2 == 0 ? steel : aqua);
        }
        var wharf = Place(rail, "WaterfrontRail", new Vector3(398, 0, -475.82f), 1.03f);
        wharf.AddChild(new Label3D {
            Text = "FERRY", Modulate = aqua, FontSize = 72, PixelSize = .013f,
            Font = GD.Load<Font>("res://assets/fonts/VT323-Regular.ttf"),
            Position = new Vector3(8, 3.12f, 16.86f), Rotation = Vector3.Up * Mathf.Pi,
            VisibilityRangeEnd = 90
        });

        MeshInstance3D Place(KitBrush kit, string name, Vector3 position, float yaw)
        {
            var node = new MeshInstance3D {
                Name = name, Position = position, Rotation = Vector3.Up * yaw,
                Layers = 1u | WaterReflection.Layer,
                Mesh = kit.Commit(name), MaterialOverride = material, VisibilityRangeEnd = 135,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            parent.AddChild(node);
            return node;
        }
    }

    private static void Box(KitBrush kit, float x, float y, float z, float w, float h, float d, Color c)
    {
        var min = new Vector3(x - w / 2, y, z - d / 2);
        kit.Box(min, min + new Vector3(w, h, d), c, c.Lightened(.18f));
    }
}
