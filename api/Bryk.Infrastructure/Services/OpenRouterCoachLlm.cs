using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Bryk.Application.Coach;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Bryk.Infrastructure.Services;

/// <summary>
/// Calls the coach model through OpenRouter's OpenAI-compatible chat completions endpoint. Key from
/// <c>OpenRouter:ApiKey</c> (user-secrets in development); model from <c>OpenRouter:Model</c>, defaulting
/// to Claude Haiku 5.5 for the demo. Swapping to a stronger model is a config change.
/// </summary>
public class OpenRouterCoachLlm(HttpClient http, IConfiguration config, ILogger<OpenRouterCoachLlm> logger) : ICoachLlm
{
    public const string DefaultModel = "anthropic/claude-haiku-5.5";
    private const string Endpoint = "https://openrouter.ai/api/v1/chat/completions";

    public string Model => config["OpenRouter:Model"] is { Length: > 0 } m ? m : DefaultModel;

    private string? ReasoningEffort =>
        config["OpenRouter:ReasoningEffort"] is { Length: > 0 } e && !e.Equals("none", StringComparison.OrdinalIgnoreCase)
            ? e
            : null;

    public async Task<string> CompleteAsync(string systemPrompt, string userPrompt, CancellationToken ct = default)
    {
        var apiKey = config["OpenRouter:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new CoachLlmException("The coach isn't configured: set OpenRouter:ApiKey.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Headers.Add("X-Title", "Bryk");
        request.Content = JsonContent.Create(new
        {
            model = Model,
            temperature = 0.4,
            // Reasoning models can spend the whole budget thinking. Default: thinking off, which keeps a review
            // to seconds; set OpenRouter:ReasoningEffort (minimal/low/medium/high) to turn it back on.
            max_tokens = 8000,
            reasoning = ReasoningEffort is { } effort ? (object)new { effort } : new { enabled = false },
            response_format = new { type = "json_object" },
            messages = new object[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = userPrompt },
            },
        });

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new CoachLlmException("Couldn't reach the coach model. Check the connection and try again.", ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                var status = (int)response.StatusCode;
                throw new CoachLlmException(status switch
                {
                    401 or 403 => "The coach model rejected the API key.",
                    402 => "The OpenRouter account is out of credit.",
                    429 => "The coach model is rate-limited. Try again in a minute.",
                    _ => $"The coach model returned an error ({status}).",
                });
            }

            var raw = await response.Content.ReadAsStringAsync(ct);
            ChatResponse? body;
            try { body = JsonSerializer.Deserialize<ChatResponse>(raw); }
            catch (JsonException ex) { throw new CoachLlmException("The coach model returned an unreadable reply.", ex); }
            var choice = body?.Choices?.FirstOrDefault();
            var text = choice?.Message?.Content;
            logger.LogInformation("Coach LLM {Model}: finish={Finish}, chars={Chars}, usage={Usage}",
                Model, choice?.FinishReason, text?.Length ?? 0, body?.Usage?.ToString());
            if (string.IsNullOrWhiteSpace(text))
            {
                throw new CoachLlmException(choice?.FinishReason == "length"
                    ? "The coach ran out of room before answering. Try again."
                    : "The coach model returned an empty reply.");
            }
            return text;
        }
    }

    private sealed class ChatResponse
    {
        [JsonPropertyName("choices")] public List<Choice>? Choices { get; set; }
        [JsonPropertyName("usage")] public JsonElement? Usage { get; set; }
    }

    private sealed class Choice
    {
        [JsonPropertyName("message")] public Message? Message { get; set; }
        [JsonPropertyName("finish_reason")] public string? FinishReason { get; set; }
    }

    private sealed class Message
    {
        [JsonPropertyName("content")] public string? Content { get; set; }
    }
}
