namespace Bunny.Core;

public enum AppTheme { Dark, Light }

public sealed record AppSettings
{
    public int Version { get; init; } = 1;
    public string SessionsRoot { get; init; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Bunny.Production", "Sessions");
    public bool LaunchAtSignIn { get; init; } = true;
    public bool SaveSessionHistory { get; init; } = false;
    public SessionRetention Retention { get; init; } = SessionRetention.ThirtyDays;
    public bool SettingsOpenMaximized { get; init; } = true;
    public AppTheme Theme { get; init; } = AppTheme.Dark;
    public ShortcutSettings Shortcut { get; init; } = new();
    public string? MicrophoneId { get; init; }
    public BackendSettings Backends { get; init; } = new();

    public void Validate()
    {
        if (!Enum.IsDefined(Retention)) throw new InvalidDataException("Invalid session retention period.");
        if (Version != 1)
            throw new InvalidDataException("Unsupported settings version.");
        if (!Enum.IsDefined(Theme)) throw new InvalidDataException("Unsupported appearance theme.");
        if (string.IsNullOrWhiteSpace(SessionsRoot) || !Path.IsPathFullyQualified(SessionsRoot))
            throw new InvalidDataException("The sessions directory must be an absolute path.");
        _ = Path.GetFullPath(SessionsRoot);
        if (SessionsRoot.StartsWith(@"\\", StringComparison.Ordinal))
            throw new InvalidDataException("Choose a local drive folder, not a network or device path.");
        if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(SessionsRoot))!).DriveType == DriveType.Network)
            throw new InvalidDataException("Choose a local drive folder, not a mapped network drive.");
        if (MicrophoneId is { Length: > 1024 })
            throw new InvalidDataException("Invalid microphone identifier.");
        if (Shortcut is null)
            throw new InvalidDataException("Shortcut settings are missing.");
        Shortcut.Validate();
        if (Backends is null) throw new InvalidDataException("Backend preferences are missing.");
        Backends.Validate();
    }
}
