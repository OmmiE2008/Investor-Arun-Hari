using System.Text;
using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Assessment;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Application.Daily;
using Sureshot.Application.Goals;
using Sureshot.Application.Platform;
using Sureshot.Application.Programme;
using Sureshot.Domain.Assessment;
using Sureshot.Domain.Daily;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Learning;
using Sureshot.Domain.Performance;
using Sureshot.Domain.Programme;

namespace Sureshot.Application.Performance;

// ---------- Business reporting and verification ----------

public record BusinessDto(Guid Id, Guid AgentId, string AgentName, DateOnly Date, string PolicyNumber, string CustomerInitials, string PlanName,
    decimal FirstYearPremium, decimal? SumAssured, VerificationStatus Status, DateTimeOffset ReportedAt, string? Note);
public record ReportBusinessRequest(DateOnly Date, string PolicyNumber, string CustomerInitials, string PlanName, decimal FirstYearPremium, decimal? SumAssured);
public record VerifyRequest(bool Verify, string? Note);
/// <summary>
/// Progress toward MDRT. The target comes from the MDRT criterion for the year when one exists (CriterionVerified says whether it was
/// checked against the official source), otherwise from the mdrt.target_premium setting. Run rate and projection use verified premium only.
/// </summary>
public record MdrtProgress(decimal Target, bool TargetSet, decimal Verified, decimal Pending, int VerifiedPolicies, int Percent, decimal GoalPremium, int GoalPercent,
    bool CriterionVerified = false, int? CriterionYear = null, string? CriterionSource = null, decimal Gap = 0, decimal RunRatePerMonth = 0, decimal ProjectedYearEnd = 0);

public class BusinessService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit,
    EnrolmentLookup enrolments, SettingsService settings, NotificationService notifications)
{
    public async Task<BusinessDto> ReportAsync(ReportBusinessRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var e = await enrolments.RequireActiveAsync(me, ct);
        var policy = (req.PolicyNumber ?? "").Trim().ToUpperInvariant();
        if (policy.Length is < 5 or > 20 || !policy.All(char.IsLetterOrDigit)) throw AppException.Validation("business.policy", "Enter the policy number (letters and digits only).");
        if (req.FirstYearPremium <= 0 || req.FirstYearPremium > 100_000_000) throw AppException.Validation("business.premium", "Enter the first-year premium.");
        if (req.Date > enrolments.Today(e.Cohort!)) throw AppException.Validation("business.date", "The date cannot be in the future.");
        var initials = new string((req.CustomerInitials ?? "").Where(char.IsLetter).Take(4).ToArray()).ToUpperInvariant();
        if (initials.Length == 0) throw AppException.Validation("business.initials", "Enter the customer's initials only (not the full name).");
        if (await db.BusinessEntries.AnyAsync(b => b.PolicyNumber == policy && b.Status != VerificationStatus.Rejected, ct))
            throw AppException.Conflict("business.duplicate", "This policy number has already been reported.");
        var b = new BusinessEntry
        {
            EnrolmentId = e.Id, Date = req.Date, PolicyNumber = policy, CustomerInitials = initials, PlanName = (req.PlanName ?? "").Trim(),
            FirstYearPremium = req.FirstYearPremium, SumAssured = req.SumAssured, ReportedAt = clock.UtcNow,
        };
        db.BusinessEntries.Add(b);
        audit.Record("business.reported", "business_entry", b.Id, after: new { policy, req.FirstYearPremium });
        await db.SaveChangesAsync(ct);
        return ToDto(b, me, "");
    }

    public async Task<List<BusinessDto>> MineAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var e = await enrolments.RequireActiveAsync(me, ct);
        return (await db.BusinessEntries.AsNoTracking().Where(b => b.EnrolmentId == e.Id).OrderByDescending(b => b.Date).ToListAsync(ct)).Select(b => ToDto(b, me, "")).ToList();
    }

    public async Task<MdrtProgress> ProgressAsync(Enrolment e, CancellationToken ct)
    {
        var rows = await db.BusinessEntries.AsNoTracking().Where(b => b.EnrolmentId == e.Id && b.Status != VerificationStatus.Rejected).ToListAsync(ct);
        var year = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime).Year;
        var criterion = await db.MdrtCriteria.AsNoTracking().Where(c => c.Basis == Domain.Intelligence.MdrtBasis.FirstYearPremium && (c.Year == year || c.Year == year + 1))
            .OrderByDescending(c => c.Verified).ThenBy(c => c.Year).FirstOrDefaultAsync(ct);
        var target = criterion?.Threshold ?? (decimal.TryParse(await settings.GetAsync("mdrt.target_premium", ct), out var t) ? t : 0);
        var verified = rows.Where(b => b.Status == VerificationStatus.Verified).Sum(b => b.FirstYearPremium);
        var pending = rows.Where(b => b.Status == VerificationStatus.Pending).Sum(b => b.FirstYearPremium);
        var goal = await db.GoalCurrents.AsNoTracking().Where(c => c.EnrolmentId == e.Id).Join(db.GoalVersions, c => c.GoalVersionId, v => v.Id, (c, v) => v.Values)
            .FirstOrDefaultAsync(ct);
        var goalPremium = goal?.GetValueOrDefault("annual_fyp") ?? 0;
        var cohort = e.Cohort ?? await db.Cohorts.AsNoTracking().FirstAsync(c => c.Id == e.CohortId, ct);
        var elapsedDays = cohort.Day1Date is { } d1 ? Math.Max(1, DateOnly.FromDateTime(clock.UtcNow.UtcDateTime).DayNumber - d1.DayNumber + 1) : 0;
        var perMonth = elapsedDays > 0 ? Math.Round(verified / elapsedDays * 30.4m, 0) : 0;
        var projected = elapsedDays > 0 ? Math.Round(verified / elapsedDays * cohort.ProgrammeLengthDays, 0) : 0;
        return new MdrtProgress(target, target > 0, verified, pending, rows.Count(b => b.Status == VerificationStatus.Verified),
            target > 0 ? (int)Math.Min(100, Math.Round(100 * verified / target)) : 0, goalPremium,
            goalPremium > 0 ? (int)Math.Min(100, Math.Round(100 * verified / goalPremium)) : 0,
            criterion?.Verified ?? false, criterion?.Year, criterion?.Source, Math.Max(0, target - verified), perMonth, projected);
    }

    public async Task<List<BusinessDto>> QueueAsync(VerificationStatus? status, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.BusinessVerify, ct);
        var agents = await access.VisibleAgentsAsync(me, Permissions.BusinessVerify, ct);
        var rows = await db.BusinessEntries.AsNoTracking().Where(b => b.Status == (status ?? VerificationStatus.Pending))
            .Join(db.Enrolments, b => b.EnrolmentId, e => e.Id, (b, e) => new { b, e.UserId })
            .Where(x => agents.Any(a => a.Id == x.UserId))
            .Join(db.Users, x => x.UserId, u => u.Id, (x, u) => new { x.b, x.UserId, u.FullName })
            .OrderBy(x => x.b.ReportedAt).Take(500).ToListAsync(ct);
        return rows.Select(x => ToDto(x.b, x.UserId, x.FullName)).ToList();
    }

    public async Task<BusinessDto> VerifyAsync(Guid id, VerifyRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var b = await db.BusinessEntries.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Entry");
        var e = await db.Enrolments.AsNoTracking().FirstAsync(x => x.Id == b.EnrolmentId, ct);
        var agent = await access.RequireAgentAsync(me, Permissions.BusinessVerify, e.UserId, ct);
        if (b.Status != VerificationStatus.Pending) throw AppException.Conflict("business.decided", "Already decided.");
        if (!req.Verify && string.IsNullOrWhiteSpace(req.Note)) throw AppException.Validation("reason.required", "Give a reason so the agent can correct it.");
        b.Status = req.Verify ? VerificationStatus.Verified : VerificationStatus.Rejected;
        b.VerifiedBy = me; b.VerifiedAt = clock.UtcNow; b.Note = req.Note?.Trim();
        notifications.Notify(e.UserId, "business", req.Verify ? "Policy verified" : "Policy not verified",
            $"{b.PolicyNumber}: ₹{b.FirstYearPremium:N0}" + (req.Verify ? " counts towards your MDRT progress." : $". {req.Note}"), "/plan");
        audit.Record(req.Verify ? "business.verified" : "business.rejected", "business_entry", b.Id, req.Note);
        await db.SaveChangesAsync(ct);
        return ToDto(b, e.UserId, agent.FullName);
    }

    private static BusinessDto ToDto(BusinessEntry b, Guid agentId, string name) =>
        new(b.Id, agentId, name, b.Date, b.PolicyNumber, b.CustomerInitials, b.PlanName, b.FirstYearPremium, b.SumAssured, b.Status, b.ReportedAt, b.Note);
}

// ---------- Competitions ----------

public record CompetitionDto(Guid Id, Guid? CohortId, string Name, string Description, CompetitionMetric Metric, string? ActivityCode, DateOnly StartDate, DateOnly EndDate,
    string? Prize, bool IsPublished, string State, CompetitionMode Mode = CompetitionMode.Individual, List<Guid>? GroupIds = null, decimal PointsPerUnit = 1,
    decimal? CapPerAgent = null, string TieBreak = "verified_then_name", string Rules = "", int RulesVersion = 1, string Period = "custom");
public record SaveCompetitionRequest(Guid? CohortId, string Name, string? Description, CompetitionMetric Metric, string? ActivityCode, DateOnly StartDate, DateOnly EndDate,
    string? Prize, bool IsPublished, CompetitionMode Mode = CompetitionMode.Individual, List<Guid>? GroupIds = null, decimal? PointsPerUnit = null,
    decimal? CapPerAgent = null, string? TieBreak = null, string? Rules = null, string? Period = null, string? ChangeReason = null);
public record LeaderRow(int Rank, Guid AgentId, string Name, string? City, decimal Value, bool Me, decimal Raw = 0, bool Disqualified = false, string? Adjustment = null);
public record GroupRow(int Rank, Guid GroupId, string Name, int Members, decimal Value, bool Mine);
public record Leaderboard(CompetitionDto Competition, List<LeaderRow> Top, LeaderRow? MyRow, List<GroupRow>? Groups = null, string? Explanation = null);
public record CorrectionRequest(Guid AgentId, decimal PointsAdjustment, bool Disqualified, string Reason);
public record SnapshotDto(Guid Id, string Label, DateTimeOffset PublishedAt, bool IsFinal, List<LeaderRow> Rows);
public record PublishSnapshotRequest(string? Label, bool IsFinal);

public class CompetitionService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit,
    EnrolmentLookup enrolments, DailyService daily, NotificationService notifications)
{
    public async Task<List<CompetitionDto>> ListForMeAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var e = await enrolments.RequireActiveAsync(me, ct);
        var today = enrolments.Today(e.Cohort!);
        var rows = await db.Competitions.AsNoTracking().Where(c => c.IsPublished && (c.CohortId == null || c.CohortId == e.CohortId)).OrderByDescending(c => c.EndDate).ToListAsync(ct);
        return rows.Select(c => ToDto(c, today)).OrderBy(c => c.State == "live" ? 0 : c.State == "upcoming" ? 1 : 2).ToList();
    }

    public async Task<List<CompetitionDto>> AdminListAsync(CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.CompetitionsManage, ct);
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        return (await db.Competitions.AsNoTracking().OrderByDescending(c => c.StartDate).ToListAsync(ct)).Select(c => ToDto(c, today)).ToList();
    }

    public async Task<CompetitionDto> SaveAsync(Guid? id, SaveCompetitionRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.CompetitionsManage, ct);
        if (string.IsNullOrWhiteSpace(req.Name)) throw AppException.Validation("competition.name", "Name the competition.");
        if (req.EndDate < req.StartDate) throw AppException.Validation("competition.dates", "The end date is before the start date.");
        if (req.Metric == CompetitionMetric.Activity && !DailyService.ActivityCodes.Contains(req.ActivityCode)) throw AppException.Validation("competition.activity", "Pick which activity counts.");
        if (req.PointsPerUnit is <= 0) throw AppException.Validation("competition.points", "Points per unit must be above zero.");
        if (req.CapPerAgent is <= 0) throw AppException.Validation("competition.cap", "The cap must be above zero.");
        if (req.TieBreak is not null && req.TieBreak is not ("verified_then_name" or "name")) throw AppException.Validation("competition.tiebreak", "Unknown tie-break.");
        if (req.Mode == CompetitionMode.Group && req.GroupIds is not { Count: >= 2 }) throw AppException.Validation("competition.groups", "A group competition needs at least two groups.");
        Competition c;
        if (id is { } cid) c = await db.Competitions.FirstOrDefaultAsync(x => x.Id == cid, ct) ?? throw AppException.NotFound("Competition");
        else { c = new Competition { CreatedAt = clock.UtcNow }; db.Competitions.Add(c); }
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var rulesChange = id is not null && (c.Metric != req.Metric || c.ActivityCode != req.ActivityCode || c.Mode != req.Mode
            || c.PointsPerUnit != (req.PointsPerUnit ?? c.PointsPerUnit) || c.CapPerAgent != req.CapPerAgent || c.TieBreak != (req.TieBreak ?? c.TieBreak)
            || !c.GroupIds.SequenceEqual(req.GroupIds ?? new()) || c.StartDate != req.StartDate);
        // Rules are published before the start and fixed after it, except by an audited correction with a reason (blueprint 12.3).
        if (rulesChange && c.IsPublished && today >= c.StartDate && string.IsNullOrWhiteSpace(req.ChangeReason))
            throw AppException.Conflict("competition.rules_locked", "This competition has started; changing its rules needs a reason, which is recorded.");
        var before = new { c.Metric, c.Mode, c.PointsPerUnit, c.CapPerAgent, c.TieBreak, c.RulesVersion };
        c.CohortId = req.CohortId; c.Name = req.Name.Trim(); c.Description = req.Description?.Trim() ?? ""; c.Metric = req.Metric; c.ActivityCode = req.ActivityCode;
        c.StartDate = req.StartDate; c.EndDate = req.EndDate; c.Prize = req.Prize?.Trim(); c.IsPublished = req.IsPublished;
        c.Mode = req.Mode; c.GroupIds = req.GroupIds ?? new(); c.PointsPerUnit = req.PointsPerUnit ?? c.PointsPerUnit; c.CapPerAgent = req.CapPerAgent;
        c.TieBreak = req.TieBreak ?? c.TieBreak; c.Rules = req.Rules?.Trim() ?? c.Rules; c.Period = req.Period ?? c.Period;
        if (rulesChange) c.RulesVersion++;
        audit.Record(id is null ? "competition.created" : rulesChange ? "competition.rules_changed" : "competition.updated", "competition", c.Id, req.ChangeReason,
            before: id is null ? null : before, after: new { c.Name, c.Metric, c.Mode, c.PointsPerUnit, c.CapPerAgent, c.TieBreak, c.RulesVersion, c.StartDate, c.EndDate });
        await db.SaveChangesAsync(ct);
        return ToDto(c, DateOnly.FromDateTime(clock.UtcNow.UtcDateTime));
    }

    /// <summary>Ranks agents in scope. Agents see their cohort; admins see the competition's cohort (or all in their scope).</summary>
    public async Task<Leaderboard> LeaderboardAsync(Guid id, bool asAdmin, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var c = await db.Competitions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Competition");
        IQueryable<Enrolment> enrols = db.Enrolments.Include(e => e.Cohort).Where(e => e.Status == EnrolmentStatus.Active);
        if (asAdmin)
        {
            await access.RequirePermissionAsync(me, Permissions.ReportsView, ct);
            var agents = await access.VisibleAgentsAsync(me, Permissions.ReportsView, ct);
            enrols = enrols.Where(e => agents.Any(a => a.Id == e.UserId));
        }
        else
        {
            var mine = await enrolments.RequireActiveAsync(me, ct);
            if (!c.IsPublished || (c.CohortId != null && c.CohortId != mine.CohortId)) throw AppException.NotFound("Competition");
            enrols = enrols.Where(e => e.CohortId == mine.CohortId);
        }
        if (c.CohortId is { } cid) enrols = enrols.Where(e => e.CohortId == cid);
        if (c.GroupIds.Count > 0) enrols = enrols.Where(e => db.GroupMembers.Any(m => c.GroupIds.Contains(m.GroupId) && m.UserId == e.UserId));
        var list = await enrols.AsNoTracking().ToListAsync(ct);
        var ids = list.Select(e => e.Id).ToList();
        var userIds = list.Select(e => e.UserId).ToList();
        var people = await db.Users.Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.FullName, City = u.AgentProfile != null ? u.AgentProfile.City : null }).ToDictionaryAsync(x => x.Id, ct);

        var values = new Dictionary<Guid, decimal>();
        switch (c.Metric)
        {
            case CompetitionMetric.VerifiedPremium or CompetitionMetric.VerifiedPolicies:
                var biz = await db.BusinessEntries.AsNoTracking().Where(b => ids.Contains(b.EnrolmentId) && b.Status == VerificationStatus.Verified && b.Date >= c.StartDate && b.Date <= c.EndDate)
                    .GroupBy(b => b.EnrolmentId).Select(g => new { g.Key, Premium = g.Sum(b => b.FirstYearPremium), Count = g.Count() }).ToListAsync(ct);
                foreach (var b in biz) values[b.Key] = c.Metric == CompetitionMetric.VerifiedPremium ? b.Premium : b.Count;
                break;
            case CompetitionMetric.Activity:
                var reps = await db.DailyReports.AsNoTracking().Where(r => ids.Contains(r.EnrolmentId) && r.Date >= c.StartDate && r.Date <= c.EndDate).ToListAsync(ct);
                foreach (var g in reps.GroupBy(r => r.EnrolmentId)) values[g.Key] = g.Sum(r => r.Values.GetValueOrDefault(c.ActivityCode!));
                break;
            default:
                foreach (var e in list)
                {
                    var d = await daily.DisciplineAsync(e, ct);
                    values[e.Id] = c.Metric == CompetitionMetric.ReportingStreak ? d.Streak : d.Score ?? 0;
                }
                break;
        }
        // Points = metric × points per unit, capped per agent, then audited corrections. Disqualified agents are listed last with no rank.
        var corrections = await db.CompetitionCorrections.AsNoTracking().Where(x => x.CompetitionId == c.Id).ToListAsync(ct);
        var verifiedAt = await db.BusinessEntries.AsNoTracking().Where(b => ids.Contains(b.EnrolmentId) && b.Status == VerificationStatus.Verified && b.VerifiedAt != null
                && b.Date >= c.StartDate && b.Date <= c.EndDate)
            .GroupBy(b => b.EnrolmentId).Select(g => new { g.Key, Last = g.Max(b => b.VerifiedAt) }).ToDictionaryAsync(x => x.Key, x => x.Last, ct);
        var scored = list.Select(e =>
        {
            var raw = values.GetValueOrDefault(e.Id);
            var pts = raw * c.PointsPerUnit;
            if (c.CapPerAgent is { } cap) pts = Math.Min(pts, cap);
            var mine = corrections.Where(x => x.AgentId == e.UserId).ToList();
            pts += mine.Sum(x => x.PointsAdjustment);
            var dq = mine.Any(x => x.Disqualified);
            var adj = mine.Count == 0 ? null : string.Join("; ", mine.Select(x => (x.Disqualified ? "disqualified: " : $"{x.PointsAdjustment:+0.##;-0.##} points: ") + x.Reason));
            return (e, raw, pts: Math.Round(pts, 2), dq, adj);
        }).ToList();
        var name = (Guid uid) => people.GetValueOrDefault(uid)?.FullName ?? "";
        var ordered = scored.Where(x => !x.dq).OrderByDescending(x => x.pts);
        ordered = c.TieBreak == "verified_then_name"
            ? ordered.ThenBy(x => verifiedAt.GetValueOrDefault(x.e.Id) ?? DateTimeOffset.MaxValue).ThenBy(x => name(x.e.UserId))
            : ordered.ThenBy(x => name(x.e.UserId));
        var ranked = ordered.ToList();
        var rows = new List<LeaderRow>();
        int rank = 0; decimal? last = null;
        for (var i = 0; i < ranked.Count; i++)
        {
            if (last != ranked[i].pts) { rank = i + 1; last = ranked[i].pts; }
            var p = people.GetValueOrDefault(ranked[i].e.UserId);
            rows.Add(new LeaderRow(rank, ranked[i].e.UserId, p?.FullName ?? "", p?.City, ranked[i].pts, ranked[i].e.UserId == me, ranked[i].raw, false, asAdmin || ranked[i].e.UserId == me ? ranked[i].adj : null));
        }
        foreach (var x in scored.Where(x => x.dq))
        {
            var p = people.GetValueOrDefault(x.e.UserId);
            if (asAdmin || x.e.UserId == me) rows.Add(new LeaderRow(0, x.e.UserId, p?.FullName ?? "", p?.City, 0, x.e.UserId == me, x.raw, true, x.adj));
        }
        List<GroupRow>? groupRows = null;
        if (c.Mode == CompetitionMode.Group)
        {
            var groups = await db.AgentGroups.AsNoTracking().Where(g => c.GroupIds.Contains(g.Id)).ToListAsync(ct);
            var members = await db.GroupMembers.AsNoTracking().Where(m => c.GroupIds.Contains(m.GroupId)).ToListAsync(ct);
            var byUser = scored.Where(x => !x.dq).ToDictionary(x => x.e.UserId, x => x.pts);
            // Average per member so a bigger group does not win by size alone.
            var g2 = groups.Select(g =>
            {
                var ms = members.Where(m => m.GroupId == g.Id && byUser.ContainsKey(m.UserId)).Select(m => byUser[m.UserId]).ToList();
                return (g, n: ms.Count, v: ms.Count == 0 ? 0 : Math.Round(ms.Average(), 2), mine: members.Any(m => m.GroupId == g.Id && m.UserId == me));
            }).OrderByDescending(x => x.v).ThenBy(x => x.g.Name).ToList();
            groupRows = new();
            int gr = 0; decimal? gl = null;
            for (var i = 0; i < g2.Count; i++)
            {
                if (gl != g2[i].v) { gr = i + 1; gl = g2[i].v; }
                groupRows.Add(new GroupRow(gr, g2[i].g.Id, g2[i].g.Name, g2[i].n, g2[i].v, g2[i].mine));
            }
        }
        var explanation = $"{MetricLabel(c)} × {c.PointsPerUnit:0.##} point{(c.PointsPerUnit == 1 ? "" : "s")}" +
            (c.CapPerAgent is { } capv ? $", capped at {capv:0.##} per agent" : "") +
            (c.TieBreak == "verified_then_name" ? ". Ties go to whoever reached the score first (earliest verification)." : ". Ties are shown in name order.") +
            (c.Mode == CompetitionMode.Group ? " Groups are ranked by the average of their members." : "");
        return new Leaderboard(ToDto(c, DateOnly.FromDateTime(clock.UtcNow.UtcDateTime)), rows.Take(asAdmin ? 500 : 20).ToList(), rows.FirstOrDefault(r => r.Me), groupRows, explanation);
    }

    private static string MetricLabel(Competition c) => c.Metric switch
    {
        CompetitionMetric.VerifiedPremium => "Verified first-year premium (₹)",
        CompetitionMetric.VerifiedPolicies => "Verified policies",
        CompetitionMetric.ReportingStreak => "Reporting streak (days)",
        CompetitionMetric.DisciplineScore => "Discipline score",
        _ => $"Reported {c.ActivityCode}",
    };

    /// <summary>Adds points, removes points or disqualifies one agent, with a reason that is audited and shown on the leaderboard.</summary>
    public async Task<Leaderboard> CorrectAsync(Guid id, CorrectionRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequireAgentAsync(me, Permissions.CompetitionsManage, req.AgentId, ct);
        _ = await db.Competitions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Competition");
        if (string.IsNullOrWhiteSpace(req.Reason) || req.Reason.Trim().Length < 10) throw AppException.Validation("reason.required", "Explain the correction; the agent will see it.");
        if (req.PointsAdjustment == 0 && !req.Disqualified) throw AppException.Validation("correction.empty", "Nothing to correct.");
        var corr = new CompetitionCorrection { CompetitionId = id, AgentId = req.AgentId, PointsAdjustment = req.PointsAdjustment, Disqualified = req.Disqualified,
            Reason = req.Reason.Trim(), By = me, At = clock.UtcNow };
        db.CompetitionCorrections.Add(corr);
        audit.Record(req.Disqualified ? "competition.disqualified" : "competition.score_corrected", "competition", id, req.Reason, after: new { req.AgentId, req.PointsAdjustment, req.Disqualified });
        await db.SaveChangesAsync(ct);
        return await LeaderboardAsync(id, true, ct);
    }

    /// <summary>Freezes the current standings. Later corrections never rewrite a published snapshot.</summary>
    public async Task<SnapshotDto> PublishSnapshotAsync(Guid id, PublishSnapshotRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.CompetitionsManage, ct);
        var board = await LeaderboardAsync(id, true, ct);
        var label = string.IsNullOrWhiteSpace(req.Label) ? $"Standings {clock.UtcNow:dd MMM yyyy}" : req.Label.Trim();
        var rows = board.Top.Where(r => !r.Disqualified).Select(r => r with { Me = false, Adjustment = null }).ToList();
        var snap = new LeaderboardSnapshot { CompetitionId = id, Label = label, PublishedAt = clock.UtcNow, PublishedBy = me, IsFinal = req.IsFinal,
            RowsJson = System.Text.Json.JsonSerializer.Serialize(rows) };
        db.LeaderboardSnapshots.Add(snap);
        audit.Record("competition.snapshot_published", "competition", id, after: new { label, req.IsFinal, rows = rows.Count });
        if (req.IsFinal)
            foreach (var w in rows.Where(r => r.Rank == 1))
                notifications.Notify(w.AgentId, "competition", "You won: " + board.Competition.Name, label, "/more/competitions");
        await db.SaveChangesAsync(ct);
        return new SnapshotDto(snap.Id, snap.Label, snap.PublishedAt, snap.IsFinal, rows);
    }

    public async Task<List<SnapshotDto>> SnapshotsAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var c = await db.Competitions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Competition");
        if (!await access.HasPermissionAsync(me, Permissions.CompetitionsManage, ct))
        {
            var mine = await enrolments.RequireActiveAsync(me, ct);
            if (!c.IsPublished || (c.CohortId != null && c.CohortId != mine.CohortId)) throw AppException.NotFound("Competition");
        }
        var snaps = await db.LeaderboardSnapshots.AsNoTracking().Where(s => s.CompetitionId == id).OrderByDescending(s => s.PublishedAt).ToListAsync(ct);
        return snaps.Select(s => new SnapshotDto(s.Id, s.Label, s.PublishedAt, s.IsFinal,
            (System.Text.Json.JsonSerializer.Deserialize<List<LeaderRow>>(s.RowsJson) ?? new()).Select(r => r with { Me = r.AgentId == me }).ToList())).ToList();
    }

    private static CompetitionDto ToDto(Competition c, DateOnly today) =>
        new(c.Id, c.CohortId, c.Name, c.Description, c.Metric, c.ActivityCode, c.StartDate, c.EndDate, c.Prize, c.IsPublished,
            today < c.StartDate ? "upcoming" : today > c.EndDate ? "ended" : "live", c.Mode, c.GroupIds, c.PointsPerUnit, c.CapPerAgent, c.TieBreak, c.Rules, c.RulesVersion, c.Period);
}

// ---------- Accountability ----------

public record NoticeDto(Guid Id, Guid AgentId, string AgentName, string Kind, string Reason, DateTimeOffset IssuedAt, NoticeStatus Status, string? AppealText, string? Decision);
public record IssueNoticeRequest(Guid AgentId, string Kind, string Reason);
public record AppealRequest(string Text);
public record DecideAppealRequest(bool Uphold, string Decision);

public class NoticeService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit, NotificationService notifications)
{
    public async Task<NoticeDto> IssueAsync(IssueNoticeRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var agent = await access.RequireAgentAsync(me, Permissions.NoticesManage, req.AgentId, ct);
        if (string.IsNullOrWhiteSpace(req.Reason) || req.Reason.Trim().Length < 10) throw AppException.Validation("notice.reason", "Describe the reason clearly.");
        var n = new Notice { AgentId = agent.Id, Kind = string.IsNullOrWhiteSpace(req.Kind) ? "Reminder" : req.Kind.Trim(), Reason = req.Reason.Trim(), IssuedBy = me, IssuedAt = clock.UtcNow };
        db.Notices.Add(n);
        notifications.Notify(agent.Id, "notice", $"{n.Kind} from the programme team", n.Reason, "/more/notices");
        audit.Record("notice.issued", "notice", n.Id, n.Reason, after: new { n.Kind, agent = agent.Id });
        await db.SaveChangesAsync(ct);
        return ToDto(n, agent.FullName);
    }

    public async Task<List<NoticeDto>> MineAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var name = await db.Users.Where(u => u.Id == me).Select(u => u.FullName).FirstAsync(ct);
        return (await db.Notices.AsNoTracking().Where(n => n.AgentId == me).OrderByDescending(n => n.IssuedAt).ToListAsync(ct)).Select(n => ToDto(n, name)).ToList();
    }

    public async Task<NoticeDto> RespondAsync(Guid id, string? appeal, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var n = await db.Notices.FirstOrDefaultAsync(x => x.Id == id && x.AgentId == me, ct) ?? throw AppException.NotFound("Notice");
        if (n.Status != NoticeStatus.Open) throw AppException.Conflict("notice.closed", "You have already responded.");
        if (appeal is null) n.Status = NoticeStatus.Acknowledged;
        else
        {
            if (appeal.Trim().Length < 10) throw AppException.Validation("appeal.text", "Explain your appeal in a sentence or two.");
            n.Status = NoticeStatus.Appealed; n.AppealText = appeal.Trim(); n.AppealedAt = clock.UtcNow;
            notifications.Notify(n.IssuedBy, "appeal", "An agent appealed a notice", appeal.Trim(), "/admin/notices");
        }
        audit.Record(appeal is null ? "notice.acknowledged" : "notice.appealed", "notice", n.Id, appeal);
        await db.SaveChangesAsync(ct);
        return ToDto(n, "");
    }

    public async Task<List<NoticeDto>> ListAsync(NoticeStatus? status, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.NoticesManage, ct);
        var agents = await access.VisibleAgentsAsync(me, Permissions.NoticesManage, ct);
        var rows = await db.Notices.AsNoTracking().Where(n => status == null || n.Status == status).Where(n => agents.Any(a => a.Id == n.AgentId))
            .Join(db.Users, n => n.AgentId, u => u.Id, (n, u) => new { n, u.FullName }).OrderByDescending(x => x.n.IssuedAt).Take(300).ToListAsync(ct);
        return rows.Select(x => ToDto(x.n, x.FullName)).ToList();
    }

    /// <summary>An appeal is decided by someone other than the person who issued the notice.</summary>
    public async Task<NoticeDto> DecideAsync(Guid id, DecideAppealRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var n = await db.Notices.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Notice");
        var agent = await access.RequireAgentAsync(me, Permissions.NoticesManage, n.AgentId, ct);
        if (n.Status != NoticeStatus.Appealed) throw AppException.Conflict("notice.not_appealed", "There is no appeal to decide.");
        if (n.IssuedBy == me) throw AppException.Forbidden("appeal.self_decision", "Someone other than the issuer must decide the appeal.");
        if (string.IsNullOrWhiteSpace(req.Decision)) throw AppException.Validation("reason.required", "Explain the decision.");
        n.Status = req.Uphold ? NoticeStatus.Upheld : NoticeStatus.Withdrawn; n.DecidedBy = me; n.Decision = req.Decision.Trim();
        notifications.Notify(n.AgentId, "notice", req.Uphold ? "Appeal not accepted" : "Notice withdrawn", n.Decision, "/more/notices");
        audit.Record(req.Uphold ? "notice.upheld" : "notice.withdrawn", "notice", n.Id, req.Decision);
        await db.SaveChangesAsync(ct);
        return ToDto(n, agent.FullName);
    }

    private static NoticeDto ToDto(Notice n, string name) => new(n.Id, n.AgentId, name, n.Kind, n.Reason, n.IssuedAt, n.Status, n.AppealText, n.Decision);
}

// ---------- Home (agent) and Agent 360 (admin) ----------

public record NextAction(string Key, string Link);
public record TodayView(int? ProgrammeDay, int TotalDays, DateOnly Today, DateOnly? Day1, NextAction? Primary, string ReportState, DateTimeOffset? Deadline,
    Dictionary<string, decimal> Today_Values, Dictionary<string, decimal> Targets, Discipline? Discipline, MdrtProgress? Progress,
    List<EventDto> Events, int Unread, string AssessmentState, bool GoalsLocked, List<string> Features, PerformanceView? Performance = null);

public class HomeService(IAppDbContext db, ICurrentUser current, IClock clock, EnrolmentLookup enrolments, PlatformService platform,
    DailyService daily, BusinessService business, PerformanceScoreService performance)
{
    /// <summary>Everything the home screen needs in one call, with a single next action so the agent never has to look for what to do.</summary>
    public async Task<TodayView> TodayAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var e = await enrolments.RequireActiveAsync(me, ct);
        var c = e.Cohort!;
        var today = enrolments.Today(c);
        var features = await db.FeatureFlags.AsNoTracking().Where(f => f.IsEnabled).Select(f => f.Key).ToListAsync(ct);
        bool On(string k) => features.Contains(k);

        var assessmentState = "off";
        if (On("assessment"))
        {
            var assigned = await db.AssessmentAssignments.AnyAsync(a => a.CohortId == c.Id, ct);
            var attempt = await db.AssessmentAttempts.Where(a => a.UserId == me && a.Status != AttemptStatus.Superseded).Select(a => (AttemptStatus?)a.Status).FirstOrDefaultAsync(ct);
            assessmentState = !assigned ? "not_assigned" : attempt is null ? "not_started" : attempt == AttemptStatus.Submitted ? "done" : "in_progress";
        }
        var goalsLocked = await db.GoalCurrents.AnyAsync(g => g.EnrolmentId == e.Id, ct);
        var day = EnrolmentLookup.DayNumber(c, today);

        string reportState = "none";
        DateTimeOffset? deadline = null;
        var values = new Dictionary<string, decimal>();
        Discipline? discipline = null;
        var targets = new Dictionary<string, decimal>();
        if (On("daily_execution") && day is not null)
        {
            var off = await daily.NonWorkingDaysAsync(e, c, ct);
            var report = await db.DailyReports.AsNoTracking().FirstOrDefaultAsync(r => r.EnrolmentId == e.Id && r.Date == today, ct);
            deadline = DailyService.Deadline(c, today);
            reportState = off.Contains(today) ? "off" : report is null ? "due" : "done";
            values = report?.Values ?? new();
            targets = await daily.DailyTargetsAsync(e.Id, ct);
            if (On("discipline")) discipline = await daily.DisciplineAsync(e, ct);
        }
        var events = On("daily_execution") ? await daily.EventsAsync(c.Id, me, today, today.AddDays(6), ct) : new();
        var unread = await db.Notifications.CountAsync(n => n.UserId == me && n.ReadAt == null, ct);
        var progress = On("business_verification") ? await business.ProgressAsync(e, ct) : null;

        NextAction? primary =
            assessmentState is "not_started" or "in_progress" ? new("assessment", "/assessment")
            : On("goals") && !goalsLocked && assessmentState is "done" or "off" or "not_assigned" ? new("goals", "/plan")
            : reportState == "due" ? new("report", "/home#report")
            : events.FirstOrDefault(x => x.Date == today && x.Kind == EventKind.Webinar && !x.Attended) is { } w ? new("webinar", $"/calendar?event={w.Id}")
            : On("academy") ? new("learn", "/learn") : null;

        var perf = day is not null ? await performance.ForAsync(e, discipline, progress, ct) : null;
        return new TodayView(day, c.ProgrammeLengthDays, today, c.Day1Date, primary, reportState, deadline, values, targets, discipline, progress, events, unread,
            assessmentState, goalsLocked, features, perf);
    }
}

public record Agent360(Guid AgentId, string Name, string? Mobile, string? Email, string Status, string? Cohort, int? ProgrammeDay, string? City, string? AgencyCode,
    ProfileDto? Skills, GoalVersionDto? Goal, Discipline? Discipline, MdrtProgress? Progress, List<ReportDto> RecentReports,
    int LessonsCompleted, int OpenQueries, List<NoticeDto> Notices, List<LeaveDto> Leave, DateTimeOffset? LastSignIn, PerformanceView? Performance = null);

public class Agent360Service(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit, DailyService daily, BusinessService business,
    PerformanceScoreService performance)
{
    public async Task<Agent360> GetAsync(Guid agentId, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var u = await access.RequireAgentAsync(me, Permissions.UsersView, agentId, ct);
        var profile = await db.AgentProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == agentId, ct);
        var e = await db.Enrolments.AsNoTracking().Include(x => x.Cohort).Where(x => x.UserId == agentId && x.Status == EnrolmentStatus.Active).FirstOrDefaultAsync(ct);
        var seeAssessment = await access.HasPermissionAsync(me, Permissions.AssessmentView, ct);
        var seeGoals = await access.HasPermissionAsync(me, Permissions.GoalsView, ct);
        var skills = seeAssessment
            ? await db.SkillProfiles.AsNoTracking().Where(p => p.UserId == agentId).OrderByDescending(p => p.GeneratedAt).Select(p => AssessmentService.ToDto(p)).FirstOrDefaultAsync(ct)
            : null;
        GoalVersionDto? goal = null; Discipline? discipline = null; MdrtProgress? progress = null;
        var reports = new List<ReportDto>(); var leave = new List<LeaveDto>();
        int? day = null;
        PerformanceView? perf = null;
        if (e is not null)
        {
            day = EnrolmentLookup.DayNumber(e.Cohort!, DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(e.Cohort!.TimeZone)).DateTime));
            if (seeGoals)
            {
                var v = await db.GoalCurrents.AsNoTracking().Where(c => c.EnrolmentId == e.Id).Join(db.GoalVersions, c => c.GoalVersionId, v => v.Id, (c, v) => v).FirstOrDefaultAsync(ct);
                goal = v is null ? null : GoalService.ToDto(v);
            }
            discipline = await daily.DisciplineAsync(e, ct);
            progress = await business.ProgressAsync(e, ct);
            perf = await performance.ForAsync(e, discipline, progress, ct);
            var rows = await db.DailyReports.AsNoTracking().Where(r => r.EnrolmentId == e.Id).OrderByDescending(r => r.Date).Take(14).ToListAsync(ct);
            reports = rows.Select(r => new ReportDto(r.Id, r.Date, r.ProgrammeDay, r.Values, r.Note, r.Status, r.SubmittedAt, false)).ToList();
            leave = (await db.LeaveRequests.AsNoTracking().Where(l => l.EnrolmentId == e.Id).OrderByDescending(l => l.From).Take(10).ToListAsync(ct))
                .Select(l => new LeaveDto(l.Id, agentId, u.FullName, l.From, l.To, l.Days, l.Reason, l.Status, l.RequestedAt, l.DecisionNote)).ToList();
        }
        var lessons = await db.LessonProgress.CountAsync(p => p.UserId == agentId, ct);
        var queries = await db.MentorQueries.CountAsync(q => q.AgentId == agentId && q.Status != QueryStatus.Closed, ct);
        var notices = (await db.Notices.AsNoTracking().Where(n => n.AgentId == agentId).OrderByDescending(n => n.IssuedAt).Take(10).ToListAsync(ct))
            .Select(n => new NoticeDto(n.Id, n.AgentId, u.FullName, n.Kind, n.Reason, n.IssuedAt, n.Status, n.AppealText, n.Decision)).ToList();
        var lastSignIn = await db.LoginEvents.Where(l => l.UserId == agentId && l.Succeeded).OrderByDescending(l => l.At).Select(l => (DateTimeOffset?)l.At).FirstOrDefaultAsync(ct);
        audit.Record("agent360.viewed", "user", agentId);
        await db.SaveChangesAsync(ct);
        return new Agent360(agentId, u.FullName, u.MobileE164, u.Email, u.Status.ToString(), e?.Cohort?.Name, day, profile?.City, profile?.AgencyCode,
            skills, goal, discipline, progress, reports, lessons, queries, notices, leave, lastSignIn, perf);
    }
}

// ---------- Reports ----------

public record ProgrammeSummary(int Agents, int ActiveToday, int ReportedToday, decimal ReportingRate, int AssessmentsDone, int GoalsLocked,
    decimal VerifiedPremium, int VerifiedPolicies, int PendingVerification, int OpenQueries, int PendingPosts, int PendingLeave, int AvgDiscipline,
    Dictionary<string, decimal> ActivityLast7Days, Dictionary<string, int>? Bands = null);
public record AgentReportRow(Guid AgentId, string Name, string? Cohort, string? City, int? Discipline, int Streak, int Missed, decimal VerifiedPremium,
    int VerifiedPolicies, decimal GoalPremium, int GoalPercent, string Assessment, bool GoalLocked, int Lessons, int? Score = null, string? Band = null);

public class ReportService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, EnrolmentLookup enrolments, DailyService daily, BusinessService business,
    PerformanceScoreService performance)
{
    private async Task<List<(Enrolment E, string Name, string? City)>> ScopeAsync(Guid? cohortId, CancellationToken ct)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.ReportsView, ct);
        var agents = await access.VisibleAgentsAsync(me, Permissions.ReportsView, ct);
        var rows = await db.Enrolments.AsNoTracking().Include(e => e.Cohort)
            .Where(e => e.Status == EnrolmentStatus.Active && (cohortId == null || e.CohortId == cohortId) && agents.Any(a => a.Id == e.UserId))
            .Join(db.Users, e => e.UserId, u => u.Id, (e, u) => new { e, u.FullName, City = u.AgentProfile != null ? u.AgentProfile.City : null })
            .OrderBy(x => x.FullName).ToListAsync(ct);
        return rows.Select(x => (x.e, x.FullName, x.City)).ToList();
    }

    public async Task<ProgrammeSummary> SummaryAsync(Guid? cohortId, CancellationToken ct = default)
    {
        var scope = await ScopeAsync(cohortId, ct);
        var ids = scope.Select(s => s.E.Id).ToList();
        var userIds = scope.Select(s => s.E.UserId).ToList();
        var todayByEnrol = scope.ToDictionary(s => s.E.Id, s => enrolments.Today(s.E.Cohort!));
        var since = todayByEnrol.Values.DefaultIfEmpty(DateOnly.FromDateTime(clock.UtcNow.UtcDateTime)).Min().AddDays(-6);
        var recent = await db.DailyReports.AsNoTracking().Where(r => ids.Contains(r.EnrolmentId) && r.Date >= since).ToListAsync(ct);
        var reportedToday = recent.Count(r => todayByEnrol.TryGetValue(r.EnrolmentId, out var t) && r.Date == t);
        var biz = await db.BusinessEntries.AsNoTracking().Where(b => ids.Contains(b.EnrolmentId)).ToListAsync(ct);
        var disciplines = new List<int>();
        var bands = new Dictionary<string, int> { ["green"] = 0, ["amber"] = 0, ["red"] = 0 };
        foreach (var s in scope)
        {
            var dsc = await daily.DisciplineAsync(s.E, ct);
            if (dsc.Score is { } sc) disciplines.Add(sc);
            if (await performance.ForAsync(s.E, dsc, await business.ProgressAsync(s.E, ct), ct) is { } pv) bands[pv.Band]++;
        }
        var activity = DailyService.ActivityCodes.ToDictionary(k => k, k => recent.Sum(r => r.Values.GetValueOrDefault(k)));
        var dayStart = clock.UtcNow.AddHours(-24);
        return new ProgrammeSummary(scope.Count,
            await db.LoginEvents.Where(l => userIds.Contains(l.UserId!.Value) && l.Succeeded && l.At >= dayStart).Select(l => l.UserId).Distinct().CountAsync(ct),
            reportedToday, scope.Count == 0 ? 0 : Math.Round(100m * reportedToday / scope.Count, 0),
            await db.AssessmentAttempts.CountAsync(a => userIds.Contains(a.UserId) && a.Status == AttemptStatus.Submitted, ct),
            await db.GoalCurrents.CountAsync(g => ids.Contains(g.EnrolmentId), ct),
            biz.Where(b => b.Status == VerificationStatus.Verified).Sum(b => b.FirstYearPremium), biz.Count(b => b.Status == VerificationStatus.Verified),
            biz.Count(b => b.Status == VerificationStatus.Pending),
            await db.MentorQueries.CountAsync(q => userIds.Contains(q.AgentId) && q.Status == QueryStatus.Open, ct),
            await db.Posts.CountAsync(p => userIds.Contains(p.AuthorId) && p.Status == PostStatus.Pending, ct),
            await db.LeaveRequests.CountAsync(l => ids.Contains(l.EnrolmentId) && l.Status == LeaveStatus.Pending, ct),
            disciplines.Count == 0 ? 0 : (int)Math.Round(disciplines.Average()), activity, bands);
    }

    public async Task<List<AgentReportRow>> AgentsAsync(Guid? cohortId, CancellationToken ct = default)
    {
        var scope = await ScopeAsync(cohortId, ct);
        var userIds = scope.Select(s => s.E.UserId).ToList();
        var submitted = await db.AssessmentAttempts.Where(a => userIds.Contains(a.UserId) && a.Status != AttemptStatus.Superseded)
            .Select(a => new { a.UserId, a.Status }).ToListAsync(ct);
        var lessons = await db.LessonProgress.Where(p => userIds.Contains(p.UserId)).GroupBy(p => p.UserId).Select(g => new { g.Key, n = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.n, ct);
        var rows = new List<AgentReportRow>();
        foreach (var (e, name, city) in scope)
        {
            var d = await daily.DisciplineAsync(e, ct);
            var p = await business.ProgressAsync(e, ct);
            var a = submitted.FirstOrDefault(x => x.UserId == e.UserId);
            var perf = await performance.ForAsync(e, d, p, ct);
            rows.Add(new AgentReportRow(e.UserId, name, e.Cohort?.Name, city, d.Score, d.Streak, d.Missed, p.Verified, p.VerifiedPolicies, p.GoalPremium, p.GoalPercent,
                a is null ? "not_started" : a.Status == AttemptStatus.Submitted ? "done" : "in_progress",
                await db.GoalCurrents.AnyAsync(g => g.EnrolmentId == e.Id, ct), lessons.GetValueOrDefault(e.UserId), perf?.Score, perf?.Band));
        }
        return rows;
    }

    public async Task<byte[]> AgentsCsvAsync(Guid? cohortId, CancellationToken ct = default)
    {
        var rows = await AgentsAsync(cohortId, ct);
        var sb = new StringBuilder("name,cohort,city,performance,band,discipline,streak,missed_days,verified_premium,verified_policies,goal_premium,goal_percent,assessment,goal_locked,lessons\n");
        static string Q(string? s)
        {
            if (s is null) return "";
            if (s.Length > 0 && "=+-@".Contains(s[0])) s = "'" + s; // stops spreadsheet formula injection
            return s.IndexOfAny(new[] { ',', '"', '\n' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }
        foreach (var r in rows)
            sb.AppendLine(string.Join(',', Q(r.Name), Q(r.Cohort), Q(r.City), r.Score, r.Band, r.Discipline, r.Streak, r.Missed, r.VerifiedPremium, r.VerifiedPolicies, r.GoalPremium,
                r.GoalPercent, r.Assessment, r.GoalLocked ? "yes" : "no", r.Lessons));
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }
}
