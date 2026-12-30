using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Common;
using Sureshot.Application.Daily;
using Sureshot.Application.Engagement;
using Sureshot.Application.Governance;
using Sureshot.Application.Learning;
using Sureshot.Application.Intelligence;
using Sureshot.Application.Platform;
using Sureshot.Application.Programme;
using Sureshot.Domain.Identity;

namespace Sureshot.Api.Infrastructure;

/// <summary>
/// Background jobs, every five minutes: report reminders, lifecycle notifications (welcome, assessment, goals, task due, missed report, competition launch), due motivation campaigns, webinar reminders, query SLA escalation,
/// content publication and expiry, and points. Phone and browser deliveries have their own faster loop (DeliveryWorker).
/// Once a day (after 01:00 India time): early-warning alerts, rule-based group refresh and achievement evaluation.
/// Turn off with Workers:Enabled=false (tests do).
/// </summary>
public class ReminderWorker(IServiceScopeFactory scopes, ILogger<ReminderWorker> log) : BackgroundService
{
    private DateOnly lastDaily;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));
        do
        {
            await Step("report reminders", async sp => await sp.GetRequiredService<ReminderJob>().RunAsync(stoppingToken));
            await Step("lifecycle notifications", async sp => await sp.GetRequiredService<LifecycleNotificationJob>().RunAsync(stoppingToken));
            await Step("motivation campaigns", async sp => await sp.GetRequiredService<CampaignService>().RunDueAsync(stoppingToken));
            await Step("webinar reminders", async sp => await sp.GetRequiredService<WebinarService>().SendRemindersAsync(stoppingToken));
            await Step("query escalation", async sp => await sp.GetRequiredService<MentorService>().EscalateAsync(stoppingToken));
            await Step("content schedule and expiry", async sp => await sp.GetRequiredService<ContentService>().RefreshAsync(stoppingToken));
            await Step("points", async sp => await Points(sp, false, stoppingToken));
            var ist = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"));
            var today = DateOnly.FromDateTime(ist.DateTime);
            if (today != lastDaily && ist.Hour >= 1)
            {
                lastDaily = today;
                await Step("early-warning alerts", async sp => await sp.GetRequiredService<IntelligenceService>().ScanAlertsAsync(stoppingToken));
                await Step("data retention", async sp => await sp.GetRequiredService<RetentionJob>().RunAsync(stoppingToken));
                await Step("group refresh", async sp => await sp.GetRequiredService<GroupService>().RefreshAllAsync(stoppingToken));
                await Step("achievements", async sp =>
                {
                    var db = sp.GetRequiredService<IAppDbContext>();
                    var owner = await db.UserRoles.Where(r => r.Role!.Code == SystemRoles.SuperAdmin).OrderBy(r => r.GrantedAt).Select(r => (Guid?)r.UserId).FirstOrDefaultAsync(stoppingToken);
                    return owner is { } id ? await sp.GetRequiredService<AchievementService>().EvaluateAllAsync(id, stoppingToken) : 0;
                });
                await Step("streak points", async sp => await Points(sp, true, stoppingToken));
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private static async Task<int> Points(IServiceProvider sp, bool streaks, CancellationToken ct) =>
        await sp.GetRequiredService<PlatformService>().IsEnabledAsync("points") ? await sp.GetRequiredService<PointsService>().AwardAllAsync(streaks, ct) : 0;

    private async Task Step(string name, Func<IServiceProvider, Task<int>> job)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var n = await job(scope.ServiceProvider);
            if (n > 0) log.LogInformation("{Job}: {Count} processed.", name, n);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "{Job} failed; will retry on the next run.", name);
        }
    }
}
