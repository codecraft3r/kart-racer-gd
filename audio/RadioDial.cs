using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

// Generated from the final encoded files by tools/radio.py. Frame offsets are at 25 Hz.
internal sealed class RadioClip
{
    public string Path { get; set; }
    public string Title { get; set; }
    public string Artist { get; set; }
    public string Kind { get; set; }
    public int Station { get; set; }
    public float Seconds { get; set; }
    public float Bpm { get; set; } = 150;
    public float Root { get; set; } = 43.65353f;
    public byte[] Frames { get; set; } = Array.Empty<byte>();
    public int[] Beats { get; set; } = Array.Empty<int>();
    public int[] Drops { get; set; } = Array.Empty<int>();

    internal bool Preview => Path != null && Path.StartsWith("res://audio_masters/radio/preview/", StringComparison.Ordinal);
    internal AudioStream LoadAudio() => Preview ? AudioStreamOggVorbis.LoadFromFile(Path) : GD.Load<AudioStream>(Path);

    public float Band(float frame, int band)
    {
        int k = (int)frame;
        int i = 6 * k + band;
        if (i < 0 || i >= Frames.Length) return 0;
        int next = i + 6 < Frames.Length ? i + 6 : i;
        return Mathf.Lerp(Frames[i], Frames[next], frame - k) / 255f;
    }

    public static float Pulse(float frame, int[] marks, float decay)
    {
        int i = Array.BinarySearch(marks, (int)frame);
        if (i < 0) i = ~i - 1;
        return i < 0 ? 0 : MathF.Exp(-(frame - marks[i]) / decay);
    }
}

// Clocks run even when the player tunes away. No audio streams live in a station.
internal sealed class RadioStation
{
    private readonly Random _random;
    private readonly RadioClip[] _songs;
    private readonly Dictionary<string, RadioClip[]> _talk;
    private readonly Dictionary<string, int> _indices = new();
    private int _next;
    private int _played;
    internal float Position;
    internal RadioClip Song { get; private set; }
    internal RadioClip Next => _songs[_next];
    internal int Count => _songs.Length;

    internal RadioStation(RadioClip[] songs, IEnumerable<RadioClip> talk, int seed, bool opener)
    {
        _songs = songs;
        _random = new Random(seed);
        _talk = talk.GroupBy(c => c.Kind).ToDictionary(g => g.Key, g => g.ToArray());
        _random.Shuffle(_songs);
        int flag = opener ? Array.FindIndex(songs, c => c.Path.EndsWith("FlagfallFever_B.ogg")) : -1;
        if (flag > 0) (_songs[0], _songs[flag]) = (_songs[flag], _songs[0]);
        Advance();
    }

    private void Advance()
    {
        Song = _songs[_next++];
        if (_next < Count) return;
        _random.Shuffle(_songs);
        _next = 0;
        if (Count > 1 && Song == _songs[0]) (_songs[0], _songs[1]) = (_songs[1], _songs[0]);
    }

    internal RadioClip Pick(string kind)
    {
        if (!_talk.TryGetValue(kind, out var choices)) return null;
        int index = _indices.GetValueOrDefault(kind);
        if (index == 0) _random.Shuffle(choices);
        _indices[kind] = (index + 1) % choices.Length;
        return choices[index];
    }

    internal bool Tick(float dt)
    {
        Position += dt;
        if (Position < Song.Seconds) return false;
        do
        {
            Position -= Song.Seconds;
            Advance();
            _played++;
        } while (Position >= Song.Seconds);
        return true;
    }

    internal RadioClip Break() => _played % 3 == 0
        ? (_played % 9 == 0 ? Pick("jingle") : null) ?? Pick("ad") ?? Pick("id")
        : Pick(_played % 2 == 1 ? "id" : "link") ?? Pick("id");
}

internal sealed class RadioDial
{
    internal const int Score = 5, Off = 6, Crescendo = 7;
    internal static readonly string[] Names = { "88.3 LOOSE CHANGE", "92.7 TOW AWAY", "96.5 STRATA FM",
        "101.3 VELVET", "107.7 LAST FERRY", "ORIGINAL SCORE", "RADIO OFF", "108.0 CRESCENDO" };
    internal static readonly string[] Logos = { "LC", "TA", "SF", "V", "LF", "PT", "–", "CF" };
    internal static readonly Color[] Colors = { new("ffb442"), new("ff508e"), new("45ffdc"),
        new("ffa68a"), new("4aaaff"), new("6defff"), new("a6a3ac"), new("ffc675") };
    internal readonly Dictionary<string, RadioClip> Files = new();
    internal readonly RadioStation[] Stations = new RadioStation[Score + 1];
    internal int Selected = Crescendo;
    internal RadioStation Live => Selected == Crescendo ? Stations[Score] : Selected < Score ? Stations[Selected] : null;
    internal int Reactivity = 2;
    internal bool MusicOnly;
    internal float Volume = .85f, TalkVolume = .9f;
    internal float Momentum { get; private set; }
    private float _hold, _boostCooldown;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    internal RadioDial()
    {
        var stock = Load("score");
        var approved = Load("on_air");
        if (OS.HasFeature("editor") && !OS.GetCmdlineUserArgs().Contains("--radio-stock"))
        {
            approved = Load("on_air", "res://audio_masters/radio/preview/").Concat(approved)
                .DistinctBy(c => c.Path.GetFile()).ToArray();
        }
        foreach (var c in stock.Concat(approved)) Files[c.Path] = c;
        // Keep saved score/off dial IDs intact. The last clock belongs to Crescendo.
        var orchestra = Load("crescendo");
        foreach (var clip in orchestra) Files[clip.Path] = clip;
        if (orchestra.Length > 0)
            Stations[Score] = new RadioStation(orchestra, Array.Empty<RadioClip>(), Random.Shared.Next(), false);
        var scripts = Load("captions");
        for (int i = 0; i < Score; ++i)
        {
            var songs = approved.Where(c => c.Station == i && c.Kind == "song").ToArray();
            bool fallback = songs.Length == 0;
            if (fallback) songs = stock.Where(c => c.Station == i && c.Seconds > 30).ToArray();
            if (songs.Length == 0) continue;
            var voices = approved.Where(c => c.Kind != "song" && (c.Station == i || c.Station == -1)).ToArray();
            var text = scripts.Where(c => (c.Station == i || c.Station == -1) && !voices.Any(v => v.Kind == c.Kind));
            Stations[i] = new RadioStation(songs, voices.Concat(text), Random.Shared.Next(), fallback);
        }
    }

    private static RadioClip[] Load(string name, string folder = "res://assets/audio/radio/")
    {
        string path = folder + name + ".json";
        if (!FileAccess.FileExists(path)) return Array.Empty<RadioClip>();
        try
        {
            return JsonSerializer.Deserialize<RadioClip[]>(FileAccess.GetFileAsString(path), JsonOptions)
                .Where(c => c.Seconds > .05f && !string.IsNullOrEmpty(c.Kind) &&
                    (name == "captions" || (!string.IsNullOrEmpty(c.Path) && (c.Preview ? FileAccess.FileExists(c.Path) : ResourceLoader.Exists(c.Path))))).ToArray();
        }
        catch (JsonException e)
        {
            GD.PushWarning($"Radio catalogue {name}: {e.Message}");
            return Array.Empty<RadioClip>();
        }
    }

    internal void Reset()
    {
        Momentum = _hold = _boostCooldown = 0;
    }

    internal void Reward(float amount, bool boost = false)
    {
        if (boost && _boostCooldown > 0) return;
        if (boost) _boostCooldown = 3;
        Momentum = Mathf.Clamp(Momentum + amount, 0, 1);
        if (amount > 0) _hold = 6;
    }

    internal void Drive(float dt, int highwayMultiplier = 0, int maximum = 8)
    {
        _boostCooldown -= dt;
        _hold -= dt;
        if (highwayMultiplier > 0)
            Momentum = Mathf.Clamp((highwayMultiplier - 1f) / Math.Max(1, maximum - 1), 0, 1);
        else if (_hold <= 0) Momentum = Mathf.Max(0, Momentum - dt * .055f);
    }
}
