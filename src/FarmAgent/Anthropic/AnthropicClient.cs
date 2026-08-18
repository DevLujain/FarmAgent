using System.Net.Http.Json;
using System.Text.Json;
using FarmAgent.Models;

namespace FarmAgent.Anthropic;

/// <summary>
/// Minimal hand-rolled client for the Anthropic Messages API
/// (https://docs.claude.com/en/api/messages). There's no official Anthropic
/// SDK dependency here on purpose — writing the HTTP call yourself is the
/// fastest way to actually understand what a "tool-calling agent" is doing
/// under the hood: it's just a JSON request/response loop, nothing magic.
/// </summary>
public class AnthropicClient : IDisposable
{
    private const string ApiVersion = "2023-06-01";
    private readonly HttpClient _http;

    public AnthropicClient(string apiKey, string baseUrl = "https://api.anthropic.com")
    {
        _http = new HttpClient { BaseAddress = new Uri(baseUrl) };
        _http.DefaultRequestHeaders.Add("x-api-key", apiKey);
        _http.DefaultRequestHeaders.Add("anthropic-version", ApiVersion);
    }

    public async Task<MessageResponse> SendMessageAsync(MessageRequest request, CancellationToken ct = default)
    {
        using var httpResponse = await _http.PostAsJsonAsync("/v1/messages", request, JsonOptions.Default, ct);

        var body = await httpResponse.Content.ReadAsStringAsync(ct);

        if (!httpResponse.IsSuccessStatusCode)
        {
            var errorMessage = TryExtractErrorMessage(body) ?? body;
            throw new AnthropicApiException(
                $"Anthropic API returned {(int)httpResponse.StatusCode} {httpResponse.StatusCode}: {errorMessage}",
                httpResponse.StatusCode);
        }

        var parsed = JsonSerializer.Deserialize<MessageResponse>(body, JsonOptions.Default);
        return parsed ?? throw new AnthropicApiException("Received an empty response body from Anthropic.", httpResponse.StatusCode);
    }

    private static string? TryExtractErrorMessage(string body)
    {
        try
        {
            var err = JsonSerializer.Deserialize<ApiErrorResponse>(body, JsonOptions.Default);
            return err?.Error?.Message;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public void Dispose() => _http.Dispose();
}

public class AnthropicApiException(string message, System.Net.HttpStatusCode statusCode) : Exception(message)
{
    public System.Net.HttpStatusCode StatusCode { get; } = statusCode;
}

/// <summary>Shared JsonSerializerOptions so every part of the app serializes ContentBlock the same way.</summary>
public static class JsonOptions
{
    public static readonly JsonSerializerOptions Default = Create();

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions
        {
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
            // Default System.Text.Json escapes characters like '+' and '&' as
            // \uXXXX for defense-in-depth against HTML injection. That's the
            // right default for web output, but it makes JSON we're only
            // ever sending over HTTPS to Anthropic's API harder to read in
            // logs, so relax it here.
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        options.Converters.Add(new ContentBlockJsonConverter());
        return options;
    }
}
