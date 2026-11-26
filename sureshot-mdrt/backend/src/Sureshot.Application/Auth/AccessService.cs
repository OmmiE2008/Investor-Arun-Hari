using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Common;
using Sureshot.Domain.Identity;

namespace Sureshot.Application.Auth;

public record Grant(string Permission, ScopeType Scope, Guid? CohortId);

/// <summary>
/// The single place that answers "may this user do X to that agent?".
/// Permission = action + resource + scope (own, assigned, cohort, all).
/// Records outside the caller's scope are reported as not found so their existence is not revealed.
/// </summary>
public class AccessService(IAppDbContext db)
{
    private readonly Dictionary<Guid, IReadOnlyList<Grant>> _cache = new();

    public async Task<IReadOnlyList<Grant>> GetGrantsAsync(Guid userId, CancellationToken ct = default)
    {
        if (_cache.TryGetValue(userId, out var cached)) return cached;
        var rows = await db.UserRoles.AsNoTracking()
            .Where(ur => ur.UserId == userId)
            .SelectMany(ur => ur.Role!.Permissions.Select(p => new { p.Permission, ur.Scope, ur.CohortId }))
            .ToListAsync(ct);
        var grants = rows.Select(r => new Grant(r.Permission, r.Scope, r.CohortId)).ToList();
        _cache[userId] = grants;
        return grants;
    }

    public async Task<bool> HasPermissionAsync(Guid userId, string permission, CancellationToken ct = default)
        => (await GetGrantsAsync(userId, ct)).Any(g => g.Permission == permission);

    public async Task<bool> IsSuperAdminAsync(Guid userId, CancellationToken ct = default)
        => await db.UserRoles.AnyAsync(ur => ur.UserId == userId && ur.Role!.Code == SystemRoles.SuperAdmin, ct);

    /// <summary>Holders of a role flagged for MFA, or of any approve/configure permission, must use an authenticator.</summary>
    public async Task<bool> RequiresMfaAsync(Guid userId, CancellationToken ct = default)
    {
        if (await db.UserRoles.AnyAsync(ur => ur.UserId == userId && ur.Role!.RequiresMfa, ct)) return true;
        var grants = await GetGrantsAsync(userId, ct);
        return grants.Any(g => Permissions.Sensitive.Contains(g.Permission));
    }

    /// <summary>Agents the caller may act on with this permission.</summary>
    public async Task<IQueryable<User>> VisibleAgentsAsync(Guid userId, string permission, CancellationToken ct = default)
    {
        var grants = (await GetGrantsAsync(userId, ct)).Where(g => g.Permission == permission).ToList();
        var agents = db.Users.Where(u => u.Kind == UserKind.Agent);
        if (grants.Count == 0) return agents.Where(_ => false);
        if (grants.Any(g => g.Scope == ScopeType.All)) return agents;

        var cohortIds = grants.Where(g => g.Scope == ScopeType.Cohort && g.CohortId != null).Select(g => g.CohortId!.Value).Distinct().ToList();
        var assigned = grants.Any(g => g.Scope == ScopeType.Assigned);
        return agents.Where(u =>
            db.Enrolments.Any(e => e.UserId == u.Id && cohortIds.Contains(e.CohortId)) ||
            (assigned && db.AgentAssignments.Any(a => a.StaffUserId == userId && a.AgentUserId == u.Id)));
    }

    /// <summary>Cohorts the caller may see with this permission (null = all).</summary>
    public async Task<IReadOnlyList<Guid>?> VisibleCohortIdsAsync(Guid userId, string permission, CancellationToken ct = default)
    {
        var grants = (await GetGrantsAsync(userId, ct)).Where(g => g.Permission == permission).ToList();
        if (grants.Any(g => g.Scope == ScopeType.All)) return null;
        return grants.Where(g => g.Scope == ScopeType.Cohort && g.CohortId != null).Select(g => g.CohortId!.Value).Distinct().ToList();
    }

    public async Task RequirePermissionAsync(Guid userId, string permission, CancellationToken ct = default)
    {
        if (!await HasPermissionAsync(userId, permission, ct)) throw AppException.Forbidden();
    }

    /// <summary>Throws 403 without the permission, 404 when the agent is outside the caller's scope.</summary>
    public async Task<User> RequireAgentAsync(Guid userId, string permission, Guid agentId, CancellationToken ct = default)
    {
        await RequirePermissionAsync(userId, permission, ct);
        var agent = await (await VisibleAgentsAsync(userId, permission, ct)).FirstOrDefaultAsync(u => u.Id == agentId, ct);
        return agent ?? throw AppException.NotFound("Agent");
    }

    public async Task RequireCohortAsync(Guid userId, string permission, Guid cohortId, CancellationToken ct = default)
    {
        await RequirePermissionAsync(userId, permission, ct);
        var visible = await VisibleCohortIdsAsync(userId, permission, ct);
        if (visible is not null && !visible.Contains(cohortId)) throw AppException.NotFound("Cohort");
    }

    public void Invalidate(Guid userId) => _cache.Remove(userId);
}
