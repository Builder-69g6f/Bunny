using Bunny.Core;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using Bunny.App;
using Forms = System.Windows.Forms;
namespace Bunny.WindowsChecks;
internal static class ClipboardChecks
{
    // The original clipboard stays only in RAM. Fixtures are excluded from history.
    // If the user copies anything during the test, stop and retain their newer copy.
    public static async Task RunAsync(string[]? sessionFiles = null)
    {
        using var original = ClipboardSnapshot.Capture();
        using var owner = new HwndSource(new HwndSourceParameters("Bunny clipboard check") { Width = 0, Height = 0, WindowStyle = 0 });
        var marker = Guid.NewGuid().ToString("N"); var testFormat = RegisterClipboardFormat("Bunny.ClipboardCheck.Token");
        var started = false;
        void Fixture(string value)
        {
            if (started) Check(IsFixture(),"Clipboard changed outside the check. Newer user data was kept.");
            else Check(ClipNative.GetClipboardSequenceNumber() == original.Sequence,"Clipboard changed before the check.");
            var data = new DataObject(); data.SetData(DataFormats.UnicodeText,value);
            data.SetData(DataFormats.Html,"<p>Original fixture</p>"); data.SetData(DataFormats.Rtf,@"{\rtf1 Original fixture}");
            data.SetData("Bunny.ClipboardCheck.Token",new MemoryStream(Encoding.Unicode.GetBytes(marker+"\0")));
            foreach(var name in new[]{"ExcludeClipboardContentFromMonitorProcessing","CanIncludeInClipboardHistory","CanUploadToCloudClipboard"})data.SetData(name,new MemoryStream(new byte[4]));
            Clipboard.SetDataObject(data,true); started=true;
        }
        bool IsFixture()
        {
            if(!ClipNative.OpenClipboard(owner.Handle))return false;
            try{return ClipNative.ReadUnicode(ClipNative.GetClipboardData(testFormat))==marker;}
            finally{ClipNative.CloseClipboard();}
        }
        void CheckPersistentCopy(string value)
        {
            using var previous = ClipboardSnapshot.Capture();
            var result = TextDelivery.CopyOutputToClipboard(value);
            Check(!result.Pasted && result.Copied && result.Method == "clipboard-fallback", "Changed-field result did not report a persistent clipboard copy.");
            Check(Clipboard.GetText().Replace("\r\n","\n") == value.Replace("\r\n","\n"), "Persistent clipboard fallback changed text or layout.");
            var sequence = ClipNative.GetClipboardSequenceNumber();
            Check(ClipNative.OpenClipboard(owner.Handle), "Could not restore copy-test fixture.");
            try
            {
                Check(ClipNative.GetClipboardSequenceNumber() == sequence, "Newer clipboard copy occurred during fixture cleanup.");
                previous.RestoreContents();
            }
            finally { ClipNative.CloseClipboard(); }
        }
        async Task CheckFocusDelivery(string value, FocusAnchor original, FieldCheckResult observed, Func<FocusAnchor> current)
        {
            using var previous = ClipboardSnapshot.Capture(); using var probe = new FocusProbe();
            var target = new EditableTarget(original,123,[1]);
            var delivery = new TextDelivery(probe,target,_ => Task.FromResult(observed),current,()=>false);
            var pipeline = new FocusDeliveryPipeline(delivery,value);
            await new SessionCoordinator().RunAsync(pipeline);
            Check(pipeline.Result is { Pasted:false, Copied:true, Method:"clipboard-fallback" },"Changed focus did not reach the real clipboard fallback branch.");
            Check(Clipboard.GetText().Replace("\r\n","\n") == value,"Changed-focus delivery lost text or line breaks.");
            var sequence = ClipNative.GetClipboardSequenceNumber();
            Check(ClipNative.OpenClipboard(owner.Handle),"Could not restore focus-test fixture.");
            try { Check(ClipNative.GetClipboardSequenceNumber()==sequence,"Newer copy occurred during focus-test cleanup."); previous.RestoreContents(); }
            finally { ClipNative.CloseClipboard(); }
        }
        try
        {
            Fixture("Original clipboard fixture");
            var sample="Topic 1: Settings\n\n1. Keep the first point.\n\n2. Keep the second point.\n\nSection 4: Next\n- Nested detail.\n- Unicode: caf\u00e9, \u0928\u092e\u0938\u094d\u0924\u0947, \uD83D\uDE00.";
            using(var lease=new TemporaryClipboard(sample))
            {
                lease.Publish();lease.Arm();
                using var rich=new Forms.RichTextBox(); var field=rich.Handle;
                _=SendMessage(field,0x0302,IntPtr.Zero,IntPtr.Zero); // native WM_PASTE, no visible window or real editor
                Check(rich.Text.Replace("\r\n","\n")==sample,"Native rich editor lost line breaks/list markers.");
                foreach(var format in ClipNative.PrivacyFormats)
                {
                    Check(ClipNative.OpenClipboard(owner.Handle),"Could not inspect privacy formats.");
                    try
                    {
                        var memory=ClipNative.GetClipboardData(format);Check(memory!=IntPtr.Zero,"History/cloud privacy format missing.");
                        Check(ReadDword(memory)==0,"History/cloud flag is not zero.");
                    }
                    finally{ClipNative.CloseClipboard();}
                }
                Check(await lease.WaitForReadAsync(),"Paste did not read the temporary text.");
                Check(await lease.RestoreAsync()==ClipboardRestore.Restored,"Original clipboard was not restored.");
            }
            using (var directEditor = new Forms.RichTextBox())
            {
                Check(DirectLayoutInput.Send(directEditor.Handle, sample), "Native direct fallback failed.");
                Check(directEditor.Text.Replace("\r\n", "\n") == sample, "Native direct fallback flattened layout.");
            }
            var originalAnchor = new FocusAnchor(new IntPtr(100),new IntPtr(101));
            var sameTarget = new EditableTarget(originalAnchor,123,[1]);
            var sameCheck = new FieldCheckResult(sameTarget,FieldCheckStatus.Editable,originalAnchor) { ObservedField = sameTarget };
            await CheckFocusDelivery(sample,originalAnchor,FieldCheckResult.Unavailable,()=>new FocusAnchor(new IntPtr(200),IntPtr.Zero));
            await CheckFocusDelivery(sample,originalAnchor,FieldCheckResult.Unavailable,()=>new FocusAnchor(new IntPtr(100),new IntPtr(202)));
            var observations = 0;
            await CheckFocusDelivery(sample,originalAnchor,sameCheck,()=>++observations==1?originalAnchor:new FocusAnchor(new IntPtr(200),IntPtr.Zero));
            observations = 0;
            await CheckFocusDelivery(sample,originalAnchor,sameCheck,()=>++observations<=3?originalAnchor:new FocusAnchor(new IntPtr(200),IntPtr.Zero));
            CheckPersistentCopy(sample);
            var events = DirectLayoutInput.BuildInputs("A\r\n\r\nB");
            Check(events.Length == 12 && events.Count(e => e.Keyboard.Key == 0x0D) == 4 &&
                events.Where(e => e.Keyboard.Key == 0x0D).All(e => e.Keyboard.Flags is 0 or 2) &&
                events.Count(e => e.Keyboard.Key == 0x10) == 4 &&
                events.All(e => e.Keyboard.Scan != '\n'), "Fallback must use Shift+Enter, never Unicode LF or bare Enter.");
            Check(Clipboard.GetText()=="Original clipboard fixture"&&Clipboard.ContainsData(DataFormats.Html)&&Clipboard.ContainsData(DataFormats.Rtf),"Text/HTML/RTF clipboard formats were lost.");
            Fixture("Clipboard before a newer copy");
            using(var lease=new TemporaryClipboard("Temporary dictation"))
            {
                lease.Publish();
                var newer=new DataObject();newer.SetData(DataFormats.UnicodeText,"Newer copy fixture");
                newer.SetData("Bunny.ClipboardCheck.Token",new MemoryStream(Encoding.Unicode.GetBytes(marker+"\0")));
                foreach(var name in new[]{"ExcludeClipboardContentFromMonitorProcessing","CanIncludeInClipboardHistory","CanUploadToCloudClipboard"})newer.SetData(name,new MemoryStream(new byte[4]));
                Clipboard.SetDataObject(newer,true);
                Check(await lease.RestoreAsync()==ClipboardRestore.NewerContentKept&&Clipboard.GetText()=="Newer copy fixture","Newer clipboard data was overwritten.");
            }
            foreach (var path in sessionFiles ?? [])
            {
                var expected = TextDeliveryPolicy.PrepareDirectText(File.ReadAllText(path));
                using (var lease = new TemporaryClipboard(expected))
                {
                    lease.Publish(); lease.Arm();
                    using var editor = new Forms.RichTextBox();
                    _ = SendMessage(editor.Handle, 0x0302, IntPtr.Zero, IntPtr.Zero);
                    Check(editor.Text.Replace("\r\n", "\n") == expected, "Session clipboard paste changed characters or layout.");
                    Check(await lease.WaitForReadAsync(), "Session paste did not read text.");
                    Check(await lease.RestoreAsync() == ClipboardRestore.Restored, "Session paste did not restore clipboard.");
                }
                using (var editor = new Forms.RichTextBox())
                {
                    Check(DirectLayoutInput.Send(editor.Handle, expected), "Session direct layout fallback failed.");
                    Check(editor.Text.Replace("\r\n", "\n") == expected, "Session direct fallback changed characters or layout.");
                }
                CheckPersistentCopy(expected);
                var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(expected)));
                Console.WriteLine($"PASS Saved session {Path.GetFileName(Path.GetDirectoryName(path))}: exact {expected.Length} UTF-16 characters, {expected.Count(c => c == '\n')} line breaks; paste, direct and persistent copy; SHA256 {hash}");
            }
            var rendered = false;
            IntPtr Render(IntPtr hwnd, int message, IntPtr wparam, IntPtr lparam, ref bool handled)
            {
                if(message == 0x0305 && wparam.ToInt32() == 13)
                {
                    var bytes = Encoding.Unicode.GetBytes("Delayed rendering fixture\0");
                    var native = ClipNative.Allocate(bytes);
                    Check(ClipNative.SetClipboardData(13, native) != IntPtr.Zero,"Delayed renderer failed.");
                    rendered = true; handled = true;
                }
                return IntPtr.Zero;
            }
            owner.AddHook(Render);
            Check(IsFixture(), "Clipboard changed before delayed-render check.");
            Check(ClipNative.OpenClipboard(owner.Handle),"Could not set delayed-render fixture.");
            try
            {
                Check(ClipNative.EmptyClipboard(),"Could not empty delayed-render fixture.");
                _ = ClipNative.SetClipboardData(13,IntPtr.Zero);
                Check(ClipNative.SetClipboardData((ushort)testFormat,ClipNative.Allocate(Encoding.Unicode.GetBytes(marker+"\0")))!=IntPtr.Zero,"Could not tag delayed fixture.");
                ClipNative.SetPrivacy();
            }
            finally { ClipNative.CloseClipboard(); }
            using(var delayed = new TemporaryClipboard("Temporary delayed-render check"))
            {
                Check(rendered,"Test did not trigger native delayed rendering.");
                delayed.Publish(); Check(await delayed.RestoreAsync()==ClipboardRestore.Restored,"Delayed clipboard did not restore.");
            }
            Check(Clipboard.GetText()=="Delayed rendering fixture","Delayed clipboard text changed.");
            owner.RemoveHook(Render);
            Check(ClipNative.OpenClipboard(owner.Handle), "Could not prepare empty clipboard fixture.");
            try { Check(ClipNative.EmptyClipboard(), "Could not empty fixture."); } finally { ClipNative.CloseClipboard(); }
            using(var empty = new TemporaryClipboard("Temporary empty-clipboard check"))
            {
                empty.Publish(); Check(await empty.RestoreAsync() == ClipboardRestore.Restored, "Empty clipboard did not restore.");
            }
            Check(!Clipboard.ContainsText(), "Restored empty clipboard has text.");
            started = false; // restore original below, guarded by a fresh fixture token
            var emptySequence = ClipNative.GetClipboardSequenceNumber();
            var tagged = new DataObject(); tagged.SetData("Bunny.ClipboardCheck.Token", new MemoryStream(Encoding.Unicode.GetBytes(marker+"\0")));
            foreach(var name in new[]{"ExcludeClipboardContentFromMonitorProcessing","CanIncludeInClipboardHistory","CanUploadToCloudClipboard"})tagged.SetData(name,new MemoryStream(new byte[4]));
            Check(ClipNative.GetClipboardSequenceNumber()==emptySequence,"Clipboard changed during empty check.");
            Clipboard.SetDataObject(tagged,true); started=true;
            Console.WriteLine("PASS Real delivery handles missing UIA and pre/post-publication focus changes; persistent changed-field copy retains layout; delayed/empty clipboard and native direct layout fallback; native clipboard paste retains multiline/list layout; text/HTML/RTF restored; Windows history/cloud flags excluded; newer copy wins. No original clipboard data logged or saved.");
        }
        finally
        {
            if(started&&IsFixture())
            {
                Check(ClipNative.OpenClipboard(owner.Handle),"Could not restore clipboard after check.");
                try{Check(ClipNative.ReadUnicode(ClipNative.GetClipboardData(testFormat))==marker,"Clipboard changed during cleanup.");original.RestoreContents();}
                finally{ClipNative.CloseClipboard();}
            }
        }
    }
    private sealed class FocusDeliveryPipeline(ITextDelivery delivery, string value) : ISessionPipeline
    {
        internal DeliveryResult? Result { get; private set; }
        public Task RecordAsync(SessionContext context) => Task.CompletedTask;
        public Task TranscribeAsync(SessionContext context) => Task.CompletedTask;
        public Task FormatAsync(SessionContext context) => Task.CompletedTask;
        public void Deliver(SessionContext context) => throw new InvalidOperationException("Use the asynchronous delivery check.");
        public async Task DeliverAsync(SessionContext context) => Result = await delivery.DeliverAsync(value,context);
        public Task CleanupCancelledAsync(SessionContext context) => Task.CompletedTask;
    }
    private static int ReadDword(IntPtr handle){var ptr=GlobalLock(handle);if(ptr==IntPtr.Zero)throw new IOException("Clipboard memory unavailable.");try{return Marshal.ReadInt32(ptr);}finally{GlobalUnlock(handle);}}
    private static void Check(bool value,string message){if(!value)throw new Exception(message);}
    [DllImport("user32.dll")]private static extern IntPtr SendMessage(IntPtr window,uint message,IntPtr word,IntPtr data);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]private static extern uint RegisterClipboardFormat(string format);
    [DllImport("kernel32.dll")]private static extern IntPtr GlobalLock(IntPtr memory);
    [DllImport("kernel32.dll")]private static extern bool GlobalUnlock(IntPtr memory);
}
