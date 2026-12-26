using Godot;
using System;
using System.Collections.Generic;

// Live five-part arrangement. Time is measured in sample frames, including note
// releases. Lighting reads the MIDI envelope history at the *audible* frame.
internal sealed class MarinaScore
{
    internal const int Rate = 32000, Bpm = 96;
    private const int Step = Rate * 15 / Bpm, Bar = Step * 16, Slot = Rate * 2;
    internal const string Path = "res://assets/audio/radio/marina.wav";
    internal readonly RadioClip Clip = new() { Path = Path, Artist = "LIVE BOSSA", Title = "MARINA", Bpm = Bpm, Kind = "live", Station = RadioDial.Crescendo };
    private readonly short[] _bank;
    private readonly Random _rng;
    private readonly List<MidiNote> _notes = new(64);
    private readonly List<Voice> _voices = new(32);
    private readonly Vector2[] _room = new Vector2[4096];
    private readonly Vector4[] _history = new Vector4[512];
    private readonly int[] _roots = new int[512];
    private Vector4 _light;
    private int _cursor, _next, _phrase, _motif, _pattern, _shift, _bass;
    private long _bar;
    private bool _entrance = true;
    private int _theme;
    private bool _returning;
    internal long Written { get; private set; }
    internal Action<long, MidiNote> NoteStarted;
    internal int NotesStarted { get; private set; }
    internal readonly record struct MidiNote(int Frame, int Channel, int Pitch, int Velocity, int Length);
    private readonly record struct Voice(int Start, float Speed, float Left, float Right, int Gate, int Release, int Age);
    private readonly record struct Chord(int Bass, int[] Keys);

    // F major with secondary dominants, a borrowed minor iv and a backdoor cadence.
    private static readonly Chord[] Harmony = {
        new(29, [57,60,64,67]), // Fmaj9
        new(33, [55,60,64,71]), // Am9
        new(38, [54,60,64,69]), // D9
        new(31, [58,62,65,69]), // Gm9
        new(36, [58,62,64,69]), // C13
        new(34, [57,60,62,65]), // Bbmaj9
        new(34, [55,61,65,70]), // Bbm6
        new(33, [55,61,65,69]), // A7b13
        new(38, [53,60,64,69]), // Dm9
        new(39, [55,61,65,70]), // Eb9
        new(29, [57,60,62,67]), // F6/9
        new(31, [53,59,62,69])  // G9
    };
    private static readonly int[][] Forms = {
        [0,1,2,3,5,6,3,4], [0,7,8,11,3,4,10,4],
        [5,6,1,2,3,4,0,9], [10,5,1,7,8,11,3,4], [8,1,5,9,0,2,3,4]
    };
    private static readonly int[][] Comp = { [0,3,6,10,12], [0,3,7,10,14], [0,6,9,12], [0,4,7,11,14] };
    // Each pair is a sixteenth and an index into the current voicing.
    private static readonly int[][] Phrases = {
        [2,1, 5,2, 6,3, 10,2, 14,0], [3,3, 6,2, 8,1, 11,2],
        [0,2, 6,1, 9,0, 12,1, 14,3], [2,0, 4,1, 7,2, 10,3],
        [0,3, 7,1, 10,2], [2,2, 5,1, 6,0, 12,1]
    };

    internal MarinaScore(int seed)
    {
        _rng = new Random(seed);
        var data = GD.Load<AudioStreamWav>(Path).Data;
        if (data.Length != 75 * Slot * 2) throw new InvalidOperationException("Marina needs the uncompressed mono PCM bank.");
        _bank = new short[data.Length / 2];
        Buffer.BlockCopy(data, 0, _bank, 0, data.Length);
        _shift = _rng.Next(-1, 3);
    }

    internal void NewEntrance()
    {
        // Return on a fresh downbeat after a fare, retaining the harmonic sequence.
        _returning = Written > 0;
        _cursor = _next = 0;
        _notes.Clear();
        _voices.Clear();
        Array.Clear(_room);
        _light = Vector4.Zero;
        Written = 0;
        _entrance = true;
    }

    private void Note(int part, int pitch, int step, int velocity, float length, int delay = 0)
    {
        int at = step * Step + delay + (step % 2 == 1 ? 297 : 0) + _rng.Next(-125, 126);
        _notes.Add(new MidiNote(Math.Max(0, at), part, pitch + (part == 9 ? 0 : _shift),
            Math.Clamp(velocity + _rng.Next(-5, 6), 1, 127), (int)(length * Step)));
    }

    private void Arrange()
    {
        _notes.Clear();
        _next = 0;
        long cycle = _bar % 64;
        int index = (int)(cycle % 8);
        int section = (int)(cycle / 8);
        if (index == 0)
        {
            if (_bar > 0) _phrase = (_phrase + _rng.Next(1, Forms.Length)) % Forms.Length;
            _pattern = _rng.Next(Comp.Length);
            _motif = _rng.Next(Phrases.Length);
        }
        Chord chord = Harmony[Forms[_phrase][index]];
        int root = chord.Bass;
        _bass = root + _shift;
        int fifth = root + (root >= 34 ? -5 : 7);
        int target = Harmony[Forms[_phrase][(index + 1) % 8]].Bass;
        bool fill = index % 4 == 3 || _rng.Next(6) == 0;
        bool yacht = _phrase is 1 or 3;
        bool opening = section == 0;
        bool building = section is 1 or 2;
        bool late = section >= 5;
        bool reprise = section == 7;
        bool entrance = _entrance;
        bool entranceAlt = entrance && _returning && _rng.Next(2) == 0;
        if (cycle == 0) _theme = _motif;
        if (section == 7) _motif = _theme;
        int energy = opening ? 0 : building ? 1 : late && !reprise ? 2 : 1;

        // Bass: spacious opening, then fuller; entrance pickup gives a clear downbeat.
        int bassVel = opening ? 84 : late ? 92 : 98;
        Note(0, root, 0, bassVel + (entrance ? 10 : 0), entrance ? 4.8f : 5.2f);
        if (!opening || index % 2 == 0 || entrance)
            Note(0, fifth, entranceAlt ? 8 : 6, 64 + energy * 4, 1.5f);
        if (!entrance)
            Note(0, yacht ? root : fifth, 8, 80 + energy * 3, fill && !opening ? 3.3f : 5.0f);
        else
            Note(0, entranceAlt ? root : fifth, 10, 68, 2.1f); // staggered pickup answer
        if (fill && !opening && !entrance) Note(0, root, 12, 66 + energy * 2, 1.2f);
        // Avoid an approach tone under a late chord stab.
        int approach = index == 7 || !fill ? fifth : target - 1;
        if ((!opening || index == 7) && !entrance) Note(0, approach, 14, 60 + energy * 3, 1.55f);

        // Guitar: staggered/sparse on opening and entrance, more syncopation later.
        var rhythm = Comp[(_pattern + index % 2 + (index == 7 ? 1 : 0) + section % 2) % Comp.Length];
        int guitarVoices = opening ? 3 : 4;
        foreach (int t in rhythm)
        {
            if (entrance && _returning && t > 10) continue; // leave air on pickup bar
            if (opening && t == 7 && index % 2 == 0) continue;
            int accent = t == 0 ? 80 + energy * 3 : t % 4 == 0 ? 54 + (index % 3) * 3 : 66 + ((t + index) % 3) * 3;
            if (late && fill && t >= 12) accent += 3;
            int spread = _rng.Next(75, 170);
            for (int j = 0; j < guitarVoices; j++)
            {
                if (j == 1 && _rng.Next(opening ? 2 : 4) == 0) continue;
                if (entrance && _returning && t < (entranceAlt ? 6 : 3)) continue;
                if (entrance && j > 2) continue;
                int vel = Math.Clamp(accent - j * 3 + (t % 8 == 6 ? 2 : 0) - (entrance ? 2 : 0), 1, 127);
                float len = t == 0 ? 2.3f : 1.2f + (j == 0 ? .2f : 0);
                Note(1, chord.Keys[j], t, vel, len, j * spread);
            }
        }

        // Piano asks/answers: sparse opening, motif reprises before next cycle.
        bool pianoAnswer = index % 2 == 0 || index == 3;
        bool repriseMotif = reprise && (index == 0 || index == 2 || index == 4 || index == 7);
        // The sax sits in the piano rests. Use the same contour at the reprise.
        bool saxLead = section is 3 or 4 && index % 2 == 0;
        if (saxLead && !entrance)
        {
            int voice = (_theme + index / 2) % 3;
            Note(3, chord.Keys[voice], 1, 62, 4.8f);
            Note(3, chord.Keys[voice + 1], 6, 69, 2.6f);
            Note(3, chord.Keys[index == 4 ? 0 : 2], 10, 58, 5.2f);
        }
        else if (!entrance && opening)
        {
            if (index is 2 or 4)
            {
                Note(2, chord.Keys[2] + 12, 0, 70, 6.0f, 220);
                Note(2, chord.Keys[0] + 12, 0, 50, 5.0f, 360);
            }
            else if (index == 7)
            {
                Note(2, chord.Keys[1] + 12, 10, 58, 3.2f, 240);
            }
        }
        else if (!entrance && (pianoAnswer || repriseMotif))
        {
            var phrase = Phrases[(_motif + (reprise ? index / 2 : (index == 4 ? 0 : index / 2) + index % 2) + section) % Phrases.Length];
            int limit = (late && !fill && index % 2 == 1) ? Math.Min(phrase.Length, 6) : phrase.Length;
            for (int i = 0; i < limit; i += 2)
            {
                int key = chord.Keys[phrase[i + 1]] + 12;
                int gap = (i + 2 < phrase.Length ? phrase[i + 2] : 16) - phrase[i];
                int vel = (i == 0 ? 84 : 70) + (late && fill ? 4 : 0) - (reprise && !fill ? 4 : 0);
                Note(2, key, phrase[i], Math.Clamp(vel + ((i / 2 + index) % 3 == 0 ? -3 : 0), 1, 127), gap * .9f, 220 + i * 10);
                if ((index == 4 || reprise) && i == 0) Note(2, chord.Keys[0], phrase[i], 48, 3.0f, 90);
                if (late && fill && i == limit - 2 && phrase[i] <= 10)
                    Note(2, chord.Keys[(phrase[i + 1] + 2) % 4] + 12, Math.Min(15, phrase[i] + 2), 56, 1.1f, 180); // expressive tail
            }
        }
        else if (!entrance)
        {
            Note(2, chord.Keys[2] + 12, 0, 74 - (reprise ? 6 : 0), 6.4f, 210);
            Note(2, chord.Keys[0] + 12, 0, 53, 5.6f, 345);
            if (fill) Note(2, chord.Keys[1] + 12, 11, 60, 3.2f, 180);
            if (late && fill) Note(2, chord.Keys[3] + 12, 14, 56, 1.2f, 160);
        }

        // Drums: shaker leads the opening, kick/snare enter gradually; vary accents.
        bool drumsLight = opening || (reprise && index < 4);
        for (int t = 0; t < 16; t += 2)
        {
            int shakerBase = t % 4 == 0 ? 38 + (index % 2) * 4 : 62 + ((t + index) % 3) * 5;
            if (entrance) shakerBase = t % 4 == 0 ? 50 : 70;
            if (reprise && t > 10) shakerBase -= 6;
            if (opening && !entrance && index < 4 && t % 4 != 0) shakerBase -= 8;
            Note(9, 82, t, Math.Clamp(shakerBase, 1, 127), 1.8f);
            bool kickMain = t % 8 == 0;
            bool kickGhost = t % 8 == 6 && !yacht && !drumsLight;
            if (kickMain && (!opening || entrance || index % 4 == 0))
                Note(9, 36, t, entrance ? 88 : (drumsLight ? 72 : 94) - (index % 3) * 2, 2.8f);
            if (kickGhost)
                Note(9, 36, t, 52 + (index % 2) * 4, 2.2f);
        }
        bool snareBackbeat = !opening || entrance || index >= 4;
        if (snareBackbeat)
        {
            int snareA = 64 + (index % 3) * 4 - (drumsLight ? 6 : 0);
            int snareB = 70 + (index % 4) * 3 - (drumsLight ? 6 : 0);
            Note(9, 37, yacht ? 4 : 3, Math.Clamp(snareA, 1, 127), 2, 260);
            Note(9, 37, yacht ? 12 : 10, Math.Clamp(snareB, 1, 127), 2, 260);
        }
        else if (index == 2)
        {
            Note(9, 37, 10, 52, 2, 260); // sparse backbeat hint
        }
        if (index % 2 == 0 && !entrance && !opening) Note(9, 75, 6, 52 + (index % 4) * 3, 2);
        if (fill && !opening && !entrance) Note(9, 37, 15, 42 + (section % 2) * 4, 1);
        if (yacht && index % 2 == 1 && !drumsLight)
        {
            Note(9, 82, 13, 36 + (index % 3) * 2, .85f);
            Note(9, 82, 15, 44 + (index % 2) * 4, .85f);
        }
        if (late && fill && index == 7)
        {
            Note(9, 75, 14, 40, 1.2f); // small late-bar clave pickup into next cycle
        }
        _notes.Sort(static (a, b) => a.Frame.CompareTo(b.Frame));
        _entrance = false;
        _bar++;
    }

    private void Start(MidiNote note)
    {
        int pitch = note.Pitch, sample = pitch, slot;
        float pan, gain;
        int release = 2400;
        float v = note.Velocity / 110f;
        switch (note.Channel)
        {
            case 0:
                sample = Math.Clamp(pitch, 28, 39);
                slot = sample - 28; pan = 0; gain = .77f;
                _light.X = Math.Max(_light.X, v);
                break;
            case 1:
                sample = pitch == 68 ? 67 : pitch;
                slot = 12 + sample - 52 - (sample > 68 ? 1 : 0);
                pan = -.32f; gain = .29f;
                _light.Y = Math.Max(_light.Y, v);
                break;
            case 2:
                sample = 3 * ((pitch + 1) / 3);
                slot = 36 + (sample - 48) / 3; pan = .24f; gain = .51f;
                release = 7700;
                _light.Z = Math.Max(_light.Z, v);
                break;
            case 3:
                sample = Math.Clamp(4 * ((pitch + 2) / 4), 52, 76);
                slot = 68 + (sample - 52) / 4;
                pan = .12f;
                gain = .34f;
                release = 3800;
                _light.Z = Math.Max(_light.Z, v);
                break;
            default:
                (slot, pan, gain) = pitch switch {
                    36 => (50 + _rng.Next(4), 0f, .53f),
                    37 => (54 + _rng.Next(4), .11f, .22f),
                    82 => (58 + _rng.Next(6), .46f, .094f),
                    _ => (64 + _rng.Next(4), -.45f, .12f)
                };
                if (pitch != 82) _light.W = v;
                else _light.Z = Math.Max(_light.Z, v * .45f);
                break;
        }
        float level = gain * v / 32768;
        _voices.Add(new Voice(slot * Slot, MathF.Pow(2, (pitch - sample) / 12f),
            level * MathF.Sqrt(1-pan), level * MathF.Sqrt(1+pan), note.Length, release, 0));
        NotesStarted++;
        NoteStarted?.Invoke(Written, note);
    }

    internal void Render(Vector2[] output)
    {
        int i = 0;
        while (i < output.Length)
        {
            if (_cursor == 0 && _next == _notes.Count) Arrange();
            while (_next < _notes.Count && _notes[_next].Frame == _cursor) Start(_notes[_next++]);
            int end = _next < _notes.Count ? _notes[_next].Frame : Bar;
            int count = Math.Min(end - _cursor, output.Length - i);
            Array.Clear(output, i, count);
            for (int n = _voices.Count - 1; n >= 0; n--)
            {
                var voice = _voices[n];
                int age = voice.Age;
                int stop = Math.Min(voice.Gate + voice.Release, (int)((Slot - 2) / voice.Speed));
                int length = Math.Min(stop - age, count);
                for (int j = i; j < i + length; j++, age++)
                {
                    float source = age * voice.Speed;
                    int k = (int)source, offset = voice.Start + k;
                    float x = _bank[offset] + (source - k) * (_bank[offset+1] - _bank[offset]);
                    if (age > voice.Gate) x *= (stop - age) / (float)voice.Release;
                    output[j].X += x * voice.Left;
                    output[j].Y += x * voice.Right;
                }
                if (age >= stop) _voices.RemoveAt(n);
                else _voices[n] = voice with { Age = age };
            }
            for (int j = i; j < i + count; j++, Written++)
            {
                int p = (int)(Written & 4095);
                var dry = output[j];
                var early = new Vector2(_room[(p-997)&4095].Y, _room[(p-1283)&4095].X);
                var late = _room[(p-3067)&4095];
                _room[p] = dry + early * .24f + late * .29f;
                var wet = (dry + early * .15f + late * .102f) * 1.56f;
                output[j] = new Vector2(Limit(wet.X), Limit(wet.Y));
                if (Written % 128 != 0) continue;
                int h = (int)(Written / 128 % _history.Length);
                _history[h] = _light;
                _roots[h] = _bass;
                _light *= new Vector4(.984f,.974f,.978f,.948f);
            }
            i += count;
            _cursor = (_cursor + count) % Bar;
        }
    }

    private static float Limit(float x) => x / MathF.Sqrt(1 + 1.4f * x * x);

    internal Vector4 Lights(long heard)
    {
        int h = (int)(Math.Max(0, heard) / 128 % _history.Length);
        Clip.Root = 440 * MathF.Pow(2, (_roots[h] - 69) / 12f);
        return _history[h];
    }
}
