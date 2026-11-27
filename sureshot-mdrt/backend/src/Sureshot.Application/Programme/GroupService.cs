using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Programme;

namespace Sureshot.Application.Programme;

public record GroupDto(Guid Id, Guid? CohortId, string Name, string Description, GroupKind Kind, string? RuleLocale, int? RuleMinYears, int? RuleMaxYears,
    string? RuleRegion, bool HasRoom, string? PinnedMessage, bool IsActive, int Members);
public record SaveGroupRequest(Guid? CohortId, string Name, string? Description, GroupKind Kind, string? RuleLocale, int? RuleMinYears, int? RuleMaxYears,
    string? RuleRegion, bool HasRoom, string? PinnedMessage, bool IsActive);
public record GroupMemberDto(Guid UserId, string Name, string Locale, int? YearsAsAgent, string? City, string? State, bool IsModerator);
public record MembersRequest(List<Guid> UserIds, bool? IsModerator);
public record GroupMessageDto(Guid Id, Guid GroupId, string GroupName, string Author, string Body, GroupMessageStatus Status, DateTimeOffset CreatedAt, bool Mine);
public record NewGroupMessage(string Body);
public record ModerateMessageRequest(bool Approve, string? Note);
public record GroupRoom(GroupDto Group, List<GroupMessageDto> Messages, int Members);

/// <summary>
/// Groups by language, experience, geography, performance, development need or achievement (prompt 14-15, blueprint FR-COM-005).
/// Rule-based groups refresh their members from agent profiles; hand-picked groups keep their list.
/// </summary>
public class GroupService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit, PrivacyGuard privacy)
{
    public async Task<List<GroupDto>> ListAsync(Guid? cohortId, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.GroupsManage, ct);
        var visible = await access.VisibleCohortIdsAsync(me, Permissions.GroupsManage, ct);
        var rows = await db.AgentGroups.AsNoTracking()
            .Where(g => cohortId == null || g.CohortId == cohortId)
            .Where(g => visible == null || g.CohortId == null || visible.Contains(g.CohortId.Value))
            .OrderBy(g => g.Kind).ThenBy(g => g.Name)
            .Select(g => new { g, n = db.GroupMembers.Count(m => m.GroupId == g.Id) }).ToListAsync(ct);
        return rows.Select(x => ToDto(x.g, x.n)).ToList();
    }

    public async Task<GroupDto> SaveAsync(Guid? id, SaveGroupRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        if (req.CohortId is { } cid) await access.RequireCohortAsync(me, Permissions.GroupsManage, cid, ct);
        else await access.RequirePermissionAsync(me, Permissions.GroupsManage, ct);
        if (string.IsNullOrWhiteSpace(req.Name)) throw AppException.Validation("group.name", "Name the group.");
        if (req.RuleMinYears is { } lo && req.RuleMaxYears is { } hi && hi < lo) throw AppException.Validation("group.years", "The upper experience limit is below the lower one.");
        AgentGroup g;
        if (id is { } gid) g = await db.AgentGroups.FirstOrDefaultAsync(x => x.Id == gid, ct) ?? throw AppException.NotFound("Group");
        else { g = new AgentGroup { CreatedAt = clock.UtcNow }; db.AgentGroups.Add(g); }
        g.CohortId = req.CohortId; g.Name = req.Name.Trim(); g.Description = req.Description?.Trim() ?? ""; g.Kind = req.Kind;
        g.RuleLocale = string.IsNullOrWhiteSpace(req.RuleLocale) ? null : req.RuleLocale.Trim();
        g.RuleMinYears = req.RuleMinYears; g.RuleMaxYears = req.RuleMaxYears;
        g.RuleRegion = string.IsNullOrWhiteSpace(req.RuleRegion) ? null : req.RuleRegion.Trim();
        g.HasRoom = req.HasRoom; g.PinnedMessage = req.PinnedMessage?.Trim(); g.IsActive = req.IsActive;
        audit.Record(id is null ? "group.created" : "group.updated", "group", g.Id, after: new { g.Name, g.Kind, g.RuleLocale, g.RuleMinYears, g.RuleMaxYears, g.RuleRegion });
        await db.SaveChangesAsync(ct);
        if (g.HasRule) await RefreshAsync(g, ct);
        return ToDto(g, await db.GroupMembers.CountAsync(m => m.GroupId == g.Id, ct));
    }

    /// <summary>Re-applies a group's rule: adds agents who now match and removes those who no longer do. Moderators are kept.</summary>
    public async Task<int> RefreshAsync(AgentGroup g, CancellationToken ct)
    {
        if (!g.HasRule) return await db.GroupMembers.CountAsync(m => m.GroupId == g.Id, ct);
        var q = db.Users.Where(u => u.Kind == UserKind.Agent && u.Status != UserStatus.Deactivated)
            .Where(u => db.Enrolments.Any(e => e.UserId == u.Id && e.Status == EnrolmentStatus.Active && (g.CohortId == null || e.CohortId == g.CohortId)));
        if (g.RuleLocale is { } loc) q = q.Where(u => u.Locale == loc);
        if (g.RuleMinYears is { } lo) q = q.Where(u => u.AgentProfile != null && u.AgentProfile.YearsAsAgent >= lo);
        if (g.RuleMaxYears is { } hi) q = q.Where(u => u.AgentProfile != null && u.AgentProfile.YearsAsAgent <= hi);
        if (g.RuleRegion is { } region)
        {
            var r = region.ToLower();
            q = q.Where(u => u.AgentProfile != null && ((u.AgentProfile.State != null && u.AgentProfile.State.ToLower() == r) || (u.AgentProfile.City != null && u.AgentProfile.City.ToLower() == r)));
        }
        var match = (await q.Select(u => u.Id).ToListAsync(ct)).ToHashSet();
        var current = await db.GroupMembers.Where(m => m.GroupId == g.Id).ToListAsync(ct);
        foreach (var m in current.Where(m => !m.IsModerator && !match.Contains(m.UserId))) db.GroupMembers.Remove(m);
        foreach (var id in match.Where(id => current.All(m => m.UserId != id)))
            db.GroupMembers.Add(new GroupMember { GroupId = g.Id, UserId = id, AddedAt = clock.UtcNow });
        await db.SaveChangesAsync(ct);
        return match.Count;
    }

    /// <summary>Refreshes every rule-based group; run nightly and after profile changes.</summary>
    public async Task<int> RefreshAllAsync(CancellationToken ct = default)
    {
        var groups = await db.AgentGroups.Where(g => g.IsActive).ToListAsync(ct);
        foreach (var g in groups.Where(g => g.HasRule)) await RefreshAsync(g, ct);
        return groups.Count;
    }

    public async Task<List<GroupMemberDto>> MembersAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var g = await RequireGroupAsync(me, id, ct);
        var rows = await db.GroupMembers.AsNoTracking().Where(m => m.GroupId == g.Id)
            .Join(db.Users, m => m.UserId, u => u.Id, (m, u) => new { m, u.FullName, u.Locale, p = u.AgentProfile }).OrderBy(x => x.FullName).ToListAsync(ct);
        return rows.Select(x => new GroupMemberDto(x.m.UserId, x.FullName, x.Locale, x.p?.YearsAsAgent, x.p?.City, x.p?.State, x.m.IsModerator)).ToList();
    }

    public async Task<int> AddMembersAsync(Guid id, MembersRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var g = await RequireGroupAsync(me, id, ct);
        var have = (await db.GroupMembers.Where(m => m.GroupId == g.Id).ToListAsync(ct)).ToDictionary(m => m.UserId);
        var allowedStaff = req.IsModerator == true;
        var n = 0;
        foreach (var uid in req.UserIds.Distinct())
        {
            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == uid, ct) ?? throw AppException.NotFound("User");
            if (user.Kind == UserKind.Agent) await access.RequireAgentAsync(me, Permissions.GroupsManage, uid, ct);
            else if (!allowedStaff) throw AppException.Validation("group.staff", "Staff can only join a group as moderators.");
            if (have.TryGetValue(uid, out var m)) { if (req.IsModerator is { } mod) m.IsModerator = mod; continue; }
            db.GroupMembers.Add(new GroupMember { GroupId = g.Id, UserId = uid, IsModerator = req.IsModerator ?? false, AddedAt = clock.UtcNow });
            n++;
        }
        audit.Record("group.members_added", "group", g.Id, after: new { req.UserIds, req.IsModerator });
        await db.SaveChangesAsync(ct);
        return n;
    }

    public async Task RemoveMemberAsync(Guid id, Guid userId, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var g = await RequireGroupAsync(me, id, ct);
        var m = await db.GroupMembers.FirstOrDefaultAsync(x => x.GroupId == g.Id && x.UserId == userId, ct) ?? throw AppException.NotFound("Member");
        db.GroupMembers.Remove(m);
        audit.Record("group.member_removed", "group", g.Id, after: new { userId });
        await db.SaveChangesAsync(ct);
    }

    private async Task<AgentGroup> RequireGroupAsync(Guid me, Guid id, CancellationToken ct)
    {
        var g = await db.AgentGroups.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Group");
        if (g.CohortId is { } cid) await access.RequireCohortAsync(me, Permissions.GroupsManage, cid, ct);
        else await access.RequirePermissionAsync(me, Permissions.GroupsManage, ct);
        return g;
    }

    // ----- Agent side: my groups and group rooms -----

    public async Task<List<GroupDto>> MineAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var rows = await db.GroupMembers.AsNoTracking().Where(m => m.UserId == me)
            .Join(db.AgentGroups.Where(g => g.IsActive), m => m.GroupId, g => g.Id, (m, g) => g)
            .Select(g => new { g, n = db.GroupMembers.Count(x => x.GroupId == g.Id) }).ToListAsync(ct);
        return rows.Select(x => ToDto(x.g, x.n)).OrderBy(g => g.Name).ToList();
    }

    public async Task<GroupRoom> RoomAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var g = await MemberGroupAsync(me, id, ct);
        var msgs = await db.GroupMessages.AsNoTracking().Where(x => x.GroupId == id && (x.Status == GroupMessageStatus.Approved || x.AuthorId == me))
            .OrderByDescending(x => x.CreatedAt).Take(100)
            .Join(db.Users, x => x.AuthorId, u => u.Id, (x, u) => new { x, u.FullName }).ToListAsync(ct);
        var n = await db.GroupMembers.CountAsync(m => m.GroupId == id, ct);
        return new GroupRoom(ToDto(g, n), msgs.Select(x => new GroupMessageDto(x.x.Id, g.Id, g.Name, x.FullName, x.x.Body, x.x.Status, x.x.CreatedAt, x.x.AuthorId == me)).ToList(), n);
    }

    public async Task<GroupMessageDto> PostAsync(Guid id, NewGroupMessage req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var g = await MemberGroupAsync(me, id, ct);
        if (!g.HasRoom) throw AppException.Conflict("group.no_room", "This group has no room.");
        var body = req.Body?.Trim() ?? "";
        if (body.Length is < 2 or > 1000) throw AppException.Validation("group.message", "Write between 2 and 1000 characters.");
        privacy.Check(body);
        var m = new GroupMessage { GroupId = id, AuthorId = me, Body = body, Status = GroupMessageStatus.Pending, CreatedAt = clock.UtcNow };
        db.GroupMessages.Add(m);
        await db.SaveChangesAsync(ct);
        var name = await db.Users.Where(u => u.Id == me).Select(u => u.FullName).FirstAsync(ct);
        return new GroupMessageDto(m.Id, g.Id, g.Name, name, m.Body, m.Status, m.CreatedAt, true);
    }

    public async Task<List<GroupMessageDto>> MessageQueueAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.CommunityModerate, ct);
        var rows = await db.GroupMessages.AsNoTracking().Where(x => x.Status == GroupMessageStatus.Pending).OrderBy(x => x.CreatedAt).Take(200)
            .Join(db.Users, x => x.AuthorId, u => u.Id, (x, u) => new { x, u.FullName })
            .Join(db.AgentGroups, x => x.x.GroupId, g => g.Id, (x, g) => new { x.x, x.FullName, g.Name }).ToListAsync(ct);
        return rows.Select(x => new GroupMessageDto(x.x.Id, x.x.GroupId, x.Name, x.FullName, x.x.Body, x.x.Status, x.x.CreatedAt, false)).ToList();
    }

    public async Task<GroupMessageDto> ModerateMessageAsync(Guid messageId, ModerateMessageRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.CommunityModerate, ct);
        var m = await db.GroupMessages.FirstOrDefaultAsync(x => x.Id == messageId, ct) ?? throw AppException.NotFound("Message");
        if (!req.Approve && string.IsNullOrWhiteSpace(req.Note)) throw AppException.Validation("reason.required", "Give the author a reason.");
        m.Status = req.Approve ? GroupMessageStatus.Approved : GroupMessageStatus.Rejected; m.ModeratedBy = me; m.ModerationNote = req.Note?.Trim();
        audit.Record(req.Approve ? "group_message.approved" : "group_message.rejected", "group_message", m.Id, req.Note);
        await db.SaveChangesAsync(ct);
        var g = await db.AgentGroups.AsNoTracking().FirstAsync(x => x.Id == m.GroupId, ct);
        return new GroupMessageDto(m.Id, g.Id, g.Name, "", m.Body, m.Status, m.CreatedAt, false);
    }

    private async Task<AgentGroup> MemberGroupAsync(Guid me, Guid id, CancellationToken ct)
    {
        var isMember = await db.GroupMembers.AnyAsync(m => m.GroupId == id && m.UserId == me, ct);
        var g = await db.AgentGroups.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.IsActive, ct);
        if (g is null || !isMember) throw AppException.NotFound("Group");
        return g;
    }

    public static GroupDto ToDto(AgentGroup g, int members) => new(g.Id, g.CohortId, g.Name, g.Description, g.Kind, g.RuleLocale, g.RuleMinYears, g.RuleMaxYears,
        g.RuleRegion, g.HasRoom, g.PinnedMessage, g.IsActive, members);
}
