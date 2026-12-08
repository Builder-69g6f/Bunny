using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Bunny.App;

internal sealed class OverlayShortcuts : IDisposable
{
    private const int EscapeId = 0x4201;
    private const int QuitId = 0x4202;
    private const int HotkeyMessage = 0x0312;
    private const uint NoRepeat = 0x4000;
    private const uint ControlModifier = 0x0002;
    private readonly HwndSource source;
    private readonly Action hide;
    private readonly Action quit;
    private bool enabled;
    private bool escapeRegistered;
    private bool quitRegistered;

    public OverlayShortcuts(HwndSource source, Action hide, Action quit)
    {
        this.source = source;
        this.hide = hide;
        this.quit = quit;
        source.AddHook(WindowMessage);
    }

    public string? SetEnabled(bool value)
    {
        if (enabled == value)
            return null;
        enabled = value;
        if (!value)
        {
            Unregister();
            return null;
        }
        escapeRegistered = NativeMethods.RegisterHotKey(source.Handle, EscapeId, NoRepeat, 0x1B);
        var escapeError = escapeRegistered ? null : new Win32Exception(Marshal.GetLastWin32Error()).Message;
        quitRegistered = NativeMethods.RegisterHotKey(source.Handle, QuitId, ControlModifier | NoRepeat, 0x51);
        var quitError = quitRegistered ? null : new Win32Exception(Marshal.GetLastWin32Error()).Message;
        if (escapeRegistered && quitRegistered)
            return null;
        return $"Overlay shortcut unavailable. Escape: {escapeError ?? "ready"}; Ctrl+Q: {quitError ?? "ready"}. Use the overlay or tray controls.";
    }

    private IntPtr WindowMessage(IntPtr window, int message, IntPtr word, IntPtr data, ref bool handled)
    {
        if (message != HotkeyMessage)
            return IntPtr.Zero;
        var identifier = word.ToInt32();
        if (identifier is EscapeId or QuitId)
        {
            handled = true;
            if (enabled)
            {
                var command = identifier == EscapeId ? hide : quit;
                source.Dispatcher.BeginInvoke(command);
            }
        }
        return IntPtr.Zero;
    }

    private void Unregister()
    {
        if (escapeRegistered)
            NativeMethods.UnregisterHotKey(source.Handle, EscapeId);
        if (quitRegistered)
            NativeMethods.UnregisterHotKey(source.Handle, QuitId);
        escapeRegistered = quitRegistered = false;
    }

    public void Dispose()
    {
        enabled = false;
        Unregister();
        source.RemoveHook(WindowMessage);
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool RegisterHotKey(IntPtr window, int identifier, uint modifiers, uint key);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool UnregisterHotKey(IntPtr window, int identifier);
    }
}
