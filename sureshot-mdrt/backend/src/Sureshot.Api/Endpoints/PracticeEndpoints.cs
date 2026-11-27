using Sureshot.Api.Infrastructure;
using Sureshot.Application.Auth;
using Sureshot.Application.Daily;
using Sureshot.Application.Intelligence;
using Sureshot.Application.Learning;
using Sureshot.Application.Performance;
using Sureshot.Application.Users;
using Sureshot.Domain.Platform;

namespace Sureshot.Api.Endpoints;

/// <summary>AI role-play practice, voice reporting, report exports, mentor effectiveness and data-subject requests.</summary>
public static class PracticeEndpoints
{
    public static void MapPractice(this IEndpointRouteBuilder app)
    {
        var p = app.MapGroup("/v1/practice").WithTags("Role-play practice").RequireStep(OnboardingStep.Complete).RequireFeature("role_play");
        p.MapGet("/personas", (string? locale, RolePlayService svc) => svc.ListPersonas(locale));
        p.MapGet("/sessions", (RolePlayService svc, CancellationToken ct) => svc.MySessionsAsync(ct));
        p.MapPost("/sessions", (StartRolePlayRequest req, RolePlayService svc, CancellationToken ct) => svc.StartAsync(req, ct));
        p.MapGet("/sessions/{id:guid}", (Guid id, RolePlayService svc, CancellationToken ct) => svc.GetAsync(id, ct));
        p.MapPost("/sessions/{id:guid}/say", (Guid id, SayRequest req, RolePlayService svc, CancellationToken ct) => svc.SayAsync(id, req, ct));
        p.MapPost("/sessions/{id:guid}/finish", (Guid id, RolePlayService svc, CancellationToken ct) => svc.FinishAsync(id, ct));
        p.MapGet("/progress", (RolePlayService svc, CancellationToken ct) => svc.ProgressAsync(null, ct));
        var ap = app.MapGroup("/v1/admin/practice").WithTags("Admin role-play").RequireStep(OnboardingStep.Complete);
        ap.MapGet("/sessions", (Guid? agentId, RolePlayService svc, CancellationToken ct) => svc.AdminListAsync(agentId, ct));
        ap.MapGet("/sessions/{id:guid}", (Guid id, RolePlayService svc, CancellationToken ct) => svc.AdminGetAsync(id, ct));
        ap.MapGet("/agents/{id:guid}/progress", (Guid id, RolePlayService svc, CancellationToken ct) => svc.ProgressAsync(id, ct));

        var v = app.MapGroup("/v1/me/voice-reports").WithTags("Voice reporting").RequireStep(OnboardingStep.Complete).RequireFeature("voice_reporting");
        v.MapGet("", (VoiceReportService svc, CancellationToken ct) => svc.MineAsync(ct));
        v.MapPost("", (StartVoiceReportRequest req, VoiceReportService svc, CancellationToken ct) => svc.StartAsync(req, ct));
        v.MapPost("/{id:guid}/confirm", (Guid id, ConfirmVoiceReportRequest req, VoiceReportService svc, CancellationToken ct) => svc.ConfirmAsync(id, req, ct));
        v.MapPost("/{id:guid}/discard", (Guid id, VoiceReportService svc, CancellationToken ct) => svc.DiscardAsync(id, ct));

        var r = app.MapGroup("/v1/admin/reports").WithTags("Admin reports").RequireStep(OnboardingStep.Complete);
        r.MapGet("/exports", () => ExportService.Reports);
        r.MapGet("/export", async (string report, string? format, Guid? cohortId, DateOnly? from, DateOnly? to, ExportService svc, CancellationToken ct) =>
        {
            var file = await svc.ExportAsync(report, format ?? "csv", cohortId, from, to, ct);
            return Results.File(file.Content, file.ContentType, file.FileName);
        });
        app.MapGet("/v1/admin/intelligence/mentor-effectiveness", (DateOnly? from, DateOnly? to, MentorEffectivenessService svc, CancellationToken ct) => svc.GetAsync(from, to, ct))
            .WithTags("Admin intelligence").RequireStep(OnboardingStep.Complete);

        // Data-subject requests: open to every signed-in person, even before onboarding is complete.
        var me = app.MapGroup("/v1/me/privacy-requests").WithTags("Privacy").RequireAuthorization();
        me.MapGet("", (PrivacyService svc, CancellationToken ct) => svc.MineAsync(ct));
        me.MapPost("", (CreatePrivacyRequest req, PrivacyService svc, CancellationToken ct) => svc.CreateAsync(req, ct));
        me.MapPost("/{id:guid}/cancel", (Guid id, PrivacyService svc, CancellationToken ct) => svc.CancelAsync(id, ct));
        me.MapGet("/{id:guid}/download", async (Guid id, PrivacyService svc, CancellationToken ct) =>
            Results.File(await svc.DownloadAsync(id, ct), "application/json", $"sureshot-my-data-{DateTime.UtcNow:yyyyMMdd}.json"));
        var ap2 = app.MapGroup("/v1/admin/privacy-requests").WithTags("Admin privacy").RequireStep(OnboardingStep.Complete);
        ap2.MapGet("", (PrivacyRequestStatus? status, PrivacyService svc, CancellationToken ct) => svc.ListAsync(status, ct));
        ap2.MapPost("/{id:guid}/decide", (Guid id, DecidePrivacyRequest req, PrivacyService svc, CancellationToken ct) => svc.DecideAsync(id, req, ct));


        app.MapPost("/v1/coach/feedback", async (CoachFeedbackRequest req, CoachFeedbackService svc, CancellationToken ct) => Results.Ok(new { id = await svc.SubmitAsync(req, ct) }))
            .WithTags("AI coach").RequireStep(OnboardingStep.Complete).RequireFeature("ai_coach");
        var cf = app.MapGroup("/v1/admin/coach/feedback").WithTags("Admin AI coach").RequireStep(OnboardingStep.Complete);
        cf.MapGet("", async (Sureshot.Domain.Learning.CoachFeedbackStatus? status, CoachFeedbackService svc, CancellationToken ct) =>
        {
            var (items, quality) = await svc.ListAsync(status, ct);
            return Results.Ok(new { items, quality });
        });
        cf.MapPost("/{id:guid}/review", async (Guid id, ReviewCoachFeedback req, CoachFeedbackService svc, CancellationToken ct) => { await svc.ReviewAsync(id, req, ct); return Results.NoContent(); });
    }
}
