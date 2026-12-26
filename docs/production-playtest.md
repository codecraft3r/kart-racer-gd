# PAIN TAXI production polish playtest

## Decision to make

Can a new player read the road, understand their passenger, finish a fare and choose to drive again? Treat 8.5/10 as a target for human ratings. Automated smoke tests and frame times cannot assign that score.

## Recruitment and setup

Recruit eight people who have not played this build. Include at least three occasional racing players, two regular arcade racers and two people who use reduced motion or find camera shake uncomfortable. Let each person choose their input device. Aim for four controller and four keyboard sessions. Never require a player to disable a comfort setting.

Use fresh test profiles with the starter taxi, the same opening route and no unlocked upgrades. Keep real saves untouched. Record the build, monitor refresh, machine, output resolution, render preset, input device and audio preferences. Use a separate facilitator and observer when practical. Ask permission before recording. Avoid collecting names or contact details on the score sheet.

## Twenty-minute session

1. **First minute.** Start at the title. Say “Pick a cab and start earning money.” Stay quiet. Record seconds to the first drive, missed focus states and any time the player needs help.
2. **Minutes 1–5.** Say “Find a customer and deliver them.” No extra hints for 90 seconds. Record first turn, first curb stop, premature exits, missed payments and whether the player can explain the amount received. Ask “What did that passenger want?” after the fare.
3. **Minutes 5–9.** Let the player take a second rider. Ask what changed about their driving. Observe steering corrections, camera comfort, whether pedestrians look like obstacles and whether chatter covers safety cues. Ask them to service a damaged taxi. Note entrance, hold and exit failures separately.
4. **Minutes 9–13.** Run the highway with six rivals when available. Ask for a close pass, drift and boost. Record whether they can distinguish a pass from a hit, tell which side a rival passed on, and recover cleanly. Stop at any report of discomfort.
5. **Minutes 13–16.** Ask the player to inspect another cab, try a paint option, switch the 3D setting and return to play. Record lost focus or undesired changes. Show three street-level images with the district HUD covered and ask which locations they remember.
6. **Minutes 16–20.** Say “You can finish here or play another shift.” Record the choice before asking for ratings. Ask “What looked unfinished?”, “What made you want to keep going?” and “What would you change first?” Capture exact short quotes with permission.

## Proposed gates

- At least seven of eight finish the first fare without coaching. At least six can explain the payout and a passenger preference.
- At least six distinguish the three streets and choose another shift. Treat this as formative feedback, not a retention forecast.
- No blocked controller flow, lost save, unreadable stop cue or unresolved severe motion discomfort.
- Ask for independent 0–10 ratings of driving, readability, world atmosphere, passenger personality, sound, menus and overall polish. Anchor 5 as functional with frequent distractions, 8 as cohesive with occasional rough edges, and 10 as ready to recommend without caveats. Report every individual score and the median overall rating. The target is a median overall rating of at least 8.5 with no category median below 7.
- Separately measure a packaged release on target hardware with normal audio. Alternate the baseline and candidate three times on each route for at least three minutes after warmup. Verify six active rivals and highway streaming. Report p95, p99, worst frame, number of frames over 16.67 ms and visible hitches. A strict 60 FPS claim requires zero over-budget frames in the measured intervals.

## Triage

Record timestamp, mode, input, intended action, actual result and reproduction steps. Fix progression blockers and comfort issues first. Prioritize repeated misreads over cosmetic preferences. Repeat failed tasks with fresh players. Keep actual player observations separate from scripted test evidence.
