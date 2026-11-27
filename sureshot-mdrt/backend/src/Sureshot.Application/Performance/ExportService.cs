using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Application.Intelligence;
using Sureshot.Application.Learning;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Learning;
using Sureshot.Domain.Performance;

namespace Sureshot.Application.Performance;

public record ExportTable(string Name, List<string> Headers, List<object?[]> Rows);
public record ExportFile(byte[] Content, string ContentType, string FileName);
public record ExportInfo(string Code, string Title, string Description);

/// <summary>
/// Standard reports as CSV or Excel (brief 23). Needs reports.export, covers only agents the caller can see, and every export is audited.
/// Column names say whether a figure is reported (agent's own word), verified (checked by staff) or calculated.
/// </summary>
public class ExportService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit, ReportService reports,
    MentorEffectivenessService mentors, CompetitionService competitions)
{
    public static readonly ExportInfo[] Reports =
    {
        new("cohorts", "Cohort overview", "Agents, performance bands, discipline, reporting and verified business for each cohort."),
        new("agents", "Agent summary", "Performance, discipline, verified business, goals and learning for each agent."),
        new("daily", "Daily activity", "Every daily report in the period, as reported by the agent."),
        new("business", "Business", "Each policy reported, with its verification status. Policy numbers are masked."),
        new("training", "Training", "Lessons completed and quiz scores per agent."),
        new("webinars", "Webinar attendance", "Registrations, attendance and ratings."),
        new("queries", "Query resolution", "Tickets with response times, SLA and ratings."),
        new("alerts", "Interventions", "Early-warning alerts and how they were resolved."),
        new("mentors", "Mentor effectiveness", "Coaching, responsiveness, development and improvement after intervention."),
        new("practice", "Role-play practice", "AI role-play sessions and scores."),
        new("assessment", "Assessment results", "Assessment status and dimension scores, strengths and development areas per agent."),
        new("goals", "Goal register", "Locked goal, version history and reset requests per agent."),
        new("competitions", "Competition results", "Ranks and scores for competitions running in the period, with corrections shown."),
        new("accountability", "Accountability register", "Cases under each policy with notice, response, appeal and decision."),
        new("deliveries", "Notification delivery", "Each message sent by channel, with status, attempts and errors."),
        new("audit", "Audit report", "Administrative actions in the period. Needs audit permission as well."),
    };

    public async Task<ExportFile> ExportAsync(string report, string format, Guid? cohortId, DateOnly? from, DateOnly? to, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.ReportsExport, ct);
        format = (format ?? "csv").ToLowerInvariant();
        if (format is not ("csv" or "xlsx")) throw AppException.Validation("export.format", "Choose csv or xlsx.");
        if (Reports.All(r => r.Code != report)) throw AppException.Validation("export.report", "Unknown report.");
        if (cohortId is { } c) await access.RequireCohortAsync(me, Permissions.ReportsExport, c, ct);
        var end = to ?? DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var start = from ?? end.AddDays(-89);
        if (start > end || end.DayNumber - start.DayNumber > 400) throw AppException.Validation("range.invalid", "Pick a date range of up to 400 days.");
        if (report == "audit") await access.RequirePermissionAsync(me, Permissions.AuditView, ct);

        var table = await BuildAsync(me, report, cohortId, start, end, ct);
        audit.Record("report.exported", "report", report, after: new { format, cohortId, from = start, to = end, rows = table.Rows.Count });
        await db.SaveChangesAsync(ct);
        var name = $"sureshot-{report}-{start:yyyyMMdd}-{end:yyyyMMdd}.{format}";
        return format == "csv"
            ? new ExportFile(Csv(table), "text/csv", name)
            : new ExportFile(Xlsx(table), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name);
    }

    private async Task<ExportTable> BuildAsync(Guid me, string report, Guid? cohortId, DateOnly start, DateOnly end, CancellationToken ct)
    {
        var visible = await access.VisibleAgentsAsync(me, Permissions.ReportsExport, ct);
        var enrolQ = db.Enrolments.Where(e => visible.Any(u => u.Id == e.UserId) && (cohortId == null || e.CohortId == cohortId));
        var people = await enrolQ.Join(db.Users, e => e.UserId, u => u.Id, (e, u) => new { e.Id, e.UserId, u.FullName, Cohort = e.Cohort!.Name })
            .ToListAsync(ct);
        var byEnrol = people.ToDictionary(p => p.Id);
        var userIds = people.Select(p => p.UserId).Distinct().ToList();
        var nameOf = people.GroupBy(p => p.UserId).ToDictionary(g => g.Key, g => g.First().FullName);
        var cohortOf = people.GroupBy(p => p.UserId).ToDictionary(g => g.Key, g => g.First().Cohort);
        var enrolIds = byEnrol.Keys.ToList();
        var fromT = new DateTimeOffset(start.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var toT = new DateTimeOffset(end.ToDateTime(TimeOnly.MaxValue), TimeSpan.Zero);

        switch (report)
        {
            case "agents":
            {
                var rows = await reports.AgentsAsync(cohortId, ct);
                return new ExportTable("Agents", new() { "Agent", "Cohort", "City", "Performance score (calculated)", "Band", "Discipline (calculated)", "Streak", "Missed days",
                        "Premium (verified)", "Policies (verified)", "Goal premium", "Goal % (calculated)", "Assessment", "Goal locked", "Lessons completed" },
                    rows.Select(r => new object?[] { r.Name, r.Cohort, r.City, r.Score, r.Band, r.Discipline, r.Streak, r.Missed, r.VerifiedPremium, r.VerifiedPolicies,
                        r.GoalPremium, r.GoalPercent, r.Assessment, r.GoalLocked ? "yes" : "no", r.Lessons }).ToList());
            }
            case "daily":
            {
                var codes = Daily.DailyService.ActivityCodes;
                var rows = await db.DailyReports.AsNoTracking().Where(r => enrolIds.Contains(r.EnrolmentId) && r.Date >= start && r.Date <= end)
                    .OrderBy(r => r.Date).ToListAsync(ct);
                return new ExportTable("Daily", new List<string> { "Agent", "Cohort", "Date", "Programme day", "Status" }.Concat(codes.Select(c => $"{c} (reported)")).Append("Note").ToList(),
                    rows.Select(r => new object?[] { byEnrol[r.EnrolmentId].FullName, byEnrol[r.EnrolmentId].Cohort, r.Date, r.ProgrammeDay, r.Status.ToString() }
                        .Concat(codes.Select(c => (object?)(r.Values.TryGetValue(c, out var v) ? v : null))).Append(r.Note).ToArray()).ToList());
            }
            case "business":
            {
                var rows = await db.BusinessEntries.AsNoTracking().Where(b => enrolIds.Contains(b.EnrolmentId) && b.Date >= start && b.Date <= end)
                    .OrderBy(b => b.Date).ToListAsync(ct);
                return new ExportTable("Business", new() { "Agent", "Cohort", "Date", "Policy (masked)", "Plan", "First-year premium", "Sum assured", "Status", "Counts as", "Verified at" },
                    rows.Select(b => new object?[] { byEnrol[b.EnrolmentId].FullName, byEnrol[b.EnrolmentId].Cohort, b.Date, Mask(b.PolicyNumber), b.PlanName, b.FirstYearPremium,
                        b.SumAssured, b.Status.ToString(), b.Status == VerificationStatus.Verified ? "verified" : b.Status == VerificationStatus.Rejected ? "rejected" : "reported only",
                        b.VerifiedAt }).ToList());
            }
            case "training":
            {
                var progress = await db.LessonProgress.AsNoTracking().Where(p => userIds.Contains(p.UserId) && p.CompletedAt >= fromT && p.CompletedAt <= toT).ToListAsync(ct);
                return new ExportTable("Training", new() { "Agent", "Cohort", "Lessons completed", "Quizzes taken", "Average quiz score", "Last completed" },
                    userIds.Select(u =>
                    {
                        var mine = progress.Where(p => p.UserId == u).ToList();
                        var quiz = mine.Where(p => p.Score != null).ToList();
                        return new object?[] { nameOf[u], cohortOf[u], mine.Count, quiz.Count, quiz.Count == 0 ? null : Math.Round(quiz.Average(p => p.Score!.Value), 1),
                            mine.Count == 0 ? null : mine.Max(p => p.CompletedAt) };
                    }).OrderBy(r => r[0]).ToList());
            }
            case "webinars":
            {
                var rows = await db.WebinarRegistrations.AsNoTracking().Where(r => userIds.Contains(r.UserId))
                    .Join(db.Webinars, r => r.WebinarId, w => w.Id, (r, w) => new { r, w.Title, w.StartsAt })
                    .Where(x => x.StartsAt >= fromT && x.StartsAt <= toT).OrderBy(x => x.StartsAt).ToListAsync(ct);
                return new ExportTable("Webinars", new() { "Webinar", "Starts", "Agent", "Cohort", "Cancelled", "Attended", "Minutes present", "Attendance source", "Rating" },
                    rows.Select(x => new object?[] { x.Title, x.StartsAt, nameOf.GetValueOrDefault(x.r.UserId), cohortOf.GetValueOrDefault(x.r.UserId), x.r.CancelledAt != null ? "yes" : "no",
                        x.r.Attended ? "yes" : "no", x.r.MinutesPresent, x.r.Source.ToString(), x.r.Rating }).ToList());
            }
            case "queries":
            {
                var rows = await db.MentorQueries.AsNoTracking().Where(q => userIds.Contains(q.AgentId) && q.CreatedAt >= fromT && q.CreatedAt <= toT)
                    .OrderBy(q => q.Number).ToListAsync(ct);
                var staff = rows.Where(q => q.AssignedTo != null).Select(q => q.AssignedTo!.Value).Distinct().ToList();
                var staffNames = await db.Users.Where(u => staff.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
                return new ExportTable("Queries", new() { "Ticket", "Agent", "Category", "Priority", "Status", "Mentor", "Created", "First response", "Response hours (calculated)",
                        "First response SLA met", "Resolved", "Escalation level", "Rating" },
                    rows.Select(q => new object?[] { MentorService.Ticket(q), nameOf.GetValueOrDefault(q.AgentId), q.Category, q.Priority.ToString(), q.Status.ToString(),
                        q.AssignedTo is { } a ? staffNames.GetValueOrDefault(a) : null, q.CreatedAt, q.FirstRespondedAt,
                        q.FirstRespondedAt is { } f ? Math.Round((decimal)(f - q.CreatedAt).TotalHours, 1) : null,
                        q.FirstRespondedAt is null ? null : q.FirstResponseDueAt == null || q.FirstRespondedAt <= q.FirstResponseDueAt ? "yes" : "no",
                        q.ResolvedAt, q.EscalationLevel, q.Rating }).ToList());
            }
            case "alerts":
            {
                var rows = await db.InterventionAlerts.AsNoTracking().Where(a => userIds.Contains(a.AgentId) && a.CreatedAt >= fromT && a.CreatedAt <= toT)
                    .OrderBy(a => a.CreatedAt).ToListAsync(ct);
                return new ExportTable("Interventions", new() { "Agent", "Cohort", "Kind", "Severity", "Title", "Status", "Raised", "Resolved", "Resolution note" },
                    rows.Select(a => new object?[] { nameOf.GetValueOrDefault(a.AgentId), cohortOf.GetValueOrDefault(a.AgentId), a.Kind, a.Severity.ToString(), a.Title, a.Status.ToString(),
                        a.CreatedAt, a.ResolvedAt, a.ResolutionNote }).ToList());
            }
            case "mentors":
            {
                var m = await mentors.GetAsync(start, end, ct);
                return new ExportTable("Mentors", new() { "Mentor", "Assigned agents", "Coaching sessions", "Sessions per agent", "Queries handled", "Queries resolved",
                        "Median first response (hours)", "First response SLA met %", "Average query rating", "Plan completion %", "At-risk agents", "Interventions closed",
                        "Improvement after intervention (points)", "Practice sessions by agents", "Agents' premium (verified, context only)" },
                    m.Mentors.Select(r => new object?[] { r.Mentor, r.AssignedAgents, r.CoachingSessions, r.CoachingPerAgent, r.QueriesHandled, r.QueriesResolved,
                        r.MedianFirstResponseHours, r.SlaMetPercent, r.AverageQueryRating, r.PlanCompletionPercent, r.AtRiskAgents, r.InterventionsClosed,
                        r.ImprovementAfterInterventionPoints, r.PracticeSessions, r.VerifiedPremiumOfAgents }).ToList());
            }
            case "cohorts":
            {
                var rows = await reports.AgentsAsync(cohortId, ct);
                var reported = await db.DailyReports.AsNoTracking().Where(r => enrolIds.Contains(r.EnrolmentId) && r.Date >= start && r.Date <= end)
                    .Select(r => new { r.EnrolmentId, r.Status }).ToListAsync(ct);
                var reportsByCohort = reported.GroupBy(r => byEnrol[r.EnrolmentId].Cohort).ToDictionary(g => g.Key, g => (All: g.Count(), Late: g.Count(r => r.Status == Sureshot.Domain.Daily.ReportStatus.Late)));
                return new ExportTable("Cohorts", new() { "Cohort", "Agents", "Green", "Orange", "Red", "Average performance (calculated)", "Average discipline (calculated)",
                        "Reports in period", "Late reports", "Goals locked", "Premium (verified)", "Policies (verified)", "Goal premium" },
                    rows.GroupBy(r => r.Cohort).OrderBy(g => g.Key).Select(g =>
                    {
                        var rep = reportsByCohort.GetValueOrDefault(g.Key ?? "");
                        var scores = g.Where(r => r.Score != null).Select(r => (decimal)r.Score!.Value).ToList();
                        var disc = g.Where(r => r.Discipline != null).Select(r => (decimal)r.Discipline!).ToList();
                        return new object?[] { g.Key, g.Count(), g.Count(r => r.Band == "green"), g.Count(r => r.Band == "amber"), g.Count(r => r.Band == "red"),
                            scores.Count == 0 ? null : Math.Round(scores.Average(), 1), disc.Count == 0 ? null : Math.Round(disc.Average(), 1),
                            rep.All, rep.Late, g.Count(r => r.GoalLocked), g.Sum(r => r.VerifiedPremium), g.Sum(r => r.VerifiedPolicies), g.Sum(r => r.GoalPremium) };
                    }).ToList());
            }
            case "assessment":
            {
                var attempts = await db.AssessmentAttempts.AsNoTracking().Where(a => userIds.Contains(a.UserId))
                    .Select(a => new { a.UserId, a.Status, a.StartedAt, a.SubmittedAt }).ToListAsync(ct);
                var profiles = await db.SkillProfiles.AsNoTracking().Where(p => userIds.Contains(p.UserId)).ToListAsync(ct);
                var dims = profiles.SelectMany(p => p.Scores.Select(x => x.Dimension)).Distinct().OrderBy(x => x).ToList();
                return new ExportTable("Assessment", new List<string> { "Agent", "Cohort", "Status", "Started", "Submitted" }.Concat(dims.Select(d => $"{d} (calculated)"))
                        .Concat(new[] { "Strengths", "Development areas" }).ToList(),
                    userIds.Select(u =>
                    {
                        var a = attempts.Where(x => x.UserId == u).OrderByDescending(x => x.StartedAt).FirstOrDefault();
                        var p = profiles.Where(x => x.UserId == u).OrderByDescending(x => x.GeneratedAt).FirstOrDefault();
                        return new object?[] { nameOf[u], cohortOf[u], a?.Status.ToString() ?? "Not started", a?.StartedAt, a?.SubmittedAt }
                            .Concat(dims.Select(d => (object?)p?.Scores.FirstOrDefault(x => x.Dimension == d)?.Score))
                            .Concat(new object?[] { p is null ? null : string.Join("; ", p.Strengths), p is null ? null : string.Join("; ", p.DevelopmentAreas) }).ToArray();
                    }).OrderBy(r => r[0]).ToList());
            }
            case "goals":
            {
                var versions = await db.GoalVersions.AsNoTracking().Where(v => enrolIds.Contains(v.EnrolmentId)).ToListAsync(ct);
                var resets = await db.GoalResetRequests.AsNoTracking().Where(r => enrolIds.Contains(r.EnrolmentId)).ToListAsync(ct);
                var metrics = versions.SelectMany(v => v.Values.Keys).Distinct().OrderBy(k => k).ToList();
                return new ExportTable("Goals", new List<string> { "Agent", "Cohort", "Current version", "Locked at" }.Concat(metrics.Select(m => $"{m} (current)"))
                        .Concat(metrics.Select(m => $"{m} (original)")).Concat(new[] { "Reset requests", "Last reset status", "Last reset reason" }).ToList(),
                    byEnrol.Values.Select(e =>
                    {
                        var mine = versions.Where(v => v.EnrolmentId == e.Id).OrderBy(v => v.VersionNumber).ToList();
                        var cur = mine.LastOrDefault();
                        var first = mine.FirstOrDefault();
                        var r = resets.Where(x => x.EnrolmentId == e.Id).OrderByDescending(x => x.RequestedAt).ToList();
                        return new object?[] { e.FullName, e.Cohort, cur?.VersionNumber, cur?.LockedAt }
                            .Concat(metrics.Select(m => (object?)(cur is not null && cur.Values.TryGetValue(m, out var v) ? v : null)))
                            .Concat(metrics.Select(m => (object?)(first is not null && first.Values.TryGetValue(m, out var v) ? v : null)))
                            .Concat(new object?[] { r.Count, r.FirstOrDefault()?.Status.ToString(), r.FirstOrDefault()?.Reason }).ToArray();
                    }).OrderBy(r => r[0]).ToList());
            }
            case "competitions":
            {
                var list = await db.Competitions.AsNoTracking().Where(c => c.StartDate <= end && c.EndDate >= start && (cohortId == null || c.CohortId == null || c.CohortId == cohortId))
                    .OrderBy(c => c.StartDate).ToListAsync(ct);
                var rows = new List<object?[]>();
                foreach (var c in list)
                {
                    Leaderboard board;
                    try { board = await competitions.LeaderboardAsync(c.Id, true, ct); }
                    catch (AppException) { continue; }
                    rows.AddRange(board.Top.Where(r => userIds.Contains(r.AgentId)).Select(r => new object?[] { c.Name, c.StartDate, c.EndDate, r.Rank, r.Name, cohortOf.GetValueOrDefault(r.AgentId),
                        r.Value, r.Raw, r.Disqualified ? "yes" : "no", r.Adjustment }));
                }
                return new ExportTable("Competitions", new() { "Competition", "Starts", "Ends", "Rank", "Agent", "Cohort", "Score (calculated)", "Raw value", "Disqualified", "Correction" }, rows);
            }
            case "accountability":
            {
                var cases = await db.AccountabilityCases.AsNoTracking().Where(c => userIds.Contains(c.AgentId) && c.RaisedAt >= fromT && c.RaisedAt <= toT)
                    .Join(db.AccountabilityPolicies, c => c.PolicyId, p => p.Id, (c, p) => new { c, Policy = p.Name }).OrderBy(x => x.c.RaisedAt).ToListAsync(ct);
                return new ExportTable("Accountability", new() { "Case", "Agent", "Cohort", "Policy", "Policy version", "Status", "Raised", "Notice issued", "Response due",
                        "Responded", "Appealed", "Decision reason", "Closed" },
                    cases.Select(x => new object?[] { x.c.Number, nameOf.GetValueOrDefault(x.c.AgentId), cohortOf.GetValueOrDefault(x.c.AgentId), x.Policy, x.c.PolicyVersion,
                        x.c.Status.ToString(), x.c.RaisedAt, x.c.NoticeIssuedAt, x.c.ResponseDueAt, x.c.RespondedAt, x.c.AppealedAt, x.c.DecisionReason, x.c.ClosedAt }).ToList());
            }
            case "deliveries":
            {
                var rows = await db.NotificationDeliveries.AsNoTracking().Where(d => userIds.Contains(d.UserId) && d.CreatedAt >= fromT && d.CreatedAt <= toT)
                    .OrderBy(d => d.CreatedAt).Take(100_000).ToListAsync(ct);
                var campaignIds = rows.Where(d => d.CampaignId != null).Select(d => d.CampaignId!.Value).Distinct().ToList();
                var campaignNames = await db.NotificationCampaigns.Where(c => campaignIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
                return new ExportTable("Deliveries", new() { "Created", "Agent", "Cohort", "Campaign", "Channel", "Language", "Fell back to English", "Status", "Attempts", "Sent", "Last error" },
                    rows.Select(d => new object?[] { d.CreatedAt, nameOf.GetValueOrDefault(d.UserId), cohortOf.GetValueOrDefault(d.UserId),
                        d.CampaignId is { } cid ? campaignNames.GetValueOrDefault(cid) : null, d.Channel, d.Locale, d.LocaleFallback ? "yes" : "no", d.Status.ToString(), d.Attempts,
                        d.SentAt, d.LastError }).ToList());
            }
            case "audit":
            {
                var rows = await db.AuditLogs.AsNoTracking().Where(a => a.At >= fromT && a.At <= toT).OrderBy(a => a.At).Take(100_000).ToListAsync(ct);
                var actors = rows.Where(a => a.ActorUserId != null).Select(a => a.ActorUserId!.Value).Distinct().ToList();
                var actorNames = await db.Users.Where(u => actors.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
                return new ExportTable("Audit", new() { "When", "Actor", "Action", "Entity", "Entity id", "Reason", "IP address" },
                    rows.Select(a => new object?[] { a.At, a.ActorUserId is { } x ? actorNames.GetValueOrDefault(x) : "system", a.Action, a.EntityType, a.EntityId, a.Reason, a.IpAddress }).ToList());
            }
            default: // practice
            {
                var rows = await db.RolePlaySessions.AsNoTracking().Where(s => userIds.Contains(s.UserId) && s.StartedAt >= fromT && s.StartedAt <= toT)
                    .OrderBy(s => s.StartedAt).ToListAsync(ct);
                return new ExportTable("Practice", new List<string> { "Agent", "Cohort", "Persona", "Language", "Status", "Started", "Overall (calculated)" }
                        .Concat(RolePlayService.Skills).Append("Ethics flags").Append("Engine").ToList(),
                    rows.Select(s => new object?[] { nameOf.GetValueOrDefault(s.UserId), cohortOf.GetValueOrDefault(s.UserId), s.Persona, s.Locale, s.Status.ToString(), s.StartedAt, s.Overall }
                        .Concat(RolePlayService.Skills.Select(k => (object?)(s.Scores.TryGetValue(k, out var v) ? v : null)))
                        .Append(s.EthicsFlags.Count).Append(s.Engine).ToArray()).ToList());
            }
        }
    }

    public static string Mask(string policy) => policy.Length <= 4 ? "****" : new string('*', policy.Length - 4) + policy[^4..];

    private static string Cell(object? v) => v switch
    {
        null => "",
        DateTimeOffset d => d.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
        DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => v.ToString() ?? "",
    };

    /// <summary>UTF-8 with BOM so Excel shows Indian scripts correctly; cells starting with = + - @ are prefixed so they never run as formulas.</summary>
    public static byte[] Csv(ExportTable t)
    {
        static string Q(string s)
        {
            if (s.Length > 0 && "=+-@".Contains(s[0]) && !decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out _)) s = "'" + s;
            return s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(',', t.Headers.Select(Q)));
        foreach (var r in t.Rows) sb.AppendLine(string.Join(',', r.Select(c => Q(Cell(c)))));
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    public static byte[] Xlsx(ExportTable t)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet(t.Name);
        for (var c = 0; c < t.Headers.Count; c++) ws.Cell(1, c + 1).Value = t.Headers[c];
        ws.Row(1).Style.Font.Bold = true;
        for (var r = 0; r < t.Rows.Count; r++)
            for (var c = 0; c < t.Rows[r].Length; c++)
            {
                var cell = ws.Cell(r + 2, c + 1);
                switch (t.Rows[r][c])
                {
                    case null: break;
                    case int i: cell.Value = i; break;
                    case decimal d: cell.Value = d; break;
                    case double d: cell.Value = d; break;
                    case DateTimeOffset d: cell.Value = d.UtcDateTime; break;
                    case DateOnly d: cell.Value = d.ToDateTime(TimeOnly.MinValue); cell.Style.DateFormat.Format = "yyyy-mm-dd"; break;
                    case var o: cell.Value = Cell(o); break;
                }
            }
        ws.SheetView.FreezeRows(1);
        ws.Columns().AdjustToContents(1, Math.Min(t.Rows.Count + 1, 200));
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }
}
