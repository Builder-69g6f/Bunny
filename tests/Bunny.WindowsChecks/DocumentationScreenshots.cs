using System.Windows;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using Bunny.App;
using Bunny.Core;
using Bunny.Infrastructure;
namespace Bunny.WindowsChecks;

internal static class DocumentationScreenshots
{
    internal static async Task RunAsync()
    {
        var root = Path.Combine(AppContext.BaseDirectory,"documentation-sample",Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        SettingsWindow? window = null;
        try
        {
            var preferences = new AppSettings { SettingsOpenMaximized = false, SessionsRoot = Path.Combine(root,"Sessions") };
            var store = new SettingsStore(Path.Combine(root,"settings.json"));
            var credentials = new WindowsCredentialStore(Path.Combine(root,"credentials.dpapi"));
            ThemeResources.Apply(AppTheme.Dark);
            window = new SettingsWindow(preferences,store.FilePath,store.Save,()=>{},
                ()=>Task.FromResult<IReadOnlyList<AudioDeviceOption>>([]),credentials);
            var handle = new WindowInteropHelper(window).EnsureHandle(); var cloaked = 1;
            if(DwmSetWindowAttribute(handle,13,ref cloaked,sizeof(int)) != 0) throw new InvalidOperationException("Could not cloak documentation sample.");
            window.ShowActivated = false; window.ShowInTaskbar = false; window.Show();
            await Task.Delay(100);
            FrontendChecks.RenderSettings(window,"docs");
            FrontendChecks.CheckOverlay("docs");
            Console.WriteLine("Rendered real Bunny UI using an isolated empty sample profile; no personal settings, credentials, audio or network requests used.");
        }
        finally { window?.CloseForExit(); if(Directory.Exists(root)) Directory.Delete(root,true); }
    }
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
}
