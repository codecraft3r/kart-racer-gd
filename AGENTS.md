# Agent guidance

- This project targets Godot 4.6 with .NET/C# (see `project.godot`).
- Use `.agents/skills/godot-genre-racing/SKILL.md` for racing-system design and implementation guidance.
- Treat its GDScript examples as algorithmic references. Preserve the project's C# implementation and translate patterns to C# when needed.
- Keep APIs compatible with Godot 4.6. Do not upgrade the engine unless requested; check the racing skill's migration notes before suggesting version-specific changes.

## Looking up game C# files

For a quick source inventory from the repository root, prefer this over a recursive PowerShell walk. It includes new, non-ignored scripts. Omit `--files` and append a pattern to search the same files.

```powershell
rg --files -g '*.cs' -g '!/artifacts/' -g '!/work/' -g '!/timelapse/' -g '!/captures/' -g '!/scratch/' -g '!/experimental/' -g '!/tests/fixtures/'
```

This is a source search shortcut. It skips hidden and ignored files. For experiments, fixtures, generated files or archived runs, search their directories explicitly. To check actual compiler membership use `dotnet msbuild kart_racer.csproj -getItem:Compile`.
