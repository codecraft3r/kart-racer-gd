# Agent guidance

- This project targets Godot 4.6 with .NET/C# (see `project.godot`).
- Use `.agents/skills/godot-genre-racing/SKILL.md` for racing-system design and implementation guidance.
- Treat its GDScript examples as algorithmic references. Preserve the project's C# implementation and translate patterns to C# when needed.
- Keep APIs compatible with Godot 4.6. Do not upgrade the engine unless requested; check the racing skill's migration notes before suggesting version-specific changes.

## Godot skill library

- The repo's canonical skill set lives under `.agents/skills/`. The Godot subset installed for this project is also linked into the Codex (`~/.codex/skills`) and OpenCode (`~/.config/opencode/skills`) skill directories.
- Load skills by task: `godot-genre-racing` for vehicles and racing; `godot-csharp`, `godot-physics`, `godot-3d-essentials`, `godot-nodes-scenes`, `godot-resources`, `godot-signals-groups`, and `godot-multiplayer` for core Godot work; `fps-shooter` for weapons, ballistics, and combat networking; `godot-ui-control`, `game-feel`, and `performance-optimization` for HUD and tuning; `godot-shaders`, `godot-animation`, `godot-audio`, and `godot-export` for those areas. `router` routes the installed Gamedev pack.
- Pack examples can target newer Godot releases. Treat GDScript examples as algorithmic references and keep the project's C# code compatible with Godot 4.6.3 and .NET 8.
- The gamedev pack was installed with `npx skills add gamedev-skills/awesome-gamedev-agent-skills -y`; `skills-lock.json` records the pack source and hashes.
