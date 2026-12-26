# People and passenger voices

In Settings use **Voice** to choose Varied, Mellow, Lively or Off. Speaker Auto picks a new speaker for the next fare. A numbered speaker pins the voice. Pitch and pace fine-tune the result. Test Voice uses the same local model and voice bus. Save and Apply persists the choices. Stories have captions even with voices switched off.

## Game integration

- The six models share six immutable GPU animation textures. Each indexed body uses one surface. Clips consist of 10 idle, 14 walk, 10 run and 14 wave frames plus a custom seated pose. The shader interpolates the sampled frames. The base geometry uses 1,300 to 1,817 vertices per outfit. Two MultiMeshes cover the 16 moving pedestrians and three cover the 40 Vancouver bystanders. Reduced motion freezes the walking strips and disables bystander animation.
- The story file is UTF-8 text with three pipe-separated beats per row. The extension uses the same raw export convention as the map. Stories are drawn without replacement within a process. Short rides, cancellations and restarts can cut a story short. Each client chooses stories locally. The appearance seed travels from the local curb to the local seat. Multiplayer replicas have a cosmetic fallback, so other clients may see another outfit.
- The deck contains 3,693 stories, 11,079 distinct spoken beats. 96 isolated OpenCode Go Beam Contributor writing jobs used authenticated zero-price input, output and cache reads. The provider does not expose a parameter count for this route. Empty drafts from an earlier model were discarded. Nine offline Qwen2.5 0.5B Instruct workers drafted reactions and themes. Their output was highly repetitive. Selected ideas were edited into reactions and the contest story generator, with 16 roles, 16 events and 12 matched twists. The 3,072 combinations reuse lines. No generator or remote language service runs during play.
- Format, length, repeated lines and a list of content terms were screened automatically. The deck was sampled, not fully reviewed by a person. Expect occasional grammar issues and uneven jokes. Review before public distribution.
- Speech is limited to the three story beats and preview. Existing emergency barks, objective messages and payout receipts stay text-only. Models vary in naturalness. Pitch, pace, speaker selection and punchline timing provide variation without emotion prompts or voice cloning.

## Native voice setup

The Windows x64 .NET 8 game build references tools/FareVoice/FareVoice.csproj. Its post-build step extracts the bundled archive into its own ignored bin/model folder. The Windows helper runs as a separate process with one CPU inference thread. Raw text goes through private pipes. It requires no downloads, credentials or network during gameplay. The process exits on input closure. Missing helpers, other platforms, headless runs and late replies leave captions available. Cold starts can miss speech on a fast pickup.

The editor uses `tools/FareVoice/bin/FareVoice.exe`. For Windows releases use `pwsh -File tools/package-windows.ps1 -Godot $env:GODOT`. It publishes a self-contained win-x64 helper under `FareVoice` beside `PainTaxi.exe`, extracts the bundled model and model card, and checks the story deck in the export log. The packaging check asks the helper to synthesize one line over its pipes and rejects a timeout, invalid PCM length or silence. This check runs without playback. A bare Godot export omits the helper. Keep the entire extracted package together.

## Sources

- [Quaternius modular men and women converted by Ducz.CharacterCreator](https://github.com/LuanDucate/Ducz.CharacterCreator), CC0 1.0. Female Casual, Formal and Punk, male Casual Hoodie, Suit and Worker. Imported in Blender, welded, decimated, recolored, resampled and baked. Only the adapted body data are used during play.
- [Sherpa-ONNX TTS model archive](https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/vits-piper-en_GB-vctk-medium-int8.tar.bz2) containing the 22,147,535-byte quantized Piper VCTK medium model, 22,050 Hz and 109 speaker IDs. The repack omits non-English dictionary files. The original [model card](https://huggingface.co/rhasspy/piper-voices/blob/main/en/en_GB/vctk/medium/MODEL_CARD) is retained inside vctk.zip. [Edinburgh VCTK corpus](https://datashare.ed.ac.uk/handle/10283/3443) by Yamagishi, Veaux and MacDonald, [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).
- [Sherpa-ONNX](https://github.com/k2-fsa/sherpa-onnx) 1.12.40, [ONNX Runtime](https://github.com/microsoft/onnxruntime) and [eSpeak NG](https://github.com/espeak-ng/espeak-ng). Before redistribution review the model and training provenance, native runtime dependencies, corresponding source and eSpeak NG data obligations separately. The dataset notice alone does not settle all redistribution terms.

## Reproduction

Run dotnet build, then run Godot 4.6.3 Mono with the arguments below. The probe uses an isolated profile, renders the six models, boards a rider, observes three distinct audio streams, tests the settings preview and saves PNGs under artifacts/harness/crowd.

    godot --path . --rendering-driver opengl3 --audio-driver Dummy --resolution 1280x720 res://tests/harness/crowd_probe.tscn

## Local verification on 25 December 2026

The Godot 4.6.3 Mono / .NET 8 debug build succeeded without warnings. All 42 headless smoke scripts and 48 seated passenger assertions passed during integration. After adding voice controls the final rendered HUD suite reported 129 passes. The native passenger test detected three different story buffers plus working preview playback on two successive runs. The first probe captured the six bodies, settings and captions. A second run used --time-voice and disabled VSync for measurement. Audio output was Dummy in-game. Auditions are separately rendered by the actual speech helper.

Intel Iris Xe, OpenGL Compatibility, Windows. Times are wall-clock frame intervals, not GPU timestamps. The stress case ran 30 seconds after a 3-second warmup with six live rivals, FAST 1080p output, seed 1337. The separate 720p voiced test held the taxi stationary while the city ran and the worker synthesized three lines. Its measured interval excludes model startup and capture overhead.

| Run | Average FPS | p95 ms | p99 ms | Worst ms | Over 16.67 ms |
|---|---:|---:|---:|---:|---:|
| City before | 97.73 | 14.59 | 17.91 | 60.86 | 41 / 2932 |
| City final | 98.62 | 14.15 | 16.46 | 35.83 | 25 / 2959 |
| Voiced ride | 111.88 | 12.44 | 13.88 | 70.20 | 6 / 2391 |

These single runs do not establish a sustained 60 FPS lock or isolate the source of the worst hitch. Review live audio on speakers, first pickup latency, comedy quality, long sessions and release packaging before shipping.
