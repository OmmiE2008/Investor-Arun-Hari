using System.Text.Json;

namespace Sureshot.Application.Ai;

/// <summary>One turn of a conversation sent to a language model. Role is "user" or "assistant".</summary>
public record LmTurn(string Role, string Text);

/// <summary>
/// A pluggable large language model. Every caller has a rule-based fallback, so the platform works with no model configured,
/// and a refusal, an error or an unreadable answer simply returns null.
/// </summary>
public interface ILanguageModel
{
    bool IsConfigured { get; }
    /// <summary>Short engine name stored with results, e.g. "claude" or "rules".</summary>
    string Engine { get; }
    Task<string?> CompleteAsync(string system, IReadOnlyList<LmTurn> turns, int maxTokens, CancellationToken ct);
    /// <summary>Asks for JSON that matches <paramref name="jsonSchema"/> (structured outputs).</summary>
    Task<JsonElement?> CompleteJsonAsync(string system, IReadOnlyList<LmTurn> turns, string jsonSchema, int maxTokens, CancellationToken ct);
}

public sealed class NoLanguageModel : ILanguageModel
{
    public bool IsConfigured => false;
    public string Engine => "rules";
    public Task<string?> CompleteAsync(string system, IReadOnlyList<LmTurn> turns, int maxTokens, CancellationToken ct) => Task.FromResult<string?>(null);
    public Task<JsonElement?> CompleteJsonAsync(string system, IReadOnlyList<LmTurn> turns, string jsonSchema, int maxTokens, CancellationToken ct) =>
        Task.FromResult<JsonElement?>(null);
}

/// <summary>Turns recorded speech into text. Pluggable; with none configured the device's own speech-to-text supplies the transcript.</summary>
public interface ISpeechTranscriber
{
    bool IsConfigured { get; }
    Task<string?> TranscribeAsync(Stream audio, string contentType, string locale, CancellationToken ct);
}

public sealed class NoSpeechTranscriber : ISpeechTranscriber
{
    public bool IsConfigured => false;
    public Task<string?> TranscribeAsync(Stream audio, string contentType, string locale, CancellationToken ct) => Task.FromResult<string?>(null);
}
