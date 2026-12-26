using Godot;
using System;
using System.Collections.Generic;

public partial class AudioManager
{
    private AudioStreamPlayer _announcer;
    private Tween _musicFade;
    private float _lastHeard, _outputDelay, _priority, _voiceCooldown, _duck, _talkDuck;
    private int _musicBus, _talkBus;
    private readonly HashSet<string> _reading = new();
    private AudioStream _nextStream;
    private string _nextFile;
    private bool _wasPaused, _wasHot;
    internal bool PassengerSpeaking;
    internal RadioClip RadioCaption { get; private set; }
    private float _captionTime;
    internal int NowPlayingRevision { get; private set; }
    internal float HeardSeconds => _lastHeard;
    internal void PriorityFor(float time) => _priority = Math.Max(_priority, time);

    private MarinaScore _marina;
    private AudioStreamGeneratorPlayback _cruisePlayback;
    private readonly Vector2[] _block = new Vector2[256];
    private int _capacity;
    private long _heardFrame, _boardingFrame = -1;
    private const int Eighth = MarinaScore.Rate * 30 / MarinaScore.Bpm;
    private readonly AudioEffectEQ6 _speechSpace = new();
    private int _speechIndex = -1;
    private float _cut;
    internal float MusicDuck => _duck;
    internal float SpeechCut => _cut;
    private bool Cruising => _currentMusicPath == MarinaScore.Path;
    internal int CruiseSkips => Cruising ? _cruisePlayback.GetSkips() : 0;
    internal int CruiseNotes => _marina?.NotesStarted ?? 0;
    internal int? CruiseSeed;

    // In MovieWriter the mix advances exactly once per frame, independently of render cost.
    private readonly bool _movie = !string.IsNullOrEmpty(Engine.GetWriteMoviePath());
    private double MixOffset => _movie ? 0 : AudioServer.GetTimeSinceLastMix() - _outputDelay;

    private bool HasLocalFare()
    {
        int id = Multiplayer.HasMultiplayerPeer() ? Multiplayer.GetUniqueId() : 1;
        return GameManager.Instance?.GetKart(id)?.HasPassenger() == true;
    }

    private void BeginCruise()
    {
        _marina ??= new MarinaScore(CruiseSeed ?? Random.Shared.Next());
        _marina.NewEntrance();
        var stream = new AudioStreamGenerator { MixRate = MarinaScore.Rate, BufferLength = .27f };
        PlayMusic(MarinaScore.Path, false, "", (float)Eighth / MarinaScore.Rate, 0, stream, true);
        _cruisePlayback = (AudioStreamGeneratorPlayback)_activeMusic.GetStreamPlayback();
        _capacity = _cruisePlayback.GetFramesAvailable();
        _heardFrame = 0;
        FeedCruise();
        // Stage the paused fare passage while the player looks for a passenger.
        if (Radio.Live is { } live) Prepare(live.Song);
        NowPlayingRevision++;
    }

    private void FeedCruise()
    {
        int free = _cruisePlayback.GetFramesAvailable();
        long consumed = _marina.Written - (_capacity - free);
        long delayed = consumed + (long)(MixOffset * MarinaScore.Rate);
        _heardFrame = Math.Clamp(delayed, _heardFrame, Math.Max(0, _marina.Written - 1));
        _lastHeard = (float)((double)_heardFrame / MarinaScore.Rate);
        while (free >= _block.Length)
        {
            _marina.Render(_block);
            _cruisePlayback.PushBuffer(_block);
            free -= _block.Length;
        }
    }

    private void BuildRadio()
    {
        Radio = new RadioDial();
        _outputDelay = (float)AudioServer.GetOutputLatency();
        _musicBus = AudioServer.GetBusIndex("Music");
        _talkBus = AudioServer.GetBusIndex("RadioTalk");
        _speechIndex = AudioServer.GetBusEffectCount(_musicBus);
        AudioServer.AddBusEffect(_musicBus, _speechSpace);
        AudioServer.SetBusEffectEnabled(_musicBus, _speechIndex, false);
        _announcer = new AudioStreamPlayer
        {
            Name = "RadioAnnouncer", Bus = "RadioTalk", ProcessMode = ProcessModeEnum.Always
        };
        AddChild(_announcer);
        _announcer.Finished += StopRadioVoice;
    }

    private void CloseRadio()
    {
        _musicFade?.Kill();
        if (_speechIndex >= 0 && _speechIndex < AudioServer.GetBusEffectCount(_musicBus) &&
            AudioServer.GetBusEffect(_musicBus, _speechIndex) == _speechSpace)
            AudioServer.RemoveBusEffect(_musicBus, _speechIndex);
        _speechIndex = -1;
        foreach (var path in _reading) ResourceLoader.LoadThreadedGet(path);
        _reading.Clear();
        _marina = null;
        _cruisePlayback = null;
        _nextStream = null;
        ResetLights();
    }

    private void StopRadioVoice()
    {
        RadioCaption = null;
        _captionTime = 0;
        if (_announcer == null) return;
        _announcer.Stop();
        _announcer.Stream = null;
    }

    internal void SelectStation(int station)
    {
        Radio.Selected = Mathf.Clamp(station, 0, RadioDial.Crescendo);
        if (!_gameplayMix) return;
        // Force a context refresh even though we are still in gameplay.
        _musicContext = MusicContext.Menu;
        SetMusicContext(MusicContext.Gameplay);
        StopRadioVoice();
        NowPlayingRevision++;
    }

    private void Tune()
    {
        _boardingFrame = -1;
        StopRadioVoice();
        if (Radio.Selected == RadioDial.Crescendo && !HasLocalFare())
        {
            BeginCruise();
            return;
        }
        if (Radio.Live is not { } live)
        {
            _musicFade?.Kill();
            _musicA.Stop();
            _musicB.Stop();
            _musicA.Stream = _musicB.Stream = null;
            _currentMusicPath = "";
            _activeMusic = null;
            _lastHeard = 0;
            _nextStream = null;
            _nextFile = null;
            return;
        }
        PlayStation(live);
    }

    private void PlayStation(RadioStation live)
    {
        string path = live.Song.Path;
        var stream = _nextFile == path ? _nextStream : null;
        if (live.Song.Preview) stream = live.Song.LoadAudio();
        PlayMusic(path, false, "", Cruising ? (float)Eighth / MarinaScore.Rate : .18f, live.Position, stream, true);
        NowPlayingRevision++;
        Prepare(live.Next);
    }

    private void Prepare(RadioClip clip)
    {
        _nextStream = null;
        _nextFile = clip.Path;
        if (!clip.Preview && _nextFile != _currentMusicPath && !_reading.Contains(_nextFile) &&
            ResourceLoader.LoadThreadedRequest(_nextFile, "AudioStream") == Error.Ok)
            _reading.Add(_nextFile);
    }

    private void FollowFare()
    {
        if (!_gameplayMix || _musicContext != MusicContext.Gameplay ||
            Radio.Selected != RadioDial.Crescendo || Cruising != HasLocalFare())
        {
            _boardingFrame = -1;
            return;
        }
        if (Cruising)
        {
            // Quantize to the audible band, not the end of its generated buffer.
            if (_boardingFrame < 0) _boardingFrame = (_heardFrame + Eighth - 1) / Eighth * Eighth;
            if (_heardFrame < _boardingFrame) return;
        }
        // Payment starts a new downbeat immediately and lets the orchestra ring out.
        Tune();
    }

    private void MixSpeech(float dt)
    {
        bool solo = AudioServer.IsBusSolo(_musicBus);
        bool warning = _gameplayMix && _priority > 0;
        bool speech = (_gameplayMix && PassengerSpeaking) || _announcer.Playing;
        float target = solo ? 0 : warning ? -12 : speech ? (PassengerSpeaking ? -6.5f : -8f) : 0;
        _duck = solo ? 0 : Mathf.Lerp(_duck, target, 1 - MathF.Exp(-dt * (target < _duck ? 28 : 4)));
        // Make space for consonants without dropping the bass and the rhythm as far.
        float cut = speech && !solo ? 2.5f : 0;
        float next = solo ? 0 : Mathf.Lerp(_cut, cut, 1 - MathF.Exp(-dt * (cut > _cut ? 28 : 5)));
        if (Math.Abs(cut - next) < .025f) next = cut;
        if (next == _cut) return;
        if ((next == 0) != (_cut == 0)) AudioServer.SetBusEffectEnabled(_musicBus, _speechIndex, next > 0);
        _speechSpace.SetBandGainDb(3, -next * .65f);
        _speechSpace.SetBandGainDb(4, -next);
        _cut = next;
    }

    private void ReadAhead()
    {
        if (_reading.Count == 0) return;
        foreach (var path in _reading)
        {
            if (ResourceLoader.LoadThreadedGetStatus(path) == ResourceLoader.ThreadLoadStatus.InProgress)
                continue;
            var ready = ResourceLoader.LoadThreadedGet(path) as AudioStream;
            if (_nextFile == path) _nextStream = ready;
            _reading.Remove(path);
            break;
        }
    }

    private void Speak(RadioClip clip, bool reactive)
    {
        if (clip == null || Radio.MusicOnly || Radio.TalkVolume <= 0 || Radio.Volume <= 0 ||
            _announcer.Playing || RadioCaption != null || PassengerSpeaking || _priority > 0 || (reactive && _voiceCooldown > 0))
            return;
        if (clip.Path == null)
        {
            RadioCaption = clip;
            _captionTime = clip.Seconds;
            if (reactive) _voiceCooldown = 75;
            return;
        }
        var stream = clip.LoadAudio();
        if (stream == null) return;
        _announcer.Stream = stream;
        _announcer.Play();
        if (reactive) _voiceCooldown = 75;
    }

    internal void DriveEvent(string key)
    {
        if (!_gameplayMix || Radio == null || EndlessRoadMode.Instance?.State != EndlessRoadMode.RunState.Idle)
            return;
        if (Radio.Selected == RadioDial.Off || Radio.Volume <= 0.001f)
            return;

        switch (key)
        {
            case "boost":
                Radio.Reward(.08f, true);
                break;
            case "drift":
                Radio.Reward(.16f);
                break;
            case "crash":
                Radio.Reward(-.35f);
                break;
            case "wreck":
                Radio.Reset();
                Speak(Radio.Live?.Pick("wreck"), true);
                break;
        }
    }

    internal void FareMoment(bool clean, bool golden)
    {
        if (!_gameplayMix || Radio == null)
            return;
        if (Radio.Selected == RadioDial.Off || Radio.Volume <= 0.001f)
        {
            // Keep reward state neutral when radio is off; no speech.
            return;
        }

        Radio.Reward((clean ? .45f : 0.10f) + (golden ? .18f : 0f));
        if (!Radio.MusicOnly && !PassengerSpeaking && _priority <= 0f && (golden || (clean && Radio.Momentum >= .72f)))
            Speak(Radio.Live?.Pick("fare"), true);
    }

    private void UpdateRadio(float dt)
    {
        ReadAhead();
        bool paused = _gameplayMix && GetTree().Paused;
        if (paused != _wasPaused)
        {
            _wasPaused = paused;
            _musicA.StreamPaused = _musicB.StreamPaused = _announcer.StreamPaused = paused;
        }
        if (paused) return;
        _priority -= dt;
        _voiceCooldown -= dt;
        bool priority = _gameplayMix && (PassengerSpeaking || _priority > 0);
        if (RadioCaption != null && (_captionTime -= dt) <= 0) RadioCaption = null;
        if ((_announcer.Playing || RadioCaption != null) &&
            (priority || Radio.MusicOnly || Radio.Volume <= 0 || Radio.TalkVolume <= 0)) StopRadioVoice();

        FollowFare();
        var live = Cruising ? null : Radio.Live;
        if (_gameplayMix)
        {
            foreach (var station in Radio.Stations)
            {
                // The orchestra waits between fares, including on the endless road.
                if (station == null || (station == Radio.Stations[RadioDial.Score] && station != live)) continue;
                if (station != live) { station.Tick(dt); continue; }
                // The decoder is authoritative. The station clock takes over at end-of-stream.
                if (_activeMusic != null && _activeMusic.Playing)
                    station.Position = Math.Max(station.Position, _activeMusic.GetPlaybackPosition());
                else station.Position = station.Song.Seconds;
                if (station.Tick(0))
                {
                    PlayStation(station);
                    Speak(station.Break(), false);
                }
            }
            var road = EndlessRoadMode.Instance;
            if (road != null && road.State != EndlessRoadMode.RunState.Idle)
                Radio.Drive(dt, road.Multiplier, road.Settings.MaxMultiplier);
            else Radio.Drive(dt);
            if (!_wasHot && Radio.Momentum >= .8f) Speak(live?.Pick("roll"), true);
            _wasHot = Radio.Momentum >= .8f;
        }
        else _wasHot = false;

        MixSpeech(dt);
        float volume = _gameplayMix ? Radio.Volume : 1;
        float music = Gain(volume) + _duck;
        float talk = Gain(volume * Radio.TalkVolume);
        if (Math.Abs(_lastMusicGain - music) > .01f)
            AudioServer.SetBusVolumeDb(_musicBus, _lastMusicGain = music);
        if (Math.Abs(_talkDuck - talk) > .01f)
            AudioServer.SetBusVolumeDb(_talkBus, _talkDuck = talk);
        if (Cruising) FeedCruise();
        else if (_activeMusic?.Playing == true)
        {
            float now = _activeMusic.GetPlaybackPosition() + (float)MixOffset;
            _lastHeard = Math.Max(now, now + .5f < _lastHeard ? 0f : _lastHeard);
        }
        if (_gameplayMix) UpdateLights(dt, volume > 0 ? CurrentClip : null);
    }

    private float _lastMusicGain = -4;
    private static float Gain(float value) => value <= .001f ? -80 : -4 + Mathf.LinearToDb(value);

    private static readonly StringName MusicParam = "ptx_music", TintParam = "ptx_tint", WaveParam = "ptx_wave";
    private Vector4 _music, _tint, _wave;
    private float _roll;
    internal Vector4 LightBands => _music;

    private void ResetLights()
    {
        _roll = 0;
        _music = _tint = _wave = Vector4.Zero;
        PublishLights();
    }

    private void PublishLights()
    {
        RenderingServer.GlobalShaderParameterSet(MusicParam, _music);
        RenderingServer.GlobalShaderParameterSet(TintParam, _tint);
        RenderingServer.GlobalShaderParameterSet(WaveParam, _wave);
    }

    private void UpdateLights(float dt, RadioClip clip)
    {
        if (clip == null || (!Cruising && clip.Frames.Length == 0) || Radio.Reactivity == 0 || AccessibilitySettings.ReducedMotion)
        {
            if (_tint != Vector4.Zero) ResetLights();
            return;
        }
        float smooth = 1f - MathF.Exp(-2.7f * dt);
        _roll = Mathf.Lerp(_roll, Radio.Momentum, smooth);
        float strength = (.24f + .76f * _roll) * (Radio.Reactivity == 1 ? .43f : 1);
        if (Cruising)
        {
            Vector4 notes = _marina.Lights(_heardFrame);
            float glow = (notes.X + notes.Y + notes.Z) / 3f;
            _music = _music.Lerp(notes * strength, 1 - MathF.Exp(-23 * dt));
            _tint = _tint.Lerp(new Vector4(.22f, .91f, .82f, glow * strength), smooth * .55f);
            _wave = new Vector4(_lastHeard * clip.Bpm / 240, strength * (.65f + .35f * glow),
                strength * notes.W, strength * glow);
            PublishLights();
            return;
        }
        float frame = _lastHeard * 25;
        float beat = RadioClip.Pulse(frame, clip.Beats, 3f);
        float drop = RadioClip.Pulse(frame, clip.Drops, 18);
        float energy = clip.Band(frame, 5);
        float bass = clip.Band(frame, 0);
        float high = clip.Band(frame, 2);
        var color = RadioDial.Colors[Radio.Selected];
        _music = _music.Lerp(new Vector4(bass, clip.Band(frame, 1), high, beat) * strength,
            1f - MathF.Exp(-13 * dt));
        _tint = _tint.Lerp(new Vector4(color.R, color.G, color.B,
            strength * (.58f * clip.Band(frame, 3) + .42f * energy)), smooth * .55f);
        _wave = new Vector4(_lastHeard * clip.Bpm / 240, strength * (.65f + .35f * energy),
            strength * drop, strength * clip.Band(frame, 4));
        PublishLights();
    }
}
