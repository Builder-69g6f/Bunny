namespace Bunny.Core;

public sealed record AudioDeviceOption(string? Id, string Name);
public sealed record RecordingMeter(TimeSpan Duration, double Peak);
public sealed record RecordingRequest(string? DeviceId, TimeSpan MaximumDuration);
public sealed record AudioRecordingResult(TimeSpan Duration, long DataBytes, double Peak,
    string DeviceName, string StopReason)
{
    public bool HasSignal => Peak > 0.001;
}

public interface IAudioRecorder
{
    Task<AudioRecordingResult> RecordAsync(string path, RecordingRequest request, Task finish,
        IProgress<RecordingMeter>? meter, CancellationToken cancellationToken);
}
