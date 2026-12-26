using Godot;
using System;

/// <summary>Deterministic drive for the audio smoke test and optional listening preview.</summary>
public partial class MeterMotorProbe : Node
{
    // Compare identical seeded drives. Subtract the dry take to isolate the rush.
    private static bool CheckPassBy()
    {
        var dry = new MeterMotor();
        var left = new MeterMotor();
        var right = new MeterMotor();
        var input = new MeterMotor.Input(.5f, .6f, 0, 0, 0, false, 43.65353f, 150);
        var a = new Vector2[MeterMotor.Rate];
        var b = new Vector2[a.Length];
        var c = new Vector2[a.Length];
        left.PassBy(false);
        right.PassBy(true);
        dry.Render(a, input);
        left.Render(b, input);
        right.Render(c, input);
        double near = 0, far = 0;
        for (int i = 0; i < a.Length; i++)
        {
            Vector2 l = b[i] - a[i], r = c[i] - a[i];
            near += l.X * l.X + r.Y * r.Y;
            far += l.Y * l.Y + r.X * r.X;
            if (i > a.Length * .75f && (l.LengthSquared() + r.LengthSquared()) > .000001f)
                return false;
        }
        GD.Print($"Pass-by energy: near {near:F3}, far {far:F3}");
        return near > .0001 && near > 4 * far;
    }

    public bool CheckMotor(bool preview)
    {
        if (!CheckPassBy()) return false;
        const int rate = MeterMotor.Rate;
        var motor = new MeterMotor();
        var frames = new Vector2[rate / 100];
        byte[] pcm = preview ? new byte[rate * 12 * 4] : null;
        float peak = 0f, stereo = 0f;
        double energy = 0;
        for (int tick = 0; tick < 1200; tick++)
        {
            float t = tick * 0.01f;
            float speed = t switch
            {
                < 0.6f => 0f,
                < 3.1f => (t - 0.6f) / 2.5f,
                < 4.8f => 1f - (t - 3.1f) * 0.22f,
                < 5.6f => 0.626f + (t - 4.8f) * 0.4675f,
                < 7f => 1f,
                < 8f => 8f - t,
                < 10f => (t - 8f) / 2f,
                < 11f => 1f,
                _ => 12f - t
            };
            float drift = Math.Clamp(Math.Min((t - 3.15f) * 8f, (5f - t) * 5f), 0f, 1f);
            float gas = t is >= 0.6f and < 7f or >= 8f and < 11f ? 1f : 0f;
            if (tick == 480) motor.ReleaseDrift();
            if (tick == 1010) motor.FireNitrous();
            float charge = tick < 480 ? Math.Clamp((t - 3.15f) / 1.8f, 0f, 1f) : 0f;
            motor.Render(frames, new MeterMotor.Input(speed, gas, drift, charge, -1f,
                t is >= 5.6f and < 6.5f, t >= 8f ? 51.91309f : 43.65353f, t >= 8f ? 153 : 150));

            float expected = tick switch { 50 => 43.65f, 640 => 174.61f, 690 => 130.81f, 1080 => 207.65f, _ => 0f };
            if (expected > 0f && Math.Abs(motor.Frequency - expected) > 0.5f)
            {
                GD.PrintErr($"At {t}s expected {expected} Hz, got {motor.Frequency} Hz");
                return false;
            }
            for (int i = 0; i < frames.Length; i++)
            {
                Vector2 sample = frames[i];
                peak = Math.Max(peak, Math.Max(Math.Abs(sample.X), Math.Abs(sample.Y)));
                stereo = Math.Max(stereo, Math.Abs(sample.X - sample.Y));
                energy += sample.LengthSquared();
                if (!preview) continue;
                int offset = 4 * (tick * frames.Length + i);
                sample *= Math.Min(1f, (pcm.Length - offset) / (rate * 0.8f));
                BitConverter.TryWriteBytes(pcm.AsSpan(offset), (short)(32767 * sample.X));
                BitConverter.TryWriteBytes(pcm.AsSpan(offset + 2), (short)(32767 * sample.Y));
            }
        }
        if (preview)
        {
            using var wav = new AudioStreamWav { MixRate = rate, Stereo = true,
                Format = AudioStreamWav.FormatEnum.Format16Bits, Data = pcm };
            if (wav.SaveToWav("res://deliverables/MeterMotor.wav") != Error.Ok) return false;
        }
        double rms = Math.Sqrt(energy / (2 * 12 * rate));
        GD.Print($"Meter motor: peak {peak:F3}, RMS {rms:F3}, stereo difference {stereo:F3}");
        return peak < 0.9f && rms is > 0.025 and < 0.2 && stereo > 0.03f;
    }
}
