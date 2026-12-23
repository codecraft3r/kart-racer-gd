# Handoff — procedural city kit (replaces the Kenney industrial pack)

Date: 2026-12-22 · Repo: `C:\Users\Windows\Documents\kart-racer-gd` · Branch: `master`

## What shipped

The runtime no longer loads `assets/kenney_industrial/*.glb`. The interior city
blocks and their rooftop props are now original PAIN TAXI geometry generated in
C# and drawn with the same `facade_finish` shader as the DecoHotel row.

| Area | Files |
| --- | --- |
| Mesh brush (vertex-colour SurfaceTool helpers) | `world/KitBrush.cs` |
| 12 block variants + palette + 5x7 pixel sign font | `world/CityBlockKit.cs` |
| 5 rooftop props (water tower, billboard, vent plant, mast, penthouse) | `world/CityRooftopKit.cs` |
| Placement, batching, roof anchors | `TrackBuilder.cs` |
| Scene config | `default_3d.tscn` (`BuildingCount = 76`, `BuildingsPerBlockMax = 4`) |
| Test contract updates | `tests/road_generation_smoke_test.gd` |
| Dev tools | `tools/city_probe.gd`, `tools/city_gallery.gd`, `tools/kit_studio.gd` |

### How placement works now

- 12 block variants (`CityBlock00`..`CityBlock11`), one single-surface ArrayMesh
  each, one shared `ShaderMaterial` (`facade_finish`), batched into one MultiMesh
  per variant. 60 inland buildings + 16 DecoHotel lots = 76 building nodes.
- Lots are 4 per block (slots 0–3). Each lot is centred in one quadrant of the
  block interior and capped to `min(interior) * 0.5 - 2 * 1.2 m`, so footprints
  cannot overlap each other or the block edge.
- Front (-Z) of each lot opens onto the street its quadrant faces
  (`SlotFacing`), so storefronts, marquees and blade signs read from the road.
- Variants: 4 low-rise shops (TIKI, SURF, DECO, PALMS), 4 mid-rise (CABANA,
  CORAL, OCEAN, AVALON), 4 towers (NEPTUNE ziggurat, BEACON spire, COLONY twin
  pylons, MARLIN ribbon glass). Each has a storefront with door, display glass,
  awning or marquee nameboard, per-floor windows with eyebrow ledges and neon
  tubes, corner fins, a crown, and either a marquee, rooftop or vertical blade
  sign using the baked 5x7 pixel font.
- Decorations (`Decoration000`..`035`) are now rooftop props placed on the flat
  roofs of the 8 open-crown variants (`CityBlockKit.RoofFor` → `RoofAnchor`).
  Tower crowns fill their roofs, so they are skipped as prop hosts.
- `AddStreetCanopy` (the shared street-canopy slab + posts from the Kenney
  era) was removed; the kit supplies its own marquees and awnings.
- The old `assets/kenney_industrial` folder, `assets/kenney_starter-kit-racing`
  and `assets/kenny_car-kit` are still on disk but nothing at runtime loads
  them.

### Verification evidence (seed 1337)

- `tools/city_probe.gd`: 76 building nodes, 36 decoration nodes (all y ≥ 6 m),
  12 kit batches = 60 instances, 5 prop batches = 36 instances, 0 collider
  overlaps, all kit meshes vertex-coloured single-surface.
- `tests/road_generation_smoke_test.gd`: all checks pass (including the updated
  kit / rooftop-prop / no-overlap checks).
- `tests/coastal_layout.gd`: pass on seeds [1337, 2024, 7, 412251].
- `tests/harbor_visual_smoke_test.gd`: pass.
- Full `tests/*smoke_test.gd` sweep: 30/36 completed at push time, all exit 0
  with zero FAIL lines; remaining 6 were still queued when this handoff was
  written (see `kit/suite/summary.txt` in the run folder).
- Captures: `C:\Users\Windows\Documents\Codex\2026-12-21\pain-taxi-8h\kit\`
  (`studio4/b00..b11*.png` per variant, `city2/*.png` in-city, `before/*.png`
  Kenney baseline).

## How to iterate

```bash
# build
cd /c/Users/Windows/Documents/kart-racer-gd
dotnet build kart_racer.sln --nologo --warnaserror

# render galleries (uses the console exe found by the run helper)
bash /c/Users/Windows/Documents/Codex/2026-12-21/pain-taxi-8h/kit/run.sh \
  kit_run <label> kit_studio.gd --shift=2      # per-variant studio shots
bash .../run.sh kit_run <label> city_gallery.gd --shift=2 --pose=all
bash .../run.sh kit_run <label> city_probe.gd  # numbers only (log output)

# one smoke test
GODOT="/c/Users/Windows/AppData/Local/Microsoft/WinGet/Packages/GodotEngine.GodotEngine.Mono_Microsoft.Winget.Source_8wekyb3d8bbwe/Godot_v4.6.3-stable_mono_win64/Godot_v4.6.3-stable_mono_win64_console.exe"
"$GODOT" --headless --path . --script res://tests/road_generation_smoke_test.gd
```

`tools/kit_studio.gd` stages each kit mesh at native scale at
`Vector3(0, 0, -700)` and photographs it from street and elevated angles; the
HUD overlays the shots. `tools/city_gallery.gd` renders the real city from
fixed poses (aerial, block, block2, street, chase).

## Known gaps / next steps (not done)

1. **No perf measurement yet.** 60 kit buildings ≈ 12 draws, ~45k vertices
   total, but nobody has run the six-rival PerfBenchmark scenario since the
   swap. Shadows are left On for kit batches as with the old pack.
2. **Sign legibility on a real screen is unverified.** Sign words are now a
   5x7 pixel font (`CityBlockKit.Glyphs`, 0.10–0.24 m pixels). The studio
   shots read HOTEL/IXI-style words inconsistently through the vision pass;
   check `studio4/b00.png` and `b05.png` on a real display and bump
   `px` in `AddRoofSign` / `AddBladeSign` / the marquee block if needed.
3. **5 repair-shop blocks stay empty.** Repair-shop footprints span the block
   centre, so quadrant lots fail the overlap test there; this is the same
   behaviour as before the swap (seed 1337 puts no kit building in those 5
   blocks).
4. **Massing is still boxy.** All 12 variants are single-volume boxes with
   crowns. A step-back massing (upper floors inset, terrace with neon rope) was
   planned but not built: would need `KitBrush` extents to become mutable and
   the per-face helpers threaded with the top extents.
5. **Dead code left in place:** `SceneMeshBatch.Tints/Tinted` and the `tint`
   parameter on `AddSceneMeshTransforms` are now always unused (the facade
   shader path never tints); `BuildingJitter`, `BuildingSlotOffset` and
   `OrthogonalRotation` in `TrackBuilder` are also unreferenced by the new
   placement.
6. **Do not delete the Kenney folders** without checking branches/worktrees
   first; only runtime references were removed.
7. Commit A (`Coastal visual pass…`) carries the earlier uncommitted codex
   round (sky/fog shaders, cab contact VFX, endless-road + match-state fixes,
   bake tools). Commit B is this kit.
