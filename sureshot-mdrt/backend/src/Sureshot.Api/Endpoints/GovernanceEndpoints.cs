using Sureshot.Api.Infrastructure;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Application.Governance;
using Sureshot.Application.Performance;
using Sureshot.Application.Programme;
using Sureshot.Domain.Governance;

namespace Sureshot.Api.Endpoints;

public record ActiveRequest(bool Active, string Reason);

/// <summary>Groups, competitions extras, accountability policies and cases, ledgers, rewards and achievements.</summary>
public static class GovernanceEndpoints
{
    private static RouteGroupBuilder Agent(IEndpointRouteBuilder app, string prefix, string tag, string feature) =>
        app.MapGroup(prefix).WithTags(tag).RequireStep(OnboardingStep.Complete).RequireFeature(feature);

    private static RouteGroupBuilder Admin(IEndpointRouteBuilder app, string prefix, string tag) =>
        app.MapGroup(prefix).WithTags(tag).RequireStep(OnboardingStep.Complete);

    public static void MapGovernance(this IEndpointRouteBuilder app)
    {
        // Groups
        var g = Agent(app, "/v1/groups", "Groups", "groups");
        g.MapGet("", (GroupService svc, CancellationToken ct) => svc.MineAsync(ct));
        g.MapGet("/{id:guid}/room", (Guid id, GroupService svc, CancellationToken ct) => svc.RoomAsync(id, ct));
        g.MapPost("/{id:guid}/room", (Guid id, NewGroupMessage req, GroupService svc, CancellationToken ct) => svc.PostAsync(id, req, ct));
        var ag = Admin(app, "/v1/admin/groups", "Admin groups");
        ag.MapGet("", (Guid? cohortId, GroupService svc, CancellationToken ct) => svc.ListAsync(cohortId, ct));
        ag.MapPost("", (SaveGroupRequest req, GroupService svc, CancellationToken ct) => svc.SaveAsync(null, req, ct));
        ag.MapPut("/{id:guid}", (Guid id, SaveGroupRequest req, GroupService svc, CancellationToken ct) => svc.SaveAsync(id, req, ct));
        ag.MapGet("/{id:guid}/members", (Guid id, GroupService svc, CancellationToken ct) => svc.MembersAsync(id, ct));
        ag.MapPost("/{id:guid}/members", async (Guid id, MembersRequest req, GroupService svc, CancellationToken ct) => new { added = await svc.AddMembersAsync(id, req, ct) });
        ag.MapDelete("/{id:guid}/members/{userId:guid}", async (Guid id, Guid userId, GroupService svc, CancellationToken ct) => { await svc.RemoveMemberAsync(id, userId, ct); return Results.NoContent(); });
        ag.MapGet("/messages", (GroupService svc, CancellationToken ct) => svc.MessageQueueAsync(ct));
        ag.MapPost("/messages/{id:guid}/moderate", (Guid id, ModerateMessageRequest req, GroupService svc, CancellationToken ct) => svc.ModerateMessageAsync(id, req, ct));

        // Competition corrections and snapshots
        var co = Agent(app, "/v1/competitions", "Competitions", "competitions");
        co.MapGet("/{id:guid}/snapshots", (Guid id, CompetitionService svc, CancellationToken ct) => svc.SnapshotsAsync(id, ct));
        var aco = Admin(app, "/v1/admin/competitions", "Admin competitions");
        aco.MapPost("/{id:guid}/corrections", (Guid id, CorrectionRequest req, CompetitionService svc, CancellationToken ct) => svc.CorrectAsync(id, req, ct));
        aco.MapPost("/{id:guid}/snapshots", (Guid id, PublishSnapshotRequest req, CompetitionService svc, CancellationToken ct) => svc.PublishSnapshotAsync(id, req, ct));
        aco.MapGet("/{id:guid}/snapshots", (Guid id, CompetitionService svc, CancellationToken ct) => svc.SnapshotsAsync(id, ct));

        // Accountability: agent side
        var acc = Agent(app, "/v1/accountability", "Accountability", "accountability");
        acc.MapGet("/policies", (PolicyService svc, CancellationToken ct) => svc.ForAgentAsync(ct));
        acc.MapGet("/cases", (CaseService svc, CancellationToken ct) => svc.MineAsync(ct));
        acc.MapGet("/cases/{id:guid}", (Guid id, CaseService svc, CancellationToken ct) => svc.GetAsync(id, ct));
        acc.MapPost("/cases/{id:guid}/respond", (Guid id, AgentCaseReply req, CaseService svc, CancellationToken ct) => svc.RespondAsync(id, req, false, ct));
        acc.MapPost("/cases/{id:guid}/appeal", (Guid id, AgentCaseReply req, CaseService svc, CancellationToken ct) => svc.RespondAsync(id, req, true, ct));
        acc.MapPost("/cases/{id:guid}/evidence", (Guid id, AddEvidenceRequest req, CaseService svc, CancellationToken ct) => svc.AddEvidenceAsync(id, req, ct));
        acc.MapGet("/ledger", (ICurrentUser me, CaseService svc, CancellationToken ct) => svc.PenaltyLedgerAsync(me.RequireUserId(), ct));

        // Accountability: admin side
        var ap = Admin(app, "/v1/admin/accountability", "Admin accountability");
        ap.MapGet("/policies", (PolicyService svc, CancellationToken ct) => svc.ListAsync(ct));
        ap.MapPost("/policies", (SavePolicyRequest req, PolicyService svc, CancellationToken ct) => svc.SaveAsync(req, ct));
        ap.MapPost("/policies/{id:guid}/legal-review", (Guid id, LegalReviewRequest req, PolicyService svc, CancellationToken ct) => svc.RecordLegalReviewAsync(id, req, ct));
        ap.MapPost("/policies/{id:guid}/publish", (Guid id, PolicyService svc, CancellationToken ct) => svc.PublishAsync(id, ct));
        ap.MapPost("/policies/{id:guid}/active", (Guid id, ActiveRequest req, PolicyService svc, CancellationToken ct) => svc.SetActiveAsync(id, req.Active, req.Reason, ct));
        ap.MapGet("/cases", (CaseStatus? status, Guid? agentId, CaseService svc, CancellationToken ct) => svc.ListAsync(status, agentId, ct));
        ap.MapPost("/cases", (RaiseCaseRequest req, CaseService svc, CancellationToken ct) => svc.RaiseAsync(req, ct));
        ap.MapGet("/cases/{id:guid}", (Guid id, CaseService svc, CancellationToken ct) => svc.GetAsync(id, ct));
        ap.MapPost("/cases/{id:guid}/review", (Guid id, CaseActionRequest req, CaseService svc, CancellationToken ct) => svc.StartReviewAsync(id, req, ct));
        ap.MapPost("/cases/{id:guid}/evidence", (Guid id, AddEvidenceRequest req, CaseService svc, CancellationToken ct) => svc.AddEvidenceAsync(id, req, ct));
        ap.MapPost("/cases/{id:guid}/notice", (Guid id, IssueCaseNoticeRequest req, CaseService svc, CancellationToken ct) => svc.IssueNoticeAsync(id, req, ct));
        ap.MapPost("/cases/{id:guid}/decide", (Guid id, DecideCaseRequest req, CaseService svc, CancellationToken ct) => svc.DecideAsync(id, req, ct));
        ap.MapPost("/cases/{id:guid}/close", (Guid id, CaseActionRequest req, CaseService svc, CancellationToken ct) => svc.CloseAsync(id, req, ct));
        ap.MapGet("/ledger", (Guid? agentId, CaseService svc, CancellationToken ct) => svc.PenaltyLedgerAsync(agentId, ct));

        // Rewards and achievements
        var rw = Agent(app, "/v1/achievements", "Achievements", "achievements");
        rw.MapGet("", (AchievementService svc, CancellationToken ct) => svc.MineAsync(ct));
        rw.MapGet("/rewards", (RewardService svc, CancellationToken ct) => svc.MineAsync(ct));
        var arw = Admin(app, "/v1/admin/rewards", "Admin rewards");
        arw.MapGet("", (RewardStatus? status, RewardService svc, CancellationToken ct) => svc.ListAsync(status, ct));
        arw.MapPost("", (ProposeRewardRequest req, RewardService svc, CancellationToken ct) => svc.ProposeAsync(req, ct));
        arw.MapPost("/{id:guid}/decide", (Guid id, DecideRewardRequest req, RewardService svc, CancellationToken ct) => svc.DecideAsync(id, req, ct));
        arw.MapPost("/{id:guid}/fulfil", (Guid id, FulfilRewardRequest req, RewardService svc, CancellationToken ct) => svc.FulfilAsync(id, req, ct));
        arw.MapGet("/ledger", (RewardService svc, CancellationToken ct) => svc.LedgerAsync(ct));

        // Points, levels, weekly league and reward shop
        var pt = Agent(app, "/v1/points", "Points", "points");
        pt.MapGet("", (PointsService svc, CancellationToken ct) => svc.MineAsync(ct));
        pt.MapPost("/redeem", (RedeemRequest req, PointsService svc, CancellationToken ct) => svc.RedeemAsync(req, ct));
        var apt = Admin(app, "/v1/admin/points", "Admin points");
        apt.MapGet("/rules", (PointsService svc, CancellationToken ct) => svc.RulesAsync(ct));
        apt.MapPut("/rules/{code}", async (string code, SavePointRuleRequest req, PointsService svc, CancellationToken ct) => { await svc.SaveRuleAsync(code, req, ct); return Results.NoContent(); });
        apt.MapGet("/shop", (PointsService svc, CancellationToken ct) => svc.ShopAsync(ct));
        apt.MapPost("/shop", (SaveShopItemRequest req, PointsService svc, CancellationToken ct) => svc.SaveShopItemAsync(null, req, ct));
        apt.MapPut("/shop/{id:guid}", (Guid id, SaveShopItemRequest req, PointsService svc, CancellationToken ct) => svc.SaveShopItemAsync(id, req, ct));
        apt.MapPost("/give", async (GivePointsRequest req, PointsService svc, CancellationToken ct) => new { agents = await svc.GiveAsync(req, ct) });
        apt.MapGet("/standings", (PointsService svc, CancellationToken ct) => svc.StandingsAsync(ct));
        var aach = Admin(app, "/v1/admin/achievements", "Admin achievements");
        aach.MapGet("", (AchievementService svc, CancellationToken ct) => svc.ListAsync(ct));
        aach.MapPost("", (SaveAchievementRequest req, AchievementService svc, CancellationToken ct) => svc.SaveAsync(null, req, ct));
        aach.MapPut("/{id:guid}", (Guid id, SaveAchievementRequest req, AchievementService svc, CancellationToken ct) => svc.SaveAsync(id, req, ct));
        aach.MapPost("/evaluate", async (AchievementService svc, CancellationToken ct) => new { awarded = await svc.EvaluateNowAsync(ct) });
    }
}
