namespace Bunny.Core;

public enum TextDeliveryAction { InsertDirectly, CopyToClipboard, KeepSaved }

public static class TextDeliveryPolicy
{
    public static TextDeliveryAction Decide(bool sameEditableField, bool fieldChanged, bool modifiersPressed)
    {
        if (fieldChanged) return TextDeliveryAction.CopyToClipboard;
        return sameEditableField && !modifiersPressed ? TextDeliveryAction.InsertDirectly : TextDeliveryAction.KeepSaved;
    }

    public static TextDeliveryAction DecideForFocus(IntPtr originalWindow, IntPtr originalControl,
        IntPtr currentWindow, IntPtr currentControl, bool verifiedSameField, bool verifiedDifferentField, bool modifiersPressed)
    {
        var windowChanged = originalWindow != IntPtr.Zero && currentWindow != IntPtr.Zero && originalWindow != currentWindow;
        var controlChanged = originalWindow == currentWindow && originalControl != IntPtr.Zero && currentControl != IntPtr.Zero && originalControl != currentControl;
        return Decide(verifiedSameField, verifiedDifferentField || windowChanged || controlChanged, modifiersPressed);
    }

    public static string PrepareDirectText(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 60_000)
            throw new InvalidDataException("The formatted text is empty or too large to insert.");
        foreach (var character in text)
            if (char.IsControl(character) && character is not ('\r' or '\n' or '\t'))
                throw new InvalidDataException("The formatted text contains unsupported control characters. It was saved without insertion.");
        return text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Replace("\t", "    ", StringComparison.Ordinal);
    }
}
