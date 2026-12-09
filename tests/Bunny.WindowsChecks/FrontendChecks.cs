using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bunny.App;
using Bunny.Core;

namespace Bunny.WindowsChecks;

internal static class FrontendChecks
{
    // Render isolated components using fake SettingsChecks data, never the user's desktop or keys.
    public static void RenderSettings(SettingsWindow window, string theme = "dark", double pixelScale = 1)
    {
        var sidebar = (ListBox)window.FindName("Sidebar");
        for (var index = 0; index < sidebar.Items.Count; index++)
        {
            sidebar.SelectedIndex = index;
            Render((FrameworkElement)window.Content, 1040, 720, $"{theme}-settings-{index}", pixelScale);
            if (index == 6)
            {
                var scroller = (ScrollViewer)window.FindName("SettingsScroller");
                Render((FrameworkElement)window.Content, 820, 560, $"{theme}-voice-compact", pixelScale);
                scroller.ScrollToVerticalOffset(650);
                Render((FrameworkElement)window.Content, 1040, 720, $"{theme}-voice-commands", pixelScale);
                scroller.ScrollToBottom();
                Render((FrameworkElement)window.Content, 820, 560, $"{theme}-voice-example-compact", pixelScale);
                scroller.ScrollToTop();
            }
        }
        sidebar.SelectedIndex = 4;
        foreach (var label in Descendants(window).OfType<Label>())
        {
            var ink = ((SolidColorBrush)label.Foreground).Color;
            var surface = ((SolidColorBrush)window.Background).Color;
            if ((Math.Max(Luminance(ink), Luminance(surface)) + 0.05) / (Math.Min(Luminance(ink), Luminance(surface)) + 0.05) < 4.5)
                throw new InvalidOperationException("Provider label contrast is too low.");
        }
        if (((PasswordBox)window.FindName("GeminiApiKeyInput")).ActualHeight is not (>= 30 and <= 50))
            throw new InvalidOperationException("Credential field geometry is clipped.");
        Render((FrameworkElement)window.Content, 820, 560, $"{theme}-settings-compact", pixelScale);
        sidebar.SelectedIndex = 0;
        Render((FrameworkElement)window.Content, 1600, 900, $"{theme}-settings-large", pixelScale);
    }

    public static void RenderWebsiteSettings(SettingsWindow window, string prefix, double pixelScale)
    {
        var sidebar = (ListBox)window.FindName("Sidebar");
        foreach (var index in new[] { 2, 4, 6 })
        {
            sidebar.SelectedIndex = index;
            var scroller = (ScrollViewer)window.FindName("SettingsScroller");
            scroller.ScrollToTop();
            Render((FrameworkElement)window.Content, 1040, 720, $"{prefix}-settings-{index}", pixelScale);
            if (index == 6)
            {
                scroller.ScrollToVerticalOffset(650);
                Render((FrameworkElement)window.Content, 1040, 720, $"{prefix}-voice-commands", pixelScale);
                scroller.ScrollToTop();
            }
        }
    }

    public static void CheckOverlay(string theme = "dark")
    {
        var starts = 0; var hides = 0; var settings = 0;
        var overlay = new OverlayWindow(() => starts++, () => hides++, () => settings++, () => { });
        try
        {
            // Exercise the native handle invisibly without taking focus.
            var previousForeground = GetForegroundWindow();
            var nativeHandle = new System.Windows.Interop.WindowInteropHelper(overlay).EnsureHandle();
            var cloaked = 1;
            if (DwmSetWindowAttribute(nativeHandle, 13, ref cloaked, sizeof(int)) != 0)
                throw new InvalidOperationException("Could not cloak the isolated native test window.");
            overlay.Present(SessionState.Idle, OverlayMode.Persistent, true);
            var handle = new System.Windows.Interop.WindowInteropHelper(overlay).Handle;
            if (Environment.OSVersion.Version.Build >= 19041 &&
                (!GetWindowDisplayAffinity(handle, out var affinity) || affinity != 0x11))
                throw new InvalidOperationException("Overlay capture exclusion was not applied.");
            var defaultLeft = overlay.Left;
            var defaultTop = overlay.Top;
            overlay.Left += 60;
            overlay.Top -= 40;
            overlay.Present(SessionState.Formatting, OverlayMode.Persistent, true);
            if (Math.Abs(overlay.Left - defaultLeft - 60) > 1)
                throw new InvalidOperationException("Overlay position reset during the same visible session.");
            overlay.Present(SessionState.Idle, OverlayMode.Hidden, true);
            overlay.Present(SessionState.Idle, OverlayMode.Persistent, true);
            if (Math.Abs(overlay.Left - defaultLeft) > 1 || Math.Abs(overlay.Top - defaultTop) > 1)
                throw new InvalidOperationException("Overlay did not reset to its default position on reappearance.");
            if (GetForegroundWindow() != previousForeground)
                throw new InvalidOperationException("Overlay placement stole the foreground editor's focus.");
            overlay.Present(SessionState.Idle, OverlayMode.Hidden, true);
            if (overlay.Width != 344 || overlay.Height != 82) throw new InvalidOperationException("Overlay canvas must leave room for the curved-edge hide control.");
            var logo = (BitmapSource)overlay.FindResource("BunnyLogo");
            var converted = new FormatConvertedBitmap(logo, PixelFormats.Bgra32, null, 0);
            var pixel = new byte[4];
            foreach (var point in new[] { new Point(0, 0), new Point(converted.PixelWidth - 1, 0), new Point(0, converted.PixelHeight - 1), new Point(converted.PixelWidth - 1, converted.PixelHeight - 1) })
            {
                converted.CopyPixels(new Int32Rect((int)point.X, (int)point.Y, 1, 1), pixel, 4, 0);
                if (pixel[3] != 0) throw new InvalidOperationException("Logo background is not transparent.");
            }
            foreach (var state in new[] { SessionState.Idle, SessionState.Recording, SessionState.Transcribing, SessionState.Formatting, SessionState.Delivering, SessionState.Cancelling })
            {
                overlay.Present(state, OverlayMode.Hidden, true, actualAudio: true);
                if (state == SessionState.Recording)
                {
                    var bars = ((Panel)overlay.FindName("Waveform")).Children.OfType<System.Windows.Shapes.Rectangle>().ToArray();
                    overlay.UpdateMeter(new RecordingMeter(TimeSpan.FromSeconds(8), 0.05));
                    var quiet = bars.Sum(bar => bar.Height);
                    overlay.UpdateMeter(new RecordingMeter(TimeSpan.FromSeconds(8), 0.7));
                    if (bars.Sum(bar => bar.Height) <= quiet || bars.Any(bar => bar.Height > 30))
                        throw new InvalidOperationException("Vertical waveform does not respond to microphone levels or overflows its slot.");
                    if (((TextBlock)overlay.FindName("StateText")).Text != "Listening")
                        throw new InvalidOperationException("Recording label must say Listening without an elapsed time.");
                }
                if (overlay.FindName("LevelMeter") is not null) throw new InvalidOperationException("The horizontal recording meter returned.");
                var recording = (FrameworkElement)overlay.FindName("RecordingView");
                if (recording.Visibility != (state == SessionState.Recording ? Visibility.Visible : Visibility.Collapsed)) throw new InvalidOperationException("Overlay waveform state mismatch.");
                var action = (Button)overlay.FindName("ActionButton");
                if (action.IsEnabled == (state == SessionState.Cancelling)) throw new InvalidOperationException("Overlay cancel button availability mismatch.");
                Render((FrameworkElement)overlay.Content, 344, 82, $"{theme}-overlay-{state}");
                var body = (Border)overlay.FindName("OverlayBody");
                var hide = (Button)overlay.FindName("HideButton");
                var root = (FrameworkElement)overlay.Content;
                var bodyBounds = body.TransformToAncestor(root).TransformBounds(new Rect(body.RenderSize));
                var hideBounds = hide.TransformToAncestor(root).TransformBounds(new Rect(hide.RenderSize));
                var hideCenter = new Point(hideBounds.Left + hideBounds.Width / 2, hideBounds.Top + hideBounds.Height / 2);
                var angle = 35 * Math.PI / 180;
                var expectedCenter = new Point(bodyBounds.Right - 32 + Math.Cos(angle) * 36, bodyBounds.Top + 32 - Math.Sin(angle) * 36);
                if (bodyBounds.Width != 320 || bodyBounds.Height != 64 ||
                    Rect.Intersect(bodyBounds, hideBounds).Height <= 0 || (hideCenter - expectedCenter).Length > 0.1 ||
                    hideBounds.Right > root.ActualWidth || hideBounds.Top < 0 ||
                    ((SolidColorBrush)hide.Background).Color != ((SolidColorBrush)body.Background).Color)
                    throw new InvalidOperationException("Hide control must follow the approved curved shoulder, overlap the same dark surface and remain unclipped.");
                if (state != SessionState.Recording)
                {
                    var text = (TextBlock)overlay.FindName("StateText");
                    var center = text.TransformToAncestor(body).Transform(new Point(text.ActualWidth / 2, text.ActualHeight / 2));
                    var logoButton = (Button)overlay.FindName("LogoButton");
                    var logoCenter = logoButton.TransformToAncestor(body).Transform(new Point(logoButton.ActualWidth / 2, logoButton.ActualHeight / 2));
                    var actionCenter = action.TransformToAncestor(body).Transform(new Point(action.ActualWidth / 2, action.ActualHeight / 2));
                    var leftPadding = logoCenter.X - logoButton.ActualWidth / 2;
                    var rightPadding = body.ActualWidth - actionCenter.X - action.ActualWidth / 2;
                    if (Math.Abs(leftPadding - 18) > 0.1 || Math.Abs(rightPadding - leftPadding) > 0.1)
                        throw new InvalidOperationException("Logo/play-button edge spacing regressed.");
                    if (text.TextAlignment != TextAlignment.Center || Math.Abs(center.X - (logoCenter.X + actionCenter.X) / 2) > 1)
                        throw new InvalidOperationException("Status text is not centered in the compact pill.");
                }
                if (state != SessionState.Idle)
                {
                    var glyph = (System.Windows.Shapes.Path)overlay.FindName("ActionGlyph");
                    var bounds = glyph.Data.Bounds;
                    if (Math.Abs(bounds.Width - bounds.Height) > 0.1 || Math.Abs(glyph.Data.GetArea() - bounds.Width * bounds.Height) > 0.1)
                        throw new InvalidOperationException("Busy action is not a filled square stop icon.");
                }
            }
            overlay.Present(SessionState.Idle, OverlayMode.Hidden, true);
            if (((Panel)overlay.FindName("Waveform")).Children.OfType<System.Windows.Shapes.Rectangle>().Any(bar => bar.HasAnimatedProperties))
                throw new InvalidOperationException("Waveform animation remained active while idle.");
            ((Button)overlay.FindName("ActionButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ((Button)overlay.FindName("HideButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ((Button)overlay.FindName("LogoButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (starts != 1 || hides != 1 || settings != 1) throw new InvalidOperationException("Overlay actions did not reach their existing handlers.");
        }
        finally { overlay.CloseForExit(); }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool GetWindowDisplayAffinity(IntPtr window, out uint affinity);

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }

    private static double Luminance(Color color)
    {
        static double Linear(byte value) { var v = value / 255.0; return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); }
        return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
    }

    private static void Render(FrameworkElement content, int width, int height, string name, double pixelScale = 1)
    {
        // Resize the isolated native Settings window too; otherwise its old client
        // size can override content arrangement and make compact captures crops.
        if (Window.GetWindow(content) is SettingsWindow settings)
        {
            settings.WindowState = WindowState.Normal;
            settings.Width = width;
            settings.Height = height;
            settings.UpdateLayout();
        }
        content.Measure(new Size(width, height));
        content.Arrange(new Rect(0, 0, width, height));
        content.UpdateLayout();
        // Render vector UI at the requested pixel density without changing its DIP layout.
        var bitmap = new RenderTargetBitmap((int)Math.Round(width * pixelScale), (int)Math.Round(height * pixelScale), 96 * pixelScale, 96 * pixelScale, PixelFormats.Pbgra32);
        bitmap.Render(content);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        var directory = Path.Combine(AppContext.BaseDirectory, "frontend-checks");
        Directory.CreateDirectory(directory);
        using var file = File.Create(Path.Combine(directory, name + ".png"));
        encoder.Save(file);
    }
}
