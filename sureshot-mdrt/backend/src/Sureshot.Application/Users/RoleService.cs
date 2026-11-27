using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Domain.Identity;

namespace Sureshot.Application.Users;

public record RoleDto(Guid Id, string Code, string Name, string Description, bool IsSystem, bool RequiresMfa, IReadOnlyList<string> Permissions);
public record SaveRoleRequest(string Code, string Name, string? Description, bool RequiresMfa, List<string> Permissions, string? MfaCode);
public record UserRoleDto(Guid Id, string RoleCode, string RoleName, string Scope, Guid? CohortId);
public record AssignRoleRequest(string RoleCode, ScopeType Scope, Guid? CohortId, string? MfaCode, string? Reason);
public record AssignAgentRequest(Guid AgentUserId, string Relationship);

public record StaffRow(Guid Id, string Name, string? Email, string? Mobile, string Status, bool MfaEnabled, DateTimeOffset? LastLoginAt, List<UserRoleDto> Roles, int AssignedAgents);

public class RoleService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit, AuthService auth)
{
    public async Task<List<RoleDto>> ListAsync(CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.RolesManage, ct);
        var roles = await db.Roles.AsNoTracking().Include(r => r.Permissions).OrderBy(r => r.Name).ToListAsync(ct);
        return roles.Select(ToDto).ToList();
    }

    public async Task<RoleDto> SaveAsync(Guid? id, SaveRoleRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.RolesManage, ct);
        await auth.RequireFreshMfaAsync(req.MfaCode, ct);
        var unknown = req.Permissions.Except(Permissions.All).ToList();
        if (unknown.Count > 0) throw AppException.Validation("role.unknown_permission", "Unknown permissions: " + string.Join(", ", unknown));
        var code = req.Code?.Trim().ToLowerInvariant() ?? "";
        if (code.Length is < 2 or > 40) throw AppException.Validation("role.code", "Role code must be 2 to 40 characters.");

        Role role;
        object? before = null;
        if (id is null)
        {
            if (await db.Roles.AnyAsync(r => r.Code == code, ct)) throw AppException.Conflict("role.duplicate", "A role with this code exists.");
            role = new Role { Code = code };
            db.Roles.Add(role);
        }
        else
        {
            role = await db.Roles.Include(r => r.Permissions).FirstOrDefaultAsync(r => r.Id == id, ct) ?? throw AppException.NotFound("Role");
            if (role.IsSystem && role.Code is SystemRoles.SuperAdmin or SystemRoles.Agent)
                throw AppException.Forbidden("role.system", "The Super Admin and Agent roles cannot be edited.");
            before = ToDto(role);
            db.RolePermissions.RemoveRange(role.Permissions);
            role.Permissions.Clear();
        }
        role.Name = req.Name.Trim();
        role.Description = req.Description?.Trim() ?? "";
        role.RequiresMfa = req.RequiresMfa;
        foreach (var p in req.Permissions.Distinct()) role.Permissions.Add(new RolePermission { RoleId = role.Id, Permission = p });
        await BumpHoldersAsync(role.Id, ct);
        audit.Record(id is null ? "role.created" : "role.updated", "role", role.Id, before: before, after: ToDto(role));
        await db.SaveChangesAsync(ct);
        return ToDto(role);
    }

    /// <summary>Every staff account with its roles and how many agents are assigned to it, for the Staff and roles screen.</summary>
    public async Task<List<StaffRow>> ListStaffAsync(CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.RolesManage, ct);
        var users = await db.Users.AsNoTracking().Where(u => u.Kind == UserKind.Staff).OrderBy(u => u.FullName)
            .Select(u => new { u.Id, u.FullName, u.Email, Mobile = u.MobileE164, u.Status, u.MfaEnabled, u.LastLoginAt }).ToListAsync(ct);
        var ids = users.Select(u => u.Id).ToList();
        var roles = await db.UserRoles.AsNoTracking().Where(ur => ids.Contains(ur.UserId))
            .Select(ur => new { ur.UserId, Dto = new UserRoleDto(ur.Id, ur.Role!.Code, ur.Role.Name, ur.Scope.ToString(), ur.CohortId) }).ToListAsync(ct);
        var assigned = await db.AgentAssignments.AsNoTracking().Where(a => ids.Contains(a.StaffUserId)).GroupBy(a => a.StaffUserId)
            .Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        return users.Select(u => new StaffRow(u.Id, u.FullName, u.Email, u.Mobile, u.Status.ToString(), u.MfaEnabled, u.LastLoginAt,
            roles.Where(r => r.UserId == u.Id).Select(r => r.Dto).ToList(), assigned.GetValueOrDefault(u.Id))).ToList();
    }

    public async Task<List<UserRoleDto>> GetUserRolesAsync(Guid userId, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.RolesManage, ct);
        return await db.UserRoles.AsNoTracking().Where(ur => ur.UserId == userId)
            .Select(ur => new UserRoleDto(ur.Id, ur.Role!.Code, ur.Role.Name, ur.Scope.ToString(), ur.CohortId)).ToListAsync(ct);
    }

    public async Task<UserRoleDto> AssignAsync(Guid userId, AssignRoleRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.RolesManage, ct);
        if (userId == me) throw AppException.Forbidden("role.self", "You cannot change your own roles.");
        await auth.RequireFreshMfaAsync(req.MfaCode, ct);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct) ?? throw AppException.NotFound("User");
        var role = await db.Roles.FirstOrDefaultAsync(r => r.Code == req.RoleCode, ct) ?? throw AppException.Validation("role.not_found", "Role not found.");
        if (role.Code == SystemRoles.SuperAdmin && !await access.IsSuperAdminAsync(me, ct))
            throw AppException.Forbidden("role.super_admin_only", "Only a Super Admin can grant Super Admin.");
        if ((user.Kind == UserKind.Agent) != (role.Code == SystemRoles.Agent))
            throw AppException.Validation("role.kind_mismatch", "Agents hold only the Agent role; staff cannot hold it.");
        if (req.Scope == ScopeType.Cohort && (req.CohortId is null || !await db.Cohorts.AnyAsync(c => c.Id == req.CohortId, ct)))
            throw AppException.Validation("cohort.required", "Choose the cohort for this role.");
        var ur = new UserRole { UserId = userId, RoleId = role.Id, Scope = req.Scope, CohortId = req.Scope == ScopeType.Cohort ? req.CohortId : null, GrantedAt = clock.UtcNow, GrantedBy = me };
        db.UserRoles.Add(ur);
        user.SecurityStamp++;
        access.Invalidate(userId);
        audit.Record("user.role_granted", "user", userId, req.Reason, after: new { role = role.Code, req.Scope, req.CohortId });
        await db.SaveChangesAsync(ct);
        return new UserRoleDto(ur.Id, role.Code, role.Name, ur.Scope.ToString(), ur.CohortId);
    }

    public async Task RevokeAsync(Guid userId, Guid userRoleId, string? mfaCode, string? reason, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.RolesManage, ct);
        if (userId == me) throw AppException.Forbidden("role.self", "You cannot change your own roles.");
        await auth.RequireFreshMfaAsync(mfaCode, ct);
        var ur = await db.UserRoles.Include(x => x.Role).FirstOrDefaultAsync(x => x.Id == userRoleId && x.UserId == userId, ct) ?? throw AppException.NotFound("Role assignment");
        if (ur.Role!.Code == SystemRoles.SuperAdmin)
        {
            if (!await access.IsSuperAdminAsync(me, ct)) throw AppException.Forbidden("role.super_admin_only", "Only a Super Admin can remove Super Admin.");
            var remaining = await db.UserRoles.CountAsync(x => x.Role!.Code == SystemRoles.SuperAdmin && x.Id != ur.Id, ct);
            if (remaining == 0) throw AppException.Conflict("role.last_super_admin", "The last Super Admin cannot be removed.");
        }
        db.UserRoles.Remove(ur);
        var user = await db.Users.FirstAsync(u => u.Id == userId, ct);
        user.SecurityStamp++;
        access.Invalidate(userId);
        audit.Record("user.role_revoked", "user", userId, reason, before: new { role = ur.Role.Code, scope = ur.Scope.ToString(), ur.CohortId });
        await db.SaveChangesAsync(ct);
    }

    public async Task AssignAgentAsync(Guid staffUserId, AssignAgentRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequireAgentAsync(me, Permissions.UsersManage, req.AgentUserId, ct);
        var staff = await db.Users.FirstOrDefaultAsync(u => u.Id == staffUserId && u.Kind == UserKind.Staff, ct) ?? throw AppException.NotFound("Staff member");
        if (req.Relationship is not ("mentor" or "partner")) throw AppException.Validation("assignment.relationship", "Relationship must be mentor or partner.");
        if (await db.AgentAssignments.AnyAsync(a => a.StaffUserId == staffUserId && a.AgentUserId == req.AgentUserId, ct)) return;
        db.AgentAssignments.Add(new AgentAssignment { StaffUserId = staff.Id, AgentUserId = req.AgentUserId, Relationship = req.Relationship, AssignedAt = clock.UtcNow });
        audit.Record("agent.assigned", "user", req.AgentUserId, after: new { staffUserId, req.Relationship });
        await db.SaveChangesAsync(ct);
    }

    private async Task BumpHoldersAsync(Guid roleId, CancellationToken ct)
    {
        var holders = await db.UserRoles.Where(ur => ur.RoleId == roleId).Select(ur => ur.UserId).ToListAsync(ct);
        foreach (var u in await db.Users.Where(u => holders.Contains(u.Id)).ToListAsync(ct)) { u.SecurityStamp++; access.Invalidate(u.Id); }
    }

    private static RoleDto ToDto(Role r) => new(r.Id, r.Code, r.Name, r.Description, r.IsSystem, r.RequiresMfa, r.Permissions.Select(p => p.Permission).Order().ToList());
}
