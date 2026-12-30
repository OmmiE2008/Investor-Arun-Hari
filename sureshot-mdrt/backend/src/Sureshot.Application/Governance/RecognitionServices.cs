using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Application.Daily;
using Sureshot.Domain.Assessment;
using Sureshot.Domain.Governance;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Performance;
using Sureshot.Domain.Programme;

namespace Sureshot.Application.Governance;

// ---------- Rewards ----------

public record RewardDto(Guid Id, Guid AgentId, string AgentName, RewardKind Kind, string Title, string? Description, decimal? Value, string? Evidence,
    string? SourceKey, RewardStatus Status, DateTimeOffset ProposedAt, DateTimeOffset? DecidedAt, string? DecisionNote, DateTimeOffset? FulfilledAt);
public record ProposeRewardRequest(Guid AgentId, RewardKind Kind, string Title, string? Description, decimal? Value, string? Evidence);
public record DecideRewardRequest(bool Approve, string? Note);
public record FulfilRewardRequest(string Note);
public record RewardLedgerRow(Guid Id, Guid AgentId, string AgentName, Guid RewardId, LedgerEntryType Type, decimal Amount, string Reference, DateOnly EffectiveFrom, DateTimeOffset PostedAt);

/// <summary>Reward catalogue and ledger (prompt 18, blueprint 10.5). Proposals need approval by someone holding rewards.approve.</summary>
public class RewardService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit, NotificationService notifications,
    SettingsService settings)
{
    public async Task<RewardDto> ProposeAsync(ProposeRewardRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var perm = await access.HasPermissionAsync(me, Permissions.RewardsApprove, ct) ? Permissions.RewardsApprove : Permissions.CompetitionsManage;
        var agent = await access.RequireAgentAsync(me, perm, req.AgentId, ct);
        if (string.IsNullOrWhiteSpace(req.Title)) throw AppException.Validation("reward.title", "Name the reward.");
        if (req.Value is < 0) throw AppException.Validation("reward.value", "The value cannot be negative.");
        var r = Propose(agent.Id, req.Kind, req.Title.Trim(), req.Description?.Trim(), req.Value, req.Evidence?.Trim(), null, me);
        await db.SaveChangesAsync(ct);
        return ToDto(r, agent.FullName);
    }

    /// <summary>Adds a proposal; used by the achievements engine and competitions as well as admins.</summary>
    public Reward Propose(Guid agentId, RewardKind kind, string title, string? description, decimal? value, string? evidence, string? sourceKey, Guid by)
    {
        var r = new Reward { AgentId = agentId, Kind = kind, Title = title, Description = description, Value = value, Evidence = evidence, SourceKey = sourceKey,
            ProposedBy = by, ProposedAt = clock.UtcNow };
        db.Rewards.Add(r);
        audit.Record("reward.proposed", "reward", r.Id, after: new { agentId, kind, title, value, sourceKey }, actorOverride: by);
        return r;
    }

    public async Task<List<RewardDto>> ListAsync(RewardStatus? status, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var perm = await access.HasPermissionAsync(me, Permissions.RewardsApprove, ct) ? Permissions.RewardsApprove : Permissions.AuditorRead;
        var agents = await access.VisibleAgentsAsync(me, perm, ct);
        var rows = await db.Rewards.AsNoTracking().Where(r => status == null || r.Status == status).Where(r => agents.Any(a => a.Id == r.AgentId))
            .Join(db.Users, r => r.AgentId, u => u.Id, (r, u) => new { r, u.FullName }).OrderByDescending(x => x.r.ProposedAt).Take(500).ToListAsync(ct);
        return rows.Select(x => ToDto(x.r, x.FullName)).ToList();
    }

    public async Task<List<RewardDto>> MineAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var name = await db.Users.Where(u => u.Id == me).Select(u => u.FullName).FirstAsync(ct);
        return (await db.Rewards.AsNoTracking().Where(r => r.AgentId == me && r.Status != RewardStatus.Rejected).OrderByDescending(r => r.ProposedAt).ToListAsync(ct))
            .Select(r => ToDto(r, name)).ToList();
    }

    public async Task<RewardDto> DecideAsync(Guid id, DecideRewardRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var r = await db.Rewards.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Reward");
        var agent = await access.RequireAgentAsync(me, Permissions.RewardsApprove, r.AgentId, ct);
        if (r.Status != RewardStatus.Proposed) throw AppException.Conflict("reward.decided", "This reward has already been decided.");
        if (!req.Approve && string.IsNullOrWhiteSpace(req.Note)) throw AppException.Validation("reason.required", "Say why it is not approved.");
        r.Status = req.Approve ? RewardStatus.Approved : RewardStatus.Rejected; r.DecidedBy = me; r.DecidedAt = clock.UtcNow; r.DecisionNote = req.Note?.Trim();
        if (req.Approve && r.Value is > 0)
            db.RewardLedger.Add(new RewardLedgerEntry { AgentId = r.AgentId, RewardId = r.Id, Type = LedgerEntryType.Charge, Amount = r.Value.Value,
                Reference = r.Title, EffectiveFrom = await SettlementDateAsync(ct), PostedBy = me, PostedAt = clock.UtcNow });
        if (req.Approve) notifications.Notify(r.AgentId, "reward", "You have been recognised", r.Title, "/more/rewards");
        // A shop request that is refused gives the points and the stock back, and tells the agent why.
        if (!req.Approve && r.SourceKey?.StartsWith("shop:") == true)
        {
            var spent = await db.PointEntries.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == r.AgentId && p.SourceKey == "spend:" + r.Id, ct);
            if (spent is not null)
                db.PointEntries.Add(new PointEntry { UserId = r.AgentId, Kind = PointKind.Refund, Points = -spent.Points, Reason = r.Title, SourceKey = "refund:" + r.Id, ByUserId = me, At = clock.UtcNow });
            var item = Guid.TryParse(r.SourceKey["shop:".Length..], out var sid) ? await db.ShopItems.FirstOrDefaultAsync(i => i.Id == sid, ct) : null;
            if (item?.Stock is not null) item.Stock++;
            notifications.Notify(r.AgentId, "reward", $"{r.Title}: not approved", $"{req.Note!.Trim()} Your points are back in your balance.", "/more/rewards");
        }
        audit.Record(req.Approve ? "reward.approved" : "reward.rejected", "reward", r.Id, req.Note);
        await db.SaveChangesAsync(ct);
        return ToDto(r, agent.FullName);
    }

    public async Task<RewardDto> FulfilAsync(Guid id, FulfilRewardRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var r = await db.Rewards.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Reward");
        var agent = await access.RequireAgentAsync(me, Permissions.RewardsApprove, r.AgentId, ct);
        if (r.Status != RewardStatus.Approved) throw AppException.Conflict("reward.not_approved", "Only approved rewards can be fulfilled.");
        if (string.IsNullOrWhiteSpace(req.Note)) throw AppException.Validation("reward.note", "Record how it was given (e.g. presented at the event on 8 Jan).");
        r.Status = RewardStatus.Fulfilled; r.FulfilledAt = clock.UtcNow; r.FulfilmentNote = req.Note.Trim();
        notifications.Notify(r.AgentId, "reward", $"{r.Title}: given", r.FulfilmentNote, "/more/rewards");
        audit.Record("reward.fulfilled", "reward", r.Id, req.Note);
        await db.SaveChangesAsync(ct);
        return ToDto(r, agent.FullName);
    }

    public async Task<List<RewardLedgerRow>> LedgerAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var perm = await access.HasPermissionAsync(me, Permissions.RewardsApprove, ct) ? Permissions.RewardsApprove : Permissions.AuditorRead;
        var agents = await access.VisibleAgentsAsync(me, perm, ct);
        var rows = await db.RewardLedger.AsNoTracking().Where(l => agents.Any(a => a.Id == l.AgentId))
            .Join(db.Users, l => l.AgentId, u => u.Id, (l, u) => new { l, u.FullName }).OrderByDescending(x => x.l.PostedAt).Take(1000).ToListAsync(ct);
        return rows.Select(x => new RewardLedgerRow(x.l.Id, x.l.AgentId, x.FullName, x.l.RewardId, x.l.Type, x.l.Amount, x.l.Reference, x.l.EffectiveFrom, x.l.PostedAt)).ToList();
    }

    private async Task<DateOnly> SettlementDateAsync(CancellationToken ct) =>
        DateOnly.TryParse(await settings.GetAsync("accountability.settlement_date", ct), out var d) ? d : new DateOnly(2028, 1, 1);

    private static RewardDto ToDto(Reward r, string name) => new(r.Id, r.AgentId, name, r.Kind, r.Title, r.Description, r.Value, r.Evidence, r.SourceKey,
        r.Status, r.ProposedAt, r.DecidedAt, r.DecisionNote, r.FulfilledAt);
}

// ---------- Achievements ----------

public record AchievementDto(Guid Id, string Code, string Name, string Description, RewardKind Kind, AchievementCriterion Criterion, decimal Threshold,
    string Icon, bool ProposeReward, bool IsActive, int SortOrder);
public record SaveAchievementRequest(string Code, string Name, string Description, RewardKind Kind, AchievementCriterion Criterion, decimal Threshold,
    string? Icon, bool ProposeReward, bool IsActive, int SortOrder);
public record MyAchievement(Guid Id, string Code, string Name, string Description, string Icon, RewardKind Kind, decimal Threshold, decimal Current,
    int Percent, DateTimeOffset? EarnedAt, string? Evidence);

/// <summary>Configurable badges earned from recorded evidence only (reports, verified business, lessons, attendance).</summary>
public class AchievementService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit,
    NotificationService notifications, DailyService daily, RewardService rewards)
{
    public async Task<List<AchievementDto>> ListAsync(CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.CompetitionsManage, ct);
        return (await db.Achievements.AsNoTracking().OrderBy(a => a.SortOrder).ToListAsync(ct)).Select(ToDto).ToList();
    }

    public async Task<AchievementDto> SaveAsync(Guid? id, SaveAchievementRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.CompetitionsManage, ct);
        if (string.IsNullOrWhiteSpace(req.Code) || string.IsNullOrWhiteSpace(req.Name)) throw AppException.Validation("achievement.name", "Give a code and a name.");
        if (req.Threshold <= 0) throw AppException.Validation("achievement.threshold", "The threshold must be above zero.");
        var code = req.Code.Trim().ToLowerInvariant();
        if (await db.Achievements.AnyAsync(a => a.Code == code && a.Id != id, ct)) throw AppException.Conflict("achievement.code", "That code is in use.");
        Achievement a;
        if (id is { } aid) a = await db.Achievements.FirstOrDefaultAsync(x => x.Id == aid, ct) ?? throw AppException.NotFound("Achievement");
        else { a = new Achievement(); db.Achievements.Add(a); }
        a.Code = code; a.Name = req.Name.Trim(); a.Description = req.Description?.Trim() ?? ""; a.Kind = req.Kind; a.Criterion = req.Criterion;
        a.Threshold = req.Threshold; a.Icon = string.IsNullOrWhiteSpace(req.Icon) ? "trophy" : req.Icon.Trim(); a.ProposeReward = req.ProposeReward;
        a.IsActive = req.IsActive; a.SortOrder = req.SortOrder;
        audit.Record(id is null ? "achievement.created" : "achievement.updated", "achievement", a.Id, after: ToDto(a));
        await db.SaveChangesAsync(ct);
        return ToDto(a);
    }

    public async Task<List<MyAchievement>> MineAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var e = await db.Enrolments.Include(x => x.Cohort).FirstOrDefaultAsync(x => x.UserId == me && x.Status == EnrolmentStatus.Active, ct);
        var defs = await db.Achievements.AsNoTracking().Where(a => a.IsActive).OrderBy(a => a.SortOrder).ToListAsync(ct);
        var earned = await db.AgentAchievements.AsNoTracking().Where(x => x.UserId == me).ToDictionaryAsync(x => x.AchievementId, ct);
        var measures = e is null ? new Dictionary<AchievementCriterion, decimal>() : await MeasureAsync(e, ct);
        return defs.Select(d =>
        {
            var cur = measures.GetValueOrDefault(d.Criterion);
            var got = earned.GetValueOrDefault(d.Id);
            return new MyAchievement(d.Id, d.Code, d.Name, d.Description, d.Icon, d.Kind, d.Threshold, cur,
                got is not null ? 100 : (int)Math.Clamp(Math.Floor(cur / d.Threshold * 100), 0, 99), got?.EarnedAt, got?.Evidence);
        }).ToList();
    }

    /// <summary>Current value of every criterion for one agent, from recorded data only.</summary>
    public async Task<Dictionary<AchievementCriterion, decimal>> MeasureAsync(Enrolment e, CancellationToken ct)
    {
        var d = await daily.DisciplineAsync(e, ct);
        var verified = await db.BusinessEntries.AsNoTracking().Where(b => b.EnrolmentId == e.Id && b.Status == VerificationStatus.Verified)
            .GroupBy(_ => 1).Select(g => new { Count = g.Count(), Premium = g.Sum(b => b.FirstYearPremium) }).FirstOrDefaultAsync(ct);
        var lessons = await db.LessonProgress.CountAsync(p => p.UserId == e.UserId, ct);
        var attended = await db.EventAttendances.CountAsync(a => a.UserId == e.UserId, ct)
                       + await db.WebinarRegistrations.CountAsync(r => r.UserId == e.UserId && r.Attended, ct);
        var submitted = await db.AssessmentAttempts.AnyAsync(a => a.UserId == e.UserId && a.Status == AttemptStatus.Submitted, ct);
        return new Dictionary<AchievementCriterion, decimal>
        {
            [AchievementCriterion.ReportingStreak] = d.Streak,
            [AchievementCriterion.DisciplineAtLeast] = d.Score ?? 0,
            [AchievementCriterion.LessonsCompleted] = lessons,
            [AchievementCriterion.VerifiedPolicies] = verified?.Count ?? 0,
            [AchievementCriterion.VerifiedPremium] = verified?.Premium ?? 0,
            [AchievementCriterion.WebinarsAttended] = attended,
            [AchievementCriterion.AssessmentSubmitted] = submitted ? 1 : 0,
            [AchievementCriterion.ImprovementPoints] = d.Trend ?? 0,
        };
    }

    /// <summary>Awards every badge whose threshold is met. Safe to run repeatedly: one award per agent per badge.</summary>
    public async Task<int> EvaluateAsync(Enrolment e, Guid systemActor, CancellationToken ct = default)
    {
        var defs = await db.Achievements.AsNoTracking().Where(a => a.IsActive).ToListAsync(ct);
        if (defs.Count == 0) return 0;
        var have = (await db.AgentAchievements.Where(x => x.UserId == e.UserId).Select(x => x.AchievementId).ToListAsync(ct)).ToHashSet();
        var todo = defs.Where(d => !have.Contains(d.Id)).ToList();
        if (todo.Count == 0) return 0;
        var m = await MeasureAsync(e, ct);
        var n = 0;
        foreach (var d in todo.Where(d => m.GetValueOrDefault(d.Criterion) >= d.Threshold))
        {
            var evidence = $"{d.Criterion}: {m[d.Criterion]:0.##} (needed {d.Threshold:0.##})";
            db.AgentAchievements.Add(new AgentAchievement { UserId = e.UserId, AchievementId = d.Id, EarnedAt = clock.UtcNow, Evidence = evidence });
            notifications.Notify(e.UserId, "achievement", "Achievement unlocked: " + d.Name, d.Description, "/more/achievements", "achievement:" + d.Code);
            if (d.ProposeReward) rewards.Propose(e.UserId, d.Kind, d.Name, d.Description, null, evidence, "achievement:" + d.Code, systemActor);
            n++;
        }
        if (n > 0) await db.SaveChangesAsync(ct);
        return n;
    }

    public async Task<int> EvaluateAllAsync(Guid systemActor, CancellationToken ct = default)
    {
        var enrols = await db.Enrolments.Include(x => x.Cohort).Where(x => x.Status == EnrolmentStatus.Active).ToListAsync(ct);
        var total = 0;
        foreach (var e in enrols) total += await EvaluateAsync(e, systemActor, ct);
        return total;
    }

    public async Task<int> EvaluateNowAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.CompetitionsManage, ct);
        return await EvaluateAllAsync(me, ct);
    }

    private static AchievementDto ToDto(Achievement a) => new(a.Id, a.Code, a.Name, a.Description, a.Kind, a.Criterion, a.Threshold, a.Icon, a.ProposeReward, a.IsActive, a.SortOrder);
}
