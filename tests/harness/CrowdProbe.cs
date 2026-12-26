using Godot;
using System.Threading.Tasks;

// Run with the compatibility renderer and dummy audio. Includes the real
// passenger HUD and neural worker, even though the speaker output is muted.
public partial class CrowdProbe : Node3D
{
    private readonly System.Collections.Generic.List<double> _frames = new(8000);
    private ulong _previous;
    private bool _timing;

    public override void _Process(double delta)
    {
        if (!_timing) return;
        ulong now = Time.GetTicksUsec();
        if (_previous != 0) _frames.Add((now - _previous) / 1000.0);
        _previous = now;
    }

    private const string Folder = "res://artifacts/harness/crowd/";
    private async Task Shot(string name)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var frame = GetViewport().GetTexture().GetImage();
        frame.SavePng(Folder + name + ".png");
    }
    private async Task Wait(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    public override async void _Ready()
    {
        DirAccess.MakeDirRecursiveAbsolute(ProjectSettings.GlobalizePath(Folder));
        var set = new Node3D();
        AddChild(set);
        var cam = new Camera3D { Position = new(0,1,6), Fov = 29, Current = true };
        set.AddChild(cam);
        set.AddChild(new DirectionalLight3D { RotationDegrees = new(-32, -25, 0), LightEnergy = 1.5f });
        for (int i = 0; i < 6; i++)
        {
            var rider = new PassengerActor { Position = new((i-2.5f)*.86f,0,0) };
            set.AddChild(rider);
            rider.Build(Colors.White, "", 0, 18+i);
            rider.SetProcess(false);
            var mat = (ShaderMaterial)rider.GetNode<MeshInstance3D>("PassengerArt/Rider").MaterialOverride;
            mat.SetShaderParameter("frame", new float[]{0,13,29,40,48,20}[i]);
        }
        await Wait(.7);
        await Shot("lineup");
        set.QueueFree();
        await Wait(.2);
        var scene = GD.Load<PackedScene>("res://downtown_vancouver.tscn").Instantiate();
        var probe = new HarnessProbe();
        AddChild(probe);
        probe.ConfigureScene(scene, 1337, Folder+"profile");
        AddChild(scene);
        await Wait(.5);
        var shell = scene.GetNode<RetroNeonCabShell>("RetroNeonCabShell");
        bool benchmark = System.Array.Exists(OS.GetCmdlineUserArgs(), a => a == "--time-voice");
        Engine.MaxFps = benchmark ? 0 : 60;
        shell.StartRun();
        await Wait(6);
        scene.GetNode<Kart>("Kart").Freeze = true;
        _timing = benchmark;
        probe.ArrangePassenger(scene, true);

        int played = 0;
        AudioStream previous = null;
        for (int i = 0; i < 112; ++i)
        {
            if (i == 20) scene.GetNode<Kart>("Kart").SetBoardingProgress(0);
            await Wait(.18);
            var player = shell.GetNodeOrNull<AudioStreamPlayer>("PassengerVoice");
            if (player?.Playing == true && player.Stream != previous)
            {
                previous = player.Stream;
                GD.Print($"VOICE {++played} length {previous.GetLength()} pitch {player.PitchScale}");
                await Wait(.25);
                if (!benchmark) await Shot("beat"+played);
            }
        }
        _timing = false;
        if (benchmark && _frames.Count > 0)
        {
            _frames.Sort();
            double total = 0;
            foreach (double ms in _frames) total += ms;
            GD.Print($"VOICE_TIMING n={_frames.Count} fps={1000*_frames.Count/total:F2} p95={_frames[(int)(_frames.Count*.95)]:F2} p99={_frames[(int)(_frames.Count*.99)]:F2} max={_frames[^1]:F2} late={_frames.FindAll(ms => ms > 1000.0/60).Count}");
        }
        shell.ExitToMainMenu();
        shell.OpenSettings("main");
        await Wait(.55);
        await Shot("voices");
        var button = shell.FindChild("PreviewPassenger", true, false) as Button;
        button.EmitSignal(BaseButton.SignalName.Pressed);
        bool preview = false;
        for (int i = 0; i < 65 && !preview; ++i)
        {
            await Wait(.12);
            foreach (var child in button.GetChildren())
                if (child is AudioStreamPlayer player && player.Playing) preview = true;
        }
        GD.Print($"PREVIEW playing={preview}");
        shell.CloseSettings();
        probe.ReleaseAudioManagerResources();
        GD.Print($"CROWD_TEST lines={played}");
        GetTree().Quit(played == 3 && preview ? 0 : 1);
    }
}
