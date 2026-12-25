using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Original low-poly landmark meshes placed at real Downtown Vancouver
/// coordinates. Each is one vertex-coloured surface shared by facade_finish,
/// sized for the map's toy-set proportion rather than exact architectural CAD.
/// </summary>
internal static class VancouverLandmarks
{
    private static readonly Color Ink = new(.08f, .06f, .15f);
    private static readonly Color Night = new(.10f, .16f, .34f);
    private static readonly Color Steel = new(.34f, .43f, .60f);
    private static readonly Color Silver = new(.72f, .80f, .92f);
    private static readonly Color White = new(.98f, .96f, .89f);
    private static readonly Color Cream = new(.94f, .82f, .63f);
    private static readonly Color Sand = new(.76f, .62f, .48f);
    private static readonly Color Teal = new(.16f, .54f, .58f);
    private static readonly Color Sea = new(.12f, .36f, .46f);
    private static readonly Color Amber = new(1f, .72f, .32f);
    private static readonly Color Lamp = new(1f, .90f, .60f);
    private static readonly Color Cyan = new(.24f, .94f, 1f);
    private static readonly Color Pink = new(1f, .30f, .66f);
    private static readonly Color Gold = new(1f, .74f, .26f);
    private static readonly Color Brick = new(.68f, .42f, .34f);

    internal static ArrayMesh Build(string kind) => kind switch
    {
        "canada_place" => CanadaPlace(),
        "harbour_centre" => HarbourCentre(),
        "marine_building" => MarineBuilding(),
        "bc_place" => Stadium("BCPlace", 44f, White, new Color(.50f,.68f,.88f), Cyan, true),
        "rogers_arena" => Stadium("RogersArena", 30f, Steel, new Color(.24f,.47f,.60f), Amber, false),
        "central_library" => Library(),
        "art_gallery" => ArtGallery(),
        "steam_clock" => SteamClock(),
        "science_world" => ScienceWorld(),
        _ => SimpleTower(kind),
    };

    private static ArrayMesh SimpleTower(string name)
    {
        var b = new KitBrush(0, 0, 24f);
        b.Box(new Vector3(-7,0,-7), new Vector3(7,20,7), Cream, White, Sand);
        b.Box(new Vector3(-6,4,-7.1f), new Vector3(6,5.2f,-7.02f), Cyan, Cyan, Cyan);
        return b.Commit(name);
    }

    private static void NeonBand(KitBrush b, float halfX, float halfZ, float y, float height, Color c)
    {
        b.Box(new Vector3(-halfX-.06f, y, -halfZ-.06f), new Vector3(halfX+.06f, y+height, halfZ+.06f), c, c, c);
    }

    private static ArrayMesh CanadaPlace()
    {
        var b = new KitBrush(0, 0, 22f);
        // Long pier terminal with glazed warmth at the waterline.
        b.Box(new Vector3(-26,0,-9.5f), new Vector3(26,2.2f,9.5f), Sea, Steel, Night);
        b.Box(new Vector3(-25,2.2f,-8.8f), new Vector3(25,3.3f,8.8f), White, White, Cream);
        NeonBand(b, 25.5f, 9.1f, 1.15f, .36f, Cyan);
        for (int i = 0; i < 5; i++)
        {
            float cx = -20f + i * 10f;
            Color pane = i % 2 == 0 ? Cyan : new Color(.72f,.86f,1f);
            // Tall folded white sails with a cyan ridge and warm lower panels.
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 eaveL = new(cx - 4.6f, 4.0f, side * 7.6f);
                Vector3 eaveR = new(cx + 4.6f, 4.0f, side * 7.6f);
                Vector3 ridgeL = new(cx - 2.2f, 19.0f - i % 2 * 1.2f, 0f);
                Vector3 ridgeR = new(cx + 2.2f, 19.0f - i % 2 * 1.2f, 0f);
                b.QuadN(eaveL, eaveR, ridgeR, ridgeL, new Vector3(0, .78f, side * .62f), Cream, Cream, White, White);
                // Translucent-looking cyan clerestory band along the sail hem.
                Vector3 a = new(cx - 3.6f, 8.3f, side * 5.4f);
                Vector3 c = new(cx + 3.6f, 8.3f, side * 5.4f);
                Vector3 d = new(cx + 2.75f, 12.5f, side * 2.8f);
                Vector3 e = new(cx - 2.75f, 12.5f, side * 2.8f);
                b.QuadN(a, c, d, e, new Vector3(0, .78f, side * .62f), Night, Night, pane, pane);
            }
            // Triangular end walls close each shell.
            b.TriN(new Vector3(cx-4.6f,4f,-7.6f), new Vector3(cx-4.6f,4f,7.6f), new Vector3(cx,19f,0), Vector3.Left, new Color(.84f,.90f,1f));
            b.TriN(new Vector3(cx+4.6f,4f,7.6f), new Vector3(cx+4.6f,4f,-7.6f), new Vector3(cx,19f,0), Vector3.Right, White);
            b.Box(new Vector3(cx-2.25f,18.9f,-.18f), new Vector3(cx+2.25f,19.25f,.18f), Cyan, White, Cyan);
            b.Box(new Vector3(cx-.16f,3.2f,-5f), new Vector3(cx+.16f,17.5f,.16f), Steel, Silver, Steel);
        }
        // Promenade lanterns at the pier tip.
        foreach (float x in new[] { -27f, 27f })
        {
            b.Box(new Vector3(x-.23f,0,-.23f), new Vector3(x+.23f,5.8f,.23f), Steel, Silver, Night);
            b.Box(new Vector3(x-.55f,5.6f,-.55f), new Vector3(x+.55f,6.25f,.55f), Amber, Lamp, Gold);
        }
        return b.Commit("CanadaPlace");
    }

    private static ArrayMesh HarbourCentre()
    {
        var b = new KitBrush(0, 0, 92f);
        // Podium and bronze curtain-wall shaft.
        b.Box(new Vector3(-16,0,-14), new Vector3(16,10,14), Night, Steel, Sea);
        b.Prism(Vector3.Zero, 8, 57, 10.5f, 8.5f, 8, Steel, Silver, Night);
        for (int i = 0; i < 7; i++)
        {
            float y = 14f + i * 6.2f;
            b.Prism(Vector3.Zero, y, y + .42f, 10.25f - i * .18f, 10.25f - i * .18f, 8, i % 2 == 0 ? Amber : Cyan, Lamp, i % 2 == 0 ? Gold : Cyan, false);
        }
        // Flying saucer observation deck, spire and beacon.
        b.Prism(Vector3.Zero, 56, 60, 12.5f, 15.5f, 16, White, Silver, new Color(.64f,.74f,.90f), false, true);
        b.Prism(Vector3.Zero, 60, 63.2f, 15.5f, 11f, 16, Cyan, White, Sea, true);
        b.Prism(Vector3.Zero, 63, 68, 5.2f, 3.2f, 10, Steel, Silver, Night);
        b.Prism(Vector3.Zero, 68, 88, 1.5f, .18f, 8, Silver, White, Steel);
        b.Box(new Vector3(-.65f,84,-.65f), new Vector3(.65f,86.4f,.65f), Pink, Pink, Pink);
        b.Box(new Vector3(-1.0f,9.8f,-10.7f), new Vector3(1.0f,12.5f,-10.3f), Amber, Lamp, Amber);
        return b.Commit("HarbourCentre");
    }

    private static ArrayMesh MarineBuilding()
    {
        var b = new KitBrush(0, 0, 64f);
        // Three stepped Art Deco shoulders in warm limestone and bronze.
        b.Box(new Vector3(-9.5f,0,-8.5f), new Vector3(9.5f,22,8.5f), Sand, Cream, new Color(.57f,.44f,.38f));
        b.Box(new Vector3(-7.4f,22,-6.8f), new Vector3(7.4f,37,6.8f), Cream, White, Sand);
        b.Box(new Vector3(-5.4f,37,-5.1f), new Vector3(5.4f,48,5.1f), Sand, Cream, new Color(.55f,.44f,.42f));
        // Lit window ribs and bronze crown.
        for (int i = 0; i < 5; i++)
        {
            float y = 5f + i * 3.1f;
            b.Box(new Vector3(-9.56f,y,-8.56f), new Vector3(9.56f,y+.72f,8.56f), Amber, Lamp, new Color(.46f,.29f,.22f));
        }
        for (int i = 0; i < 3; i++)
        {
            float y = 24f + i * 4.0f;
            b.Box(new Vector3(-7.46f,y,-6.86f), new Vector3(7.46f,y+.62f,6.86f), Cyan, Cyan, Sea);
        }
        b.Box(new Vector3(-5.6f,47.8f,-5.3f), new Vector3(5.6f,49.3f,5.3f), Teal, Cyan, Sea);
        b.Box(new Vector3(-3.8f,49.3f,-3.6f), new Vector3(3.8f,51.4f,3.6f), Teal, Silver, Sea);
        b.Prism(Vector3.Zero, 51.4f, 59.5f, 3.4f, .3f, 4, Teal, Cream, Sea);
        b.Box(new Vector3(-.22f,59.5f,-.22f), new Vector3(.22f,63.2f,.22f), Gold, Lamp, Amber);
        // Bronze vertical pier stripes tie the planes together.
        foreach (float x in new[] { -6.4f, -3.2f, 3.2f, 6.4f })
            b.Box(new Vector3(x-.22f,2,-8.62f), new Vector3(x+.22f,47,-8.42f), new Color(.38f,.30f,.30f), Gold, new Color(.22f,.18f,.23f));
        return b.Commit("MarineBuilding");
    }

    private static ArrayMesh Stadium(string name, float radius, Color roof, Color roofShade, Color edge, bool cableCrown)
    {
        var b = new KitBrush(0, 0, 36f);
        // Glazed bowl with a ribbed perimeter.
        b.Prism(Vector3.Zero, 0, 11.5f, radius, radius * .96f, 24, Steel, roofShade, new Color(.15f,.22f,.36f));
        b.Prism(Vector3.Zero, 8.7f, 10.2f, radius + .45f, radius + .45f, 24, edge, edge, roofShade, false);
        // Broad fabric roof and raised compression ring.
        b.Prism(Vector3.Zero, 11.5f, 17.5f, radius * .98f, radius * .70f, 24, roof, roof, roofShade);
        b.Prism(Vector3.Zero, 17.5f, 18.8f, radius * .72f, radius * .62f, 24, White, Silver, roofShade, true);
        if (cableCrown)
        {
            // Twelve cable spires around BC Place's ring.
            for (int i = 0; i < 12; i++)
            {
                float a = Mathf.Tau * i / 12f;
                float x = Mathf.Cos(a) * radius * .72f, z = Mathf.Sin(a) * radius * .72f;
                b.Box(new Vector3(x-.24f,17f,z-.24f), new Vector3(x+.24f,30.5f,z+.24f), Steel, White, Silver);
                b.Box(new Vector3(x-.5f,29.8f,z-.5f), new Vector3(x+.5f,30.7f,z+.5f), Cyan, Cyan, edge);
            }
            b.Prism(Vector3.Zero, 17.6f, 19.1f, radius * .30f, radius * .28f, 20, Cyan, White, roofShade, false);
        }
        else
        {
            b.Box(new Vector3(-radius*.48f,17.2f,-radius*.3f), new Vector3(radius*.48f,20.5f,radius*.3f), Steel, Silver, Night);
            b.Box(new Vector3(-radius*.35f,20.5f,-radius*.22f), new Vector3(radius*.35f,22.2f,radius*.22f), Cyan, edge, Sea);
        }
        return b.Commit(name);
    }

    private static ArrayMesh Library()
    {
        var b = new KitBrush(0, 0, 29f);
        // Colosseum-inspired white drum with a glazed basket under the roof.
        b.Box(new Vector3(-24,0,-22), new Vector3(24,3,22), Sand, Cream, new Color(.56f,.46f,.42f));
        b.Prism(Vector3.Zero, 3, 18, 20, 22.5f, 20, Cream, White, Sand);
        b.Prism(Vector3.Zero, 7.1f, 12.8f, 20.6f, 23.0f, 20, Teal, Cyan, Night, false);
        for (int i = 0; i < 14; i++)
        {
            float a = Mathf.Tau * i / 14f;
            float x = Mathf.Cos(a) * 21.1f, z = Mathf.Sin(a) * 21.1f;
            b.Box(new Vector3(x-.6f,3.2f,z-.6f), new Vector3(x+.6f,18.2f,z+.6f), Sand, Cream, new Color(.82f,.75f,.66f));
        }
        b.Prism(Vector3.Zero, 18, 21.2f, 23.4f, 20f, 20, White, Silver, Cream);
        b.Prism(Vector3.Zero, 21.2f, 25.2f, 13.5f, 8.2f, 12, Amber, Lamp, new Color(.48f,.29f,.25f));
        b.Box(new Vector3(-1.0f,25.2f,-1.0f), new Vector3(1.0f,28.6f,1.0f), Gold, Lamp, Amber);
        return b.Commit("CentralLibrary");
    }

    private static ArrayMesh ArtGallery()
    {
        var b = new KitBrush(0, 0, 19f);
        b.Box(new Vector3(-8.5f,0,-7.5f), new Vector3(8.5f,14.2f,7.5f), Sand, Cream, new Color(.76f,.66f,.58f));
        b.Box(new Vector3(-9.1f,3.4f,-8.1f), new Vector3(9.1f,5.0f,8.1f), Cream, White, Sand);
        b.Box(new Vector3(-9.5f,14,-8.3f), new Vector3(9.5f,15.1f,8.3f), Cream, White, Sand);
        // Domed glass centrepiece and broad entry steps.
        b.Prism(Vector3.Zero, 15.1f, 18.7f, 4.3f, 2.0f, 12, Teal, Cyan, Sea);
        b.Box(new Vector3(-4.0f,0,-9.6f), new Vector3(4.0f,.5f,-7.2f), Sand, Cream, Sand);
        b.Box(new Vector3(-3.2f,0,-8.2f), new Vector3(3.2f,.95f,-7.4f), Sand, Cream, Sand);
        for (int i = -3; i <= 3; i++)
        {
            float x = i * 2.15f;
            b.Box(new Vector3(x-.23f,1.6f,-7.7f), new Vector3(x+.23f,13.8f,-7.35f), Cream, White, Sand);
            b.Box(new Vector3(x-.62f,2.3f,-7.64f), new Vector3(x+.62f,12.6f,-7.5f), Amber, Lamp, Gold);
        }
        return b.Commit("VancouverArtGallery");
    }

    private static ArrayMesh SteamClock()
    {
        var b = new KitBrush(0, 0, 8f);
        b.Prism(Vector3.Zero, 0, .75f, .9f, .75f, 10, Steel, Sand, Night);
        b.Prism(Vector3.Zero, .75f, 4.3f, .36f, .30f, 10, Steel, Gold, Night);
        b.Box(new Vector3(-.84f,4.1f,-.68f), new Vector3(.84f,6.25f,.68f), Gold, Lamp, Sand);
        b.Box(new Vector3(-.95f,6.25f,-.80f), new Vector3(.95f,6.55f,.80f), Steel, Silver, Night);
        b.Prism(Vector3.Zero, 6.55f, 8.0f, 1.0f, .08f, 8, Steel, White, Night);
        // Clock faces on both street-facing sides, night ink on warm glass.
        foreach (int z in new[] { -1, 1 })
        {
            float zz = z * .70f;
            b.Box(new Vector3(-.54f,4.66f,zz-.04f), new Vector3(.54f,5.82f,zz+.04f), Cream, White, Cream);
            b.Box(new Vector3(-.065f,4.76f,zz+z*.055f), new Vector3(.065f,5.48f,zz+z*.08f), Ink, Ink, Ink);
            b.Box(new Vector3(-.065f,5.16f,zz+z*.06f), new Vector3(.38f,5.31f,zz+z*.08f), Ink, Ink, Ink);
        }
        return b.Commit("GastownSteamClock");
    }

    private static ArrayMesh ScienceWorld()
    {
        var b = new KitBrush(0, 0, 39f);
        b.Box(new Vector3(-11,0,-9), new Vector3(11,4.2f,9), Night, Steel, Sea);
        NeonBand(b, 11.2f, 9.2f, 2.1f, .28f, Cyan);
        b.Prism(Vector3.Zero, 4.2f, 14, 17.5f, 18.2f, 16, Steel, Silver, Night);
        b.Prism(Vector3.Zero, 14, 29, 18.2f, 10.7f, 16, Silver, White, Sea);
        b.Prism(Vector3.Zero, 29, 36.5f, 10.7f, 1.1f, 16, Teal, Cyan, Steel);
        b.Prism(Vector3.Zero, 13.4f, 14.45f, 18.5f, 18.5f, 16, Cyan, Cyan, Sea, false);
        // Panel seams catch the warm interior light.
        for (int i = 0; i < 8; i++)
        {
            float a = Mathf.Tau * i / 8f;
            float x = Mathf.Cos(a), z = Mathf.Sin(a);
            b.Box(new Vector3(x*18.15f-.14f,5.2f,z*18.15f-.14f), new Vector3(x*18.15f+.14f,14.3f,z*18.15f+.14f), Amber, Lamp, Gold);
        }
        b.Box(new Vector3(-7,17,-18.3f), new Vector3(7,22,-17.8f), Sea, Cyan, Night);
        return b.Commit("ScienceWorld");
    }
}
