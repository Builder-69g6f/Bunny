using Microsoft.Win32;

namespace Bunny.Infrastructure;

public interface IStartupValueStore
{
    string? Read();
    void Write(string? command);
}

public sealed class WindowsStartupValueStore : IStartupValueStore
{
    private const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Bunny.Production";

    public string? Read()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        using var key = Registry.CurrentUser.OpenSubKey(RunPath);
        return key?.GetValue(ValueName) as string;
    }

    public void Write(string? command)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        using var key = Registry.CurrentUser.CreateSubKey(RunPath, writable: true)
            ?? throw new IOException("Could not open the current user's Windows startup configuration.");
        if (command is null) key.DeleteValue(ValueName, throwOnMissingValue: false);
        else key.SetValue(ValueName, command, RegistryValueKind.String);
    }
}

public sealed class StartupRegistration(IStartupValueStore values, string command)
{
    public bool IsRegistered => values.Read() == command;
    public string? Read() => values.Read();

    public void Apply(bool enabled)
    {
        if (enabled)
        {
            if (command.Length > 260 || !command.EndsWith(" --background", StringComparison.Ordinal))
                throw new InvalidDataException("Windows startup command is invalid or too long. Use a shorter Bunny installation path.");
            if (values.Read() != command) values.Write(command);
        }
        else if (values.Read() is not null) values.Write(null);
    }

    public void Restore(string? previous) => values.Write(previous);

    public static string BuildCommand(string processPath, string assemblyPath)
    {
        static string Quote(string path)
        {
            if (!Path.IsPathFullyQualified(path) || path.IndexOfAny(['"', '\r', '\n', '\0']) >= 0)
                throw new InvalidDataException("Startup requires a valid absolute Bunny executable path.");
            return $"\"{Path.GetFullPath(path)}\"";
        }
        var executable = Quote(processPath);
        return string.Equals(Path.GetFileName(processPath), "dotnet.exe", StringComparison.OrdinalIgnoreCase)
            ? $"{executable} {Quote(assemblyPath)} --background" : $"{executable} --background";
    }
}
