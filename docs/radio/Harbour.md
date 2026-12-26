# Harbour Centre â€¢ PAIN TAXI radio review

26 December 2026 Â· Godot 4.6.3 Mono Â· Windows Â· [Capture and verification steps](Cruise.md#full-shift-capture)

![The handbrake turn during the passengerâ€™s last line](harbour/turn.jpg)

The screenshots, audio review and benchmark results below document the development checkout. The merge keeps the existing master branch materials for pavement, building surfaces and water, so the final background shading can differ.

## One uninterrupted fare

The 50.07-second movie follows the Burrard launch to Harbour Centre. The script selects night, cab 0 and the Winter passage at 48 seconds, then uses the same steering, acceleration, braking and drift actions a player has. Godot runs the solo shift at 60 physics ticks per second with seed 1337, no competing cabs and no countdown. The test uses a high quota to keep the shift open. It reads the live destination and street route. It never places a rider, clears a fare, sets a score or injects a momentum boost.

| Movie time | Picture and sound | What worked and what to watch |
| --- | --- | --- |
| 0â€“10 s | Two bars at the curb, then the approach. | Bass, soft percussion and clipped guitar leave room for the engine. The empty lane keeps the radio easy to hear, though it makes downtown feel unusually quiet. |
| [12.50 s](harbour/boarding.jpg) | Boarding at 0.30 m/s. The orchestra enters at 12.60 s. | The ticks and door sound make the transition legible. The band hands off on its next eighth note. The crossfade lasts one eighth at 96 BPM. |
| [16.9â€“18.5 s](harbour/turn.jpg) | A real drift coincides with the last passenger line. | The voice stays intelligible. Music dips 6.5 dB and the presence cut peaks at 2.5 dB, then releases. The inside tree briefly blocks part of the chase view. Camera occluder fading would help here. |
| 23 s | Midrange makes the shops respond while taller windows take the upper register. | The amber shops give the blue road a warmer edge. The pavement reflections read more clearly than the sky between towers. |
| [43.57 s](harbour/payment.jpg) | $220 base and $40 for the coffee request. The seat empties at 0.29 m/s. | The payout chime marks the downbeat. Bass and shaker return before the guitar. The city keeps its earned momentum as the sound settles. |

The run reaches 37.2% momentum. It demonstrates a partial rise. A long streak or a high highway multiplier would be needed for a recording of the upper range. Reduced Motion and City Off clear the light parameters. The radio smoke test checks the full multiplier numerically.

## Same block, same camera, 23 seconds

| First pass | Final |
| --- | --- |
| ![Solid glowing display bays](harbour/first-pass.jpg) | ![Shelves, door frames and recessed light](harbour/storefronts.jpg) |

A flat light layer initially obscured the shelf shadows. The final shader masks the emitted light with the same coordinates as the frames, transoms and displays. The awnings and warm bay lights sit below cooler tower windows. Separate traveling pulses follow world positions on lamps, rails, water and road surfaces. The slower sky response leaves the route arrow and markings readable.

## Sync and music

MovieWriter recorded the full game mix and picture together at 1280 Ã— 720 and 30 fps using the Dummy driver. The local player starts muted. No microphone, speaker capture or replacement soundtrack was used.

The trace has 1,502 frames and zero reported generator skips. The verifier compares a second of the encoded mix in each third of the fare with the source waveform at the playback position used by the shaders. It avoids speech, fades and deep ducking. Positive offsets mean the audio in the movie trails the logged clock. These measurements do not include physical display or output latency, or the intentional smoothing of light envelopes.

| Movie time | Offset | Normalized correlation |
| --- | ---: | ---: |
| 21.35 s | +13.4 ms | 0.638 |
| 27.60 s | +9.4 ms | 0.765 |
| 36.85 s | +13.4 ms | 0.815 |

The [Marina](Cruise.md#sample-sources) listening copy runs 160 seconds. All 64 bars have distinct ordered instrument and pitch patterns. The MIDI contains all 2,427 note starts with matching channels, pitches and velocities. Timing differs by at most 10 samples at 32 kHz (0.3125 ms). The tenor plays 24 notes between 60 and 97 seconds, answering the piano. Its attacks are more uniform than a live player's. More soft takes and longer breath shapes are the next musical improvement.

## Validation

The shared C# build completed with zero warnings and errors. The focused radio, Vancouver dispatch, map and route scratch tests passed. The shared full-suite log also reached the final boot check after 46 smoke tests. The radio test exercises priority speech, solo bypass, full filter release, station clocks, pause, retuning, radio off and reduced motion.

## Rendered performance

Intel Iris Xe, GL Compatibility, Windows Debug, 1280 Ã— 720, VSync disabled, Dummy audio. Both scenarios use seed 1337 with six seconds of warm-up and twenty measured seconds per pass. Times are elapsed milliseconds per frame. The highway uses the six-rival driving workload. The downtown workload exercises repeated pickup and payment transitions. These figures are independent of the fixed-rate movie.

| Scenario | Pass | Active rivals (min) | Frames | FPS | p95 | p99 | Worst | Over 16.67 ms |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Downtown | Before | 2 | 1,984 | 99.2 | 13.94 | 29.98 | 54.10 | 49 |
| Downtown | After | 2 | 1,765 | 88.2 | 15.77 | 37.15 | 398.93 | 74 |
| Downtown | Repeat | 2 | 1,935 | 96.7 | 14.91 | 28.09 | 51.36 | 61 |
| Highway | Before | 6 | 2,932 | 146.6 | 9.54 | 11.12 | 22.41 | 1 |
| Highway | After | 6 | 3,009 | 150.4 | 9.68 | 11.24 | 23.94 | 3 |

The 399 ms stall did not recur. The downtown repeat had a 0.97 ms higher p95 and a 1.89 ms lower p99 than baseline. Highway p95 rose by 0.14 ms. Check longer downtown runs before drawing a conclusion about rare stalls.

The first post-change passes overlapped a separate Godot test session and were excluded. The repeat checks monitored other Godot console processes. Dispatch and HUD work also changed in this checkout between builds, so the comparison measures the integrated game. These short runs cannot isolate shader cost or establish a stable speedup. In the first non-overlapping downtown pass, 375.49 ms of the 398.93 ms worst frame landed in the draw phase at 14.59 seconds. A separate browser workload was active on the computer. The capture does not establish causality. The baseline highway GPU counter reported an implausible value, so the table uses wall-clock timings.

Repeat on an idle machine from the project root. Give each run a fresh output directory.

~~~powershell
foreach ($scenario in 'pickup-dropoff','endless-six') {
    $out = Join-Path (Get-Location) "artifacts/harness/harbour-$scenario-$(Get-Date -Format yyyyMMdd-HHmmss)"
    New-Item -ItemType Directory -Path $out | Out-Null
    Godot_v4.6.3-stable_mono_win64_console.exe --path . --resolution 1280x720 --position=-32000,-32000 --disable-vsync --audio-driver Dummy res://downtown_vancouver.tscn -- "--perf-scenario=$scenario" "--perf-output=$out" --perf-duration=20 --perf-warmup=6 --perf-drive
}
~~~
