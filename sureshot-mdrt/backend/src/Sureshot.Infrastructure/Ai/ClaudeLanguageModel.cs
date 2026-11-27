using System.Text.Json;
using Anthropic;
using Anthropic.Models.Messages;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sureshot.Application.Ai;

namespace Sureshot.Infrastructure.Ai;

/// <summary>Configuration section "Ai". The key comes from configuration or the ANTHROPIC_API_KEY environment variable, never from code.</summary>
public class AiOptions
{
    public const string Section = "Ai";
    public string? ApiKey { get; set; }
    public string Model { get; set; } = "claude-opus-5-5";
    /// <summary>low, medium or high. Medium keeps role-play replies quick.</summary>
    public string Effort { get; set; } = "medium";
}

/// <summary>Claude through the official Anthropic C# SDK. Returns null on refusal or error so callers fall back to rules.</summary>
public sealed class ClaudeLanguageModel(IOptions<AiOptions> options, ILogger<ClaudeLanguageModel> log) : ILanguageModel, IDisposable
{
    private readonly AiOptions _o = options.Value;
    private AnthropicClient? _client;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_o.ApiKey);
    public string Engine => "claude";

    private AnthropicClient Client => _client ??= new AnthropicClient { ApiKey = _o.ApiKey! };

    private Effort EffortLevel => _o.Effort?.ToLowerInvariant() switch { "low" => Effort.Low, "high" => Effort.High, _ => Effort.Medium };

    private MessageCreateParams Build(string system, IReadOnlyList<LmTurn> turns, int maxTokens, OutputConfig config) => new()
    {
        Model = _o.Model,
        MaxTokens = maxTokens,
        System = system,
        OutputConfig = config,
        Messages = turns.Select(t => t.Role == "assistant"
            ? (MessageParam)new AssistantMessageParam { Content = t.Text }
            : new UserMessageParam { Content = t.Text }).ToList(),
    };

    private async Task<string?> RunAsync(MessageCreateParams p, CancellationToken ct)
    {
        if (!IsConfigured) return null;
        try
        {
            var res = await Client.Messages.Create(p, ct);
            if (res.StopReason == "refusal") { log.LogInformation("Language model declined a request."); return null; }
            var text = string.Concat(res.Content.Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text)).Trim();
            return text.Length == 0 ? null : text;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Language model call failed; using the rule-based fallback.");
            return null;
        }
    }

    public Task<string?> CompleteAsync(string system, IReadOnlyList<LmTurn> turns, int maxTokens, CancellationToken ct) =>
        RunAsync(Build(system, turns, maxTokens, new OutputConfig { Effort = EffortLevel }), ct);

    public async Task<JsonElement?> CompleteJsonAsync(string system, IReadOnlyList<LmTurn> turns, string jsonSchema, int maxTokens, CancellationToken ct)
    {
        var schema = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(jsonSchema)!;
        var text = await RunAsync(Build(system, turns, maxTokens, new OutputConfig { Effort = EffortLevel, Format = new JsonOutputFormat { Schema = schema } }), ct);
        if (text is null) return null;
        try { return JsonDocument.Parse(text).RootElement.Clone(); }
        catch (JsonException) { log.LogWarning("Language model returned unreadable JSON."); return null; }
    }

    public void Dispose() => (_client as IDisposable)?.Dispose();
}
