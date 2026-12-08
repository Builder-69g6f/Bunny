using System.Threading;
using System.Windows;
using Bunny.Infrastructure;

namespace Bunny.App;

public partial class App : Application
{
    private SingleInstance? instance;
    private ShellController? shell;
    private LaunchChannel? launchChannel;

    protected override async void OnStartup(StartupEventArgs startup)
    {
        base.OnStartup(startup);
        if (Array.Exists(startup.Args, argument => argument == "--package-check"))
        {
            try
            {
                using var prompt = typeof(App).Assembly.GetManifestResourceStream("Bunny.App.Prompts.formatter-user-v11.txt")
                    ?? throw new IOException("Formatter prompt is missing.");
                var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(prompt));
                if (hash != "075CB1FF8FB4343F640C89CA06745A718AB05F29470F19B8503F6CEF494615E4")
                    throw new IOException("Formatter prompt differs from the tested version.");
                var combinedHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                    System.Text.Encoding.UTF8.GetBytes(TranscriptionInstructions.Prompt)));
                if (combinedHash != "672FC9169B0919536B1695311900C19B2149589B19DE75ED590E2D0F59ACDF34")
                    throw new IOException("Gemini audio prompt differs from the tested version.");
                new Bunny.Core.AppSettings().Validate();
                using var logo = GetResourceStream(new Uri("pack://application:,,,/Bunny.App;component/Assets/bunny-logo.png"))?.Stream
                    ?? throw new IOException("Bunny logo is missing.");
                var decoder = System.Windows.Media.Imaging.BitmapDecoder.Create(logo,
                    System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                if (decoder.Frames.Count != 1 || decoder.Frames[0].PixelWidth < 256) throw new IOException("Bunny logo is invalid.");
                using var icon = GetResourceStream(new Uri("pack://application:,,,/Bunny.App;component/Assets/bunny.ico"))?.Stream
                    ?? throw new IOException("Bunny icon is missing.");
                using var checkedIcon = new System.Drawing.Icon(icon);
                Shutdown(0);
            }
            catch { Shutdown(1); }
            return;
        }
        if (Array.Exists(startup.Args, argument => argument == "--request-exit"))
        {
            if (await LaunchChannel.NotifyAsync(command: 2))
            {
                try
                {
                    using var existing = Mutex.OpenExisting(ProductionIdentity.MutexName);
                    var owned = false;
                    try { owned = existing.WaitOne(TimeSpan.FromSeconds(30)); }
                    catch (AbandonedMutexException) { owned = true; }
                    if (!owned) { Shutdown(1); return; }
                    existing.ReleaseMutex();
                }
                catch (WaitHandleCannotBeOpenedException) { }
            }
            Shutdown(0); return;
        }
        if (Array.Exists(startup.Args, argument => argument == "--purge-user-data"))
        {
            using var cleanupInstance = new SingleInstance(ProductionIdentity.MutexName);
            if (!cleanupInstance.IsPrimary) { Shutdown(1); return; }
            try { ProductionData.DeleteInvokingUserData(); Shutdown(0); }
            catch { Shutdown(1); }
            return;
        }
        instance = new SingleInstance(ProductionIdentity.MutexName);
        if (!instance.IsPrimary)
        {
            if (!Array.Exists(startup.Args, argument => argument == "--background"))
                await LaunchChannel.NotifyAsync();
            Shutdown();
            return;
        }
        var settingsPath = System.IO.Path.Combine(
            ProductionIdentity.DataRoot, "settings.json");
        try
        {
            var store = new SettingsStore(settingsPath);
            var preferences = store.Load();
            if (Array.Exists(startup.Args, argument => argument == "--background") && !preferences.LaunchAtSignIn) { Shutdown(); return; }
            shell = new ShellController(store, preferences, () => Shutdown());
            launchChannel = new LaunchChannel(() => Dispatcher.BeginInvoke(() => shell?.OpenSettings()), requestExit: () => Dispatcher.BeginInvoke(async () => { if (shell is not null) await shell.RequestExitAsync(); }));
            if (!Array.Exists(startup.Args, argument => argument == "--background"))
                shell.OpenSettings();
        }
        catch (Exception error)
        {
            if (Array.Exists(startup.Args, argument => argument == "--background"))
            {
                try
                {
                    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(settingsPath)!);
                    System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(settingsPath)!, "startup-last-error.json"),
                        System.Text.Json.JsonSerializer.Serialize(new { TimestampUtc = DateTimeOffset.UtcNow, ErrorType = error.GetType().Name }));
                }
                catch { }
            }
            else MessageBox.Show($"Bunny could not start: {error.Message}", "Bunny");
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs exit)
    {
        launchChannel?.Dispose();
        shell?.Dispose();
        instance?.Dispose();
        base.OnExit(exit);
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs arguments)
    {
        shell?.PrepareForSystemShutdown(TimeSpan.FromSeconds(2));
        arguments.Cancel = false;
        base.OnSessionEnding(arguments);
    }
}
