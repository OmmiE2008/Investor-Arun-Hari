using Sureshot.Api.Infrastructure;
using Sureshot.Application.Auth;
using Sureshot.Application.Intelligence;
using Sureshot.Domain.Intelligence;

namespace Sureshot.Api.Endpoints;

public record CompareRequest(List<Guid> AgentIds);

/// <summary>Alerts, segments, development plans, timelines, dashboards, comparison, learning preferences, MDRT criteria and private motivation.</summary>
public static class IntelligenceEndpoints
{
    public static void MapIntelligence(this IEndpointRouteBuilder app)
    {
        var me = app.MapGroup("/v1/me").WithTags("Me").RequireStep(OnboardingStep.Complete);
        me.MapGet("/timeline", (IntelligenceService svc, CancellationToken ct) => svc.TimelineAsync(null, ct));
        me.MapGet("/engagement", (IntelligenceService svc, CancellationToken ct) => svc.MyEngagementAsync(ct));
        me.MapGet("/learning-profile", async (IntelligenceService svc, CancellationToken ct) => await svc.LearningProfileAsync(null, ct) is { } p ? Results.Ok(p) : Results.NoContent());
        me.MapGet("/plan", (IntelligenceService svc, CancellationToken ct) => svc.PlanAsync(null, ct));
        me.MapPost("/plan/items/{itemId:guid}/status", (Guid itemId, PlanItemStatusRequest req, IntelligenceService svc, CancellationToken ct) => svc.SetItemStatusAsync(itemId, req, ct));
        me.MapGet("/motivation", (IntelligenceService svc, CancellationToken ct) => svc.MyMotivationAsync(ct));
        me.MapPut("/motivation", (SaveMotivationRequest req, IntelligenceService svc, CancellationToken ct) => svc.SaveMotivationAsync(req, ct));
        app.MapGet("/v1/mdrt/criteria", (IntelligenceService svc, CancellationToken ct) => svc.CriteriaAsync(ct)).WithTags("MDRT").RequireStep(OnboardingStep.Complete);

        var a = app.MapGroup("/v1/admin/intelligence").WithTags("Admin intelligence").RequireStep(OnboardingStep.Complete);
        a.MapGet("/alerts", (AlertStatus? status, string? kind, Guid? agentId, IntelligenceService svc, CancellationToken ct) => svc.AlertsAsync(status, kind, agentId, ct));
        a.MapPost("/alerts/{id:guid}", (Guid id, AlertActionRequest req, IntelligenceService svc, CancellationToken ct) => svc.ActAsync(id, req, ct));
        a.MapGet("/segments", (string by, Guid? cohortId, IntelligenceService svc, CancellationToken ct) => svc.SegmentsAsync(by, cohortId, ct));
        a.MapGet("/mentor-dashboard", (IntelligenceService svc, CancellationToken ct) => svc.MentorDashboardAsync(ct));
        a.MapGet("/executive", (Guid? cohortId, IntelligenceService svc, CancellationToken ct) => svc.ExecutiveAsync(cohortId, ct));
        a.MapPost("/compare", (CompareRequest req, IntelligenceService svc, CancellationToken ct) => svc.CompareAsync(req.AgentIds, ct));
        a.MapGet("/agents/{id:guid}/timeline", (Guid id, IntelligenceService svc, CancellationToken ct) => svc.TimelineAsync(id, ct));
        a.MapGet("/agents/{id:guid}/learning-profile", async (Guid id, IntelligenceService svc, CancellationToken ct) => await svc.LearningProfileAsync(id, ct) is { } p ? Results.Ok(p) : Results.NoContent());
        a.MapGet("/agents/{id:guid}/plan", (Guid id, IntelligenceService svc, CancellationToken ct) => svc.PlanAsync(id, ct));
        a.MapPut("/agents/{id:guid}/plan", (Guid id, SavePlanRequest req, IntelligenceService svc, CancellationToken ct) => svc.SavePlanAsync(id, req, ct));
        a.MapPost("/scan", async (IntelligenceService svc, AccessService access, Sureshot.Application.Common.ICurrentUser cu, CancellationToken ct) =>
        {
            await access.RequirePermissionAsync(cu.RequireUserId(), Sureshot.Domain.Identity.Permissions.AlertsManage, ct);
            return new { raised = await svc.ScanAlertsAsync(ct) };
        });
        a.MapGet("/mdrt-criteria", (IntelligenceService svc, CancellationToken ct) => svc.CriteriaAsync(ct));
        a.MapPost("/mdrt-criteria", (SaveMdrtCriterionRequest req, IntelligenceService svc, CancellationToken ct) => svc.SaveCriterionAsync(null, req, ct));
        a.MapPut("/mdrt-criteria/{id:guid}", (Guid id, SaveMdrtCriterionRequest req, IntelligenceService svc, CancellationToken ct) => svc.SaveCriterionAsync(id, req, ct));
        a.MapPost("/mdrt-criteria/{id:guid}/verify", (Guid id, IntelligenceService svc, CancellationToken ct) => svc.VerifyCriterionAsync(id, ct));
    }
}
