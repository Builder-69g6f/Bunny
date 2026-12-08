using System.Diagnostics;
using System.Threading;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Bunny.App;

internal static class MicrophoneLevelMonitor
{
    // Input buffers are read for peaks only. No writer, audio collection, session or network path.
    public static Task RunAsync(string? deviceId, IProgress<double> level, CancellationToken token) => Task.Run(async () =>
    {
        token.ThrowIfCancellationRequested();
        using var enumerator = new MMDeviceEnumerator();
        using var endpoint = deviceId is null ? enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia) : enumerator.GetDevice(deviceId);
        var recorder = new WasapiRecorderBuilder().WithDevice(endpoint).WithSharedMode().WithEventSync()
            .WithBufferLength(100).WithFormat(new WaveFormat(16000, 16, 1)).Build();
        var stopped = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = token.Register(() => cancelled.TrySetResult());
        var last = Stopwatch.GetTimestamp();
        recorder.DataAvailable += (buffer, flags, _, _) =>
        {
            if (token.IsCancellationRequested) return;
            var peak = 0d;
            if ((flags & AudioClientBufferFlags.Silent) == 0)
                for (var index = 0; index + 1 < buffer.Length; index += 2)
                    peak = Math.Max(peak, Math.Abs((short)(buffer[index] | buffer[index + 1] << 8) / 32768d));
            var now = Stopwatch.GetTimestamp();
            if (Stopwatch.GetElapsedTime(last, now) < TimeSpan.FromMilliseconds(80)) return;
            level.Report(peak);
            last = now;
        };
        recorder.RecordingStopped += (_, args) => stopped.TrySetResult(args.Exception);
        try
        {
            var format = recorder.WaveFormat;
            if (format.SampleRate != 16000 || format.BitsPerSample != 16 || format.Channels != 1 || format.Encoding != WaveFormatEncoding.Pcm)
                throw new IOException("This microphone cannot provide the test input format.");
            recorder.StartRecording();
            await Task.WhenAny(stopped.Task, cancelled.Task).ConfigureAwait(false);
            recorder.StopRecording();
            var error = await stopped.Task.WaitAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
            if (error is not null && !token.IsCancellationRequested) throw new IOException("The microphone check stopped. Check your input device.", error);
        }
        finally { await recorder.DisposeAsync().ConfigureAwait(false); }
    });
}
