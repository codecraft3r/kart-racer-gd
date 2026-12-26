using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class RadioProbe : Node
{
    public void Isolate()
    {
        HarnessProfile.Configure("user://test_profiles/radio-" + OS.GetProcessId());
    }

    public bool Verify()
    {
        var dial = AudioManager.Instance.Radio;
        if (dial.Stations.Any(station => station == null)) return false;
        foreach (var c in dial.Files.Values.Where(c => c.Kind == "song"))
        {
            if (Math.Abs(c.Frames.Length / 6f - c.Seconds * 25) > 2 || c.Beats.Length == 0 ||
                c.Root < 25 || c.Root > 75 || c.Bpm < 50 || c.Bpm > 220) return false;
            var motor = new MeterMotor();
            motor.Render(new Vector2[256], new MeterMotor.Input(.5f, .7f, 0, 0, 0, false, c.Root, c.Bpm));
        }
        var pool = Enumerable.Range(0, 16).Select(i => new RadioClip { Seconds = 1, Path = i + ".ogg" }).ToArray();
        var station = new RadioStation(pool, new RadioClip[] { new() { Kind = "ad" }, new() { Kind = "id" } }, 96, false);
        var heard = new HashSet<RadioClip>();
        for (int i = 1; i <= pool.Length; ++i)
        {
            var current = station.Song;
            if (!heard.Add(current) || !station.Tick(1) || current == station.Song) return false;
            if ((station.Break()?.Kind == "ad") != (i % 3 == 0)) return false;
        }
        dial.Reset();
        dial.Reward(.5f);
        dial.Reward(.2f);
        dial.Reward(.1f, true);
        dial.Reward(.1f, true);
        if (!Mathf.IsEqualApprox(dial.Momentum, .8f)) return false;
        dial.Drive(6.1f);
        if (dial.Momentum >= .8f) return false;
        dial.Drive(.01f, 8);
        if (dial.Momentum != 1) return false;
        dial.Reset();
        return true;
    }

    public void Tune(int i) => AudioManager.Instance.SelectStation(i);
    // Select an exact passage for reproducible MovieWriter captures, regardless of shuffle.
    public void Cue(string slug, float offset)
    {
        var dial = AudioManager.Instance.Radio;
        var song = dial.Files["res://assets/audio/radio/crescendo/" + slug + ".ogg"];
        var clock = new RadioStation(new[] { song }, Array.Empty<RadioClip>(), 1, false);
        clock.Position = offset;
        dial.Stations[RadioDial.Score] = clock;
        Tune(RadioDial.Crescendo);
    }

    // A repeatable long-form render of the same score, before the Music bus.
    public void PrintScore()
    {
        var score = new MarinaScore(141);
        using var midi = new System.IO.StreamWriter(ProjectSettings.GlobalizePath("res://artifacts/radio/marina-notes.csv"));
        using var pcm = new System.IO.BinaryWriter(System.IO.File.Create(ProjectSettings.GlobalizePath("res://artifacts/radio/marina.raw")));
        score.NoteStarted = (frame, note) => midi.WriteLine($"{frame},{note.Channel},{note.Pitch},{note.Velocity},{note.Length}");
        var block = new Vector2[1024];
        for (int i = 0; i < 5000; i++)
        {
            score.Render(block);
            foreach (var v in block)
            {
                pcm.Write(v.X);
                pcm.Write(v.Y);
            }
        }
    }

    public void SeedCruise(int seed) => AudioManager.Instance.CruiseSeed = seed;
    public int Skips() => AudioManager.Instance.CruiseSkips;
    public int Notes() => AudioManager.Instance.CruiseNotes;
    public void Fare(bool aboard)
    {
        var kart = GameManager.Instance.GetKart(1);
        if (aboard) kart.BoardPassenger(new GameManager.CustomerData { GroupSize = 1, MaxAcceptableDamage = 100 });
        else kart.ClearPassenger();
    }

    public float Duck() => AudioManager.Instance.MusicDuck;
    public float SpeechCut() => AudioManager.Instance.SpeechCut;
    public bool Speaking() => AudioManager.Instance.PassengerSpeaking;
    public float Heard() => AudioManager.Instance.HeardSeconds;
    public Vector4 Bands() => AudioManager.Instance.LightBands;
    public float Roll() => AudioManager.Instance.Radio.Momentum;
    public int Selected() => AudioManager.Instance.Radio.Selected;
    public string Song() => AudioManager.Instance.CurrentClip?.Path ?? "";
    public float Clock(int i) => AudioManager.Instance.Radio.Stations[i].Position;
    public float Strength() => AudioManager.Instance.LightBands.Length();
    public void Drive(bool hot)
    {
        var audio = AudioManager.Instance;
        audio.Radio.Reset();
        if (!hot) return;
        audio.FareMoment(true, true);
        audio.DriveEvent("drift");
        audio.DriveEvent("boost");
    }

    // Stand in for a recorded station ID with an existing local sound.
    public void RecordedBreak()
    {
        var audio = AudioManager.Instance;
        var dial = audio.Radio;
        var clip = new RadioClip { Kind = "id", Path = "res://assets/audio/ambience/rain.ogg" };
        dial.Stations[1] = new RadioStation(new[] { dial.Stations[1].Song }, new[] { clip }, 0, false);
        Tune(1);
        EndSong();
    }

    public void PassengerStarts() => AudioManager.Instance.PassengerSpeaking = true;
    public bool HasCaption() => AudioManager.Instance.RadioCaption != null;
    public void Priority() => AudioManager.Instance.PriorityFor(.3f);
    public void SetMusicOnly(bool value) => AudioManager.Instance.Radio.MusicOnly = value;

    public void EndSong()
    {
        var audio = AudioManager.Instance;
        audio.Radio.Live.Position = audio.Radio.Live.Song.Seconds;
    }
}
