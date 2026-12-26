# Marina • 108.0 Crescendo FM

Crescendo is the default on a fresh profile. A saved station choice takes precedence. Use the brackets or the D-pad to switch. Empty cabs, including highway runs, get Marina. The local cab’s active passenger starts [the orchestral rotation](Crescendo.md). When the seat empties, the radio fades back to a fresh downbeat and holds the orchestra for the next fare. A queued fare promoted without a gap keeps the orchestra running.

## Playing and lighting

MarinaScore arranges original music in eight-bar phrases at 96 BPM. Over 64 bars the trio opens up, piano answers the guitar, tenor takes the lead for two eight-bar sections and the opening motif returns. Each new cycle reshuffles the material. Five harmonic forms use major ninths, secondary dominants, borrowed minor chords and turnarounds. A player gets a transposition, guitar patterns, piano call and response, changing fills, timing offsets, dynamics and alternate percussion takes. Motifs return deliberately. The generator continues until the player changes stations or the fare state changes.

The sampler plays individual recorded notes from a 32 kHz mono PCM bank. Panning, a short stereo room and soft peak control happen in the live mix. Keep the WAV import at **Disabled** compression with trimming and normalization off. The two-second slots are indexed by sample frame.

MIDI channels 1, 2, 3, 4 and 10 carry finger bass, nylon guitar, piano, tenor sax and hand percussion. Note starts generate the sound and a history of lighting envelopes. The radio subtracts the queued frames and device latency before reading that history. Bass feeds low light pulses, guitar drives the midrange, piano, tenor and shaker reach the high band, and the other percussion supplies accents. The city uses the same shader inputs as Crescendo's orchestral MIDI sketches. Momentum raises intensity, and Reduced Motion or City Off clears the effect.

## Sample sources

Use the **SFZ + FLAC** versions below, all published by FreePats under [CC0](https://creativecommons.org/publicdomain/zero/1.0/). These are isolated instrument samples.

- [Spanish classical guitar](https://freepats.zenvoid.org/Guitar/acoustic-guitar.html), Roberto, 2019-06-18.
- [Upright Piano KW](https://freepats.zenvoid.org/Piano/acoustic-grand-piano.html), Kawai recorded by Gonzalo and Roberto, full size, 2022-02-21.
- [Finger Bass YR](https://freepats.zenvoid.org/ElectricGuitar/clean-electric-bass.html), Yamaha RBX recorded by Andrea Biasior, finger version, 2019-09-30.
- [Tenor saxophone](https://freepats.zenvoid.org/Reed/saxophone.html), small SFZ + FLAC, 2020-07-17.
- [World percussion](https://freepats.zenvoid.org/Percussion/world-and-rare-percussion.html), Xavimart, Gonzalo and Roberto, with claves from Versilian Studios, 2020-09-05.

To rebuild the bank, extract those five archives under artifacts/radio with their top-level directories intact. Run `python -B tools/marina_bank.py` with numpy, scipy and soundfile installed. Keep the existing marina.wav.import settings. The game needs only the imported bank.

## Full shift capture

Run `pwsh -File tools/harbour_take.ps1` after import. The downtown solo driver steers from the Burrard start to a real pickup, follows the live route and brakes inside the destination. Seed 1337, cab 0, no rivals, night lighting and a preselected Winter passage make the drive repeatable. The full game mix goes directly to MovieWriter. Harbour.csv records the passenger flag, payout, music clock, envelopes, voice and ducking at each rendered frame. The run fails without payment, the two musical changes or a continuous sampler stream.

Run `python -B tools/harbour_verify.py` with NumPy and SciPy for waveform checks. Use `python -B tools/harbour_review.py` to generate the local chapter player. Keep Harbour-Review.html, Harbour.mp4, Harbour.csv and the Marina MP3 and MIDI together. Chapters and cues describe the recorded seed 1337 run. See the [frame-by-frame review and timings](Harbour.md).

Music ducks by 6.5 dB under passengers, with an additional 1.6/2.5 dB cut around 1/3.2 kHz. Warnings get 12 dB and preempt radio speech. Music solo bypasses both adjustments.

## Staged lighting fixtures and isolated score

After building and running the radio smoke test in the repo root, use Godot 4.6.3 Mono, FFmpeg, Python, OpenCV, NumPy, Pillow and mido. The capture runs silently on the machine. It uses a test profile and stages passenger boarding, destination assignment, driving rewards and fare clearance. The game decides what to play. The video combines the Music bus recordings with meters derived from the shader parameters logged at each frame. The traffic take checks the full mix separately.

~~~powershell
pwsh -File tools/crescendo_take.ps1 fare
pwsh -File tools/crescendo_take.ps1 marina
pwsh -File tools/crescendo_take.ps1 opera
pwsh -File tools/crescendo_take.ps1 traffic
python -B tools/crescendo_video.py
Godot_v4.6.3-stable_mono_win64_console.exe --headless --path . --script res://tools/crescendo_capture.gd -- --print-score
python -B tools/marina_print.py
~~~

The 160-second Marina MP3 and MIDI use the same seeded performance independent of the video. The audio has a three-second closing fade. MIDI preserves pitch, timing, gate and velocity. A different MIDI player will have its own instrument sounds.
