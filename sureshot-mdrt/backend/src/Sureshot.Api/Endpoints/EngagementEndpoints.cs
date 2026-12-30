using Sureshot.Api.Infrastructure;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Application.Engagement;
using Sureshot.Domain.Engagement;

namespace Sureshot.Api.Endpoints;

public record CampaignStatusRequest(CampaignStatus Status);
public record UnregisterDeviceRequest(string Token);

/// <summary>Motivation campaigns, templates, delivery tracking, personal pokes, notification preferences, devices and sessions.</summary>
public static class EngagementEndpoints
{
    public static void MapEngagement(this IEndpointRouteBuilder app)
    {
        var me = app.MapGroup("/v1/me").WithTags("Me").RequireAuthorization();
        me.MapGet("/preferences", (PreferenceService svc, CancellationToken ct) => svc.GetAsync(ct));
        me.MapPut("/preferences", (PreferencesDto req, PreferenceService svc, CancellationToken ct) => svc.SaveAsync(req, ct));
        me.MapPost("/devices", async (RegisterDeviceRequest req, PreferenceService svc, CancellationToken ct) => { await svc.RegisterDeviceAsync(req, ct); return Results.NoContent(); });
        me.MapPost("/devices/remove", async (UnregisterDeviceRequest req, PreferenceService svc, CancellationToken ct) => { await svc.UnregisterDeviceAsync(req.Token, ct); return Results.NoContent(); });
        me.MapGet("/devices/key", async (IWebPushKeys keys, CancellationToken ct) => new { publicKey = await keys.PublicKeyAsync(ct) });
        me.MapGet("/sessions", (PreferenceService svc, ICurrentUser cu, CancellationToken ct) => svc.SessionsAsync((cu as HttpCurrentUser)?.SessionId, ct));
        me.MapDelete("/sessions/{familyId:guid}", async (Guid familyId, PreferenceService svc, CancellationToken ct) => { await svc.SignOutSessionAsync(familyId, ct); return Results.NoContent(); });

        var a = app.MapGroup("/v1/admin/engagement").WithTags("Admin engagement").RequireStep(OnboardingStep.Complete);
        a.MapGet("/templates", (CampaignService svc, CancellationToken ct) => svc.TemplatesAsync(ct));
        a.MapPost("/templates", (SaveTemplateRequest req, CampaignService svc, CancellationToken ct) => svc.SaveTemplateAsync(null, req, ct));
        a.MapPut("/templates/{id:guid}", (Guid id, SaveTemplateRequest req, CampaignService svc, CancellationToken ct) => svc.SaveTemplateAsync(id, req, ct));
        a.MapPost("/templates/{id:guid}/approve", (Guid id, CampaignService svc, CancellationToken ct) => svc.ApproveTemplateAsync(id, ct));
        a.MapGet("/campaigns", (CampaignService svc, CancellationToken ct) => svc.ListAsync(ct));
        a.MapPost("/campaigns", (SaveCampaignRequest req, CampaignService svc, CancellationToken ct) => svc.SaveAsync(null, req, ct));
        a.MapPut("/campaigns/{id:guid}", (Guid id, SaveCampaignRequest req, CampaignService svc, CancellationToken ct) => svc.SaveAsync(id, req, ct));
        a.MapPost("/campaigns/{id:guid}/status", (Guid id, CampaignStatusRequest req, CampaignService svc, CancellationToken ct) => svc.SetStatusAsync(id, req.Status, ct));
        a.MapGet("/campaigns/{id:guid}/preview", (Guid id, CampaignService svc, CancellationToken ct) => svc.PreviewAsync(id, ct));
        a.MapPost("/campaigns/{id:guid}/send-now", async (Guid id, CampaignService svc, CancellationToken ct) => new { recipients = await svc.SendNowAsync(id, ct) });
        a.MapGet("/deliveries", (Guid? campaignId, DeliveryStatus? status, DeliveryService svc, CancellationToken ct) => svc.StatsAsync(campaignId, status, ct));
        a.MapPost("/deliveries/retry", async (Guid? campaignId, DeliveryService svc, CancellationToken ct) => new { requeued = await svc.RetryFailedAsync(campaignId, ct) });
        a.MapPost("/quick/audience", (QuickAudienceRequest req, CampaignService svc, CancellationToken ct) => svc.QuickAudienceAsync(req, ct));
        a.MapPost("/quick", async (QuickMessageRequest req, CampaignService svc, CancellationToken ct) => new { recipients = await svc.QuickSendAsync(req, ct) });
        a.MapPost("/agents/{id:guid}/poke", async (Guid id, PokeRequest req, CampaignService svc, CancellationToken ct) => { await svc.PokeAsync(id, req, ct); return Results.NoContent(); });
    }
}
