using System.Threading;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using Bunny.Core;
namespace Bunny.App;

internal sealed class TextDelivery(FocusProbe focus, EditableTarget target,
    Func<CancellationToken, Task<FieldCheckResult>>? capture = null,
    Func<FocusAnchor>? anchorReader = null, Func<bool>? modifiersReader = null) : ITextDelivery
{
    public async Task<DeliveryResult> DeliverAsync(string text, SessionContext context)
    {
        context.CancellationToken.ThrowIfCancellationRequested();
        var prepared = TextDeliveryPolicy.PrepareDirectText(text);
        FieldCheckResult? check = null;
        try { check = await (capture?.Invoke(context.CancellationToken) ?? focus.CaptureAsync(context.CancellationToken)).ConfigureAwait(false); }
        catch (TimeoutException) { }
        var same = check?.Target is { } current && target.SameField(current);
        var changed = check?.ObservedField is { } observed && !target.SameField(observed);
        return await Application.Current.Dispatcher.InvokeAsync(async () =>
        {
            var anchor = ReadAnchor();
            var action = TextDeliveryPolicy.DecideForFocus(target.Anchor.Window, target.Anchor.Focus, anchor.Window, anchor.Focus,
                same && anchor == target.Anchor, changed && check?.ObservedField?.Anchor == anchor, ReadModifiers());
            if (action != TextDeliveryAction.InsertDirectly)
            {
                DeliveryResult? result = null;
                if (!context.TryComplete(() =>
                {
                    if (action == TextDeliveryAction.CopyToClipboard)
                    {
                        result = CopyOutputToClipboard(prepared);
                    }
                    else result = Saved("The original field could not be verified or a modifier key is held. Output is saved; the clipboard was left unchanged.");
                })) throw new OperationCanceledException(context.CancellationToken);
                return result!;
            }
            TemporaryClipboard? lease = null;
            var sent = false; var read = false; var phase = "snapshot"; var direct = false; var cleanup = ClipboardRestore.Restored; string? failure = null;
            DeliveryResult? lateDelivery = null; var copyAfterCleanup = false;
            try
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                lease = new TemporaryClipboard(prepared);
                if (!context.TryComplete(() =>
                {
                    if (NativeFocusChanged()) { lateDelivery = CopyOutputToClipboard(prepared); return; }
                    if (ReadAnchor() != target.Anchor || ReadModifiers()) { failure = "The original field could not be verified or keys are held before pasting."; return; }
                    phase = "publish"; lease.Publish();
                    if (NativeFocusChanged()) { copyAfterCleanup = true; return; }
                    if (ReadAnchor() != target.Anchor || ReadModifiers() || !lease.IsCurrent) { failure = "Focus or clipboard changed before pasting."; return; }
                    lease.Arm();
                    phase = "paste"; sent = DispatchPaste(target.Anchor.Focus);
                    if (!sent) failure = "Windows did not confirm that the paste command was dispatched.";
                })) throw new OperationCanceledException(context.CancellationToken);
                if (sent) read = await lease.WaitForReadAsync();
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception error) when (error is ExternalException or IOException or OutOfMemoryException)
            {
                // Retry delivery only when no paste was dispatched and clipboard was
                // never published. A possibly delivered paste must never be duplicated.
                failure = "Clipboard delivery failed during " + phase + " (" + error.GetType().Name + ", " + error.HResult.ToString("X8") + ").";
                if (phase == "snapshot")
                {
                    if (!context.TryComplete(() =>
                    {
                        if (NativeFocusChanged()) { lateDelivery = CopyOutputToClipboard(prepared); return; }
                        if (ReadAnchor() != target.Anchor || ReadModifiers()) return;
                        direct = DirectLayoutInput.Send(target.Anchor.Focus, prepared);
                    })) throw new OperationCanceledException(context.CancellationToken);
                }
            }
            finally
            {
                if (lease is not null)
                {
                    try { cleanup = await lease.RestoreAsync(); }
                    catch (Exception error) when (error is ExternalException or IOException or OutOfMemoryException) { cleanup = ClipboardRestore.Busy; }
                    lease.Dispose();
                }
            }
            if (lateDelivery is not null) return lateDelivery;
            if (copyAfterCleanup && cleanup == ClipboardRestore.Restored) return CopyOutputToClipboard(prepared);
            if (direct) return new DeliveryResult(true, "Clipboard preservation unavailable; layout-preserving direct input dispatched. Clipboard unchanged.")
                { Copied = false, Method = "direct-layout-fallback", ClipboardCleanup = "Unchanged" };
            var description = lease is null ? "The clipboard was left unchanged." : cleanup == ClipboardRestore.Restored ? "The previous clipboard was restored."
                : cleanup == ClipboardRestore.NewerContentKept ? "Newer clipboard content was preserved."
                : "Clipboard cleanup failed because it was unavailable. Check the clipboard before using it.";
            return new DeliveryResult(sent && read, failure is not null ? failure + " " + description
                : read ? "Paste dispatched and clipboard read acknowledged. " + description
                : "Paste could not be confirmed; no second insertion was attempted. Output remains saved. " + description)
            { Copied = false, Method = "temporary-clipboard-paste", ClipboardCleanup = cleanup.ToString() };
        }, DispatcherPriority.Send, context.CancellationToken).Task.Unwrap();
    }
    private FocusAnchor ReadAnchor() => anchorReader?.Invoke() ?? FocusProbe.GetAnchor();
    private bool ReadModifiers() => modifiersReader?.Invoke() ?? ModifiersPressed();
    private bool NativeFocusChanged()
    {
        var current = ReadAnchor();
        return TextDeliveryPolicy.DecideForFocus(target.Anchor.Window,target.Anchor.Focus,current.Window,current.Focus,false,false,false)
            == TextDeliveryAction.CopyToClipboard;
    }
    internal static DeliveryResult CopyOutputToClipboard(string text)
    {
        try
        {
            Clipboard.SetDataObject(text.Replace("\r\n","\n").Replace("\n","\r\n"),true);
            return new(false,"The focused field changed. Formatted text was copied to the clipboard.") { Copied=true, Method="clipboard-fallback" };
        }
        catch (ExternalException) { return Saved("The clipboard is unavailable. Output remains saved in the session."); }
    }
    private static DeliveryResult Saved(string reason) => new(false, reason) { Copied = false, Method = "saved-only" };
    private static bool DispatchPaste(IntPtr field)
    {
        var name = new System.Text.StringBuilder(256); _ = GetClassName(field, name, name.Capacity);
        if (name.ToString().Equals("Edit", StringComparison.OrdinalIgnoreCase) || name.ToString().Contains("RichEdit", StringComparison.OrdinalIgnoreCase) || name.ToString().StartsWith("WindowsForms10.EDIT.", StringComparison.OrdinalIgnoreCase) || name.ToString().StartsWith("RICHEDIT", StringComparison.OrdinalIgnoreCase))
            return SendMessageTimeout(field, 0x0302, UIntPtr.Zero, IntPtr.Zero, 2, 2000, out _) != IntPtr.Zero;
        var inputs = new[] { Key(0x11, false), Key(0x56, false), Key(0x56, true), Key(0x11, true) };
        var accepted = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());
        if (accepted != inputs.Length)
        {
            // Release injected keys on a partial SendInput failure; never retry Ctrl+V.
            var releases = new[] { Key(0x56, true), Key(0x11, true) }; _ = SendInput(2, releases, Marshal.SizeOf<Input>());
        }
        return accepted == inputs.Length;
    }
    private static bool ModifiersPressed()
    { foreach (var key in new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }) if ((GetAsyncKeyState(key) & 0x8000) != 0) return true; return false; }
    private static Input Key(ushort key, bool up) => new() { Type = 1, Keyboard = new KeyboardInput { Key = key, Flags = up ? 2u : 0u, ExtraInfo = new UIntPtr(0x42554E4E) } };
    [StructLayout(LayoutKind.Sequential)] private struct KeyboardInput { internal ushort Key, Scan; internal uint Flags, Time; internal UIntPtr ExtraInfo; }
    [StructLayout(LayoutKind.Explicit, Size = 40)] private struct Input { [FieldOffset(0)] internal uint Type; [FieldOffset(8)] internal KeyboardInput Keyboard; }
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, System.Text.StringBuilder name, int maximum);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, UIntPtr word, IntPtr data, uint flags, uint timeout, out UIntPtr result);
}
