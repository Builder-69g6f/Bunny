using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using Bunny.App;
using Bunny.Core;
using Bunny.Infrastructure;
namespace Bunny.WindowsChecks;
internal static class SettingsChecks
{
    public static async Task RunAsync()
    {
        var root=Path.Combine(Path.GetTempPath(),"BunnyProductionNative",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        SettingsWindow? window=null;
        try
        {
            var credentials=new WindowsCredentialStore(Path.Combine(root,"credentials.dpapi")); var store=new SettingsStore(Path.Combine(root,"settings.json")); var starts=0;var stops=0;
            window=new SettingsWindow(new(){SessionsRoot=Path.Combine(root,"Sessions")},store.FilePath,store.Save,()=>{},()=>Task.FromResult<IReadOnlyList<AudioDeviceOption>>([]),credentials,
                async(_,meter,token)=>{starts++;meter.Report(.6);try{await Task.Delay(Timeout.Infinite,token);}finally{stops++;}});
            Check(window.FindName("ProviderTabs") is null&&window.FindName("SaveButton") is null,"Legacy controls remain.");
            var sidebar=Find<ListBox>(window,"Sidebar");Check(sidebar.Items.Count==9&&sidebar.SelectedIndex==0,"How to Use not default.");
            Check(Find<CheckBox>(window,"StartupCheck").IsChecked==true&&Find<CheckBox>(window,"SaveHistoryCheck").IsChecked==false,"Defaults incorrect.");
            Check((ProductionProvider)Find<ComboBox>(window,"ThirdPartyCombo").SelectedItem==ProductionProvider.Gemini,"Wrong preferred provider.");
            Check(Find<TextBox>(window,"ShortcutText").Text=="RightCtrl","New production default shortcut is not Right Ctrl.");
            var handle=new WindowInteropHelper(window).EnsureHandle();var cloaked=1;Check(DwmSetWindowAttribute(handle,13,ref cloaked,sizeof(int))==0,"Could not cloak test window.");Check(window.WindowState==WindowState.Maximized,"Initial view did not prepare maximized Settings.");
            window.WindowState=WindowState.Normal; window.ShowActivated=false;window.ShowInTaskbar=false;window.Show();
            window.WindowState=WindowState.Maximized;
            await Task.Delay(100);
            Check(IsZoomed(handle)&&window.WindowState==WindowState.Maximized&&Find<CheckBox>(window,"SettingsMaximizedCheck").IsChecked==true,"Settings did not open maximized by default.");
            Find<Button>(window,"MaximizeButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(50);Check(window.WindowState==WindowState.Normal,"Restore failed.");
            Find<Button>(window,"MaximizeButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(80);Check(IsZoomed(handle)&&window.WindowState==WindowState.Maximized,"First maximize failed.");
            Check(HwndSource.FromHwnd(handle)?.CompositionTarget.RenderMode == RenderMode.SoftwareOnly,"Settings GPU workaround was not applied per window.");
            for(var cycle=0;cycle<4;cycle++)
            {
                window.WindowState=WindowState.Normal; window.Width=cycle%2==0?1040:900; window.Height=cycle%2==0?720:600;
                await Task.Delay(70); CheckFullFrame(window);
                window.WindowState=WindowState.Maximized; await Task.Delay(70); CheckFullFrame(window);
                window.WindowState=WindowState.Minimized; await Task.Delay(30);
                window.PrepareToOpen(); await Task.Delay(70); CheckFullFrame(window);
            }
            var preference=Find<ComboBox>(window,"ThirdPartyCombo");preference.SelectedItem=ProductionProvider.OpenAI;Check(window.FlushAutosave()&&store.Load().Backends.PreferredProvider==ProductionProvider.OpenAI,"Priority not autosaved.");
            Find<PasswordBox>(window,"GeminiApiKeyInput").Password="fake-gemini-key";Find<PasswordBox>(window,"OpenAIApiKeyInput").Password="fake-openai-key";
            Check(window.FlushAutosave()&&credentials.Load()!.GeminiApiKey=="fake-gemini-key"&&credentials.Load()!.OpenAIApiKey=="fake-openai-key","Both keys not saved.");
            Check(((ListBoxItem)sidebar.Items[4]).Content as string=="API keys","API keys section was not renamed.");
            Check(Find<Button>(window,"CaptureButton").Content as string=="Change shortcut","Shortcut button label is wrong.");
            Check(Find<TextBlock>(window,"HowToStepsText").FontSize>=16&&Find<TextBlock>(window,"HowToStepsText").LineHeight>=24,"How to Use remains too small.");
            Check(Find<ItemsControl>(window,"DictationShortcutsList").Items.Count==3&&Find<ItemsControl>(window,"AppShortcutsList").Items.Count==4,"Shortcut rows missing.");
            Check(Find<TextBlock>(window,"AboutDescription").Text=="A simple dictation app that uses your Gemini or OpenAI API key to turn speech into text and make everyday typing easier.","About wording differs from approval.");
            var about=Find<StackPanel>(window,"AboutPage");Check(about.Children.IndexOf(Find<TextBlock>(window,"UpdatesHeading"))>about.Children.IndexOf(Find<TextBlock>(window,"PathText"))&&about.Children[^1]==Find<TextBlock>(window,"LicenseText"),"Updates/license are not at bottom.");
            Check(window.FindName("ReenableGeminiButton") is null&&window.FindName("ReenableOpenAIButton") is null&&window.FindName("HealthStatusText") is null,"Production cooldown controls remain.");
            Find<CheckBox>(window,"SaveHistoryCheck").IsChecked=true;Check(window.FlushAutosave()&&store.Load().SaveSessionHistory,"History opt-in was not saved.");
            Find<CheckBox>(window,"SaveHistoryCheck").IsChecked=false;Find<ComboBox>(window,"RetentionCombo").SelectedIndex=2;Check(window.FlushAutosave()&&!store.Load().SaveSessionHistory&&store.Load().Retention==SessionRetention.SixMonths,"Retention/history not saved.");
            window.ShowUpdate("Bunny 1.1.0 available",true,false);Check(Find<Button>(window,"SidebarUpdateButton").Visibility==Visibility.Visible,"Sidebar update missing.");
            Find<Button>(window,"SidebarUpdateButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(sidebar.SelectedIndex==8,"Update button did not open About.");
            var installs=0;window.InstallUpdateRequested+=()=>installs++;Find<Button>(window,"InstallUpdateButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(installs==1,"Update click not wired.");
            sidebar.SelectedIndex=3;Find<Button>(window,"MicrophoneTestButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(70);Check(starts==1&&window.IsMicrophoneChecking,"Fileless mic demo did not start.");sidebar.SelectedIndex=0;await Task.Delay(70);Check(stops==1&&!window.IsMicrophoneChecking,"Mic check did not stop leaving Audio.");
            Check(!Directory.GetFiles(root,"*.wav",SearchOption.AllDirectories).Any(),"Mic demo saved audio.");
            window.Close();Check(!window.IsVisible,"Closing Settings hid overlay.");window.PrepareToOpen();Check(sidebar.SelectedIndex==0,"Reopen did not reset How to Use.");
            window.ShowUpdate("Bunny checks GitHub daily.",false,false);
            foreach(var theme in Enum.GetValues<AppTheme>()) { ThemeResources.Apply(theme);FrontendChecks.RenderSettings(window,theme.ToString().ToLowerInvariant());FrontendChecks.CheckOverlay(theme.ToString().ToLowerInvariant()); }
            Console.WriteLine("PASS Production native Settings: Settings-only software rendering and repeated resize/maximize/minimize restoration, defaults, key encryption/autosave, priority, history, first maximize, update controls, How to Use, independent hide, fileless mic and both themes.");
        }
        finally{window?.CloseForExit();if(Directory.Exists(root))Directory.Delete(root,true);}
    }
    private static void CheckFullFrame(SettingsWindow window)
    {
        window.UpdateLayout(); var root=(FrameworkElement)window.Content;
        Check(root.IsMeasureValid&&root.IsArrangeValid&&root.ActualWidth>=window.ActualWidth-32&&root.ActualHeight>=window.ActualHeight-32,"Settings content retained stale dimensions after resize/restore.");
    }
    private static T Find<T>(Window window,string name)where T:class=>window.FindName(name)as T??throw new Exception("Missing "+name);
    private static void Check(bool value,string message){if(!value)throw new Exception(message);}
    [DllImport("dwmapi.dll")]private static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
    [DllImport("user32.dll")]private static extern bool IsZoomed(IntPtr window);
}
