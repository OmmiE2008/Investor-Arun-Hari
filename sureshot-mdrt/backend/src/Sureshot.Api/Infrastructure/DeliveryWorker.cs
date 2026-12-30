using Sureshot.Application.Engagement;

namespace Sureshot.Api.Infrastructure;

/// <summary>Sends queued push, WhatsApp and email messages every 20 seconds, so a reply or a reminder reaches the phone while it still matters.</summary>
public class DeliveryWorker(IServiceScopeFactory scopes, ILogger<DeliveryWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(20));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var svc = scope.ServiceProvider.GetRequiredService<DeliveryService>();
                await svc.FanOutAsync(stoppingToken);
                var n = await svc.ProcessQueueAsync(stoppingToken);
                if (n > 0) log.LogInformation("Deliveries: {Count} sent.", n);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogWarning(ex, "Delivery run failed; will retry.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
