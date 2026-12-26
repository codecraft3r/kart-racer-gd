using System;
using System.IO;
using System.Globalization;
using SherpaOnnx;

// One resident, single-threaded CPU model. Standard input closes with the game.
// Every reply is a length-prefixed mono PCM16 buffer. No network or shell.
Directory.SetCurrentDirectory(AppContext.BaseDirectory);
var cfg = new OfflineTtsConfig();
cfg.Model.Vits.Model = "model/en_GB-vctk-medium.onnx";
cfg.Model.Vits.Tokens = "model/tokens.txt";
cfg.Model.Vits.DataDir = "model/espeak-ng-data";
cfg.Model.NumThreads = 1;
cfg.Model.Vits.NoiseScale = .42f;
cfg.Model.Vits.NoiseScaleW = .4f;
using var tts = new OfflineTts(cfg);
using var output = new BinaryWriter(Console.OpenStandardOutput());
while (Console.ReadLine() is string request)
{
    var part = request.Split('|', 3);
    if (part.Length != 3 || !int.TryParse(part[0], out int speaker) || speaker < 0 || speaker >= 109 ||
        !float.TryParse(part[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float pace) ||
        !float.IsFinite(pace) || part[2].Length is 0 or > 96)
    {
        output.Write(0);
        output.Flush();
        continue;
    }
    var audio = tts.Generate(part[2], Math.Clamp(pace, .8f, 1.4f), speaker);
    var samples = audio.Samples;
    float peak = .1f;
    foreach (float sample in samples) peak = Math.Max(Math.Abs(sample), peak);
    var pcm = new short[samples.Length];
    for (int i = 0; i < pcm.Length; ++i)
        pcm[i] = (short)(samples[i] * (26000f / peak));
    output.Write(pcm.Length * 2);
    output.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(pcm.AsSpan()));
    output.Flush();
}
