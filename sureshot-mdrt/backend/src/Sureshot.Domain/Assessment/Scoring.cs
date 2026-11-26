using System.Text.Json;

namespace Sureshot.Domain.Assessment;

/// <summary>
/// Rubric v1. Knowledge and scenario questions score right/wrong; ratings and frequency scales map to 0-100;
/// numeric business answers are stored as a self-reported baseline and never scored; other types are context only.
/// </summary>
public static class Scoring
{
    public const string RubricVersion = "1";

    public static bool IsScored(QuestionType t) => t is QuestionType.Knowledge or QuestionType.Scenario or QuestionType.Rating or QuestionType.Frequency;

    public static decimal? ScoreAnswer(Question q, JsonElement value)
    {
        if (value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return null;
        decimal? raw = q.Type switch
        {
            QuestionType.Knowledge or QuestionType.Scenario when value.ValueKind == JsonValueKind.String =>
                string.Equals(value.GetString(), q.CorrectAnswer, StringComparison.Ordinal) ? 100 : 0,
            QuestionType.Rating when value.ValueKind == JsonValueKind.Number =>
                Math.Round((value.GetDecimal() - (q.Min ?? 1)) / ((q.Max ?? 5) - (q.Min ?? 1)) * 100, 1),
            QuestionType.Frequency when value.ValueKind == JsonValueKind.String => FrequencyScore(q, value.GetString()!),
            _ => null,
        };
        if (raw is null) return null;
        return q.ReverseScored && q.Type is QuestionType.Rating or QuestionType.Frequency ? 100 - raw : raw;
    }

    private static decimal? FrequencyScore(Question q, string v)
    {
        var options = q.Options.OrderBy(o => o.Order).ToList();
        var idx = options.FindIndex(o => o.Value == v);
        if (idx < 0 || options.Count < 2) return null;
        return Math.Round(100m * idx / (options.Count - 1), 1);
    }

    /// <summary>Whether a question is shown given the answers so far (conditions refer to codes in the same version).</summary>
    public static bool IsVisible(Question q, IReadOnlyDictionary<string, JsonElement> answersByCode)
    {
        if (q.Condition is null) return true;
        answersByCode.TryGetValue(q.Condition.QuestionCode, out var v);
        var actual = v.ValueKind == JsonValueKind.String ? v.GetString() :
                     v.ValueKind == JsonValueKind.Number ? v.GetRawText() : null;
        return q.Condition.Op switch
        {
            ConditionOp.Equals => actual is not null && string.Equals(actual, q.Condition.Value, StringComparison.OrdinalIgnoreCase),
            // "is not Never" shows the question once the source has any other answer.
            ConditionOp.NotEquals => actual is not null && !string.Equals(actual, q.Condition.Value, StringComparison.OrdinalIgnoreCase),
            _ => true,
        };
    }

    public record ProfileResult(List<DimensionScore> Scores, List<string> Strengths, List<string> Development, Dictionary<string, decimal> Baseline);

    public static ProfileResult BuildProfile(IReadOnlyList<Question> questions, IReadOnlyDictionary<string, JsonElement> answersByCode)
    {
        var perDim = new Dictionary<string, (List<decimal> Scores, bool Tested)>();
        var baseline = new Dictionary<string, decimal>();
        foreach (var q in questions)
        {
            if (!IsVisible(q, answersByCode) || !answersByCode.TryGetValue(q.Code, out var v)) continue;
            if (q.Type == QuestionType.Numeric && v.ValueKind == JsonValueKind.Number) baseline[q.Code] = v.GetDecimal();
            if (!IsScored(q.Type)) continue;
            var s = ScoreAnswer(q, v);
            if (s is null) continue;
            if (!perDim.TryGetValue(q.Dimension, out var d)) perDim[q.Dimension] = d = (new List<decimal>(), false);
            d.Scores.Add(s.Value);
            if (q.Type is QuestionType.Knowledge or QuestionType.Scenario) perDim[q.Dimension] = (d.Scores, true);
        }
        var scores = perDim
            .Select(kv => new DimensionScore(kv.Key, Math.Round(kv.Value.Scores.Average(), 0), kv.Value.Scores.Count,
                kv.Value.Tested ? "test-based" : "self-reported"))
            .OrderByDescending(s => s.Score).ThenBy(s => s.Dimension).ToList();
        var eligible = scores.Where(s => s.ScoredAnswers >= 2).ToList();
        var strengths = eligible.Take(3).Select(s => s.Dimension).ToList();
        var development = eligible.OrderBy(s => s.Score).ThenBy(s => s.Dimension).Take(3)
            .Where(s => !strengths.Contains(s.Dimension) || eligible.Count < 4).Select(s => s.Dimension).ToList();
        return new ProfileResult(scores, strengths, development, baseline);
    }
}
