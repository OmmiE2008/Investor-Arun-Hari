using Sureshot.Api.Infrastructure;
using Sureshot.Application.Assessment;
using Sureshot.Application.Auth;
using Sureshot.Application.Goals;
using Sureshot.Domain.Goals;

namespace Sureshot.Api.Endpoints;

public record DecisionRequest(string? Note);
public record MoveRequest(int Direction);

public static class AssessmentGoalEndpoints
{
    public static void MapAssessmentAndGoals(this IEndpointRouteBuilder app)
    {
        // Agent: assessment
        var a = app.MapGroup("/v1/assessment").WithTags("Assessment").RequireStep(OnboardingStep.Complete).RequireFeature("assessment");
        a.MapGet("", (string? locale, AssessmentService svc, CancellationToken ct) => svc.GetMineAsync(locale, ct));
        a.MapPost("/start", async (AssessmentService svc, CancellationToken ct) => new { attemptId = await svc.StartAsync(ct) });
        a.MapPut("/attempts/{id:guid}/answers/{code}", (Guid id, string code, SaveAnswerRequest req, AssessmentService svc, CancellationToken ct) =>
            svc.SaveAnswerAsync(id, code, req.Value, ct));
        a.MapPost("/attempts/{id:guid}/submit", (Guid id, AssessmentService svc, CancellationToken ct) => svc.SubmitAsync(id, ct));
        a.MapGet("/profile", (AssessmentService svc, CancellationToken ct) => svc.GetMyProfileAsync(ct));

        // Agent: goals
        var g = app.MapGroup("/v1/goals").WithTags("Goals").RequireStep(OnboardingStep.Complete).RequireFeature("goals");
        g.MapGet("", (GoalService svc, CancellationToken ct) => svc.GetMineAsync(ct));
        g.MapPost("/plan", (PlanRequest req, GoalService svc) => svc.Plan(req));
        g.MapPut("/draft", async (Dictionary<string, decimal> values, GoalService svc, CancellationToken ct) =>
        {
            await svc.SaveDraftAsync(values, ct);
            return Results.NoContent();
        });
        g.MapPost("/submit", (SubmitGoalRequest req, GoalService svc, CancellationToken ct) => svc.SubmitAsync(req, ct));
        g.MapGet("/history", (GoalService svc, CancellationToken ct) => svc.HistoryAsync(null, ct));
        g.MapPost("/reset-requests", (ResetRequestInput req, GoalService svc, CancellationToken ct) => svc.RequestResetAsync(null, req, ct));

        // Admin: question bank
        var qb = app.MapGroup("/v1/admin/assessment").WithTags("Admin assessment").RequireStep(OnboardingStep.Complete);
        qb.MapGet("/templates", (QuestionBankService svc, CancellationToken ct) => svc.ListAsync(ct));
        qb.MapGet("/templates/{id:guid}", (Guid id, QuestionBankService svc, CancellationToken ct) => svc.GetAsync(id, ct));
        qb.MapPost("/draft", (QuestionBankService svc, CancellationToken ct) => svc.GetOrCreateDraftAsync(ct));
        qb.MapPost("/import", async (IFormFile file, QuestionBankService svc, CancellationToken ct) =>
        {
            await using var s = file.OpenReadStream();
            return await svc.ImportAsync(s, file.FileName, ct);
        }).DisableAntiforgery();
        qb.MapPost("/templates/{id:guid}/questions", (Guid id, SaveQuestionRequest req, QuestionBankService svc, CancellationToken ct) => svc.AddQuestionAsync(id, req, ct));
        qb.MapPut("/templates/{id:guid}/questions/{qid:guid}", (Guid id, Guid qid, SaveQuestionRequest req, QuestionBankService svc, CancellationToken ct) =>
            svc.UpdateQuestionAsync(id, qid, req, ct));
        qb.MapDelete("/templates/{id:guid}/questions/{qid:guid}", async (Guid id, Guid qid, QuestionBankService svc, CancellationToken ct) =>
        {
            await svc.DeleteQuestionAsync(id, qid, ct);
            return Results.NoContent();
        });
        qb.MapPost("/templates/{id:guid}/questions/{qid:guid}/move", async (Guid id, Guid qid, MoveRequest req, QuestionBankService svc, CancellationToken ct) =>
        {
            await svc.MoveQuestionAsync(id, qid, req.Direction, ct);
            return Results.NoContent();
        });
        qb.MapPut("/templates/{id:guid}/sections/{number:int}", (Guid id, int number, SaveSectionRequest req, QuestionBankService svc, CancellationToken ct) =>
            svc.SaveSectionAsync(id, number, req, ct));
        qb.MapPost("/templates/{id:guid}/publish", (Guid id, QuestionBankService svc, CancellationToken ct) => svc.PublishAsync(id, ct));
        qb.MapDelete("/templates/{id:guid}", async (Guid id, QuestionBankService svc, CancellationToken ct) =>
        {
            await svc.DiscardDraftAsync(id, ct);
            return Results.NoContent();
        });

        // Admin: assignments, progress, answers, analytics, coaching rules
        qb.MapGet("/assignments", (AssessmentAdminService svc, CancellationToken ct) => svc.ListAssignmentsAsync(ct));
        qb.MapPost("/assignments", (SaveAssignmentRequest req, AssessmentAdminService svc, CancellationToken ct) => svc.SaveAssignmentAsync(req, ct));
        qb.MapGet("/attempts", (Guid? cohortId, string? state, AssessmentAdminService svc, CancellationToken ct) => svc.ListAttemptsAsync(cohortId, state, ct));
        qb.MapPost("/attempts/{id:guid}/reopen", async (Guid id, ReopenRequest req, AssessmentAdminService svc, CancellationToken ct) =>
            new { attemptId = await svc.ReopenAsync(id, req.Reason, ct) });
        qb.MapGet("/agents/{id:guid}", (Guid id, AssessmentAdminService svc, CancellationToken ct) => svc.GetAgentAsync(id, ct));
        qb.MapGet("/analytics", (Guid? cohortId, AssessmentAdminService svc, CancellationToken ct) => svc.AnalyticsAsync(cohortId, ct));
        qb.MapGet("/coaching-rules", (AssessmentAdminService svc, CancellationToken ct) => svc.ListRulesAsync(ct));
        qb.MapPut("/coaching-rules", (List<CoachingRuleDto> rules, AssessmentAdminService svc, CancellationToken ct) => svc.SaveRulesAsync(rules, ct));

        // Admin: goals
        var ag = app.MapGroup("/v1/admin/goals").WithTags("Admin goals").RequireStep(OnboardingStep.Complete);
        ag.MapGet("", (Guid? cohortId, GoalService svc, CancellationToken ct) => svc.RegisterAsync(cohortId, ct));
        ag.MapGet("/agents/{id:guid}/history", (Guid id, GoalService svc, CancellationToken ct) => svc.HistoryAsync(id, ct));
        ag.MapPost("/agents/{id:guid}/reset-requests", (Guid id, ResetRequestInput req, GoalService svc, CancellationToken ct) => svc.RequestResetAsync(id, req, ct));
        ag.MapGet("/reset-requests", (ResetStatus? status, GoalService svc, CancellationToken ct) => svc.ListResetsAsync(status, ct));
        ag.MapPost("/reset-requests/{id:guid}/approve", (Guid id, DecisionRequest req, GoalService svc, CancellationToken ct) => svc.DecideResetAsync(id, true, req.Note, ct));
        ag.MapPost("/reset-requests/{id:guid}/reject", (Guid id, DecisionRequest req, GoalService svc, CancellationToken ct) => svc.DecideResetAsync(id, false, req.Note, ct));
        ag.MapGet("/metrics", (GoalService svc, CancellationToken ct) => svc.ListMetricsAsync(ct));
        ag.MapPost("/metrics", (SaveMetricRequest req, GoalService svc, CancellationToken ct) => svc.SaveMetricAsync(null, req, ct));
        ag.MapPut("/metrics/{id:guid}", (Guid id, SaveMetricRequest req, GoalService svc, CancellationToken ct) => svc.SaveMetricAsync(id, req, ct));
    }
}
