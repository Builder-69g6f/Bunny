using Bunny.App;
namespace Bunny.WindowsChecks;
internal static class SettingsShortcutChecks
{
    internal static void Run()
    {
        void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        foreach (var keys in new uint[][] { [0xA2, 0x42, 0xBC], [0xA3, 0x42, 0xBC], [0x42, 0xA2, 0xBC], [0xA2, 0xBC, 0x42], [0xBC, 0x42, 0xA2] })
        {
            var state = new SettingsChordState(); var count = 0;
            foreach (var key in keys) if (state.Update(key,true).Fire) count++;
            Check(count == 1, "Three-key chord did not fire exactly once.");
            Check(!state.Update(keys[2],true).Fire, "Held-key repeat reopened Settings.");
            Check(state.Update(0xBC,false).Consume, "Comma release leaked after the chord.");
            Check(state.Update(0xBC,true).Fire, "Chord did not re-arm after release.");
        }
        var plain = new SettingsChordState(); plain.Update(0xA2,true);
        Check(!plain.Update(0xBC,true).Fire, "Old Ctrl+comma still triggered.");
        Check(!plain.Update(0xBC,false).Consume, "Old Ctrl+comma was swallowed.");
        Check(!plain.Update(0x42,true).Fire, "Ctrl+B alone triggered Settings.");
        foreach (var extra in new uint[] { 0xA0, 0xA4, 0x5B })
        {
            var modified = new SettingsChordState(); modified.Update(0xA2,true); modified.Update(extra,true); modified.Update(0x42,true);
            Check(!modified.Update(0xBC,true).Fire, "Extra modifier incorrectly triggered Settings.");
        }
        var settingsHandle = new IntPtr(123);
        Check(SettingsWindowActivation.ShouldHide(true, System.Windows.WindowState.Normal, settingsHandle, settingsHandle), "Foreground Settings must hide.");
        Check(SettingsWindowActivation.ShouldHide(true, System.Windows.WindowState.Maximized, settingsHandle, settingsHandle), "Foreground maximized Settings must hide.");
        Check(!SettingsWindowActivation.ShouldHide(true, System.Windows.WindowState.Normal, settingsHandle, new IntPtr(456)), "Background Settings must come forward, not hide.");
        Check(!SettingsWindowActivation.ShouldHide(true, System.Windows.WindowState.Minimized, settingsHandle, settingsHandle), "Minimized Settings must restore.");
        Check(!SettingsWindowActivation.ShouldHide(false, System.Windows.WindowState.Normal, settingsHandle, settingsHandle), "Hidden Settings must open.");
        Check(!SettingsWindowActivation.ShouldHide(true, System.Windows.WindowState.Normal, IntPtr.Zero, IntPtr.Zero), "Unavailable handles must not hide Settings.");
        Check(GlobalHotkey.Validate(new Bunny.Core.ShortcutSettings { Key = "RightAlt" }) == 0xA5, "Right Alt did not map to Windows VK_RMENU.");
        using var native = new GlobalSettingsChord(_ => { });
        Console.WriteLine("PASS Global Settings hook installs and disposes; Ctrl+B+comma left/right Control, press order, repeat suppression and release/re-arm; Ctrl+comma alone disabled; extra modifiers rejected. Foreground-only hide; background/hidden/minimized Settings bring forward. No desktop keystrokes injected.");
    }
}
