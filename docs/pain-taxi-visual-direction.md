# PAIN TAXI — Visual Direction Proposal

Status: first implementation pass landed on `codex/visual-quality-pass`; see [`visual-quality-pass-report.md`](visual-quality-pass-report.md) for shipped scope, measurements, fixes and remaining gaps  
Goal: make the existing low-poly, low-resolution combat slice read as a deliberate, high-craft arcade game without adding expensive rendering work.

## Thesis: Neon Fare

PAIN TAXI should feel like **an 80s arcade diorama you can step into**: a hot sunset city rendered as a living toy set, with huge readable silhouettes, a strict neon palette, and a cab instrument panel for a HUD. The low resolution and simple meshes become the style, not a limitation to hide.

The test for every visual decision is simple: at 640×480, can the player instantly separate the hero cab and driver, the target, the incoming threat, and the shot? If not, remove detail or increase contrast until they can.

## What currently reads well

- The magenta sunset, oversized sun, palm silhouettes and wet street already establish a recognizable mood.
- Yellow cab versus pink/cyan city is a strong complementary core.
- The pixelated world has personality and hides low geometry density effectively.
- Tracers, pooled sparks, landmark stages and cab damage give the combat slice real visual events to build on.

## What makes it feel unfinished

1. **Two visual grammars share one frame.** The world is chunky and pixelated; the HUD is smooth, tiny, and made of unrelated dark rectangles. The player reads the mismatch before reading the game state.
2. **The hero silhouette is buried.** The cab fills the bottom center, the TAXI sign cuts through the driver, and a yellow jacket on a yellow cab erases the driver. In Gun-Out the driver rig can look parked above the roof rather than leaning out of the door.
3. **Every hue has equal volume.** Magenta sky, cyan trim, green arrows, pink buildings, yellow cab, cream UI and red enemy markers all shout at once. Nothing owns “danger”, “interact”, or “player”.
4. **HUD is a stack of boxes, not a cockpit.** Small quota copy, borders, readout cards and touch controls compete with the play space. At narrow sizes the bottom third becomes a dashboard laid over the road.
5. **Destruction lacks a focal point.** A building stage often reads as a model swap to grey chunks. The eye needs a wound where the hit landed and a staged release of debris.
6. **Weapon shapes are too fine-grained for gameplay distance.** Small rails, bolts and secondary blocks disappear at chase-camera scale, leaving generic dark shapes.
7. **Effects have more colors than hierarchy.** A shot needs one unmistakable white-hot event and one accent, not a dozen medium-size sparks with similar contrast.

## Style rules

### One grid

Render the world and HUD on one logical grid, for example 640×360 or 960×540, and upscale together with nearest-neighbor sampling. Use one pixel font family and integer border widths. This single change makes the cab, driver, weapons, buildings, icons and type feel authored by one hand and costs no extra geometry.

### One palette

| Role | Color | Use |
| --- | --- | --- |
| Ink | `#100B26` | silhouettes, outlines, deepest shadows, HUD panel bodies |
| Cab yellow | `#FFC400` | player cab, driver identity, primary HUD value |
| Cream | `#FFF3D6` | highlights, driver collar, hot UI text |
| Hot coral | `#FF4F64` | hostile markers, danger, explosion rim |
| Neon cyan | `#35E6FF` | interactions, player tech, aim/readout accent |
| Acid lime | `#A7F432` | fares, pickups, objectives that must be found fast |
| Sunset magenta | `#FF3EA5` | environment signage and sky only |
| White-hot | `#FFFDF2` | the shot core, lethal hit mark, muzzle center |

Rule: the player owns yellow/cream. Hot coral is reserved for threats and blasts. Lime means “go here”. Cyan means “you can use this”. Magenta is scenery. A screenshot with all six roles doing the same job is a failed frame.

### Three value layers

- **Sky/backdrop:** bright gradient and sun, simple silhouettes, almost no detail.
- **Mid buildings:** flat value blocks with few windows and a single emissive accent, cooled and lightened by distance haze.
- **Play space:** darkest road, strongest edge contrast around the cab, driver, target and shots.

Use fog and shader palette selection to create depth; add no extra lights. Secondary props should have darker values than the hero and targets so the fight reads instantly.

## Camera and character

- **Driving:** keep the wide chase view, with the cab occupying roughly a quarter to a third of the frame width and the road centerline leading into the objective.
- **Gun-Out:** ease the camera 0.7–1.0 m toward the driver's shoulder and lower it slightly while aiming, with a small FOV pull. This puts the driver, weapon and target on a clean diagonal and moves the TAXI sign out of the weapon line.
- **Street Stance:** use a tighter 3/4 over-the-shoulder composition with the cab as a foreground frame on the right and open street behind the target.
- **Driver identity:** deeper amber or cream jacket, dark cap/collar, rolled sleeves, two clear arms gripping the weapon. Exaggerate the weapon by 25–30% at gameplay scale. Add one dark outline around the driver and weapon so they pop against neon walls and wet asphalt.
- **Animation:** aim settle, a short firing recoil, cab body lean, dust step and return hop matter more than extra rig joints. Animate transforms and pooled quads.

## HUD as a taxi cockpit

- Top-left: one fare cluster with cash, health and timer. Drop the persistent quota subpanel unless it just changed.
- Top-center: one objective banner with an arrow, distance and destination. No second pickup tag with the same information.
- Bottom-right: one weapon/speed cluster with ammo as the largest number, reserve smaller, and the weapon name as a short label.
- Bottom-center: only a temporary objective/stop pill when accelerating, boarding or dropping off.
- Touch: large FIRE pad, one horizontal CAB/RELOAD/GADGET row, and one circular drag-to-aim glyph. Draw large icon-like blocks and short labels. Keep the action row in the clean band above the radar on narrow windows.
- Shape grammar: every panel uses the same chamfered corners, 2 px border, ink fill and one accent tab. No alternating flat rectangles.

Keep the central 65–70% of the screen clear of permanent HUD. If a label does not change a decision, hide it.

## Destruction as a readable event

1. **Impact:** a brief white-hot hit point, one directional spark streak and one expanding ring at the real surface.
2. **Wound:** update a shader mask around the hit point with a dark exposed interior, branching cracks, soot falloff and a thin bright broken edge. This is procedural noise in the existing material; no texture or mesh allocation.
3. **Release:** one large pooled dust card, a handful of chunk instances and a short camera punch. Dust should not obscure the target silhouette or teammate readability.
4. **Structural change:** preserve silhouette at the first damage stage, break the outline at the second, and turn the final stage into a few large recognizable masses plus ground rubble. Large shapes read from chase distance; tiny debris is only a finishing layer.

Landmarks, storefronts, breakables and cabs should share this same event sequence with different scale and color.

## Weapons and effects

- Build each weapon from 2–4 primary masses: body, barrel/launcher, feed or drum, and one signature silhouette piece. Micro-details that vanish at 30 m should be removed or enlarged.
- Share one dark gunmetal, one cream highlight and one emissive accent. The Rattle Can should read as a rotary barrel; Problem Solver as a fat tube; Curbside Special as twin barrels; Pinball as a drum; Bounty Hook as a forked hook.
- Per-shot effect budget: one white-hot core quad, one additive halo/streak, one shock ring on explosive rounds, and pooled sparks/dust. Use a tiny procedural or atlas sprite shared by all effects.
- Add weight through camera FOV kick, 40–70 ms recoil, short hit-stop on heavy kills, and screen trauma. Those cost almost nothing and read as “expensive”.

## Low-cost implementation menu

| Move | Perceived gain | Cost | Risk |
| --- | --- | --- | --- |
| One logical pixel grid for world + HUD | Very high: immediate cohesion | Very low; render target or resolution setting plus UI scale | Text must stay legible at 640×360 |
| Three HUD clusters and one stencil shape | High: less clutter, clearer play space | Low; existing `CombatHudDraw` primitives | Touch fit must be recaptured |
| Aim shoulder camera offset + FOV pull | High: hero, weapon and target read on a diagonal | Low; camera math only | Tune so touch buttons still sit outside aim area |
| Palette and value pass | High: threats/pickups pop without more detail | Low; material colors and environment fog | Avoid losing readability of dark driver on dark road |
| Driver/weapon outline + larger gun scale | High: hero silhouette pops | Low; one extra back-face pass or post edge on hero only | Keep outline thin and stable at low resolution |
| Shader damage masks + pooled dust cards | High: destruction lands where the player shot | Low–medium; uniforms + existing pools | Tune noise so it reads at 640×360 |
| Weapon silhouette simplification | Medium–high: weapons become recognizable | Low; merged vertex-color mesh rebuild | Preserve muzzle anchors and pose tests |
| Additive VFX sprite sheet / procedural quads | Medium–high: shots feel larger and cleaner | Low; pooled/batched quads | Cap simultaneous sprites and overdraw |
| Extra lights, GI, high-res textures | Low: fights the chosen style | High | Skip |

## Suggested order

1. **Style spine:** one logical grid, palette lock, value/fog pass, three-cluster HUD, aim camera offset. Capture 640×480, 800×600 and 1280×720 before judging further detail.
2. **Hero read:** driver colors/outline, larger weapon silhouette, muzzle-centered effects, reticle and target highlight.
3. **Destruction story:** shader wound mask, dust cards, large-shape rubble stages, shared blast ring.
4. **Motion polish:** recoil, aim settle, stop pill, hit confirmation pop, short hit-stop and audio transient. Run the existing perf probe and node budget after every pass.

## Acceptance criteria for the next visual pass

- At 640×480, a player can identify the driver, weapon, target, fare, threat and shot direction within one second.
- Every foreground element belongs to the palette and shape rules; magenta is never used as a gameplay alert.
- Gun-Out and Street Stance show exactly one driver; the cab driver mesh and handheld rig hand off without a visible pop.
- The HUD covers less than roughly one-third of the frame and contains no duplicate objective text.
- A building hit leaves a visible wound at the impact point before rubble replaces the shape.
- All new effects reuse pools, shared meshes/materials or shader masks; steady `CombatTick` stays under the existing 1,000 B/tick guard, node budgets stay green, and rendered combat p95 remains under 16.67 ms.
