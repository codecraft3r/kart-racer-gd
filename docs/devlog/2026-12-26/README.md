[Visual dev log](../README.md) · 26 December 2026 · [← Previous entry](../2026-12-25/README.md)

# A passenger changes the score

![The expressway at sunset with Marina on the radio and a live display of four lighting bands](expressway.webp)

An empty cab gets **Marina**, a live instrumental arrangement at 96 BPM. The generator chooses chord sequences, guitar rhythms, piano responses and percussion fills. It plays recordings of nylon guitar, upright piano, fingered bass and hand percussion. The same note events drive the lights.

A pickup switches **108.0 Crescendo FM** to one of ten orchestral excerpts. When the seat empties, the orchestra pauses and the band comes back on a fresh downbeat. The other stations and Radio Off remain available.

## The first fare in three frames

| Time in the demo | What to watch |
| --- | --- |
| **00:01.8** · Empty cab | ![Marina playing downtown before the first pickup](cruise.webp) |
| **00:06.6** · Passenger aboard | ![Vivaldi playing with a destination marker and high momentum](winter.webp) |
| **00:12.3** · Fare cleared | ![Marina returns while the momentum meter is still high](back-to-marina.webp) |

The last frame separates two decisions. The passenger determines the music. Momentum determines how strongly the city responds. A good run can keep the lights bright after the passenger leaves.

## What changed during review

The first capture had a passenger in the cab while the HUD still showed **Searching**. The test had put the passenger in the seat without assigning a destination. Running the normal destination step made the route display agree with the audio.

| Early capture | Corrected capture |
| --- | --- |
| ![Early Winter capture with an inconsistent searching label](monitor.webp) | ![A destination marker in the second fare with the Carmen prelude](carmen.webp) |

## How we checked the timing

Godot recorded the driving view at 30 frames per second. The test staged boarding, fare clearance and momentum changes. The game selected the music from that state. The strip beneath the footage was added for review using the lighting values logged on each frame.

The live band sends note velocities directly to the lighting system. The orchestral tracks use MIDI sketches derived from each performance. The four meters show low, mid, high and attack levels after the momentum adjustment.

- The focused radio test passed all 32 checks.
- The generator reported zero skipped buffers in four recorded runs.
- Six audio checks against the Winter and Carmen playback clocks differed by 6.7–13.4 ms, less than one video frame. This measures timing in the captured video.
- A separate full-mix take kept the engine, passenger and radio audible together. It measured −19.8 LUFS integrated with a −4.1 dB true peak.

<details>
<summary>Capture notebook · early camera checks and contact sheets</summary>

| First framing | Short recording test |
| --- | --- |
| ![Initial downtown framing](peek.webp) | ![Frames from the short recording test](samp.webp) |
| **Downtown route** | **Expressway route** |
| ![Downtown camera checks](overview.webp) | ![Expressway camera checks](highway.webp) |
| **Fare transition test** | **Final sequence** |
| ![Review frames from the fare transition](fcheck.webp) | ![Final contact sheet across downtown and highway runs](final.webp) |

</details>
