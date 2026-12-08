using System.Net;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using Bunny.Core;
using Bunny.Infrastructure;
namespace Bunny.Tests;
internal static class ProductionTests
{
    public static IEnumerable<(string Name, Func<Task> Run)> All()
    {
        yield return ("Update handoff preserves scope, quotes paths and restarts on installation failure", Handoff);
        yield return ("Production defaults isolate profile, enable startup, disable history and prefer Gemini", Defaults);
        yield return ("History defaults off, missing fields stay off and explicit saved preferences survive", () => Folder(HistoryPreferences));
        yield return ("Only Gemini and OpenAI credential fields serialize and DPAPI encrypts keys", () => Folder(Keys));
        yield return ("Personal and production dictation coexist on different keys and yield only on actual conflict", () => Folder(ShortcutOwnership));
        yield return ("Gemini uses two stages with literal ASR, exact formatter prompt and minimal/low thinking", () => Folder(GeminiContract));
        yield return ("OpenAI uses GPT Transcribe then GPT-6 Luna with no forced English language", () => Folder(OpenAIContract));
        yield return ("Gemini failure immediately switches to full OpenAI pipeline", () => Folder(GeminiFallback));
        yield return ("OpenAI formatter failure retries original audio through Gemini", () => Folder(OpenAIFallback));
        yield return ("Gemini formatter failure retries original audio through full OpenAI pipeline", () => Folder(GeminiFormatterFallback));
        yield return ("Cancelling Gemini formatting prevents alternate-provider upload", () => Folder(CancelGeminiFormatter));
        yield return ("Single saved key works independently for either provider", () => Folder(SingleKey));
        yield return ("Cancellation prevents alternate-provider upload and health failure", () => Folder(Cancel));
        yield return ("No intelligible speech does not trigger unnecessary provider fallback", () => Folder(NoSpeech));
        yield return ("Production retries preferred provider after repeated failures without reading cooldown history", () => Folder(NoCooldown));
        yield return ("Malformed formatter output falls back and HTTP bodies stay redacted", () => Folder(BadResponse));
        yield return ("API failure notification is marked only after every configured provider fails", () => Folder(AllProvidersFailed));
        yield return ("Native window/control changes copy output even when UI Automation cannot identify the new field", DeliveryFocusFallback);
        yield return ("Existing list markers get spaces and blank lines idempotently", Layout);
        yield return ("List normalization preserves prose, decimals, versions and hyphenated words", Prose);
        yield return ("Retention uses calendar months rather than fixed day counts", Calendar);
        yield return ("Retention removes only expired completed owned folders", () => Folder(Retention));
        yield return ("Orphan working sessions are cleaned without touching unrelated folders", () => Folder(Working));
        yield return ("Disabled history removes successful and failed working sessions", () => Folder(Ephemeral));
        yield return ("Gemini saves real transcript, separate stage usage, prompts and formatted layout", () => Folder(GeminiArtifacts));
        yield return ("OpenAI saves separate transcript, formatter usage and normalized delivery", () => Folder(OpenAIArtifacts));
        yield return ("Production duplicate launch IPC signals same-user primary", Ipc);
        yield return ("Uninstaller shutdown IPC is distinct from opening Settings", ExitIpc);
        yield return ("Update parser accepts only newer stable matching installer with digest", UpdateParse);
        yield return ("Update parser rejects untrusted installer origin or missing digest", UpdateReject);
        yield return ("Update download verifies hash and cleans partial file on mismatch", () => Folder(Download));
        yield return ("Update download rejects redirect to untrusted hosts", () => Folder(Redirect));
        yield return ("Update checks use public repository and persist daily schedule", () => Folder(UpdateSchedule));
    }
    private static Task Handoff()
    {
        var script=UpdateHandoff.Script(@"C:\Users\O'Brien\Downloads\Bunny.exe",@"C:\Program Files\Bunny","machine",123,@"C:\Users\O'Brien\AppData\Local\Bunny.Production\error.txt");
        Check(script.Contains("O''Brien")&&script.Contains("/ALLUSERS /SILENT")&&script.Contains("Wait-Process -Id 123"),"Invalid quoting test.");
        Check(script.Contains("--settings")&&script.Contains("catch")&&script.Contains(@"/DIR=""C:\Program Files\Bunny"""),"Failure restart or directory missing.");
        var info=UpdateHandoff.StartInfo(@"C:\Temp\setup.exe",@"C:\Apps\Bunny","user",123,@"C:\Temp\failure.txt");
        Check(!info.UseShellExecute&&info.CreateNoWindow&&info.ArgumentList.Contains("-EncodedCommand"),"Handoff is visible or shell parsed.");
        Throws<ArgumentException>(()=>UpdateHandoff.Script(@"C:\setup.exe",@"C:\Bunny","unknown",1,@"C:\error.txt"));
        return Task.CompletedTask;
    }
    private static Task HistoryPreferences(string root)
    {
        var store = new SettingsStore(Path.Combine(root, "settings.json"));
        Check(!store.Load().SaveSessionHistory, "New profile retained history.");
        File.WriteAllText(store.FilePath, "{}");
        Check(!store.Load().SaveSessionHistory, "Missing history preference opted in.");
        store.Save(new AppSettings { SessionsRoot = root, SaveSessionHistory = true });
        Check(store.Load().SaveSessionHistory, "Saved history opt-in was lost.");
        store.Save(new AppSettings { SessionsRoot = root, SaveSessionHistory = false });
        Check(!store.Load().SaveSessionHistory, "Saved history opt-out was lost.");
        return Task.CompletedTask;
    }
    private static Task Defaults()
    {
        var settings = new AppSettings(); settings.Validate();
        Check(settings.LaunchAtSignIn && settings.SettingsOpenMaximized && !settings.SaveSessionHistory && settings.Retention == SessionRetention.ThirtyDays && settings.Theme == AppTheme.Dark, "Wrong defaults.");
        Check(settings.Backends.PreferredProvider == ProductionProvider.Gemini && settings.SessionsRoot == ProductionIdentity.SessionRoot && !settings.SessionsRoot.Contains(@"Bunny\Sessions"), "Profile not isolated.");
        Check(ProductionIdentity.MutexName != @"Local\Bunny.V1", "Instance identity shared."); return Task.CompletedTask;
    }
    private static Task ShortcutOwnership(string root)
    {
        var path = Path.Combine(root,"personal-settings.json");
        var rightAlt = new ShortcutSettings { Key = "RightAlt" };
        Check(!PersonalShortcutOwnership.Conflicts(false,path,rightAlt),"Stopped personal edition blocked production.");
        File.WriteAllText(path,JsonSerializer.Serialize(new { Shortcut = new ShortcutSettings { Key = "RightCtrl" } }));
        Check(!PersonalShortcutOwnership.Conflicts(true,path,rightAlt),"Different single-modifier keys incorrectly blocked Right Alt.");
        Check(PersonalShortcutOwnership.Conflicts(true,path,new() { Key = "RightCtrl" }),"Identical shortcuts did not yield to personal.");
        File.WriteAllText(path,JsonSerializer.Serialize(new { Shortcut = new ShortcutSettings { Key = "K", Modifiers = ShortcutModifiers.Control } }));
        Check(!PersonalShortcutOwnership.Conflicts(true,path,new() { Key = "K", Modifiers = ShortcutModifiers.Alt }),"Different modifier chords blocked each other.");
        Check(PersonalShortcutOwnership.Conflicts(true,path,new() { Key = "K", Modifiers = ShortcutModifiers.Control }),"Matching modifier chord conflict missed.");
        File.WriteAllText(path,"{}"); Check(PersonalShortcutOwnership.Conflicts(true,path,rightAlt),"Missing running-personal configuration was treated as safe.");
        File.WriteAllText(path,"invalid"); Check(PersonalShortcutOwnership.Conflicts(true,path,rightAlt),"Malformed running-personal configuration was treated as safe.");
        var store = new SettingsStore(Path.Combine(root,"production-settings.json"));
        Check(store.Load().SettingsOpenMaximized && store.Load().Shortcut.Key == "RightCtrl","New profiles must open maximized and use Right Ctrl.");
        store.Save(new() { SettingsOpenMaximized = false, Shortcut = new() { Key = "RightAlt" } }); Check(!store.Load().SettingsOpenMaximized && store.Load().Shortcut.Key == "RightAlt","Explicit view or shortcut preference was overwritten.");
        return Task.CompletedTask;
    }
    private static Task Keys(string root)
    {
        var keys = new ApiCredentials { GeminiApiKey = "fake-gemini", OpenAIApiKey = "fake-openai" }; keys.Validate();
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(keys)); Check(json.RootElement.EnumerateObject().Count() == 2, "Unsupported credentials shipped.");
        var path = Path.Combine(root, "keys.dpapi"); var store = new WindowsCredentialStore(path); store.Save(keys);
        Check(store.Load()!.GeminiApiKey == keys.GeminiApiKey && !Encoding.UTF8.GetString(File.ReadAllBytes(path)).Contains("fake-gemini"), "Secret unprotected.");
        store.Delete(); Check(store.Load() is null, "Keys not removed.");
        Throws<InvalidDataException>(() => new ApiCredentials { GeminiApiKey = "bad\nkey" }.Validate()); return Task.CompletedTask;
    }
    private static async Task GeminiContract(string root)
    {
        var audio = Audio(root); var calls = 0;
        const string raw = "Kal uh nahi new line topic number 2 milte hain";
        using var http = Client(async (request, token) =>
        {
            calls++; Check(request.RequestUri!.Host == "generativelanguage.googleapis.com" && request.RequestUri.AbsolutePath.EndsWith("gemini-3.5-flash-lite:generateContent") && request.Headers.GetValues("x-goog-api-key").Single() == "fake-gemini", "Wrong Gemini request.");
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token)); var data = json.RootElement;
            var parts = data.GetProperty("contents")[0].GetProperty("parts");
            Check(parts.GetArrayLength() == 1 && data.GetProperty("generationConfig").GetProperty("responseMimeType").GetString() == "text/plain", "Multiple outputs requested.");
            var instruction = data.GetProperty("systemInstruction").GetProperty("parts")[0].GetProperty("text").GetString();
            var thinking = data.GetProperty("generationConfig").GetProperty("thinkingConfig").GetProperty("thinkingLevel").GetString();
            if (calls == 1)
            {
                Check(instruction == TranscriptionInstructions.Prompt && thinking == "minimal", "Wrong raw transcription prompt/thinking.");
                Check(Convert.FromBase64String(parts[0].GetProperty("inlineData").GetProperty("data").GetString()!).SequenceEqual(File.ReadAllBytes(audio)), "Audio changed.");
                return Gemini(raw);
            }
            Check(calls == 2 && parts[0].GetProperty("text").GetString() == raw && thinking == "low", "Raw correction/command wording changed or formatter thinking wrong.");
            Check(instruction == "Format only. Preserve wording.", "Supplied formatter prompt changed.");
            return Gemini("Kal milte hain.");
        });
        var result = await Router(http,root).TranscribeAsync(audio, default);
        Check(calls == 2 && !result.FromCombinedRequest && result.Text == raw && result.PipelineFormatterResult?.Text == "Kal milte hain." && result.TotalTokens == 30 && result.PipelineFormatterResult.TotalTokens == 30, "Separate Gemini stages/usage lost.");
    }
    private static async Task OpenAIContract(string root)
    {
        var calls = 0;
        using var http = Client(async (request, token) =>
        {
            calls++; Check(request.RequestUri!.Host == "api.openai.com" && request.Headers.Authorization?.Parameter == "fake-openai", "Wrong OpenAI key/host.");
            var body = await request.Content!.ReadAsStringAsync(token);
            if (calls == 1) { Check(request.RequestUri.AbsolutePath == "/v1/audio/transcriptions" && body.Contains("gpt-transcribe") && !body.Contains("name=language"), "Wrong ASR model or forced language."); return Response(new { text = "Kal uh milte hain" }); }
            using var json = JsonDocument.Parse(body); Check(json.RootElement.GetProperty("model").GetString() == "gpt-6-luna" && json.RootElement.GetProperty("messages")[1].GetProperty("content").GetString() == "Kal uh milte hain", "Wrong formatter/model input.");
            return OpenAI("Kal milte hain.");
        });
        var result = await Router(http,root,ProductionProvider.OpenAI).TranscribeAsync(Audio(root),default);
        Check(calls == 2 && !result.FromCombinedRequest && result.Text == "Kal uh milte hain" && result.PipelineFormatterResult?.Text == "Kal milte hain.", "Separate outputs lost.");
    }
    private static async Task GeminiFallback(string root)
    {
        var hosts = new List<string>();
        using var http = Client((request, _) => { hosts.Add(request.RequestUri!.Host); return Task.FromResult(hosts.Count == 1 ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("private-error-secret") } : hosts.Count == 2 ? Response(new { text = "Hello" }) : OpenAI("Hello.")); });
        var router = Router(http,root); var result = await router.TranscribeAsync(Audio(root), default);
        Check(hosts.SequenceEqual(new[] {"generativelanguage.googleapis.com","api.openai.com","api.openai.com"}) && result.Provider == "OpenAI" && router.BackendAttempts[0].HttpStatusCode == 503, "Immediate fallback failed.");
        Check(!JsonSerializer.Serialize(router.BackendAttempts).Contains("private-error-secret"), "Response body leaked.");
    }
    private static async Task OpenAIFallback(string root)
    {
        var calls = 0; var audio = Audio(root);
        using var http = Client(async (request, token) =>
        {
            calls++;
            if (calls == 1) return Response(new { text = "rejected text" });
            if (calls == 2) return new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            Check(request.RequestUri!.Host == "generativelanguage.googleapis.com", "Mixed formatter instead of full fallback.");
            using var doc = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            if(calls == 3) Check(Convert.FromBase64String(doc.RootElement.GetProperty("contents")[0].GetProperty("parts")[0].GetProperty("inlineData").GetProperty("data").GetString()!).SequenceEqual(File.ReadAllBytes(audio)), "Fallback lost original audio.");
            else Check(calls == 4 && doc.RootElement.GetProperty("contents")[0].GetProperty("parts")[0].GetProperty("text").GetString() == "Accepted final words.", "Fallback formatter did not receive Gemini transcript.");
            return Gemini("Accepted final words.");
        });
        var result = await Router(http,root,ProductionProvider.OpenAI).TranscribeAsync(audio,default);
        Check(calls == 4 && !result.FromCombinedRequest && result.Provider == "Gemini" && result.PipelineFormatterResult is not null, "Full pipeline fallback failed.");
    }
    private static async Task GeminiFormatterFallback(string root)
    {
        var calls = 0; var audio = Audio(root);
        using var http = Client(async (request, token) =>
        {
            calls++;
            if (calls == 1) return Gemini("Raw rejected Gemini words");
            if (calls == 2) return new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            Check(request.RequestUri!.Host == "api.openai.com", "Full-provider fallback mixed stage providers.");
            if (calls == 3)
            {
                var bytes = await request.Content!.ReadAsByteArrayAsync(token);
                var original = File.ReadAllBytes(audio);
                Check(bytes.AsSpan().IndexOf(original) >= 0, "Fallback did not resend original audio.");
                return Response(new { text = "Raw OpenAI words" });
            }
            return OpenAI("Accepted OpenAI words.");
        });
        var router = Router(http,root); var result = await router.TranscribeAsync(audio,default);
        Check(calls == 4 && result.Provider == "OpenAI" && result.PipelineFormatterResult?.Text == "Accepted OpenAI words." && router.BackendAttempts[1].Stage == "formatting" && router.BackendAttempts[1].HttpStatusCode == 429, "Gemini formatter failure did not fall back correctly.");
    }
    private static async Task CancelGeminiFormatter(string root)
    {
        using var source = new CancellationTokenSource(); var calls = 0;
        using var http = Client(async (_, token) =>
        {
            if (++calls == 1) return Gemini("Raw words");
            source.Cancel(); await Task.Delay(1000, token); return Gemini("Must not deliver.");
        });
        var router = Router(http,root);
        await Fails<OperationCanceledException>(() => router.TranscribeAsync(Audio(root),source.Token));
        Check(calls == 2 && router.BackendAttempts.Count == 2 && router.BackendAttempts[1].Outcome == AttemptOutcome.Cancelled, "Formatter cancellation uploaded to fallback provider.");
    }
    private static async Task SingleKey(string root)
    {
        foreach (var provider in Enum.GetValues<ProductionProvider>())
        {
            using var http = Client((request, _) => Task.FromResult(request.RequestUri!.Host != "api.openai.com" ? Gemini("Hello.") : request.RequestUri.AbsolutePath.EndsWith("transcriptions") ? Response(new { text = "Hello" }) : OpenAI("Hello.")));
            var keys = provider == ProductionProvider.Gemini ? new ApiCredentials { GeminiApiKey = "fake" } : new ApiCredentials { OpenAIApiKey = "fake" };
            var router = ProductionRouter.Create(http,new(),keys,"Format only.");
            Check((await router.TranscribeAsync(Audio(root),default)).Provider == provider.ToString(), "Single key skipped.");
        }
    }
    private static async Task Cancel(string root)
    {
        using var source = new CancellationTokenSource(); var calls = 0;
        using var http = Client(async (_, token) => { calls++; source.Cancel(); await Task.Delay(1000, token); return Gemini("late"); });
        var router = Router(http,root);
        await Fails<OperationCanceledException>(() => router.TranscribeAsync(Audio(root),source.Token));
        Check(calls == 1 && !File.Exists(Path.Combine(root,"health.json")) && router.BackendAttempts.Single().Outcome == AttemptOutcome.Cancelled, "Cancellation retried or counted as failure.");
    }
    private static async Task NoSpeech(string root)
    {
        var calls = 0; using var http = Client((_,_) => { calls++; return Task.FromResult(Gemini(GeminiAudioDictation.NoSpeech)); });
        await Fails<NoTranscriptException>(() => Router(http,root).TranscribeAsync(Audio(root),default)); Check(calls == 1,"No speech uploaded twice.");
    }
    private static async Task NoCooldown(string root)
    {
        var path=Path.Combine(root,"backend-health.json");var old="Legacy cooldown data must remain ignored.";File.WriteAllText(path,old);var geminiCalls=0;
        using var http=Client((request,_)=>
        {
            if(request.RequestUri!.Host=="generativelanguage.googleapis.com"){geminiCalls++;return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));}
            return Task.FromResult(request.RequestUri.AbsolutePath.EndsWith("transcriptions")?Response(new{text="Hello"}):OpenAI("Hello."));
        });
        for(var i=0;i<4;i++)await Router(http,root).TranscribeAsync(Audio(root),default);
        Check(geminiCalls==4&&File.ReadAllText(path)==old,"Preferred provider was cooled down or old health file was changed.");
    }
    private static async Task BadResponse(string root)
    {
        var calls=0; using var http=Client((_,_)=>Task.FromResult(++calls==1?new HttpResponseMessage(HttpStatusCode.Unauthorized){Content=new StringContent("secret")}:calls==2?Response(new{text="Hello"}):OpenAI("", "length")));
        var error=await Fails<ProviderException>(()=>Router(http,root).TranscribeAsync(Audio(root),default)); Check(calls==3&&!error.ToString().Contains("secret"),"Unexpected retry or leaked errors.");
    }
    private static async Task AllProvidersFailed(string root)
    {
        foreach (var both in new[] { false, true })
        {
            var calls = 0;
            using var http = Client((_,_) => { calls++; return Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent("private-provider-response") }); });
            var keys = new ApiCredentials { GeminiApiKey = "fake", OpenAIApiKey = both ? "fake" : "" };
            var router = ProductionRouter.Create(http,new(),keys,"Format only.");
            var error = await Fails<ProviderException>(() => router.TranscribeAsync(Audio(root),default));
            Check(error.AllProvidersFailed && calls == (both ? 2 : 1) && error.Kind == ProviderFailureKind.RateLimit && error.HttpStatusCode == 429,"Exhausted-provider failure was not classified correctly.");
            Check(!error.Message.Contains("private-provider-response"),"API failure notification could expose response bodies.");
        }
        Check(!new ProviderException(ProviderFailureKind.Network,"single attempt").AllProvidersFailed,"An individual provider failure was marked as exhausted.");
    }
    private static Task DeliveryFocusFallback()
    {
        var originalWindow = new IntPtr(100); var originalField = new IntPtr(101);
        TextDeliveryAction Decide(int window,int field,bool same=false,bool different=false,bool modifiers=false)
            => TextDeliveryPolicy.DecideForFocus(originalWindow,originalField,new IntPtr(window),new IntPtr(field),same,different,modifiers);
        Check(Decide(200,0)==TextDeliveryAction.CopyToClipboard,"Different window with unavailable UIA/focus must copy.");
        Check(Decide(100,202)==TextDeliveryAction.CopyToClipboard,"Different native control must copy without UIA.");
        Check(Decide(100,101,different:true)==TextDeliveryAction.CopyToClipboard,"Different UIA field sharing a native HWND must copy.");
        Check(Decide(200,201,same:true)==TextDeliveryAction.CopyToClipboard,"A stale UIA match overrode a newer native window switch.");
        Check(Decide(200,0,modifiers:true)==TextDeliveryAction.CopyToClipboard,"Held modifiers must not suppress changed-field copy.");
        Check(Decide(100,101,same:true)==TextDeliveryAction.InsertDirectly,"Verified same-field insertion regressed.");
        Check(Decide(100,101,same:true,modifiers:true)==TextDeliveryAction.KeepSaved,"Held modifiers allowed insertion.");
        Check(Decide(0,0)==TextDeliveryAction.KeepSaved && Decide(100,0)==TextDeliveryAction.KeepSaved,"Unknown focus must not be guessed as changed.");
        return Task.CompletedTask;
    }
    private static Task Layout()
    {
        var expected="1. First.\n\n2. Second.\n\n- Third.\n\n\u2022 Fourth.";
        var result=OutputLayout.Normalize("1.First.\n2.Second.\n-  Third.\n\n\n\u2022Fourth.");
        Check(result==expected && OutputLayout.Normalize(result)==result,"Layout not normalized idempotently: "+result); return Task.CompletedTask;
    }
    private static Task Prose()
    {
        var text="Python 3.15.2 is high-level.\n3.5 is a version.\n-word is not a list.\nA single sentence.";
        Check(OutputLayout.Normalize(text)==text && !OutputLayout.Normalize("Hello\u2014there.").Contains('\u2014'),"Prose changed or em dash delivered."); return Task.CompletedTask;
    }
    private static Task Calendar()
    {
        var now=new DateTimeOffset(2026,5,31,0,0,0,TimeSpan.Zero); Check(SessionHistory.Cutoff(now,SessionRetention.ThreeMonths)==new DateTimeOffset(2026,2,28,0,0,0,TimeSpan.Zero),"Months converted to 90 days."); return Task.CompletedTask;
    }
    private static Task Retention(string root)
    {
        var now=DateTimeOffset.UtcNow; var old=SessionFolder.Create(root,Guid.NewGuid(),now.AddDays(-40)); old.WriteMetadata(new {FinishedUtc=now.AddDays(-40)});
        var active=SessionFolder.Create(root,Guid.NewGuid(),now.AddDays(-40)); active.WriteMetadata(new {FinishedUtc=(DateTimeOffset?)null});
        var recent=SessionFolder.Create(root,Guid.NewGuid(),now); recent.WriteMetadata(new {FinishedUtc=now});
        var unrelated=Path.Combine(root,"unrelated"); Directory.CreateDirectory(unrelated);File.WriteAllText(Path.Combine(unrelated,"keep.txt"),"keep");
        Check(SessionHistory.Prune(root,now.AddDays(-30))==1&&!Directory.Exists(old.DirectoryPath)&&Directory.Exists(active.DirectoryPath)&&Directory.Exists(recent.DirectoryPath)&&File.Exists(Path.Combine(unrelated,"keep.txt")),"Unsafe retention deletion.");return Task.CompletedTask;
    }
    private static Task Working(string root)
    {
        var old=SessionFolder.Create(root,Guid.NewGuid(),DateTimeOffset.UtcNow.AddDays(-1)); old.WriteText("audio.wav","synthetic");
        var unrelated=Path.Combine(root,"not-a-session");Directory.CreateDirectory(unrelated);
        Check(SessionHistory.Prune(root,DateTimeOffset.UtcNow,working:true)==1&&!Directory.Exists(old.DirectoryPath)&&Directory.Exists(unrelated),"Working cleanup invalid.");return Task.CompletedTask;
    }
    private static async Task Ephemeral(string root)
    {
        foreach (var fail in new[]{false,true})
        {
            using var http=Client((_,_)=>Task.FromResult(fail?new HttpResponseMessage(HttpStatusCode.ServiceUnavailable):Gemini("Hello.")));
            var router=ProductionRouter.Create(http,new(),new(){GeminiApiKey="fake"},"prompt");
            var pipeline=new AudioSessionPipeline(new(){SessionsRoot=Path.Combine(root,"history")},new Recorder(),false,cloud:new(router,router,"prompt","test",new Delivery()){Routing=router},workingRoot:Path.Combine(root,"working"));
            try { await new SessionCoordinator().RunAsync(pipeline); } catch (ProviderException) when(fail) { }
            Check(Directory.Exists(pipeline.DirectoryPath)&&!Directory.Exists(Path.Combine(root,"history")),"Default-disabled history used retained storage."); await pipeline.CompleteHistoryAsync(); Check(!Directory.Exists(pipeline.DirectoryPath),"Disabled history retained files.");
        }
    }
    private static async Task GeminiArtifacts(string root)
    {
        using var http=Client((_,_)=>Task.FromResult(Gemini("1.First.\n2.Second.")));var router=Router(http,root);var delivery=new Delivery();
        var pipeline=new AudioSessionPipeline(new(){SessionsRoot=root,SaveSessionHistory=true},new Recorder(),false,cloud:new(router,router,"prompt","v9",delivery){Routing=router});await new SessionCoordinator().RunAsync(pipeline);
        Check(File.Exists(Path.Combine(pipeline.DirectoryPath!,"transcript.txt"))&&File.Exists(Path.Combine(pipeline.DirectoryPath!,"transcription-prompt.txt"))&&File.Exists(Path.Combine(pipeline.DirectoryPath!,"formatter-response.json")),"Separate Gemini artifacts missing.");
        Check(delivery.Text=="1. First.\n\n2. Second."&&File.ReadAllText(Path.Combine(pipeline.DirectoryPath!,"formatted.txt"))==delivery.Text,"Saved and delivered layout differ.");
        using var doc=JsonDocument.Parse(File.ReadAllText(Path.Combine(pipeline.DirectoryPath!,"metadata.json")));Check(doc.RootElement.GetProperty("ProcessingMode").GetString()=="separate"&&doc.RootElement.GetProperty("TranscriberResult").GetProperty("TotalTokens").GetInt32()==30&&doc.RootElement.GetProperty("FormatterResult").GetProperty("TotalTokens").GetInt32()==30,"False stage metadata.");
    }
    private static async Task OpenAIArtifacts(string root)
    {
        using var http=Client((request,_)=>Task.FromResult(request.RequestUri!.AbsolutePath.EndsWith("transcriptions")?Response(new{text="Raw spoken words"}):OpenAI("1.Raw spoken words")));var router=Router(http,root,ProductionProvider.OpenAI);var delivery=new Delivery();
        var pipeline=new AudioSessionPipeline(new(){SessionsRoot=root,SaveSessionHistory=true},new Recorder(),false,cloud:new(router,router,"prompt","v9",delivery){Routing=router});await new SessionCoordinator().RunAsync(pipeline);
        Check(File.ReadAllText(Path.Combine(pipeline.DirectoryPath!,"transcript.txt"))=="Raw spoken words"&&File.Exists(Path.Combine(pipeline.DirectoryPath!,"formatter-response.json")),"Separate artifacts lost.");
        using var doc=JsonDocument.Parse(File.ReadAllText(Path.Combine(pipeline.DirectoryPath!,"metadata.json")));Check(doc.RootElement.GetProperty("FormatterResult").GetProperty("Model").GetString()=="gpt-6-luna"&&doc.RootElement.GetProperty("FormatterResult").GetProperty("TotalTokens").GetInt32()==9,"Formatter metadata lost.");
    }
    private static async Task Ipc()
    {
        var signal=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var name="Bunny.Tests."+Guid.NewGuid().ToString("N");using var channel=new LaunchChannel(()=>signal.TrySetResult(),name);
        Check(await LaunchChannel.NotifyAsync(name),"IPC could not connect.");await signal.Task.WaitAsync(TimeSpan.FromSeconds(3));
    }
    private static async Task ExitIpc()
    {
        var signal=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); var opens=0;
        var name="Bunny.Tests.Exit."+Guid.NewGuid().ToString("N");using var channel=new LaunchChannel(()=>opens++,name,()=>signal.TrySetResult());
        Check(await LaunchChannel.NotifyAsync(name,2),"Exit IPC unavailable.");await signal.Task.WaitAsync(TimeSpan.FromSeconds(3));Check(opens==0,"Shutdown opened Settings.");
    }
    private static Task UpdateParse()
    {
        var update=GitHubUpdates.Parse(Release("v1.1.0"),new Version(1,0,0));Check(update?.Version==new Version(1,1,0),"New release lost.");
        Check(GitHubUpdates.Parse(Release("v1.0.0"),new Version(1,0,0)) is null&&GitHubUpdates.Parse(Release("v1.1.0",prerelease:true),new Version(1,0,0)) is null,"Old/beta update offered.");return Task.CompletedTask;
    }
    private static Task UpdateReject()
    {
        Throws<InvalidDataException>(()=>GitHubUpdates.Parse(Release("v1.1.0",url:"https://evil.invalid/Bunny-Setup-1.1.0-win-x64.exe"),new Version(1,0,0)));
        Throws<InvalidDataException>(()=>GitHubUpdates.Parse(Release("v1.1.0",digest:""),new Version(1,0,0)));return Task.CompletedTask;
    }
    private static async Task Download(string root)
    {
        var bytes=Encoding.UTF8.GetBytes("synthetic installer bytes");using var http=Client((_,_)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(bytes)}));var updates=new GitHubUpdates(http,Path.Combine(root,"state"));
        var update=new AvailableUpdate(new(1,1,0),new("https://github.com/Builder-69g6f/Bunny/releases/download/v1.1.0/Bunny-Setup-1.1.0-win-x64.exe"),bytes.Length,Convert.ToHexString(SHA256.HashData(bytes)));
        var result=await updates.DownloadAsync(update,root,null,default);Check(File.ReadAllBytes(result).SequenceEqual(bytes),"Download changed.");
        await Fails<InvalidDataException>(()=>updates.DownloadAsync(update with{Sha256=new string('0',64)},root,null,default));Check(!Directory.GetFiles(root,"*.partial").Any(),"Failed download retained partial installer.");
    }
    private static async Task Redirect(string root)
    {
        using var http=Client((_,_)=>{var response=new HttpResponseMessage(HttpStatusCode.Redirect);response.Headers.Location=new("https://evil.invalid/setup.exe");return Task.FromResult(response);});
        var updates=new GitHubUpdates(http,Path.Combine(root,"state"));await Fails<InvalidDataException>(()=>updates.DownloadAsync(new(new(1,1,0),new("https://github.com/Builder-69g6f/Bunny/releases/download/v1.1.0/Bunny-Setup-1.1.0-win-x64.exe"),1,new string('0',64)),root,null,default));
    }
    private static async Task UpdateSchedule(string root)
    {
        using var http=Client((request,_)=>{Check(request.RequestUri!.AbsoluteUri=="https://api.github.com/repos/Builder-69g6f/Bunny/releases/latest"&&!request.Headers.Contains("Authorization"),"Wrong repository or secret sent.");return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));});
        var updates=new GitHubUpdates(http,Path.Combine(root,"state"));Check(updates.IsDue(DateTimeOffset.UtcNow),"New install skipped check.");await updates.CheckAsync(new(1,0,0),default);Check(!updates.IsDue(DateTimeOffset.UtcNow)&&updates.IsDue(DateTimeOffset.UtcNow.AddDays(1).AddSeconds(1)),"Daily check incorrect.");
    }
    private static ProductionRouter Router(HttpClient client,string root,ProductionProvider preferred=ProductionProvider.Gemini)=>ProductionRouter.Create(client,new(){PreferredProvider=preferred},new(){GeminiApiKey="fake-gemini",OpenAIApiKey="fake-openai"},"Format only. Preserve wording.");
    private static string Audio(string root){var path=Path.Combine(root,"input.wav");if(!File.Exists(path)){using var wave=new PcmWaveFile(path);wave.Write(new byte[3200]);}return path;}
    private static HttpClient Client(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> handler)=>new(new Handler(handler)){Timeout=Timeout.InfiniteTimeSpan};
    private sealed class Handler(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> handler):HttpMessageHandler {protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)=>handler(request,token);}
    private static HttpResponseMessage Response(object body)=>new(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(body),Encoding.UTF8,"application/json")};
    private static HttpResponseMessage Gemini(string text)=>Response(new{candidates=new[]{new{finishReason="STOP",content=new{parts=new[]{new{text}}}}},usageMetadata=new{promptTokenCount=20,candidatesTokenCount=10,totalTokenCount=30}});
    private static HttpResponseMessage OpenAI(string text,string finish="stop")=>Response(new{choices=new[]{new{finish_reason=finish,message=new{content=text}}},usage=new{prompt_tokens=5,completion_tokens=4,total_tokens=9}});
    private static string Release(string tag,bool prerelease=false,string? url=null,string? digest=null)=>JsonSerializer.Serialize(new{draft=false,prerelease,tag_name=tag,assets=new[]{new{name=$"Bunny-Setup-{tag.TrimStart('v')}-win-x64.exe",state="uploaded",browser_download_url=url??$"https://github.com/Builder-69g6f/Bunny/releases/download/{tag}/Bunny-Setup-{tag.TrimStart('v')}-win-x64.exe",size=1,digest=digest??"sha256:"+new string('a',64)}}});
    private static void Check(bool condition,string message){if(!condition)throw new Exception(message);}
    private static void Throws<T>(Action action)where T:Exception{try{action();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    private static async Task<T> Fails<T>(Func<Task> action)where T:Exception{try{await action();}catch(T e){return e;}throw new Exception("Expected "+typeof(T).Name);}
    private static async Task Folder(Func<string,Task> action){var root=Path.Combine(Path.GetTempPath(),"BunnyProductionTests",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);try{await action(root);}finally{if(Directory.Exists(root))Directory.Delete(root,true);}}
    private sealed class Clock:TimeProvider{public DateTimeOffset Now=new(2026,12,7,16,0,0,TimeSpan.Zero);public override DateTimeOffset GetUtcNow()=>Now;}
    private sealed class Recorder:IAudioRecorder{public Task<AudioRecordingResult> RecordAsync(string path,RecordingRequest request,Task stop,IProgress<RecordingMeter>? meter,CancellationToken token){using var wave=new PcmWaveFile(path);wave.Write(new byte[3200]);return Task.FromResult(new AudioRecordingResult(TimeSpan.FromSeconds(.1),3200,.5,"Synthetic","test"));}}
    private sealed class Delivery:ITextDelivery{public string? Text;public Task<DeliveryResult> DeliverAsync(string text,SessionContext context){if(!context.TryComplete(()=>Text=text))throw new OperationCanceledException();return Task.FromResult(new DeliveryResult(true,"synthetic"){Copied=false});}}
}
