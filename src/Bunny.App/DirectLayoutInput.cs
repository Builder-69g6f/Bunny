using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
namespace Bunny.App;

// Pre-paste fallback only. Use actual Shift+Enter for editor line breaks, rather
// than sending a Unicode LF character that browser editors can flatten.
internal static class DirectLayoutInput
{
    internal static bool Send(IntPtr field, string text)
    {
        var name = new StringBuilder(256); _ = GetClassName(field, name, name.Capacity);
        if (name.ToString().Equals("Edit", StringComparison.OrdinalIgnoreCase) || name.ToString().Contains("RichEdit", StringComparison.OrdinalIgnoreCase) || name.ToString().StartsWith("WindowsForms10.EDIT.", StringComparison.OrdinalIgnoreCase))
            return SendMessageTimeout(field, 0x00C2, new UIntPtr(1), text.Replace("\r\n", "\n").Replace("\n", "\r\n"), 2, 2000, out _) != IntPtr.Zero;
        var inputs = BuildInputs(text);
        for (var offset = 0; offset < inputs.Length;)
        {
            if (FocusProbe.GetAnchor().Focus != field) return false;
            var count = Math.Min(128, inputs.Length - offset);
            // Do not split Shift+Enter with Shift held across focus checks.
            if (inputs[offset + count - 1].Keyboard.Key == 0x0D && inputs[offset + count - 1].Keyboard.Flags == 0) count -= 2;
            var batch = inputs.Skip(offset).Take(count).ToArray();
            if (SendInput((uint)batch.Length, batch, Marshal.SizeOf<Input>()) != batch.Length)
            {
                var releases = new[] { Key(0x0D, true), Key(0x10, true) }; _ = SendInput(2, releases, Marshal.SizeOf<Input>());
                return false;
            }
            offset += count;
        }
        return true;
    }
    internal static Input[] BuildInputs(string text)
    {
        var result = new List<Input>();
        foreach (var character in text.Replace("\r\n", "\n").Replace('\r', '\n'))
        {
            if (character == '\n') result.AddRange([Key(0x10, false), Key(0x0D, false), Key(0x0D, true), Key(0x10, true)]);
            else
            {
                result.Add(new Input { Type = 1, Keyboard = new KeyboardInput { Scan = character, Flags = 4, ExtraInfo = new UIntPtr(0x42554E4E) } });
                result.Add(new Input { Type = 1, Keyboard = new KeyboardInput { Scan = character, Flags = 6, ExtraInfo = new UIntPtr(0x42554E4E) } });
            }
        }
        return result.ToArray();
    }
    private static Input Key(ushort key, bool up) => new() { Type = 1, Keyboard = new KeyboardInput { Key = key, Flags = up ? 2u : 0u, ExtraInfo = new UIntPtr(0x42554E4E) } };
    [StructLayout(LayoutKind.Sequential)] internal struct KeyboardInput { internal ushort Key, Scan; internal uint Flags, Time; internal UIntPtr ExtraInfo; }
    [StructLayout(LayoutKind.Explicit, Size = 40)] internal struct Input { [FieldOffset(0)] internal uint Type; [FieldOffset(8)] internal KeyboardInput Keyboard; }
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder name, int maximum);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, UIntPtr word, string data, uint flags, uint timeout, out UIntPtr result);
}
