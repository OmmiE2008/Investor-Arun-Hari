using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Application.Programme;
using Sureshot.Domain.Daily;
using Sureshot.Domain.Goals;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Programme;

namespace Sureshot.Application.Daily;

public record ReportDto(Guid Id, DateOnly Date, int ProgrammeDay, Dictionary<string, decimal> Values, string? Note, ReportStatus Status, DateTimeOffset SubmittedAt, bool Editable);
public record SaveReportRequest(DateOnly Date, Dictionary<string, decimal> Values, string? Note);
public record Discipline(int? Score, int Streak, int OnTime, int Late, int Missed, int EligibleDays, int? Trend = null);
public record EventDto(Guid Id, Guid? CohortId, DateOnly Date, TimeOnly? StartTime, int? DurationMinutes, EventKind Kind, string Title, string? Description,
    string? JoinUrl, bool Mandatory, bool Attended);
public record SaveEventRequest(Guid? CohortId, DateOnly Date, TimeOnly? StartTime, int? DurationMinutes, EventKind Kind, string Title,
    Dictionary<string, string>? TitleI18n, string? Description, string? JoinUrl, bool Mandatory);
public record LeaveDto(Guid Id, Guid AgentId, string AgentName, DateOnly From, DateOnly To, int Days, string Reason, LeaveStatus Status, DateTimeOffset RequestedAt, string? DecisionNote);
public record LeaveInput(DateOnly From, DateOnly To, string Reason);
public record CalendarDay(DateOnly Date, int? ProgrammeDay, string State, List<EventDto> Events);
public record ComplianceRow(Guid AgentId, string AgentName, string? Cohort, int? Score, int Streak, int Missed, DateOnly? LastReport, bool ReportedToday);

/// <summary>
/// Daily execution: one report per programme day, editable until the cohort cut-off plus grace, then locked.
/// Approved leave and holidays never count against the agent.
/// </summary>
public class DailyService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit,
    EnrolmentLookup enrolments, SettingsService settings, NotificationService notifications)
{
    /// <summary>What an agent reports each day. Labels are translated in the app.</summary>
    public static readonly string[] ActivityCodes = { "calls", "prospects", "meetings", "presentations", "policies", "premium" };

    public static DateTimeOffset Deadline(Cohort c, DateOnly date)
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone);
        var local = date.ToDateTime(c.DailyReportCutoff);
        return new DateTimeOffset(local, tz.GetUtcOffset(local)).AddMinutes(c.ReportGraceMinutes);
    }

    public static DateTimeOffset Cutoff(Cohort c, DateOnly date)
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone);
        var local = date.ToDateTime(c.DailyReportCutoff);
        return new DateTimeOffset(local, tz.GetUtcOffset(local));
    }

    // ---------- Agent ----------

    public async Task<ReportDto> SaveReportAsync(SaveReportRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var e = await enrolments.RequireActiveAsync(me, ct);
        var c = e.Cohort!;
        var day = EnrolmentLookup.DayNumber(c, req.Date) ?? throw AppException.Validation("report.outside_programme", "That date is outside your programme.");
        if (req.Date > enrolments.Today(c)) throw AppException.Validation("report.future", "You can only report for today or earlier.");
        var now = clock.UtcNow;
        if (now > Deadline(c, req.Date)) throw AppException.Conflict("report.closed", "Reporting for that day has closed.");
        var values = new Dictionary<string, decimal>();
        foreach (var (k, v) in req.Values ?? new())
        {
            if (!ActivityCodes.Contains(k)) continue;
            if (v < 0 || v > (k == "premium" ? 100_000_000 : 1000)) throw AppException.Validation("report.invalid", $"Check the number for {k}.");
            values[k] = v;
        }
        var report = await db.DailyReports.FirstOrDefaultAsync(r => r.EnrolmentId == e.Id && r.Date == req.Date, ct);
        var isNew = report is null;
        report ??= new DailyReport { EnrolmentId = e.Id, Date = req.Date, ProgrammeDay = day, SubmittedAt = now };
        report.Values = values;
        report.Note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim()[..Math.Min(req.Note.Trim().Length, 1000)];
        report.UpdatedAt = now;
        if (isNew)
        {
            report.Status = now > Cutoff(c, req.Date) ? ReportStatus.Late : ReportStatus.Submitted;
            db.DailyReports.Add(report);
        }
        audit.Record(isNew ? "daily.reported" : "daily.report_edited", "daily_report", report.Id, after: values);
        await db.SaveChangesAsync(ct);
        return ToDto(report, c, now);
    }

    public async Task<List<ReportDto>> MyReportsAsync(int days, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var e = await enrolments.RequireActiveAsync(me, ct);
        var since = enrolments.Today(e.Cohort!).AddDays(-Math.Clamp(days, 1, 400));
        var rows = await db.DailyReports.AsNoTracking().Where(r => r.EnrolmentId == e.Id && r.Date >= since).OrderByDescending(r => r.Date).ToListAsync(ct);
        var now = clock.UtcNow;
        return rows.Select(r => ToDto(r, e.Cohort!, now)).ToList();
    }

    public async Task<Dictionary<string, decimal>> DailyTargetsAsync(Guid enrolmentId, CancellationToken ct)
    {
        var values = await db.GoalCurrents.AsNoTracking().Where(c => c.EnrolmentId == enrolmentId)
            .Join(db.GoalVersions, c => c.GoalVersionId, v => v.Id, (c, v) => v.Values).FirstOrDefaultAsync(ct) ?? new();
        var perWeek = Math.Max(1, await settings.GetIntAsync("daily.working_days_per_week", ct));
        var t = new Dictionary<string, decimal>();
        if (values.TryGetValue("daily_calls", out var calls)) t["calls"] = calls;
        if (values.TryGetValue("daily_prospects", out var p)) t["prospects"] = p;
        if (values.TryGetValue("weekly_meetings", out var m)) t["meetings"] = Math.Round(m / perWeek, 1);
        if (values.TryGetValue("weekly_presentations", out var pr)) t["presentations"] = Math.Round(pr / perWeek, 1);
        return t;
    }

    public async Task<Discipline> DisciplineAsync(Enrolment e, CancellationToken ct)
    {
        var c = e.Cohort ?? await db.Cohorts.AsNoTracking().FirstAsync(x => x.Id == e.CohortId, ct);
        var reports = await db.DailyReports.AsNoTracking().Where(r => r.EnrolmentId == e.Id).ToListAsync(ct);
        var off = await NonWorkingDaysAsync(e, c, ct);
        var targets = await DailyTargetsAsync(e.Id, ct);
        var weight = await settings.GetIntAsync("discipline.reporting_weight", ct);
        return ComputeDiscipline(c, enrolments.Today(c), clock.UtcNow, reports, off, targets, weight);
    }

    /// <summary>Holidays and approved leave days for this agent.</summary>
    public async Task<HashSet<DateOnly>> NonWorkingDaysAsync(Enrolment e, Cohort c, CancellationToken ct)
    {
        var holidays = await db.ProgrammeEvents.AsNoTracking().Where(x => x.Kind == EventKind.Holiday && (x.CohortId == null || x.CohortId == c.Id))
            .Select(x => x.Date).ToListAsync(ct);
        var leave = await db.LeaveRequests.AsNoTracking().Where(l => l.EnrolmentId == e.Id && l.Status == LeaveStatus.Approved).ToListAsync(ct);
        var set = holidays.ToHashSet();
        foreach (var l in leave) for (var d = l.From; d <= l.To; d = d.AddDays(1)) set.Add(d);
        return set;
    }

    /// <summary>
    /// Score = reporting share (on time 1, late 0.5) × weight + activity against daily targets × (100 - weight).
    /// Days still open for reporting are not counted as missed.
    /// </summary>
    public static Discipline ComputeDiscipline(Cohort c, DateOnly today, DateTimeOffset now, IReadOnlyList<DailyReport> reports, IReadOnlySet<DateOnly> off,
        IReadOnlyDictionary<string, decimal> targets, int reportingWeight)
    {
        if (c.Day1Date is not { } d1 || today < d1) return new Discipline(null, 0, 0, 0, 0, 0);
        var byDate = reports.ToDictionary(r => r.Date);
        var end = c.EndDate is { } ed && ed < today ? ed : today;
        int eligible = 0, onTime = 0, late = 0, missed = 0;
        var activity = new List<decimal>();
        for (var d = d1; d <= end; d = d.AddDays(1))
        {
            var open = now <= Deadline(c, d);
            if (off.Contains(d)) continue;
            if (byDate.TryGetValue(d, out var r))
            {
                eligible++;
                if (r.Status == ReportStatus.Late) late++; else onTime++;
                var ratios = targets.Where(t => t.Value > 0).Select(t => Math.Min(1m, r.Values.GetValueOrDefault(t.Key) / t.Value)).ToList();
                if (ratios.Count > 0) activity.Add(ratios.Average());
            }
            else if (!open) { eligible++; missed++; }
        }
        // Streak: consecutive reported working days, counting back from the latest day that is closed or reported.
        var streak = 0;
        for (var d = end; d >= d1; d = d.AddDays(-1))
        {
            if (off.Contains(d)) continue;
            if (byDate.ContainsKey(d)) streak++;
            else if (now <= Deadline(c, d)) continue;
            else break;
        }
        if (eligible == 0) return new Discipline(null, streak, 0, 0, 0, 0);
        var reporting = (onTime + 0.5m * late) / eligible;
        var act = activity.Count > 0 ? activity.Sum() / eligible : reporting;
        var w = Math.Clamp(reportingWeight, 0, 100) / 100m;
        var score = (int)Math.Round(100 * (w * reporting + (1 - w) * act));
        return new Discipline(score, streak, onTime, late, missed, eligible);
    }

    public async Task<List<CalendarDay>> MyCalendarAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        if (to < from || to.DayNumber - from.DayNumber > 62) throw AppException.Validation("calendar.range", "Pick up to two months.");
        var e = await enrolments.RequireActiveAsync(me, ct);
        var c = e.Cohort!;
        var events = await EventsAsync(c.Id, me, from, to, ct);
        var reports = await db.DailyReports.AsNoTracking().Where(r => r.EnrolmentId == e.Id && r.Date >= from && r.Date <= to).ToDictionaryAsync(r => r.Date, ct);
        var off = await NonWorkingDaysAsync(e, c, ct);
        var leaveDays = await db.LeaveRequests.AsNoTracking().Where(l => l.EnrolmentId == e.Id && l.Status == LeaveStatus.Approved && l.To >= from && l.From <= to).ToListAsync(ct);
        var today = enrolments.Today(c);
        var now = clock.UtcNow;
        var days = new List<CalendarDay>();
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            var pd = EnrolmentLookup.DayNumber(c, d);
            var dayEvents = events.Where(x => x.Date == d).ToList();
            string state = pd is null ? "outside"
                : leaveDays.Any(l => l.From <= d && l.To >= d) ? "leave"
                : dayEvents.Any(x => x.Kind == EventKind.Holiday) ? "holiday"
                : reports.TryGetValue(d, out var r) ? (r.Status == ReportStatus.Late ? "late" : "reported")
                : d > today ? "upcoming"
                : now <= Deadline(c, d) ? "due" : "missed";
            days.Add(new CalendarDay(d, pd, state, dayEvents));
        }
        return days;
    }

    public async Task<List<EventDto>> EventsAsync(Guid cohortId, Guid userId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var rows = await db.ProgrammeEvents.AsNoTracking()
            .Where(x => (x.CohortId == null || x.CohortId == cohortId) && x.Date >= from && x.Date <= to)
            .OrderBy(x => x.Date).ThenBy(x => x.StartTime).ToListAsync(ct);
        var ids = rows.Select(r => r.Id).ToList();
        var attended = await db.EventAttendances.Where(a => a.UserId == userId && ids.Contains(a.EventId)).Select(a => a.EventId).ToListAsync(ct);
        var locale = await db.Users.Where(u => u.Id == userId).Select(u => u.Locale).FirstOrDefaultAsync(ct) ?? "en";
        return rows.Select(r => ToDto(r, attended.Contains(r.Id), locale)).ToList();
    }

    public async Task<string?> AttendAsync(Guid eventId, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var e = await enrolments.RequireActiveAsync(me, ct);
        var ev = await db.ProgrammeEvents.AsNoTracking().FirstOrDefaultAsync(x => x.Id == eventId && (x.CohortId == null || x.CohortId == e.CohortId), ct)
                 ?? throw AppException.NotFound("Event");
        if (!await db.EventAttendances.AnyAsync(a => a.EventId == eventId && a.UserId == me, ct))
        {
            db.EventAttendances.Add(new EventAttendance { EventId = eventId, UserId = me, At = clock.UtcNow });
            await db.SaveChangesAsync(ct);
        }
        return ev.JoinUrl;
    }

    public async Task<LeaveDto> RequestLeaveAsync(LeaveInput req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var e = await enrolments.RequireActiveAsync(me, ct);
        if (req.To < req.From) throw AppException.Validation("leave.dates", "The end date is before the start date.");
        if (req.From < enrolments.Today(e.Cohort!)) throw AppException.Validation("leave.past", "Leave must start today or later.");
        if (string.IsNullOrWhiteSpace(req.Reason)) throw AppException.Validation("leave.reason", "Add a short reason.");
        var days = req.To.DayNumber - req.From.DayNumber + 1;
        if (days > await settings.GetIntAsync("leave.max_days_per_request", ct)) throw AppException.Validation("leave.too_long", "That is longer than one leave request allows.");
        var existing = await db.LeaveRequests.Where(l => l.EnrolmentId == e.Id && (l.Status == LeaveStatus.Pending || l.Status == LeaveStatus.Approved)).ToListAsync(ct);
        if (existing.Any(l => l.From <= req.To && l.To >= req.From)) throw AppException.Conflict("leave.overlap", "You already have leave on some of these days.");
        if (existing.Sum(l => l.Days) + days > await settings.GetIntAsync("leave.max_days_per_year", ct))
            throw AppException.Validation("leave.quota", "This would go over your leave allowance for the programme.");
        var l = new LeaveRequest { EnrolmentId = e.Id, From = req.From, To = req.To, Reason = req.Reason.Trim(), RequestedAt = clock.UtcNow };
        db.LeaveRequests.Add(l);
        audit.Record("leave.requested", "leave_request", l.Id, after: new { req.From, req.To });
        await db.SaveChangesAsync(ct);
        return ToDto(l, me, "");
    }

    public async Task<List<LeaveDto>> MyLeaveAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var e = await enrolments.RequireActiveAsync(me, ct);
        return (await db.LeaveRequests.AsNoTracking().Where(l => l.EnrolmentId == e.Id).OrderByDescending(l => l.From).ToListAsync(ct))
            .Select(l => ToDto(l, me, "")).ToList();
    }

    public async Task CancelLeaveAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var e = await enrolments.RequireActiveAsync(me, ct);
        var l = await db.LeaveRequests.FirstOrDefaultAsync(x => x.Id == id && x.EnrolmentId == e.Id, ct) ?? throw AppException.NotFound("Leave");
        if (l.Status != LeaveStatus.Pending) throw AppException.Conflict("leave.decided", "Only pending leave can be cancelled.");
        l.Status = LeaveStatus.Cancelled;
        await db.SaveChangesAsync(ct);
    }

    // ---------- Admin ----------

    public async Task<List<EventDto>> ListEventsAsync(Guid? cohortId, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.DailyView, ct);
        var rows = await db.ProgrammeEvents.AsNoTracking().Where(x => (cohortId == null || x.CohortId == null || x.CohortId == cohortId) && x.Date >= from && x.Date <= to)
            .OrderBy(x => x.Date).ThenBy(x => x.StartTime).ToListAsync(ct);
        return rows.Select(r => ToDto(r, false, "en")).ToList();
    }

    public async Task<EventDto> SaveEventAsync(Guid? id, SaveEventRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.CalendarManage, ct);
        if (req.CohortId is { } cid) await access.RequireCohortAsync(me, Permissions.CalendarManage, cid, ct);
        if (string.IsNullOrWhiteSpace(req.Title)) throw AppException.Validation("event.title", "Add a title.");
        if (!Links.IsSafe(req.JoinUrl))
            throw AppException.Validation("event.url", "The joining link must start with https://");
        ProgrammeEvent ev;
        if (id is { } eid) ev = await db.ProgrammeEvents.FirstOrDefaultAsync(x => x.Id == eid, ct) ?? throw AppException.NotFound("Event");
        else { ev = new ProgrammeEvent { CreatedAt = clock.UtcNow }; db.ProgrammeEvents.Add(ev); }
        ev.CohortId = req.CohortId; ev.Date = req.Date; ev.StartTime = req.StartTime; ev.DurationMinutes = req.DurationMinutes; ev.Kind = req.Kind;
        ev.Title = req.Title.Trim(); ev.TitleI18n = req.TitleI18n ?? new(); ev.Description = req.Description?.Trim(); ev.JoinUrl = req.JoinUrl?.Trim(); ev.Mandatory = req.Mandatory;
        audit.Record(id is null ? "event.created" : "event.updated", "programme_event", ev.Id, after: new { ev.Title, ev.Date, ev.Kind });
        await db.SaveChangesAsync(ct);
        return ToDto(ev, false, "en");
    }

    public async Task DeleteEventAsync(Guid id, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.CalendarManage, ct);
        var ev = await db.ProgrammeEvents.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Event");
        db.ProgrammeEvents.Remove(ev);
        await db.EventAttendances.Where(a => a.EventId == id).ExecuteDeleteAsync(ct);
        audit.Record("event.deleted", "programme_event", id, before: new { ev.Title, ev.Date });
        await db.SaveChangesAsync(ct);
    }

    public async Task<List<LeaveDto>> ListLeaveAsync(LeaveStatus? status, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.DailyView, ct);
        var agents = await access.VisibleAgentsAsync(me, Permissions.DailyView, ct);
        var rows = await db.LeaveRequests.AsNoTracking().Where(l => status == null || l.Status == status)
            .Join(db.Enrolments, l => l.EnrolmentId, e => e.Id, (l, e) => new { l, e.UserId })
            .Where(x => agents.Any(a => a.Id == x.UserId))
            .Join(db.Users, x => x.UserId, u => u.Id, (x, u) => new { x.l, x.UserId, u.FullName })
            .OrderBy(x => x.l.From).ToListAsync(ct);
        return rows.Select(x => ToDto(x.l, x.UserId, x.FullName)).ToList();
    }

    public async Task<LeaveDto> DecideLeaveAsync(Guid id, bool approve, string? note, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var l = await db.LeaveRequests.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Leave");
        var e = await db.Enrolments.AsNoTracking().FirstAsync(x => x.Id == l.EnrolmentId, ct);
        var agent = await access.RequireAgentAsync(me, Permissions.LeaveApprove, e.UserId, ct);
        if (l.Status != LeaveStatus.Pending) throw AppException.Conflict("leave.decided", "This leave has already been decided.");
        if (!approve && string.IsNullOrWhiteSpace(note)) throw AppException.Validation("reason.required", "Give a reason for declining.");
        l.Status = approve ? LeaveStatus.Approved : LeaveStatus.Rejected;
        l.DecidedBy = me; l.DecidedAt = clock.UtcNow; l.DecisionNote = note?.Trim();
        notifications.Notify(e.UserId, "leave", approve ? "Leave approved" : "Leave declined",
            $"{l.From:d MMM} to {l.To:d MMM}" + (string.IsNullOrWhiteSpace(note) ? "" : $": {note}"), "/more/leave");
        audit.Record(approve ? "leave.approved" : "leave.rejected", "leave_request", l.Id, note);
        await db.SaveChangesAsync(ct);
        return ToDto(l, e.UserId, agent.FullName);
    }

    /// <summary>Who reported today, streaks and scores, worst first so admins act on the top rows.</summary>
    public async Task<List<ComplianceRow>> ComplianceAsync(Guid? cohortId, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.DailyView, ct);
        var agents = await access.VisibleAgentsAsync(me, Permissions.DailyView, ct);
        var enrols = await db.Enrolments.AsNoTracking().Include(e => e.Cohort)
            .Where(e => e.Status == EnrolmentStatus.Active && (cohortId == null || e.CohortId == cohortId) && agents.Any(a => a.Id == e.UserId))
            .Join(db.Users, e => e.UserId, u => u.Id, (e, u) => new { e, u.FullName }).ToListAsync(ct);
        var ids = enrols.Select(x => x.e.Id).ToList();
        var reports = (await db.DailyReports.AsNoTracking().Where(r => ids.Contains(r.EnrolmentId)).ToListAsync(ct)).ToLookup(r => r.EnrolmentId);
        var weight = await settings.GetIntAsync("discipline.reporting_weight", ct);
        var rows = new List<ComplianceRow>();
        foreach (var x in enrols)
        {
            var c = x.e.Cohort!;
            var today = enrolments.Today(c);
            var off = await NonWorkingDaysAsync(x.e, c, ct);
            var targets = await DailyTargetsAsync(x.e.Id, ct);
            var mine = reports[x.e.Id].ToList();
            var d = ComputeDiscipline(c, today, clock.UtcNow, mine, off, targets, weight);
            rows.Add(new ComplianceRow(x.e.UserId, x.FullName, c.Name, d.Score, d.Streak, d.Missed,
                mine.Count == 0 ? null : mine.Max(r => r.Date), mine.Any(r => r.Date == today)));
        }
        return rows.OrderBy(r => r.Score ?? 101).ThenBy(r => r.AgentName).ToList();
    }

    // ---------- mapping ----------

    private static ReportDto ToDto(DailyReport r, Cohort c, DateTimeOffset now) =>
        new(r.Id, r.Date, r.ProgrammeDay, r.Values, r.Note, r.Status, r.SubmittedAt, now <= Deadline(c, r.Date));

    private static EventDto ToDto(ProgrammeEvent e, bool attended, string locale) =>
        new(e.Id, e.CohortId, e.Date, e.StartTime, e.DurationMinutes, e.Kind,
            locale != "en" && e.TitleI18n.TryGetValue(locale, out var t) ? t : e.Title, e.Description, e.JoinUrl, e.Mandatory, attended);

    private static LeaveDto ToDto(LeaveRequest l, Guid agentId, string name) =>
        new(l.Id, agentId, name, l.From, l.To, l.Days, l.Reason, l.Status, l.RequestedAt, l.DecisionNote);
}
