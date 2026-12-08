using System.ComponentModel;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using Bunny.Core;
using Bunny.Infrastructure;
using Microsoft.Win32;
using System.Threading;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Bunny.App;

public partial class SettingsWindow : Window
{
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // Keep this window off the GPU composition path that can leave partial
        // frames after custom-chrome maximize/restore or DPI changes.
        var source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        if (source?.CompositionTarget is { } surface) surface.RenderMode = RenderMode.SoftwareOnly;
        // Apply before the first show, so the custom WPF chrome does not stretch
        // a compact first-frame snapshot during the native maximize transition.
        // This is per-window and does not change Windows animation preferences.
        var disabled = 1;
        _ = DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 3, ref disabled, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    private DispatcherOperation? pendingRedraw;
    private void QueueFullRedraw()
    {
        if (!IsVisible || Dispatcher.HasShutdownStarted || pendingRedraw?.Status == DispatcherOperationStatus.Pending) return;
        pendingRedraw = Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() =>
        {
            pendingRedraw = null;
            if (!IsVisible) return;
            if (Content is FrameworkElement root)
            { root.InvalidateMeasure(); root.InvalidateArrange(); root.InvalidateVisual(); }
            InvalidateVisual();
        }));
    }

    private readonly Action<AppSettings> save;
    private readonly Action quit;
    private readonly Func<Task<IReadOnlyList<AudioDeviceOption>>> listMicrophones;
    private readonly WindowsCredentialStore credentials;
    private bool sessionBusy;
    private bool refreshingMicrophones;
    private string? latestSessionPath;
    private AppSettings loaded;
    private ShortcutSettings shortcut;
    private bool capturing;
    private Key? pendingModifier;
    private bool allowClose;
    private WindowState restoreView = WindowState.Normal;

    private readonly DispatcherTimer autosaveTimer = new() { Interval = TimeSpan.FromMilliseconds(650) };
    private readonly Func<string?, IProgress<double>, CancellationToken, Task> monitorMicrophone;
    private CancellationTokenSource? microphoneCheck;
    private bool loading;
    private bool saving;
    private bool dirty;

    public SettingsWindow(AppSettings settings, string settingsPath, Action<AppSettings> save,
        Action quit,
        Func<Task<IReadOnlyList<AudioDeviceOption>>> listMicrophones, WindowsCredentialStore credentials,
        Func<string?, IProgress<double>, CancellationToken, Task>? monitorMicrophone = null)
    {
        ThemeResources.EnsureInitialized();
        InitializeComponent();
        AppearanceCombo.ItemsSource = Enum.GetValues<AppTheme>();
        LoadFaq();
        SelectSection();
        VersionText.Text = $"Version {typeof(SettingsWindow).Assembly.GetName().Version?.ToString(3)}";
        Title = $"Bunny settings · {typeof(SettingsWindow).Assembly.GetName().Version?.ToString(3)}";
        this.save = save;
        this.quit = quit;
        this.listMicrophones = listMicrophones;
        this.credentials = credentials;
        this.monitorMicrophone = monitorMicrophone ?? MicrophoneLevelMonitor.RunAsync;
        ThirdPartyCombo.SelectionChanged += (_, _) => UpdateCredentialStatus();
        loaded = settings;
        shortcut = settings.Shortcut;
        PathText.Text = $"Preferences: {settingsPath}";
        // Clamp the normal view, not MaxWidth/MaxHeight: those also restrict maximizing.
        MinHeight = Math.Min(MinHeight, Math.Max(420, SystemParameters.WorkArea.Height - 40));
        MinWidth = Math.Min(MinWidth, Math.Max(500, SystemParameters.WorkArea.Width - 40));
        LoadPreferences(settings);
        autosaveTimer.Tick += (_, _) => { autosaveTimer.Stop(); if (!IsEditingSecret()) FlushAutosave(); };
        WireAutosave();
        StateChanged += (_, _) =>
        {
            if (WindowState != WindowState.Minimized) restoreView = WindowState;
            var maximized = WindowState == WindowState.Maximized;
            MaximizeButton.Content = maximized ? "❐" : "□";
            MaximizeButton.ToolTip = maximized ? "Restore Settings" : "Maximize Settings";
            QueueFullRedraw();
            System.Windows.Automation.AutomationProperties.SetName(MaximizeButton, (string)MaximizeButton.ToolTip);
        };
        PrepareToOpen();
        SizeChanged += (_, _) => QueueFullRedraw();
        DpiChanged += (_, _) => QueueFullRedraw();
        PreviewKeyDown += KeyPressed;
        PreviewKeyUp += KeyReleased;
        Closing += OnClosing;
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) { QueueFullRedraw(); RefreshMicrophones(); }
        };
    }

    public void LoadPreferences(AppSettings settings)
    {
        if (dirty) return;
        loading = true;
        try
        {
        loaded = settings;
        shortcut = settings.Shortcut;
        ShortcutText.Text = shortcut.ToString();
        SessionsText.Text = settings.SessionsRoot;
        StartupCheck.IsChecked = settings.LaunchAtSignIn;
        SettingsMaximizedCheck.IsChecked = settings.SettingsOpenMaximized;
        AppearanceCombo.SelectedItem = settings.Theme;
        ThemeResources.Apply(settings.Theme);
        ThirdPartyCombo.ItemsSource = Enum.GetValues<ProductionProvider>();
        ThirdPartyCombo.SelectedItem = settings.Backends.PreferredProvider;
        SaveHistoryCheck.IsChecked = settings.SaveSessionHistory;
        RetentionCombo.SelectedIndex = (int)settings.Retention;
        UpdateShortcutRows();
        ApplyMicrophones(Array.Empty<AudioDeviceOption>(), settings.MicrophoneId);
        StopCapture();
        StatusText.Text = "";
        ClearCredentialInputs();
        StatusText.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        }
        finally { loading = false; }
    }

    public void ShowSessionState(SessionState state, bool unavailable)
    {
        sessionBusy = unavailable || state != SessionState.Idle;
        ForgetCredentialsButton.IsEnabled = !sessionBusy;

        MicrophoneTestButton.IsEnabled = !sessionBusy;
        if (sessionBusy) { autosaveTimer.Stop(); StopMicrophoneCheck(); }
        else if (dirty && !autosaveTimer.IsEnabled) QueueAutosave();
        if (microphoneCheck is null)
            MicrophoneStateText.Text = state == SessionState.Recording ? "Dictation is using your microphone" : "Your microphone is resting";
    }

    public void ShowError(string message)
    {
        StatusText.Text = message;
        StatusText.SetResourceReference(TextBlock.ForegroundProperty, "Error");
    }

    private void SectionChanged(object sender, SelectionChangedEventArgs arguments)
    {
        if (!ReferenceEquals(arguments.Source, Sidebar) || GeneralPage is null) return;
        StopCapture();
        FlushAutosave();
        StopMicrophoneCheck();
        SelectSection();
    }

    private void SelectSection()
    {
        var pages = new FrameworkElement[] { HelpPage, GeneralPage, KeyboardPage, AudioPage, ProvidersPage, StoragePage, ShortcutsPage, FaqPage, AboutPage };
        var subtitles = new[] { "Start speaking in a few simple steps.", "Make Bunny feel at home.", "Your shortcut. Your rhythm.", "A clear voice starts here.",
            "Choose where your words are processed.", "Keep only what you need.", "Keyboard controls and spoken formatting, in one place.", "Answers and practical steps to get you going.", "A small app for a little more flow." };
        var selected = Math.Clamp(Sidebar.SelectedIndex, 0, pages.Length - 1);
        for (var index = 0; index < pages.Length; index++) pages[index].Visibility = index == selected ? Visibility.Visible : Visibility.Collapsed;
        PageTitle.Text = (Sidebar.Items[selected] as ListBoxItem)?.Content as string ?? "General";
        PageSubtitle.Text = subtitles[selected];
        PageSubtitle.Visibility = selected == 8 ? Visibility.Collapsed : Visibility.Visible;
        SettingsScroller.ScrollToTop();
    }

    private void MinimizeClicked(object sender, RoutedEventArgs arguments) => WindowState = WindowState.Minimized;
    private void MaximizeClicked(object sender, RoutedEventArgs arguments)
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void CloseSettingsClicked(object sender, RoutedEventArgs arguments) => Close();

    public void PrepareToOpen()
    {
        Sidebar.SelectedIndex = 0;
        if (IsVisible)
        {
            if (WindowState == WindowState.Minimized) WindowState = restoreView;
            return;
        }
        WindowState = WindowState.Normal;
        var area = SystemParameters.WorkArea;
        Width = Math.Min(1040, Math.Max(MinWidth, area.Width - 40));
        Height = Math.Min(720, Math.Max(MinHeight, area.Height - 40));
        Left = area.Left + (area.Width - Width) / 2;
        Top = area.Top + (area.Height - Height) / 2;
        if (loaded.SettingsOpenMaximized) WindowState = WindowState.Maximized;
    }

    private void OpenStorageClicked(object sender, RoutedEventArgs arguments)
    {
        try
        {
            var path = System.IO.Path.GetFullPath(SessionsText.Text.Trim());
            if (!Directory.Exists(path)) throw new IOException("That session folder does not exist yet. It is created when you record your first session.");
            Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { path }, UseShellExecute = false });
        }
        catch (Exception error) { ShowError($"Could not open the session folder: {error.Message}"); }
    }

    public void ShowLatestSession(string? path)
    {
        latestSessionPath = path;
        LatestSessionText.Text = path is null ? "No recording in this run yet." : $"Latest session: {path}";
        OpenSessionButton.IsEnabled = path is not null;
    }

    private async void RefreshMicrophones()
    {
        if (refreshingMicrophones)
            return;
        refreshingMicrophones = true;
        RefreshMicrophonesButton.IsEnabled = MicrophoneCombo.IsEnabled = false;
        var selected = (MicrophoneCombo.SelectedItem as AudioDeviceOption)?.Id;
        try { ApplyMicrophones(await listMicrophones(), selected); }
        catch (Exception error) { ShowError($"Could not list microphones: {error.Message}"); }
        finally
        {
            refreshingMicrophones = false;
            RefreshMicrophonesButton.IsEnabled = MicrophoneCombo.IsEnabled = true;
            if (dirty) QueueAutosave();
        }
    }

    private void ApplyMicrophones(IReadOnlyList<AudioDeviceOption> devices, string? selected)
    {
        var wasLoading = loading;
        loading = true;
        try
        {
        var options = new List<AudioDeviceOption>(devices);
        if (options.Count == 0)
            options.Add(new AudioDeviceOption(null, "Windows default recording device"));
        var choice = options.Find(option => option.Id == selected);
        if (choice is null)
        {
            choice = new AudioDeviceOption(selected, "Previously selected microphone (currently unavailable)");
            options.Add(choice);
        }
        MicrophoneCombo.ItemsSource = options;
        MicrophoneCombo.SelectedItem = choice;
        }
        finally { loading = wasLoading; }
    }

    public void CloseForExit()
    {
        FlushAutosave();
        autosaveTimer.Stop();
        StopMicrophoneCheck();
        allowClose = true;
        Close();
    }

    public void HideForLifecycle()
    {
        FlushAutosave();
        autosaveTimer.Stop();
        StopMicrophoneCheck();
        StopCapture();
        if (!dirty) ClearCredentialInputs();
        Hide();
    }

    public void ShowStartupStatus(string status) => StartupStatusText.Text = status;

    private void CaptureClicked(object sender, RoutedEventArgs arguments)
    {
        capturing = !capturing;
        pendingModifier = null;
        CaptureButton.Content = capturing ? "Cancel capture" : "Change shortcut";
        ShortcutHint.Text = capturing
            ? "Press your key/chord; release a modifier to use it alone. Escape cancels."
            : "Your shortcut saves automatically.";
        CaptureButton.Focus();
    }

    private void StopCapture()
    {
        capturing = false;
        pendingModifier = null;
        CaptureButton.Content = "Change shortcut";
        ShortcutHint.Text = "Double-tap to start; press again to finish. Or hold for 350 ms, then release to finish.";
    }

    private void KeyPressed(object sender, KeyEventArgs arguments)
    {
        var key = arguments.Key == Key.System ? arguments.SystemKey : arguments.Key;
        if (key == Key.Q && Keyboard.Modifiers == ModifierKeys.Control)
        {
            arguments.Handled = true;
            FlushAutosave();
            quit();
            return;
        }
        if (capturing)
        {
            arguments.Handled = true;
            if (key == Key.Escape)
                StopCapture();
            else if (ModifierFor(key) != ShortcutModifiers.None)
                pendingModifier = key;
            else if (!arguments.IsRepeat)
                AcceptShortcut(key);
            return;
        }
        if (key == Key.Escape)
        {
            arguments.Handled = true;
            Close();
        }
    }

    private void KeyReleased(object sender, KeyEventArgs arguments)
    {
        if (!capturing)
            return;
        arguments.Handled = true;
        var key = arguments.Key == Key.System ? arguments.SystemKey : arguments.Key;
        if (key == pendingModifier)
            AcceptShortcut(key);
    }

    private void AcceptShortcut(Key key)
    {
        try
        {
            if (key is Key.None or Key.System or Key.ImeProcessed or Key.DeadCharProcessed)
                throw new InvalidDataException("That key cannot be captured. Choose another.");
            var modifiers = ShortcutModifiers.None;
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) modifiers |= ShortcutModifiers.Control;
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) modifiers |= ShortcutModifiers.Alt;
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) modifiers |= ShortcutModifiers.Shift;
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Windows)) modifiers |= ShortcutModifiers.Windows;
            modifiers &= ~ModifierFor(key);
            var candidate = new ShortcutSettings { Key = key.ToString(), Modifiers = modifiers };
            candidate.Validate();
            shortcut = candidate;
            ShortcutText.Text = shortcut.ToString();
            UpdateShortcutRows();
            QueueAutosave();
            StatusText.SetResourceReference(TextBlock.ForegroundProperty, "Success");
        }
        catch (Exception error)
        {
            ShowError(error.Message);
        }
        finally
        {
            StopCapture();
        }
    }

    private static ShortcutModifiers ModifierFor(Key key) => key switch
    {
        Key.LeftCtrl or Key.RightCtrl => ShortcutModifiers.Control,
        Key.LeftAlt or Key.RightAlt => ShortcutModifiers.Alt,
        Key.LeftShift or Key.RightShift => ShortcutModifiers.Shift,
        Key.LWin or Key.RWin => ShortcutModifiers.Windows,
        _ => ShortcutModifiers.None
    };

    private PasswordBox[] SecretInputs => new[] { GeminiApiKeyInput, OpenAIApiKeyInput };
    private bool IsEditingSecret() => SecretInputs.Any(input => input.IsKeyboardFocusWithin);
    private void WireAutosave()
    {
        AppearanceCombo.SelectionChanged += (_, _) => { if (loading) return; if (AppearanceCombo.SelectedItem is AppTheme theme) ThemeResources.Apply(theme); QueueAutosave(); };
        foreach (var input in SecretInputs)
        {
            input.PasswordChanged += (_, _) => MarkCredentialEdit();
            input.LostKeyboardFocus += (_, _) => FlushAutosave();
            input.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; FlushAutosave(); } };
        }
        foreach (var check in new[] { StartupCheck, SettingsMaximizedCheck, SaveHistoryCheck })
        {
            check.Checked += (_, _) => QueueAutosave(); check.Unchecked += (_, _) => QueueAutosave();
        }
        ThirdPartyCombo.SelectionChanged += (_, _) => QueueAutosave();
        RetentionCombo.SelectionChanged += (_, _) => QueueAutosave();
        MicrophoneCombo.SelectionChanged += (_, _) => { if (!loading) { StopMicrophoneCheck(); QueueAutosave(); } };
    }

    private void MarkCredentialEdit()
    {
        if (loading || saving) return;
        dirty = true;
        autosaveTimer.Stop();
        StatusText.Text = "Key saves when you leave the field or press Enter.";
        StatusText.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
    }

    private void QueueAutosave()
    {
        if (loading || saving) return;
        dirty = true;
        autosaveTimer.Stop();
        StatusText.Text = sessionBusy ? "Changes will save after dictation finishes." : "Saving changes…";
        StatusText.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        if (!sessionBusy && !refreshingMicrophones && !IsEditingSecret()) autosaveTimer.Start();
    }

    internal bool IsMicrophoneChecking => microphoneCheck is not null;
    private async void MicrophoneTestClicked(object sender, RoutedEventArgs arguments)
    {
        if (microphoneCheck is not null) { StopMicrophoneCheck(); return; }
        if (sessionBusy || refreshingMicrophones) return;
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        microphoneCheck = cancellation;
        MicrophoneTestButton.Content = "Stop test";
        MicrophoneStateText.Text = "Listening to your microphone";
        MicrophoneStateHint.Text = "Speak normally. This checks levels only; nothing is saved or sent.";
        var levels = new Progress<double>(peak =>
        {
            if (ReferenceEquals(microphoneCheck, cancellation) && !cancellation.IsCancellationRequested)
                MicrophoneTestLevel.Value = Math.Sqrt(Math.Clamp(peak, 0, 1));
        });
        try { await monitorMicrophone((MicrophoneCombo.SelectedItem as AudioDeviceOption)?.Id, levels, cancellation.Token); }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception) { ShowError("Could not check the microphone. Verify your input device and Windows microphone access."); }
        finally
        {
            if (ReferenceEquals(microphoneCheck, cancellation)) microphoneCheck = null;
            MicrophoneTestLevel.Value = 0;
            MicrophoneTestButton.Content = "Test microphone";
            MicrophoneStateText.Text = sessionBusy ? "Dictation is in progress" : "Your microphone is resting";
            MicrophoneStateHint.Text = sessionBusy ? "Finish your dictation before checking the microphone." : "Speak to check your input level. No audio is saved or sent anywhere.";
        }
    }

    private void StopMicrophoneCheck() => microphoneCheck?.Cancel();

    internal bool FlushAutosave()
    {
        autosaveTimer.Stop();
        if (!dirty) return true;
        if (loading || saving || sessionBusy || refreshingMicrophones) return false;
        saving = true;
        try
        {
            if (refreshingMicrophones)
                throw new InvalidOperationException("Wait for the microphone list to finish refreshing.");
            var updated = loaded with
            {
                Shortcut = shortcut,
                SaveSessionHistory = SaveHistoryCheck.IsChecked == true,
                Retention = (SessionRetention)RetentionCombo.SelectedIndex,
                MicrophoneId = (MicrophoneCombo.SelectedItem as AudioDeviceOption)?.Id,
                LaunchAtSignIn = StartupCheck.IsChecked == true,
                SettingsOpenMaximized = SettingsMaximizedCheck.IsChecked == true,
                Theme = AppearanceCombo.SelectedItem is AppTheme theme ? theme : AppTheme.Dark,
                Backends = loaded.Backends with
                {
                    PreferredProvider = (ProductionProvider)ThirdPartyCombo.SelectedItem
                }
            };
            updated.Validate();
            var hasCredentialEdits = SecretInputs.Any(input => !string.IsNullOrWhiteSpace(input.Password));
            ApiCredentials? previous = null;
            if (hasCredentialEdits)
            {
                previous = credentials.Load();
                credentials.Save(new ApiCredentials
                {
                    OpenAIApiKey = KeepSecret(OpenAIApiKeyInput.Password, previous?.OpenAIApiKey),
                    GeminiApiKey = KeepSecret(GeminiApiKeyInput.Password, previous?.GeminiApiKey)
                });
            }
            try { save(updated); }
            catch
            {
                if (hasCredentialEdits)
                {
                    if (previous is null) credentials.Delete(); else credentials.Save(previous);
                }
                throw;
            }
            loaded = updated;
            UpdateShortcutRows();
            dirty = false;
            ClearCredentialInputs();
            StopCapture();
            StatusText.Text = "";
            StatusText.SetResourceReference(TextBlock.ForegroundProperty, "Success");
            return true;
        }
        catch (Exception error)
        {
            ShowError($"Not saved: {error.Message}");
            return false;
        }
        finally { saving = false; }
    }

    private void OnClosing(object? sender, CancelEventArgs arguments)
    {
        if (allowClose)
            return;
        arguments.Cancel = true;
        FlushAutosave();
        autosaveTimer.Stop();
        StopMicrophoneCheck();
        StopCapture();
        if (!dirty) ClearCredentialInputs();
        Hide();
    }

    private void RefreshMicrophonesClicked(object sender, RoutedEventArgs arguments) => RefreshMicrophones();

    private void OpenSessionClicked(object sender, RoutedEventArgs arguments)
    {
        try
        {
            if (latestSessionPath is null || !Directory.Exists(latestSessionPath))
                throw new IOException("The latest session folder is no longer available.");
            Process.Start(new ProcessStartInfo(latestSessionPath) { UseShellExecute = true });
        }
        catch (Exception error) { ShowError(error.Message); }
    }

    private void ClearCredentialInputs()
    {
        var wasSaving = saving;
        saving = true;
        try
        {
        GeminiApiKeyInput.Clear();
        OpenAIApiKeyInput.Clear();
        UpdateCredentialStatus();
        }
        finally { saving = wasSaving; }
    }

    private void UpdateCredentialStatus()
    {
        try
        {
            var saved = credentials.Load();
            CredentialStatusText.Text = $"Gemini: {(saved?.GeminiApiKey.Length > 0 ? "key saved" : "no key")}. OpenAI: {(saved?.OpenAIApiKey.Length > 0 ? "key saved" : "no key")}.";
        }
        catch { CredentialStatusText.Text = "Saved credentials could not be unlocked. Replace them on this Windows account."; }
    }

    private void ForgetCredentialsClicked(object sender, RoutedEventArgs arguments)
    {
        if (sessionBusy) return;
        try
        {
            autosaveTimer.Stop();
            credentials.Delete();
            ClearCredentialInputs();
            if (dirty) QueueAutosave();
            StatusText.Text = "Saved API credentials removed.";
        }
        catch (Exception) { ShowError("Could not remove saved API credentials. Check file permissions."); }
    }

    private static string KeepSecret(string entered, string? saved) => string.IsNullOrWhiteSpace(entered) ? saved ?? "" : entered.Trim();
    private void UpdateShortcutRows()
    {
        var key = shortcut.ToString();
        DictationShortcutsList.ItemsSource = new[]
        {
            new ShortcutRow("Hold to dictate", key + " (hold)", "Editable text field; release to finish"),
            new ShortcutRow("Persistent dictation", key + " (double-tap)", "Editable text field; tap once to finish"),
            new ShortcutRow("Finish recording", "Stop square", "Recording in the overlay")
        };
        AppShortcutsList.ItemsSource = new[]
        {
            new ShortcutRow("Open or hide Settings", "Ctrl + B + ,", "Anywhere: foreground Settings hides; otherwise Settings comes forward"),
            new ShortcutRow("Cancel / hide", "Esc", "Active session or Settings"),
            new ShortcutRow("Quit Bunny", "Ctrl + Q", "Bunny overlay or Settings"),
            new ShortcutRow("Cancel and hide overlay", "Hide button", "Overlay; returns Bunny to the tray")
        };
        LayoutVoiceCommandsList.ItemsSource = new[]
        {
            new ShortcutRow("Line break", "new line / next line", "Continue on the next line"),
            new ShortcutRow("Paragraph", "new paragraph / next paragraph", "Start after a blank line"),
            new ShortcutRow("Make a list", "make that into list", "Separate clear items before or after the command, based on context"),
            new ShortcutRow("Bulleted item", "bullet point", "Start a new bullet"),
            new ShortcutRow("Numbered item", "point number one", "Start item 1; keep the numbers you speak"),
            new ShortcutRow("Topic heading", "topic number one, today's tasks", "Topic 1: Today's tasks"),
            new ShortcutRow("Section heading", "section number two, shopping", "Section 2: Shopping"),
            new ShortcutRow("List under an item", "inside that", "List below the current heading, or nest under a clear parent item")
        };
        EditingVoiceCommandsList.ItemsSource = new[]
        {
            new ShortcutRow("Punctuation", "comma / full stop / period", "Insert the spoken punctuation"),
            new ShortcutRow("More punctuation", "question mark / colon", "Insert a question mark or colon"),
            new ShortcutRow("Remove last phrase", "scratch that / delete that", "Remove only the clear preceding phrase or sentence")
        };
        HowToStepsText.Text = $"1. Add a Gemini or OpenAI API key in API keys. Use either, or choose a preference when both are saved.\n\n" +
            $"2. Click an editable text field. Fields identified as passwords are excluded for your privacy.\n\n" +
            $"3. Hold {key} and speak, then release to finish. Or double-tap {key} to start and tap once to stop. Change your dictation key in Keyboard.\n\n" +
            "4. Bunny inserts your formatted words in the original field. If the field changes, Bunny copies the output to your clipboard.\n\n" +
            "5. Press Escape to cancel. Close Settings or the overlay to return to the background. Open Settings from the tray or hold Ctrl + B + comma.";
    }
    private void LoadFaq()
    {
        DeliveryFaqList.ItemsSource = new[]
        {
            new FaqEntry("I spoke, but nothing appeared. What now?", "If Bunny says the text was copied, click your destination and press Ctrl + V. For storage recovery, enable Storage > Save session history before dictating. History is off for new profiles. If a session was retained, open Storage > Open latest session and copy formatted.txt, if present. For the next try, keep the original field selected and release shortcut keys before insertion. If a provider failed, use the next answer instead. Bunny attempts local cleanup on cancellation or when history is off. Cleanup can fail and leave files behind; cancellation cannot undo sent uploads.", true),
            new FaqEntry("Bunny says the API provider failed.", "Check your internet connection, then API keys to confirm your provider's key is saved. Check that provider's account for quota, usable billing where required and service access. A saved key is not proof that the provider accepted it. Replace a revoked key, then try a short dictation. With both keys configured, Bunny tries the other provider before reporting failure; fallback can incur its API charges."),
            new FaqEntry("My shortcut does not open the overlay.", "Click inside an editable text field first. Fields identified as passwords and unsupported controls are excluded. Check your saved shortcut in Keyboard: hold it while speaking, or double-tap to start. One quick tap does not start recording. Choose another shortcut if it conflicts with a different app.")
        };
        AudioFaqList.ItemsSource = new[]
        {
            new FaqEntry("Bunny records silence or cannot hear me.", "Open Audio, select your microphone and click Test microphone. Speak and check that the level moves. The test does not save or upload audio. If there is no signal, check the microphone connection, mute switch and Windows microphone permissions. Stop the test before dictating."),
            new FaqEntry("The wording or formatting looks wrong.", "AI can make mistakes. Check your microphone, then try a short, clear recording. Review names and numbers before sending. If saved formatted.txt looks correct but the destination looks different, manually paste it into that same field to distinguish a model-output problem from a delivery or destination-formatting problem.")
        };
        ControlsFaqList.ItemsSource = new[]
        {
            new FaqEntry("How do I keep text to retrieve later?", "Before dictating, open Storage and enable Save session history. History is off by default for new profiles. Retained sessions can be opened with Open latest session or Open folder; copy formatted.txt if processing completed. Enabling history later cannot recover temporary files already deleted. Audio and text files, including temporary files, are not encrypted by Bunny. Choose 30 days, 3 months or 6 months for automatic deletion. Turning history off does not immediately delete older retained sessions. Existing saved history preferences are preserved on upgrade."),
            new FaqEntry("What happens to my clipboard?", "Normal insertion uses the clipboard temporarily and attempts to restore its previous contents or preserve a newer copy. Restoration can fail, and clipboard managers may retain copies. If the selected field changes, Bunny intentionally leaves the result copied and notifies you. Press Ctrl + V where you want it. If the clipboard is unavailable, check retained session history for formatted.txt; it may be absent if processing failed or history was disabled."),
            new FaqEntry("How do I open Settings or quit Bunny?", "Use the tray icon or hold Ctrl + B + comma together to bring Settings forward. The same chord hides it when Settings is already in front. Closing Settings leaves Bunny in the background. To stop Bunny completely, choose Quit Bunny from its tray menu.")
        };
    }
    public sealed record FaqEntry(string Question, string Answer, bool Open = false);
    public sealed record ShortcutRow(string Action, string Keybinding, string Scope);
    public event Action? CheckUpdatesRequested;
    public event Action? InstallUpdateRequested;
    private void SetupProvidersClicked(object sender, RoutedEventArgs e) => Sidebar.SelectedIndex = 4;
    private void SidebarUpdateClicked(object sender, RoutedEventArgs e) => Sidebar.SelectedIndex = 8;
    private void CheckUpdatesClicked(object sender, RoutedEventArgs e) => CheckUpdatesRequested?.Invoke();
    private void InstallUpdateClicked(object sender, RoutedEventArgs e) => InstallUpdateRequested?.Invoke();
    public void ShowUpdate(string message, bool available, bool busy, double? progress = null)
    {
        UpdateStatusText.Text = message;
        SidebarUpdateButton.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
        InstallUpdateButton.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
        InstallUpdateButton.IsEnabled = CheckUpdatesButton.IsEnabled = !busy;
        UpdateProgress.Visibility = progress.HasValue ? Visibility.Visible : Visibility.Collapsed;
        UpdateProgress.Value = progress ?? 0;
    }
}
