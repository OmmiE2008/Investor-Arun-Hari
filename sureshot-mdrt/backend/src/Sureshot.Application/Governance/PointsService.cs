using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Application.Daily;
using Sureshot.Application.Programme;
using Sureshot.Domain.Daily;
using Sureshot.Domain.Governance;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Performance;
using Sureshot.Domain.Programme;

namespace Sureshot.Application.Governance;

public record PointLevel(string Code, int From, string? NextCode, int? NextFrom, int Percent);
public record PointRow(Guid Id, PointKind Kind, int Points, string? RuleCode, string Reason, DateTimeOffset At);
public record PointRuleDto(string Code, string Name, int Points, bool IsActive);
public record LeagueRow(int Rank, string Name, string? City, int Points, bool Me);
public record League(DateOnly WeekStart, int Players, List<LeagueRow> Top, LeagueRow? Mine, int? ToNext);
public record ShopItemDto(Guid Id, string Name, string Description, string Icon, int Cost, int? Stock, bool IsActive, int SortOrder);
public record PointsView(int Balance, int Earned, int ThisWeek, PointLevel Level, List<PointRow> History, List<PointRuleDto> Rules, League? League, List<ShopItemDto> Shop);
public record RedeemRequest(Guid ItemId);
public record AwardResult(int Points, int Badges, string? NewLevel);
public record SavePointRuleRequest(int Points, bool IsActive);
public record SaveShopItemRequest(string Name, string? Description, string? Icon, int Cost, int? Stock, bool IsActive, int SortOrder);
public record GivePointsRequest(List<Guid> AgentIds, int Points, string Reason, Guid RequestId);
public record PointStanding(Guid AgentId, string Name, string? Cohort, string Level, int Earned, int Balance, int ThisWeek);

/// <summary>
/// Points, levels, the weekly league and the reward shop. Points come from recorded activity (each source counts once),
/// or from a person who says why. Shop requests spend points at once and go through the normal reward approval; a refusal returns them.
/// </summary>
public class PointsService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit, NotificationService notifications,
    DailyService daily, EnrolmentLookup enrolments, AchievementService achievements)
{
    /// <summary>Lifetime points needed for each level. A fully active year reaches Diamond.</summary>
    public static readonly (string Code, int From)[] Levels =
        { ("starter", 0), ("bronze", 200), ("silver", 600), ("gold", 1500), ("platinum", 3000), ("diamond", 6000) };

    public static PointLevel LevelFor(int earned)
    {
        var i = Array.FindLastIndex(Levels, l => earned >= l.From);
        if (i < 0) i = 0;
        var (code, from) = Levels[i];
        if (i == Levels.Length - 1) return new(code, from, null, null, 100);
        var next = Levels[i + 1];
        return new(code, from, next.Code, next.From, Math.Clamp(100 * (earned - from) / (next.From - from), 0, 99));
    }

    private static bool Counts(PointKind k) => k is PointKind.Earned or PointKind.Bonus;

    // ----- agent -----

    public async Task<PointsView> MineAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var totals = await db.PointEntries.AsNoTracking().Where(p => p.UserId == me).GroupBy(p => p.Kind).Select(g => new { g.Key, Sum = g.Sum(p => p.Points) }).ToListAsync(ct);
        var earned = totals.Where(t => Counts(t.Key)).Sum(t => t.Sum);
        var history = await db.PointEntries.AsNoTracking().Where(p => p.UserId == me).OrderByDescending(p => p.At).Take(30)
            .Select(p => new PointRow(p.Id, p.Kind, p.Points, p.RuleCode, p.Reason, p.At)).ToListAsync(ct);
        var rules = await db.PointRules.AsNoTracking().Where(r => r.IsActive && r.Points > 0).OrderBy(r => r.SortOrder).Select(r => new PointRuleDto(r.Code, r.Name, r.Points, r.IsActive)).ToListAsync(ct);
        var shop = await db.ShopItems.AsNoTracking().Where(i => i.IsActive).OrderBy(i => i.Cost).Select(i => new ShopItemDto(i.Id, i.Name, i.Description, i.Icon, i.Cost, i.Stock, i.IsActive, i.SortOrder)).ToListAsync(ct);
        var e = await db.Enrolments.AsNoTracking().Include(x => x.Cohort).FirstOrDefaultAsync(x => x.UserId == me && x.Status == EnrolmentStatus.Active, ct);
        var league = e is null ? null : await LeagueAsync(e, ct);
        return new PointsView(totals.Sum(t => t.Sum), earned, league?.Mine?.Points ?? 0, LevelFor(earned), history, rules, league, shop);
    }

    private static DateTimeOffset WeekStart(Cohort c, DateOnly today, out DateOnly monday)
    {
        monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var local = monday.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone).GetUtcOffset(local)).ToUniversalTime();
    }

    /// <summary>Points earned since Monday, within the agent's own cohort. Everyone starts from zero each week.</summary>
    private async Task<League> LeagueAsync(Enrolment e, CancellationToken ct)
    {
        var since = WeekStart(e.Cohort!, enrolments.Today(e.Cohort!), out var monday);
        var members = db.Enrolments.Where(x => x.CohortId == e.CohortId && x.Status == EnrolmentStatus.Active);
        var rows = await members.Join(db.Users.Where(u => u.Status == UserStatus.Active), x => x.UserId, u => u.Id, (x, u) => new
        {
            u.Id, u.FullName, City = u.AgentProfile != null ? u.AgentProfile.City : null,
            Points = db.PointEntries.Where(p => p.UserId == u.Id && p.At >= since && (p.Kind == PointKind.Earned || p.Kind == PointKind.Bonus)).Sum(p => (int?)p.Points) ?? 0,
        }).ToListAsync(ct);
        var ranked = rows.OrderByDescending(r => r.Points).ThenBy(r => r.FullName).ToList();
        // Equal points share a rank.
        var list = ranked.Select(r => new LeagueRow(1 + ranked.Count(o => o.Points > r.Points), r.FullName, r.City, r.Points, r.Id == e.UserId)).ToList();
        var mine = list.FirstOrDefault(r => r.Me);
        var ahead = mine is null ? null : list.LastOrDefault(r => r.Points > mine.Points);
        return new League(monday, list.Count, list.Where(r => r.Points > 0).Take(10).ToList(), mine, ahead is null ? null : ahead.Points - mine!.Points + 1);
    }

    /// <summary>Spends points on a shop item and creates the reward request. Locks the account row so two taps cannot spend the same points.</summary>
    public async Task<PointsView> RedeemAsync(RedeemRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await db.Users.Where(u => u.Id == me).ExecuteUpdateAsync(s => s.SetProperty(u => u.Locale, u => u.Locale), ct);
            var item = await db.ShopItems.AsNoTracking().FirstOrDefaultAsync(i => i.Id == req.ItemId && i.IsActive, ct) ?? throw AppException.NotFound("Reward");
            var balance = await db.PointEntries.Where(p => p.UserId == me).SumAsync(p => (int?)p.Points, ct) ?? 0;
            if (balance < item.Cost) throw AppException.Conflict("points.not_enough", $"You need {item.Cost - balance} more points for this.");
            if (item.Stock is not null && await db.ShopItems.Where(i => i.Id == item.Id && i.Stock > 0).ExecuteUpdateAsync(s => s.SetProperty(i => i.Stock, i => i.Stock - 1), ct) == 0)
                throw AppException.Conflict("shop.sold_out", "This has just run out. Your points have not been used.");
            var now = clock.UtcNow;
            var reward = new Reward { AgentId = me, Kind = RewardKind.Recognition, Title = item.Name, Description = item.Description, Evidence = $"{item.Cost} points",
                SourceKey = "shop:" + item.Id, ProposedBy = me, ProposedAt = now };
            db.Rewards.Add(reward);
            db.PointEntries.Add(new PointEntry { UserId = me, Kind = PointKind.Spent, Points = -item.Cost, Reason = item.Name, SourceKey = "spend:" + reward.Id, ByUserId = me, At = now });
            audit.Record("shop.requested", "reward", reward.Id, after: new { item.Name, item.Cost });
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        return await MineAsync(ct);
    }

    // ----- automatic awards -----

    /// <summary>Badges and points for one agent straight after they report, so the reward is felt at once.</summary>
    public async Task<AwardResult> AwardAfterReportAsync(Guid userId, CancellationToken ct = default)
    {
        var e = await db.Enrolments.Include(x => x.Cohort).FirstOrDefaultAsync(x => x.UserId == userId && x.Status == EnrolmentStatus.Active, ct);
        if (e is null) return new(0, 0, null);
        var badges = await achievements.EvaluateAsync(e, userId, ct);
        var r = await AwardAsync(new() { e }, true, ct);
        return new(r.Points, badges, r.NewLevel);
    }

    public async Task<int> AwardAllAsync(bool includeStreaks, CancellationToken ct = default)
    {
        var all = await db.Enrolments.Include(x => x.Cohort).Where(x => x.Status == EnrolmentStatus.Active && !x.Cohort!.IsArchived).ToListAsync(ct);
        var before = await db.PointEntries.CountAsync(ct);
        // One agent's bad data must not stop everyone else's points.
        foreach (var chunk in all.Chunk(50)) await AwardAsync(chunk.ToList(), includeStreaks, ct);
        return await db.PointEntries.CountAsync(ct) - before;
    }

    /// <summary>Adds an entry for every recorded activity that has not earned its points yet. Safe to repeat.</summary>
    private async Task<AwardResult> AwardAsync(List<Enrolment> list, bool includeStreaks, CancellationToken ct)
    {
        var rules = await db.PointRules.AsNoTracking().Where(r => r.IsActive && r.Points > 0).ToDictionaryAsync(r => r.Code, ct);
        if (rules.Count == 0 || list.Count == 0) return new(0, 0, null);
        var users = list.Select(e => e.UserId).ToList();
        var ids = list.Select(e => e.Id).ToList();
        var userOf = list.ToDictionary(e => e.Id, e => e.UserId);
        var have = (await db.PointEntries.AsNoTracking().Where(p => users.Contains(p.UserId)).Select(p => new { p.UserId, p.SourceKey }).ToListAsync(ct)).Select(p => (p.UserId, p.SourceKey)).ToHashSet();
        var add = new List<PointEntry>();
        void Add(Guid user, string rule, string source)
        {
            if (rules.TryGetValue(rule, out var r) && have.Add((user, source)))
                add.Add(new PointEntry { UserId = user, Kind = PointKind.Earned, Points = r.Points, RuleCode = rule, Reason = r.Name, SourceKey = source, At = clock.UtcNow });
        }

        var reports = await db.DailyReports.AsNoTracking().Where(r => ids.Contains(r.EnrolmentId)).ToListAsync(ct);
        foreach (var r in reports.Where(r => r.Status == ReportStatus.Submitted)) Add(userOf[r.EnrolmentId], PointRule.ReportOnTime, $"report:{r.Date:yyyy-MM-dd}");
        if (rules.ContainsKey(PointRule.TargetsHit))
            foreach (var e in list)
            {
                var from = enrolments.Today(e.Cohort!).AddDays(-7);
                var open = reports.Where(r => r.EnrolmentId == e.Id && r.Date >= from && !have.Contains((e.UserId, $"targets:{r.Date:yyyy-MM-dd}"))).ToList();
                if (open.Count == 0) continue;
                var targets = (await daily.DailyTargetsAsync(e.Id, ct)).Where(t => t.Value > 0).ToList();
                if (targets.Count == 0) continue;
                foreach (var r in open.Where(r => targets.All(t => r.Values.GetValueOrDefault(t.Key) >= t.Value))) Add(e.UserId, PointRule.TargetsHit, $"targets:{r.Date:yyyy-MM-dd}");
            }
        foreach (var x in await db.LessonProgress.AsNoTracking().Where(p => users.Contains(p.UserId)).Select(p => new { p.UserId, p.LessonId }).ToListAsync(ct))
            Add(x.UserId, PointRule.LessonDone, $"lesson:{x.LessonId}");
        foreach (var x in await db.EventAttendances.AsNoTracking().Where(p => users.Contains(p.UserId)).Select(p => new { p.UserId, p.EventId }).ToListAsync(ct))
            Add(x.UserId, PointRule.SessionAttended, $"event:{x.EventId}");
        foreach (var x in await db.WebinarRegistrations.AsNoTracking().Where(p => users.Contains(p.UserId) && p.Attended).Select(p => new { p.UserId, p.WebinarId }).ToListAsync(ct))
            Add(x.UserId, PointRule.SessionAttended, $"webinar:{x.WebinarId}");
        foreach (var x in await db.BusinessEntries.AsNoTracking().Where(b => ids.Contains(b.EnrolmentId) && b.Status == VerificationStatus.Verified).Select(b => new { b.EnrolmentId, b.Id }).ToListAsync(ct))
            Add(userOf[x.EnrolmentId], PointRule.PolicyVerified, $"policy:{x.Id}");
        foreach (var x in await db.AgentAchievements.AsNoTracking().Where(a => users.Contains(a.UserId)).Select(a => new { a.UserId, a.AchievementId }).ToListAsync(ct))
            Add(x.UserId, PointRule.BadgeEarned, $"badge:{x.AchievementId}");
        if (includeStreaks && rules.ContainsKey(PointRule.StreakWeek))
            foreach (var e in list)
            {
                WeekStart(e.Cohort!, enrolments.Today(e.Cohort!), out var monday);
                var key = $"streak:{monday:yyyy-MM-dd}";
                if (!have.Contains((e.UserId, key)) && (await daily.DisciplineAsync(e, ct)).Streak >= 7) Add(e.UserId, PointRule.StreakWeek, key);
            }
        if (add.Count == 0) return new(0, 0, null);

        var gaining = add.Select(a => a.UserId).Distinct().ToList();
        var before = await EarnedAsync(gaining, ct);
        db.PointEntries.AddRange(add);
        string? level = null;
        foreach (var g in add.GroupBy(a => a.UserId)) level = await LevelUpAsync(g.Key, before.GetValueOrDefault(g.Key), g.Sum(a => a.Points), ct);
        await db.SaveChangesAsync(ct);
        return new(add.Sum(a => a.Points), 0, list.Count == 1 ? level : null);
    }

    private async Task<Dictionary<Guid, int>> EarnedAsync(List<Guid> users, CancellationToken ct) =>
        await db.PointEntries.AsNoTracking().Where(p => users.Contains(p.UserId) && (p.Kind == PointKind.Earned || p.Kind == PointKind.Bonus))
            .GroupBy(p => p.UserId).Select(g => new { g.Key, Sum = g.Sum(p => p.Points) }).ToDictionaryAsync(x => x.Key, x => x.Sum, ct);

    private async Task<string?> LevelUpAsync(Guid user, int before, int gained, CancellationToken ct)
    {
        var now = LevelFor(before + gained);
        if (LevelFor(before).Code == now.Code) return null;
        var key = "level:" + now.Code;
        if (!await db.Notifications.AnyAsync(n => n.UserId == user && n.DedupKey == key, ct))
            notifications.Notify(user, "points", $"You reached {char.ToUpperInvariant(now.Code[0])}{now.Code[1..]} level", $"{before + gained} points so far. Keep going.", "/more/rewards", key);
        return now.Code;
    }

    // ----- admin -----

    public async Task<List<PointRuleDto>> RulesAsync(CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.RewardsApprove, ct);
        return await db.PointRules.AsNoTracking().OrderBy(r => r.SortOrder).Select(r => new PointRuleDto(r.Code, r.Name, r.Points, r.IsActive)).ToListAsync(ct);
    }

    public async Task SaveRuleAsync(string code, SavePointRuleRequest req, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.RewardsApprove, ct);
        if (req.Points is < 0 or > 1000) throw AppException.Validation("points.range", "Use 0 to 1000 points.");
        var r = await db.PointRules.FirstOrDefaultAsync(x => x.Code == code, ct) ?? throw AppException.NotFound("Points rule");
        audit.Record("points.rule_updated", "point_rule", null, after: new { code, req.Points, req.IsActive }, before: new { r.Points, r.IsActive });
        r.Points = req.Points; r.IsActive = req.IsActive;
        await db.SaveChangesAsync(ct);
    }

    public async Task<List<ShopItemDto>> ShopAsync(CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.RewardsApprove, ct);
        return (await db.ShopItems.AsNoTracking().OrderBy(i => i.Cost).ToListAsync(ct)).Select(ToDto).ToList();
    }

    public async Task<ShopItemDto> SaveShopItemAsync(Guid? id, SaveShopItemRequest req, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.RewardsApprove, ct);
        if (string.IsNullOrWhiteSpace(req.Name)) throw AppException.Validation("shop.name", "Name the reward.");
        if (req.Cost is < 1 or > 1_000_000) throw AppException.Validation("shop.cost", "The cost must be at least 1 point.");
        if (req.Stock is < 0) throw AppException.Validation("shop.stock", "Stock cannot be negative. Leave it empty for no limit.");
        ShopItem i;
        if (id is { } sid) i = await db.ShopItems.FirstOrDefaultAsync(x => x.Id == sid, ct) ?? throw AppException.NotFound("Shop reward");
        else { i = new ShopItem(); db.ShopItems.Add(i); }
        i.Name = req.Name.Trim(); i.Description = req.Description?.Trim() ?? ""; i.Icon = string.IsNullOrWhiteSpace(req.Icon) ? "trophy" : req.Icon.Trim();
        i.Cost = req.Cost; i.Stock = req.Stock; i.IsActive = req.IsActive; i.SortOrder = req.SortOrder;
        audit.Record(id is null ? "shop.item_created" : "shop.item_updated", "shop_item", i.Id, after: ToDto(i));
        await db.SaveChangesAsync(ct);
        return ToDto(i);
    }

    /// <summary>Bonus points from a person, with a reason the agent sees. The request id makes a double tap harmless.</summary>
    public async Task<int> GiveAsync(GivePointsRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.RewardsApprove, ct);
        if (req.AgentIds is not { Count: > 0 and <= 500 }) throw AppException.Validation("points.agents", "Choose at least one agent.");
        if (req.Points is < 1 or > 500) throw AppException.Validation("points.range", "Give 1 to 500 points at a time.");
        var reason = req.Reason?.Trim() ?? "";
        if (reason.Length is < 3 or > 200) throw AppException.Validation("points.reason", "Say what the points are for (3 to 200 characters).");
        if (req.RequestId == Guid.Empty) throw AppException.Validation("points.request", "The request id is missing.");
        var wanted = req.AgentIds.Distinct().ToList();
        var key = "bonus:" + req.RequestId;
        var agents = await (await access.VisibleAgentsAsync(me, Permissions.RewardsApprove, ct)).Where(u => wanted.Contains(u.Id) && u.Status == UserStatus.Active)
            .Where(u => !db.PointEntries.Any(p => p.UserId == u.Id && p.SourceKey == key)).Select(u => u.Id).ToListAsync(ct);
        var before = await EarnedAsync(agents, ct);
        foreach (var id in agents)
        {
            db.PointEntries.Add(new PointEntry { UserId = id, Kind = PointKind.Bonus, Points = req.Points, Reason = reason, SourceKey = key, ByUserId = me, At = clock.UtcNow });
            notifications.Notify(id, "points", $"+{req.Points} points for you", reason, "/more/rewards", key);
            await LevelUpAsync(id, before.GetValueOrDefault(id), req.Points, ct);
        }
        audit.Record("points.given", "points", null, reason, after: new { req.Points, agents = agents.Count });
        await db.SaveChangesAsync(ct);
        return agents.Count;
    }

    public async Task<List<PointStanding>> StandingsAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var perm = await access.HasPermissionAsync(me, Permissions.RewardsApprove, ct) ? Permissions.RewardsApprove : Permissions.UsersView;
        var agents = await access.VisibleAgentsAsync(me, perm, ct);
        var ist = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
        var since = WeekStart(new Cohort { TimeZone = "Asia/Kolkata" }, DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.UtcNow, ist).DateTime), out _);
        var rows = await agents.Where(u => u.Status == UserStatus.Active).Select(u => new
        {
            u.Id, u.FullName,
            Cohort = db.Enrolments.Where(e => e.UserId == u.Id && e.Status == EnrolmentStatus.Active).Select(e => e.Cohort!.Name).FirstOrDefault(),
            Balance = db.PointEntries.Where(p => p.UserId == u.Id).Sum(p => (int?)p.Points) ?? 0,
            Earned = db.PointEntries.Where(p => p.UserId == u.Id && (p.Kind == PointKind.Earned || p.Kind == PointKind.Bonus)).Sum(p => (int?)p.Points) ?? 0,
            Week = db.PointEntries.Where(p => p.UserId == u.Id && p.At >= since && (p.Kind == PointKind.Earned || p.Kind == PointKind.Bonus)).Sum(p => (int?)p.Points) ?? 0,
        }).ToListAsync(ct);
        return rows.OrderByDescending(r => r.Week).ThenByDescending(r => r.Earned).ThenBy(r => r.FullName)
            .Select(r => new PointStanding(r.Id, r.FullName, r.Cohort, LevelFor(r.Earned).Code, r.Earned, r.Balance, r.Week)).ToList();
    }

    private static ShopItemDto ToDto(ShopItem i) => new(i.Id, i.Name, i.Description, i.Icon, i.Cost, i.Stock, i.IsActive, i.SortOrder);
}
