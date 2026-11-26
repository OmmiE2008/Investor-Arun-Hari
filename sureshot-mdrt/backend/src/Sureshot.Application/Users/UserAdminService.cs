using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Programme;

namespace Sureshot.Application.Users;

public record AgentListItem(Guid Id, string FullName, string? Mobile, string? Email, string? LoginId, string Status, string Locale, Guid? CohortId, string? CohortName, DateTimeOffset CreatedAt, DateTimeOffset? LastLoginAt, bool Locked);
public record AgentDetail(Guid Id, string FullName, string? Mobile, string? Email, string? LoginId, string Status, string Locale, bool MustChangePassword,
    DateTimeOffset CreatedAt, DateTimeOffset? LastLoginAt, DateTimeOffset? LockedUntil, ProfileDto? Profile, Guid? CohortId, string? CohortName);
public record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);
public record CreateAgentRequest(string FullName, string? Mobile, string? Email, string? LoginId, Guid CohortId, string? Locale, string? City, string? AgencyCode);
public record CreateStaffRequest(string FullName, string? Mobile, string? Email, string? LoginId, string RoleCode, ScopeType Scope, Guid? CohortId);
/// <summary>Temporary credentials are returned once and never stored in plain text.</summary>
public record IssuedCredentials(Guid UserId, string FullName, string Identifier, string TemporaryPassword, DateTimeOffset ExpiresAt);
public record ChangeStatusRequest(UserStatus Status, string Reason);
public record ReasonRequest(string Reason);

public class UserAdminService(
    IAppDbContext db, ICurrentUser current, IClock clock, IPasswordService passwords,
    AccessService access, AuditService audit, SettingsService settings)
{
    public async Task<PagedResult<AgentListItem>> ListAgentsAsync(string? search, UserStatus? status, Guid? cohortId, int page, int pageSize, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.UsersView, ct);
        var q = await access.VisibleAgentsAsync(me, Permissions.UsersView, ct);
        if (status is not null) q = q.Where(u => u.Status == status);
        if (cohortId is not null) q = q.Where(u => db.Enrolments.Any(e => e.UserId == u.Id && e.CohortId == cohortId));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLower();
            q = q.Where(u => u.FullName.ToLower().Contains(s) || (u.Email != null && u.Email.Contains(s)) ||
                             (u.MobileE164 != null && u.MobileE164.Contains(s)) || (u.LoginId != null && u.LoginId.Contains(s)));
        }
        pageSize = Math.Clamp(pageSize, 1, 200);
        page = Math.Max(page, 1);
        var total = await q.CountAsync(ct);
        var now = clock.UtcNow;
        var items = await q.OrderBy(u => u.FullName).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(u => new
            {
                u,
                Enrolment = db.Enrolments.Where(e => e.UserId == u.Id).OrderByDescending(e => e.EnrolledAt)
                    .Select(e => new { e.CohortId, e.Cohort!.Name }).FirstOrDefault(),
            })
            .AsNoTracking().ToListAsync(ct);
        return new PagedResult<AgentListItem>(items.Select(x => new AgentListItem(
            x.u.Id, x.u.FullName, x.u.MobileE164, x.u.Email, x.u.LoginId, x.u.Status.ToString(), x.u.Locale,
            x.Enrolment?.CohortId, x.Enrolment?.Name, x.u.CreatedAt, x.u.LastLoginAt, x.u.LockedUntil > now)).ToList(), total, page, pageSize);
    }

    public async Task<AgentDetail> GetAgentAsync(Guid agentId, CancellationToken ct = default)
    {
        var agent = await access.RequireAgentAsync(current.RequireUserId(), Permissions.UsersView, agentId, ct);
        var profile = await db.AgentProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == agentId, ct);
        var enrolment = await db.Enrolments.AsNoTracking().Include(e => e.Cohort).Where(e => e.UserId == agentId)
            .OrderByDescending(e => e.EnrolledAt).FirstOrDefaultAsync(ct);
        return new AgentDetail(agent.Id, agent.FullName, agent.MobileE164, agent.Email, agent.LoginId, agent.Status.ToString(), agent.Locale,
            agent.MustChangePassword, agent.CreatedAt, agent.LastLoginAt, agent.LockedUntil,
            profile is null ? null : MeService.ToDto(profile), enrolment?.CohortId, enrolment?.Cohort?.Name);
    }

    public async Task<IssuedCredentials> CreateAgentAsync(CreateAgentRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequireCohortAsync(me, Permissions.UsersCreate, req.CohortId, ct);
        var ids = await ValidateNewIdentifiersAsync(req.FullName, req.Mobile, req.Email, req.LoginId, ct);
        if (!await db.Cohorts.AnyAsync(c => c.Id == req.CohortId && !c.IsArchived, ct))
            throw AppException.Validation("cohort.not_found", "Cohort not found.");
        var locale = await ResolveLocaleAsync(req.Locale, ct);

        var (user, creds) = await NewUserAsync(req.FullName.Trim(), UserKind.Agent, ids.Mobile, ids.Email, ids.LoginId, locale, ct);
        if (!string.IsNullOrWhiteSpace(req.City) || !string.IsNullOrWhiteSpace(req.AgencyCode))
            db.AgentProfiles.Add(new AgentProfile { UserId = user.Id, City = req.City?.Trim(), AgencyCode = req.AgencyCode?.Trim(), UpdatedAt = clock.UtcNow });
        await AddAgentRoleAndEnrolmentAsync(user, req.CohortId, ct);
        audit.Record("user.created", "user", user.Id, after: new { user.FullName, user.MobileE164, user.Email, user.LoginId, cohortId = req.CohortId });
        await db.SaveChangesAsync(ct);
        return creds;
    }

    public async Task<IssuedCredentials> CreateStaffAsync(CreateStaffRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.RolesManage, ct);
        var role = await db.Roles.FirstOrDefaultAsync(r => r.Code == req.RoleCode, ct) ?? throw AppException.Validation("role.not_found", "Role not found.");
        if (role.Code == SystemRoles.Agent) throw AppException.Validation("role.invalid", "Use agent creation for agents.");
        if (role.Code == SystemRoles.SuperAdmin && !await access.IsSuperAdminAsync(me, ct))
            throw AppException.Forbidden("role.super_admin_only", "Only a Super Admin can create another Super Admin.");
        if (req.Scope == ScopeType.Cohort && (req.CohortId is null || !await db.Cohorts.AnyAsync(c => c.Id == req.CohortId, ct)))
            throw AppException.Validation("cohort.required", "Choose the cohort this person can see.");
        var ids = await ValidateNewIdentifiersAsync(req.FullName, req.Mobile, req.Email, req.LoginId, ct);
        var (user, creds) = await NewUserAsync(req.FullName.Trim(), UserKind.Staff, ids.Mobile, ids.Email, ids.LoginId, "en", ct);
        db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = role.Id, Scope = req.Scope, CohortId = req.Scope == ScopeType.Cohort ? req.CohortId : null, GrantedAt = clock.UtcNow, GrantedBy = me });
        audit.Record("user.created", "user", user.Id, after: new { user.FullName, user.Email, role = role.Code, req.Scope, req.CohortId });
        await db.SaveChangesAsync(ct);
        return creds;
    }

    public async Task ChangeStatusAsync(Guid userId, ChangeStatusRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        if (string.IsNullOrWhiteSpace(req.Reason)) throw AppException.Validation("reason.required", "A reason is required.");
        var user = await RequireManageableUserAsync(me, userId, ct);
        if (userId == me) throw AppException.Validation("status.self", "You cannot change your own status.");
        if (await access.IsSuperAdminAsync(userId, ct) && !await access.IsSuperAdminAsync(me, ct))
            throw AppException.Forbidden("status.super_admin", "A Super Admin cannot be suspended by another role.");
        if (req.Status == UserStatus.Invited) throw AppException.Validation("status.invalid", "An account cannot be set back to Invited.");
        if (user.Status == UserStatus.Deactivated) throw AppException.Conflict("status.deactivated", "A deactivated account cannot be changed.");
        var allowed = (user.Status, req.Status) switch
        {
            (UserStatus.Invited, UserStatus.Suspended) => true,
            (UserStatus.Active, UserStatus.Suspended) => true,
            (UserStatus.Suspended, UserStatus.Active) => true,
            (_, UserStatus.Deactivated) => true,
            _ => false,
        };
        if (!allowed) throw AppException.Conflict("status.transition", $"Cannot change status from {user.Status} to {req.Status}.");
        var before = user.Status;
        // Reactivating someone who never set a password returns them to Invited.
        user.Status = req.Status == UserStatus.Active && user.MustChangePassword ? UserStatus.Invited : req.Status;
        user.SecurityStamp++;
        if (req.Status != UserStatus.Active) await RevokeAllSessionsAsync(userId, "status_" + req.Status.ToString().ToLower(), ct);
        audit.Record("user.status_changed", "user", userId, req.Reason, new { status = before.ToString() }, new { status = user.Status.ToString() });
        await db.SaveChangesAsync(ct);
    }

    public async Task<IssuedCredentials> ResetPasswordAsync(Guid userId, string reason, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        if (string.IsNullOrWhiteSpace(reason)) throw AppException.Validation("reason.required", "A reason is required.");
        var user = await RequireManageableUserAsync(me, userId, ct);
        if (await access.IsSuperAdminAsync(userId, ct) && !await access.IsSuperAdminAsync(me, ct))
            throw AppException.Forbidden("reset.super_admin", "Only a Super Admin can reset a Super Admin's password.");
        if (user.Status == UserStatus.Deactivated) throw AppException.Conflict("status.deactivated", "This account is deactivated.");
        var temp = passwords.GenerateTemporary();
        var days = await settings.GetIntAsync("auth.temp_password_days", ct);
        user.PasswordHash = passwords.Hash(temp);
        user.MustChangePassword = true;
        user.TemporaryPasswordExpiresAt = clock.UtcNow.AddDays(days);
        user.LockedUntil = null;
        user.FailedLoginCount = 0;
        user.SecurityStamp++;
        await RevokeAllSessionsAsync(userId, "password_reset", ct);
        audit.Record("user.password_reset", "user", userId, reason);
        await db.SaveChangesAsync(ct);
        return new IssuedCredentials(user.Id, user.FullName, user.MobileE164 ?? user.Email ?? user.LoginId ?? "", temp, user.TemporaryPasswordExpiresAt.Value);
    }

    public async Task UnlockAsync(Guid userId, string reason, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        if (string.IsNullOrWhiteSpace(reason)) throw AppException.Validation("reason.required", "A reason is required.");
        var user = await RequireManageableUserAsync(me, userId, ct);
        var before = user.LockedUntil;
        user.LockedUntil = null;
        user.FailedLoginCount = 0;
        user.FirstFailedLoginAt = null;
        audit.Record("user.unlocked", "user", userId, reason, new { lockedUntil = before }, new { lockedUntil = (DateTimeOffset?)null });
        await db.SaveChangesAsync(ct);
    }

    public async Task ResetMfaAsync(Guid userId, string reason, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        if (!await access.IsSuperAdminAsync(me, ct)) throw AppException.Forbidden("mfa.reset_super_admin_only", "Only a Super Admin can reset an authenticator.");
        if (string.IsNullOrWhiteSpace(reason)) throw AppException.Validation("reason.required", "A reason is required.");
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct) ?? throw AppException.NotFound("User");
        user.MfaEnabled = false;
        user.MfaSecretProtected = null;
        user.SecurityStamp++;
        await RevokeAllSessionsAsync(userId, "mfa_reset", ct);
        audit.Record("user.mfa_reset", "user", userId, reason);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Agents need users.manage within scope; staff accounts need roles.manage.</summary>
    private async Task<User> RequireManageableUserAsync(Guid me, Guid userId, CancellationToken ct)
    {
        var target = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct) ?? throw AppException.NotFound("User");
        if (target.Kind == UserKind.Agent)
        {
            await access.RequireAgentAsync(me, Permissions.UsersManage, userId, ct);
            return target;
        }
        await access.RequirePermissionAsync(me, Permissions.RolesManage, ct);
        return target;
    }

    internal async Task<(string? Mobile, string? Email, string? LoginId)> ValidateNewIdentifiersAsync(string? fullName, string? mobile, string? email, string? loginId, CancellationToken ct)
    {
        var errors = ValidateIdentifierFormat(fullName, mobile, email, loginId, out var m, out var e, out var l);
        if (errors.Count > 0) throw AppException.Validation("user.invalid", "Please correct the highlighted fields.", errors);
        var dup = await FindDuplicatesAsync(m, e, l, ct);
        if (dup.Count > 0) throw AppException.Conflict("user.duplicate", "Another account already uses these details.", dup);
        return (m, e, l);
    }

    internal static Dictionary<string, string> ValidateIdentifierFormat(string? fullName, string? mobile, string? email, string? loginId, out string? m, out string? e, out string? l)
    {
        var errors = new Dictionary<string, string>();
        m = Identifiers.NormaliseIndianMobile(mobile);
        e = Identifiers.NormaliseEmail(email);
        l = Identifiers.NormaliseLoginId(loginId);
        if (string.IsNullOrWhiteSpace(fullName) || fullName.Trim().Length < 2) errors["fullName"] = "Name is required.";
        else if (fullName.Trim().Length > 120) errors["fullName"] = "Name is too long.";
        if (!string.IsNullOrWhiteSpace(mobile) && m is null) errors["mobile"] = "Enter a valid 10-digit Indian mobile number.";
        if (!string.IsNullOrWhiteSpace(email) && e is null) errors["email"] = "Enter a valid email address.";
        if (!string.IsNullOrWhiteSpace(loginId) && l is null) errors["loginId"] = "Login ID must be 3 to 40 letters, numbers, dots, dashes or underscores.";
        if (string.IsNullOrWhiteSpace(mobile) && string.IsNullOrWhiteSpace(email) && string.IsNullOrWhiteSpace(loginId))
            errors["identifier"] = "Give at least one of mobile, email or login ID.";
        return errors;
    }

    internal async Task<Dictionary<string, string>> FindDuplicatesAsync(string? m, string? e, string? l, CancellationToken ct)
    {
        var dup = new Dictionary<string, string>();
        if (m is not null && await db.Users.AnyAsync(u => u.MobileE164 == m, ct)) dup["mobile"] = "Mobile number already in use.";
        if (e is not null && await db.Users.AnyAsync(u => u.Email == e, ct)) dup["email"] = "Email already in use.";
        if (l is not null && await db.Users.AnyAsync(u => u.LoginId == l, ct)) dup["loginId"] = "Login ID already in use.";
        return dup;
    }

    internal async Task<(User, IssuedCredentials)> NewUserAsync(string fullName, UserKind kind, string? mobile, string? email, string? loginId, string locale, CancellationToken ct)
    {
        var temp = passwords.GenerateTemporary();
        var days = await settings.GetIntAsync("auth.temp_password_days", ct);
        var now = clock.UtcNow;
        var user = new User
        {
            FullName = fullName,
            Kind = kind,
            MobileE164 = mobile,
            Email = email,
            LoginId = loginId,
            PasswordHash = passwords.Hash(temp),
            MustChangePassword = true,
            TemporaryPasswordExpiresAt = now.AddDays(days),
            Status = UserStatus.Invited,
            Locale = locale,
            CreatedAt = now,
            CreatedBy = current.UserId,
        };
        db.Users.Add(user);
        return (user, new IssuedCredentials(user.Id, fullName, mobile ?? email ?? loginId!, temp, user.TemporaryPasswordExpiresAt.Value));
    }

    internal async Task AddAgentRoleAndEnrolmentAsync(User user, Guid cohortId, CancellationToken ct)
    {
        var agentRole = await db.Roles.FirstAsync(r => r.Code == SystemRoles.Agent, ct);
        db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = agentRole.Id, Scope = ScopeType.Own, GrantedAt = clock.UtcNow, GrantedBy = current.UserId });
        db.Enrolments.Add(new Enrolment { UserId = user.Id, CohortId = cohortId, Status = EnrolmentStatus.Active, EnrolledAt = clock.UtcNow });
    }

    internal async Task<string> ResolveLocaleAsync(string? locale, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(locale)) return "en";
        var code = locale.Trim().ToLowerInvariant();
        return await db.Languages.AnyAsync(l => l.Code == code, ct) ? code : "en";
    }

    private async Task RevokeAllSessionsAsync(Guid userId, string reason, CancellationToken ct)
    {
        var rows = await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null).ToListAsync(ct);
        foreach (var r in rows) { r.RevokedAt = clock.UtcNow; r.RevokedReason = reason; }
    }
}
