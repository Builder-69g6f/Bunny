using Bunny.Core;

namespace Bunny.Tests;

internal static class Chunk3Tests
{
    public static IEnumerable<(string Name, Func<Task> Run)> All()
    {
        yield return ("Double tap starts toggle; next press stops", () => Run(DoubleTap));
        yield return ("Hold starts at threshold and release stops", () => Run(Hold));
        yield return ("Single tap expires without recording", () => Run(SingleTap));
        yield return ("Slow taps do not become double tap", () => Run(SlowTaps));
        yield return ("Key autorepeat cannot start or stop twice", () => Run(Repeat));
        yield return ("Gesture reset cancels pending and active modes", () => Run(Reset));
        yield return ("Modifier chord yield only before hold activation", () => Run(Yield));
        yield return ("Shortcut can stop UI-started recording", () => Run(StopUiRecording));
        yield return ("Writable value field is accepted", () => Run(Writable));
        yield return ("Password, disabled, own-app and unfocused controls rejected", () => Run(UnsafeFields));
        yield return ("Read-only and unknown text controls rejected", () => Run(ReadOnly));
        yield return ("Editable document requires explicit writable text attribute", () => Run(Document));
        yield return ("Fn and debugger-reserved F12 rejected", () => Run(ReservedKeys));
        yield return ("Unavailable and read-only field rejections stay silent", () => Run(SilentRejection));
        yield return ("Only a focused eligible password field gets privacy feedback", () => Run(PasswordFeedback));
    }

    private static Task Run(Action action)
    {
        action();
        return Task.CompletedTask;
    }

    private static void Equal(GestureAction actual, GestureAction expected)
    {
        if (actual != expected)
            throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }

    private static void Check(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException("Policy assertion failed.");
    }

    private static void DoubleTap()
    {
        var gesture = new HotkeyGesture();
        Equal(gesture.Press(0, false), GestureAction.None);
        Equal(gesture.Release(50), GestureAction.None);
        Equal(gesture.Press(180, false), GestureAction.StartToggle);
        Equal(gesture.Release(220), GestureAction.None);
        Equal(gesture.Tick(1000), GestureAction.None);
        Equal(gesture.Press(1100, true), GestureAction.Stop);
        Equal(gesture.Release(1120), GestureAction.None);
        Check(gesture.Deadline is null);
    }

    private static void Hold()
    {
        var gesture = new HotkeyGesture();
        gesture.Press(100, false);
        Equal(gesture.Tick(449), GestureAction.None);
        Equal(gesture.Tick(450), GestureAction.StartHold);
        Check(gesture.Deadline is null);
        Equal(gesture.Release(800), GestureAction.Stop);
        Equal(gesture.Release(810), GestureAction.None);
    }

    private static void SingleTap()
    {
        var gesture = new HotkeyGesture();
        gesture.Press(0, false);
        gesture.Release(40);
        Equal(gesture.Tick(339), GestureAction.None);
        Check(gesture.WaitingForSecondTap);
        Equal(gesture.Tick(340), GestureAction.None);
        Check(gesture.Deadline is null && !gesture.Active);
    }

    private static void SlowTaps()
    {
        var gesture = new HotkeyGesture();
        gesture.Press(0, false);
        gesture.Release(40);
        Equal(gesture.Press(340, false), GestureAction.None);
        Check(gesture.Deadline == 690);
    }

    private static void Repeat()
    {
        var gesture = new HotkeyGesture();
        gesture.Press(0, false);
        Equal(gesture.Press(100, false), GestureAction.None);
        Check(gesture.Deadline == 350);
        Equal(gesture.Tick(350), GestureAction.StartHold);
        Equal(gesture.Press(450, true), GestureAction.None);
        Equal(gesture.Tick(500), GestureAction.None);
        Equal(gesture.Release(550), GestureAction.Stop);
    }

    private static void Reset()
    {
        var gesture = new HotkeyGesture();
        gesture.Press(0, false);
        gesture.Reset();
        Equal(gesture.Tick(500), GestureAction.None);
        Equal(gesture.Release(600), GestureAction.None);
        Check(!gesture.Active && gesture.Deadline is null);
        gesture.Press(700, false);
        gesture.Tick(1050);
        gesture.Reset();
        Equal(gesture.Release(1100), GestureAction.None);
    }

    private static void Yield()
    {
        var gesture = new HotkeyGesture();
        gesture.Press(0, false);
        Check(gesture.CanYieldToNativeChord);
        gesture.Tick(350);
        Check(!gesture.CanYieldToNativeChord);
    }

    private static void StopUiRecording()
    {
        var gesture = new HotkeyGesture();
        Equal(gesture.Press(0, true), GestureAction.Stop);
        Equal(gesture.Tick(1000), GestureAction.None);
        Equal(gesture.Release(1010), GestureAction.None);
    }

    private static EditableFieldFacts Editable => new(true, true, false, false, true, false, true, false, null);

    private static void Writable() => Check(EditableFieldPolicy.CanDictate(Editable));

    private static void UnsafeFields()
    {
        Check(!EditableFieldPolicy.CanDictate(Editable with { Password = true }));
        Check(!EditableFieldPolicy.CanDictate(Editable with { Enabled = false }));
        Check(!EditableFieldPolicy.CanDictate(Editable with { Focused = false }));
        Check(!EditableFieldPolicy.CanDictate(Editable with { OwnProcess = true }));
    }

    private static void ReadOnly()
    {
        Check(!EditableFieldPolicy.CanDictate(Editable with { ValueReadOnly = true }));
        Check(!EditableFieldPolicy.CanDictate(Editable with { HasValuePattern = false }));
        Check(!EditableFieldPolicy.CanDictate(Editable with { HasValuePattern = false, HasTextPattern = true, TextReadOnly = true }));
        Check(!EditableFieldPolicy.CanDictate(Editable with { HasValuePattern = false, HasTextPattern = true, TextReadOnly = null }));
    }

    private static void Document()
    {
        var document = Editable with { HasValuePattern = false, HasTextPattern = true, TextReadOnly = false };
        Check(EditableFieldPolicy.CanDictate(document));
        Check(!EditableFieldPolicy.CanDictate(document with { EditOrDocument = false }));
    }

    private static void ReservedKeys()
    {
        foreach (var key in new[] { "Fn", "F12" })
        {
            var rejected = false;
            try { new ShortcutSettings { Key = key }.Validate(); }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected);
        }
    }

    private static void SilentRejection()
    {
        Check(EditableFieldPolicy.RejectionMessage(FieldCheckStatus.Unavailable) is null);
        Check(EditableFieldPolicy.RejectionMessage(FieldCheckStatus.Editable) is null);
        var status = EditableFieldPolicy.Classify(Editable with { ValueReadOnly = true });
        Check(status == FieldCheckStatus.Unavailable && EditableFieldPolicy.RejectionMessage(status) is null);
    }

    private static void PasswordFeedback()
    {
        var password = Editable with { Password = true };
        var status = EditableFieldPolicy.Classify(password);
        Check(status == FieldCheckStatus.Password);
        Check(EditableFieldPolicy.RejectionMessage(status) == "For your privacy, Bunny does not work in password fields.");
        Check(EditableFieldPolicy.Classify(password with { Focused = false }) == FieldCheckStatus.Unavailable);
        Check(EditableFieldPolicy.Classify(password with { OwnProcess = true }) == FieldCheckStatus.Unavailable);
    }
}
