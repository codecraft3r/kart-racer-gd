# Windows release candidates

This project targets Godot 4.6.3 Mono, .NET SDK 8.0.422 and Windows x64. The manual Windows release candidate workflow pins and verifies both Godot downloads. It creates an internal artifact. It does not publish a store release or a web build.

## Build locally

Install the matching Mono export templates and Git LFS. In a PowerShell 7 shell at the repository root, run the following with the path to the console executable.

```powershell
pwsh -File tools/package-windows.ps1 -Godot $env:GODOT
```

The script uses a new directory under artifacts/harness, copies tracked working files, imports assets, publishes a self-contained ReadyToRun assembly, checks map inclusion and notices, and starts the packaged executable. Add new resources to Git before packaging. Distribute the ZIP as a unit. The executable needs the PCK and the managed runtime folder. For a local test, extract the archive to a writable folder and run PainTaxi.exe.

## Acceptance checks

- Run tools/dev.ps1 test and tools/test_multiplayer_local.ps1. Check a second join after disconnect. Command-line clients wait for the host to choose the scene.
- Run the packaged game with the perf/efficiency.md arguments and an absolute writable performance output path. Use the same resolution, driver, audio mode, warmup, seed and duration for comparisons. Run benchmarks one at a time. Use tools/check-perf-budget.ps1 -RequireEndless60 for the strict zero-late-frame check.
- When updating Vancouver geometry, run python tools/bake_cab_walls.py with NumPy and Shapely 2.1 and include assets/maps/opencities_vancouver/cab_walls.bin. The bake slices visible near geometry one metre above ground and reserves the road ribbons, drive-through approaches and player spawn. The shoreline loop remains independent.
- Verify first launch, keyboard and controller, real sound, city payout and repair, highway streaming, relaunch and saved progress on a separate PC. If an unsaved warning appears, keep the game open until the write succeeds. Automatic reward retries are in memory and cannot survive forced termination.
- Before commercial distribution, resolve the outstanding soundtrack records described in assets/audio/licenses/Suno_Commercial_Terms.md and review third-party notices. The local candidate is unsigned.
