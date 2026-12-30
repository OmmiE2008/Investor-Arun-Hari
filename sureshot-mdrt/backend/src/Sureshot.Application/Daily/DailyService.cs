using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Application.Programme;
using Sureshot.Domain.Daily;
using Sureshot.Domain.Goals;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Programme;

namespace Sureshot.Application.Daily;

public record ReportDto(Guid Id, DateOnly Date, int ProgrammeDay, Dictionary<string, decimal> Values, string? Note, ReportStatus Status, DateTimeOffset SubmittedAt, bool Editable, ReportAward? Award = null);
/// <summary>What sending the report earned, for the celebration on screen.</summary>
public record ReportAward(int Points, int Badges, string? NewLevel);
public record SaveReportRequest(DateOnly Date, Dictionary<string, decimal> Values, string? Note);
/// <summary>Discipline in the brief's terms. Score is overall; Today, Week and Month are period scores; null means "not applicable".</summary>
public record Discipline(int? Score, int Streak, int OnTime, int Late, int Missed, int EligibleDays, int? Trend = null, int? Today = null, int? Week = null,
    int? Month = null, decimal Earned = 0, decimal Possible = 0, List<MissedTask>? MissedTasks = null);
public record MissedTask(DateOnly Date, string Code, string Title, decimal Weight);
public record TaskView(Guid Id, string Code, string Title, string? Help, TaskSection Section, TaskType Type, TaskFrequency Frequency, string? ActivityCode,
    decimal? Target, string? Unit, decimal Weight, TaskPriority Priority, TimeOnly? DueTime, bool EvidenceRequired, bool Done, decimal? Value, string? Notes,
    string? EvidenceNote, Guid? EvidenceFileId, DateTimeOffset? CompletedAt, decimal? Completion, bool Applicable);
public record DayTasks(DateOnly Date, bool Editable, bool Reported, int? Score, decimal Earned, decimal Possible, List<TaskView> Tasks);
public record TaskInput(Guid TaskId, bool? Done, decimal? Value, string? Notes, string? EvidenceNote, Guid? EvidenceFileId);
public record SaveTasksRequest(DateOnly Date, List<TaskInput> Tasks);
public record TaskDefinitionDto(Guid Id, Guid? CohortId, string Code, string Title, Dictionary<string, string> TitleI18n, string? Help, TaskSection Section, TaskType Type,
    TaskFrequency Frequency, List<int> Days, int? DayOfMonth, string? ActivityCode, decimal? Target, string? Unit, decimal Weight, TaskPriority Priority,
    TimeOnly? DueTime, int MaxCreditPercent, bool EvidenceRequired, DateOnly? ActiveFrom, DateOnly? ActiveTo, bool IsActive, int SortOrder);
public record SaveTaskDefinitionRequest(Guid? CohortId, string Code, string Title, Dictionary<string, string>? TitleI18n, string? Help, TaskSection Section, TaskType Type,
    TaskFrequency Frequency, List<int>? Days, int? DayOfMonth, string? ActivityCode, decimal? Target, string? Unit, decimal Weight, TaskPriority Priority,
    TimeOnly? DueTime, int? MaxCreditPercent, bool EvidenceRequired, DateOnly? ActiveFrom, DateOnly? ActiveTo, bool IsActive, int SortOrder);
public record LeaveBalance(int AllowancePerYear, int AllowancePerMonth, int Used, int Pending, int Remaining);
public record EmergencyLeaveRequest(Guid AgentId, DateOnly From, DateOnly To, string Reason);
public record CorrectionInput(DateOnly Date, Dictionary<string, decimal> Values, string Reason);
public record CorrectionDto(Guid Id, Guid AgentId, string AgentName, DateOnly Date, Dictionary<string, decimal> Proposed, Dictionary<string, decimal>? Current,
    Dictionary<string, decimal>? Original, string Reason, CorrectionStatus Status, DateTimeOffset RequestedAt, string? DecisionNote);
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
    public static readonly string[] ActivityCodes = { "calls", "prospects", "meetings", "presentations", "followups", "proposals", "policies", "premium" };

    public static DateTimeOffset Deadline(Cohort c, DateOnly date)
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone);
        var local = date.ToDateTime(c.DailyReportCutoff);
        return new DateTimeOffset(local, tz.GetUtcOffset(local)).AddMinutes(c.ReportGraceMinutes).ToUniversalTime();
    }

    public static DateTimeOffset Cutoff(Cohort c, DateOnly date)
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone);
        var local = date.ToDateTime(c.DailyReportCutoff);
        return new DateTimeOffset(local, tz.GetUtcOffset(local)).ToUniversalTime();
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
        var values = CleanValues(req.Values);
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
        var entries = await db.TaskEntries.AsNoTracking().Where(x => x.EnrolmentId == e.Id).ToListAsync(ct);
        var tasks = await TasksForCohortAsync(c.Id, ct);
        var off = await NonWorkingDaysAsync(e, c, ct);
        var targets = await DailyTargetsAsync(e.Id, ct);
        return ComputeDiscipline(c, enrolments.Today(c), clock.UtcNow, reports, entries, tasks, off, targets);
    }

    public async Task<List<TaskDefinition>> TasksForCohortAsync(Guid cohortId, CancellationToken ct) =>
        await db.TaskDefinitions.AsNoTracking().Where(t => t.IsActive && (t.CohortId == null || t.CohortId == cohortId)).OrderBy(t => t.Section).ThenBy(t => t.SortOrder).ToListAsync(ct);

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

    /// <summary>Every applicable task on one day with its completion. Holidays and approved leave have no applicable tasks.</summary>
    public static List<DisciplineCalculator.TaskResult> DayResults(DateOnly d, DailyReport? report, IEnumerable<TaskEntry> entries, IReadOnlyList<TaskDefinition> tasks,
        IReadOnlyDictionary<string, decimal> targets)
    {
        var byTask = entries.Where(x => x.Date == d).ToDictionary(x => x.TaskId);
        var list = new List<DisciplineCalculator.TaskResult>();
        foreach (var t in tasks.Where(t => t.AppliesOn(d)))
        {
            byTask.TryGetValue(t.Id, out var en);
            decimal? value = t.ActivityCode is { } code ? report?.Values.GetValueOrDefault(code) : en?.Value;
            decimal? goal = t.ActivityCode is { } ac && targets.TryGetValue(ac, out var tv) ? tv : null;
            var hasEvidence = en?.EvidenceFileId != null || !string.IsNullOrWhiteSpace(en?.EvidenceNote);
            var comp = DisciplineCalculator.Completion(t, value, en?.Done ?? false, en?.Notes, hasEvidence, goal);
            list.Add(new(d, t.Id, t.Code, t.Title, t.Weight, comp ?? 0, comp is not null,
                comp is null ? "no target" : t.Type is TaskType.Numeric or TaskType.Duration ? $"{value ?? 0:0.##} of {t.Target ?? goal:0.##}" : null));
        }
        return list;
    }

    /// <summary>
    /// Discipline = weighted completed applicable tasks ÷ applicable task weights × 100 (prompt 9, blueprint 8.3-8.4).
    /// A day counts once it has closed or the agent has reported it; days still open never count as missed.
    /// Week and month add up task units over the period. Trend compares the last 28 counted days with the 28 before.
    /// </summary>
    public static Discipline ComputeDiscipline(Cohort c, DateOnly today, DateTimeOffset now, IReadOnlyList<DailyReport> reports, IReadOnlyList<TaskEntry> entries,
        IReadOnlyList<TaskDefinition> tasks, IReadOnlySet<DateOnly> off, IReadOnlyDictionary<string, decimal> targets)
    {
        if (c.Day1Date is not { } d1 || today < d1) return new Discipline(null, 0, 0, 0, 0, 0);
        var byDate = reports.ToDictionary(r => r.Date);
        var entryDates = entries.Select(x => x.Date).ToHashSet();
        var end = c.EndDate is { } ed && ed < today ? ed : today;
        int eligible = 0, onTime = 0, late = 0, missed = 0;
        var counted = new List<(DateOnly Date, List<DisciplineCalculator.TaskResult> Results)>();
        for (var d = d1; d <= end; d = d.AddDays(1))
        {
            if (off.Contains(d)) continue;
            var open = now <= Deadline(c, d);
            var reported = byDate.TryGetValue(d, out var r);
            if (reported) { if (r!.Status == ReportStatus.Late) late++; else onTime++; }
            else if (!open) missed++;
            if (open && !reported && !entryDates.Contains(d)) continue;
            eligible++;
            counted.Add((d, DayResults(d, r, entries, tasks, targets)));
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
        var overall = DisciplineCalculator.Sum(counted.SelectMany(x => x.Results));
        var todayResults = off.Contains(today) || today > end ? new() : DayResults(today, byDate.GetValueOrDefault(today), entries, tasks, targets);
        var weekStart = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var week = DisciplineCalculator.Sum(counted.Where(x => x.Date >= weekStart).SelectMany(x => x.Results));
        var month = DisciplineCalculator.Sum(counted.Where(x => x.Date.Year == today.Year && x.Date.Month == today.Month).SelectMany(x => x.Results));
        var last = counted.TakeLast(28).ToList();
        var prev = counted.SkipLast(28).TakeLast(28).ToList();
        int? trend = null;
        if (prev.Count >= 7 && DisciplineCalculator.Sum(last.SelectMany(x => x.Results)).Percent is { } a && DisciplineCalculator.Sum(prev.SelectMany(x => x.Results)).Percent is { } b)
            trend = a - b;
        var missedTasks = counted.Where(x => now > Deadline(c, x.Date)).TakeLast(14).SelectMany(x => x.Results)
            .Where(x => x.Applicable && x.Completion == 0).OrderByDescending(x => x.Date).Take(30)
            .Select(x => new MissedTask(x.Date, x.Code, x.Title, x.Weight)).ToList();
        return new Discipline(overall.Percent, streak, onTime, late, missed, eligible, trend, DisciplineCalculator.Sum(todayResults).Percent, week.Percent, month.Percent,
            Math.Round(overall.Earned, 2), overall.Possible, missedTasks);
    }

    // ---------- Tasks ----------

    public async Task<DayTasks> MyTasksAsync(DateOnly? date, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var e = await enrolments.RequireActiveAsync(me, ct);
        var c = e.Cohort!;
        var d = date ?? enrolments.Today(c);
        var tasks = await TasksForCohortAsync(c.Id, ct);
        var report = await db.DailyReports.AsNoTracking().FirstOrDefaultAsync(r => r.EnrolmentId == e.Id && r.Date == d, ct);
        var entries = await db.TaskEntries.AsNoTracking().Where(x => x.EnrolmentId == e.Id && x.Date == d).ToListAsync(ct);
        var targets = await DailyTargetsAsync(e.Id, ct);
        var off = (await NonWorkingDaysAsync(e, c, ct)).Contains(d);
        var results = off ? new() : DayResults(d, report, entries, tasks, targets).ToDictionary(r => r.TaskId);
        var locale = await db.Users.Where(u => u.Id == me).Select(u => u.Locale).FirstAsync(ct);
        var views = tasks.Where(t => t.AppliesOn(d)).Select(t =>
        {
            var en = entries.FirstOrDefault(x => x.TaskId == t.Id);
            results.TryGetValue(t.Id, out var res);
            decimal? goal = t.ActivityCode is { } ac && targets.TryGetValue(ac, out var tv) ? tv : null;
            return new TaskView(t.Id, t.Code, locale != "en" && t.TitleI18n.TryGetValue(locale, out var tt) ? tt : t.Title, t.Help, t.Section, t.Type, t.Frequency,
                t.ActivityCode, t.Target ?? goal, t.Unit, t.Weight, t.Priority, t.DueTime, t.EvidenceRequired, en?.Done ?? false,
                t.ActivityCode is { } code ? report?.Values.GetValueOrDefault(code) : en?.Value, en?.Notes, en?.EvidenceNote, en?.EvidenceFileId, en?.CompletedAt,
                res?.Completion, !off && (res?.Applicable ?? false));
        }).ToList();
        var sum = DisciplineCalculator.Sum(results.Values);
        return new DayTasks(d, clock.UtcNow <= Deadline(c, d) && d <= enrolments.Today(c), report is not null, sum.Percent, Math.Round(sum.Earned, 2), sum.Possible, views);
    }

    /// <summary>Saves the agent's ticks, numbers, notes and evidence for one day. Activity numbers go on the daily report.</summary>
    public async Task<DayTasks> SaveTasksAsync(SaveTasksRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var e = await enrolments.RequireActiveAsync(me, ct);
        var c = e.Cohort!;
        _ = EnrolmentLookup.DayNumber(c, req.Date) ?? throw AppException.Validation("report.outside_programme", "That date is outside your programme.");
        if (req.Date > enrolments.Today(c)) throw AppException.Validation("report.future", "You can only report for today or earlier.");
        var now = clock.UtcNow;
        if (now > Deadline(c, req.Date)) throw AppException.Conflict("report.closed", "Reporting for that day has closed. Ask for a correction instead.");
        var tasks = (await TasksForCohortAsync(c.Id, ct)).ToDictionary(t => t.Id);
        var activity = new Dictionary<string, decimal>();
        // Evidence files must be the agent's own uploads for "evidence", so nobody can attach (and expose) someone else's file.
        var evidenceIds = (req.Tasks ?? new()).Where(i => i.EvidenceFileId is not null).Select(i => i.EvidenceFileId!.Value).Distinct().ToList();
        if (evidenceIds.Count > 0)
        {
            var owned = await db.StoredFiles.CountAsync(f => evidenceIds.Contains(f.Id) && f.OwnerId == me && f.Purpose == "evidence" && f.DeletedAt == null, ct);
            if (owned != evidenceIds.Count) throw AppException.Validation("file.attachment", "Attach files you uploaded for this purpose.");
        }
        foreach (var input in req.Tasks ?? new())
        {
            if (!tasks.TryGetValue(input.TaskId, out var t) || !t.AppliesOn(req.Date)) throw AppException.Validation("task.unknown", "That task does not apply on this day.");
            if (input.Value is < 0 or > 100_000_000) throw AppException.Validation("task.value", $"Check the number for {t.Title}.");
            if (t.ActivityCode is { } code) { if (input.Value is { } v) activity[code] = v; continue; }
            var en = await db.TaskEntries.FirstOrDefaultAsync(x => x.EnrolmentId == e.Id && x.Date == req.Date && x.TaskId == t.Id, ct);
            if (en is null) { en = new TaskEntry { EnrolmentId = e.Id, Date = req.Date, TaskId = t.Id }; db.TaskEntries.Add(en); }
            if (input.Done is { } done) en.Done = done;
            if (input.Value is { } val) en.Value = val;
            if (input.Notes is not null) en.Notes = input.Notes.Trim().Length == 0 ? null : input.Notes.Trim()[..Math.Min(input.Notes.Trim().Length, 1000)];
            if (input.EvidenceNote is not null) en.EvidenceNote = input.EvidenceNote.Trim().Length == 0 ? null : input.EvidenceNote.Trim()[..Math.Min(input.EvidenceNote.Trim().Length, 500)];
            if (input.EvidenceFileId is not null) en.EvidenceFileId = input.EvidenceFileId;
            var complete = en.Done || en.Value > 0 || en.Notes is not null || en.EvidenceFileId is not null || en.EvidenceNote is not null;
            en.CompletedAt = complete ? en.CompletedAt ?? now : null;
            en.UpdatedAt = now;
        }
        if (activity.Count > 0)
        {
            var report = await db.DailyReports.FirstOrDefaultAsync(r => r.EnrolmentId == e.Id && r.Date == req.Date, ct);
            var merged = new Dictionary<string, decimal>(report?.Values ?? new());
            foreach (var (k, v) in activity) merged[k] = v;
            await db.SaveChangesAsync(ct);
            await SaveReportAsync(new SaveReportRequest(req.Date, merged, report?.Note), ct);
        }
        else await db.SaveChangesAsync(ct);
        return await MyTasksAsync(req.Date, ct);
    }

    public async Task<List<TaskDefinitionDto>> ListTaskDefinitionsAsync(Guid? cohortId, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.DailyView, ct);
        return (await db.TaskDefinitions.AsNoTracking().Where(t => cohortId == null || t.CohortId == null || t.CohortId == cohortId)
            .OrderBy(t => t.Frequency).ThenBy(t => t.Section).ThenBy(t => t.SortOrder).ToListAsync(ct)).Select(ToDto).ToList();
    }

    public async Task<TaskDefinitionDto> SaveTaskDefinitionAsync(Guid? id, SaveTaskDefinitionRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        if (req.CohortId is { } cid) await access.RequireCohortAsync(me, Permissions.CalendarManage, cid, ct);
        else await access.RequirePermissionAsync(me, Permissions.CalendarManage, ct);
        if (string.IsNullOrWhiteSpace(req.Code) || string.IsNullOrWhiteSpace(req.Title)) throw AppException.Validation("task.title", "Give the task a code and a title.");
        if (req.Weight is <= 0 or > 100) throw AppException.Validation("task.weight", "Weight must be between 0 and 100.");
        if (req.ActivityCode is { } ac && !ActivityCodes.Contains(ac)) throw AppException.Validation("task.activity", "Unknown activity.");
        if (req.ActivityCode is not null && req.Type != TaskType.Numeric) throw AppException.Validation("task.activity", "Only number tasks can read a reported activity.");
        if (req.Days?.Any(d => d is < 1 or > 7) == true) throw AppException.Validation("task.days", "Days are 1 (Monday) to 7 (Sunday).");
        if (req.DayOfMonth is < 1 or > 31) throw AppException.Validation("task.day_of_month", "Pick a day of the month from 1 to 31.");
        if (req.MaxCreditPercent is < 100 or > 300) throw AppException.Validation("task.cap", "Maximum credit is between 100% and 300%.");
        if (req.Target is < 0) throw AppException.Validation("task.target", "The target cannot be negative.");
        var code = req.Code.Trim().ToLowerInvariant();
        if (await db.TaskDefinitions.AnyAsync(t => t.Code == code && t.CohortId == req.CohortId && t.Id != id, ct)) throw AppException.Conflict("task.code", "That code is in use.");
        TaskDefinition t;
        if (id is { } tid) t = await db.TaskDefinitions.FirstOrDefaultAsync(x => x.Id == tid, ct) ?? throw AppException.NotFound("Task");
        else { t = new TaskDefinition(); db.TaskDefinitions.Add(t); }
        var before = id is null ? null : ToDto(t);
        t.CohortId = req.CohortId; t.Code = code; t.Title = req.Title.Trim(); t.TitleI18n = req.TitleI18n ?? new(); t.Help = req.Help?.Trim(); t.Section = req.Section;
        t.Type = req.Type; t.Frequency = req.Frequency; t.Days = req.Days ?? new() { 1, 2, 3, 4, 5, 6 }; t.DayOfMonth = req.DayOfMonth; t.ActivityCode = req.ActivityCode;
        t.Target = req.Target; t.Unit = req.Unit?.Trim(); t.Weight = req.Weight; t.Priority = req.Priority; t.DueTime = req.DueTime;
        t.MaxCreditPercent = req.MaxCreditPercent ?? 100; t.EvidenceRequired = req.EvidenceRequired; t.ActiveFrom = req.ActiveFrom; t.ActiveTo = req.ActiveTo;
        t.IsActive = req.IsActive; t.SortOrder = req.SortOrder;
        audit.Record(id is null ? "task.created" : "task.updated", "task_definition", t.Id, before: before, after: ToDto(t));
        await db.SaveChangesAsync(ct);
        return ToDto(t);
    }

    private static TaskDefinitionDto ToDto(TaskDefinition t) => new(t.Id, t.CohortId, t.Code, t.Title, t.TitleI18n, t.Help, t.Section, t.Type, t.Frequency, t.Days,
        t.DayOfMonth, t.ActivityCode, t.Target, t.Unit, t.Weight, t.Priority, t.DueTime, t.MaxCreditPercent, t.EvidenceRequired, t.ActiveFrom, t.ActiveTo, t.IsActive, t.SortOrder);

    // ---------- Corrections to closed reports ----------

    public async Task<CorrectionDto> RequestCorrectionAsync(CorrectionInput req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var e = await enrolments.RequireActiveAsync(me, ct);
        var c = e.Cohort!;
        _ = EnrolmentLookup.DayNumber(c, req.Date) ?? throw AppException.Validation("report.outside_programme", "That date is outside your programme.");
        if (clock.UtcNow <= Deadline(c, req.Date)) throw AppException.Conflict("correction.open", "That day is still open; edit the report directly.");
        if (string.IsNullOrWhiteSpace(req.Reason) || req.Reason.Trim().Length < 10) throw AppException.Validation("correction.reason", "Explain what was wrong.");
        var values = CleanValues(req.Values);
        if (await db.ReportCorrections.AnyAsync(x => x.EnrolmentId == e.Id && x.Date == req.Date && x.Status == CorrectionStatus.Pending, ct))
            throw AppException.Conflict("correction.pending", "There is already a correction waiting for that day.");
        var corr = new ReportCorrection { EnrolmentId = e.Id, Date = req.Date, Proposed = values, Reason = req.Reason.Trim(), RequestedAt = clock.UtcNow };
        db.ReportCorrections.Add(corr);
        audit.Record("daily.correction_requested", "report_correction", corr.Id, req.Reason, after: values);
        await db.SaveChangesAsync(ct);
        return await CorrectionDtoAsync(corr, ct);
    }

    public async Task<List<CorrectionDto>> MyCorrectionsAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var e = await enrolments.RequireActiveAsync(me, ct);
        var list = new List<CorrectionDto>();
        foreach (var x in await db.ReportCorrections.AsNoTracking().Where(x => x.EnrolmentId == e.Id).OrderByDescending(x => x.RequestedAt).ToListAsync(ct))
            list.Add(await CorrectionDtoAsync(x, ct));
        return list;
    }

    public async Task<List<CorrectionDto>> ListCorrectionsAsync(CorrectionStatus? status, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.LeaveApprove, ct);
        var agents = await access.VisibleAgentsAsync(me, Permissions.LeaveApprove, ct);
        var rows = await db.ReportCorrections.AsNoTracking().Where(x => status == null || x.Status == status)
            .Where(x => db.Enrolments.Any(e => e.Id == x.EnrolmentId && agents.Any(a => a.Id == e.UserId))).OrderBy(x => x.RequestedAt).Take(300).ToListAsync(ct);
        var list = new List<CorrectionDto>();
        foreach (var x in rows) list.Add(await CorrectionDtoAsync(x, ct));
        return list;
    }

    /// <summary>Approving applies the proposed values and keeps the originals on the correction, so nothing is lost.</summary>
    public async Task<CorrectionDto> DecideCorrectionAsync(Guid id, bool approve, string? note, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var corr = await db.ReportCorrections.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Correction");
        var e = await db.Enrolments.Include(x => x.Cohort).FirstAsync(x => x.Id == corr.EnrolmentId, ct);
        await access.RequireAgentAsync(me, Permissions.LeaveApprove, e.UserId, ct);
        if (corr.Status != CorrectionStatus.Pending) throw AppException.Conflict("correction.decided", "Already decided.");
        if (!approve && string.IsNullOrWhiteSpace(note)) throw AppException.Validation("reason.required", "Give a reason for declining.");
        corr.Status = approve ? CorrectionStatus.Approved : CorrectionStatus.Rejected; corr.DecidedBy = me; corr.DecidedAt = clock.UtcNow; corr.DecisionNote = note?.Trim();
        if (approve)
        {
            var report = await db.DailyReports.FirstOrDefaultAsync(r => r.EnrolmentId == e.Id && r.Date == corr.Date, ct);
            corr.Original = report is null ? new() : new Dictionary<string, decimal>(report.Values);
            if (report is null)
            {
                report = new DailyReport { EnrolmentId = e.Id, Date = corr.Date, ProgrammeDay = EnrolmentLookup.DayNumber(e.Cohort!, corr.Date) ?? 0,
                    Status = ReportStatus.Late, SubmittedAt = clock.UtcNow, UpdatedAt = clock.UtcNow, Values = corr.Proposed };
                db.DailyReports.Add(report);
            }
            else { report.Values = new Dictionary<string, decimal>(corr.Proposed); report.UpdatedAt = clock.UtcNow; }
        }
        notifications.Notify(e.UserId, "daily", approve ? "Correction approved" : "Correction declined", $"{corr.Date:d MMM}" + (note is null ? "" : $": {note}"), "/plan");
        audit.Record(approve ? "daily.correction_approved" : "daily.correction_rejected", "report_correction", corr.Id, note, before: corr.Original, after: corr.Proposed);
        await db.SaveChangesAsync(ct);
        return await CorrectionDtoAsync(corr, ct);
    }

    private async Task<CorrectionDto> CorrectionDtoAsync(ReportCorrection x, CancellationToken ct)
    {
        var who = await db.Enrolments.Where(e => e.Id == x.EnrolmentId).Join(db.Users, e => e.UserId, u => u.Id, (e, u) => new { u.Id, u.FullName }).FirstAsync(ct);
        var cur = await db.DailyReports.AsNoTracking().Where(r => r.EnrolmentId == x.EnrolmentId && r.Date == x.Date).Select(r => r.Values).FirstOrDefaultAsync(ct);
        return new CorrectionDto(x.Id, who.Id, who.FullName, x.Date, x.Proposed, cur, x.Original, x.Reason, x.Status, x.RequestedAt, x.DecisionNote);
    }

    private static Dictionary<string, decimal> CleanValues(Dictionary<string, decimal>? input)
    {
        var values = new Dictionary<string, decimal>();
        foreach (var (k, v) in input ?? new())
        {
            if (!ActivityCodes.Contains(k)) continue;
            if (v < 0 || v > (k == "premium" ? 100_000_000 : 1000)) throw AppException.Validation("report.invalid", $"Check the number for {k}.");
            values[k] = v;
        }
        return values;
    }

    public async Task<List<CalendarDay>> MyCalendarAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        if (to < from || to.DayNumber - from.DayNumber > 366) throw AppException.Validation("calendar.range", "Pick up to one year.");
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
        var perMonth = await settings.GetIntAsync("leave.max_days_per_month", ct);
        for (var m = new DateOnly(req.From.Year, req.From.Month, 1); m <= req.To; m = m.AddMonths(1))
        {
            var mEnd = m.AddMonths(1).AddDays(-1);
            int Overlap(DateOnly f, DateOnly t) => Math.Max(0, Math.Min(t.DayNumber, mEnd.DayNumber) - Math.Max(f.DayNumber, m.DayNumber) + 1);
            if (existing.Sum(l => Overlap(l.From, l.To)) + Overlap(req.From, req.To) > perMonth)
                throw AppException.Validation("leave.month_quota", $"That is more than {perMonth} leave days in {m:MMMM yyyy}.");
        }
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

    public async Task<LeaveBalance> MyLeaveBalanceAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var e = await enrolments.RequireActiveAsync(me, ct);
        var rows = await db.LeaveRequests.AsNoTracking().Where(l => l.EnrolmentId == e.Id && (l.Status == LeaveStatus.Approved || l.Status == LeaveStatus.Pending)).ToListAsync(ct);
        var year = await settings.GetIntAsync("leave.max_days_per_year", ct);
        var used = rows.Where(l => l.Status == LeaveStatus.Approved).Sum(l => l.Days);
        var pending = rows.Where(l => l.Status == LeaveStatus.Pending).Sum(l => l.Days);
        return new LeaveBalance(year, await settings.GetIntAsync("leave.max_days_per_month", ct), used, pending, Math.Max(0, year - used - pending));
    }

    /// <summary>Admin override for emergencies: approved at once, may be in the past, outside the normal limits, always with a reason and audit record.</summary>
    public async Task<LeaveDto> EmergencyLeaveAsync(EmergencyLeaveRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var agent = await access.RequireAgentAsync(me, Permissions.LeaveApprove, req.AgentId, ct);
        var e = await enrolments.RequireActiveAsync(agent.Id, ct);
        if (req.To < req.From) throw AppException.Validation("leave.dates", "The end date is before the start date.");
        if (string.IsNullOrWhiteSpace(req.Reason) || req.Reason.Trim().Length < 10) throw AppException.Validation("reason.required", "Record the reason for the emergency leave.");
        var overlapping = await db.LeaveRequests.AnyAsync(l => l.EnrolmentId == e.Id && l.Status == LeaveStatus.Approved && l.From <= req.To && l.To >= req.From, ct);
        if (overlapping) throw AppException.Conflict("leave.overlap", "The agent already has approved leave on some of these days.");
        var l = new LeaveRequest { EnrolmentId = e.Id, From = req.From, To = req.To, Reason = "Emergency: " + req.Reason.Trim(), RequestedAt = clock.UtcNow,
            Status = LeaveStatus.Approved, DecidedBy = me, DecidedAt = clock.UtcNow, DecisionNote = "Emergency leave recorded by admin." };
        db.LeaveRequests.Add(l);
        notifications.Notify(agent.Id, "leave", "Emergency leave recorded", $"{l.From:d MMM} to {l.To:d MMM}", "/more/leave");
        audit.Record("leave.emergency_override", "leave_request", l.Id, req.Reason, after: new { req.From, req.To, agent = agent.Id });
        await db.SaveChangesAsync(ct);
        return ToDto(l, agent.Id, agent.FullName);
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
        var allEntries = (await db.TaskEntries.AsNoTracking().Where(x => ids.Contains(x.EnrolmentId)).ToListAsync(ct)).ToLookup(x => x.EnrolmentId);
        var taskCache = new Dictionary<Guid, List<TaskDefinition>>();
        var rows = new List<ComplianceRow>();
        foreach (var x in enrols)
        {
            var c = x.e.Cohort!;
            var today = enrolments.Today(c);
            var off = await NonWorkingDaysAsync(x.e, c, ct);
            var targets = await DailyTargetsAsync(x.e.Id, ct);
            var mine = reports[x.e.Id].ToList();
            if (!taskCache.TryGetValue(c.Id, out var tasks)) taskCache[c.Id] = tasks = await TasksForCohortAsync(c.Id, ct);
            var d = ComputeDiscipline(c, today, clock.UtcNow, mine, allEntries[x.e.Id].ToList(), tasks, off, targets);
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
