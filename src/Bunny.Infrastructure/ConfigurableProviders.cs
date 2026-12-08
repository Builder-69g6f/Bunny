using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Bunny.Core;

namespace Bunny.Infrastructure;

public sealed class CompatibleTranscriber(HttpClient client, Uri baseUri, string key, string model, string label) : ITranscriber
{
    public async Task<ProviderResult> TranscribeAsync(string audioPath, CancellationToken cancellationToken)
    {
        ValidateAudio(audioPath);
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(baseUri, "audio/transcriptions"));
        if (key.Length != 0) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        using var form = new MultipartFormDataContent();
        var audio = new StreamContent(File.OpenRead(audioPath));
        audio.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
        form.Add(audio, "file", "audio.wav");
        form.Add(new StringContent(model), "model");
        form.Add(new StringContent("Dictation in English and Roman Hindi (Hinglish). Preserve language switches without translating. Transcribe spoken words only."), "prompt");
        form.Add(new StringContent("json"), "response_format");
        request.Content = form;
        using var response = await ProviderHttp.SendAsync(client, request, label, cancellationToken).ConfigureAwait(false);
        using var json = await ProviderHttp.ReadAsync(response, label, cancellationToken).ConfigureAwait(false);
        return new ProviderResult(ProviderHttp.RequiredText(json.RootElement, "text", label), label, model)
            { ResponseJson = json.RootElement.GetRawText(), RequestId = ProviderHttp.Header(response, "x-request-id") };
    }

    internal static void ValidateAudio(string path)
    {
        var file = new FileInfo(path);
        if (file.Length <= 44 || file.Length > 9_600_044) throw new InvalidDataException("Audio must contain PCM samples and be at most five minutes long.");
    }
}

public sealed class CompatibleFormatter(HttpClient client, Uri baseUri, string key, string model, string label) : IFormatter
{
    public async Task<ProviderResult> FormatAsync(string transcript, string prompt, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (TranscriptContent.IsMissing(transcript)) return new ProviderResult(TranscriptContent.NoTranscript, label, model);
        if (string.IsNullOrWhiteSpace(transcript) || transcript.Length > 60000 || string.IsNullOrWhiteSpace(prompt)) throw new InvalidDataException("Invalid transcript or prompt.");
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(baseUri, "chat/completions"));
        if (key.Length != 0) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        var payload = new Dictionary<string, object>
        {
            ["model"] = model,
            ["messages"] = new[] { new { role = "system", content = prompt }, new { role = "user", content = transcript } },
            ["max_completion_tokens"] = 8192, ["stream"] = false
        };
        if (baseUri.Host == "api.openai.com" && model == BackendSettings.CurrentOpenAIFormatter) payload["reasoning_effort"] = "none";
        request.Content = JsonContent.Create(payload);
        using var response = await ProviderHttp.SendAsync(client, request, label, cancellationToken).ConfigureAwait(false);
        using var json = await ProviderHttp.ReadAsync(response, label, cancellationToken).ConfigureAwait(false);
        var root = json.RootElement;
        if (!root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() != 1 ||
            choices[0].ValueKind != JsonValueKind.Object || !choices[0].TryGetProperty("finish_reason", out var finish) || finish.ValueKind != JsonValueKind.String ||
            finish.GetString() != "stop" || !choices[0].TryGetProperty("message", out var message))
            throw new ProviderException(ProviderFailureKind.InvalidResponse, $"{label} did not return a complete formatted message.");
        var text = ProviderHttp.RequiredText(message, "content", label);
        if (text.Contains("<think>", StringComparison.OrdinalIgnoreCase) || text.Contains("</think>", StringComparison.OrdinalIgnoreCase))
            throw new ProviderException(ProviderFailureKind.InvalidResponse, "The formatter returned reasoning instead of clean dictation.");
        var usage = root.TryGetProperty("usage", out var found) ? found : default;
        return new ProviderResult(text, label, model)
        {
            PromptTokens = ProviderHttp.Integer(usage, "prompt_tokens"), CompletionTokens = ProviderHttp.Integer(usage, "completion_tokens"),
            TotalTokens = ProviderHttp.Integer(usage, "total_tokens"), RequestId = ProviderHttp.Header(response, "x-request-id"), ResponseJson = root.GetRawText()
        };
    }
}

public sealed class GeminiProvider(HttpClient client, string key, string model) : ITranscriber, IFormatter
{
    public static string TranscriptionPrompt => TranscriptionInstructions.Prompt;

    public async Task<ProviderResult> TranscribeAsync(string audioPath, CancellationToken cancellationToken)
    {
        var result = await GenerateDictationAsync(audioPath, TranscriptionPrompt, cancellationToken).ConfigureAwait(false);
        return result.Text.Trim() == "(No intelligible speech.)" ? result with { Text = TranscriptContent.NoTranscript } : result;
    }

    public Task<ProviderResult> FormatAsync(string transcript, string prompt, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (TranscriptContent.IsMissing(transcript)) return Task.FromResult(new ProviderResult(TranscriptContent.NoTranscript, "Gemini", model));
        if (string.IsNullOrWhiteSpace(transcript) || transcript.Length > 60000 || string.IsNullOrWhiteSpace(prompt)) throw new InvalidDataException("Invalid transcript or prompt.");
        return GenerateAsync(new object[] { new { text = transcript } }, prompt, cancellationToken, "low");
    }

    internal async Task<ProviderResult> GenerateDictationAsync(string audioPath, string prompt, CancellationToken cancellationToken)
    {
        CompatibleTranscriber.ValidateAudio(audioPath);
        var bytes = await File.ReadAllBytesAsync(audioPath, cancellationToken).ConfigureAwait(false);
        return await GenerateAsync([new { inlineData = new { mimeType = "audio/wav", data = Convert.ToBase64String(bytes) } }],
            prompt, cancellationToken).ConfigureAwait(false);
    }

    private async Task<ProviderResult> GenerateAsync(object[] parts, string? prompt, CancellationToken cancellationToken, string thinkingLevel = "minimal")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent");
        request.Headers.Add("x-goog-api-key", key);
        var generation = new Dictionary<string, object> { ["candidateCount"] = 1, ["maxOutputTokens"] = 16384 };
        generation["responseMimeType"] = "text/plain";
        generation["thinkingConfig"] = new { thinkingLevel };
        var payload = new Dictionary<string, object>
        {
            ["contents"] = new[] { new { role = "user", parts } },
            ["generationConfig"] = generation
        };
        if (prompt is not null) payload["systemInstruction"] = new { parts = new[] { new { text = prompt } } };
        request.Content = JsonContent.Create(payload);
        using var response = await ProviderHttp.SendAsync(client, request, "Gemini", cancellationToken).ConfigureAwait(false);
        using var json = await ProviderHttp.ReadAsync(response, "Gemini", cancellationToken).ConfigureAwait(false);
        var root = json.RootElement;
        if (!root.TryGetProperty("candidates", out var candidates) || candidates.ValueKind != JsonValueKind.Array || candidates.GetArrayLength() != 1 ||
            candidates[0].ValueKind != JsonValueKind.Object || !candidates[0].TryGetProperty("finishReason", out var finish) || finish.ValueKind != JsonValueKind.String || finish.GetString() != "STOP" ||
            !candidates[0].TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Object || !content.TryGetProperty("parts", out var output) || output.ValueKind != JsonValueKind.Array ||
            output.EnumerateArray().Any(part => part.ValueKind != JsonValueKind.Object))
            throw new ProviderException(ProviderFailureKind.InvalidResponse, "Gemini returned a blocked, incomplete or invalid response.");
        var text = string.Concat(output.EnumerateArray().Where(part => !part.TryGetProperty("thought", out var thought) || thought.ValueKind != JsonValueKind.True)
            .Select(part => ProviderHttp.RequiredText(part, "text", "Gemini")));
        if (string.IsNullOrWhiteSpace(text) || text.Length > 60000) throw new ProviderException(ProviderFailureKind.InvalidResponse, "Gemini returned invalid text.");
        var usage = root.TryGetProperty("usageMetadata", out var found) ? found : default;
        return new ProviderResult(text, "Gemini", model)
        {
            PromptTokens = ProviderHttp.Integer(usage, "promptTokenCount"), CompletionTokens = ProviderHttp.Integer(usage, "candidatesTokenCount"),
            TotalTokens = ProviderHttp.Integer(usage, "totalTokenCount"), ResponseJson = root.GetRawText()
        };
    }
}
