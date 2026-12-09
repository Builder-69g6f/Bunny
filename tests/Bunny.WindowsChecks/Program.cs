using System.Windows;
using Bunny.App;
using Bunny.Core;

namespace Bunny.WindowsChecks;

internal static class Program
{
    [STAThread]
    private static int Main(string[] arguments)
    {
        var result = 1;
        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        application.Startup += async (_, _) =>
        {
            try
            {
                if (arguments.Contains("--documentation-screenshots"))
                { await DocumentationScreenshots.RunAsync(); await DocumentationScreenshots.RunAsync(AppTheme.Light); result = 0; return; }
                if (arguments.Contains("--settings-shortcut-smoke"))
                { SettingsShortcutChecks.Run(); result = 0; return; }
                if (arguments.Contains("--clipboard-smoke"))
                { await ClipboardChecks.RunAsync(arguments.SkipWhile(a => a != "--clipboard-smoke").Skip(1).ToArray()); result = 0; return; }
                if (arguments.Contains("--settings-smoke"))
                {
                    await SettingsChecks.RunAsync();
                    result = 0;
                    return;
                }
                if (arguments.Contains("--resources"))
                {
                    await ResourceChecks.RunAsync(arguments);
                    result = 0;
                    return;
                }
                Console.WriteLine("Focus a disposable editable test field within 8 seconds. The check inserts known test text without any microphone or cloud request.");
                await Task.Delay(8000);
                using var probe = new FocusProbe();
                var captured = (await probe.CaptureAsync(CancellationToken.None)).Target
                    ?? throw new InvalidOperationException("No supported test field focused.");
                Console.WriteLine("Target captured; delivery in 20 seconds. Switch fields now to check clipboard fallback without insertion.");
                var delivery = new TextDelivery(probe, captured);
                var pipeline = new DeliveryPipeline(delivery);
                var clipboardSequence = GetClipboardSequenceNumber();
                await new SessionCoordinator().RunAsync(pipeline);
                Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
                {
                    Delivery = pipeline.Result,
                    ClipboardUpdated = clipboardSequence != GetClipboardSequenceNumber()
                }));
                result = 0;
            }
            catch (Exception error) { Console.WriteLine($"Check failed: {error.Message}"); }
            finally { application.Shutdown(); }
        };
        application.Run();
        return result;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();

    private sealed class DeliveryPipeline(ITextDelivery delivery) : ISessionPipeline
    {
        public DeliveryResult? Result { get; private set; }
        public Task RecordAsync(SessionContext context) => Task.CompletedTask;
        public Task TranscribeAsync(SessionContext context) => Task.CompletedTask;
        public Task FormatAsync(SessionContext context) => Task.Delay(20000, context.CancellationToken);
        public void Deliver(SessionContext context) => throw new NotSupportedException();
        public async Task DeliverAsync(SessionContext context) => Result = await delivery.DeliverAsync("Bunny insertion check: 123.\n1. First item.\n2. Second item.", context);
        public Task CleanupCancelledAsync(SessionContext context) => Task.CompletedTask;
    }
}
