using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using Bunny.Core;

namespace Bunny.App;

internal readonly record struct FocusAnchor(IntPtr Window, IntPtr Focus);

internal sealed record FieldCheckResult(EditableTarget? Target, FieldCheckStatus Status, FocusAnchor Anchor)
{
    public static FieldCheckResult Unavailable { get; } = new(null, FieldCheckStatus.Unavailable, default);
    public EditableTarget? ObservedField { get; init; }
}

internal sealed record EditableTarget(FocusAnchor Anchor, int ProcessId, int[] RuntimeId)
{
    public bool SameField(EditableTarget other) => Anchor == other.Anchor && ProcessId == other.ProcessId &&
        System.Linq.Enumerable.SequenceEqual(RuntimeId, other.RuntimeId);
}

internal sealed class FocusProbe : IDisposable
{
    private readonly SemaphoreSlim reader = new(1, 1);
    private readonly object cacheGate = new();
    private EditableTarget? cached;
    private int refreshing;
    private int revision;
    private int epoch;
    private volatile bool disposed;
    public event Action? Changed;

    public EditableTarget? CachedTarget
    {
        get
        {
            var target = Volatile.Read(ref cached);
            return target is not null && target.Anchor == GetAnchor() ? target : null;
        }
    }

    public async Task<FieldCheckResult> CaptureAsync(CancellationToken cancellationToken)
    {
        var operation = Task.Run(async () =>
        {
            if (!await reader.WaitAsync(TimeSpan.FromMilliseconds(100)).ConfigureAwait(false))
                return FieldCheckResult.Unavailable;
            try { return disposed ? FieldCheckResult.Unavailable : ReadFocusedTarget(); }
            finally { reader.Release(); }
        });
        return await operation.WaitAsync(TimeSpan.FromMilliseconds(800), cancellationToken).ConfigureAwait(false);
    }

    public void RequestRefresh()
    {
        Interlocked.Increment(ref revision);
        if (disposed || Interlocked.CompareExchange(ref refreshing, 1, 0) != 0)
            return;
        _ = RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        var observed = -1;
        try
        {
            do
            {
                observed = Volatile.Read(ref revision);
                var generation = Volatile.Read(ref epoch);
                var result = await CaptureAsync(CancellationToken.None).ConfigureAwait(false);
                var published = false;
                lock (cacheGate)
                {
                    if (!disposed && generation == Volatile.Read(ref epoch))
                    {
                        Volatile.Write(ref cached, result.Target);
                        published = true;
                    }
                }
                if (published) Changed?.Invoke();
            } while (!disposed && observed != Volatile.Read(ref revision));
        }
        catch (Exception)
        {
            Volatile.Write(ref cached, null);
        }
        finally
        {
            Interlocked.Exchange(ref refreshing, 0);
            if (!disposed && observed != Volatile.Read(ref revision))
                RequestRefresh();
        }
    }

    private static FieldCheckResult ReadFocusedTarget()
    {
        try
        {
            var anchor = GetAnchor();
            if (anchor.Window == IntPtr.Zero || anchor.Focus == IntPtr.Zero)
                return FieldCheckResult.Unavailable;
            var element = AutomationElement.FocusedElement;
            if (element is null)
                return FieldCheckResult.Unavailable;
            var current = element.Current;
            if (!current.IsEnabled || !current.HasKeyboardFocus || current.ProcessId == Environment.ProcessId)
                return FieldCheckResult.Unavailable;
            var observed = new EditableTarget(anchor, current.ProcessId, element.GetRuntimeId());
            if (current.IsPassword)
                return anchor == GetAnchor()
                    ? new FieldCheckResult(null, FieldCheckStatus.Password, anchor) { ObservedField = observed }
                    : FieldCheckResult.Unavailable;
            var hasValue = element.TryGetCurrentPattern(ValuePattern.Pattern, out var value);
            var hasText = element.TryGetCurrentPattern(TextPattern.Pattern, out var text);
            var readOnly = hasValue && ((ValuePattern)value).Current.IsReadOnly;
            bool? textReadOnly = null;
            if (!hasValue && hasText)
                textReadOnly = ((TextPattern)text).DocumentRange.GetAttributeValue(TextPattern.IsReadOnlyAttribute) as bool?;
            var facts = new EditableFieldFacts(current.IsEnabled, current.HasKeyboardFocus, current.IsPassword,
                false, hasValue, readOnly, current.ControlType == ControlType.Edit || current.ControlType == ControlType.Document,
                hasText, textReadOnly);
            if (anchor != GetAnchor())
                return FieldCheckResult.Unavailable;
            if (!EditableFieldPolicy.CanDictate(facts))
                return new FieldCheckResult(null, FieldCheckStatus.Unavailable, anchor) { ObservedField = observed };
            return new FieldCheckResult(observed, FieldCheckStatus.Editable, anchor) { ObservedField = observed };
        }
        catch (Exception)
        {
            return FieldCheckResult.Unavailable;
        }
    }

    public static FocusAnchor GetAnchor()
    {
        var window = NativeMethods.GetForegroundWindow();
        var thread = NativeMethods.GetWindowThreadProcessId(window, out _);
        var information = new NativeMethods.GuiThreadInfo { Size = Marshal.SizeOf<NativeMethods.GuiThreadInfo>() };
        return thread != 0 && NativeMethods.GetGUIThreadInfo(thread, ref information)
            ? new FocusAnchor(window, information.Focus) : new FocusAnchor(window, IntPtr.Zero);
    }

    public void Dispose()
    {
        lock (cacheGate)
        {
            disposed = true;
            Interlocked.Increment(ref epoch);
            Volatile.Write(ref cached, null);
        }
    }

    public void Invalidate()
    {
        lock (cacheGate)
        {
            Interlocked.Increment(ref epoch);
            Volatile.Write(ref cached, null);
        }
    }

    private static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct GuiThreadInfo
        {
            internal int Size;
            internal uint Flags;
            internal IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
            internal int Left, Top, Right, Bottom;
        }

        [DllImport("user32.dll")]
        internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        internal static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo information);
    }
}
