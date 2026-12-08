using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Threading;
using Bunny.Core;

namespace Bunny.App;

internal sealed class GlobalHotkey : IDisposable
{
    private static readonly UIntPtr ReplayMarker = new(0x42554E4E);
    private readonly Dispatcher dispatcher;
    private readonly DispatcherTimer timer;
    private readonly FocusProbe focus;
    private readonly Func<bool> canStart;
    private readonly Func<bool> recording;
    private readonly Func<bool> paused;
    private readonly Func<bool> overlayControls;
    private readonly Action<GestureAction, EditableTarget?, FocusAnchor> command;
    private readonly Action hide;
    private readonly Action quit;
    private readonly Action<string> error;
    private readonly NativeMethods.HookProcedure callback;
    private readonly HashSet<uint> modifiers = new();
    private readonly HashSet<uint> swallowedControls = new();
    private readonly HotkeyGesture gesture = new();
    private IntPtr hook;
    private ShortcutSettings shortcut;
    private uint primary;
    private bool held;
    private bool physicalPrimaryDown;
    private bool swallowRelease;
    private bool replayed;
    private NativeMethods.KeyboardData? prefix;
    private EditableTarget? target;
    private FocusAnchor gestureAnchor;

    public GlobalHotkey(ShortcutSettings shortcut, FocusProbe focus, Func<bool> canStart,
        Func<bool> recording, Func<bool> paused, Func<bool> overlayControls,
        Action<GestureAction, EditableTarget?, FocusAnchor> command, Action hide, Action quit, Action<string> error)
    {
        dispatcher = Dispatcher.CurrentDispatcher;
        this.shortcut = shortcut;
        this.focus = focus;
        this.canStart = canStart;
        this.recording = recording;
        this.paused = paused;
        this.overlayControls = overlayControls;
        this.command = command;
        this.hide = hide;
        this.quit = quit;
        this.error = error;
        primary = Validate(shortcut);
        physicalPrimaryDown = (NativeMethods.GetAsyncKeyState((int)primary) & 0x8000) != 0;
        timer = new DispatcherTimer(DispatcherPriority.Input, dispatcher);
        timer.Tick += (_, _) =>
        {
            Dispatch(gesture.Tick(Environment.TickCount64));
            Schedule();
        };
        foreach (var key in new uint[] { 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0x5B, 0x5C })
            if ((NativeMethods.GetAsyncKeyState((int)key) & 0x8000) != 0)
                modifiers.Add(key);
        callback = KeyboardMessage;
        hook = NativeMethods.SetWindowsHookEx(13, callback, NativeMethods.GetModuleHandle(null), 0);
        if (hook == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not install Bunny's shortcut handler.");
    }

    public static uint Validate(ShortcutSettings settings)
    {
        settings.Validate();
        if (!Enum.TryParse<Key>(settings.Key, out var key) || !Enum.IsDefined(key))
            throw new InvalidDataException("Unsupported Windows shortcut key.");
        var virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
        if (virtualKey == 0 || key is Key.System or Key.ImeProcessed or Key.DeadCharProcessed)
            throw new InvalidDataException("That key does not expose a usable Windows key code.");
        return virtualKey;
    }

    public void Update(ShortcutSettings updated)
    {
        var virtualKey = Validate(updated);
        if (held)
            throw new InvalidOperationException("Release the current shortcut before changing it.");
        Reset();
        shortcut = updated;
        primary = virtualKey;
        physicalPrimaryDown = (NativeMethods.GetAsyncKeyState((int)primary) & 0x8000) != 0;
    }

    public void Reset()
    {
        gesture.Reset();
        timer.Stop();
        target = null;
    }

    public void ValidateUpdate(ShortcutSettings updated)
    {
        if (held)
            throw new InvalidOperationException("Release the current shortcut before changing it.");
        ValidateAvailability(updated);
    }

    public static void ValidateAvailability(ShortcutSettings settings)
    {
        var virtualKey = Validate(settings);
        if (ModifierFor(virtualKey) != ShortcutModifiers.None)
            return;
        uint flags = 0x4000;
        if (settings.Modifiers.HasFlag(ShortcutModifiers.Control)) flags |= 2;
        if (settings.Modifiers.HasFlag(ShortcutModifiers.Alt)) flags |= 1;
        if (settings.Modifiers.HasFlag(ShortcutModifiers.Shift)) flags |= 4;
        if (settings.Modifiers.HasFlag(ShortcutModifiers.Windows)) flags |= 8;
        if (!NativeMethods.RegisterHotKey(IntPtr.Zero, 0x4A03, flags, virtualKey))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows or another application has reserved that shortcut.");
        NativeMethods.UnregisterHotKey(IntPtr.Zero, 0x4A03);
    }

    private IntPtr KeyboardMessage(int code, IntPtr message, IntPtr dataPointer)
    {
        if (code < 0)
            return NativeMethods.CallNextHookEx(hook, code, message, dataPointer);
        try
        {
            var data = Marshal.PtrToStructure<NativeMethods.KeyboardData>(dataPointer);
            if (data.ExtraInfo == ReplayMarker)
                return NativeMethods.CallNextHookEx(hook, code, message, dataPointer);
            var down = message.ToInt64() is 0x0100 or 0x0104;
            var up = message.ToInt64() is 0x0101 or 0x0105;
            if (!down && !up)
                return NativeMethods.CallNextHookEx(hook, code, message, dataPointer);
            var repeated = down && data.VirtualKey == primary && physicalPrimaryDown;
            if (data.VirtualKey == primary)
                physicalPrimaryDown = down;
            var modifier = ModifierFor(data.VirtualKey);
            if (modifier != ShortcutModifiers.None)
            {
                if (down) modifiers.Add(data.VirtualKey);
                else modifiers.Remove(data.VirtualKey);
            }
            if (up && swallowedControls.Remove(data.VirtualKey))
                return new IntPtr(1);
            if (down && overlayControls() && !paused() && (data.VirtualKey == 0x1B ||
                (data.VirtualKey == 0x51 && CurrentModifiers() == ShortcutModifiers.Control)))
            {
                if (swallowedControls.Add(data.VirtualKey))
                    dispatcher.BeginInvoke(data.VirtualKey == 0x1B ? hide : quit);
                return new IntPtr(1);
            }
            if (data.VirtualKey == primary && up && swallowRelease)
            {
                held = false;
                swallowRelease = false;
                prefix = null;
                if (replayed)
                {
                    replayed = false;
                    Reset();
                    return NativeMethods.CallNextHookEx(hook, code, message, dataPointer);
                }
                Dispatch(gesture.Release(Environment.TickCount64));
                Schedule();
                return new IntPtr(1);
            }
            if (down && held && data.VirtualKey == primary)
                return replayed ? NativeMethods.CallNextHookEx(hook, code, message, dataPointer) : new IntPtr(1);
            if (repeated)
                return NativeMethods.CallNextHookEx(hook, code, message, dataPointer);
            if (down && prefix is { } original && gesture.CanYieldToNativeChord && data.VirtualKey != primary)
            {
                var sameTarget = gestureAnchor == FocusProbe.GetAnchor();
                Reset();
                if (!sameTarget)
                {
                    prefix = null;
                    return NativeMethods.CallNextHookEx(hook, code, message, dataPointer);
                }
                replayed = true;
                Replay(original, data);
                return new IntPtr(1);
            }
            if (up && held && modifier != ShortcutModifiers.None && shortcut.Modifiers.HasFlag(modifier))
            {
                Dispatch(gesture.Release(Environment.TickCount64));
                Schedule();
            }
            if (down && data.VirtualKey == primary && !paused() && MatchesModifiers() &&
                (recording() || canStart() || gesture.Active))
            {
                var candidate = focus.CachedTarget;
                focus.RequestRefresh();
                if (gesture.WaitingForSecondTap && target is not null && candidate is not null && !target.SameField(candidate))
                    Reset();
                if (gesture.WaitingForSecondTap && gestureAnchor != FocusProbe.GetAnchor())
                    Reset();
                if (!gesture.Active && !gesture.WaitingForSecondTap)
                {
                    gestureAnchor = FocusProbe.GetAnchor();
                    target = candidate;
                }
                else if (target is null && candidate?.Anchor == gestureAnchor)
                    target = candidate;
                held = swallowRelease = true;
                replayed = false;
                prefix = data;
                Dispatch(gesture.Press(Environment.TickCount64, recording()));
                Schedule();
                return new IntPtr(1);
            }
        }
        catch (Exception failure)
        {
            Reset();
            dispatcher.BeginInvoke(() => error($"Shortcut handling failed: {failure.Message}"));
        }
        return NativeMethods.CallNextHookEx(hook, code, message, dataPointer);
    }

    private void Dispatch(GestureAction action)
    {
        if (action == GestureAction.None)
            return;
        var originalTarget = target;
        var originalAnchor = gestureAnchor;
        dispatcher.BeginInvoke(() => command(action, originalTarget, originalAnchor));
    }

    private void Schedule()
    {
        timer.Stop();
        if (gesture.Deadline is { } deadline)
        {
            timer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, deadline - Environment.TickCount64));
            timer.Start();
        }
    }

    private ShortcutModifiers CurrentModifiers()
    {
        var result = ShortcutModifiers.None;
        foreach (var key in modifiers)
            result |= ModifierFor(key);
        return result;
    }

    private bool MatchesModifiers() => (CurrentModifiers() & ~ModifierFor(primary)) == shortcut.Modifiers;

    private static ShortcutModifiers ModifierFor(uint key) => key switch
    {
        0x10 or 0xA0 or 0xA1 => ShortcutModifiers.Shift,
        0x11 or 0xA2 or 0xA3 => ShortcutModifiers.Control,
        0x12 or 0xA4 or 0xA5 => ShortcutModifiers.Alt,
        0x5B or 0x5C => ShortcutModifiers.Windows,
        _ => ShortcutModifiers.None
    };

    private void Replay(NativeMethods.KeyboardData first, NativeMethods.KeyboardData second)
    {
        var inputs = new[] { ToInput(first), ToInput(second) };
        if (NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeMethods.Input>()) != inputs.Length)
            dispatcher.BeginInvoke(() => error("Windows blocked shortcut pass-through. Release your keys and try again."));
    }

    private static NativeMethods.Input ToInput(NativeMethods.KeyboardData data) => new()
    {
        Type = 1,
        Keyboard = new NativeMethods.KeyboardInput
        {
            VirtualKey = (ushort)data.VirtualKey,
            ScanCode = (ushort)data.ScanCode,
            Flags = data.Flags & 1,
            ExtraInfo = ReplayMarker
        }
    };

    public void Dispose()
    {
        Reset();
        if (hook != IntPtr.Zero)
            NativeMethods.UnhookWindowsHookEx(hook);
        hook = IntPtr.Zero;
    }

    private static class NativeMethods
    {
        internal delegate IntPtr HookProcedure(int code, IntPtr message, IntPtr data);
        [StructLayout(LayoutKind.Sequential)]
        internal struct KeyboardData
        {
            internal uint VirtualKey, ScanCode, Flags, Time;
            internal UIntPtr ExtraInfo;
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct KeyboardInput
        {
            internal ushort VirtualKey, ScanCode;
            internal uint Flags, Time;
            internal UIntPtr ExtraInfo;
        }
        [StructLayout(LayoutKind.Explicit, Size = 40)]
        internal struct Input
        {
            [FieldOffset(0)] internal uint Type;
            [FieldOffset(8)] internal KeyboardInput Keyboard;
        }
        [DllImport("user32.dll", SetLastError = true)]
        internal static extern IntPtr SetWindowsHookEx(int kind, HookProcedure procedure, IntPtr module, uint thread);
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")]
        internal static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        internal static extern IntPtr GetModuleHandle(string? module);
        [DllImport("user32.dll")]
        internal static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll", SetLastError = true)]
        internal static extern uint SendInput(uint count, Input[] inputs, int size);
        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool RegisterHotKey(IntPtr window, int identifier, uint modifiers, uint key);
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool UnregisterHotKey(IntPtr window, int identifier);
    }
}
