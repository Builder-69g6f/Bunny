using System.Drawing;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using Bunny.Core;
using Bunny.Infrastructure;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Bunny.App;

public sealed class ShellController : IDisposable
{
    private readonly SettingsStore store;
    private readonly WindowsCredentialStore credentialStore;

    private readonly StartupRegistration startup;
    private readonly LifecycleGate lifecycle = new();
    private readonly SemaphoreSlim powerTransitions = new(1, 1);
    private string startupStatus = "";
    private ProductionRouter? activeRouting;
    private readonly GitHubUpdates updates;
    private readonly System.Windows.Threading.DispatcherTimer maintenance = new() { Interval = TimeSpan.FromMinutes(1) };
    private AvailableUpdate? availableUpdate;
    private bool maintenanceBusy;
    private bool updateBusy;
    private bool updateApplying;
    private string updateStatus = "Bunny checks for stable GitHub updates daily.";
    private readonly CancellationTokenSource lifetime = new();
    private readonly System.Net.Http.HttpClient http = new(new System.Net.Http.HttpClientHandler { AllowAutoRedirect = false })
    { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
    private string? deliveryMessage;
    private readonly Action exit;
    private readonly SessionCoordinator coordinator;
    private readonly OverlayPresentation presentation = new();
    private readonly OverlayWindow overlay;
    private readonly Forms.NotifyIcon tray;
    private readonly Forms.ContextMenuStrip menu;
    private readonly Forms.ToolStripMenuItem cancelItem;
    private readonly Icon brandIcon;
    private readonly FocusProbe focus = new();
    private GlobalHotkey? hotkey;
    private bool personalShortcutConflict;
    private readonly GlobalSettingsChord settingsChord;
    private AudioSessionPipeline? interactive;
    private readonly IAudioRecorder recorder = new MicrophoneRecorder();
    private string? latestSessionPath;
    private CancellationTokenSource? pendingStart;
    private EditableTarget? activeTarget;
    private AppSettings settings;
    private SettingsWindow? settingsWindow;
    private bool quitting;
    private bool hiding;
    private bool cancelling;
    private bool sessionRunning;
    private bool disposed;

    public ShellController(SettingsStore store, AppSettings settings, Action exit)
    {
        this.store = store;
        credentialStore = new WindowsCredentialStore(Path.Combine(Path.GetDirectoryName(store.FilePath)!, "credentials.dpapi"));
        updates = new GitHubUpdates(http, Path.Combine(Path.GetDirectoryName(store.FilePath)!, "update-last-check.txt"));
        startup = new StartupRegistration(new WindowsStartupValueStore(), StartupRegistration.BuildCommand(
            Environment.ProcessPath ?? throw new IOException("Bunny executable path is unavailable."), typeof(ShellController).Assembly.Location));
        this.settings = settings;
        availableUpdate = updates.Cached(typeof(ShellController).Assembly.GetName().Version!);
        if (availableUpdate is not null) updateStatus = $"Bunny {availableUpdate.Version.ToString(3)} is ready to install.";
        var updateFailure = Path.Combine(ProductionIdentity.DataRoot, "update-install-error.txt");
        if (File.Exists(updateFailure)) updateStatus = "The previous update was cancelled or failed. Your data was kept. Try again in About.";
        ThemeResources.Apply(settings.Theme);
        this.exit = exit;
        settingsChord = new GlobalSettingsChord(ToggleSettingsFromShortcut, () => !PersonalRunning() || SettingsHasFocus());
        coordinator = new SessionCoordinator(new Progress<SessionSnapshot>(_ => Render()));
        overlay = new OverlayWindow(() => RunCommand(OverlayActionAsync), () => RunCommand(HideAsync),
            OpenSettings, () => RunCommand(QuitAsync));
        menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Show Bunny", null, (_, _) => ShowPersistent());
        menu.Items.Add("Settings…", null, (_, _) => OpenSettings());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Enable dictation shortcuts", null, (_, _) => TryEnableHotkeys());
        cancelItem = new Forms.ToolStripMenuItem("Cancel session and hide", null, (_, _) => RunCommand(HideAsync));
        menu.Items.Add(cancelItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Quit Bunny", null, (_, _) => RunCommand(QuitAsync));
        using (var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Bunny.App;component/Assets/bunny.ico"))?.Stream
            ?? throw new IOException("Bunny icon is missing."))
            brandIcon = new Icon(stream, 32, 32);
        tray = new Forms.NotifyIcon
        {
            Icon = brandIcon,
            Text = "Bunny",
            ContextMenuStrip = menu,
            Visible = true
        };
        tray.DoubleClick += (_, _) => OpenSettings();
        focus.Changed += () => Application.Current.Dispatcher.BeginInvoke((Action)Render);
        SystemEvents.PowerModeChanged += PowerModeChanged;
        SystemEvents.SessionSwitch += SessionSwitched;
        if (!MachineInstalled()) startup.Apply(settings.LaunchAtSignIn);
        RefreshStartupStatus();
        TryEnableHotkeys();
        maintenance.Tick += (_, _) => RunCommand(MaintainAsync);
        maintenance.Start();
        RunCommand(MaintainAsync);
        Render();
    }

    private void ShowPersistent()
    {
        if (quitting || hiding || cancelling || !lifecycle.IsReady)
            return;
        presentation.ShowPersistent();
        Render();
    }

    private void ToggleSettingsFromShortcut(IntPtr foregroundAtPress)
    {
        if (settingsWindow is { } window && SettingsWindowActivation.ShouldHide(window.IsVisible,
            window.WindowState, new WindowInteropHelper(window).Handle, foregroundAtPress)) window.Close();
        else OpenSettings();
    }

    public void OpenSettings()
    {
        if (quitting || !lifecycle.IsReady)
            return;
        pendingStart?.Cancel();
        hotkey?.Reset();
        if (settingsWindow is null)
        {
            settingsWindow = new SettingsWindow(settings, store.FilePath, SaveSettings,
                () => RunCommand(QuitAsync), MicrophoneRecorder.ListDevicesAsync,
                credentialStore);
            settingsWindow.CheckUpdatesRequested += () => RunCommand(() => CheckUpdatesAsync(true));
            settingsWindow.InstallUpdateRequested += () => RunCommand(InstallUpdateAsync);
            settingsWindow.Activated += (_, _) => Render();
            settingsWindow.Deactivated += (_, _) => Render();
        }
        if (!settingsWindow.IsVisible)
            settingsWindow.LoadPreferences(settings);
        settingsWindow.ShowSessionState(coordinator.Snapshot.State, quitting || hiding || cancelling || sessionRunning);
        settingsWindow.ShowLatestSession(latestSessionPath);
        settingsWindow.ShowStartupStatus(startupStatus);
        settingsWindow.ShowUpdate(updateStatus, availableUpdate is not null, updateBusy);
        settingsWindow.PrepareToOpen();
        SettingsWindowActivation.BringForward(settingsWindow);
    }

    private void SaveSettings(AppSettings updated)
    {
        if (sessionRunning || pendingStart is not null || !lifecycle.IsReady)
            throw new InvalidOperationException("Finish or cancel the current session before saving preferences.");
        GlobalHotkey.ValidateAvailability(updated.Shortcut);
        hotkey?.ValidateUpdate(updated.Shortcut);
        var blockedByPersonal = PersonalShortcutOwnership.Conflicts(PersonalRunning(),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Bunny", "settings.json"), updated.Shortcut);
        var replacement = hotkey is null && !blockedByPersonal ? CreateHotkey(updated.Shortcut) : null;
        string? previousStartup = null;
        var startupRead = false;
        try
        {
            previousStartup = startup.Read();
            startupRead = true;
            if (!MachineInstalled()) startup.Apply(updated.LaunchAtSignIn);
            store.Save(updated);
        }
        catch
        {
            replacement?.Dispose();
            if (startupRead)
            {
                try { startup.Restore(previousStartup); }
                catch { throw new IOException("Preferences could not be saved and Windows startup could not be restored. Check Bunny's startup setting before signing out."); }
            }
            throw;
        }
        if (replacement is not null)
            hotkey = replacement;
        else
            hotkey?.Update(updated.Shortcut);
        settings = updated;
        personalShortcutConflict = blockedByPersonal;
        if (blockedByPersonal) { hotkey?.Dispose(); hotkey = null; }
        ThemeResources.Apply(updated.Theme);
        RefreshStartupStatus();
        settingsWindow?.ShowStartupStatus(startupStatus);
    }

    private Task OverlayActionAsync()
    {
        if (coordinator.Snapshot.State == SessionState.Recording && interactive is not null) { interactive.Finish(); return Task.CompletedTask; }
        return coordinator.Snapshot.State == SessionState.Idle ? StartDictationAsync(OverlayMode.Persistent, null) : CancelAsync();
    }

    private async Task CancelAsync()
    {
        if (cancelling)
            return;
        cancelling = true;
        pendingStart?.Cancel();
        hotkey?.Reset();
        try
        {
            await coordinator.CancelAsync();
            presentation.Complete();
        }
        finally
        {
            cancelling = false;
            Render();
        }
    }

    private async Task HideAsync()
    {
        if (disposed)
            return;
        hiding = true;
        pendingStart?.Cancel();
        hotkey?.Reset();
        presentation.Hide();
        Render();
        try
        {
            await coordinator.CancelAsync();
        }
        finally
        {
            hiding = false;
            Render();
        }
    }

    public Task RequestExitAsync() => QuitAsync();

    private async Task QuitAsync()
    {
        if (quitting)
            return;
        settingsWindow?.FlushAutosave();
        quitting = true;
        lifecycle.Signal(LifecycleSignal.Stop);
        var wasActive = coordinator.Snapshot.State != SessionState.Idle;
        try
        {
            await HideAsync();
            if (wasActive && coordinator.Snapshot.Error is { } error)
                MessageBox.Show($"Bunny could not fully clean up the active session before quitting.\n\n{error}",
                    "Bunny cleanup warning", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            exit();
        }
    }

    private void Render()
    {
        if (disposed)
            return;
        var snapshot = coordinator.Snapshot;
        var visibleState = snapshot.State == SessionState.Transcribing && activeRouting?.ActiveProvider?.EndsWith("formatting", StringComparison.Ordinal) == true
            ? SessionState.Formatting : snapshot.State;
        overlay.Present(visibleState, presentation.Mode,
            lifecycle.IsReady && !quitting && !hiding && !cancelling && !(sessionRunning && snapshot.State == SessionState.Idle),
            interactive is not null && activeTarget is not null && snapshot.State == SessionState.Recording
                ? interactive.HoldMode ? $"Release {settings.Shortcut} to finish"
                : $"Press {settings.Shortcut} to finish"
                : snapshot.State == SessionState.Idle && latestSessionPath is not null
                    ? deliveryMessage ?? "Latest session folder available in Settings" : null,
            interactive is not null, activeRouting?.ActiveProvider);
        var shortcutError = overlay.EnableOverlayShortcuts(
            lifecycle.IsReady && !quitting && presentation.NeedsOverlayShortcuts(SettingsHasFocus()));
        if (shortcutError is not null)
        {
            tray.ShowBalloonTip(5000, "Bunny shortcut conflict", shortcutError, Forms.ToolTipIcon.Warning);
            settingsWindow?.ShowError(shortcutError);
        }
        cancelItem.Enabled = snapshot.State != SessionState.Idle || presentation.IsVisible;
        var tooltip = $"Bunny · {snapshot.State} · {settings.Shortcut}";
        tray.Text = tooltip.Length > 63 ? tooltip[..63] : tooltip;
        settingsWindow?.ShowSessionState(snapshot.State, quitting || hiding || cancelling || sessionRunning);
        settingsWindow?.ShowLatestSession(latestSessionPath);
    }

    private async void RunCommand(Func<Task> command)
    {
        try
        {
            await command();
        }
        catch (ProviderException error) when (error.AllProvidersFailed)
        {
            if (!disposed)
            {
                const string message = "Your API provider failed. No configured provider could complete your dictation. Check your internet connection, API keys or quota, then try again.";
                tray.ShowBalloonTip(6000, "Bunny - API provider failed", message, Forms.ToolTipIcon.Warning);
                settingsWindow?.ShowError(message);
            }
        }
        catch (Exception error)
        {
            if (!disposed)
            {
                tray.ShowBalloonTip(5000, "Bunny could not complete the action", error.Message, Forms.ToolTipIcon.Warning);
                settingsWindow?.ShowError(error.Message);
            }
        }
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        maintenance.Stop();
        lifetime.Cancel();
        SystemEvents.PowerModeChanged -= PowerModeChanged;
        SystemEvents.SessionSwitch -= SessionSwitched;
        lifecycle.Signal(LifecycleSignal.Stop);
        pendingStart?.Cancel();
        hotkey?.Dispose();
        settingsChord.Dispose();
        focus.Dispose();
        tray.Visible = false;
        tray.Dispose();
        brandIcon.Dispose();
        menu.Dispose();
        http.Dispose();
        settingsWindow?.CloseForExit();
        overlay.CloseForExit();
    }

    private GlobalHotkey CreateHotkey(ShortcutSettings shortcut) => new(shortcut, focus,
        () => lifecycle.IsReady && !quitting && !updateApplying && !personalShortcutConflict && !hiding && !cancelling && !sessionRunning && pendingStart is null,
        () => coordinator.Snapshot.State == SessionState.Recording,
        () => SettingsHasFocus() || quitting || !lifecycle.IsReady,
        () => presentation.IsVisible,
        HandleGesture, () => RunCommand(HideAsync), () => RunCommand(QuitAsync), ShowWarning);

    private async void PowerModeChanged(object sender, PowerModeChangedEventArgs arguments)
    {
        if (disposed || arguments.Mode is not (PowerModes.Suspend or PowerModes.Resume))
            return;
        await HandleLifecycleAsync(arguments.Mode == PowerModes.Suspend ? LifecycleSignal.Suspend : LifecycleSignal.Resume);
    }

    private async void SessionSwitched(object sender, SessionSwitchEventArgs arguments)
    {
        if (arguments.Reason is not (SessionSwitchReason.SessionLock or SessionSwitchReason.SessionUnlock)) return;
        await HandleLifecycleAsync(arguments.Reason == SessionSwitchReason.SessionLock ? LifecycleSignal.Lock : LifecycleSignal.Unlock);
    }

    private async Task HandleLifecycleAsync(LifecycleSignal signal)
    {
        if (disposed || quitting) return;
        var ticket = lifecycle.Signal(signal);
        var dispatcher = Application.Current.Dispatcher;
        if (dispatcher.HasShutdownStarted) return;
        try
        {
            try { pendingStart?.Cancel(); }
            catch (ObjectDisposedException) { }
            var cancellation = coordinator.CancelAsync();
            try { http.CancelPendingRequests(); }
            catch (ObjectDisposedException) { }
            await powerTransitions.WaitAsync().ConfigureAwait(false);
            try
            {
                await dispatcher.InvokeAsync(async () =>
                {
                    if (disposed || quitting) return;
                    hotkey?.Dispose();
                    hotkey = null;
                    focus.Invalidate();
                    activeTarget = null;
                    presentation.Hide();
                    settingsWindow?.HideForLifecycle();
                    Render();
                    try { await cancellation; }
                    catch (Exception error) { ShowWarning($"Session cleanup after {signal} reported a problem: {error.Message}"); }
                    if (lifecycle.CanRecover(ticket) && !disposed && !quitting)
                    {
                        try { if (!RefreshPersonalShortcutConflict()) hotkey = CreateHotkey(settings.Shortcut); }
                        catch (Exception error) { ShowWarning($"Hotkey unavailable after resume: {error.Message}"); }
                        if (!lifecycle.CompleteRecovery(ticket))
                        {
                            hotkey?.Dispose();
                            hotkey = null;
                        }
                    }
                    Render();
                }).Task.Unwrap().ConfigureAwait(false);
            }
            finally { powerTransitions.Release(); }
        }
        catch (Exception error)
        {
            if (!disposed && !quitting && !dispatcher.HasShutdownStarted)
                _ = dispatcher.BeginInvoke(() => ShowWarning(error.Message));
        }
    }

    public void PrepareForSystemShutdown(TimeSpan budget)
    {
        if (disposed) return;
        quitting = true;
        lifecycle.Signal(LifecycleSignal.Stop);
        try { pendingStart?.Cancel(); } catch (ObjectDisposedException) { }
        hotkey?.Dispose();
        hotkey = null;
        presentation.Hide();
        overlay.EnableOverlayShortcuts(false);
        overlay.Hide();
        settingsWindow?.HideForLifecycle();
        var completed = false;
        try
        {
            var cancellation = coordinator.CancelAsync();
            http.CancelPendingRequests();
            completed = cancellation.Wait(budget);
        }
        catch { }
        try
        {
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(store.FilePath)!, "lifecycle-last-shutdown.json"),
                System.Text.Json.JsonSerializer.Serialize(new
                {
                    TimestampUtc = DateTimeOffset.UtcNow, CleanupCompleted = completed,
                    CleanupReportedError = coordinator.Snapshot.Error is not null
                }));
        }
        catch { }
    }

    private static bool MachineInstalled()
    {
        var file = Path.Combine(AppContext.BaseDirectory, "install-scope.txt");
        return File.Exists(file) && File.ReadAllText(file).Trim() == "machine";
    }

    private void RefreshStartupStatus()
    {
        try
        {
            if (File.Exists(Path.Combine(AppContext.BaseDirectory, "install-scope.txt")) && File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "install-scope.txt")).Trim() == "machine")
            { startupStatus = settings.LaunchAtSignIn ? "Launch at sign-in is enabled for this Windows account." : "Launch at sign-in is disabled for this Windows account."; return; }
            startupStatus = settings.LaunchAtSignIn
                ? startup.IsRegistered ? "Startup entry configured for this Bunny executable. Windows may delay or disable it in Task Manager."
                    : "Startup preference is enabled, but its entry is missing or points elsewhere. Save preferences to register this executable."
                : startup.Read() is null ? "Launch at sign-in is off. Enable it and save preferences to start Bunny in the background with Windows."
                    : "Startup is off in preferences but an entry exists. Save preferences to remove Bunny's startup entry.";
        }
        catch { startupStatus = "Windows startup configuration could not be read. Check permissions before changing this setting."; }
    }

    private bool SettingsHasFocus() => settingsWindow?.IsVisible == true &&
        SettingsWindowActivation.ForegroundWindow == new WindowInteropHelper(settingsWindow).Handle;

    private void HandleGesture(GestureAction action, EditableTarget? expected, FocusAnchor anchor)
    {
        if (action == GestureAction.Stop)
        {
            pendingStart?.Cancel();
            interactive?.Finish();
        }
        else if (action is GestureAction.StartHold or GestureAction.StartToggle)
        {
            RunCommand(() => StartDictationAsync(
                action == GestureAction.StartHold ? OverlayMode.Transient : OverlayMode.Persistent, expected, anchor));
        }
    }

    private async Task StartDictationAsync(OverlayMode mode, EditableTarget? expected, FocusAnchor? requiredAnchor = null)
    {
        if (quitting || updateApplying || RefreshPersonalShortcutConflict() || hiding || cancelling || sessionRunning || !lifecycle.IsReady || pendingStart is not null)
            return;
        var startAnchor = requiredAnchor ?? FocusProbe.GetAnchor();
        EditableTarget? captured;
        using (var request = new CancellationTokenSource())
        {
            pendingStart = request;
            try
            {
                var result = await focus.CaptureAsync(request.Token);
                captured = result.Target;
                request.Token.ThrowIfCancellationRequested();
                if (captured is null || (expected is not null && !expected.SameField(captured)) ||
                    captured.Anchor != startAnchor || captured.Anchor != FocusProbe.GetAnchor())
                {
                    hotkey?.Reset();
                    if (result.Anchor == startAnchor && result.Anchor == FocusProbe.GetAnchor() &&
                        EditableFieldPolicy.RejectionMessage(result.Status) is { } message)
                        ShowWarning(message);
                    return;
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (TimeoutException)
            {
                hotkey?.Reset();
                return;
            }
            finally
            {
                pendingStart = null;
            }
        }
        activeTarget = captured;
        var credentials = credentialStore.Load() ?? new ApiCredentials();
        using var promptStream = typeof(ShellController).Assembly.GetManifestResourceStream("Bunny.App.Prompts.formatter-user-v11.txt")
            ?? throw new IOException("Bunny's formatter prompt resource is missing.");
        using var promptReader = new StreamReader(promptStream, System.Text.Encoding.UTF8);
        var prompt = promptReader.ReadToEnd();
        ProductionRouter routing;
        try { routing = ProductionRouter.Create(http, settings.Backends, credentials, prompt); }
        catch (InvalidDataException error)
        {
            activeTarget = null;
            hotkey?.Reset();
            ShowWarning(error.Message);
            return;
        }
        var cloud = new CloudSessionServices(routing, routing,
            prompt, "formatter-user-v11", new TextDelivery(focus, captured)) { Routing = routing };
        activeRouting = routing;
        Action routingChanged = () =>
        {
            var dispatcher = Application.Current.Dispatcher;
            if (!disposed && !dispatcher.HasShutdownStarted) _ = dispatcher.BeginInvoke((Action)Render);
        };
        routing.Changed += routingChanged;
        deliveryMessage = null;
        sessionRunning = true;
        AudioSessionPipeline? pipeline = null;
        var meter = new Progress<RecordingMeter>(value =>
        {
            if (!disposed && ReferenceEquals(interactive, pipeline) && coordinator.Snapshot.State == SessionState.Recording)
                overlay.UpdateMeter(value);
        });
        pipeline = new AudioSessionPipeline(settings, recorder, mode == OverlayMode.Transient, meter, cloud: cloud);
        interactive = pipeline;
        presentation.Begin(mode);
        try
        {
            var running = coordinator.RunAsync(interactive);
            Render();
            await running;
            if (pipeline.Delivery is { } delivered)
            {
                if (delivered.ClipboardCleanup == "Busy") ShowWarning(delivered.Reason);
                deliveryMessage = delivered.Pasted ? "Finished · text inserted" : delivered.Copied
                    ? "Finished · output copied to clipboard" : "Output saved · insertion unavailable";
                if (!delivered.Pasted && !delivered.Copied)
                    tray.ShowBalloonTip(5000, "Bunny", delivered.Reason, Forms.ToolTipIcon.Warning);
                else if (!delivered.Pasted)
                    tray.ShowBalloonTip(6000, "Bunny - Text copied to clipboard", "The selected field changed. Your dictation was copied to the clipboard. Press Ctrl+V to paste it.", Forms.ToolTipIcon.Info);
            }
        }
        finally
        {
            try { await pipeline.CompleteHistoryAsync(); }
            catch (Exception) { ShowWarning("Temporary session files could not be deleted. Close files using the session folder; Bunny will retry cleanup after restart."); }
            if (pipeline.DirectoryPath is { } directory && Directory.Exists(directory))
                latestSessionPath = directory;
            interactive = null;
            routing.Changed -= routingChanged;
            activeRouting = null;
            activeTarget = null;
            sessionRunning = false;
            hotkey?.Reset();
            presentation.Complete();
            Render();
        }
    }

    private void ShowWarning(string message)
    {
        if (disposed)
            return;
        tray.ShowBalloonTip(5000, "Bunny", message, Forms.ToolTipIcon.Warning);
        settingsWindow?.ShowError(message);
    }

    private static bool PersonalRunning()
    {
        try { using var personal = Mutex.OpenExisting(@"Local\Bunny.V1"); return true; }
        catch (WaitHandleCannotBeOpenedException) { return false; }
    }
    private bool RefreshPersonalShortcutConflict()
    {
        personalShortcutConflict = PersonalShortcutOwnership.Conflicts(PersonalRunning(),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Bunny", "settings.json"), settings.Shortcut);
        return personalShortcutConflict;
    }
    private void TryEnableHotkeys()
    {
        if (RefreshPersonalShortcutConflict()) { hotkey?.Dispose(); hotkey = null; return; }
        if (hotkey is not null || !lifecycle.IsReady || quitting || updateApplying) return;
        try { GlobalHotkey.ValidateAvailability(settings.Shortcut); hotkey = CreateHotkey(settings.Shortcut); }
        catch (Exception error) { settingsWindow?.ShowError($"Dictation shortcut unavailable: {error.Message}"); }
    }
    private async Task MaintainAsync()
    {
        if (maintenanceBusy || disposed || quitting || !lifecycle.IsReady || updateApplying) return;
        maintenanceBusy = true;
        try
        {
        if (RefreshPersonalShortcutConflict()) { if (interactive is not null) await HideAsync(); hotkey?.Dispose(); hotkey = null; }
        else TryEnableHotkeys();
        if (coordinator.Snapshot.State == SessionState.Idle)
            await Task.Run(() =>
            {
                SessionHistory.Prune(ProductionIdentity.WorkingRoot, DateTimeOffset.UtcNow, working: true, active: interactive?.DirectoryPath);
                SessionHistory.Prune(settings.SessionsRoot, SessionHistory.Cutoff(DateTimeOffset.UtcNow, settings.Retention));
            });
        if (updates.IsDue(DateTimeOffset.UtcNow)) await CheckUpdatesAsync(false);
        }
        finally { maintenanceBusy = false; }
    }
    private async Task CheckUpdatesAsync(bool manual)
    {
        if (updateBusy || disposed) return;
        updateBusy = true;
        settingsWindow?.ShowUpdate("Checking GitHub for updates...", availableUpdate is not null, true);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token); timeout.CancelAfter(TimeSpan.FromSeconds(25));
        try
        {
            availableUpdate = await updates.CheckAsync(typeof(ShellController).Assembly.GetName().Version!, timeout.Token);
            updateStatus = availableUpdate is null ? "No newer stable release is available." : $"Bunny {availableUpdate.Version.ToString(3)} is ready to install.";
        }
        catch (OperationCanceledException) { updateStatus = "Update check cancelled or timed out. Try again in About."; }
        catch (Exception) { updateStatus = "Could not check for updates. Check your connection and try again in About."; }
        finally { updateBusy = false; settingsWindow?.ShowUpdate(updateStatus, availableUpdate is not null, false); }
    }
    private async Task InstallUpdateAsync()
    {
        if (availableUpdate is null || updateBusy || disposed) return;
        updateBusy = updateApplying = true;
        hotkey?.Reset();
        settingsWindow?.ShowUpdate("Cancelling dictation before updating...", true, true, 0);
        try
        {
            await HideAsync();
            if (coordinator.Snapshot.Error is not null) throw new IOException("Session cleanup reported an error. Resolve it before updating.");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token); timeout.CancelAfter(TimeSpan.FromMinutes(15));
            var progress = new Progress<double>(value => settingsWindow?.ShowUpdate("Downloading and verifying update...", true, true, value));
            var installer = await updates.DownloadAsync(availableUpdate, Path.Combine(ProductionIdentity.DataRoot, "Updates"), progress, timeout.Token);
            var scopeFile = Path.Combine(AppContext.BaseDirectory, "install-scope.txt");
            if (!File.Exists(scopeFile)) throw new IOException("Run the production installer before applying automatic updates.");
            var scope = File.ReadAllText(scopeFile).Trim();
            if (scope is not ("user" or "machine")) throw new IOException("Unknown installation scope.");
            var failurePath = Path.Combine(ProductionIdentity.DataRoot, "update-install-error.txt");
            if (File.Exists(failurePath)) File.Delete(failurePath);
            var start = UpdateHandoff.StartInfo(installer, AppContext.BaseDirectory, scope, Environment.ProcessId, failurePath);
            if (System.Diagnostics.Process.Start(start) is null) throw new IOException("Could not start the update installer.");
            await QuitAsync();
        }
        catch (Exception error)
        {
            updateStatus = $"Update was not installed: {error.Message}";
            settingsWindow?.ShowUpdate(updateStatus, true, false);
        }
        finally { updateBusy = updateApplying = false; Render(); }
    }

}
