using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Threading;
namespace Bunny.App;

// Independent of overlay visibility and the dictation shortcut's focus gate.
internal sealed class GlobalSettingsChord : IDisposable
{
    private delegate IntPtr Hook(int code, IntPtr message, IntPtr data);
    private readonly Hook callback;
    private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    private readonly Action<IntPtr> open;
    private readonly Func<bool> enabled;
    private readonly SettingsChordState state = new();
    private IntPtr handle;
    internal GlobalSettingsChord(Action<IntPtr> open, Func<bool>? enabled = null)
    {
        this.open = open; this.enabled = enabled ?? (() => true); callback = Message;
        foreach (var key in new uint[] { 0xA2, 0xA3, 0x42, 0xBC, 0xA0, 0xA1, 0xA4, 0xA5, 0x5B, 0x5C })
            if ((GetAsyncKeyState((int)key) & 0x8000) != 0) state.Update(key, true);
        handle = SetWindowsHookEx(13, callback, GetModuleHandle(null), 0);
        if (handle == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not enable Ctrl+B+, for Bunny Settings.");
    }
    private IntPtr Message(int code, IntPtr message, IntPtr data)
    {
        if (code >= 0 && (Marshal.ReadInt32(data, 8) & 0x10) == 0)
        {
            var down = message.ToInt64() is 0x100 or 0x104;
            var up = message.ToInt64() is 0x101 or 0x105;
            if (down || up)
            {
                var result = state.Update(unchecked((uint)Marshal.ReadInt32(data)), down);
                var canHandle = (!result.Fire && !result.Consume) || enabled();
                if (result.Fire && canHandle)
                {
                    var foregroundAtPress = SettingsWindowActivation.ForegroundWindow;
                    dispatcher.BeginInvoke(() => open(foregroundAtPress));
                }
                if (result.Consume && canHandle) return new IntPtr(1);
            }
        }
        return CallNextHookEx(handle, code, message, data);
    }
    public void Dispose() { if (handle != IntPtr.Zero) { UnhookWindowsHookEx(handle); handle = IntPtr.Zero; } }
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int type, Hook callback, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
}

internal sealed class SettingsChordState
{
    private readonly System.Collections.Generic.HashSet<uint> held = new();
    private bool fired, swallowComma;
    internal (bool Fire, bool Consume) Update(uint key, bool down)
    {
        if (down) held.Add(key); else held.Remove(key);
        var chord = (held.Contains(0x11) || held.Contains(0xA2) || held.Contains(0xA3)) && held.Contains(0x42) && held.Contains(0xBC) &&
            !held.Overlaps(new uint[] { 0x10, 0xA0, 0xA1, 0x12, 0xA4, 0xA5, 0x5B, 0x5C });
        var fire = chord && !fired;
        fired = chord;
        if (chord) swallowComma = true;
        var consume = key == 0xBC && (chord || swallowComma);
        if (key == 0xBC && !down) swallowComma = false;
        return (fire, consume);
    }
}
