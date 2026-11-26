using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Domain.Assessment;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Programme;

namespace Sureshot.Application.Assessment;

public record AssignmentDto(Guid Id, Guid CohortId, string CohortName, DateOnly? DueDate, int Agents, int Started, int Submitted);
public record SaveAssignmentRequest(Guid CohortId, DateOnly? DueDate);
public record AttemptRow(Guid AgentId, string AgentName, string? CohortName, Guid? AttemptId, string State, int Percent, DateTimeOffset? SubmittedAt, bool Reopened);
public record AnswerView(string Code, string Text, QuestionType Type, JsonElement? Value, bool Sensitive, decimal? Score);
public record SectionAnswers(int Number, string Title, bool Restricted, bool Hidden, List<AnswerView> Answers);
public record AgentAssessmentView(Guid AgentId, string AgentName, Guid? AttemptId, string State, int Version, DateTimeOffset? SubmittedAt,
    List<SectionAnswers> Sections, ProfileDto? Profile, List<PriorAttempt> History);
public record PriorAttempt(Guid Id, string Status, DateTimeOffset StartedAt, DateTimeOffset? SubmittedAt, string? ReopenReason);
public record ReopenRequest(string Reason);
public record DimensionAverage(string Dimension, decimal Average, int Agents);
public record ChoiceDistribution(string Code, string Text, int Responses, Dictionary<string, int>? Counts);
public record AssessmentAnalytics(int Agents, int Started, int Submitted, List<DimensionAverage> Dimensions, List<ChoiceDistribution> Questions);
public record CoachingRuleDto(Guid? Id, string Dimension, decimal BelowScore, string Recommendation, bool IsActive);

/// <summary>Admin side: assign, track completion, reopen with a reason, read answers within scope, and cohort analytics.</summary>
public class AssessmentAdminService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit, AssessmentService assessments)
{
    /// <summary>Groups smaller than this are not shown in analytics, so individual answers cannot be inferred.</summary>
    public const int MinGroupSize = 5;

    public async Task<List<AssignmentDto>> ListAssignmentsAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.AssessmentView, ct);
        var visible = await access.VisibleCohortIdsAsync(me, Permissions.AssessmentView, ct);
        var q = db.AssessmentAssignments.AsNoTracking().AsQueryable();
        if (visible is not null) q = q.Where(a => visible.Contains(a.CohortId));
        var rows = await q.Join(db.Cohorts, a => a.CohortId, c => c.Id, (a, c) => new
            {
                a.Id, a.CohortId, CohortName = c.Name, a.DueDate,
                Agents = db.Enrolments.Count(e => e.CohortId == a.CohortId && e.Status == EnrolmentStatus.Active),
                Started = db.AssessmentAttempts.Count(t => t.AssignmentId == a.Id && t.Status != AttemptStatus.Superseded),
                Submitted = db.AssessmentAttempts.Count(t => t.AssignmentId == a.Id && t.Status == AttemptStatus.Submitted),
            })
            .OrderBy(a => a.CohortName).ToListAsync(ct);
        return rows.Select(a => new AssignmentDto(a.Id, a.CohortId, a.CohortName, a.DueDate, a.Agents, a.Started, a.Submitted)).ToList();
    }

    public async Task<AssignmentDto> SaveAssignmentAsync(SaveAssignmentRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.AssessmentConfigure, ct);
        await access.RequireCohortAsync(me, Permissions.CohortsView, req.CohortId, ct);
        if (!await db.AssessmentTemplates.AnyAsync(t => t.Code == QuestionBankService.DefaultCode && t.Status == TemplateStatus.Published, ct))
            throw AppException.Conflict("assessment.not_published", "Publish the question bank before assigning it.");
        var a = await db.AssessmentAssignments.FirstOrDefaultAsync(x => x.CohortId == req.CohortId && x.TemplateCode == QuestionBankService.DefaultCode, ct);
        if (a is null)
        {
            a = new AssessmentAssignment { CohortId = req.CohortId, CreatedAt = clock.UtcNow, CreatedBy = me };
            db.AssessmentAssignments.Add(a);
        }
        a.DueDate = req.DueDate;
        audit.Record("assessment.assigned", "assessment_assignment", a.Id, after: new { req.CohortId, req.DueDate });
        await db.SaveChangesAsync(ct);
        return (await ListAssignmentsAsync(ct)).First(x => x.Id == a.Id);
    }

    public async Task<List<AttemptRow>> ListAttemptsAsync(Guid? cohortId, string? state, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var agents = await access.VisibleAgentsAsync(me, Permissions.AssessmentView, ct);
        await access.RequirePermissionAsync(me, Permissions.AssessmentView, ct);
        if (cohortId is { } cid) agents = agents.Where(u => db.Enrolments.Any(e => e.UserId == u.Id && e.CohortId == cid));
        var rows = await agents.AsNoTracking()
            .Select(u => new
            {
                u.Id, u.FullName,
                Cohort = db.Enrolments.Where(e => e.UserId == u.Id && e.Status == EnrolmentStatus.Active).Select(e => e.Cohort!.Name).FirstOrDefault(),
                Attempt = db.AssessmentAttempts.Where(a => a.UserId == u.Id && a.Status != AttemptStatus.Superseded)
                    .Select(a => new { a.Id, a.Status, a.SubmittedAt, a.TemplateId, Reopened = a.ReopenedFromId != null, Answered = a.Answers.Count(x => x.ValueJson != "null") })
                    .FirstOrDefault(),
            })
            .OrderBy(x => x.FullName).ToListAsync(ct);
        var templateSizes = await db.AssessmentTemplates.Select(t => new { t.Id, n = t.Questions.Count }).ToDictionaryAsync(t => t.Id, t => t.n, ct);
        var result = rows.Select(r => new AttemptRow(r.Id, r.FullName, r.Cohort, r.Attempt?.Id,
            r.Attempt is null ? "not_started" : r.Attempt.Status == AttemptStatus.Submitted ? "submitted" : "in_progress",
            r.Attempt is null ? 0 : r.Attempt.Status == AttemptStatus.Submitted ? 100 :
                Math.Min(99, (int)Math.Round(100.0 * r.Attempt.Answered / Math.Max(1, templateSizes.GetValueOrDefault(r.Attempt.TemplateId) * 0.85))),
            r.Attempt?.SubmittedAt, r.Attempt?.Reopened ?? false)).ToList();
        return state is null ? result : result.Where(r => r.State == state).ToList();
    }

    /// <summary>Restricted sections (personal circumstances, confidence) are visible only to the Super Admin and the agent's assigned staff.</summary>
    private async Task<bool> CanSeeRestrictedAsync(Guid me, Guid agentId, CancellationToken ct) =>
        await access.IsSuperAdminAsync(me, ct) || await db.AgentAssignments.AnyAsync(a => a.StaffUserId == me && a.AgentUserId == agentId, ct);

    public async Task<AgentAssessmentView> GetAgentAsync(Guid agentId, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var agent = await access.RequireAgentAsync(me, Permissions.AssessmentView, agentId, ct);
        var all = await db.AssessmentAttempts.AsNoTracking().Include(a => a.Answers).Where(a => a.UserId == agentId)
            .OrderByDescending(a => a.StartedAt).ToListAsync(ct);
        var live = all.FirstOrDefault(a => a.Status != AttemptStatus.Superseded);
        var history = all.Select(a => new PriorAttempt(a.Id, a.Status.ToString(), a.StartedAt, a.SubmittedAt, a.ReopenReason)).ToList();
        if (live is null) return new AgentAssessmentView(agentId, agent.FullName, null, "not_started", 0, null, new(), null, history);

        var t = await assessments.LoadTemplateAsync(live.TemplateId, ct);
        var restrictedOk = await CanSeeRestrictedAsync(me, agentId, ct);
        var answers = live.Answers.ToDictionary(a => a.QuestionCode, a => JsonDocument.Parse(a.ValueJson).RootElement.Clone());
        var sections = t.Sections.OrderBy(s => s.Number).Select(s =>
        {
            var hidden = s.Restricted && !restrictedOk;
            var qs = hidden ? new List<AnswerView>() : AssessmentService.Ordered(t).Where(q => q.SectionId == s.Id && Scoring.IsVisible(q, answers))
                .Select(q =>
                {
                    JsonElement? v = answers.TryGetValue(q.Code, out var a) ? a : null;
                    return new AnswerView(q.Code, q.Text, q.Type, v, q.Sensitive, v is { } val ? Scoring.ScoreAnswer(q, val) : null);
                }).ToList();
            return new SectionAnswers(s.Number, s.Title, s.Restricted, hidden, qs);
        }).ToList();
        var profile = await db.SkillProfiles.AsNoTracking().Where(p => p.AttemptId == live.Id).Select(p => AssessmentService.ToDto(p)).FirstOrDefaultAsync(ct);
        audit.Record("assessment.viewed", "user", agentId);
        await db.SaveChangesAsync(ct);
        return new AgentAssessmentView(agentId, agent.FullName, live.Id, live.Status == AttemptStatus.Submitted ? "submitted" : "in_progress",
            t.Version, live.SubmittedAt, sections, profile, history);
    }

    /// <summary>Reopens a submitted assessment. The submitted copy is kept as history; the agent edits a new copy.</summary>
    public async Task<Guid> ReopenAsync(Guid attemptId, string reason, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        if (string.IsNullOrWhiteSpace(reason)) throw AppException.Validation("reason.required", "Give a reason for reopening.");
        var attempt = await db.AssessmentAttempts.Include(a => a.Answers).FirstOrDefaultAsync(a => a.Id == attemptId, ct) ?? throw AppException.NotFound("Attempt");
        await access.RequireAgentAsync(me, Permissions.AssessmentReopen, attempt.UserId, ct);
        if (attempt.Status != AttemptStatus.Submitted) throw AppException.Conflict("attempt.not_submitted", "Only a submitted assessment can be reopened.");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        attempt.Status = AttemptStatus.Superseded;
        await db.SaveChangesAsync(ct);
        var copy = new AssessmentAttempt
        {
            UserId = attempt.UserId, AssignmentId = attempt.AssignmentId, TemplateId = attempt.TemplateId, StartedAt = clock.UtcNow,
            ReopenedFromId = attempt.Id, ReopenReason = reason.Trim(), LastQuestionCode = attempt.LastQuestionCode,
        };
        foreach (var a in attempt.Answers)
            copy.Answers.Add(new Answer { AttemptId = copy.Id, QuestionId = a.QuestionId, QuestionCode = a.QuestionCode, ValueJson = a.ValueJson, UpdatedAt = a.UpdatedAt });
        db.AssessmentAttempts.Add(copy);
        audit.Record("assessment.reopened", "assessment_attempt", attempt.Id, reason, after: new { newAttemptId = copy.Id });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return copy.Id;
    }

    public async Task<AssessmentAnalytics> AnalyticsAsync(Guid? cohortId, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.AssessmentView, ct);
        var agents = await access.VisibleAgentsAsync(me, Permissions.AssessmentView, ct);
        if (cohortId is { } cid) agents = agents.Where(u => db.Enrolments.Any(e => e.UserId == u.Id && e.CohortId == cid && e.Status == EnrolmentStatus.Active));
        var agentIds = await agents.Select(u => u.Id).ToListAsync(ct);
        var attempts = await db.AssessmentAttempts.AsNoTracking().Include(a => a.Answers)
            .Where(a => agentIds.Contains(a.UserId) && a.Status != AttemptStatus.Superseded).ToListAsync(ct);
        var submitted = attempts.Where(a => a.Status == AttemptStatus.Submitted).ToList();
        var submittedIds = submitted.Select(a => a.Id).ToList();
        var profiles = await db.SkillProfiles.AsNoTracking().Where(p => submittedIds.Contains(p.AttemptId)).ToListAsync(ct);

        var dims = profiles.SelectMany(p => p.Scores).GroupBy(s => s.Dimension)
            .Where(g => g.Count() >= MinGroupSize)
            .Select(g => new DimensionAverage(g.Key, Math.Round(g.Average(s => s.Score), 0), g.Count()))
            .OrderBy(d => d.Average).ToList();

        var questions = new List<ChoiceDistribution>();
        var templateId = submitted.Select(a => a.TemplateId).GroupBy(x => x).OrderByDescending(g => g.Count()).Select(g => (Guid?)g.Key).FirstOrDefault();
        if (templateId is { } tid)
        {
            var t = await assessments.LoadTemplateAsync(tid, ct);
            var restrictedSections = t.Sections.Where(s => s.Restricted).Select(s => s.Id).ToHashSet();
            foreach (var q in AssessmentService.Ordered(t).Where(q => !q.Sensitive && !restrictedSections.Contains(q.SectionId) &&
                                                                     q.Type is QuestionType.SingleChoice or QuestionType.YesNo or QuestionType.Frequency or QuestionType.MultipleChoice or QuestionType.Rating))
            {
                var values = submitted.Where(a => a.TemplateId == tid).SelectMany(a => a.Answers.Where(x => x.QuestionId == q.Id))
                    .Select(x => JsonDocument.Parse(x.ValueJson).RootElement).Where(v => v.ValueKind != JsonValueKind.Null).ToList();
                var flat = values.SelectMany(v => v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Select(e => e.ToString()) : new[] { v.ToString() }).ToList();
                var counts = values.Count >= MinGroupSize ? flat.GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count()) : null;
                questions.Add(new ChoiceDistribution(q.Code, q.Text, values.Count, counts));
            }
        }
        return new AssessmentAnalytics(agentIds.Count, attempts.Count, submitted.Count, dims, questions);
    }

    public async Task<List<CoachingRuleDto>> ListRulesAsync(CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.AssessmentView, ct);
        return await db.CoachingRules.AsNoTracking().OrderBy(r => r.Dimension).ThenBy(r => r.BelowScore)
            .Select(r => new CoachingRuleDto(r.Id, r.Dimension, r.BelowScore, r.Recommendation, r.IsActive)).ToListAsync(ct);
    }

    /// <summary>Replaces the whole rule list in one save, so the screen is a single editable table.</summary>
    public async Task<List<CoachingRuleDto>> SaveRulesAsync(List<CoachingRuleDto> rules, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.AssessmentConfigure, ct);
        foreach (var r in rules)
        {
            if (string.IsNullOrWhiteSpace(r.Dimension) || string.IsNullOrWhiteSpace(r.Recommendation))
                throw AppException.Validation("rule.invalid", "Each rule needs a dimension and a recommendation.");
            if (r.BelowScore is < 0 or > 100) throw AppException.Validation("rule.invalid", "Thresholds are from 0 to 100.");
        }
        var before = await ListRulesAsync(ct);
        db.CoachingRules.RemoveRange(await db.CoachingRules.ToListAsync(ct));
        foreach (var r in rules)
            db.CoachingRules.Add(new CoachingRule { Dimension = r.Dimension.Trim(), BelowScore = r.BelowScore, Recommendation = r.Recommendation.Trim(), IsActive = r.IsActive });
        audit.Record("assessment.rules_saved", "coaching_rules", null, before: before, after: rules);
        await db.SaveChangesAsync(ct);
        return await ListRulesAsync(ct);
    }
}
