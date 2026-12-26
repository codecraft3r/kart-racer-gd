using Godot;
using System;

public partial class Kart
{
    public void ConfigureIdentityGlow(Color color)
    {
        Node3D existing = GetNodeOrNull<Node3D>("IdentityGlow");
        if (existing != null)
            return;

        var glowRoot = new Node3D { Name = "IdentityGlow", Position = new Vector3(0.0f, -0.23f, 0.0f) };
        var glowMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(color.R, color.G, color.B, 0.62f),
            EmissionEnabled = true,
            Emission = color * 0.85f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 0.25f,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        glowRoot.AddChild(new MeshInstance3D
        {
            Name = "IdentityRing",
            Mesh = new TorusMesh { InnerRadius = 0.85f, OuterRadius = 1.04f, Rings = 36, RingSegments = 5 },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = glowMaterial
        });
        if (!IsAI)
            glowRoot.AddChild(new OmniLight3D
            {
                Name = "GlowLight",
                LightCullMask = 4,
                LightColor = color,
                LightEnergy = 0.5f,
                OmniRange = 4.8f,
                ShadowEnabled = false,
                Position = Vector3.Up * 0.28f
            });
        AddChild(glowRoot);
    }

    public void PlayPickupEnterAudio()
    {
        if (IsLocalPlayer)
            AudioManager.Instance?.PlayLocal(AudioManager.Cue.PickupEnter, -2.0f);
    }

    public void BroadcastFareCompletedAudio()
    {
        BroadcastAudioCue(AudioManager.Cue.FareComplete, -1.0f);
    }

    public void BroadcastPassengerBailoutAudio()
    {
        BroadcastAudioCue(AudioManager.Cue.PassengerBailout, -1.0f);
    }

    public void BroadcastDestroyedAudio()
    {
        BroadcastAudioCue(AudioManager.Cue.Destroyed, 1.0f, (float)GD.RandRange(0.94, 1.02));
    }

    public void BroadcastRespawnAudio()
    {
        BroadcastAudioCue(AudioManager.Cue.Respawn, -1.0f);
    }

    private void UpdateBoardingAudio(float progress)
    {
        if (progress <= 0.01f)
        {
            _lastBoardingAudioStep = -1;
            return;
        }

        int step = Mathf.Clamp(Mathf.FloorToInt(progress * 4.0f), 0, 3);
        if (!IsLocalPlayer || step <= _lastBoardingAudioStep)
            return;

        _lastBoardingAudioStep = step;
        AudioManager.Instance?.PlayLocal(AudioManager.Cue.BoardingTick, -5.0f, 0.92f + step * 0.08f);
    }

    private void BroadcastAudioCue(AudioManager.Cue cue, float volumeDb = 0.0f, float pitchScale = 1.0f)
    {
        Vector3 position = GlobalPosition;
        if (Multiplayer.HasMultiplayerPeer())
        {
            Rpc(nameof(PlayKartAudioCueRpc), (int)cue, position, volumeDb, pitchScale);
            PerfProbe.Count(PerfEvent.AudioRpcSent);
        }
        else
            PlayKartAudioCueRpc((int)cue, position, volumeDb, pitchScale);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void PlayKartAudioCueRpc(int cueValue, Vector3 position, float volumeDb, float pitchScale)
    {
        AudioManager manager = AudioManager.Instance;
        if (manager == null)
            return;

        AudioManager.Cue cue = (AudioManager.Cue)cueValue;
        // Collision trauma is applied once in the collision resolver. Only the
        // destruction blast keeps its camera kick on the audio-cue path.
        if (IsLocalPlayer && cue == AudioManager.Cue.Destroyed &&
            GetViewport().GetCamera3D() is TrackCamera camera)
            camera.AddTrauma(1.0f);

        if (IsLocalPlayer && !IsAI)
        {
            if (cue is AudioManager.Cue.PassengerBailout or AudioManager.Cue.Destroyed)
                manager.DriveEvent("wreck");
            if (cue == AudioManager.Cue.CollisionHeavy) manager.DriveEvent("crash");
            if (cue == AudioManager.Cue.FareComplete && !Multiplayer.IsServer())
                manager.FareMoment(PanicMeter < 25, ActivePassenger?.IsGolden == true);
        }

        switch (cue)
        {
            case AudioManager.Cue.FareComplete:
                if (IsLocalPlayer)
                {
                    manager.PlayLocal(AudioManager.Cue.Cash, -2.0f, (float)GD.RandRange(0.98, 1.04));
                    manager.PlayLocal(AudioManager.Cue.FareComplete, -1.0f, pitchScale);
                }
                break;
            case AudioManager.Cue.PassengerBailout:
            case AudioManager.Cue.Respawn:
                if (IsLocalPlayer)
                    manager.PlayLocal(cue, volumeDb, pitchScale);
                break;
            case AudioManager.Cue.Destroyed:
                manager.PlayWorld(AudioManager.Cue.Destroyed, position, volumeDb, pitchScale, 115.0f);
                manager.PlayWorld(AudioManager.Cue.Explosion, position, -2.0f, 0.82f, 125.0f);
                break;
            default:
                manager.PlayWorld(cue, position, volumeDb, pitchScale);
                break;
        }
    }

    public void TriggerSpeechBubble(string text)
    {
        if (Multiplayer.IsServer() || IsOffline())
        {
            if (Multiplayer.HasMultiplayerPeer())
                Rpc(nameof(SpawnSpeechBubbleRpc), text);
            else
                SpawnSpeechBubbleRpc(text);
        }
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void SpawnSpeechBubbleRpc(string text)
    {
        var label = new Label3D
        {
            Text = text,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            PixelSize = 0.015f,
            Modulate = IsAI ? Colors.Tomato : Colors.HotPink,
            OutlineModulate = Colors.Black,
            Position = new Vector3(0, 2.5f, 0)
        };

        // Try loading neon font, fallback to default
        if (_cachedSpeechFont == null)
            _cachedSpeechFont = GD.Load<Font>("res://assets/fonts/VT323-Regular.ttf");

        if (_cachedSpeechFont != null)
        {
            label.Font = _cachedSpeechFont;
            label.FontSize = 48;
        }
        else
        {
            label.FontSize = 36;
        }

        AddChild(label);

        // Simple pop animation using Godot 4 tween
        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(label, "position:y", 4.0f, 1.5f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(label, "modulate:a", 0.0f, 1.5f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        tween.Chain().TweenCallback(Callable.From(label.QueueFree));
    }

    private string GetHumorousCollisionPhrase()
    {
        string[] phrases = {
            "Watch the paint job!",
            "My neck!",
            "Are you blind?!",
            "Ouch! Watch where you're going!",
            "Is this a demolition derby?!",
            "Slow down, maniac!",
            "I'm going to sue you!"
        };
        return phrases[GD.RandRange(0, phrases.Length - 1)];
    }

    private string GetHumorousAirtimePhrase()
    {
        string[] phrases = {
            "AHHH! WE'RE FLYING!",
            "PUT ME DOWN!",
            "I DIDN'T SIGN UP FOR A FLIGHT!",
            "OH MY GOD!",
            "GRAVITY! DO YOU KNOW IT?!",
            "WE'RE GONNA CRASH!"
        };
        return phrases[GD.RandRange(0, phrases.Length - 1)];
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void SpawnEmpShuntVfxRpc(Vector3 origin) => SpawnEmpShuntVfx(origin);

    private void SpawnEmpShuntVfx(Vector3 origin)
    {
        Node vfxParent = TaxiMode.Instance != null ? (Node)TaxiMode.Instance : GetParent();
        if (vfxParent == null)
            return;

        var ringRoot = new Node3D { Name = "EmpShuntWave", Position = origin + Vector3.Up * 0.35f };
        vfxParent.AddChild(ringRoot);

        Color cyan = new(0.10f, 0.92f, 1.0f, 0.85f);
        var mat = new StandardMaterial3D
        {
            AlbedoColor = cyan,
            EmissionEnabled = true,
            Emission = cyan * 1.4f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        var ring = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.8f, OuterRadius = 1.15f, Rings = 6, RingSegments = 24 },
            MaterialOverride = mat
        };
        ringRoot.AddChild(ring);

        Tween tween = ringRoot.CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(ringRoot, "scale", Vector3.One * (ProgressionRules.EmpShuntRadius * 0.95f), 0.35f)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(mat, "albedo_color:a", 0.0f, 0.35f);
        tween.Chain().TweenCallback(Callable.From(ringRoot.QueueFree));
    }
}
