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

## Godot skill library

- The repo's canonical skill set lives under `.agents/skills/`. The Godot subset installed for this project is also linked into the Codex (`~/.codex/skills`) and OpenCode (`~/.config/opencode/skills`) skill directories.
- Load skills by task: `godot-genre-racing` for vehicles and racing; `godot-csharp`, `godot-physics`, `godot-3d-essentials`, `godot-nodes-scenes`, `godot-resources`, `godot-signals-groups`, and `godot-multiplayer` for core Godot work; `fps-shooter` for weapons, ballistics, and combat networking; `godot-ui-control`, `game-feel`, and `performance-optimization` for HUD and tuning; `godot-shaders`, `godot-animation`, `godot-audio`, and `godot-export` for those areas. `router` routes the installed Gamedev pack.
- Pack examples can target newer Godot releases. Treat GDScript examples as algorithmic references and keep the project's C# code compatible with Godot 4.6.3 and .NET 8.
- The gamedev pack was installed with `npx skills add gamedev-skills/awesome-gamedev-agent-skills -y`; `skills-lock.json` records the pack source and hashes.

## Looking up game C# files

For a quick source inventory from the repository root, prefer this over a recursive PowerShell walk. It includes new, non-ignored scripts. Omit `--files` and append a pattern to search the same files.

```powershell
rg --files -g '*.cs' -g '!/artifacts/' -g '!/work/' -g '!/timelapse/' -g '!/captures/' -g '!/scratch/' -g '!/experimental/' -g '!/tests/fixtures/'
```

This is a source search shortcut. It skips hidden and ignored files. For experiments, fixtures, generated files or archived runs, search their directories explicitly. To check actual compiler membership use `dotnet msbuild kart_racer.csproj -getItem:Compile`.
