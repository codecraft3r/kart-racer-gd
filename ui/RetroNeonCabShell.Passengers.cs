using Godot;
using System;
using System.Threading;
using System.Threading.Tasks;

public partial class RetroNeonCabShell
{
    private enum VoiceMode { Varied, Mellow, Lively, Off }
    private VoiceMode _voiceMode;
    private int _fixedSpeaker = -1;
    private float _voicePitch = 1f, _voicePace = 1f;
    private static readonly string[] VoiceLabels = { "VARIED", "MELLOW", "LIVELY", "OFF" };
    private static string[] _storyDeck;
    private static int _remaining;
    private int _faresUntilContest = 8;
    private AudioStreamPlayer _previewPlayer;
    private string[] _beats;
    private int _beat, _speaker;
    private float _pitch, _pace;
    private ulong _nextBeat, _voiceDeadline;
    private FareSpeech _speech;
    private AudioStreamPlayer _reader;
    internal bool PassengerSpeaking => IsInstanceValid(_reader) && _reader.Playing;
    private Task<byte[]> _line;
    private CancellationTokenSource _ride;
    private static readonly string[] PanicLines = { "That's a big, big mistake!", "We just ate!", "Watch the curb!", "My suit!" };
    private static readonly string[] FastLines = { "Whoa, let's take a break from the rush!", "How about a little adventure?", "Let's not be too slow!", "We're moving too fast!" };

    private void AddVoiceControls(VBoxContainer section)
    {
        section.AddChild(new HSeparator());
        section.AddChild(MakeLabel("PASSENGER VOICE", _fontBody, 24, Hex("efeff5"), HorizontalAlignment.Left));
        void Row(string name, int min, int max, int value, Action<int> change)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 14);
            string Format(int v) => name + "  " + (min < 0 ? (v < 0 ? "AUTO" : v.ToString()) : v + "%");
            var label = MakeLabel(Format(value), _fontBody, 22, Hex("79f5fa"), HorizontalAlignment.Left);
            label.CustomMinimumSize = new Vector2(186, 32);
            var slider = new HSlider { Name = "Voice" + name, MinValue = min, MaxValue = max,
                Step = 1, Value = value, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            slider.ValueChanged += v => { label.Text = Format((int)v); change((int)v); };
            row.AddChild(label);
            row.AddChild(slider);
            section.AddChild(row);
        }
        Row("SPEAKER", -1, 108, _fixedSpeaker, v => _fixedSpeaker = v);
        Row("PITCH", 84, 118, Mathf.RoundToInt(_voicePitch*100), v => _voicePitch = v/100f);
        Row("PACE", 80, 130, Mathf.RoundToInt(_voicePace*100), v => _voicePace = v/100f);
        var preview = MakePixelButton("TEST VOICE", false, 240, 38);
        preview.Name = "PreviewPassenger";
        preview.Pressed += async () =>
        {
            if (_voiceMode == VoiceMode.Off) return;
            WarmVoice();
            if (_speech == null) { preview.Text = "CAPTIONS ONLY"; return; }
            preview.Disabled = true;
            preview.Text = "LOADING...";
            float mood = _voiceMode == VoiceMode.Lively ? 1 : _voiceMode == VoiceMode.Mellow ? -1 : 0;
            int id = _fixedSpeaker < 0 ? Random.Shared.Next(109) : _fixedSpeaker;
            var pcm = await _speech.Render("Taxi! My suitcase just caught the bus!", id,
                _voicePace * (1f + mood*.10f), CancellationToken.None);
            if (!IsInstanceValid(preview)) return;
            preview.Disabled = false;
            preview.Text = pcm == null ? "CAPTIONS ONLY" : "TEST VOICE";
            if (pcm == null || _currentScreen != ShellScreen.Settings || _voiceMode == VoiceMode.Off) return;
            if (_previewPlayer == null)
            {
                _previewPlayer = new AudioStreamPlayer { Bus = "Voice", VolumeDb = -4, ProcessMode = ProcessModeEnum.Always };
                preview.AddChild(_previewPlayer);
            }
            _previewPlayer.PitchScale = Mathf.Clamp(_voicePitch * (1f+mood*.055f), .84f, 1.18f);
            _previewPlayer.Stream = new AudioStreamWav { MixRate = 22050, Format = AudioStreamWav.FormatEnum.Format16Bits, Data = pcm };
            _previewPlayer.Play();
        };
        section.AddChild(preview);
    }

    private void PrepareStory()
    {
        if (_beats != null) return;
        var ride = TaxiMode.Instance?.Ride ?? _focusedRide;
        _courtesyKey = ride?.Beat;
        if (ride == null && _ordinaryRides++ % 3 == 0) _courtesyKey = "local";
        _beats = CourtesyStory(_courtesyKey) ?? (ride?.Beat switch
        {
            "rush" => new[] { "Nico. Thirty-five seconds to Harbour.", "Easy now. Keep it under 25 panic.", "Right by the tower!" },
            "relief" => new[] { "Workshop's just up the road.", "This should cover your repairs.", "Drop me on the mark." },
            "gold" when TaxiMode.Instance.RainShift => new[] { "Roadworks ahead.", "Through the lamps for extra cash.", "Or play it safe and mind the gear." },
            "case" => new[] { "That case is half the show.", "Take the quiet street if you need it.", "Mina’s waiting by the doors." },
            "press" => new[] { "Jo says you can drive.", "Put me dead centre at the arena.", "Mina saved you a spot." },
            "booked" => new[] { "You’re my reservation!", "That cake took six hours.", "I’m holding my breath." },
            "gold" => new[] { "Gold ticket to the arena.", "Watch the crossing.", "Almost there." },
            _ => null
        });
        if (_beats == null && --_faresUntilContest == 0)
        {
            _faresUntilContest = Random.Shared.Next(10, 18);
            _beats = CityContest.Next();
        }
        else if (_beats == null)
        {
            _storyDeck ??= Godot.FileAccess.GetFileAsString("res://assets/people/stories.bin")
                .Split('\n', StringSplitOptions.RemoveEmptyEntries);
            if (_remaining == 0) _remaining = _storyDeck.Length;
            if (_remaining == 0) return;
            int index = Random.Shared.Next(_remaining--);
            _beats = _storyDeck[index].Split('|');
            (_storyDeck[index], _storyDeck[_remaining]) = (_storyDeck[_remaining], _storyDeck[index]);
        }
        _speaker = _fixedSpeaker >= 0 ? _fixedSpeaker : _courtesyKey == "local" ? 73 : ride?.Rider switch { "MINA" => 11, "KIT" => 18, "JO" => 34, "RO" => 42, "LEE" => 56, "IVY" => 68, _ => Random.Shared.Next(109) };
        float mood = _voiceMode == VoiceMode.Lively ? 1 : _voiceMode == VoiceMode.Mellow ? -1 : Random.Shared.NextSingle()*2-1;
        _pitch = Mathf.Clamp(_voicePitch * (1f + mood*.055f + Random.Shared.NextSingle()*.06f - .03f), .84f, 1.18f);
        _pace = Mathf.Clamp(_voicePace * (1f + mood*.10f), .85f, 1.32f);
        _beat = 0;
        _nextBeat = _voiceDeadline = 0;
        WarmVoice();
        if (_voiceMode == VoiceMode.Off || _speech == null) return;
        _ride = new CancellationTokenSource();
        PrefetchLine();
    }

    private void WarmVoice()
    {
        if (_voiceMode == VoiceMode.Off || !OperatingSystem.IsWindows() || DisplayServer.GetName() == "headless") return;
        if (_speech == null)
        {
            string path = OS.HasFeature("editor") ? ProjectSettings.GlobalizePath("res://tools/FareVoice/bin/FareVoice.exe")
                : OS.GetExecutablePath().GetBaseDir().PathJoin("FareVoice/FareVoice.exe");
            if (!System.IO.File.Exists(path)) return;
            _speech = new FareSpeech(path);
            _reader = new AudioStreamPlayer { Name = "PassengerVoice", Bus = "Voice", VolumeDb = -4,
                ProcessMode = ProcessModeEnum.Pausable };
            AddChild(_reader);
            _ = _speech.Render("", 0, 1f, CancellationToken.None);
        }
    }

    private void PrefetchLine()
    {
        if (_ride == null || _beat >= _beats.Length) return;
        _line = _speech.Render(_beats[_beat], _speaker, _pace * (_beat == 2 ? .95f : 1f), _ride.Token);
    }

    private void EndStory()
    {
        if (_beats == null) return;
        _ride?.Cancel();
        _ride?.Dispose();
        _ride = null;
        _line = null;
        _beats = null;
        if (IsInstanceValid(_reader)) _reader.Stop();
    }

    private bool TellStory()
    {
        PrepareStory();
        if (_beats == null || _beat >= _beats.Length) return false;
        ulong now = Time.GetTicksMsec();
        if (now < _nextBeat || _reader?.Playing == true ||
            (_lastPassengerSpeechMs != 0 && now - _lastPassengerSpeechMs < 2600)) return true;
        if (_voiceDeadline == 0) _voiceDeadline = now + 2500;
        if (_line is { IsCompleted: false } && now < _voiceDeadline) return true;
        byte[] pcm = _line is { IsCompletedSuccessfully: true } ? _line.Result : null;
        string text = _beats[_beat];
        float duration = Mathf.Max(2.65f, text.Length * .067f);
        if (pcm != null && _voiceMode != VoiceMode.Off)
        {
            _reader.Stream = new AudioStreamWav { MixRate = 22050, Format = AudioStreamWav.FormatEnum.Format16Bits, Data = pcm };
            _reader.PitchScale = _pitch * (text.EndsWith('!') ? 1.035f : _beat == 2 ? .98f : 1f);
            _reader.Play();
            duration = Mathf.Max(duration, pcm.Length / (44100f * _reader.PitchScale));
        }
        ShowSpeech(text, _beat == 2 ? FareFlash : FareCyan, false, duration);
        if (_beat == 2 && _courtesyKey != null && CourtesyLines.ContainsKey(_courtesyKey)
            && _lastPassengerSpeechMs >= now && _lastPassengerSpeechText == text)
        {
            string key = _courtesyKey;
            // A receipt or emergency that kills the tween also cancels advancement.
            _speechTween.TweenCallback(Callable.From(() => AdvanceCourtesy(key)));
        }
        _beat++;
        _nextBeat = now + (ulong)(duration * 1000) + 460;
        _voiceDeadline = 0;
        _line = null;
        PrefetchLine();
        return true;
    }
}
