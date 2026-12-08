using System.Diagnostics;
using System.Text;
namespace Bunny.Infrastructure;
public static class UpdateHandoff
{
    // Run outside the install directory so the updater never locks the binaries
    // it replaces. Restart the old app if installation or UAC approval fails.
    public static string Script(string installer, string directory, string scope, int parentId, string failurePath)
    {
        if (scope is not ("user" or "machine") || parentId <= 0) throw new ArgumentException("Invalid update handoff.");
        foreach (var path in new[] {installer, directory, failurePath})
            if (!Path.IsPathFullyQualified(path) || path.Any(c => char.IsControl(c) || c == '"')) throw new ArgumentException("Invalid update path.");
        static string Quote(string text) => "'" + text.Replace("'", "''", StringComparison.Ordinal) + "'";
        var args = (scope == "machine" ? "/ALLUSERS" : "/CURRENTUSER") + " /SILENT /SUPPRESSMSGBOXES /NORESTART /UPDATE=1 /DIR=\"" + directory.TrimEnd(Path.DirectorySeparatorChar) + "\"";
        var app = Path.Combine(directory, "Bunny.exe");
        return "$ErrorActionPreference = 'Stop'\n" +
            "try { Wait-Process -Id " + parentId + " -Timeout 30 -ErrorAction Stop } catch { if (Get-Process -Id " + parentId + " -ErrorAction SilentlyContinue) { exit 1 } }\n" +
            "try {\n $setup = Start-Process -FilePath " + Quote(installer) + " -ArgumentList " + Quote(args) + " -WindowStyle Hidden -Wait -PassThru\n" +
            " if ($setup.ExitCode -ne 0) { throw 'Installer did not finish successfully.' }\n" +
            "} catch {\n Set-Content -LiteralPath " + Quote(failurePath) + " -Value 'The update was cancelled or failed. Your previous installation and data were kept. Try again in About.' -Encoding UTF8\n" +
            " if (Test-Path -LiteralPath " + Quote(app) + ") { Start-Process -FilePath " + Quote(app) + " -ArgumentList '--settings' -WindowStyle Hidden }\n}\n";
    }
    public static ProcessStartInfo StartInfo(string installer, string directory, string scope, int parentId, string failurePath)
    {
        var script = Script(installer, directory, scope, parentId, failurePath);
        var executable = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
        var info = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
        foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-WindowStyle", "Hidden", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(script)) }) info.ArgumentList.Add(argument);
        return info;
    }
}
