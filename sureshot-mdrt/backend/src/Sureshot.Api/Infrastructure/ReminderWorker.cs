using Sureshot.Application.Daily;

namespace Sureshot.Api.Infrastructure;

/// <summary>Runs the report reminder every few minutes. Turn off with Workers:Enabled=false (tests do).</summary>
public class ReminderWorker(IServiceScopeFactory scopes, ILogger<ReminderWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var sent = await scope.ServiceProvider.GetRequiredService<ReminderJob>().RunAsync(stoppingToken);
                if (sent > 0) log.LogInformation("Sent {Count} report reminders.", sent);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogWarning(ex, "Reminder run failed; will retry.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
