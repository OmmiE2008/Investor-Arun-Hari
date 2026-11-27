using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Application.Programme;
using Sureshot.Domain.Goals;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Programme;

namespace Sureshot.Application.Goals;

public record MetricDto(Guid Id, Guid? CohortId, string Code, string Name, Dictionary<string, string> NameI18n, string Unit, MetricKind Kind, MetricPeriod Period,
    string Definition, bool Required, decimal Min, decimal Max, int SortOrder, bool IsActive);
public record SaveMetricRequest(Guid? CohortId, string Code, string Name, Dictionary<string, string>? NameI18n, string Unit, MetricKind Kind, MetricPeriod Period,
    string? Definition, bool Required, decimal Min, decimal Max, int SortOrder, bool IsActive);
public record GoalVersionDto(Guid Id, int Version, DateTimeOffset LockedAt, Dictionary<string, decimal> Values, Dictionary<string, decimal[]> Monthly,
    JsonElement Planner, string Declaration, bool ViaReset);
public record ResetDto(Guid Id, Guid AgentId, string AgentName, string Reason, Dictionary<string, decimal> Current, Dictionary<string, decimal> Proposed,
    ResetStatus Status, DateTimeOffset RequestedAt, string? DecisionNote, bool RequestedByAgent);
/// <summary>Planner starting rates. Sources says where each came from: "history" (the agent's own reports and verified business), "assessment" or "default".</summary>
public record PlannerDefaults(decimal? AveragePremium, decimal? CloseRate, decimal? PresentationRate, decimal? ContactRate, Dictionary<string, string>? Sources = null);
public record MyGoals(List<MetricDto> Metrics, Dictionary<string, decimal> Draft, GoalVersionDto? Current, int Versions, ResetDto? PendingReset,
    PlannerDefaults Defaults, string Declaration);
public record PlanRequest(decimal AnnualPremium, decimal AveragePremium, decimal CloseRate, decimal PresentationRate, decimal ContactRate);
public record SubmitGoalRequest(Dictionary<string, decimal> Values, bool DeclarationAccepted, PlanRequest? Plan);
public record ResetRequestInput(string Reason, Dictionary<string, decimal> Proposed);
public record GoalRegisterRow(Guid AgentId, string AgentName, string? CohortName, int? Version, DateTimeOffset? LockedAt, Dictionary<string, decimal>? Values, bool PendingReset);

/// <summary>
/// Annual goals. Agents plan and submit once; the submitted version is locked (insert-only in the database).
/// A change needs a reset request approved by an admin other than the requester; it creates a new version.
/// </summary>
public class GoalService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit, EnrolmentLookup enrolments)
{
    public const string Declaration =
        "I set these goals myself. I understand they are locked once submitted and can only be changed through an approved reset request. Figures from the planner are projections, not promises.";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<List<GoalMetricDefinition>> MetricsForCohortAsync(Guid cohortId, CancellationToken ct)
    {
        var rows = await db.GoalMetrics.AsNoTracking().Where(m => m.IsActive && (m.CohortId == null || m.CohortId == cohortId)).ToListAsync(ct);
        return rows.GroupBy(m => m.Code).Select(g => g.FirstOrDefault(m => m.CohortId != null) ?? g.First())
            .OrderBy(m => m.SortOrder).ThenBy(m => m.Name).ToList();
    }

    public async Task<MyGoals> GetMineAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var e = await enrolments.RequireActiveAsync(me, ct);
        var metrics = await MetricsForCohortAsync(e.CohortId, ct);
        var draft = await db.GoalDrafts.AsNoTracking().FirstOrDefaultAsync(d => d.EnrolmentId == e.Id, ct);
        var currentVersion = await CurrentVersionAsync(e.Id, ct);
        var versions = await db.GoalVersions.CountAsync(v => v.EnrolmentId == e.Id, ct);
        var pending = await db.GoalResetRequests.AsNoTracking().Where(r => r.EnrolmentId == e.Id && r.Status == ResetStatus.Pending).FirstOrDefaultAsync(ct);
        var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == me, ct);
        return new MyGoals(metrics.Select(ToDto).ToList(), draft?.Values ?? new(), currentVersion is null ? null : ToDto(currentVersion), versions,
            pending is null ? null : ToDto(pending, user.FullName, currentVersion?.Values ?? new(), me),
            await DefaultsAsync(me, e.Id, ct), Declaration);
    }

    /// <summary>Minimum volumes before the agent's own history replaces the assessment answers (brief: "wherever reliable data is available").</summary>
    public const int MinVerifiedPolicies = 3, MinPresentations = 10, MinMeetings = 10, MinProspects = 20;

    /// <summary>
    /// Suggests planner rates. Uses the agent's actual ratios from daily reports and verified business when there is enough data,
    /// otherwise the assessment answers, otherwise programme defaults. Each rate says which source it came from.
    /// </summary>
    private async Task<PlannerDefaults> DefaultsAsync(Guid userId, Guid enrolmentId, CancellationToken ct)
    {
        var baseline = await db.SkillProfiles.AsNoTracking().Where(p => p.UserId == userId).OrderByDescending(p => p.GeneratedAt)
            .Select(p => p.Baseline).FirstOrDefaultAsync(ct) ?? new();
        var reports = await db.DailyReports.AsNoTracking().Where(r => r.EnrolmentId == enrolmentId).Select(r => r.Values).ToListAsync(ct);
        var verified = await db.BusinessEntries.AsNoTracking()
            .Where(b => b.EnrolmentId == enrolmentId && b.Status == Sureshot.Domain.Performance.VerificationStatus.Verified)
            .Select(b => b.FirstYearPremium).ToListAsync(ct);
        return Defaults(baseline, reports, verified);
    }

    public static PlannerDefaults Defaults(Dictionary<string, decimal> baseline, List<Dictionary<string, decimal>> reports, List<decimal> verifiedPremiums)
    {
        decimal Sum(string code) => reports.Sum(r => r.GetValueOrDefault(code));
        var prospects = Sum("prospects"); var meetings = Sum("meetings"); var presentations = Sum("presentations");
        var sources = new Dictionary<string, string>();

        decimal Pick(string key, decimal? history, decimal? assessment, decimal fallback)
        {
            if (history is { } h) { sources[key] = "history"; return h; }
            if (assessment is { } a) { sources[key] = "assessment"; return a; }
            sources[key] = "default"; return fallback;
        }

        decimal? avgHist = verifiedPremiums.Count >= MinVerifiedPolicies ? Math.Round(verifiedPremiums.Average(), 0) : null;
        decimal? closeHist = verifiedPremiums.Count >= MinVerifiedPolicies && presentations >= MinPresentations
            ? Math.Clamp(Math.Round(verifiedPremiums.Count / presentations, 2), 0.01m, 1m) : null;
        decimal? presentHist = meetings >= MinMeetings ? Math.Clamp(Math.Round(presentations / meetings, 2), 0.01m, 1m) : null;
        decimal? contactHist = prospects >= MinProspects ? Math.Clamp(Math.Round(meetings / prospects, 2), 0.01m, 1m) : null;

        decimal? avgA = baseline.GetValueOrDefault("Q5.11") is > 0 and var a ? a : null;
        decimal? closeA = baseline.GetValueOrDefault("Q8.3") is > 0 and var c ? Math.Round(c / 10m, 2) : null;
        decimal? presentA = baseline.GetValueOrDefault("Q8.1") is > 0 and var m && baseline.GetValueOrDefault("Q8.2") is > 0 and var p
            ? Math.Min(1m, Math.Round(p / m, 2)) : null;

        return new PlannerDefaults(Pick("averagePremium", avgHist, avgA, 30000), Pick("closeRate", closeHist, closeA, 0.3m),
            Pick("presentationRate", presentHist, presentA, 0.6m), Pick("contactRate", contactHist, null, 0.5m), sources);
    }

    public IReadOnlyList<PlannerScenario> Plan(PlanRequest r)
    {
        if (r.AnnualPremium <= 0 || r.AveragePremium <= 0) throw AppException.Validation("plan.invalid", "Enter a target and an average premium above zero.");
        foreach (var rate in new[] { r.CloseRate, r.PresentationRate, r.ContactRate })
            if (rate is <= 0 or > 1) throw AppException.Validation("plan.invalid", "Rates are between 1% and 100%.");
        return Planner.Run(new PlannerInput(r.AnnualPremium, r.AveragePremium, r.CloseRate, r.PresentationRate, r.ContactRate));
    }

    public async Task SaveDraftAsync(Dictionary<string, decimal> values, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var e = await enrolments.RequireActiveAsync(me, ct);
        if (await db.GoalCurrents.AnyAsync(c => c.EnrolmentId == e.Id, ct))
            throw AppException.Conflict("goal.locked", "Your goals are locked. Request a reset to change them.");
        var known = (await MetricsForCohortAsync(e.CohortId, ct)).Select(m => m.Code).ToHashSet();
        var draft = await db.GoalDrafts.FirstOrDefaultAsync(d => d.EnrolmentId == e.Id, ct);
        if (draft is null) { draft = new GoalDraft { EnrolmentId = e.Id }; db.GoalDrafts.Add(draft); }
        draft.Values = values.Where(kv => known.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
        draft.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task<GoalVersionDto> SubmitAsync(SubmitGoalRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var e = await enrolments.RequireActiveAsync(me, ct);
        if (!req.DeclarationAccepted) throw AppException.Validation("goal.declaration", "Tick the declaration to lock your goals.");
        if (await db.GoalCurrents.AnyAsync(c => c.EnrolmentId == e.Id, ct))
            throw AppException.Conflict("goal.locked", "Your goals are already locked. Request a reset to change them.");
        var metrics = await MetricsForCohortAsync(e.CohortId, ct);
        var values = ValidateValues(metrics, req.Values);
        var snapshot = req.Plan is null ? "{}" : JsonSerializer.Serialize(new { input = req.Plan, scenarios = Plan(req.Plan), label = "Projection" }, Json);
        var v = NewVersion(e, metrics, values, 1, me, null, snapshot);
        db.GoalVersions.Add(v);
        db.GoalCurrents.Add(new GoalCurrent { EnrolmentId = e.Id, GoalVersionId = v.Id, UpdatedAt = clock.UtcNow });
        var draft = await db.GoalDrafts.FirstOrDefaultAsync(d => d.EnrolmentId == e.Id, ct);
        if (draft is not null) db.GoalDrafts.Remove(draft);
        audit.Record("goal.locked", "goal_version", v.Id, after: new { v.VersionNumber, values });
        await db.SaveChangesAsync(ct);
        return ToDto(v);
    }

    public async Task<List<GoalVersionDto>> HistoryAsync(Guid? agentId, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        Enrolment e;
        if (agentId is { } aid && aid != me)
        {
            await access.RequireAgentAsync(me, Permissions.GoalsView, aid, ct);
            e = await enrolments.RequireActiveAsync(aid, ct);
        }
        else e = await enrolments.RequireActiveAsync(me, ct);
        var rows = await db.GoalVersions.AsNoTracking().Where(v => v.EnrolmentId == e.Id).OrderByDescending(v => v.VersionNumber).ToListAsync(ct);
        return rows.Select(ToDto).ToList();
    }

    public async Task<ResetDto> RequestResetAsync(Guid? agentId, ResetRequestInput req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var target = agentId ?? me;
        if (target != me) await access.RequireAgentAsync(me, Permissions.GoalsView, target, ct);
        if (string.IsNullOrWhiteSpace(req.Reason) || req.Reason.Trim().Length < 10)
            throw AppException.Validation("reset.reason", "Explain the reason in a sentence or two.");
        var e = await enrolments.RequireActiveAsync(target, ct);
        var cur = await CurrentVersionAsync(e.Id, ct) ?? throw AppException.Conflict("goal.not_locked", "There is no locked goal to reset yet.");
        if (await db.GoalResetRequests.AnyAsync(r => r.EnrolmentId == e.Id && r.Status == ResetStatus.Pending, ct))
            throw AppException.Conflict("reset.pending", "A reset request is already waiting for a decision.");
        var proposed = ValidateValues(await MetricsForCohortAsync(e.CohortId, ct), req.Proposed);
        var r = new GoalResetRequest
        {
            EnrolmentId = e.Id, CurrentVersionId = cur.Id, RequestedBy = me, Reason = req.Reason.Trim(), Proposed = proposed, RequestedAt = clock.UtcNow,
        };
        db.GoalResetRequests.Add(r);
        audit.Record("goal.reset_requested", "goal_reset_request", r.Id, r.Reason, before: cur.Values, after: proposed);
        await db.SaveChangesAsync(ct);
        var name = await db.Users.Where(u => u.Id == target).Select(u => u.FullName).FirstAsync(ct);
        return ToDto(r, name, cur.Values, target);
    }

    public async Task<List<ResetDto>> ListResetsAsync(ResetStatus? status, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var agents = await access.VisibleAgentsAsync(me, Permissions.GoalsView, ct);
        var rows = await db.GoalResetRequests.AsNoTracking()
            .Where(r => status == null || r.Status == status)
            .Join(db.Enrolments, r => r.EnrolmentId, e => e.Id, (r, e) => new { r, e.UserId })
            .Where(x => agents.Any(a => a.Id == x.UserId))
            .Join(db.Users, x => x.UserId, u => u.Id, (x, u) => new { x.r, x.UserId, u.FullName })
            .Join(db.GoalVersions, x => x.r.CurrentVersionId, v => v.Id, (x, v) => new { x.r, x.UserId, x.FullName, v.Values })
            .OrderBy(x => x.r.RequestedAt).ToListAsync(ct);
        return rows.Select(x => ToDto(x.r, x.FullName, x.Values, x.UserId)).ToList();
    }

    public async Task<ResetDto> DecideResetAsync(Guid requestId, bool approve, string? note, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var r = await db.GoalResetRequests.FirstOrDefaultAsync(x => x.Id == requestId, ct) ?? throw AppException.NotFound("Reset request");
        var e = await db.Enrolments.Include(x => x.Cohort).FirstAsync(x => x.Id == r.EnrolmentId, ct);
        await access.RequireAgentAsync(me, Permissions.GoalsResetApprove, e.UserId, ct);
        if (r.Status != ResetStatus.Pending) throw AppException.Conflict("reset.decided", "This request has already been decided.");
        if (r.RequestedBy == me) throw AppException.Forbidden("reset.self_approval", "Someone other than the requester must decide this request.");
        if (!approve && string.IsNullOrWhiteSpace(note)) throw AppException.Validation("reason.required", "Give a reason for rejecting.");

        r.Status = approve ? ResetStatus.Approved : ResetStatus.Rejected;
        r.DecidedBy = me;
        r.DecidedAt = clock.UtcNow;
        r.DecisionNote = note?.Trim();
        var cur = await db.GoalVersions.AsNoTracking().FirstAsync(v => v.Id == r.CurrentVersionId, ct);
        if (approve)
        {
            var pointer = await db.GoalCurrents.FirstAsync(c => c.EnrolmentId == e.Id, ct);
            if (pointer.GoalVersionId != r.CurrentVersionId) throw AppException.Conflict("reset.stale", "The goal changed since this request was made.");
            var max = await db.GoalVersions.Where(v => v.EnrolmentId == e.Id).MaxAsync(v => v.VersionNumber, ct);
            var metrics = await MetricsForCohortAsync(e.CohortId, ct);
            var v = NewVersion(e, metrics, r.Proposed, max + 1, r.RequestedBy, r.Id, cur.PlannerSnapshotJson);
            db.GoalVersions.Add(v);
            pointer.GoalVersionId = v.Id;
            pointer.UpdatedAt = clock.UtcNow;
            r.NewVersionId = v.Id;
        }
        audit.Record(approve ? "goal.reset_approved" : "goal.reset_rejected", "goal_reset_request", r.Id, note, before: cur.Values, after: approve ? r.Proposed : null);
        await db.SaveChangesAsync(ct);
        var name = await db.Users.Where(u => u.Id == e.UserId).Select(u => u.FullName).FirstAsync(ct);
        return ToDto(r, name, cur.Values, e.UserId);
    }

    public async Task<List<GoalRegisterRow>> RegisterAsync(Guid? cohortId, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.GoalsView, ct);
        var agents = await access.VisibleAgentsAsync(me, Permissions.GoalsView, ct);
        var q = from u in agents
                join e in db.Enrolments on u.Id equals e.UserId
                where e.Status == EnrolmentStatus.Active && (cohortId == null || e.CohortId == cohortId)
                select new
                {
                    u.Id, u.FullName, Cohort = e.Cohort!.Name,
                    Version = db.GoalCurrents.Where(c => c.EnrolmentId == e.Id).Join(db.GoalVersions, c => c.GoalVersionId, v => v.Id, (c, v) => v).FirstOrDefault(),
                    Pending = db.GoalResetRequests.Any(r => r.EnrolmentId == e.Id && r.Status == ResetStatus.Pending),
                };
        var rows = await q.AsNoTracking().OrderBy(x => x.FullName).ToListAsync(ct);
        return rows.Select(x => new GoalRegisterRow(x.Id, x.FullName, x.Cohort, x.Version?.VersionNumber, x.Version?.LockedAt, x.Version?.Values, x.Pending)).ToList();
    }

    // ---------- Metric catalogue ----------

    public async Task<List<MetricDto>> ListMetricsAsync(CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.GoalsView, ct);
        return (await db.GoalMetrics.AsNoTracking().OrderBy(m => m.SortOrder).ToListAsync(ct)).Select(ToDto).ToList();
    }

    public async Task<MetricDto> SaveMetricAsync(Guid? id, SaveMetricRequest req, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.GoalsConfigure, ct);
        if (string.IsNullOrWhiteSpace(req.Code) || string.IsNullOrWhiteSpace(req.Name)) throw AppException.Validation("metric.invalid", "Give the measure a code and a name.");
        if (req.Min > req.Max) throw AppException.Validation("metric.invalid", "Minimum must be below maximum.");
        GoalMetricDefinition m;
        if (id is { } mid) m = await db.GoalMetrics.FirstOrDefaultAsync(x => x.Id == mid, ct) ?? throw AppException.NotFound("Measure");
        else { m = new GoalMetricDefinition(); db.GoalMetrics.Add(m); }
        var before = id is null ? null : ToDto(m);
        m.CohortId = req.CohortId; m.Code = req.Code.Trim().ToLowerInvariant(); m.Name = req.Name.Trim(); m.NameI18n = req.NameI18n ?? new();
        m.Unit = req.Unit.Trim(); m.Kind = req.Kind; m.Period = req.Period; m.Definition = req.Definition?.Trim() ?? "";
        m.Required = req.Required; m.Min = req.Min; m.Max = req.Max; m.SortOrder = req.SortOrder; m.IsActive = req.IsActive;
        audit.Record(id is null ? "goal.metric_created" : "goal.metric_updated", "goal_metric", m.Id, before: before, after: ToDto(m));
        await db.SaveChangesAsync(ct);
        return ToDto(m);
    }

    // ---------- helpers ----------

    private async Task<GoalVersion?> CurrentVersionAsync(Guid enrolmentId, CancellationToken ct) =>
        await db.GoalCurrents.AsNoTracking().Where(c => c.EnrolmentId == enrolmentId)
            .Join(db.GoalVersions, c => c.GoalVersionId, v => v.Id, (c, v) => v).FirstOrDefaultAsync(ct);

    private static Dictionary<string, decimal> ValidateValues(List<GoalMetricDefinition> metrics, Dictionary<string, decimal>? input)
    {
        input ??= new();
        var errors = new Dictionary<string, string>();
        var result = new Dictionary<string, decimal>();
        foreach (var m in metrics)
        {
            if (!input.TryGetValue(m.Code, out var v))
            {
                if (m.Required) errors[m.Code] = $"{m.Name} is required.";
                continue;
            }
            if (v < m.Min || v > m.Max) errors[m.Code] = $"{m.Name} must be between {m.Min:0.##} and {m.Max:0.##}.";
            else result[m.Code] = v;
        }
        if (errors.Count > 0) throw AppException.Validation("goal.invalid", "Check the highlighted goals.", errors);
        return result;
    }

    private GoalVersion NewVersion(Enrolment e, List<GoalMetricDefinition> metrics, Dictionary<string, decimal> values, int number, Guid by, Guid? resetId, string snapshot)
    {
        var monthly = metrics.Where(m => m.Period == MetricPeriod.Annual && values.ContainsKey(m.Code))
            .ToDictionary(m => m.Code, m => Planner.SplitMonthly(values[m.Code]));
        return new GoalVersion
        {
            EnrolmentId = e.Id, VersionNumber = number, LockedAt = clock.UtcNow, SubmittedBy = by, DeclarationText = Declaration,
            ResetRequestId = resetId, Values = values, MonthlyBreakdown = monthly, PlannerSnapshotJson = snapshot,
        };
    }

    public static MetricDto ToDto(GoalMetricDefinition m) => new(m.Id, m.CohortId, m.Code, m.Name, m.NameI18n, m.Unit, m.Kind, m.Period, m.Definition,
        m.Required, m.Min, m.Max, m.SortOrder, m.IsActive);

    public static GoalVersionDto ToDto(GoalVersion v) => new(v.Id, v.VersionNumber, v.LockedAt, v.Values, v.MonthlyBreakdown,
        JsonDocument.Parse(v.PlannerSnapshotJson).RootElement.Clone(), v.DeclarationText, v.ResetRequestId != null);

    private static ResetDto ToDto(GoalResetRequest r, string name, Dictionary<string, decimal> current, Guid agentId) =>
        new(r.Id, agentId, name, r.Reason, current, r.Proposed, r.Status, r.RequestedAt, r.DecisionNote, r.RequestedBy == agentId);
}
