using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Application.Daily;
using Sureshot.Application.Performance;
using Sureshot.Application.Programme;
using Sureshot.Domain.Assessment;
using Sureshot.Domain.Daily;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Intelligence;
using Sureshot.Domain.Learning;
using Sureshot.Domain.Performance;
using Sureshot.Domain.Programme;

namespace Sureshot.Application.Intelligence;

public record EngagementScore(int Score, string Level, Dictionary<string, int> Parts);
public record AgentSignals(Guid AgentId, string Name, string Locale, int? Years, string? City, Guid CohortId, string Cohort, int? ProgrammeDay, int? Discipline,
    int? Trend, int? PerformanceScore, string? Band, EngagementScore Engagement, int? DaysSinceReport, decimal VerifiedPremium, int MdrtPercent, int OpenAlerts,
    int OpenQueries, bool AssessmentDone, bool GoalLocked, DateTimeOffset? LastSignIn);
public record Segment(string Key, string Label, int Count, List<Guid> AgentIds);
public record AlertDto(Guid Id, Guid AgentId, string AgentName, string Kind, AlertSeverity Severity, string Title, string Detail, string? SuggestedAction,
    AlertStatus Status, Guid? AssignedTo, string? AssignedName, DateTimeOffset CreatedAt, DateTimeOffset? ResolvedAt, string? ResolutionNote);
public record AlertActionRequest(AlertStatus Status, string? Note, Guid? AssignTo);
public record TimelineEntry(DateTimeOffset At, string Kind, string Title, string? Detail, string? Link);
public record PlanDto(Guid Id, Guid AgentId, List<PlanItem> Items, int Version, DateTimeOffset GeneratedAt, DateTimeOffset UpdatedAt, string? UpdatedByName);
public record SavePlanRequest(List<PlanItem> Items);
public record PlanItemStatusRequest(PlanItemStatus Status);
public record LearningProfile(List<string> LearningPreferences, string? FeedbackStyle, string? WorkStyle, string? Structure, string? BestTime,
    List<string> ProductInterests, int? LearningHoursPerWeek, bool WantsMdrtMentor, bool WantsSameLanguageMentor, string RecommendedMentorCategory,
    string MentorCategoryReason);
public record MentorDashboard(int Agents, int Green, int Amber, int Red, int OpenAlerts, int OpenQueries, int OverdueQueries, List<AgentSignals> Roster,
    List<AlertDto> Alerts);
public record CohortLine(Guid CohortId, string Name, int Agents, int? AvgDiscipline, decimal VerifiedPremium, int OnTrack, double ReportingRate);
public record ExecutiveDashboard(int Agents, int ActiveLast7Days, int? AvgDiscipline, int? AvgEngagement, Dictionary<string, int> Bands, decimal VerifiedPremium,
    int VerifiedPolicies, int OnTrackForMdrt, int OpenAlerts, int HighAlerts, int OpenQueries, double QuerySlaMet, double WebinarAttendance,
    int AssessmentsDone, int GoalsLocked, List<CohortLine> Cohorts, List<AgentSignals> NeedAttention, List<AgentSignals> TopPerformers, bool MdrtCriterionVerified);
public record MdrtCriterionDto(Guid Id, int Year, MdrtBasis Basis, decimal Threshold, string Currency, string Source, string? Notes, bool Verified,
    string? VerifiedByName, DateTimeOffset? VerifiedAt);
public record SaveMdrtCriterionRequest(int Year, MdrtBasis Basis, decimal Threshold, string? Currency, string Source, string? Notes);
public record MotivationDto(string Text, List<string> Goals, DateTimeOffset? UpdatedAt);
public record SaveMotivationRequest(string Text, List<string>? Goals);

/// <summary>
/// Performance intelligence (prompt 17–18, blueprint 4.9): signals, engagement, segments, early-warning alerts, development plans,
/// journey timeline, mentor and founder dashboards, comparison, learning preferences and MDRT criteria.
/// </summary>
public class IntelligenceService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit, DailyService daily,
    BusinessService business, PerformanceScoreService performance, EnrolmentLookup enrolments, NotificationService notifications)
{
    private static readonly QueryStatus[] LiveQuery = { QueryStatus.Open, QueryStatus.Assigned, QueryStatus.InProgress, QueryStatus.Answered };

    // ----- engagement and signals -----

    /// <summary>
    /// Engagement 0–100: reporting in the last 14 days (40), learning in the last 30 days (20), live sessions (20),
    /// and sign-ins, questions and community activity (20).
    /// </summary>
    public static EngagementScore Engagement(int reportedDays14, int eligibleDays14, int lessons30, int sessionsAttended30, int sessionsOffered30,
        int signInDays14, int interactions30)
    {
        var reporting = eligibleDays14 == 0 ? 40 : (int)Math.Round(40.0 * Math.Min(reportedDays14, eligibleDays14) / eligibleDays14);
        var learning = (int)Math.Round(20.0 * Math.Min(lessons30, 8) / 8);
        var sessions = sessionsOffered30 == 0 ? 20 : (int)Math.Round(20.0 * Math.Min(sessionsAttended30, sessionsOffered30) / sessionsOffered30);
        var activity = (int)Math.Round(10.0 * Math.Min(signInDays14, 10) / 10 + 10.0 * Math.Min(interactions30, 5) / 5);
        var score = reporting + learning + sessions + activity;
        var level = score >= 70 ? "high" : score >= 40 ? "medium" : "low";
        return new EngagementScore(score, level, new() { ["reporting"] = reporting, ["learning"] = learning, ["sessions"] = sessions, ["activity"] = activity });
    }

    public async Task<AgentSignals> SignalsAsync(Enrolment e, CancellationToken ct)
    {
        var c = e.Cohort ?? await db.Cohorts.AsNoTracking().FirstAsync(x => x.Id == e.CohortId, ct);
        var u = await db.Users.AsNoTracking().Where(x => x.Id == e.UserId)
            .Select(x => new { x.FullName, x.Locale, Years = x.AgentProfile != null ? x.AgentProfile.YearsAsAgent : null, City = x.AgentProfile != null ? x.AgentProfile.City : null })
            .FirstAsync(ct);
        var now = clock.UtcNow;
        var today = enrolments.Today(c);
        var disc = await daily.DisciplineAsync(e, ct);
        var progress = await business.ProgressAsync(e, ct);
        var perf = await performance.ForAsync(e, disc, progress, ct);
        var lastReport = await db.DailyReports.Where(r => r.EnrolmentId == e.Id).MaxAsync(r => (DateOnly?)r.Date, ct);
        var reported14 = await db.DailyReports.CountAsync(r => r.EnrolmentId == e.Id && r.Date > today.AddDays(-14) && r.Date <= today, ct);
        var started = c.Day1Date is { } d1 ? Math.Max(0, today.DayNumber - d1.DayNumber + 1) : 0;
        var eligible14 = Math.Min(14, started) - (Math.Min(14, started) / 7);
        var lessons30 = await db.LessonProgress.CountAsync(p => p.UserId == e.UserId && p.CompletedAt > now.AddDays(-30), ct);
        var offered = await db.WebinarRegistrations.CountAsync(r => r.UserId == e.UserId && r.CancelledAt == null
            && db.Webinars.Any(w => w.Id == r.WebinarId && w.EndsAt > now.AddDays(-30) && w.EndsAt < now), ct);
        var attended = await db.WebinarRegistrations.CountAsync(r => r.UserId == e.UserId && r.Attended
            && db.Webinars.Any(w => w.Id == r.WebinarId && w.EndsAt > now.AddDays(-30)), ct);
        var signIns = await db.LoginEvents.Where(l => l.UserId == e.UserId && l.Succeeded && l.At > now.AddDays(-14)).Select(l => l.At).ToListAsync(ct);
        var signInDays = signIns.Select(a => a.UtcDateTime.Date).Distinct().Count();
        var interactions = await db.MentorQueries.CountAsync(q => q.AgentId == e.UserId && q.CreatedAt > now.AddDays(-30), ct)
                           + await db.Posts.CountAsync(p => p.AuthorId == e.UserId && p.CreatedAt > now.AddDays(-30), ct)
                           + await db.PostComments.CountAsync(p => p.AuthorId == e.UserId && p.CreatedAt > now.AddDays(-30), ct);
        var engagement = Engagement(reported14, eligible14, lessons30, attended, offered, signInDays, interactions);
        var openAlerts = await db.InterventionAlerts.CountAsync(a => a.AgentId == e.UserId && (a.Status == AlertStatus.Open || a.Status == AlertStatus.Acknowledged), ct);
        var openQueries = await db.MentorQueries.CountAsync(q => q.AgentId == e.UserId && LiveQuery.Contains(q.Status), ct);
        var assessment = await db.AssessmentAttempts.AnyAsync(a => a.UserId == e.UserId && a.Status == AttemptStatus.Submitted, ct);
        var goal = await db.GoalCurrents.AnyAsync(g => g.EnrolmentId == e.Id, ct);
        return new AgentSignals(e.UserId, u.FullName, u.Locale, u.Years, u.City, c.Id, c.Name, EnrolmentLookup.DayNumber(c, today), disc.Score, disc.Trend,
            perf?.Score, perf?.Band, engagement, lastReport is { } lr ? today.DayNumber - lr.DayNumber : null, progress.Verified, progress.Percent, openAlerts,
            openQueries, assessment, goal, signIns.Count == 0 ? null : signIns.Max());
    }

    private async Task<List<AgentSignals>> ScopeSignalsAsync(Guid me, string permission, Guid? cohortId, CancellationToken ct)
    {
        await access.RequirePermissionAsync(me, permission, ct);
        var agents = await access.VisibleAgentsAsync(me, permission, ct);
        var rows = await db.Enrolments.AsNoTracking().Include(e => e.Cohort)
            .Where(e => e.Status == EnrolmentStatus.Active && (cohortId == null || e.CohortId == cohortId) && agents.Any(a => a.Id == e.UserId)).ToListAsync(ct);
        var list = new List<AgentSignals>();
        foreach (var e in rows) list.Add(await SignalsAsync(e, ct));
        return list.OrderBy(s => s.Name).ToList();
    }

    public async Task<EngagementScore> MyEngagementAsync(CancellationToken ct = default)
    {
        var e = await enrolments.RequireActiveAsync(current.RequireUserId(), ct);
        return (await SignalsAsync(e, ct)).Engagement;
    }

    // ----- segments -----

    public static string ExperienceSegment(int? years) => years switch
    {
        null => "unknown",
        < 2 => "new",
        < 5 => "developing",
        < 10 => "experienced",
        _ => "veteran",
    };

    /// <summary>Groups visible agents by band, experience, language, engagement or risk, for targeting and review.</summary>
    public async Task<List<Segment>> SegmentsAsync(string by, Guid? cohortId, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var signals = await ScopeSignalsAsync(me, Permissions.ReportsView, cohortId, ct);
        Func<AgentSignals, (string Key, string Label)> key = by switch
        {
            "band" => s => (s.Band ?? "none", s.Band switch { "green" => "On track", "amber" => "Needs a push", "red" => "Needs help", _ => "Not scored yet" }),
            "experience" => s => (ExperienceSegment(s.Years), ExperienceSegment(s.Years) switch
            {
                "new" => "Under 2 years", "developing" => "2–5 years", "experienced" => "5–10 years", "veteran" => "10+ years", _ => "Not given",
            }),
            "language" => s => (s.Locale, s.Locale),
            "engagement" => s => (s.Engagement.Level, s.Engagement.Level switch { "high" => "Highly engaged", "medium" => "Moderately engaged", _ => "Low engagement" }),
            "risk" => s => Risk(s) switch { 2 => ("high", "High risk"), 1 => ("watch", "Watch"), _ => ("ok", "No concerns") },
            _ => throw AppException.Validation("segment.by", "Segment by band, experience, language, engagement or risk."),
        };
        return signals.GroupBy(key).Select(g => new Segment(g.Key.Key, g.Key.Label, g.Count(), g.Select(s => s.AgentId).ToList()))
            .OrderByDescending(s => s.Count).ToList();
    }

    public static int Risk(AgentSignals s)
    {
        var points = 0;
        if (s.DaysSinceReport is null or >= 3) points++;
        if (s.Discipline is < 50) points++;
        if (s.Trend is <= -15) points++;
        if (s.Engagement.Level == "low") points++;
        if (s.Band == "red") points++;
        return points >= 3 ? 2 : points >= 1 ? 1 : 0;
    }

    // ----- early-warning alerts -----

    /// <summary>Daily scan. Raises at most one alert per agent, kind and week; resolves "no report" alerts once the agent reports again.</summary>
    public async Task<int> ScanAlertsAsync(CancellationToken ct = default)
    {
        var rows = await db.Enrolments.AsNoTracking().Include(e => e.Cohort).Where(e => e.Status == EnrolmentStatus.Active && e.Cohort!.Day1Date != null).ToListAsync(ct);
        var raised = 0;
        var now = clock.UtcNow;
        var week = System.Globalization.ISOWeek.GetWeekOfYear(now.UtcDateTime);
        foreach (var e in rows)
        {
            var day = EnrolmentLookup.DayNumber(e.Cohort!, enrolments.Today(e.Cohort!));
            if (day is null or < 1) continue;
            var s = await SignalsAsync(e, ct);
            var mentor = await db.AgentAssignments.Where(a => a.AgentUserId == e.UserId && a.Relationship == "mentor").Select(a => (Guid?)a.StaffUserId).FirstOrDefaultAsync(ct);
            var found = new List<(string Kind, AlertSeverity Sev, string Title, string Detail, string Action)>();
            if (day > 3 && s.DaysSinceReport is null or >= 3)
                found.Add(("no_report", s.DaysSinceReport is null or >= 7 ? AlertSeverity.High : AlertSeverity.Medium, $"{s.Name} has not reported for {(s.DaysSinceReport?.ToString() ?? "any")} days",
                    "No daily report recently.", "Call to check in and help them restart with a small target."));
            if (day > 14 && s.Discipline is < 50)
                found.Add(("low_discipline", AlertSeverity.Medium, $"{s.Name}: discipline {s.Discipline}%", "Overall discipline is below 50%.", "Agree a simpler daily plan for the next week."));
            if (s.Trend is <= -15)
                found.Add(("discipline_drop", AlertSeverity.High, $"{s.Name}: discipline down {-s.Trend} points", "The last four weeks are much weaker than the four before.", "Ask what changed; offer a one-to-one."));
            if (day > 7 && !s.AssessmentDone)
                found.Add(("assessment_pending", AlertSeverity.Low, $"{s.Name} has not finished the assessment", "The profile and coaching depend on it.", "Remind them and offer help with the questions."));
            if (day > 45 && s.VerifiedPremium == 0)
                found.Add(("no_business", AlertSeverity.Medium, $"{s.Name}: no verified business yet", "No verified policy after 45 days.", "Review the pipeline together and plan prospecting."));
            if (day > 14 && s.Engagement.Level == "low")
                found.Add(("low_engagement", AlertSeverity.Low, $"{s.Name}: low engagement ({s.Engagement.Score})", "Little reporting, learning or session attendance.", "Invite them to this week's live session."));
            foreach (var f in found)
            {
                var dedup = $"{e.UserId:N}:{f.Kind}:{now.Year}-W{week}";
                if (await db.InterventionAlerts.AnyAsync(a => a.DedupKey == dedup, ct)) continue;
                if (await db.InterventionAlerts.AnyAsync(a => a.AgentId == e.UserId && a.Kind == f.Kind && (a.Status == AlertStatus.Open || a.Status == AlertStatus.Acknowledged), ct)) continue;
                db.InterventionAlerts.Add(new InterventionAlert
                {
                    AgentId = e.UserId, Kind = f.Kind, Severity = f.Sev, Title = f.Title, Detail = f.Detail, SuggestedAction = f.Action, AssignedTo = mentor,
                    DedupKey = dedup, CreatedAt = now,
                });
                if (mentor is { } m) notifications.Notify(m, "alert", f.Title, f.Action, $"/admin/agents/{e.UserId}", "alert:" + dedup);
                raised++;
            }
            if (s.DaysSinceReport is < 3)
                await db.InterventionAlerts.Where(a => a.AgentId == e.UserId && a.Kind == "no_report" && (a.Status == AlertStatus.Open || a.Status == AlertStatus.Acknowledged))
                    .ExecuteUpdateAsync(x => x.SetProperty(a => a.Status, AlertStatus.Resolved).SetProperty(a => a.ResolvedAt, now)
                        .SetProperty(a => a.ResolutionNote, "Reporting again."), ct);
        }
        await db.SaveChangesAsync(ct);
        return raised;
    }

    public async Task<List<AlertDto>> AlertsAsync(AlertStatus? status, string? kind, Guid? agentId, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.AlertsManage, ct);
        var agents = await access.VisibleAgentsAsync(me, Permissions.AlertsManage, ct);
        var q = db.InterventionAlerts.AsNoTracking().Where(a => agents.Any(u => u.Id == a.AgentId));
        q = status is { } st ? q.Where(a => a.Status == st) : q.Where(a => a.Status == AlertStatus.Open || a.Status == AlertStatus.Acknowledged);
        if (!string.IsNullOrWhiteSpace(kind)) q = q.Where(a => a.Kind == kind);
        if (agentId is { } aid) q = q.Where(a => a.AgentId == aid);
        var rows = await q.OrderByDescending(a => a.Severity).ThenByDescending(a => a.CreatedAt).Take(300).ToListAsync(ct);
        return await MapAlertsAsync(rows, ct);
    }

    public async Task<AlertDto> ActAsync(Guid id, AlertActionRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var a = await db.InterventionAlerts.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Alert");
        await access.RequireAgentAsync(me, Permissions.AlertsManage, a.AgentId, ct);
        if (req.Status is AlertStatus.Resolved or AlertStatus.Dismissed && string.IsNullOrWhiteSpace(req.Note))
            throw AppException.Validation("alert.note", "Say what was done.");
        if (req.AssignTo is { } to) { await access.RequireAgentAsync(to, Permissions.AlertsManage, a.AgentId, ct); a.AssignedTo = to; notifications.Notify(to, "alert", a.Title, a.SuggestedAction ?? a.Detail, $"/admin/agents/{a.AgentId}"); }
        a.Status = req.Status;
        if (req.Status == AlertStatus.Acknowledged) a.AcknowledgedAt ??= clock.UtcNow;
        if (req.Status is AlertStatus.Resolved or AlertStatus.Dismissed) { a.ResolvedAt = clock.UtcNow; a.ResolvedBy = me; a.ResolutionNote = req.Note!.Trim(); }
        audit.Record("alert." + req.Status.ToString().ToLowerInvariant(), "alert", a.Id, req.Note);
        await db.SaveChangesAsync(ct);
        return (await MapAlertsAsync(new() { a }, ct)).Single();
    }

    private async Task<List<AlertDto>> MapAlertsAsync(List<InterventionAlert> rows, CancellationToken ct)
    {
        var ids = rows.SelectMany(a => new[] { a.AgentId, a.AssignedTo ?? Guid.Empty }).Distinct().ToList();
        var names = await db.Users.Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        return rows.Select(a => new AlertDto(a.Id, a.AgentId, names.GetValueOrDefault(a.AgentId, ""), a.Kind, a.Severity, a.Title, a.Detail, a.SuggestedAction, a.Status,
            a.AssignedTo, a.AssignedTo is { } t ? names.GetValueOrDefault(t) : null, a.CreatedAt, a.ResolvedAt, a.ResolutionNote)).ToList();
    }

    // ----- journey timeline -----

    /// <summary>The agent's programme journey in one list: milestones, reports streaks, learning, sessions, queries, recognition and cases.</summary>
    public async Task<List<TimelineEntry>> TimelineAsync(Guid? agentId, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var id = agentId ?? me;
        var staffView = id != me;
        if (staffView) await access.RequireAgentAsync(me, Permissions.UsersView, id, ct);
        var list = new List<TimelineEntry>();
        var enrol = await db.Enrolments.AsNoTracking().Include(e => e.Cohort).Where(e => e.UserId == id).OrderByDescending(e => e.EnrolledAt).FirstOrDefaultAsync(ct);
        if (enrol is not null)
        {
            list.Add(new(enrol.EnrolledAt, "enrolled", $"Joined {enrol.Cohort!.Name}", null, null));
            if (enrol.Cohort.Day1Date is { } d1) list.Add(new(new DateTimeOffset(d1.ToDateTime(enrol.Cohort.Day1Time), TimeSpan.FromHours(5.5)), "day1", "Day 1 of the programme", null, null));
            var reports = await db.DailyReports.AsNoTracking().Where(r => r.EnrolmentId == enrol.Id).OrderBy(r => r.Date).Select(r => new { r.ProgrammeDay, r.SubmittedAt }).ToListAsync(ct);
            foreach (var r in reports.Where(r => r.ProgrammeDay is 1 or 7 or 30 or 50 or 100 or 150 or 200 or 250 or 300 or 365))
                list.Add(new(r.SubmittedAt, "report_milestone", $"Reported on day {r.ProgrammeDay}", null, "/more/history"));
            var goals = await db.GoalVersions.AsNoTracking().Where(g => g.EnrolmentId == enrol.Id).Select(g => new { g.VersionNumber, g.LockedAt }).ToListAsync(ct);
            foreach (var g in goals) list.Add(new(g.LockedAt, "goal", g.VersionNumber == 1 ? "Annual goal locked" : $"Goal revised (version {g.VersionNumber})", null, "/plan"));
            var policies = await db.BusinessEntries.AsNoTracking().Where(b => b.EnrolmentId == enrol.Id && b.Status == VerificationStatus.Verified).OrderBy(b => b.Date)
                .Select(b => new { b.Date, b.FirstYearPremium }).ToListAsync(ct);
            for (var i = 0; i < policies.Count; i++)
                if (i == 0 || (i + 1) % 10 == 0)
                    list.Add(new(new DateTimeOffset(policies[i].Date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero), "business", i == 0 ? "First verified policy" : $"{i + 1} verified policies", null, "/plan"));
        }
        var attempt = await db.AssessmentAttempts.AsNoTracking().Where(a => a.UserId == id && a.Status == AttemptStatus.Submitted).OrderBy(a => a.SubmittedAt).FirstOrDefaultAsync(ct);
        if (attempt?.SubmittedAt is { } sub) list.Add(new(sub, "assessment", "Assessment submitted", null, "/assessment"));
        var badges = await db.AgentAchievements.AsNoTracking().Where(a => a.UserId == id).Join(db.Achievements, a => a.AchievementId, b => b.Id, (a, b) => new { a.EarnedAt, b.Name }).ToListAsync(ct);
        list.AddRange(badges.Select(b => new TimelineEntry(b.EarnedAt, "achievement", "Badge: " + b.Name, null, "/more/achievements")));
        var courses = await db.LessonProgress.AsNoTracking().Where(p => p.UserId == id).Join(db.Lessons, p => p.LessonId, l => l.Id, (p, l) => new { p.CompletedAt, l.CourseId }).ToListAsync(ct);
        foreach (var g in courses.GroupBy(c => c.CourseId))
        {
            var total = await db.Lessons.CountAsync(l => l.CourseId == g.Key, ct);
            if (total > 0 && g.Count() >= total)
            {
                var title = await db.Courses.Where(c => c.Id == g.Key).Select(c => c.Title).FirstAsync(ct);
                list.Add(new(g.Max(x => x.CompletedAt), "course", "Completed course: " + title, null, "/learn"));
            }
        }
        var sessions = await db.WebinarRegistrations.AsNoTracking().Where(r => r.UserId == id && r.Attended).Join(db.Webinars, r => r.WebinarId, w => w.Id, (r, w) => new { w.StartsAt, w.Title }).ToListAsync(ct);
        list.AddRange(sessions.Select(s => new TimelineEntry(s.StartsAt, "webinar", "Attended: " + s.Title, null, "/learn/webinars")));
        var queries = await db.MentorQueries.AsNoTracking().Where(q => q.AgentId == id).Select(q => new { q.CreatedAt, q.Subject, q.ResolvedAt }).ToListAsync(ct);
        list.AddRange(queries.Select(q => new TimelineEntry(q.CreatedAt, "query", "Asked: " + q.Subject, q.ResolvedAt is null ? "Open" : "Resolved", "/mentor")));
        var rewards = await db.Rewards.AsNoTracking().Where(r => r.AgentId == id && (r.Status == Domain.Governance.RewardStatus.Approved || r.Status == Domain.Governance.RewardStatus.Fulfilled))
            .Select(r => new { r.ProposedAt, r.Title }).ToListAsync(ct);
        list.AddRange(rewards.Select(r => new TimelineEntry(r.ProposedAt, "reward", "Reward: " + r.Title, null, "/more/achievements")));
        var cases = await db.AccountabilityCases.AsNoTracking().Where(c => c.AgentId == id && c.NoticeIssuedAt != null).Select(c => new { At = c.NoticeIssuedAt!.Value, c.Number, c.Status }).ToListAsync(ct);
        list.AddRange(cases.Select(c => new TimelineEntry(c.At, "case", $"Accountability notice {c.Number}", c.Status.ToString(), "/more/accountability")));
        if (staffView) { audit.Record("timeline.viewed", "user", id); await db.SaveChangesAsync(ct); }
        return list.OrderByDescending(x => x.At).ToList();
    }

    // ----- learning preferences and mentor category -----

    private static readonly Dictionary<string, string> MentorCategories = new()
    {
        ["Prospecting"] = "Prospecting coach",
        ["Sales"] = "Sales conversion coach",
        ["Knowledge"] = "Product specialist",
        ["Discipline"] = "Accountability partner",
        ["Customer relationships"] = "Relationship and servicing mentor",
        ["Confidence"] = "Motivation mentor",
        ["Motivation"] = "Motivation mentor",
        ["Commitment"] = "Accountability partner",
    };

    /// <summary>From the personality, working-preference and learning answers, plus the weakest scored dimension.</summary>
    public static LearningProfile BuildLearningProfile(IReadOnlyDictionary<string, JsonElement> answers, IReadOnlyList<string> developmentAreas, int? years)
    {
        string? One(string code) => answers.TryGetValue(code, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        List<string> Many(string code) => answers.TryGetValue(code, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList() : new();
        int? Num(string code) => answers.TryGetValue(code, out var v) && v.ValueKind == JsonValueKind.Number ? (int)Math.Round(v.GetDouble()) : null;
        bool Yes(string code) => string.Equals(One(code), "Yes", StringComparison.OrdinalIgnoreCase);

        var weakest = developmentAreas.FirstOrDefault(d => MentorCategories.ContainsKey(d));
        string category, reason;
        if (weakest is not null) { category = MentorCategories[weakest]; reason = $"Lowest scoring area: {weakest}."; }
        else if (years is < 2) { category = "Foundation mentor"; reason = "New to insurance: start with the basics and routine."; }
        else { category = "MDRT performance mentor"; reason = "No weak area stands out: focus on scaling up."; }
        if (Yes("Q6.8")) reason += " Asked for an MDRT member as mentor.";
        return new LearningProfile(Many("Q11.10"), One("Q12.1"), One("Q12.3"), One("Q12.6"), One("Q12.11"), Many("Q4.12"), Num("Q6.10") ?? Num("Q11.9"),
            Yes("Q6.8"), Yes("Q12.13"), category, reason.Trim());
    }

    public async Task<LearningProfile?> LearningProfileAsync(Guid? agentId, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var id = agentId ?? me;
        if (id != me) await access.RequireAgentAsync(me, Permissions.AssessmentView, id, ct);
        var attempt = await db.AssessmentAttempts.AsNoTracking().Include(a => a.Answers).Where(a => a.UserId == id && a.Status == AttemptStatus.Submitted)
            .OrderByDescending(a => a.SubmittedAt).FirstOrDefaultAsync(ct);
        if (attempt is null) return null;
        var answers = attempt.Answers.GroupBy(a => a.QuestionCode).ToDictionary(g => g.Key, g => JsonDocument.Parse(g.First().ValueJson).RootElement.Clone());
        var profile = await db.SkillProfiles.AsNoTracking().Where(p => p.UserId == id).OrderByDescending(p => p.GeneratedAt).FirstOrDefaultAsync(ct);
        var years = await db.AgentProfiles.Where(p => p.UserId == id).Select(p => p.YearsAsAgent).FirstOrDefaultAsync(ct);
        return BuildLearningProfile(answers, profile?.DevelopmentAreas ?? new(), years);
    }

    // ----- development plan -----

    public async Task<PlanDto> PlanAsync(Guid? agentId, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var id = agentId ?? me;
        if (id != me) await RequirePlanEditorAsync(me, id, ct);
        var plan = await db.DevelopmentPlans.FirstOrDefaultAsync(p => p.AgentId == id, ct);
        if (plan is null)
        {
            plan = new DevelopmentPlan { AgentId = id, Items = await GenerateItemsAsync(id, ct), GeneratedAt = clock.UtcNow, UpdatedAt = clock.UtcNow };
            db.DevelopmentPlans.Add(plan);
            await db.SaveChangesAsync(ct);
        }
        return await ToPlanDtoAsync(plan, ct);
    }

    private async Task RequirePlanEditorAsync(Guid me, Guid agentId, CancellationToken ct)
    {
        var perm = await access.HasPermissionAsync(me, Permissions.MentorshipRespond, ct) ? Permissions.MentorshipRespond : Permissions.AlertsManage;
        await access.RequireAgentAsync(me, perm, agentId, ct);
    }

    /// <summary>One item per development area, with the matching coaching rule and up to two courses for that dimension.</summary>
    private async Task<List<PlanItem>> GenerateItemsAsync(Guid agentId, CancellationToken ct)
    {
        var profile = await db.SkillProfiles.AsNoTracking().Where(p => p.UserId == agentId).OrderByDescending(p => p.GeneratedAt).FirstOrDefaultAsync(ct);
        var areas = profile?.DevelopmentAreas ?? new();
        if (areas.Count == 0) areas = new() { "Discipline" };
        var rules = await db.CoachingRules.AsNoTracking().Where(r => r.IsActive).ToListAsync(ct);
        var courses = await db.Courses.AsNoTracking().Where(c => c.IsPublished && c.ArchivedAt == null && c.Dimension != null).Select(c => new { c.Id, c.Dimension }).ToListAsync(ct);
        var due = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime).AddDays(30);
        return areas.Select(a => new PlanItem(Guid.NewGuid(), a, $"Raise {a.ToLowerInvariant()} over the next 30 days",
            rules.Where(r => r.Dimension == a).Select(r => r.Recommendation).DefaultIfEmpty($"Agree one weekly practice for {a.ToLowerInvariant()} with your mentor.").ToList(),
            courses.Where(c => c.Dimension == a).Take(2).Select(c => c.Id).ToList(), due, PlanItemStatus.NotStarted, null)).ToList();
    }

    public async Task<PlanDto> SavePlanAsync(Guid agentId, SavePlanRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await RequirePlanEditorAsync(me, agentId, ct);
        if (req.Items.Count > 12) throw AppException.Validation("plan.size", "Keep the plan to 12 items or fewer.");
        if (req.Items.Any(i => string.IsNullOrWhiteSpace(i.Area) || string.IsNullOrWhiteSpace(i.Goal))) throw AppException.Validation("plan.item", "Each item needs an area and a goal.");
        var plan = await db.DevelopmentPlans.FirstOrDefaultAsync(p => p.AgentId == agentId, ct);
        if (plan is null) { plan = new DevelopmentPlan { AgentId = agentId, GeneratedAt = clock.UtcNow }; db.DevelopmentPlans.Add(plan); }
        else plan.Version++;
        plan.Items = req.Items.Select(i => i with { Id = i.Id == Guid.Empty ? Guid.NewGuid() : i.Id, Area = i.Area.Trim(), Goal = i.Goal.Trim() }).ToList();
        plan.UpdatedAt = clock.UtcNow; plan.UpdatedBy = me;
        audit.Record("plan.saved", "user", agentId, after: new { plan.Version, items = plan.Items.Count });
        notifications.Notify(agentId, "plan", "Your development plan was updated", "Open it to see this month's focus.", "/more/plan");
        await db.SaveChangesAsync(ct);
        return await ToPlanDtoAsync(plan, ct);
    }

    /// <summary>The agent marks their own plan items as started or done.</summary>
    public async Task<PlanDto> SetItemStatusAsync(Guid itemId, PlanItemStatusRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var plan = await db.DevelopmentPlans.FirstOrDefaultAsync(p => p.AgentId == me, ct) ?? throw AppException.NotFound("Plan");
        var idx = plan.Items.FindIndex(i => i.Id == itemId);
        if (idx < 0) throw AppException.NotFound("Plan item");
        plan.Items = plan.Items.Select((i, n) => n == idx ? i with { Status = req.Status } : i).ToList();
        plan.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return await ToPlanDtoAsync(plan, ct);
    }

    private async Task<PlanDto> ToPlanDtoAsync(DevelopmentPlan p, CancellationToken ct)
    {
        var by = p.UpdatedBy is { } u ? await db.Users.Where(x => x.Id == u).Select(x => x.FullName).FirstOrDefaultAsync(ct) : null;
        return new PlanDto(p.Id, p.AgentId, p.Items, p.Version, p.GeneratedAt, p.UpdatedAt, by);
    }

    // ----- dashboards and comparison -----

    public async Task<MentorDashboard> MentorDashboardAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var perm = await access.HasPermissionAsync(me, Permissions.MentorshipRespond, ct) ? Permissions.MentorshipRespond : Permissions.AlertsManage;
        var roster = await ScopeSignalsAsync(me, perm, null, ct);
        var ids = roster.Select(r => r.AgentId).ToList();
        var now = clock.UtcNow;
        var openQ = await db.MentorQueries.Where(q => ids.Contains(q.AgentId) && LiveQuery.Contains(q.Status)).ToListAsync(ct);
        var alerts = await db.InterventionAlerts.AsNoTracking().Where(a => ids.Contains(a.AgentId) && (a.Status == AlertStatus.Open || a.Status == AlertStatus.Acknowledged))
            .OrderByDescending(a => a.Severity).ThenByDescending(a => a.CreatedAt).Take(100).ToListAsync(ct);
        return new MentorDashboard(roster.Count, roster.Count(r => r.Band == "green"), roster.Count(r => r.Band == "amber"), roster.Count(r => r.Band == "red"),
            alerts.Count, openQ.Count, openQ.Count(q => (q.FirstRespondedAt == null && q.FirstResponseDueAt < now) || q.ResolutionDueAt < now),
            roster.OrderByDescending(Risk).ThenBy(r => r.Discipline ?? 0).ToList(), await MapAlertsAsync(alerts, ct));
    }

    /// <summary>Founder and executive view across the whole programme (or one cohort).</summary>
    public async Task<ExecutiveDashboard> ExecutiveAsync(Guid? cohortId, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var all = await ScopeSignalsAsync(me, Permissions.ReportsView, cohortId, ct);
        var ids = all.Select(a => a.AgentId).ToList();
        var now = clock.UtcNow;
        var resolved = await db.MentorQueries.Where(q => ids.Contains(q.AgentId) && q.FirstRespondedAt != null && q.CreatedAt > now.AddDays(-90))
            .Select(q => new { q.FirstRespondedAt, q.FirstResponseDueAt }).ToListAsync(ct);
        var slaMet = resolved.Count == 0 ? 1.0 : resolved.Count(q => q.FirstResponseDueAt == null || q.FirstRespondedAt <= q.FirstResponseDueAt) / (double)resolved.Count;
        var regs = await db.WebinarRegistrations.Where(r => ids.Contains(r.UserId) && r.CancelledAt == null && db.Webinars.Any(w => w.Id == r.WebinarId && w.EndsAt < now && w.EndsAt > now.AddDays(-90)))
            .Select(r => r.Attended).ToListAsync(ct);
        var policies = await db.BusinessEntries.CountAsync(b => b.Status == VerificationStatus.Verified && db.Enrolments.Any(e => e.Id == b.EnrolmentId && ids.Contains(e.UserId)), ct);
        var alerts = await db.InterventionAlerts.Where(a => ids.Contains(a.AgentId) && (a.Status == AlertStatus.Open || a.Status == AlertStatus.Acknowledged)).Select(a => a.Severity).ToListAsync(ct);
        var cohorts = all.GroupBy(a => (a.CohortId, a.Cohort)).Select(g => new CohortLine(g.Key.CohortId, g.Key.Cohort, g.Count(),
            Avg(g.Select(x => x.Discipline)), g.Sum(x => x.VerifiedPremium), g.Count(x => x.Band == "green"),
            g.Count() == 0 ? 0 : Math.Round(g.Count(x => x.DaysSinceReport is 0 or 1) / (double)g.Count(), 2))).OrderBy(c => c.Name).ToList();
        var year = DateOnly.FromDateTime(now.UtcDateTime).Year;
        var verifiedCriterion = await db.MdrtCriteria.AnyAsync(c => (c.Year == year || c.Year == year + 1) && c.Verified, ct);
        return new ExecutiveDashboard(all.Count, all.Count(a => a.LastSignIn > now.AddDays(-7)), Avg(all.Select(a => a.Discipline)), Avg(all.Select(a => (int?)a.Engagement.Score)),
            all.GroupBy(a => a.Band ?? "none").ToDictionary(g => g.Key, g => g.Count()), all.Sum(a => a.VerifiedPremium), policies,
            all.Count(a => a.MdrtPercent >= Math.Min(100, (a.ProgrammeDay ?? 0) * 100 / 365)), alerts.Count, alerts.Count(s => s == AlertSeverity.High),
            all.Sum(a => a.OpenQueries), Math.Round(slaMet, 2), regs.Count == 0 ? 0 : Math.Round(regs.Count(x => x) / (double)regs.Count, 2),
            all.Count(a => a.AssessmentDone), all.Count(a => a.GoalLocked), cohorts,
            all.Where(a => Risk(a) == 2).OrderBy(a => a.Discipline ?? 0).Take(10).ToList(),
            all.Where(a => a.PerformanceScore is not null).OrderByDescending(a => a.PerformanceScore).Take(10).ToList(), verifiedCriterion);
    }

    private static int? Avg(IEnumerable<int?> xs)
    {
        var v = xs.Where(x => x is not null).Select(x => x!.Value).ToList();
        return v.Count == 0 ? null : (int)Math.Round(v.Average());
    }

    public async Task<List<AgentSignals>> CompareAsync(List<Guid> agentIds, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        if (agentIds.Count is < 2 or > 6) throw AppException.Validation("compare.count", "Compare between 2 and 6 agents.");
        var list = new List<AgentSignals>();
        foreach (var id in agentIds.Distinct())
        {
            await access.RequireAgentAsync(me, Permissions.ReportsView, id, ct);
            var e = await db.Enrolments.AsNoTracking().Include(x => x.Cohort).Where(x => x.UserId == id && x.Status == EnrolmentStatus.Active).FirstOrDefaultAsync(ct)
                    ?? throw AppException.NotFound("Agent");
            list.Add(await SignalsAsync(e, ct));
        }
        audit.Record("agents.compared", "user", null, after: new { agents = agentIds.Count });
        await db.SaveChangesAsync(ct);
        return list;
    }

    // ----- MDRT criteria -----

    public async Task<List<MdrtCriterionDto>> CriteriaAsync(CancellationToken ct = default)
    {
        current.RequireUserId();
        var rows = await db.MdrtCriteria.AsNoTracking().OrderByDescending(c => c.Year).ThenBy(c => c.Basis).ToListAsync(ct);
        var ids = rows.Where(r => r.VerifiedBy != null).Select(r => r.VerifiedBy!.Value).ToList();
        var names = await db.Users.Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        return rows.Select(c => new MdrtCriterionDto(c.Id, c.Year, c.Basis, c.Threshold, c.Currency, c.Source, c.Notes, c.Verified,
            c.VerifiedBy is { } v ? names.GetValueOrDefault(v) : null, c.VerifiedAt)).ToList();
    }

    /// <summary>Editing a criterion clears its verified flag: it must be checked against the source again.</summary>
    public async Task<List<MdrtCriterionDto>> SaveCriterionAsync(Guid? id, SaveMdrtCriterionRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.MdrtConfigure, ct);
        if (req.Year is < 2024 or > 2040) throw AppException.Validation("mdrt.year", "Enter the qualification year.");
        if (req.Threshold <= 0) throw AppException.Validation("mdrt.threshold", "Enter the requirement amount.");
        if (string.IsNullOrWhiteSpace(req.Source)) throw AppException.Validation("mdrt.source", "Name the official source (MDRT publication and date).");
        MdrtCriterion c;
        if (id is { } cid) c = await db.MdrtCriteria.FirstOrDefaultAsync(x => x.Id == cid, ct) ?? throw AppException.NotFound("Criterion");
        else
        {
            if (await db.MdrtCriteria.AnyAsync(x => x.Year == req.Year && x.Basis == req.Basis, ct)) throw AppException.Conflict("mdrt.exists", "That year and basis already exist; edit it instead.");
            c = new MdrtCriterion { CreatedBy = me, CreatedAt = clock.UtcNow };
            db.MdrtCriteria.Add(c);
        }
        var before = new { c.Year, c.Basis, c.Threshold, c.Source };
        c.Year = req.Year; c.Basis = req.Basis; c.Threshold = req.Threshold; c.Currency = req.Currency ?? "INR"; c.Source = req.Source.Trim(); c.Notes = req.Notes?.Trim();
        c.Verified = false; c.VerifiedBy = null; c.VerifiedAt = null; c.UpdatedAt = clock.UtcNow;
        audit.Record(id is null ? "mdrt.criterion_created" : "mdrt.criterion_updated", "mdrt_criterion", c.Id, before: id is null ? null : before, after: new { c.Year, c.Basis, c.Threshold, c.Source });
        await db.SaveChangesAsync(ct);
        return await CriteriaAsync(ct);
    }

    public async Task<List<MdrtCriterionDto>> VerifyCriterionAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.MdrtConfigure, ct);
        var c = await db.MdrtCriteria.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Criterion");
        c.Verified = true; c.VerifiedBy = me; c.VerifiedAt = clock.UtcNow;
        audit.Record("mdrt.criterion_verified", "mdrt_criterion", c.Id, after: new { c.Year, c.Basis, c.Threshold, c.Source });
        await db.SaveChangesAsync(ct);
        return await CriteriaAsync(ct);
    }

    // ----- private motivation -----

    public async Task<MotivationDto> MyMotivationAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var m = await db.PrivateMotivations.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == me, ct);
        return new MotivationDto(m?.Text ?? "", m?.Goals ?? new(), m?.UpdatedAt);
    }

    public async Task<MotivationDto> SaveMotivationAsync(SaveMotivationRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var text = req.Text?.Trim() ?? "";
        if (text.Length > 2000) throw AppException.Validation("motivation.length", "Keep it under 2000 characters.");
        var m = await db.PrivateMotivations.FirstOrDefaultAsync(x => x.UserId == me, ct);
        if (m is null) { m = new PrivateMotivation { UserId = me }; db.PrivateMotivations.Add(m); }
        m.Text = text; m.Goals = (req.Goals ?? new()).Select(g => g.Trim()).Where(g => g.Length > 0).Take(10).ToList(); m.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return new MotivationDto(m.Text, m.Goals, m.UpdatedAt);
    }
}
