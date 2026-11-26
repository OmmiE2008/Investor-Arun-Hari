using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Common;
using Sureshot.Application.Programme;
using Sureshot.Domain.Assessment;

namespace Sureshot.Application.Assessment;

public record AgentOption(string Value, string Label);
public record AgentQuestion(string Code, int Section, QuestionType Type, string Text, string? WhyWeAsk, bool Required, bool Sensitive,
    QuestionCondition? Condition, decimal? Min, decimal? Max, List<AgentOption> Options);
public record AgentSection(int Number, string Title, string? Description, bool AllOptional, bool Restricted);
public record Progress(int Answered, int Visible, int RequiredMissing, int Percent);
public record MyAssessment(bool Assigned, DateOnly? DueDate, Guid? AttemptId, AttemptStatus? Status, string? ResumeAt,
    List<AgentSection> Sections, List<AgentQuestion> Questions, Dictionary<string, JsonElement> Answers, Progress? Progress, ProfileDto? Profile);
public record SaveAnswerRequest(JsonElement Value);
public record SaveAnswerResult(Progress Progress, string? NextCode);
public record ProfileDto(Guid Id, DateTimeOffset GeneratedAt, List<DimensionScore> Scores, List<string> Strengths, List<string> DevelopmentAreas,
    List<string> Recommendations, Dictionary<string, decimal> Baseline, string RubricVersion);

/// <summary>The agent's side: answer one question at a time with autosave, resume anywhere, submit once.</summary>
public class AssessmentService(IAppDbContext db, ICurrentUser current, IClock clock, EnrolmentLookup enrolments, AuditService audit)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<MyAssessment> GetMineAsync(string? locale, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == me, ct);
        var lang = locale ?? user.Locale;
        var enrolment = await enrolments.RequireActiveAsync(me, ct);
        var assignment = await db.AssessmentAssignments.AsNoTracking()
            .FirstOrDefaultAsync(a => a.CohortId == enrolment.CohortId && a.TemplateCode == QuestionBankService.DefaultCode, ct);
        if (assignment is null) return new MyAssessment(false, null, null, null, null, new(), new(), new(), null, null);

        var attempt = await db.AssessmentAttempts.AsNoTracking().Include(a => a.Answers)
            .FirstOrDefaultAsync(a => a.UserId == me && a.AssignmentId == assignment.Id && a.Status != AttemptStatus.Superseded, ct);
        var templateId = attempt?.TemplateId ?? await PublishedTemplateIdAsync(ct);
        if (templateId is null) return new MyAssessment(false, assignment.DueDate, null, null, null, new(), new(), new(), null, null);

        var t = await LoadTemplateAsync(templateId.Value, ct);
        var answers = attempt?.Answers.ToDictionary(a => a.QuestionCode, a => JsonDocument.Parse(a.ValueJson).RootElement.Clone()) ?? new();
        ProfileDto? profile = null;
        if (attempt?.Status == AttemptStatus.Submitted)
            profile = await db.SkillProfiles.AsNoTracking().Where(p => p.AttemptId == attempt.Id).Select(p => ToDto(p)).FirstOrDefaultAsync(ct);

        return new MyAssessment(true, assignment.DueDate, attempt?.Id, attempt?.Status, attempt?.LastQuestionCode,
            t.Sections.OrderBy(s => s.Number).Select(s => new AgentSection(s.Number, Localise(s.Title, s.TitleI18n, lang), s.Description, s.AllOptional, s.Restricted)).ToList(),
            Ordered(t).Select(q => new AgentQuestion(q.Code, t.Sections.First(s => s.Id == q.SectionId).Number, q.Type, Localise(q.Text, q.TextI18n, lang), q.WhyWeAsk,
                q.Required, q.Sensitive, q.Condition, q.Min, q.Max,
                q.Options.OrderBy(o => o.Order).Select(o => new AgentOption(o.Value, Localise(o.Value, o.LabelI18n, lang))).ToList())).ToList(),
            answers, attempt is null ? null : ComputeProgress(t, answers), profile);
    }

    public async Task<Guid> StartAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var enrolment = await enrolments.RequireActiveAsync(me, ct);
        var assignment = await db.AssessmentAssignments
            .FirstOrDefaultAsync(a => a.CohortId == enrolment.CohortId && a.TemplateCode == QuestionBankService.DefaultCode, ct)
            ?? throw AppException.NotFound("Assessment");
        var existing = await db.AssessmentAttempts.FirstOrDefaultAsync(a => a.UserId == me && a.AssignmentId == assignment.Id && a.Status != AttemptStatus.Superseded, ct);
        if (existing is not null) return existing.Id;
        var templateId = await PublishedTemplateIdAsync(ct) ?? throw AppException.NotFound("Assessment");
        var attempt = new AssessmentAttempt { UserId = me, AssignmentId = assignment.Id, TemplateId = templateId, StartedAt = clock.UtcNow };
        db.AssessmentAttempts.Add(attempt);
        audit.Record("assessment.started", "assessment_attempt", attempt.Id);
        await db.SaveChangesAsync(ct);
        return attempt.Id;
    }

    public async Task<SaveAnswerResult> SaveAnswerAsync(Guid attemptId, string code, JsonElement value, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var attempt = await db.AssessmentAttempts.Include(a => a.Answers).FirstOrDefaultAsync(a => a.Id == attemptId && a.UserId == me, ct)
                      ?? throw AppException.NotFound("Attempt");
        if (attempt.Status != AttemptStatus.InProgress)
            throw AppException.Conflict("attempt.submitted", "This assessment is already submitted. Ask your admin to reopen it if something needs changing.");
        var t = await LoadTemplateAsync(attempt.TemplateId, ct);
        var q = t.Questions.FirstOrDefault(x => x.Code.Equals(code, StringComparison.OrdinalIgnoreCase)) ?? throw AppException.NotFound("Question");
        var normalised = ValidateValue(q, value);

        var row = attempt.Answers.FirstOrDefault(a => a.QuestionId == q.Id);
        if (row is null)
        {
            row = new Answer { AttemptId = attempt.Id, QuestionId = q.Id, QuestionCode = q.Code };
            db.Answers.Add(row);
        }
        row.ValueJson = normalised;
        row.UpdatedAt = clock.UtcNow;
        attempt.LastQuestionCode = q.Code;
        await db.SaveChangesAsync(ct);

        var answers = attempt.Answers.DistinctBy(a => a.Id).ToDictionary(a => a.QuestionCode, a => JsonDocument.Parse(a.ValueJson).RootElement.Clone());
        if (!answers.ContainsKey(q.Code)) answers[q.Code] = JsonDocument.Parse(row.ValueJson).RootElement.Clone();
        var ordered = Ordered(t).ToList();
        var next = ordered.SkipWhile(x => x.Id != q.Id).Skip(1).FirstOrDefault(x => Scoring.IsVisible(x, answers));
        return new SaveAnswerResult(ComputeProgress(t, answers), next?.Code);
    }

    /// <summary>Submitting twice returns the same profile; nothing is created twice.</summary>
    public async Task<ProfileDto> SubmitAsync(Guid attemptId, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var attempt = await db.AssessmentAttempts.Include(a => a.Answers).FirstOrDefaultAsync(a => a.Id == attemptId && a.UserId == me, ct)
                      ?? throw AppException.NotFound("Attempt");
        if (attempt.Status == AttemptStatus.Submitted)
            return await db.SkillProfiles.AsNoTracking().Where(p => p.AttemptId == attempt.Id).Select(p => ToDto(p)).FirstAsync(ct);
        if (attempt.Status != AttemptStatus.InProgress) throw AppException.NotFound("Attempt");

        var t = await LoadTemplateAsync(attempt.TemplateId, ct);
        var answers = attempt.Answers.ToDictionary(a => a.QuestionCode, a => JsonDocument.Parse(a.ValueJson).RootElement.Clone());
        var missing = MissingRequired(t, answers);
        if (missing.Count > 0)
            throw AppException.Validation("attempt.incomplete", $"{missing.Count} required question(s) still need an answer.", new { missing });

        attempt.Status = AttemptStatus.Submitted;
        attempt.SubmittedAt = clock.UtcNow;
        var profile = await BuildProfileAsync(attempt, t, answers, ct);
        db.SkillProfiles.Add(profile);
        audit.Record("assessment.submitted", "assessment_attempt", attempt.Id, after: new { answers = answers.Count });
        await db.SaveChangesAsync(ct);
        return ToDto(profile);
    }

    public async Task<ProfileDto?> GetMyProfileAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        return await db.SkillProfiles.AsNoTracking().Where(p => p.UserId == me).OrderByDescending(p => p.GeneratedAt).Select(p => ToDto(p)).FirstOrDefaultAsync(ct);
    }

    internal async Task<AgentSkillProfile> BuildProfileAsync(AssessmentAttempt attempt, AssessmentTemplate t, Dictionary<string, JsonElement> answers, CancellationToken ct)
    {
        var result = Scoring.BuildProfile(t.Questions, answers);
        var rules = await db.CoachingRules.AsNoTracking().Where(r => r.IsActive).ToListAsync(ct);
        var recs = result.Scores
            .SelectMany(s => rules.Where(r => r.Dimension.Equals(s.Dimension, StringComparison.OrdinalIgnoreCase) && s.Score < r.BelowScore).Select(r => r.Recommendation))
            .Distinct().ToList();
        return new AgentSkillProfile
        {
            UserId = attempt.UserId, AttemptId = attempt.Id, Scores = result.Scores, Strengths = result.Strengths,
            DevelopmentAreas = result.Development, Recommendations = recs, Baseline = result.Baseline,
            RubricVersion = Scoring.RubricVersion, GeneratedAt = clock.UtcNow,
        };
    }

    internal async Task<AssessmentTemplate> LoadTemplateAsync(Guid id, CancellationToken ct) =>
        await db.AssessmentTemplates.AsNoTracking().Include(t => t.Sections).Include(t => t.Questions).ThenInclude(q => q.Options)
            .FirstAsync(t => t.Id == id, ct);

    private async Task<Guid?> PublishedTemplateIdAsync(CancellationToken ct) =>
        await db.AssessmentTemplates.Where(t => t.Code == QuestionBankService.DefaultCode && t.Status == TemplateStatus.Published)
            .Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct);

    public static IEnumerable<Question> Ordered(AssessmentTemplate t)
    {
        var num = t.Sections.ToDictionary(s => s.Id, s => s.Number);
        return t.Questions.OrderBy(q => num.GetValueOrDefault(q.SectionId)).ThenBy(q => q.Order);
    }

    public static List<string> MissingRequired(AssessmentTemplate t, IReadOnlyDictionary<string, JsonElement> answers) =>
        Ordered(t).Where(q => q.Required && Scoring.IsVisible(q, answers) &&
                              (!answers.TryGetValue(q.Code, out var v) || v.ValueKind == JsonValueKind.Null ||
                               (v.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(v.GetString())) ||
                               (v.ValueKind == JsonValueKind.Array && v.GetArrayLength() == 0)))
            .Select(q => q.Code).ToList();

    public static Progress ComputeProgress(AssessmentTemplate t, IReadOnlyDictionary<string, JsonElement> answers)
    {
        var visible = t.Questions.Where(q => Scoring.IsVisible(q, answers)).ToList();
        var answered = visible.Count(q => answers.TryGetValue(q.Code, out var v) && v.ValueKind != JsonValueKind.Null);
        var missing = MissingRequired(t, answers).Count;
        return new Progress(answered, visible.Count, missing, visible.Count == 0 ? 0 : (int)Math.Round(100.0 * answered / visible.Count));
    }

    /// <summary>Checks an answer against its question type and returns the JSON to store.</summary>
    public static string ValidateValue(Question q, JsonElement v)
    {
        if (v.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return "null";
        AppException Bad(string msg) => AppException.Validation("answer.invalid", msg);
        var values = q.Options.Select(o => o.Value).ToHashSet();
        switch (q.Type)
        {
            case QuestionType.ShortText or QuestionType.LongText:
                if (v.ValueKind != JsonValueKind.String) throw Bad("Type an answer.");
                var s = v.GetString()!.Trim();
                if (s.Length > (q.Type == QuestionType.ShortText ? 300 : 4000)) throw Bad("That answer is too long.");
                return JsonSerializer.Serialize(s, Json);
            case QuestionType.SingleChoice or QuestionType.YesNo or QuestionType.Frequency or QuestionType.Knowledge or QuestionType.Scenario:
                if (v.ValueKind != JsonValueKind.String || !values.Contains(v.GetString()!)) throw Bad("Pick one of the options.");
                return JsonSerializer.Serialize(v.GetString(), Json);
            case QuestionType.MultipleChoice:
                if (v.ValueKind != JsonValueKind.Array) throw Bad("Pick one or more options.");
                var picked = v.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? x.GetString()! : "").Distinct().ToList();
                if (picked.Any(p => !values.Contains(p))) throw Bad("Pick from the options shown.");
                return JsonSerializer.Serialize(picked, Json);
            case QuestionType.Numeric or QuestionType.Rating:
                if (v.ValueKind != JsonValueKind.Number || !v.TryGetDecimal(out var n)) throw Bad("Enter a number.");
                if (q.Min is { } min && n < min || q.Max is { } max && n > max) throw Bad($"Enter a number from {q.Min} to {q.Max}.");
                if (q.Type == QuestionType.Rating && n != Math.Floor(n)) throw Bad("Pick a whole number.");
                return n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            default:
                throw Bad("Unsupported question type.");
        }
    }

    public static string Localise(string en, Dictionary<string, string> i18n, string locale) =>
        locale != "en" && i18n.TryGetValue(locale, out var t) && !string.IsNullOrWhiteSpace(t) ? t : en;

    public static ProfileDto ToDto(AgentSkillProfile p) =>
        new(p.Id, p.GeneratedAt, p.Scores, p.Strengths, p.DevelopmentAreas, p.Recommendations, p.Baseline, p.RubricVersion);
}
