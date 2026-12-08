using System.Net;
using System.Text.Json;
using Bunny.Core;
namespace Bunny.Infrastructure;

internal static class ProviderHttp
{
    public static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpRequestMessage request,
        string provider, CancellationToken cancellationToken)
    {
        try
        {
            var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode) return response;
            var status = response.StatusCode;
            response.Dispose();
            var detail = status switch
            {
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "Check your API credentials and model permissions in Settings.",
                HttpStatusCode.TooManyRequests => "The provider rate limit or quota was reached. Wait before trying again.",
                HttpStatusCode.NotFound => "The configured model or account is unavailable.",
                _ => "The provider could not complete the request. Your session files are retained."
            };
            var kind = status switch
            {
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => ProviderFailureKind.Authentication,
                HttpStatusCode.TooManyRequests => ProviderFailureKind.RateLimit,
                HttpStatusCode.RequestTimeout or HttpStatusCode.GatewayTimeout => ProviderFailureKind.Timeout,
                _ => ProviderFailureKind.Unavailable
            };
            throw new ProviderException(kind, $"{provider} request failed (HTTP {(int)status}). {detail}", (int)status);
        }
        catch (HttpRequestException)
        {
            throw new ProviderException(ProviderFailureKind.Network, $"Could not connect to {provider}. Check your internet connection. Your session files are retained.");
        }
    }

    public static async Task<JsonDocument> ReadAsync(HttpResponseMessage response, string provider, CancellationToken cancellationToken)
    {
        try { return await ReadCoreAsync(response, provider, cancellationToken).ConfigureAwait(false); }
        catch (HttpRequestException)
        {
            throw new ProviderException(ProviderFailureKind.Network, $"The connection to {provider} was interrupted.");
        }
        catch (IOException error) when (error is not ProviderException)
        {
            throw new ProviderException(ProviderFailureKind.Network, $"The connection to {provider} was interrupted.");
        }
    }

    private static async Task<JsonDocument> ReadCoreAsync(HttpResponseMessage response, string provider, CancellationToken cancellationToken)
    {
        const int maximum = 4 * 1024 * 1024;
        if (response.Content.Headers.ContentLength > maximum) throw new ProviderException(ProviderFailureKind.InvalidResponse, $"{provider} response was too large.");
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var output = new MemoryStream();
        var buffer = new byte[8192];
        int count;
        while ((count = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) != 0)
        {
            if (output.Length + count > maximum) throw new ProviderException(ProviderFailureKind.InvalidResponse, $"{provider} response was too large.");
            output.Write(buffer, 0, count);
        }
        try
        {
            var document = JsonDocument.Parse(output.ToArray());
            if (document.RootElement.ValueKind == JsonValueKind.Object) return document;
            document.Dispose();
            throw new ProviderException(ProviderFailureKind.InvalidResponse, $"{provider} returned an invalid JSON object.");
        }
        catch (JsonException) { throw new ProviderException(ProviderFailureKind.InvalidResponse, $"{provider} returned an invalid JSON response. No text was pasted."); }
    }

    public static string RequiredText(JsonElement parent, string property, string provider)
    {
        if (parent.ValueKind != JsonValueKind.Object || !parent.TryGetProperty(property, out var value) || value.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(value.GetString()) || value.GetString()!.Length > 60_000 || value.GetString()!.Contains('\0'))
            throw new ProviderException(ProviderFailureKind.InvalidResponse, $"{provider} returned empty or invalid text. No text was pasted.");
        return value.GetString()!;
    }

    public static double? Number(JsonElement parent, string property) => parent.ValueKind == JsonValueKind.Object &&
        parent.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) && double.IsFinite(number) && number >= 0 ? number : null;
    public static int? Integer(JsonElement parent, string property) => parent.ValueKind == JsonValueKind.Object &&
        parent.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number >= 0 ? number : null;
    public static string? Header(HttpResponseMessage response, string name) => response.Headers.TryGetValues(name, out var values)
        ? new string(string.Join(",", values).Where(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_').Take(160).ToArray()) : null;
}
