using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Bunny.Core;
using Bunny.Infrastructure;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Bunny.App;

internal sealed class MicrophoneRecorder : IAudioRecorder
{
    public static Task<IReadOnlyList<AudioDeviceOption>> ListDevicesAsync() => Task.Run<IReadOnlyList<AudioDeviceOption>>(() =>
    {
        var devices = new List<AudioDeviceOption> { new(null, "Windows default recording device") };
        using var enumerator = new MMDeviceEnumerator();
        using var endpoints = enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active);
        foreach (var endpoint in endpoints)
        {
            using (endpoint)
                devices.Add(new AudioDeviceOption(endpoint.ID, endpoint.FriendlyName));
        }
        return devices;
    });

    public Task<AudioRecordingResult> RecordAsync(string path, RecordingRequest request, Task finish,
        IProgress<RecordingMeter>? meter, CancellationToken cancellationToken) =>
        Task.Run(async () =>
        {
            try { return await RecordCoreAsync(path, request, finish, meter, cancellationToken).ConfigureAwait(false); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (System.Runtime.InteropServices.COMException error)
            {
                throw new IOException("Could not access the microphone. Check the selected device and Windows desktop-app microphone access, then try again.", error);
            }
        });

    private static async Task<AudioRecordingResult> RecordCoreAsync(string path, RecordingRequest request,
        Task finish, IProgress<RecordingMeter>? meter, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (request.MaximumDuration <= TimeSpan.Zero || request.MaximumDuration > TimeSpan.FromHours(1))
            throw new ArgumentOutOfRangeException(nameof(request));
        using var enumerator = new MMDeviceEnumerator();
        using var endpoint = request.DeviceId is null
            ? enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia)
            : enumerator.GetDevice(request.DeviceId);
        if (endpoint.State != DeviceState.Active)
            throw new IOException("The selected microphone is disconnected or unavailable. Choose another microphone in Bunny settings.");
        var name = endpoint.FriendlyName;
        var recorder = new WasapiRecorderBuilder().WithDevice(endpoint).WithSharedMode().WithEventSync()
            .WithBufferLength(100).WithFormat(new WaveFormat(PcmWaveFile.SampleRate, 16, 1)).Build();
        PcmWaveFile? writer = null;
        AudioRecordingResult? result = null;
        try
        {
            var format = recorder.WaveFormat;
            if (format.SampleRate != 16000 || format.Channels != 1 || format.BitsPerSample != 16 || format.Encoding != WaveFormatEncoding.Pcm)
                throw new IOException("The microphone could not provide 16 kHz mono PCM audio. Try another recording device.");
            writer = new PcmWaveFile(path);
            var output = writer;
            var stopped = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
            var limitReached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var registration = cancellationToken.Register(() => cancelled.TrySetResult());
            using var timerCancellation = new CancellationTokenSource();
            var maximumBytes = (long)(request.MaximumDuration.TotalSeconds * PcmWaveFile.BytesPerSecond) & ~1L;
            var lastReport = Stopwatch.GetTimestamp();
            Exception? writeFailure = null;
            recorder.DataAvailable += (buffer, flags, devicePosition, timestamp) =>
            {
                if (cancellationToken.IsCancellationRequested || writeFailure is not null)
                    return;
                try
                {
                    var remaining = Math.Max(0, maximumBytes - output.DataBytes);
                    var count = (int)Math.Min(buffer.Length, remaining) & ~1;
                    var peak = output.Write(buffer[..count], (flags & AudioClientBufferFlags.Silent) != 0);
                    var now = Stopwatch.GetTimestamp();
                    if (Stopwatch.GetElapsedTime(lastReport, now) >= TimeSpan.FromMilliseconds(100))
                    {
                        meter?.Report(new RecordingMeter(output.Duration, peak));
                        lastReport = now;
                    }
                    if (output.DataBytes >= maximumBytes)
                        limitReached.TrySetResult();
                }
                catch (Exception error)
                {
                    writeFailure = error;
                    limitReached.TrySetResult();
                }
            };
            recorder.RecordingStopped += (_, arguments) => stopped.TrySetResult(arguments.Exception);
            var reason = "user";
            if (!finish.IsCompleted)
            {
                cancellationToken.ThrowIfCancellationRequested();
                recorder.StartRecording();
                meter?.Report(new RecordingMeter(TimeSpan.Zero, 0));
                var limit = Task.Delay(request.MaximumDuration, timerCancellation.Token);
                var completed = await Task.WhenAny(finish, stopped.Task, cancelled.Task, limit, limitReached.Task).ConfigureAwait(false);
                reason = completed == limit || completed == limitReached.Task ? "maximum-duration" : "user";
                recorder.StopRecording();
                var deviceFailure = await stopped.Task.ConfigureAwait(false);
                timerCancellation.Cancel();
                if (writeFailure is not null)
                    throw new IOException("Could not write microphone audio to disk.", writeFailure);
                if (deviceFailure is not null)
                    throw new IOException("Microphone capture stopped unexpectedly. The device may have been removed or become unavailable.", deviceFailure);
            }
            result = new AudioRecordingResult(output.Duration, output.DataBytes, output.Peak, name, reason);
        }
        finally
        {
            try { await recorder.DisposeAsync().ConfigureAwait(false); }
            finally { writer?.Dispose(); }
        }
        cancellationToken.ThrowIfCancellationRequested();
        return result!;
    }
}
