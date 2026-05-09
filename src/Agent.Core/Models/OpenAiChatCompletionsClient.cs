using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Agent.Core.Configuration;
using Agent.Core.Runtime;

namespace Agent.Core.Models;

public sealed class OpenAiChatCompletionsClient : IModelClient
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly HttpClient _httpClient;
    private readonly AgentConfiguration _configuration;

    public OpenAiChatCompletionsClient(HttpClient httpClient, AgentConfiguration configuration)
    {
        _httpClient = httpClient;
        _configuration = configuration;
    }

    public async IAsyncEnumerable<ModelStreamEvent> StreamChatAsync(
        ChatCompletionRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var validationError = ValidateConfiguration(request);

        if (validationError is not null)
        {
            yield return new ModelError(validationError);
            yield break;
        }

        var endpoint = BuildChatCompletionsEndpoint(_configuration.ApiBaseUrl!);
        var payload = BuildPayload(request);

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, endpoint);
        httpRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        var apiKey = ReadApiKey();
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }

        var json = JsonSerializer.Serialize(payload, SerializerOptions);
        httpRequest.Content = new StringContent(json, Encoding.UTF8, "application/json");

        using var response = await _httpClient.SendAsync(
            httpRequest,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            yield return new ModelError(
                $"Model request failed with HTTP {(int)response.StatusCode}: {RedactForError(body)}",
                (int)response.StatusCode);
            yield break;
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream);

        while (!reader.EndOfStream)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var line = await reader.ReadLineAsync();
            if (string.IsNullOrWhiteSpace(line) || !line.StartsWith("data:", StringComparison.Ordinal))
            {
                continue;
            }

            var data = line["data:".Length..].Trim();

            if (string.Equals(data, "[DONE]", StringComparison.Ordinal))
            {
                yield return new ModelCompleted();
                yield break;
            }

            IReadOnlyList<ModelStreamEvent> parsedEvents;

            ModelError? parseError = null;

            try
            {
                parsedEvents = ParseDataLine(data).ToArray();
            }
            catch (JsonException ex)
            {
                parsedEvents = Array.Empty<ModelStreamEvent>();
                parseError = new ModelError($"Malformed streaming JSON: {ex.Message}");
            }

            if (parseError is not null)
            {
                yield return parseError;
                yield break;
            }

            foreach (var streamEvent in parsedEvents)
            {
                yield return streamEvent;
            }
        }
    }

    private string? ValidateConfiguration(ChatCompletionRequest request)
    {
        if (string.IsNullOrWhiteSpace(_configuration.ApiBaseUrl))
        {
            return "Missing ApiBaseUrl in configuration.";
        }

        if (string.IsNullOrWhiteSpace(request.Model))
        {
            return "Missing model in request.";
        }

        if (!string.IsNullOrWhiteSpace(_configuration.ApiKeyEnvironmentVariable)
            && string.IsNullOrWhiteSpace(ReadApiKey()))
        {
            return $"API key environment variable is not set: {_configuration.ApiKeyEnvironmentVariable}";
        }

        return null;
    }

    private string? ReadApiKey()
    {
        return string.IsNullOrWhiteSpace(_configuration.ApiKeyEnvironmentVariable)
            ? null
            : Environment.GetEnvironmentVariable(_configuration.ApiKeyEnvironmentVariable);
    }

    private static Uri BuildChatCompletionsEndpoint(string apiBaseUrl)
    {
        var trimmed = apiBaseUrl.TrimEnd('/');

        if (trimmed.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
        {
            return new Uri(trimmed, UriKind.Absolute);
        }

        return new Uri($"{trimmed}/chat/completions", UriKind.Absolute);
    }

    private static IEnumerable<ModelStreamEvent> ParseDataLine(string data)
    {
        using var document = JsonDocument.Parse(data);
        var root = document.RootElement;

        if (!root.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0)
        {
            yield break;
        }

        var choice = choices[0];
        if (!choice.TryGetProperty("delta", out var delta))
        {
            yield break;
        }

        if (delta.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String)
        {
            var text = content.GetString();
            if (!string.IsNullOrEmpty(text))
            {
                yield return new ModelTextDelta(text);
            }
        }

        if (!delta.TryGetProperty("tool_calls", out var toolCalls) || toolCalls.ValueKind != JsonValueKind.Array)
        {
            yield break;
        }

        foreach (var toolCall in toolCalls.EnumerateArray())
        {
            var index = toolCall.TryGetProperty("index", out var indexElement)
                ? indexElement.GetInt32()
                : 0;

            var id = toolCall.TryGetProperty("id", out var idElement)
                ? idElement.GetString()
                : null;

            string? name = null;
            string? argumentsDelta = null;

            if (toolCall.TryGetProperty("function", out var function))
            {
                name = function.TryGetProperty("name", out var nameElement)
                    ? nameElement.GetString()
                    : null;

                argumentsDelta = function.TryGetProperty("arguments", out var argumentsElement)
                    ? argumentsElement.GetString()
                    : null;
            }

            yield return new ModelToolCallDelta(index, id, name, argumentsDelta);
        }
    }

    private static Dictionary<string, object?> BuildPayload(ChatCompletionRequest request)
    {
        var payload = new Dictionary<string, object?>
        {
            ["model"] = request.Model,
            ["messages"] = request.Messages.Select(ToWireMessage).ToArray(),
            ["temperature"] = request.Temperature,
            ["stream"] = true
        };

        if (request.Tools is { Count: > 0 })
        {
            payload["tools"] = request.Tools.Select(ToWireTool).ToArray();
            payload["tool_choice"] = "auto";
        }

        return payload;
    }

    private static Dictionary<string, object?> ToWireMessage(ChatMessage message)
    {
        var wire = new Dictionary<string, object?>
        {
            ["role"] = message.Role,
            ["content"] = message.Content
        };

        if (!string.IsNullOrWhiteSpace(message.ToolCallId))
        {
            wire["tool_call_id"] = message.ToolCallId;
        }

        if (message.ToolCalls is { Count: > 0 })
        {
            wire["tool_calls"] = message.ToolCalls.Select(call => new Dictionary<string, object?>
            {
                ["id"] = call.Id,
                ["type"] = "function",
                ["function"] = new Dictionary<string, object?>
                {
                    ["name"] = call.Name,
                    ["arguments"] = call.ArgumentsJson
                }
            }).ToArray();
        }

        return wire;
    }

    private static Dictionary<string, object?> ToWireTool(ChatToolDefinition tool)
    {
        return new Dictionary<string, object?>
        {
            ["type"] = "function",
            ["function"] = new Dictionary<string, object?>
            {
                ["name"] = tool.Name,
                ["description"] = tool.Description,
                ["parameters"] = new Dictionary<string, object?>
                {
                    ["type"] = "object",
                    ["properties"] = tool.Parameters.ToDictionary(
                        pair => pair.Key,
                        pair => new Dictionary<string, object?>
                        {
                            ["type"] = pair.Value.Type,
                            ["description"] = pair.Value.Description
                        },
                        StringComparer.Ordinal),
                    ["required"] = tool.RequiredParameters
                }
            }
        };
    }

    private static string RedactForError(string body)
    {
        if (body.Length <= 512)
        {
            return body;
        }

        return body[..512] + "...";
    }
}
