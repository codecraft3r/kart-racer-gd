# PAIN TAXI visual polish plan

25 December 2026 · Godot 4.6.3 · Windows · Proposed work

Keep the neon-noir miniature direction, sunset palette, checker stripe, yellow silhouette and highway light trails. Put the first art pass into the player's view of the first 81 metres of Burrard. At driving height the shop windows are broad beige panels, the curb has little depth, and the green arrow is easier to see than the destination. Aim for a street where a player can say “stop by the hotel canopy” and find it again without the HUD.

## Evidence and first fixes

- **Spawn.** The radar shows the route but loses the street under the taxi. In StreetRadar.DrawRoads both endpoints of the crossing Burrard segment sit about 81 m away, beyond the roughly 77 m rejection radius. Hornby near the repair bay has the same problem. Check closest distance to the segment before clipping. Test a crossing with both endpoints outside, a near miss, and a segment entirely inside.
- **HUD.** The rank ends in an ellipsis at 720p. Fit the widest actual value and try a compact flag with 1/3. Replace the giant green arrow with a smaller outlined chevron matching the pickup symbol. Keep the curb marker visible against bright pavement. During dropoff replace DROPOFF HOLD, WAIT and SETTLING with one Hold still prompt and a progress arc.
- **Camera.** The repair capture clips the heading and fills the view with architecture. The harness places the cab directly in the bay without aligning yaw. Record entry, stop and exit from both directions at each bay, then align the fixture. If reproduced, test a short three-quarter view along the driveway. At dropoff check the distant skyline separately before changing geometry or collision. A one-metre-high near-mesh sample found no wall in the first 28 m along the view heading.

## 01 · Fix what looks broken

Repair the radar segment test, fit rank and time, check service camera entry, and investigate the dropoff sightline. Capture all six bay approaches.

Start in `StreetRadar.cs`, `RetroNeonCabShell.GameplayHud.cs`, `TrackCamera.cs`, `HarnessProbe.cs`.

**Pass when** Burrard and Hornby show road beneath or beside the cab. No truncated values, clipped service headings or wall-filled normal stops.

## 02 · Build one exceptional block

Use the first 81 m of Burrard. Put a coffee counter, a hotel entrance and one quieter shuttered frontage along it. Give each one a silhouette at 50 m, a pool of light at 20 m and a detail at the curb. Space street trees so their crowns clear palm fronds.

Start in `TrackBuilder.Vancouver.cs`, `opencities_facade.gdshader`, `opencities_ground.gdshader`, `opencities_tree.gdshader`.

**Pass when** Compare the unchanged chase camera at spawn, halfway and at the pickup. A reviewer can point to the pickup and name two businesses at half size.

## 03 · Ground the car and the light

Tune the existing contact shadow, tire patches and paint response. Align warm doorway light with short reflections and keep a dry, darker strip under the car. Test a small number of batched fake shadows at tree and post bases.

Start in `cab_contact.gdshader`, `coachwork.gdshader`, `vancouver_road.gdshader`, `wet_surface.gdshaderinc`.

**Pass when** Wheels feel planted at rest and during turns. No projected shadow over curbs, water or open air. Check yellow, black and pale paint.

## 04 · Make a fare feel complete

Coordinate the curb beacon, passenger, portrait, boarding, dropoff and payout. Use a single action at each step. Keep the pink pickup and cyan service roles, with independent shapes and words. Test a sustained drift and a close pass in motion.

Start in `PassengerActor.cs`, `PickupZone.cs`, `RetroNeonCabShell.GameplayHud.cs`, `DrivingVfx.cs`.

**Pass when** First-time players can tell where to stop, why they are waiting and what they earned with sound off. Repeat with reduced motion.

## 05 · Bring the menus together

Carry the title screen typography and selection language through loading, garage, pause, results, settings, credits and lobby. Give results a fare receipt and reserve detailed numbers for that screen.

Start in `LoadingScreen.cs`, `RetroNeonCabShell.cs`, `RetroNeonCabShell.Shop.cs`.

**Pass when** No clipped values or lost focus at 1280×720, 1920×1080 and 2560×1080. Test keyboard and controller.

## 06 · Give districts an identity

Repeat the winning storefront kit using distinct local rules. Gastown gets brick, lanterns and short awnings. The waterfront gets metallic rails, cyan ferry signs and moving reflected light. Keep Burrard glassy and warm at street level. Finish the overview last.

Start in `VancouverStreetDetail.cs`, `TrackBuilder.Vancouver.cs`, `DistantSkyline.cs`.

**Pass when** Hide the district caption and ask reviewers to distinguish three locations at driving height. Keep sightlines, road layout and collision fixed.

## Verification

### Art test

Use seed 1337, the same cab and camera, native resolution and identical exposure. Compare the existing block with three passes separately — storefronts, grounding, then wayfinding. Review full size, at half size and in a 10-second drive. Keep changes only when the next turn and cab silhouette remain clear.

### Performance test

The previous Windows release benchmark at 720p recorded city p99 9.29 ms and highway p99 9.38 ms. These are comparison points from short local tests. Proposed limit per combined visual pass is +1 ms p99 on the same route. Run three matched pairs at 720p and check 1080p separately. Report every frame above 16.67 ms, including the worst. Existing node ceilings are 1,650 city and 1,500 highway. Prefer batched details, painted occlusion and material changes before adding lights or full-screen passes.

### Coverage gaps

The vehicle fixture uses option zero. Drift captures initiation. The shop, upgrade, contract, success, wreck and recovery screens need fresh captures. Verify service and passenger framing in real play. Repeat at dusk, midnight, in rain and lockdown. Camera-only views should be assessed separately.

### Capture scope

The review grouped 2,429 historical game and presentation images into 750 representative thumbnails after exact deduplication and 16 × 9 RGB comparison. Historical frames show alternatives and may contain obsolete UI. The current baseline uses 15 fresh 1280 × 720 scenarios and one earlier release loading capture. The illustrated review is local under artifacts/harness/visual-plan/Pain-Taxi-Visual-Plan.html.

Repeat the baseline with `pwsh -File tools/dev.ps1 capture -Suite full -Resolution 1280x720 -Output artifacts/harness/visual-comparison`. Save a continuous fare separately to assess motion, occlusion and timing.
