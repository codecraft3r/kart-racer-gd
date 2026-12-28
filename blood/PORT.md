# PAIN TAXI / Blood port

Keep the live Godot checkout intact. Build this game separately with Blood 0.0.23 targeting wasm32, a Three.js canvas and browser platform services. Starting points are master 752c252 and this repo's web branch at 6da3769. Keep existing vehicle assets, playable street layout, tuning, shift, daily, endless, garage, web rooms and control options. Default to a snowy mountain village on the existing city grid. Keep downtown available separately.

## Work order

1. Prove Blood's wasm32 ABI locally, then establish the simulation boundary.
2. Parallelize independent units in filtered scratch folders. No worker builds the integrated game, renders or publishes. Review each submitted file and test the combined implementation here.
3. Use fixed 60 Hz simulation ticks, a seedable route, and a persistent buffer per game. Blood owns driving, rules, AI, collisions and highway streaming. JS translates platform input / sound / network events, renders and saves settings.
4. Test deterministic daily runs, complete fares, six active rivals, loss and shift progression. Play the bundled release and check graphics, inputs and runtime errors. Keep measured frame times separate from capture runs.
5. Compare with the original and disclose remaining gaps. Leave release and source available locally.

## Browser release handoff

The Blood workflow builds on master pushes, pull requests to master and manual runs. After the simulation tests and Chrome smoke pass, download the seven-day `PainTaxi-Blood-<commit>` artifact from Actions. Extract `browser.tar` into an empty directory and serve that directory over HTTP. Its `release.json` identifies the source revision.

Production publishing defaults to off. Enable it only after reviewing distribution rights, confirming the private build repository's existing `main` branch and verifying its Vercel connection. Set the source repository's Actions variable `PAIN_TAXI_BLOOD_PUBLISH` to `true` and provide `PAIN_TAXI_WEB_KEY` as an Actions secret with write access scoped to `H-H-E/pain-taxi-web-builds`. Remove the variable to disable future publishing.

Only a current master push on `codecraft3r/kart-racer-gd` can publish. The separate Ubuntu job verifies the archive SHA-256 and revision, pushes the static output to the private build repository, then checks the revision served by `pain-taxi.vercel.app`. A missing key fails an enabled release. Pull requests and manual runs produce artifacts only.

## Simulation buffer

Every Blood file starts with namespace taxi. All indices in the persistent f64 slice s are zero based, initialized to zero. Numbers for flags (1.0 / 0.0). Angles in radians. Forward (+sin(yaw), +cos(yaw)). Functions take mut s: [f64], dt: f64 unless specified. Shared parent helpers in taxi: bound(x: f64, lo: f64, hi: f64) -> f64, approach(x: f64, target: f64, delta: f64) -> f64, gap(x: f64, z: f64, x2: f64, z2: f64) -> f64, random(mut s: [f64]) -> f64 in [0,1), nearest(s: [f64], value: f64, start: u64, count: u64) -> f64 returns nearest coordinate. Use priv fn for internal helpers and pub fn for cross-file functions. Parent handles exports.

- 0 x, 1 z, 2 yaw, 3 speed, 4 turn, 5 slip, 6 hp, 7 boost (0..1), 8 drifting, 9 drift charge, 10 boosting, 11 armor, 12 radar, 13 ammo, 14 weapon kind, 15 reload, 16 gas (-1..1), 17 steer (-1..1), 18 drift held, 19 boost held, 20 fire held, 21 repair held, 22 collision cooldown, 23 current speed limit, 24 vehicle top, 25 acceleration, 26 steering speed, 27 drift multiplier, 28 panic dampener, 29 mode (0 city/alpine, 1 highway/daily, 2 online).
- 30 sim time, 31 countdown, 32 shift, 33 remaining seconds, 34 quota, 35 shift cash, 36 total run cash, 37 score, 38 rival count, 39 seed state, 40 sound/notice event reset by parent each tick, 41 end (0 live, 1 pit, 2 fail, 3 wreck), 42 fare payout event amount, 43 fare claim id, 44 fare panic (0..100), 45 style tip, 46 boarding elapsed, 47 boarding pickup id, 48 active passenger id, 49 drop x, 50 drop z, 51 active distance class, 52 active group size, 53 active archetype, 54 fare preview, 55 fare serial counter, 56 collision panic spike, 57 target x, 58 target z, 59 target kind (1 pickup, 2 dropoff, 0 none), 60 boarding progress (0..1), 61..69 repairs and parent use.
- 70..99 road internals (70 distance, 71 multiplier). 100..106 road xs, 110..114 road zs. 120..159 five pickups, stride 8 (id, x, z, distance 0/1/2, passengers, archetype 0 standard 1 vip 2 thrill 3 commuter, wait seconds, reserved). 160..279 six city rivals stride 20 (x,z,yaw,speed,hp,score,remaining internal). 280..499 parent items and shops. 500..1267 64 traffic + highway rivals stride 12 (active 0 none/1 traffic/2 rival, x,z,yaw,speed,hp,model 0..6 fastback/estate/courier/wreck/barricade/cargo/pursuit, color index, passed, extra). 1270..1333 16 highway objects stride 4 (kind 0 none 1 boost 2 cash 3 repair, x,z,extra). 1340+ parent only.
- s[40] events 1 boost, 2 drift release, 3 crash, 4 tow, 5 start boarding, 6 boarded, 7 delivered, 8 bailout, 9 repair start, 10 repair done, 11 crate, 12..16 nitro/armor/radar/cash/weapon, 17 fire, 18 hit, 19 rival collected, 20..26 drift/takedown/near miss/draft/repair/cash/boost on highway. Parent handles countdown.

