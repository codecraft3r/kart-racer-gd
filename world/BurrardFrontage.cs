using Godot;

// Baked-map anchors in metres, measured along Burrard from the starting cab.
// Local +Z faces the road. These are decorative, like the other city kits.
internal static class BurrardFrontage
{
    internal static void Build(Node3D parent, Material material)
    {
        var start = new Vector3(-40.38f, 0, -342.51f);
        var along = new Vector3(1, 0, -1).Normalized();
        var across = new Vector3(1, 0, 1).Normalized();
        Add("NIGHT OWL  /  COFFEE", 21, 15.65f, false);
        Add("HOTEL  AURORA", 46, -19.35f, true);
        Add("", 60, -19.35f, false);

        void Add(string name, float distance, float offset, bool hotel)
        {
            bool closed = name.Length == 0;
            var b = new KitBrush(6, 1, 5);
            Color ink = new("191a34"), gold = new("ffce75"), teal = new("245469");
            Color trim = hotel ? new("a82c62") : teal;
            void Box(float x, float y, float z, float w, float h, float d, Color c)
            {
                var min = new Vector3(x - w / 2, y, z);
                b.Box(min, min + new Vector3(w, h, d), c, c.Lightened(.12f));
            }
            Box(0, 0, -1, 12, 4.5f, 1, ink);
            if (closed)
            {
                for (int j = 0; j < 15; j++)
                    Box(0, .2f + j * .22f, 0, 10, .19f, .1f, new Color("39435a"));
            }
            else
            {
                for (int j = -2; j <= 2; j++)
                {
                    float x = j * 2.25f;
                    Box(x, .18f, 0, 2.1f, 2.96f, .04f, j == 0 ? teal : new Color("b05c42"));
                    Box(x, 2.72f, .05f, 1.92f, .26f, .08f, gold);
                    Box(x, 0, .14f, .09f, 3.4f, .15f, ink);
                    if (j == 0) continue;
                    Box(x, .1f, .08f, 2.12f, 1, .24f, trim);
                    Box(x, 1.12f, .09f, 2.12f, .09f, .29f, gold);
                    Box(x, 1.21f, .1f, .54f, .42f, .16f, ink);
                }
                float reach = hotel ? 3.8f : 1.65f;
                Box(0, 3.35f, 0, 12, .88f, reach, trim);
                Box(0, 3.35f, reach, 12, .09f, .05f, gold);
                if (hotel)
                    foreach (int side in new[] {-1, 1})
                        Box(4.8f * side, 0, 3.2f, .24f, 3.36f, .24f, ink);
            }
            if (hotel)
            {
                // Brass luggage carts and a lit threshold beneath the canopy.
                Box(0, .11f, .35f, 3.1f, .04f, 3.2f, trim);
                foreach (int side in new[] {-1, 1})
                {
                    Box(1.5f * side, .16f, .35f, .065f, .02f, 3.2f, gold);
                    Box(3.6f * side, .29f, 1, 1.25f, .14f, .76f, gold);
                    Box(3.6f * side, .43f, 1, .75f, .72f, .55f, ink);
                    Box(3.6f * side, .43f, 1.01f, .08f, .73f, .56f, gold);
                }
            }
            else if (!closed)
            {
                // A pair of café tables with cups, clear of the walking strip.
                foreach (int side in new[] {-1, 1})
                {
                    Box(3.2f * side, 0, 1.85f, .15f, .91f, .15f, ink);
                    Box(3.2f * side, .91f, 1.53f, 1.12f, .09f, .83f, gold);
                    Box(3.2f * side, 1, 1.85f, .17f, .23f, .17f, Colors.White);
                    Box(3.2f * side, 1.23f, 1.83f, .21f, .05f, .21f, trim);
                }
            }
            var shop = new MeshInstance3D
            {
                Name = closed ? "Shutter" : hotel ? "Aurora" : "NightOwl",
                Position = start + along * distance + across * offset,
                Rotation = Vector3.Up * (offset > 0 ? -.75f : .25f) * Mathf.Pi,
                Mesh = b.Commit("BurrardFront"), MaterialOverride = material,
                VisibilityRangeEnd = 155, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            parent.AddChild(shop);
            if (!closed)
                shop.AddChild(new Label3D {
                    Text = name, Font = GD.Load<Font>("res://assets/fonts/VT323-Regular.ttf"),
                    FontSize = 80, PixelSize = .012f, Modulate = gold, OutlineSize = 5,
                    Position = new Vector3(0, 3.84f, hotel ? 3.88f : 1.73f), VisibilityRangeEnd = 110
                });
        }
    }
}
