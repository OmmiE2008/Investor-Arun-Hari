using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Common;
using Sureshot.Application.Platform;
using Sureshot.Application.Programme;
using Sureshot.Domain.Daily;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Programme;

namespace Sureshot.Application.Daily;

/// <summary>Reminds agents who have not reported shortly before the cut-off. Safe to run repeatedly: each reminder is sent once per day.</summary>
public class ReminderJob(IAppDbContext db, IClock clock, SettingsService settings, PlatformService platform, EnrolmentLookup enrolments, IPushSender push)
{
    public async Task<int> RunAsync(CancellationToken ct = default)
    {
        if (!await platform.IsEnabledAsync("daily_execution") || !await platform.IsEnabledAsync("notifications")) return 0;
        var before = await settings.GetIntAsync("daily.reminder_minutes_before_cutoff", ct);
        var now = clock.UtcNow;
        var sent = 0;
        foreach (var c in await db.Cohorts.AsNoTracking().Where(c => !c.IsArchived && c.Day1Date != null).ToListAsync(ct))
        {
            var today = enrolments.Today(c);
            if (EnrolmentLookup.DayNumber(c, today) is null) continue;
            var cutoff = DailyService.Cutoff(c, today);
            if (now < cutoff.AddMinutes(-before) || now > cutoff) continue;
            if (await db.ProgrammeEvents.AnyAsync(e => e.Kind == EventKind.Holiday && e.Date == today && (e.CohortId == null || e.CohortId == c.Id), ct)) continue;
            var key = $"report-due:{today:yyyy-MM-dd}";
            var due = await db.Enrolments.Where(e => e.CohortId == c.Id && e.Status == EnrolmentStatus.Active)
                .Where(e => db.Users.Any(u => u.Id == e.UserId && u.Status == UserStatus.Active))
                .Where(e => !db.DailyReports.Any(r => r.EnrolmentId == e.Id && r.Date == today))
                .Where(e => !db.LeaveRequests.Any(l => l.EnrolmentId == e.Id && l.Status == LeaveStatus.Approved && l.From <= today && l.To >= today))
                .Where(e => !db.Notifications.Any(n => n.UserId == e.UserId && n.DedupKey == key))
                .Select(e => e.UserId).ToListAsync(ct);
            foreach (var userId in due)
            {
                db.Notifications.Add(new Notification
                {
                    UserId = userId, Kind = "report_due", Title = "Report today's activity",
                    Body = $"Reporting closes at {c.DailyReportCutoff:HH\\:mm}. It takes 30 seconds.", Link = "/home", DedupKey = key, CreatedAt = now,
                });
                await push.SendAsync(userId, "Report today's activity", "It takes 30 seconds.", "/home", ct);
            }
            sent += due.Count;
            await db.SaveChangesAsync(ct);
        }
        return sent;
    }
}
