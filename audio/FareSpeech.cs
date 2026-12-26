using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

// Own a single private CPU worker. Pipe operations and neural inference never
// touch the scene thread. The caller may discard stale replies between fares.
internal sealed class FareSpeech : IDisposable
{
    private readonly string _path;
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _gate = new(1);
    private Process _process;
    private volatile bool _failed;

    internal FareSpeech(string path) { _path = path; }

    internal Task<byte[]> Render(string text, int speaker, float pace, CancellationToken ride)
    {
        return Task.Run(async () =>
        {
            if (_failed || ride.IsCancellationRequested) return null;
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                if (_failed || ride.IsCancellationRequested || _stop.IsCancellationRequested) return null;
                if (_process == null)
                {
                    _process = Process.Start(new ProcessStartInfo(_path) {
                        UseShellExecute = false, CreateNoWindow = true,
                        RedirectStandardInput = true, RedirectStandardOutput = true
                    });

                }
                if (text.Length == 0) return null;
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                deadline.CancelAfter(TimeSpan.FromSeconds(35));
                string request = FormattableString.Invariant($"{speaker}|{pace:F2}|{text}");
                await _process.StandardInput.WriteLineAsync(request.AsMemory(), deadline.Token).ConfigureAwait(false);
                var stream = _process.StandardOutput.BaseStream;
                var header = new byte[4];
                await stream.ReadExactlyAsync(header, deadline.Token).ConfigureAwait(false);
                int length = BitConverter.ToInt32(header);
                if (length <= 0 || length > 44100 * 12 || length % 2 != 0)
                    throw new InvalidDataException("Invalid voice buffer");
                var data = new byte[length];
                await stream.ReadExactlyAsync(data, deadline.Token).ConfigureAwait(false);
                return data;
            }
            catch (Exception ex)
            {
                _failed = true;
                if (!_stop.IsCancellationRequested) Console.Error.WriteLine("Passenger audio unavailable: " + ex.Message);
                Close();
                return null;
            }
            finally { _gate.Release(); }
        });
    }

    private void Close()
    {
        if (_process == null) return;
        try
        {
            _process.StandardInput.Close();
            if (!_process.WaitForExit(500)) _process.Kill();
        }
        catch (InvalidOperationException) { }
        finally { _process.Dispose(); _process = null; }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _ = Task.Run(async () => {
            await _gate.WaitAsync().ConfigureAwait(false);
            try { Close(); }
            finally { _gate.Release(); }
        });
    }
}
