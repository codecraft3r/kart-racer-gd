# Agent guidance

- This project targets Godot 4.6 with .NET/C# (see `project.godot`).
- Use `.agents/skills/godot-genre-racing/SKILL.md` for racing-system design and implementation guidance.
- Treat its GDScript examples as algorithmic references. Preserve the project's C# implementation and translate patterns to C# when needed.
- Keep APIs compatible with Godot 4.6. Do not upgrade the engine unless requested; check the racing skill's migration notes before suggesting version-specific changes.

## Agent validation

- Share one build per source revision in a checkout. Have one agent run `pwsh -File tools/dev.ps1 build` after C# edits. The test command uses that assembly.
- For iteration, run `pwsh -File tools/dev.ps1 test -Smoke vancouver_map,vancouver_route_scratch` with exact names from `tests/<name>_smoke_test.gd`. This imports once and skips the separate boot check. Run `pwsh -File tools/dev.ps1 test` for full validation. CI always runs the full suite.
- Schedule rendered benchmarks separately from builds, imports, captures and other playtests on the same machine. Record active rivals, resolution, warm-up, duration and worst frame alongside percentiles.
- Put live worker logs under `artifacts/harness/` outside capture run folders. If workers time out, inspect their logs and retry only unfinished work in smaller batches.
