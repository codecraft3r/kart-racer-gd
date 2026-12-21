using Godot;

/// <summary>
/// Debug-only shader hot reload. Polls the watched shader files and rebuilds the
/// material's Shader when a file changes, so look iteration does not need a game
/// restart. Cheap: one stat call per watched file every quarter second, and only
/// while running a debug build.
/// </summary>
public partial class ShaderHotReload : Node
{
    private const double PollSeconds = 0.25;

    private readonly System.Collections.Generic.List<Target> _targets = new();
    private double _elapsed;

    private sealed class Target
    {
        public ShaderMaterial Material;
        public string Path;
        public ulong Stamp;
    }

    public void Watch(ShaderMaterial material, string resPath)
    {
        if (material == null || string.IsNullOrEmpty(resPath))
            return;
        _targets.Add(new Target { Material = material, Path = resPath, Stamp = FileAccess.GetModifiedTime(resPath) });
    }

    public override void _Process(double delta)
    {
        _elapsed += delta;
        if (_elapsed < PollSeconds)
            return;
        _elapsed = 0.0;

        foreach (Target target in _targets)
        {
            if (!GodotObject.IsInstanceValid(target.Material))
                continue;

            ulong stamp = FileAccess.GetModifiedTime(target.Path);
            if (stamp == target.Stamp || stamp == 0)
                continue;
            target.Stamp = stamp;

            using FileAccess file = FileAccess.Open(target.Path, FileAccess.ModeFlags.Read);
            if (file == null)
            {
                GD.PushWarning($"ShaderHotReload: cannot read {target.Path}");
                continue;
            }

            var shader = new Shader { Code = file.GetAsText() };
            target.Material.Shader = shader;
            GD.Print($"ShaderHotReload: reloaded {target.Path}");
        }
    }
}
