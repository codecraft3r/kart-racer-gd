using Godot;
using System;

public partial class RetroNeonCabShell
{
    private Button _stationSelect;
    private PanelContainer _aircheck;
    private Label _callLetters, _stationName, _trackName;
    private int _seenSong = -1;
    private RadioClip _shownCaption;
    private float _onAir;

    private void LoadRadio(ConfigFile config)
    {
        if (AudioManager.Instance?.Radio is not { } dial) return;
        dial.Selected = Mathf.Clamp(config.GetValue("radio", "station", RadioDial.Crescendo).AsInt32(), 0, RadioDial.Crescendo);
        dial.Reactivity = Mathf.Clamp(config.GetValue("radio", "city", 2).AsInt32(), 0, 2);
        dial.MusicOnly = config.GetValue("radio", "music_only", false).AsBool();
        dial.Volume = Mathf.Clamp(config.GetValue("radio", "volume", .85f).AsSingle(), 0, 1);
        dial.TalkVolume = Mathf.Clamp(config.GetValue("radio", "speech", .9f).AsSingle(), 0, 1);
    }

    private static void SaveRadio(ConfigFile config)
    {
        if (AudioManager.Instance?.Radio is not { } dial) return;
        config.SetValue("radio", "station", dial.Selected);
        config.SetValue("radio", "city", dial.Reactivity);
        config.SetValue("radio", "volume", dial.Volume);
        config.SetValue("radio", "speech", dial.TalkVolume);
        config.SetValue("radio", "music_only", dial.MusicOnly);
    }

    private void StepStation(int step)
    {
        var audio = AudioManager.Instance;
        if (audio == null) return;
        int count = RadioDial.Names.Length;
        int station = (audio.Radio.Selected + count + step) % count;
        audio.SelectStation(station);
        _stationSelect.Text = RadioDial.Names[station];
        if (_currentScreen == ShellScreen.Gameplay) SaveSettings();
    }

    private Control BuildTuner()
    {
        var root = new VBoxContainer { Name = "RadioSettings" };
        var dial = AudioManager.Instance?.Radio;
        if (dial == null) return root;
        var tuning = new HBoxContainer();
        var previous = MakePixelButton("<", false, 48, 38);
        var next = MakePixelButton(">", false, 48, 38);
        _stationSelect = MakePixelButton(RadioDial.Names[dial.Selected], true, 250, 38);
        _stationSelect.Name = "StationSelect";
        _stationSelect.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _stationSelect.TooltipText = "Crescendo plays live bossa while cruising and orchestra with a fare. Change stations with the D-pad or radio keys.";
        previous.Pressed += () => StepStation(-1);
        next.Pressed += () => StepStation(1);
        _stationSelect.Pressed += () => StepStation(1);
        tuning.AddChild(previous);
        tuning.AddChild(_stationSelect);
        tuning.AddChild(next);
        root.AddChild(tuning);

        var options = new HBoxContainer();
        string CityText() => "CITY  " + (dial.Reactivity switch { 1 => "SUBTLE", 2 => "FULL", _ => "OFF" });
        var city = MakePixelButton(CityText(), false, 212, 36);
        city.TooltipText = "Musical city lights. Reduced Motion always disables them.";
        city.Name = "CityReactivity";
        city.Pressed += () => { dial.Reactivity = (dial.Reactivity + 1) % 3; city.Text = CityText(); };
        string ModeText() => dial.MusicOnly ? "MUSIC ONLY" : "HOSTS + ADS";
        var mode = MakePixelButton(ModeText(), false, 212, 36);
        mode.Name = "RadioProgramming";
        mode.Pressed += () => { dial.MusicOnly = !dial.MusicOnly; mode.Text = ModeText(); };
        foreach (var button in new[] { city, mode })
        {
            button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            options.AddChild(button);
        }
        root.AddChild(options);
        void Slider(string title, float value, Action<float> apply)
        {
            var row = new HBoxContainer();
            var label = MakeLabel(title, _fontBody, 23, Colors.White, HorizontalAlignment.Left);
            label.CustomMinimumSize = new Vector2(165, 28);
            row.AddChild(label);
            var slider = new HSlider { MinValue = 0, MaxValue = 100, Value = value * 100,
                Step = 1, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            var percent = MakeLabel($"{slider.Value:0}%", _fontBody, 23, Hex("79f5fa"), HorizontalAlignment.Right);
            percent.CustomMinimumSize = new Vector2(70, 28);
            slider.ValueChanged += amount => { apply((float)amount / 100); percent.Text = $"{amount:0}%"; };
            row.AddChild(slider);
            row.AddChild(percent);
            root.AddChild(row);
        }
        Slider("CAR RADIO", dial.Volume, value => dial.Volume = value);
        Slider("DJ + ADS", dial.TalkVolume, value => dial.TalkVolume = value);
        return WrapDarkBox("TunerBox", root);
    }

    private void BuildNowPlaying()
    {
        _aircheck = new PanelContainer
        {
            Name = "NowPlaying", MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false,
            AnchorLeft = 1, AnchorRight = 1, AnchorTop = 0, AnchorBottom = 0,
            OffsetLeft = -542, OffsetRight = -24, OffsetTop = 94, OffsetBottom = 182
        };
        _aircheck.AddThemeStyleboxOverride("panel", new StyleBoxFlat {
            BgColor = new Color(.029f,.026f,.08f,.94f), BorderWidthLeft = 4, BorderColor = Hex("ffcb44"),
            ContentMarginLeft = 18, ContentMarginRight = 18, ContentMarginTop = 8, ContentMarginBottom = 8 });
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 18);
        _callLetters = MakeLabel("", _arcade, 35, Colors.White, HorizontalAlignment.Center);
        _callLetters.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        _callLetters.CustomMinimumSize = new Vector2(74, 0);
        _callLetters.VerticalAlignment = VerticalAlignment.Center;
        row.AddChild(_callLetters);
        var text = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _stationName = MakeLabel("", _fontOrbitron, 23, Colors.White, HorizontalAlignment.Left);
        _trackName = MakeLabel("", _condensed, 24, Colors.White, HorizontalAlignment.Left);
        _trackName.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _trackName.ClipText = true;
        text.AddChild(_stationName);
        text.AddChild(_trackName);
        row.AddChild(text);
        _aircheck.AddChild(row);
        _gameplayScreen.AddChild(_aircheck);
    }

    private void UpdateNowPlaying(float dt)
    {
        var audio = AudioManager.Instance;
        if (audio == null || _aircheck == null) return;
        audio.PassengerSpeaking = _reader?.Playing == true || _previewPlayer?.Playing == true;
        if (_currentScreen != ShellScreen.Gameplay) { _aircheck.Visible = false; return; }
        var caption = audio.RadioCaption;
        if (_shownCaption != caption)
        {
            _shownCaption = caption;
            _onAir = 0;
            _trackName.Text = "";
            _trackName.ClipText = caption == null;
            _trackName.TextOverrunBehavior = caption == null ? TextServer.OverrunBehavior.TrimEllipsis : TextServer.OverrunBehavior.NoTrimming;
            _trackName.AutowrapMode = caption == null ? TextServer.AutowrapMode.Off : TextServer.AutowrapMode.WordSmart;
            _trackName.CustomMinimumSize = caption == null ? Vector2.Zero : new Vector2(0, 32);
            _aircheck.OffsetBottom = _aircheck.OffsetTop + 88;
            _stationName.ClipText = true;
            _stationName.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        }
        if (_seenSong != audio.NowPlayingRevision || (caption != null && _onAir <= 0))
        {
            _seenSong = audio.NowPlayingRevision;
            int i = audio.Radio.Selected;
            _stationName.Text = RadioDial.Names[i];
            _callLetters.Text = RadioDial.Logos[i];
            _callLetters.Modulate = _stationName.Modulate = RadioDial.Colors[i];
            _trackName.Text = audio.CurrentClip is { } song ? song.Title + "   /   " +
                (song.Path.Contains("/music/game/") ? "PTX ORIGINALS" : song.Artist) : "PAIN TAXI";
            _onAir = 3.8f;
            if (caption != null)
            {
                _stationName.Text = caption.Artist.ToUpperInvariant();
                _trackName.Text = caption.Title;
                _onAir = caption.Seconds;
            }
        }
        _onAir -= dt;
        _aircheck.Visible = _onAir > 0 && _passengerSpeechPanel?.Visible != true && _stopLabel?.Visible != true;
        if (_aircheck.Visible)
        {
            // Leave the fare and its request readable, including during long radio captions.
            float top = _rideTag?.Visible == true || _service?.Visible == true ? 350 : 94;
            if (_aircheck.OffsetTop != top)
                _aircheck.Position = new Vector2(_aircheck.Position.X, top);
            _aircheck.Modulate = new Color(1, 1, 1, Mathf.Clamp(_onAir * 4, 0, 1));
        }
    }
}
