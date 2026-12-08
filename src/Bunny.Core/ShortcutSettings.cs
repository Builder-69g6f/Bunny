namespace Bunny.Core;

[Flags]
public enum ShortcutModifiers
{
    None = 0,
    Control = 1,
    Alt = 2,
    Shift = 4,
    Windows = 8
}

public sealed record ShortcutSettings
{
    public string Key { get; init; } = "RightCtrl";
    public ShortcutModifiers Modifiers { get; init; }

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Key) || Key.Length > 32 || !Key.All(char.IsLetterOrDigit))
            throw new InvalidDataException("Choose a valid shortcut key.");
        if ((Modifiers & ~(ShortcutModifiers.Control | ShortcutModifiers.Alt | ShortcutModifiers.Shift | ShortcutModifiers.Windows)) != 0)
            throw new InvalidDataException("Unsupported shortcut modifiers.");
        if (Key is "None" or "Escape" or "Fn" or "F12" || (Key is "Q" or "OemComma" && Modifiers == ShortcutModifiers.Control) ||
            (Key == "F4" && Modifiers == ShortcutModifiers.Alt) ||
            (Key == "Delete" && Modifiers == (ShortcutModifiers.Control | ShortcutModifiers.Alt)) ||
            (Key == "L" && Modifiers.HasFlag(ShortcutModifiers.Windows)))
            throw new InvalidDataException("That shortcut is reserved. Choose another key or chord.");
    }

    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(ShortcutModifiers.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(ShortcutModifiers.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(ShortcutModifiers.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(ShortcutModifiers.Windows)) parts.Add("Win");
        parts.Add(Key);
        return string.Join(" + ", parts);
    }
}
