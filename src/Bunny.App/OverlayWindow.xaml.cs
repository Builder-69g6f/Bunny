using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Linq;
using Bunny.Core;

namespace Bunny.App;

public partial class OverlayWindow : Window
{
    private readonly Action action;
    private readonly Action hide;
    private readonly Action settings;
    private readonly Action quit;
    private OverlayShortcuts? shortcuts;
    private bool allowClose;
    private bool liveRecording;
    private RecordingMeter? latestMeter;

    public OverlayWindow(Action action, Action hide, Action settings, Action quit)
    {
        ThemeResources.EnsureInitialized();
        InitializeComponent();
        this.action = action;
        this.hide = hide;
        this.settings = settings;
        this.quit = quit;
        SourceInitialized += ConfigureNativeWindow;
        DpiChanged += (_, _) => UpdateOverlayShape();
        OverlayBody.MouseLeftButtonDown += BeginOverlayDrag;
        OverlayBody.MouseMove += MoveOverlayDrag;
        OverlayBody.MouseLeftButtonUp += (_, _) => EndOverlayDrag();
        OverlayBody.LostMouseCapture += (_, _) => dragging = false;
        IsVisibleChanged += (_, _) => { if (!IsVisible) EndOverlayDrag(); };
        Closing += OnClosing;
    }

    public void Present(SessionState state, OverlayMode mode, bool enabled, string? recordingHint = null, bool actualAudio = false, string? processingHint = null)
    {
        var nextLive = actualAudio && state == SessionState.Recording;
        if (nextLive != liveRecording)
            latestMeter = null;
        liveRecording = nextLive;
        StateText.Text = state switch
        {
            SessionState.Idle => "Bunny is ready",
            SessionState.Recording => "Listening",
            SessionState.Transcribing => actualAudio ? "Transcribing…" : "Transcribing · demo",
            SessionState.Formatting => actualAudio ? "Formatting…" : "Formatting · demo",
            SessionState.Delivering => actualAudio ? "Inserting…" : "Finishing · demo",
            _ => "Cancelling…"
        };
        ModeText.Text = mode == OverlayMode.Persistent ? "Double-tap mode · stays visible" : "Hold mode · hides when done";
        if (recordingHint is not null)
            ModeText.Text = recordingHint;
        if (liveRecording)
            StateText.Text = "Listening";
        else if (actualAudio && state is SessionState.Transcribing or SessionState.Formatting)
            ModeText.Text = processingHint ?? (state == SessionState.Transcribing ? "Cloudflare · Whisper Turbo" : "Groq · Qwen");
        var recording = state == SessionState.Recording;
        RecordingView.Visibility = recording ? Visibility.Visible : Visibility.Collapsed;
        StateText.Visibility = recording ? Visibility.Collapsed : Visibility.Visible;
        ActionGlyph.Data = (Geometry)FindResource(state == SessionState.Idle ? "PlayGeometry" : "StopGeometry");
        if (!liveRecording) UpdateWaveform(0);
        ActionButton.ToolTip = state == SessionState.Idle ? "Start dictation" : "Cancel session";
        ActionButton.IsEnabled = enabled && state != SessionState.Cancelling;
        if (mode == OverlayMode.Hidden)
        {
            Hide();
            return;
        }
        if (!IsVisible)
        {
            var area = SystemParameters.WorkArea;
            Left = area.Left + (area.Width - Width) / 2;
            Top = area.Bottom - Height - 24;
            Show();
            _ = NativeMethods.SetWindowDisplayAffinity(new WindowInteropHelper(this).Handle, 0x11);
        }
    }

    public void CloseForExit()
    {
        EndOverlayDrag();
        shortcuts?.Dispose();
        shortcuts = null;
        allowClose = true;
        Close();
    }

    public void UpdateMeter(RecordingMeter meter)
    {
        if (!liveRecording)
            return;
        latestMeter = meter;
        StateText.Text = "Listening";
        UpdateWaveform(meter.Peak);
    }

    private void UpdateWaveform(double peak)
    {
        // Short transitions start only from actual meter events while visible.
        // Clearing clocks when recording ends keeps hidden/idle overlays quiet.
        var index = 0;
        foreach (var bar in Waveform.Children.OfType<System.Windows.Shapes.Rectangle>())
        {
            var envelope = 1 - Math.Abs(index - 7) / 14.0;
            var variation = 0.25 + 0.75 * Math.Abs(Math.Sin(index * 1.3 + (latestMeter?.Duration.TotalSeconds ?? 0) * 12));
            var amplitude = peak > 0.005 ? Math.Min(1, 1.7 * Math.Sqrt(Math.Clamp(peak, 0, 1))) : 0;
            var height = 3 + amplitude * 26 * envelope * variation;
            var previous = bar.Height;
            bar.BeginAnimation(HeightProperty, null);
            bar.Height = height;
            if (liveRecording && IsVisible && Math.Abs(previous - height) > 0.1)
                bar.BeginAnimation(HeightProperty, new DoubleAnimation(previous, height, TimeSpan.FromMilliseconds(90))
                { FillBehavior = FillBehavior.Stop, EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut } });
            index++;
        }
    }

    private bool dragging;
    private NativeMethods.ScreenPoint dragStart;
    private NativeMethods.WindowBounds dragBounds;

    private void BeginOverlayDrag(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ChangedButton != System.Windows.Input.MouseButton.Left) return;
        for (DependencyObject? node = e.OriginalSource as DependencyObject; node is not null;)
        {
            if (node is System.Windows.Controls.Primitives.ButtonBase) return;
            node = node is FrameworkContentElement content ? content.Parent : VisualTreeHelper.GetParent(node);
        }
        var handle = new WindowInteropHelper(this).Handle;
        if (!NativeMethods.GetCursorPos(out dragStart) || !NativeMethods.GetWindowRect(handle, out dragBounds) || !OverlayBody.CaptureMouse()) return;
        dragging = true;
        e.Handled = true;
    }

    private void MoveOverlayDrag(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!dragging) return;
        if (e.LeftButton != System.Windows.Input.MouseButtonState.Pressed) { EndOverlayDrag(); return; }
        if (!NativeMethods.GetCursorPos(out var point)) return;
        var area = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(point.X, point.Y)).WorkingArea;
        var width = dragBounds.Right - dragBounds.Left;
        var height = dragBounds.Bottom - dragBounds.Top;
        var left = Math.Clamp(dragBounds.Left + point.X - dragStart.X, area.Left, Math.Max(area.Left, area.Right - width));
        var top = Math.Clamp(dragBounds.Top + point.Y - dragStart.Y, area.Top, Math.Max(area.Top, area.Bottom - height));
        // Screen pixels avoid accumulating DPI rounding errors. Preserve editor focus and topmost order.
        _ = NativeMethods.SetWindowPos(new WindowInteropHelper(this).Handle, IntPtr.Zero, left, top, 0, 0, 0x0015);
        e.Handled = true;
    }

    private void EndOverlayDrag()
    {
        dragging = false;
        if (OverlayBody.IsMouseCaptured) OverlayBody.ReleaseMouseCapture();
    }

    private void UpdateOverlayShape()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        int X(double value) => (int)Math.Round(value * dpi.DpiScaleX);
        int Y(double value) => (int)Math.Round(value * dpi.DpiScaleY);
        var left = (Width - OverlayBody.Width) / 2;
        var top = Height - OverlayBody.Height;
        var body = NativeMethods.CreateRoundRectRgn(X(left), Y(top), X(left + OverlayBody.Width) + 1, Y(top + OverlayBody.Height) + 1, X(60), Y(60));
        var buttonLeft = Width - HideButton.Margin.Right - HideButton.Width;
        var buttonTop = HideButton.Margin.Top;
        var button = NativeMethods.CreateEllipticRgn(X(buttonLeft), Y(buttonTop), X(buttonLeft + HideButton.Width) + 1, Y(buttonTop + HideButton.Height) + 1);
        if (body == IntPtr.Zero || button == IntPtr.Zero)
        {
            if (body != IntPtr.Zero) NativeMethods.DeleteObject(body);
            if (button != IntPtr.Zero) NativeMethods.DeleteObject(button);
            return;
        }
        try
        {
            if (NativeMethods.CombineRgn(body, body, button, 2) == 0 || NativeMethods.SetWindowRgn(handle, body, true) == 0) return;
            body = IntPtr.Zero;
        }
        finally
        {
            if (body != IntPtr.Zero) NativeMethods.DeleteObject(body);
            NativeMethods.DeleteObject(button);
        }
    }

    private void ConfigureNativeWindow(object? sender, EventArgs arguments)
    {
        var helper = new WindowInteropHelper(this);
        // A native shaped, non-layered window supports capture exclusion without a rectangular backdrop.
        UpdateOverlayShape();
        _ = NativeMethods.SetWindowDisplayAffinity(helper.Handle, 0x11);
        var style = NativeMethods.GetWindowLongPtr(helper.Handle, NativeMethods.ExtendedStyleIndex).ToInt64();
        NativeMethods.SetWindowLongPtr(helper.Handle, NativeMethods.ExtendedStyleIndex,
            new IntPtr(style | NativeMethods.NoActivateStyle | NativeMethods.ToolWindowStyle));
        var source = HwndSource.FromHwnd(helper.Handle);
        source?.AddHook(WindowMessage);
        if (source is not null)
            shortcuts = new OverlayShortcuts(source, hide, quit);
    }

    public string? EnableOverlayShortcuts(bool enabled) => shortcuts?.SetEnabled(enabled);

    private static IntPtr WindowMessage(IntPtr window, int message, IntPtr word, IntPtr data, ref bool handled)
    {
        if (message == NativeMethods.MouseActivateMessage)
        {
            handled = true;
            return new IntPtr(NativeMethods.DoNotActivate);
        }
        return IntPtr.Zero;
    }

    private void OnClosing(object? sender, CancelEventArgs arguments)
    {
        if (allowClose)
            return;
        arguments.Cancel = true;
        hide();
    }

    private void ActionClicked(object sender, RoutedEventArgs arguments) => action();
    private void HideClicked(object sender, RoutedEventArgs arguments) => hide();
    private void SettingsClicked(object sender, RoutedEventArgs arguments) => settings();

    private static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct ScreenPoint { internal int X, Y; }
        [StructLayout(LayoutKind.Sequential)]
        internal struct WindowBounds { internal int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetCursorPos(out ScreenPoint point);
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetWindowRect(IntPtr window, out WindowBounds bounds);
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetWindowDisplayAffinity(IntPtr window, uint affinity);

        [DllImport("gdi32.dll")]
        internal static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int ellipseWidth, int ellipseHeight);
        [DllImport("gdi32.dll")]
        internal static extern IntPtr CreateEllipticRgn(int left, int top, int right, int bottom);
        [DllImport("gdi32.dll")]
        internal static extern int CombineRgn(IntPtr destination, IntPtr first, IntPtr second, int mode);
        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DeleteObject(IntPtr value);
        [DllImport("user32.dll")]
        internal static extern int SetWindowRgn(IntPtr window, IntPtr region, [MarshalAs(UnmanagedType.Bool)] bool redraw);

        internal const int ExtendedStyleIndex = -20;
        internal const long NoActivateStyle = 0x08000000;
        internal const long ToolWindowStyle = 0x00000080;
        internal const int MouseActivateMessage = 0x0021;
        internal const int DoNotActivate = 3;

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        internal static extern IntPtr GetWindowLongPtr(IntPtr window, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        internal static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);
    }
}
