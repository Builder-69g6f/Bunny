using Bunny.Core;

namespace Bunny.Tests;

internal static class ClipboardDeliveryTests
{
    public static IEnumerable<(string Name, Func<Task> Run)> All()
    {
        yield return ("Same editable field uses direct insertion without clipboard fallback", () => Check(TextDeliveryPolicy.Decide(true, false, false) == TextDeliveryAction.InsertDirectly));
        yield return ("Changed field copies formatted output without insertion", () => Check(TextDeliveryPolicy.Decide(false, true, false) == TextDeliveryAction.CopyToClipboard));
        yield return ("Unknown field identity retains saved output without copying", () => Check(TextDeliveryPolicy.Decide(false, false, false) == TextDeliveryAction.KeepSaved));
        yield return ("Held modifiers in the original field do not copy output", () => Check(TextDeliveryPolicy.Decide(true, false, true) == TextDeliveryAction.KeepSaved));
        yield return ("Changed field with held modifiers copies without sending keys", () => Check(TextDeliveryPolicy.Decide(false, true, true) == TextDeliveryAction.CopyToClipboard));
        yield return ("Direct text preserves Unicode and normalizes paragraph breaks", () => Check(TextDeliveryPolicy.PrepareDirectText("Café 😀\r\n1. Item\r2. Item\n") == "Café 😀\n1. Item\n2. Item\n"));
        yield return ("Tabs cannot become focus-navigation commands", () => Check(TextDeliveryPolicy.PrepareDirectText("A\tB") == "A    B"));
        yield return ("Control commands and empty output are refused before insertion", InvalidText);
    }
    private static Task Check(bool condition)
    {
        if (!condition) throw new Exception("Unexpected direct-input or clipboard policy.");
        return Task.CompletedTask;
    }
    private static Task InvalidText()
    {
        foreach (var text in new[] { "", "   ", "text\0", "text\u001b", "text\b", new string('x', 60_001) })
        {
            try { _ = TextDeliveryPolicy.PrepareDirectText(text); }
            catch (InvalidDataException) { continue; }
            throw new Exception("Unsafe/empty direct input accepted.");
        }
        return Task.CompletedTask;
    }
}
