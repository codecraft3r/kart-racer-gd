# PAIN TAXI — Driver-Out Weapon System

Status: design proposal, 2026-12-22  
Scope: Godot 4.6 / C# combat, aiming, weapons, and destruction  
Implementation status: the first round delivered the solo/offline and live player-vs-player slice (920 city buildings, network deltas, controller/touch aim, pooled tracers/sparks and client ghost projectiles). The five-hour improvement round added all 9 destructible landmarks, staged weapon-driven vehicle destruction, Rival Gun-Out shared-pipeline firing, on-screen touch controls, HUD hit confirmation, performance hotspots, ghost-projectile/late-join network proof and disconnect hardening. Follow-up iteration added bounded stage-mesh prewarm, merged handheld weapon art, a clearer touch HUD layout, Rival semi-auto/blast/hull fixes, steady combat allocation reductions, EMP Shunt pulse replay, two-instance Street Stance plus late-join network proof, single-driver Gun-Out/Street handoff and a 640×480 touch fallback. See [`weapon-system-round2-report.md`](weapon-system-round2-report.md) and [`weapon-system-implementation-report.md`](weapon-system-implementation-report.md) for shipped scope, evidence, and remaining gaps. The first 80:20 visual pass is shipped and measured in [`visual-quality-pass-report.md`](visual-quality-pass-report.md); its remaining direction and low-cost art menu are in [`pain-taxi-visual-direction.md`](pain-taxi-visual-direction.md).

## 1. The experience

PAIN TAXI should feel like an arcade driving game that borrowed Grand Theft Auto's shooting grammar and then exaggerated it. The driver is always the person holding the gun. Aiming while moving brings them out of the driver's window as a visible gunner. Coming to a stop lets them step out beside the cab, take a shoulder-camera stance, and use the cab as cover. Every round comes out of a weapon you can see, and the street visibly reacts to it.

The design rests on four rules:

1. **The weapon is attached to a person.** No gun fires from a vehicle's centerline. Gun-Out and Street Stance both use the same driver, `WieldRig`, and muzzle position.
2. **The player aims a camera, the gun follows.** The reticle describes a point in the world. The weapon is turned toward that point and fires from its muzzle. This removes third-person parallax and makes cover behave honestly.
3. **Destruction has a gameplay result.** A broken window opens a line of sight, a wrecked cab stops a Rival, and a collapsed awning leaves debris and changes what can be used as cover. Decorative particles alone do not count.
4. **Everything has a bounded cost.** A bullet creates no node, a rocket comes from a pool, and a district is divided into destructible chunks. “Everything is destructible” means every combat object has an authored damage response at its own scale. It does not mean the whole city is one voxel simulation.

This document treats “the driver comes out” as two expressions of one combat stance:

- **Gun-Out** is the GTA drive-by: the driver leans out of the window while the cab is still moving.
- **Street Stance** is the GTA on-foot shooting: the cab brakes and holds, the driver steps out beside the driver's door, and play becomes over-the-shoulder aim and shoot.

Both are short, arcade states attached to the cab. Full on-foot exploration, sprinting, jumping, climbing, and wall-cover systems are outside this design.

## 2. What already exists

The current checkout is a useful prototype, not a blank slate:

| Area | Current behavior | Design decision |
| --- | --- | --- |
| Firing | [`Kart.ExecuteShot`](../Kart.cs) branches by `Rocket`, `Assault`, `Special`, and `WeaponId`; it fires along the kart basis and includes bespoke special cases | Keep `FireWeapon()` as an input entry point; move all validation, cadence, ammo, and trigger behavior into `WeaponRuntime` |
| Weapon data | [`WeaponCatalog`](../modes/WeaponCatalog.cs) is a pure C# table with craft costs, Mk.II stats, and four special weapons | Keep it as the shared data source and extend it with gameplay fields; retain the existing IDs and economy hooks |
| Rockets | [`RocketProjectile`](../world/RocketProjectile.cs) creates meshes and a light per launch, then allocates a sphere query and spawns another node tree on detonation | Replace with pooled projectiles and one `BlastResolver`; keep the class name only as a temporary compatibility wrapper if a caller needs it |
| Vehicle health | [`GameManager.ApplyVehicleDamageFrom`](../GameManager.cs) owns health, armor, wreck credit, respawn, and passenger consequences | Keep those outcomes, but deliver damage through `DamageService`; the existing method becomes the vehicle adapter and event source |
| Visual damage | [`CabDamage`](../CabDamage.cs), [`CrownVictoriaDamage`](../CrownVictoriaDamage.cs), and pooled [`CabDebris`](../CabDebris.cs) already model broken glass and detachable parts | Reuse their parts, thresholds, and debris pattern inside the shared damage and destruction contracts |
| Camera | [`TrackCamera`](../TrackCamera.cs) smoothly follows the vehicle and already has obstruction handling, FOV, and trauma | Extend it with Gun-Out and Street Stance poses rather than adding competing camera controllers |
| Driver | The player driver is part of the cab visuals; only passengers have an actor and rig in [`PassengerActor`](../PassengerActor.cs) | Add a lightweight driver rig and a hidden-until-used driver actor |
| City | Buildings and props are batched with `MultiMesh`; destruction stubs exist in [`world/KitBrush.cs`](../world/KitBrush.cs) and the city kits | Add chunk-indexed breakable state and alternate meshes; do not turn each window or prop into a permanent node |
| Performance | [`perf/budgets.json`](../perf/budgets.json) caps node counts at 1,600 (`solo-default`), 1,750 (`visual-worst`), 1,470 (`endless-road`), and 1,500 (`endless-six`) after the measured 2026-12-23 structural updates; matched p95 frame times stayed under 16.7 ms | Treat every new object as a node-budget decision; the weapon system adds no nodes per shot, projectile flight, impact, or broken prop |

The present firing path cannot simply be extended. Its rockets can hit their own cab on launch, assault shots have no falloff or aim ownership, EMP Horn and Side Flak search player lists directly, and none of the special weapons can hit world geometry. Three weapons also duplicate rate limiting in different places. The shared pipeline below removes those differences.

## 3. Stances, controls, and the combat loop

### 3.1 States

| State | How the player enters | What the cab does | What the driver can do | How it ends |
| --- | --- | --- | --- | --- |
| **Driving** | Default | Existing arcade physics | Drive, drift, boost, quick-fire | — |
| **Gun-Out** | Hold Aim while seated, or tap Fire for a quick shot | Keeps driving; while sustained aiming, steering authority is 80%, throttle is capped at 75%, and drift/boost are unavailable | Lean out the driver window, aim a weapon arc along the driver's side (`front 60°` through the side to `rear 60°`), shoot and reload | Release Aim after 0.16 s; duck in; no manual exit needed |
| **Braking to exit** | Tap Enter/Exit from Driving | Auto-brakes at up to 16 m/s²; player steering is ignored | Waits with weapon lowered | Vehicle reaches 2.0 m/s; then Street Stance. Releasing the button cancels while still moving |
| **Street Stance** | Braking completes | Parking brake holds the cab; no player steering; hazard lights and a small “COVER” indicator show it is held | Driver moves in a 9 m tether around the cab, aims, fires, reloads, and uses the cab body as cover | Press Enter/Exit; auto-return if the cab is pushed beyond 10 m or is wrecked |
| **Return dash** | Enter/Exit from Street Stance, or automatic recall | Handbrake stays on | Player control is suspended; the driver follows a short collision-checked path to the driver's door in 0.20–0.65 s, then becomes seated | Animation ends; Driving or Gun-Out resumes |
| **Knocked down** | Driver health reaches zero, or a vehicle rams the driver above 6 m/s | Handbrake stays on | No input for 0.6 s; scripted knockback, then automatic recall. The cab takes 15 hull damage and is stunned for 1.5 s | Return dash completes |

Street Stance is a combat attachment to the cab, not a second traversal game. The driver can walk and strafe, turn, hug the cab as cover, and get back in. There is no jump, sprint tree, parkour, ledge, ladder, or arbitrary cover snapping in the first implementation.

The driver is allowed to exit only after the cab has slowed. Pressing Enter/Exit at highway speed therefore produces a short, readable brake-and-hop rather than launching a physics character onto the road. Releasing the button before the cab stops cancels the exit.

### 3.2 Input contract

The names below become input actions. Existing keyboard bindings keep their current defaults.

| Action | Keyboard / mouse | Gamepad | Touch | Notes |
| --- | --- | --- | --- | --- |
| `aim_weapon` | Hold right mouse button | Hold LT | Drag in the right aim zone | The same action produces Gun-Out from Driving and aims in Street Stance |
| `fire_weapon` | F or left mouse button | RT | FIRE | Tap in Driving for a quick lean-fire; hold repeats only for automatic weapons |
| `leave_vehicle` | E | Y | CAB / ENTER | Brake-and-exit, or return to cab |
| `reload_weapon` | R | X | Long-press FIRE or small reload icon | Manual reload; also triggers automatically on an empty magazine |
| `use_gadget` | G | RB | GADGET | Fires the equipped cab gadget; unavailable in Street Stance |

`InputBindings` currently stores only keyboard keys. Add a small binding-kind field so a default can be a mouse button while still saving keyboard rebound values. `aim_weapon`, `leave_vehicle`, `reload_weapon`, and `use_gadget` all go through the same rebinding conflict check. Existing `fire_weapon` remains F in the settings list.

Mouse aiming captures the pointer only during an active combat stance. Releasing the stance returns the pointer to its previous visibility and mode. The camera is controlled by the combat target, so menus and mouse-driven UI cannot accidentally fire a weapon.

### 3.3 Entering and leaving

1. **Quick-fire from Driving.** Tapping Fire requests one shot at the first valid frame of a 0.24 s Gun-Out cycle. The driver pops out, fires once, and ducks back unless Aim remains held. A machine gun only enters sustained fire when Fire itself is held or Aim is held.
2. **Gun-Out.** Aiming rotates the torso and weapon within the vehicle's side arc. The driver's arm keeps the wheel at zero and the weapon arc is clamped at the window frame. Shots outside the arc are not silently redirected; the reticle dims and the weapon lowers until the player turns back into the arc.
3. **Street Stance.** On exit, the driver appears at the vehicle's authored `DriverDoorAnchor`, with a 0.18 s door/pop transition. The cab is locked to handbrake and keeps its real collider. If the cab is pushed, the driver's tether follows the cab until the 10 m recall threshold.
4. **Return.** The return dash is an arcade hop, not teleportation during normal distance. It traces a capsule along the side of the cab. If the direct door side is blocked, it tries the opposite side; if both are blocked, the driver receives a 0.5 s recall delay and tries again. While returning, the driver cannot be targeted by aim assist.

The parked cab is expected to be rammed. Its normal `Kart` physics stays active, so Rivals can shove it off the driver, wreck it, or use it as a traffic obstacle. Street Stance therefore has a real cost: the player gives up mobility and the cab is exposed.

### 3.4 Driver and camera presentation

The vehicle model gains two anchors per supported vehicle: `DriverDoorAnchor` and `GunnerShoulderAnchor`. The cab does not need a full articulated skeleton.

- **Driver rig.** One root, three pivots: `Torso` (yaw and lean), `AimPivot` (pitch), and `WeaponSocket`. The body, head, and hands share cached meshes and materials; the rig only rotates the pivots. Three cached hand poses cover two-handed long gun, shoulder-mounted launcher, and one-handed utility. Each pose mounts the current weapon mesh. There is no per-weapon skeleton or per-frame mesh merge.
- **Gun-Out.** The seated visual hides its upper body and shows the Gun-Out torso and arms at the driver's window. The mesh never clips through the roof: yaw is clamped to the weapon arc and pitch to −25°…+35°.
- **Street Stance.** A single `DriverActor` (a lightweight `CharacterBody3D` capsule) becomes active and the seated/Gun-Out torso is hidden. It uses the same `WieldRig`. Vehicle movement is 4.6 m/s; walking while aiming is 2.4 m/s. Acceleration and stop are short enough to feel responsive, and floor snap/max slope follow the ground geometry. One achieved `MoveAndSlide` call runs per physics tick, with no per-driver ray fan.
- **Cover.** When the camera-to-driver-to-target line crosses the cab, the cab blocks the shot normally. The driver's collision capsule is slightly narrower than the shoulder-camera offset so the cab can be hugged without the aim pivot protruding through the door.
- **Camera.** One `TrackCamera` remains current. Gun-Out shifts the chase target to the gunner's shoulder anchor and shortens the look-ahead. Street Stance blends to a 2.7 m over-the-shoulder camera, 0.55 m toward the weapon shoulder, 1.55 m high, FOV −8°, with obstruction checks against world geometry. All blends use the existing exponential smoothing and reduced-motion rules. Switch the vehicle-mesh visibility cull mask only if the camera would clip the cab while sitting behind its door; no second Camera3D is created.

Animation is deterministic from stance state and time. The door opens with a cached pivot or mesh swap; the torso, aim pivot, and weapon follow the current aim solution. Hats, badges, paint, and player livery remain attached through the shared material path.

## 4. Aiming and shooting

### 4.1 One reticle, three positions

Every shot is solved through the same three points:

1. **Eye ray.** From the active camera through its center/reticle, intersecting world combat layers up to the weapon's maximum range. This asks, “what is the player pointing at?”
2. **Aim point.** The eye-ray hit, or the current assisted target's selected part. For projectile weapons, a target moving across the reticle gets a lead correction: `aimPoint = targetPoint + targetVelocity * flightTime`; for targets under 8 m/s this is shown and used. `flightTime` uses projectile speed and distance, not a magic constant.
3. **Muzzle path.** The actual muzzle is tested against world/cab geometry toward the aim point. If blocked, the weapon lowers, the reticle disappears, and no round is consumed. If clear, hitscan rounds travel from muzzle to aim point; projectiles launch from the muzzle toward it.

This is the key difference from the current code. Camera aim never originates bullets at the vehicle. It also means the visible barrel and bullet trail agree, even when the shoulder camera sits a half-meter to the side of the driver.

For lobbed weapons, the eye-ray hit becomes the landing point. The solver fits the launch pitch to that distance within the weapon's fixed speed range and draws a dotted arc from the muzzle. A too-close or too-far landing point clamps to the legal range; the arc turns amber when clamped. The projectile does not use aim magnetism.

### 4.2 Aim assist

The assist exists to make fast vehicles and small parts readable with a controller; it does not play the shot for the player. It is solved at 30 Hz or when the camera aim direction changes by more than 0.5°. Candidates come from `CombatRegistry`, a small array of alive combat actors and nearby breakable IDs refreshed at 10 Hz, not from a scene-tree scan.

**Eligible targets** are hostile drivers, Rival karts, wrecks that still have a live system, and breakable objects inside an aim cone. Own cab, own driver, noncombat fare pedestrians, pickups, and friendly actors are excluded before scoring. A hostile candidate must pass three checks: within weapon range, inside the current assist cone, and an unobstructed eye-to-target ray against the world mask.

For each eligible candidate, `AimSolver` computes:

`score = angleDot * angleWeight + currentTargetBonus + threatBonus - normalizedDistancePenalty - leadError`

- `angleDot` is the cosine between camera forward and direction to the candidate's aim part.
- `currentTargetBonus` is 0.22 while the previous target remains inside `1.25 ×` the acquisition cone or within 0.25 s of a line-of-sight break; this prevents reticle flicker.
- `threatBonus` is 0.10 for an actor currently aiming at the player and 0.05 for a vehicle closing at more than 4 m/s.
- Breakable props earn the bonus only when the reticle is very close to them (half the hostile cone), so a bin beside a Rival does not steal the lock.
- A candidate without a clear eye ray is skipped; there is no target marker through the cab or a wall.

The acquisition and bullet-correction radii depend on input:

| Input | Soft acquisition cone | Sticky release | Bullet correction | Free-aim override |
| --- | ---: | ---: | ---: | --- |
| Mouse | 4.0° | 5.0° | 2.5° at 20 m, falling to 0.6° at 40 m | Deliberate mouse motion beyond 2° from the current target suspends assist for 0.35 s |
| Gamepad right stick | 8.0° | 10.0° | 4.5° at 20 m, falling to 1.0° at 40 m | Stick excursion beyond the acquisition cone opens a 0.35 s free-aim window |
| Touch drag | 10.0° | 12.5° | 5.0° at 20 m, falling to 1.2° at 40 m | Direct drag past 5° overrides assist |

Assist corrects direction only within the shown reticle cone. It never changes target selection after the trigger is pressed, never adds damage, never moves a round around a wall, and never corrects a rocket past a cover check. For a machine gun, the correction is sampled once per round; the spread cone is applied after correction so sustained fire still blooms.

### 4.3 Reticle and feedback

The reticle has four readable states and never relies on color alone:

| State | Shape and color | Meaning |
| --- | --- | --- |
| **Free aim** | Ivory corner brackets | Valid world point; no combat target |
| **Hostile target** | Coral brackets with a small chevron and name/health sliver | A legal actor or vehicle is softly tracked |
| **Break point** | Cyan segmented ring around the hit part | A weak point, tire, sign, or breakable structural part |
| **Blocked / forbidden** | Amber bar under the reticle; brackets collapse inward | Own cab, noncombat actor, insufficient ammo, reloading, or muzzle blocked by cover |

On a confirmed hit, the brackets make a short inward tick; a lethal hit adds an X. The audio layer is shot → impact → confirm, not a single noise. Reduced motion removes reticle breathing but keeps all four shape states. Aiming shows the target's actual health, never an inferred “danger” badge.

### 4.4 Firing state

`WeaponRuntime` owns one simple state per holder:

`Ready → Firing → Cycling/Settling → Ready`, with `Reloading` and `Empty` as parallel resource states.

- A trigger edge is consumed once, so one press cannot fire a second shot when a cooldown ends.
- Automatic fire repeats only while the trigger is held and only at the weapon's cadence.
- Manual reload cancels firing, consumes rounds from reserve when the timer completes, and can be interrupted by entering Street Stance only if the magazine is still empty; the weapon then resumes reloading after the entrance. For V1, a reload may continue through the 0.2 s camera blend.
- Swapping pickups takes `0.22 s`; the old weapon drops as a pickup only if it has at least one magazine of ammunition, otherwise it is discarded. Pulling a new weapon cancels reload.
- Skill modifiers such as `overclocked_ordnance` change cadence and capacity through a resolved `WeaponStats` value. They do not become branches inside the firing loop.

## 5. The arsenal

Weapons are split into **handheld** weapons, which use the driver's `WieldRig` and aiming system, and **cab gadgets**, which fire from the vehicle and remain usable only while seated. A player can hold one handheld weapon and one gadget. This keeps GTA's readable “one gun in hand” silhouette while preserving the current crafting and countermeasure roles.

The numbers below are the starting tuning values, not a claim from a playtest. Damage is in the game's current whole-HP units. “Reserve” excludes the loaded magazine. Mk.II values follow the existing catalog convention: the Mk.I value is listed first, Mk.II second.

### 5.1 Handheld weapons

| ID / name | Trigger and handling | Damage and reach | Capacity / reload | Hold and shot behavior | World response |
| --- | --- | --- | --- | --- | --- |
| `rattle_mg` — **RATTLE CAN** | Full auto; 10 rounds/s; 0.12 s spin-up skipped for the first shot | 6 per hit; hitscan, 55 m; full damage to 28 m, linearly to 60% at 55 m | 36 + 72; full reload 1.65 s | Spread 1.25° moving / 0.55° still, bloom +0.12° per shot to 2.4°, recovery 7°/s. Each hit adds 0.25 m/s impulse and a small panic tick | Shreds glass, hydrants, signs, and light props; concrete takes 35% damage; hits visible parts through the same `ShotResolver` |
| `problem_rpg` — **PROBLEM SOLVER** | Single launch; 1.75 s reload between shots; 0.12 s arming time | Direct 95; splash 55 at center to 20 at edge; 5.5 m radius; projectile 34 m/s for 3.2 s | 1 + 2; reload 1.75 s | Starts 0.65 m out from the muzzle, outside the cab collider. Straight flight; lead marker on targets below 40 m. No auto-aim inside 5 m. Splash on the shooter is ×0.35 | Breaks glass and T1 props in a hit, strips T2 structures, starts building stage damage, pushes vehicles by 9 m/s at center falloff, and opens the line of sight that the blast crosses |
| `side_flak` — **CURBSIDE SPECIAL** (rename of the existing `side_flak` ID) | Pump action; 0.75 s per shot | 8 pellets × 9 = 72 maximum; hitscan, 8 m full → 22 m at 25% | 6 + 12; shell-by-shell reload 0.38 s, firing interrupts | Spread 5.0° from hip, 3.8° while stationary; center-of-mass assist for vehicles, no pellet curvature. A full blast adds up to 12 m/s impulse | One centered close blast kills a Rival, strips a shopfront, and knocks a T1 prop into its fragments |
| `pinball_gl` — **PINBALL** (new) | Single lob; 0.95 s cycle | 65 center to 20 edge; 4.5 m radius; shell speed 24 m/s at a solved loft angle; fuse 1.5 s | 4 + 4; full reload 2.0 s | Two world bounces before impact detonation; impact after the first bounce; dotted fixed-speed trajectory preview. No target snap to a moving vehicle | Deliberately changes cover and brings vertical splash onto low rooftops, awnings, and clusters of props |
| `magnet_harpoon` — **BOUNTY HOOK** | Single shot; 0.85 s cycle; projectile travel at 60 m/s | 25 / 35 on hit; 32 m; tether slows the target 45% for 1.5 s and drags it 2 m toward the shooter | 3 / 4 loaded; 1.6 s reload | Traveling harpoon with a pooled cable mesh; assist only selects an unobstructed vehicle or breakable, never an actor | Pulls a Rival out of cover, anchors to breakable shop fittings, and keeps the existing bounty payout event |

`magnet_harpoon` is still a handheld weapon for the first implementation. If it complicates the driver pose, its V1 fallback is a cab gadget with the same stats; it does not get a second dismounted implementation.

### 5.2 Cab gadgets

| ID / name | Trigger | Effect | Capacity / cadence | Stance rule |
| --- | --- | --- | --- | --- |
| `emp_horn` — **EMP HORN** | Gadget button | 30 / 35 damage and 2.5 s stun in 11 / 14 m; zero passenger panic | 3 / 4 charges; 2.4 s cooldown | Available only while seated; radial query uses `CombatRegistry` and the blast-style effect resolver |
| `oil_slick` — **OIL SLICK DROPPER** | Gadget button | Places a 3.2 / 4.4 m slick behind the cab for 6 s. At above 4 m/s, a vehicle takes 20 / 25 impact damage and 2.2 s traction loss. Own cab and owner are immune for 1.5 s | 4 / 6 charges; 0.75 s cooldown; max 3 live per owner and 6 worldwide | Available only while seated; a slick is a pooled hazard record, not one node per droplet |
| `emp_shunt` — **EMP SHUNT** | Gadget button or automatic pickup | 25 damage, 1.5 s stun, 8.5 m, zero passenger panic | One charge; replaces the gadget, not the handheld gun | Available only while seated; retains the rescue role from Stage 01 |

Existing Mk.I/Mk.II costs in `WeaponCatalog` remain the economy source. For new weapons, Mk.II adds an explicit modifier rather than duplicating a second row: Rattle Can gets +12 magazine rounds and −0.15 s reload; Problem Solver gets +1 reserve; Pinball gets +0.5 m blast radius and +1 reserve. Existing side-flak, harpoon, horn, and slick upgrade costs stay attached to their IDs.

### 5.3 Pickups and legacy mapping

- `Assault` pickups and the `assault` ID resolve to `rattle_mg`.
- `Rocket` pickups and the `rocket` ID resolve to `problem_rpg`.
- The existing `side_flak` pickup/craftable resolves to **Curbside Special** without renaming its saved key.
- A pickup replaces the handheld slot and fills it with the pickup's canonical load. A gadget pickup replaces only the gadget slot. `emp_shunt` no longer overwrites a crafted handheld weapon.
- Pickup crates are themselves breakables: shooting one destroys the crate and removes the weapon until its normal respawn window. The contents are not awarded to the shooter. This gives target denial a cost and makes the “everything is destructible” rule consistent.

### 5.4 Balance targets

The tuning target is a 1.5–3 second kill against a moving Rival when a useful fraction of shots land. It is not a perfect-accuracy duel.

| Target | Rattle Can at perfect hits | Problem Solver | Curbside Special | Pinball | Bounty Hook |
| --- | ---: | ---: | ---: | ---: | ---: |
| Rival cab, 80 HP | 1.33 s | 1 direct hit | 1 centered blast inside 8 m | 2 near hits | 3 hits |
| Player cab, 100 HP | 1.67 s | 1 direct hit leaves 5 HP; any follow-up wrecks | 72 at point blank, leaving 28 HP | 2 hits | 4 hits |
| Interceptor, 130 HP | 2.17 s | 2 hits | 2 hits | 2 hits | 4 hits |
| Street Stance driver, 60 HP | 1.0 s | direct hit knocks out | 1 centered blast knocks out | 1 direct blast knocks out | 3 hits |

The perfect-hit figures are ceilings. Spread, falloff, cover, and a moving target make the practical machine-gun kill closer to 2–3 s. A rocket is intentionally the best answer to a slow or parked cab; a machine gun and shotgun are the better answers to a driver who has stepped out and can dodge.

## 6. Damage and destruction

### 6.1 One damage contract

Everything that can be hurt implements the same small contract, or has an adapter that does:

`ApplyDamage(in HitInfo) → DamageResult (Applied, Blocked, Destroyed, Part, Surface)`

`HitInfo` carries:

- origin, aim point, impact point, and surface normal
- direction and impulse
- damage amount and type: `Ballistic`, `Pellet`, `Explosive`, `Shock`, `Crush`, or `Fall`
- `SourceActorId`, `SourcePeerId`, `WeaponId`, `ShotId`, and server tick
- hit body, shape/part ID, and `DamageRootId`
- an `IgnoreBody`/`IgnoreRoot` exclusion for the shooter and own cab

`DamageService` is the only place that reduces health, applies resistances, grants wreck credit, triggers armor or Auto-Flare, or asks a receiver to change stage. `GameManager.ApplyVehicleDamageFrom` stays as an adapter so existing fare, bounty, Rival wreck, and respawn rules continue to work while the callers migrate.

Invariants:

1. Offline, the local process is authority. In multiplayer, only the server may resolve a shot, decrement ammo, knock down a driver, or break a prop.
2. A direct hit takes direct **or** splash damage, never both. One shot and one blast can damage a `DamageRootId` at most once; a vehicle with six collision shapes still takes one blast result.
3. Each large structure part is its own `DamageRootId`, so one blast can strip a building's storefront pieces while still being capped to eight structure parts per blast.
4. A friendly filter runs before aim assist and again before hit application. Own cab, own driver, noncombat fare pedestrians, and pickups are excluded from auto-targeting; noncombat fare actors are also placed on a collision mask that weapon queries ignore.
5. Auto-Flare is a pre-damage interception in `DamageService`, not a check repeated by each projectile. It consumes one charge on the first qualifying explosive hit.

### 6.2 Materials and damage types

The material multiplier is read from the receiver's `DestructibleProfile` or vehicle part. The base weapon number is not multiplied twice.

| Material | Ballistic / pellet | Explosive | Crush / ram | Shock / EMP | Typical objects |
| --- | ---: | ---: | ---: | ---: | --- |
| Glass | 1.50 | 2.50 | 2.00 | 0.00 | Windows, lamps, windscreens, phone booths |
| Wood | 1.00 | 1.50 | 1.00 | 0.00 | Stalls, benches, café sets, crates |
| Sheet metal | 0.60 | 1.25 | 1.00 | 0.00 | Awnings, signs, fences, news boxes |
| Steel | 0.50 | 1.20 | 0.80 | 0.00 | Lamp posts, barriers, moorings |
| Concrete | 0.35 | 1.00 | 0.60 | 0.00 | Kerbs, walls, building cores, rubble |
| Vehicle hull | 1.00 | 1.00 | 0.75 | 0.00 | Karts, parked cars, Interceptor |
| Electronics | 0.70 | 1.50 | 0.50 | 2.00 | Neon signs, traffic panels, arcade cabinets |

EMP damage is applied through a vehicle/driver stun profile instead of hull health. A dead electrical sign raises sparks and stops glowing; it does not become a generic explosion. A glass pane creates shards and removes its collider; it does not instantly destroy the building core behind it.

Explosive falloff is a smooth ramp from `1.0` at the nearest registered surface point to `0.2` at the edge, with a `t^1.5` curve. The resolver uses the closest point on each part's registered local bounds, not the origin of a chunk body. A blocker ray from blast center to that point determines whether cover protects the target; a target receives one result from all overlapping shapes.

### 6.3 Destruction tiers

Every destructible object is authored at one of three scales. The scale describes how much content and physics the object can afford, not whether it can be attacked.

| Tier | Health and stages | Examples | Visual and gameplay response | Reset |
| --- | --- | --- | --- | --- |
| **T1 — street prop** | 10–30 HP; 1 stage | Hydrants, bins, café chairs, news boxes, glass panes, small signs, pickups, low planters | Collider disabled; intact `MultiMesh` instance hidden or swapped; 3–6 pooled fragments and a surface decal/impact mark; optional authored effect such as a hydrant spray | Respawn on chunk timer (25–45 s) or shift reset |
| **T2 — fixture or vehicle** | 40–140 HP; 2–3 stages | Lamp posts, benches, bus shelters, awnings, kiosks, fences, road barriers, market stalls, parked traffic | First stage dents/loses panels; final stage folds, breaks, or detaches. Main collider changes to a smaller broken shape; larger fragments share a pool; no full rigid-body simulation unless the profile marks one iconic piece | Chunk reset at Shift boundary; vehicles use their normal repair/respawn rules |
| **T3 — structure or landmark** | 180–600 HP; 3–4 stages | Kit buildings, hotels, repair shop exteriors, piers, large signage, boss props, building roofs | Authored stages: intact → stripped facade/storefront → breached/opened → rubble. Each stage has a cached visual variant and simplified collider set. Debris is mostly cosmetic and pooled; at most four iconic bodies use physics. The footprint becomes a low rubble obstacle | Rebuilt on chunk unload/reload or a new Shift, never by a per-frame timer |

This covers all combat content:

- **Vehicles.** Hull, glass, doors, bumpers, lamps, rooftop signs, and exposed driver use part descriptors. Existing `CabDamage` and `CrownVictoriaDamage` become visual receivers driven by damage events; breakable glass and part removal keep their current thresholds. A wreck is a T2/T3 state with a visible stripped cab, smoke slot, and reduced collision footprint.
- **Drivers.** `DriverActor` is a separate health root (60 HP). In Street Stance, body hits damage the driver. Explosions damage both driver and cab when both are in the blast. In Gun-Out, cab armor covers the torso: only blasts and rear/side hits that reach the exposed part damage the driver. Driver zero-health is a knockout and auto-recall, with no gore and no lost run.
- **Street fixtures.** T1/T2 entries above. Each authored prop type gets one profile and one fragment style, shared across all placements.
- **Buildings and landmarks.** Each of the 12 city-block variants gets cached stripped, breached, and rubble variants plus per-stage collision descriptors. Storefront glass, awnings, signs, and rooftop props can be independent T1/T2 parts attached to the same chunk. The building core is T3. A skyscraper breaks at authored floors and crown pieces; nobody simulates every floor independently.
- **Projectiles, hazards, and pickups.** An oil slick is a timed hazard record, a pickup case is a T1 prop, and an in-flight rocket can be shot down by a validated `ShotResolver` hit (orbital collision only, no aiming assist).
- **The cab's own cover.** Shooting the cab while the driver is outside always resolves against the actual cab part in front of the driver. The damage layer never “protects the player by intention”; it protects them because the ray hits the cab first.

### 6.4 Making the city cheap to break

The city must not gain one node per window, lamp, or damaged panel. `DestructibleWorld` owns chunk state and uses the same streaming boundaries as `TrackBuilder` and `EndlessRoadChunk`.

Each chunk keeps:

- a compact array of `BreakableState` structs: profile ID, health, stage, flags, respawn timer, and owning instance index
- `StaticBody3D` collision collectors shared by the chunk's fixtures, with lookup tables from `(body RID, shape index)` to breakable ID; a broken stage disables or swaps only the relevant shape-owner/shape
- references to the cached `MultiMesh` batches for intact, damaged, and broken variants
- a `DestructibleDescriptor` catalog produced by the kit builder: local AABB, profile, instance index, stage transforms, optional lighting/VFX slot, and whether it blocks a blast ray

When a T1 prop breaks, the chunk updates one `MultiMesh` instance transform to hide it, disables its shape, and pushes a pooled fragment event. No new Godot node exists for the prop, shard, or decal. When a T2 fixture changes stage, it swaps its chunk-side variant batch or material and collider descriptor. A T3 structure swaps to its cached stage mesh and collision set, then queues at most four local break events so a single large blast cannot create a frame spike.

`DestructibleChunkState` is saved or replicated only as sparse stage deltas. It resets in O(changed entries) when the road chunk is recycled or a Shift restarts; untouched chunks pay no reset cost. Buildings do not need a `RigidBody3D` per window or per rubble piece.

The city kit already builds one surface per variant and batches with `MultiMesh`. The extension is data and mesh generation: `CityBlockKit` adds damage-stage variants and collider descriptors, while `TrackBuilder` places their transforms into the chunk batches. A building's visual and collision data are created together, so a hit at a wall always resolves to a real breakable part.

### 6.5 Destruction timing and feedback

1. `ShotResolver` finds the body and shape; `DestructibleWorld.Resolve` maps it to a breakable ID or vehicle part in constant time.
2. `DamageService` applies the damage once and decides the new stage immediately, so line of sight and cover change on that tick.
3. `DestructionScheduler` applies visual changes with a four-break-per-tick budget. Health and collision state are immediate; nonessential fragments and decals may trail by a frame or two.
4. Feedback comes from the material profile: sound cue, debris type, light pulse, camera impulse only if the local player is close, and an optional gameplay hazard. No per-hit UI node is created.
5. The HUD can show the broken part's material and stage only where it helps aiming (for example, “armored glass” becomes “open”). It never shows a generic health bar above every prop.

## 7. Runtime architecture

```mermaid
flowchart LR
    Input["InputBindings / touch"] --> Stance["StanceController"]
    Input --> Runtime["WeaponRuntime"]
    Camera["TrackCamera / AimCamera anchor"] --> Aim["AimSolver"]
    Registry["CombatRegistry"] --> Aim
    Aim --> AimSol["AimSolution"]
    AimSol --> Runtime
    Runtime --> Shots["ShotResolver"]
    Runtime --> Pool["ProjectilePool + BlastResolver"]
    Shots --> Damage["DamageService"]
    Pool --> Damage
    Damage --> Kart["Kart / DriverActor receivers"]
    Damage --> World["DestructibleWorld by chunk"]
    Damage --> Events["Economy, audio, HUD, hit markers"]
    World --> Debris["DebrisPool / MultiMesh"]
```

Proposed C# ownership, all under `combat/` except the world state:

| Type | Responsibility | Explicitly not responsible for |
| --- | --- | --- |
| `WeaponCatalog` (existing, extended) | Pure data: IDs, names, costs, tiers, base stats, aliases, wield style, fire mode, damage type, hit and blast profiles | Nodes, input, quaternions, timers |
| `WeaponRuntime` | Per-holder equipped ID, magazine/reserve, cadence window, reload, trigger edge, resolved stats | Finding targets or applying damage |
| `AimSolver` | Candidate scoring, sticky target, LoS, lead, muzzle validation, reticle state | Reading health or changing health |
| `StanceController` | Driving / Gun-Out / Braking / Street / Return state machine, authority checks, input mapping | Driving forces or projectile physics |
| `DriverActor` + `DriverRig` | Capsule movement, tether, cached torso/aim pivots, weapon socket, knockback | Weapon stats or hit detection |
| `ShotResolver` | Reused ray queries, pellet fan, penetration limit, part lookup, hit dedup | Deciding target blame or reward |
| `ProjectilePool` + `ProjectileActor` | Fixed-capacity pooled rockets/grenades/harpoons, swept motion, bounce/fuse, launch ownership | Health, rewards, or UI |
| `BlastResolver` | One distance/LoS/falloff pass, per-root dedup, one result per receiver | Spawning visuals or decrementing ammo |
| `DamageService` | Resistance, one-shot application, Auto-Flare, KD/credit events, vehicle adapter | Scene-tree scanning or node creation |
| `DestructibleWorld` + `DestructibleProfile` | Chunk state, lookup tables, stages, shape enable/swap, reset, sparse delta | Per-frame ray polling or rigid-body debris simulation |
| `DebrisPool` | Fixed pools for shards, impact marks, smoke/sparks, a small number of physical pieces | Gameplay hit detection |

`AimSolver` returns a small value-type `AimSolution`: origin/muzzle, aim point, target root, part ID, reticle state, lead flag, and `IsBlocked`. `WeaponRuntime` consumes it and produces a `FireRequest`. `ShotResolver` or `ProjectilePool` turns that request into zero or more `HitInfo` instances. `DamageService` is the only component that calls a receiver. This ordering makes online validation and unit tests possible without a full scene.

### 7.1 Vehicle and driver coupling

`Kart` keeps its existing physics, input sequence, camera target contract, passenger logic, and public game-facing methods. Its changes are adapters:

- `FireWeapon()` remains the input entry point and calls `WeaponRuntime.TryTrigger(...)` for the local/offline case; networked callers go through the combat request RPC.
- `ApplyCentralImpulse`, `ApplyStun`, `ApplyEmpSlow`, `SetPanic`, and `RecordAttacker` remain available to damage effects through narrow adapters.
- `ApplyVehicleDamageFrom` becomes a wrapper that builds a `HitInfo` and calls `DamageService`; the old body of that method moves behind the vehicle receiver path so passenger panic, Rival wreck credit, Interceptor despawn, and depot respawn are preserved.
- `TrackCamera` keeps `TargetVehiclePath`, `BaseDistance`, `BaseHeight`, FOV, roll, and `AddTrauma`. A new `SetCameraMode(stance, driverActor)` feeds the same smoothing code.

The existing specials (`oil_slick`, `emp_horn`, `side_flak`, `magnet_harpoon`), `BumperCrate`, and AI calls to `TriggerGunnerShot` are migrated one at a time. During migration, legacy methods can call the new runtime and return early only for weapons already migrated; there is never a second parallel damage implementation for the same shot.

### 7.2 AI

Rivals use the same `AimSolver`, `WeaponRuntime`, and `ShotResolver`. An AI produces an `AimSolution` plus a difficulty error: its aim point is jittered inside the target's bound, it acquires a target after a short reaction delay, and it cannot see through the same cover rays as the player. Rivals stay in Gun-Out for the street-raiding loop; only authored bosses or scripted events use Street Stance. This keeps six-rival combat inside the vehicle physics budget and prevents a crowd of on-foot AI from fighting over sidewalks.

## 8. Multiplayer and authority

The existing multiplayer code treats the server as authority and sends remote kart input as sequenced requests. Weapons follow that pattern with separate combat messages.

| Message | Channel | Contents | Server validation |
| --- | --- | --- | --- |
| `CombatInputRpc` | Unreliable, 30 Hz | sequence, move axis, quantized aim direction, stance buttons, held weapon generation | Sender owns the actor, stance is legal, tether/collision valid, aim finite and normalized, cadence/ammo checked |
| `StanceEventRpc` | Reliable | enter/exit/KO/return, actor ID, root pose, stance generation | Only server emits; clients reject out-of-order generations |
| `FireHeldRpc` | Unreliable for automatic held fire; reliable for one-shot/launch | sequence, weapon generation, quantized aim, shot ID | Server re-solves sight and muzzle path; no client-supplied hit target or damage |
| `ShotEventRpc` | Unreliable after authoritative spawn | shot ID, shooter, weapon ID, muzzle/aim point, seed | Clients spawn a pooled visual only; the server's simulation owns impacts |
| `CombatSnapshotRpc` | Unreliable, 20 Hz | actor root, aim yaw/pitch, stance flags, health bucket, weapon generation | Clients interpolate; discrete changes remain reliable deltas |
| `BreakDeltaRpc` | Reliable / periodic snapshot | chunk ID, breakable ID, stage, revision, sparse reset marker | Server only; late join receives chunk snapshots before chunks are shown |

Local muzzle flash, tracer, recoil, and audio play immediately to make latency invisible. Hit confirmation, ammo changes, driver health, and stage breaks arrive from the server. The local player can predict the driver's own capsule movement in the same way the cab is smoothed if the measured feel needs it; the initial network implementation uses server simulation plus interpolation, matching the existing kart path, and only adds client prediction after a latency capture shows it is necessary.

Pickups and ammo are claimed and spent on the server. A client cannot forge a break stage by sending a hit, cannot fire a weapon it does not own, cannot send a stale `FireHeldRpc` after consuming a pickup, and cannot count the same shot twice. A blast carries one `ShotId`, so repeated collider results and retries resolve once.

## 9. Performance contract

The current performance work shows two constraints plainly: the scene has only a few hundred nodes of headroom in the measured city scenarios, and p95 frame time is already near 60 Hz. The weapon system therefore has to lower per-effect cost while it adds content.

| Resource | Hard cap / rule | Why |
| --- | --- | --- |
| Live projectiles | 24 total; 8 per team/owner, first-in first-out | Bounds swept motion and network messages |
| Tracer quads | 128-instance ring buffer, one `MultiMeshInstance3D` | Machine-gun fire never creates nodes |
| Impact marks / decals | 64 entries in one shared `MultiMesh`; oldest reused | Shooting walls stays cheap |
| Simulated shards and dents | 192 pooled transforms in shared batches; max 4 `RigidBody3D` debris pieces | T1/T2/T3 breakage stays visual and predictable |
| Flash lights | 2 pooled `OmniLight3D`, no shadows, 0.18 s maximum | Explosions cannot flood draw/light cost |
| Break applications | 4 per physics tick; excess queue for up to two frames | One large blast cannot create a long frame |
| Blast candidates | 32 closest registered roots; 8 structure parts | Bounded shape-query result set and damage calls |
| Aim refresh | 30 Hz or 0.5° change; registry refresh 10 Hz | No scene-tree search per frame |
| Persistent nodes per shot, projectile, impact, pickup, or prop | 0 | Preserves the 1,400–1,650 node ceilings |
| Draw-call increase at rest in Driving | No change from the default chase view | Driving remains the dominant scene |
| Draw-call increase while aiming or breaking | Target ≤ 20 for the driver rig, weapon, traces, and active debris combined | Shared materials and batches |

Acceptance measurement for the first combat slice:

- **Scenario:** six city Rivals plus local player in Street Stance, three nearby T1/T2 breakables, two Rival Gun-Out shots per second, and twelve live projectiles during a ten-second window.
- **CPU:** combined `PerfProbe` time for combat tick, aim solve, destruction update, and debris update has p95 ≤ 0.60 ms; no single script-side combat spike over 3.0 ms on the reference machine. The benchmark must report the baseline and attack-run p95 frame time in the same conditions, not claim an FPS lock.
- **Allocation:** no steady-state managed allocation in `WeaponRuntime`, `AimSolver`, `ShotResolver`, `DamageService`, or `DestructibleWorld` loops. Godot query result objects may be reused or disposed, but new arrays, LINQ enumerables, lambdas, and per-hit node/materials are rejected in review.
- **Physics:** one ray query per hitscan pellet, one swept ray per projectile per tick, zero per-frame breakable queries. Blast queries reuse their `PhysicsShapeQueryParameters3D` and sphere size per radius bucket.
- **Rendering:** keep `perf/budgets.json` node ceilings where possible; draw calls in the combat scenario are compared with a matched no-combat run; any ceiling change needs matched baseline/post evidence in the same change. The 2026-12-23 round deliberately raised `solo-default` to 1,600 and `visual-worst` to 1,750 for the authored breakables and pickup hitboxes, and raised `endless-road` from 1,450 to 1,470 after a matched baseline run measured 1,450 vs. 1,460 post (five pickup hitbox pairs). See the implementation report for measurements.
- **Reset:** shift reset clears pools, hazards, reticles, pending breaks, and chunk state without new allocations or leaked `GodotObject`s.

The existing performance tooling is extended rather than replaced: add `CombatTick`, `AimSolve`, `DestructionTick`, and `DebrisTick` hotspots to `PerfProbe`, and a finite `combat` performance scenario to `PerfBenchmark`. A test harness can disable visuals to isolate logic cost; rendered captures remain the evidence for feel and draw cost.

## 10. Build order

Each slice leaves the game playable and uses the same contracts. Do not start with a city-wide rubble project.

### Slice A — Pop out and hit something

- Add the damage types, `DamageService`, `ShotResolver`, `WeaponRuntime`, `AimSolver`, and vehicle receiver adapter.
- Implement Rattle Can and Problem Solver through the new pipeline; map legacy Assault and Rocket pickups.
- Add the driver rig, Gun-Out, brake-to-exit, Street Stance, return dash, and `TrackCamera` combat anchors.
- Exclude fare pedestrians and own cab from assist; prove muzzle cover and vehicle/driver hit resolution.
- Add unit checks for cadence, trigger edges, reload, blast falloff and dedupe, and server validation. Add one rendered capture of Gun-Out, Street Stance, and a rocket impact.

Exit condition: a player can drive, hold Aim to shoot a Rival from the window, stop and step out, kill a Rival or a parked prop, get shoved by a Rival, and return to the cab without a duplicate fire/damage path.

### Slice B — The street answers back

- Add `DestructibleProfile`, `DestructibleWorld`, chunk lookup, pooled debris/decals, and T1 props in the city kit.
- Convert pickup cases, BumperCrate crates, hydrants, signs, café props, and light fixtures first.
- Move rocket/MP5/special hit presentation to material-driven feedback and add the break budget scheduler.
- Convert current vehicle visual damage to `DamageService` events while keeping the existing `CabDamage` thresholds as the baseline.

Exit condition: every registered T1 prop can be broken by the three handheld weapons, the change is visible to another peer, and breaking a row of café props produces no node growth or frame spike over the combat budget.

### Slice C — The full small arsenal

- Add Curbside Special, Pinball, Bounty Hook, EMP Horn, Oil Slick, and EMP Shunt on the shared contracts.
- Use `WeaponCatalog` as the one table for pickups, crafting, HUD, and Mk.II modifiers; keep all existing saved weapon IDs.
- Add reticle states, projectile lead/landing preview, hit markers, reduced-motion behavior, and audio layers.
- Add weapon pickups for the three handheld roles and a small two-slot loadout readout: weapon in hand, gadget on the cab.

Exit condition: all eight weapon/gadget entries are reachable from their intended pickup or craft source; the complete arsenal uses one resolver and one damage service; the balance table is met in repeatable target tests.

### Slice D — Real buildings, real streaming

- Add damage-stage meshes and collision descriptors for the 12 city-block variants, plus the landmark variants that share the kit language.
- Integrate break deltas with chunk streaming and late join; reset stage state with the chunk.
- Expand the AI combat intent and add Rival Gun-Out behavior; keep general Rival AI in vehicles.
- Run the six-Rival combat benchmark on the reference machine and capture a 1080p and ultrawide review set.

Exit condition: buildings and landmarks visibly progress through their authored states, a freshly streamed chunk restores state correctly, and the combat performance scenario passes without raising the existing node ceilings.

## 11. Decisions to validate with the first playable slice

These are the assumptions this design makes. They should be checked in Slice A before more content is authored:

1. **Street Stance is cab-attached.** A 9 m fighting space, automatic cab hold, and a short return dash fit PAIN TAXI better than free on-foot roaming. If players want to walk away, that becomes a separate movement-mode design with its own streaming, camera, and AI cost.
2. **Driver knockout is a comedic setback.** Zero driver health causes a knockback, a brief auto-recall, and a small cab penalty. It does not end the Shift or remove the fare.
3. **Fares are never aim targets.** Fire sources and assist exclude noncombat fare actors. The city can be loud without turning a taxi shift into an unnecessary civilian-shooting mechanic.
4. **The building kit is the destruction unit.** Every building gets real authored stages and a gameplay collider change; skyscrapers do not simulate individual floors or voxels. The exact spectacle budget (how many facade panels fall in a fully collapsed tower) is tuned after Slice D captures.
5. **One handheld plus one gadget is enough.** This preserves the current single-weapon HUD and makes the driver silhouette unambiguous. A full GTA weapon wheel can be added later by changing the slot policy, not the aim, hit, damage, or projectile layers.

## 12. Definition of done for the system

- A local player can drive, quick-fire, hold Aim for Gun-Out, brake and enter Street Stance, aim with mouse or stick, fire every handheld weapon from a visible muzzle, reload, get knocked out, and return to the cab.
- A remote peer sees the same stance, weapon, ammo, driver health, muzzle direction, impacts, and broken stages; a client cannot author a hit or break.
- Every registered prop, fixture, building, landmark, pickup, hazard, vehicle part, and driver is reachable through `DamageService` and has a defined visual and gameplay response.
- Own cab, fare pedestrians, and pickups cannot be acquired by aim assist; cover, muzzle blockage, blast line of sight, and per-root dedupe are covered by focused tests.
- The six-Rival combat scenario stays inside the CPU, physics, allocation, pool, draw-delta, and node ceilings in Section 9, with baseline and attack runs captured on the same machine.
- `WeaponCatalog` is the only stat source; `Kart.ExecuteShot`, `RocketProjectile`, and each special weapon no longer contain separate hit/damage implementations.

