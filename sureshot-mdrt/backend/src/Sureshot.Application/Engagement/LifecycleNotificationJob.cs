using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Common;
using Sureshot.Application.Daily;
using Sureshot.Application.Platform;
using Sureshot.Application.Programme;
using Sureshot.Domain.Assessment;
using Sureshot.Domain.Daily;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Programme;

namespace Sureshot.Application.Engagement;

/// <summary>
/// The programme's lifecycle notifications from the brief's catalogue that are not sent by another feature:
/// N-001 welcome, N-002 assessment pending, N-003 assessment submitted (agent and admins), N-004 goals pending,
/// N-005 goals locked, N-007 task due soon, N-009 report missed (agent, mentor and an admin digest), N-016 competition launched.
/// Runs every few minutes and is safe to repeat: every message has a dedup key, so it is sent once.
/// </summary>
public class LifecycleNotificationJob(IAppDbContext db, IClock clock, PlatformService platform, EnrolmentLookup enrolments, IPushSender push)
{
    /// <summary>How long before a task's due time the "due soon" reminder goes out.</summary>
    public static readonly TimeSpan TaskDueLead = TimeSpan.FromMinutes(30);
    /// <summary>Gap between repeat nudges for an unfinished assessment or goal form.</summary>
    public static readonly TimeSpan NudgeEvery = TimeSpan.FromDays(3);

    private readonly List<(Guid User, string Kind, string Title, string Body, string Link, string Key, bool Push)> _out = new();

    public async Task<int> RunAsync(CancellationToken ct = default)
    {
        if (!await platform.IsEnabledAsync("notifications")) return 0;
        var now = clock.UtcNow;
        var agents = await db.Enrolments.AsNoTracking().Include(e => e.Cohort)
            .Where(e => e.Status == EnrolmentStatus.Active && !e.Cohort!.IsArchived)
            .Where(e => db.Users.Any(u => u.Id == e.UserId && u.Status == UserStatus.Active && u.Kind == UserKind.Agent))
            .ToListAsync(ct);

        // N-001 welcome, once per agent.
        foreach (var e in agents)
            Add(e.UserId, "welcome", "Welcome to SURESHOT MDRT", "Your 365-day programme is set up. Start with your profile, then the assessment and your goals.", "/home", "welcome", true);

        // N-002 assessment pending, N-004 goals pending: a nudge every few days until done.
        var submitted = (await db.AssessmentAttempts.AsNoTracking().Where(a => a.Status == AttemptStatus.Submitted).Select(a => a.UserId).Distinct().ToListAsync(ct)).ToHashSet();
        var assigned = (await db.AssessmentAssignments.AsNoTracking().Select(a => a.CohortId).Distinct().ToListAsync(ct)).ToHashSet();
        var locked = (await db.GoalVersions.AsNoTracking().Select(v => v.EnrolmentId).Distinct().ToListAsync(ct)).ToHashSet();
        var recentNudges = (await db.Notifications.AsNoTracking()
            .Where(n => n.CreatedAt > now - NudgeEvery && (n.Kind == "assessment" || n.Kind == "goal") && n.DedupKey != null && n.DedupKey.Contains("-pending:"))
            .Select(n => new { n.UserId, n.Kind }).ToListAsync(ct)).Select(n => (n.UserId, n.Kind)).ToHashSet();
        var stamp = DateOnly.FromDateTime(now.UtcDateTime).ToString("yyyy-MM-dd");
        foreach (var e in agents)
        {
            if (assigned.Contains(e.CohortId) && !submitted.Contains(e.UserId))
            {
                if (!recentNudges.Contains((e.UserId, "assessment")))
                    Add(e.UserId, "assessment", "Your assessment is waiting", "It takes about 40 minutes and saves as you go. Your plan and goals build on it.", "/assessment", $"assessment-pending:{stamp}", true);
            }
            else if (!locked.Contains(e.Id) && !recentNudges.Contains((e.UserId, "goal")))
                Add(e.UserId, "goal", "Set your goals", "Choose your yearly targets and lock them. They shape your daily tasks and progress.", "/plan", $"goal-pending:{stamp}", true);
        }

        // N-003 assessment submitted: the agent and the staff who can see assessments.
        var since = now.AddDays(-2);
        var newAttempts = await db.AssessmentAttempts.AsNoTracking().Where(a => a.Status == AttemptStatus.Submitted && a.SubmittedAt > since)
            .Select(a => new { a.Id, a.UserId, Name = db.Users.Where(u => u.Id == a.UserId).Select(u => u.FullName).FirstOrDefault() }).ToListAsync(ct);
        foreach (var a in newAttempts)
        {
            Add(a.UserId, "assessment", "Assessment submitted", "Thank you. Your skill profile and development plan are ready.", "/plan", $"assessment-submitted:{a.Id}", true);
            var cohortId = agents.FirstOrDefault(e => e.UserId == a.UserId)?.CohortId;
            foreach (var staff in await StaffAsync(Permissions.AssessmentView, cohortId, a.UserId, ct))
                Add(staff, "assessment", "Assessment submitted", $"{a.Name} has submitted the assessment.", $"/admin/agents/{a.UserId}", $"assessment-submitted:{a.Id}", false);
        }

        // N-005 goals locked.
        var newVersions = await db.GoalVersions.AsNoTracking().Where(v => v.LockedAt > since).Select(v => new { v.Id, v.EnrolmentId, v.VersionNumber }).ToListAsync(ct);
        foreach (var v in newVersions)
            if (agents.FirstOrDefault(e => e.Id == v.EnrolmentId) is { } e)
                Add(e.UserId, "goal", "Goals locked", $"Version {v.VersionNumber} of your goals is locked. Your daily tasks and progress now use it.", "/plan", $"goal-locked:{v.Id}", true);

        foreach (var cohort in agents.Select(e => e.Cohort!).DistinctBy(c => c.Id))
        {
            var today = enrolments.Today(cohort);
            var inCohort = agents.Where(e => e.CohortId == cohort.Id).ToList();
            var ids = inCohort.Select(e => e.Id).ToList();
            await TaskDueAsync(cohort, today, inCohort, ids, now, ct);
            // N-009: check today (once its deadline has passed) and yesterday, in case a run was missed.
            foreach (var day in new[] { today.AddDays(-1), today })
                if (EnrolmentLookup.DayNumber(cohort, day) is not null && now > DailyService.Deadline(cohort, day) && now < DailyService.Deadline(cohort, day).AddDays(1))
                    await ReportMissedAsync(cohort, day, inCohort, ids, ct);
        }

        // N-016 competition launched, to everyone who takes part.
        var live = await db.Competitions.AsNoTracking().Where(c => c.IsPublished).ToListAsync(ct);
        foreach (var comp in live)
        {
            var who = agents.Where(e => comp.CohortId == null || e.CohortId == comp.CohortId).ToList();
            if (who.Count == 0) continue;
            var today = enrolments.Today(who[0].Cohort!);
            if (today < comp.StartDate || today > comp.EndDate) continue;
            var members = comp.GroupIds.Count == 0 ? null
                : (await db.GroupMembers.AsNoTracking().Where(m => comp.GroupIds.Contains(m.GroupId)).Select(m => m.UserId).ToListAsync(ct)).ToHashSet();
            foreach (var e in who.Where(e => members is null || members.Contains(e.UserId)))
                Add(e.UserId, "competition", $"New competition: {comp.Name}", comp.Prize is { Length: > 0 } p ? $"Runs until {comp.EndDate:d MMM}. Prize: {p}." : $"Runs until {comp.EndDate:d MMM}. See the rules and your rank.",
                    "/more/competitions", $"competition:{comp.Id}", true);
        }

        return await FlushAsync(now, ct);
    }

    private async Task TaskDueAsync(Cohort c, DateOnly today, List<Enrolment> inCohort, List<Guid> ids, DateTimeOffset now, CancellationToken ct)
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone);
        var tasks = await db.TaskDefinitions.AsNoTracking().Where(t => t.IsActive && t.DueTime != null && (t.CohortId == null || t.CohortId == c.Id)).ToListAsync(ct);
        var due = tasks.Where(t => t.AppliesOn(today)).Where(t =>
        {
            var local = today.ToDateTime(t.DueTime!.Value);
            var at = new DateTimeOffset(local, tz.GetUtcOffset(local)).ToUniversalTime();
            return now >= at - TaskDueLead && now < at;
        }).ToList();
        if (due.Count == 0 || await IsHolidayAsync(c, today, ct)) return;
        var done = (await db.TaskEntries.AsNoTracking().Where(x => ids.Contains(x.EnrolmentId) && x.Date == today && x.CompletedAt != null)
            .Select(x => new { x.EnrolmentId, x.TaskId }).ToListAsync(ct)).Select(x => (x.EnrolmentId, x.TaskId)).ToHashSet();
        var reported = (await db.DailyReports.AsNoTracking().Where(r => ids.Contains(r.EnrolmentId) && r.Date == today).Select(r => r.EnrolmentId).ToListAsync(ct)).ToHashSet();
        var onLeave = await OnLeaveAsync(ids, today, ct);
        foreach (var e in inCohort.Where(e => !onLeave.Contains(e.Id)))
            foreach (var t in due.Where(t => !done.Contains((e.Id, t.Id)) && !(t.ActivityCode is not null && reported.Contains(e.Id))))
                Add(e.UserId, "task", $"Due at {t.DueTime:HH\\:mm}: {t.Title}", "Tick it off in today's tasks when it's done.", "/more/tasks", $"task-due:{today:yyyy-MM-dd}:{t.Id}", true);
    }

    private async Task ReportMissedAsync(Cohort c, DateOnly day, List<Enrolment> inCohort, List<Guid> ids, CancellationToken ct)
    {
        if (await IsHolidayAsync(c, day, ct)) return;
        var reported = (await db.DailyReports.AsNoTracking().Where(r => ids.Contains(r.EnrolmentId) && r.Date == day).Select(r => r.EnrolmentId).ToListAsync(ct)).ToHashSet();
        var onLeave = await OnLeaveAsync(ids, day, ct);
        var missed = inCohort.Where(e => !reported.Contains(e.Id) && !onLeave.Contains(e.Id) && e.EnrolledAt < DailyService.Cutoff(c, day)).ToList();
        if (missed.Count == 0) return;
        var key = $"report-missed:{day:yyyy-MM-dd}";
        var names = await db.Users.AsNoTracking().Where(u => missed.Select(m => m.UserId).Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        var mentors = await db.AgentAssignments.AsNoTracking().Where(a => missed.Select(m => m.UserId).Contains(a.AgentUserId)).ToListAsync(ct);
        foreach (var e in missed)
        {
            Add(e.UserId, "report_missed", "Yesterday's report was missed", $"No report was saved for {day:d MMM}. If you were working, ask for a correction with the details.", "/more/history", key, true);
            foreach (var m in mentors.Where(m => m.AgentUserId == e.UserId))
                Add(m.StaffUserId, "report_missed", "Missed report", $"{names.GetValueOrDefault(e.UserId)} did not report for {day:d MMM}.", $"/admin/agents/{e.UserId}", $"{key}:{e.UserId}", false);
        }
        foreach (var staff in await StaffAsync(Permissions.DailyView, c.Id, null, ct))
            Add(staff, "report_missed", $"{missed.Count} missed reports in {c.Name}", $"{missed.Count} of {inCohort.Count} agents did not report for {day:d MMM}.", "/admin/reports", $"{key}:{c.Id}", false);
    }

    private async Task<bool> IsHolidayAsync(Cohort c, DateOnly day, CancellationToken ct) =>
        await db.ProgrammeEvents.AnyAsync(e => e.Kind == EventKind.Holiday && e.Date == day && (e.CohortId == null || e.CohortId == c.Id), ct);

    private async Task<HashSet<Guid>> OnLeaveAsync(List<Guid> ids, DateOnly day, CancellationToken ct) =>
        (await db.LeaveRequests.AsNoTracking().Where(l => ids.Contains(l.EnrolmentId) && l.Status == LeaveStatus.Approved && l.From <= day && l.To >= day)
            .Select(l => l.EnrolmentId).ToListAsync(ct)).ToHashSet();

    /// <summary>Staff with the permission over every agent or this cohort, plus anyone assigned to the agent.</summary>
    private async Task<List<Guid>> StaffAsync(string permission, Guid? cohortId, Guid? agentId, CancellationToken ct) =>
        await db.UserRoles.AsNoTracking()
            .Where(ur => db.RolePermissions.Any(rp => rp.RoleId == ur.RoleId && rp.Permission == permission))
            .Where(ur => ur.Scope == ScopeType.All || (ur.Scope == ScopeType.Cohort && ur.CohortId == cohortId)
                         || (ur.Scope == ScopeType.Assigned && agentId != null && db.AgentAssignments.Any(a => a.StaffUserId == ur.UserId && a.AgentUserId == agentId)))
            .Where(ur => db.Users.Any(u => u.Id == ur.UserId && u.Status == UserStatus.Active))
            .Select(ur => ur.UserId).Distinct().ToListAsync(ct);

    private void Add(Guid user, string kind, string title, string body, string link, string key, bool sendPush) =>
        _out.Add((user, kind, title, body, link, key, sendPush));

    private async Task<int> FlushAsync(DateTimeOffset now, CancellationToken ct)
    {
        var batch = _out.DistinctBy(x => (x.User, x.Key)).ToList();
        _out.Clear();
        if (batch.Count == 0) return 0;
        var users = batch.Select(x => x.User).Distinct().ToList();
        var keys = batch.Select(x => x.Key).Distinct().ToList();
        var existing = (await db.Notifications.AsNoTracking().Where(n => users.Contains(n.UserId) && n.DedupKey != null && keys.Contains(n.DedupKey))
            .Select(n => new { n.UserId, n.DedupKey }).ToListAsync(ct)).Select(n => (n.UserId, n.DedupKey!)).ToHashSet();
        var fresh = batch.Where(x => !existing.Contains((x.User, x.Key))).ToList();
        foreach (var x in fresh)
            db.Notifications.Add(new Notification { UserId = x.User, Kind = x.Kind, Title = x.Title, Body = x.Body, Link = x.Link, DedupKey = x.Key, CreatedAt = now });
        await db.SaveChangesAsync(ct);
        foreach (var x in fresh.Where(x => x.Push)) await push.SendAsync(x.User, x.Title, x.Body, x.Link, ct);
        return fresh.Count;
    }
}
