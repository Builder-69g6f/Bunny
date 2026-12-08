using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
namespace Bunny.App;

internal static class SettingsWindowActivation
{
    internal static IntPtr ForegroundWindow => GetForegroundWindow();
    internal static bool ShouldHide(bool visible, WindowState state, IntPtr settings, IntPtr foregroundAtPress)
        => visible && state != WindowState.Minimized && settings != IntPtr.Zero && settings == foregroundAtPress;

    internal static void BringForward(Window window)
    {
        window.Show();
        var handle = new WindowInteropHelper(window).Handle;
        var wasTopmost = window.Topmost;
        try
        {
            // Raise above the current window, including when already visible behind it.
            // Do not leave Settings permanently above the user's other applications.
            window.Topmost = true;
            window.Activate();
            _ = SetForegroundWindow(handle);
            window.Focus();
        }
        finally { window.Topmost = wasTopmost; }
    }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
}
