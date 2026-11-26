using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Platform;

namespace Sureshot.Application.Users;

public record SubmitAccessRequest(string FullName, string Mobile, string? Email, string? City, string? AgencyCode, string InviteCode, string? Locale);
public record AccessRequestDto(Guid Id, string FullName, string Mobile, string? Email, string? City, string? AgencyCode, Guid CohortId, string CohortName,
    string Status, DateTimeOffset CreatedAt, DateTimeOffset? DecidedAt, string? DecisionNote);
public record ApproveResult(IssuedCredentials Credentials);

public class AccessRequestService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit, UserAdminService users)
{
    /// <summary>Public endpoint. Always answers the same way so it cannot be used to discover who has an account.</summary>
    public async Task SubmitAsync(SubmitAccessRequest req, CancellationToken ct = default)
    {
        var errors = UserAdminService.ValidateIdentifierFormat(req.FullName, req.Mobile, req.Email, null, out var mobile, out var email, out _);
        if (string.IsNullOrWhiteSpace(req.Mobile)) errors["mobile"] = "Mobile number is required.";
        var code = req.InviteCode?.Trim();
        var cohort = string.IsNullOrEmpty(code) ? null : await db.Cohorts.FirstOrDefaultAsync(c => c.InviteCode == code && !c.IsArchived, ct);
        if (cohort is null) errors["inviteCode"] = "That invite code is not valid. Check it with your programme team.";
        if (errors.Count > 0) throw AppException.Validation("access_request.invalid", "Please correct the highlighted fields.", errors);

        var alreadyUser = await db.Users.AnyAsync(u => u.MobileE164 == mobile || (email != null && u.Email == email), ct);
        var alreadyPending = await db.AccessRequests.AnyAsync(r => r.MobileE164 == mobile && r.Status == AccessRequestStatus.Pending, ct);
        if (alreadyUser || alreadyPending) return;

        db.AccessRequests.Add(new AccessRequest
        {
            FullName = req.FullName.Trim(),
            MobileE164 = mobile!,
            Email = email,
            City = req.City?.Trim(),
            AgencyCode = req.AgencyCode?.Trim(),
            CohortId = cohort!.Id,
            Locale = await users.ResolveLocaleAsync(req.Locale, ct),
            Status = AccessRequestStatus.Pending,
            CreatedAt = clock.UtcNow,
        });
        await db.SaveChangesAsync(ct);
    }

    public async Task<List<AccessRequestDto>> ListAsync(AccessRequestStatus? status, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.UsersApprove, ct);
        var visible = await access.VisibleCohortIdsAsync(me, Permissions.UsersApprove, ct);
        var q = db.AccessRequests.AsNoTracking().AsQueryable();
        if (visible is not null) q = q.Where(r => visible.Contains(r.CohortId));
        if (status is not null) q = q.Where(r => r.Status == status);
        var rows = await q.OrderBy(r => r.Status).ThenByDescending(r => r.CreatedAt).Take(500)
            .Join(db.Cohorts, r => r.CohortId, c => c.Id, (r, c) => new { r, c.Name })
            .ToListAsync(ct);
        return rows.Select(x => new AccessRequestDto(x.r.Id, x.r.FullName, x.r.MobileE164, x.r.Email, x.r.City, x.r.AgencyCode, x.r.CohortId, x.Name,
            x.r.Status.ToString(), x.r.CreatedAt, x.r.DecidedAt, x.r.DecisionNote)).ToList();
    }

    public async Task<IssuedCredentials> ApproveAsync(Guid id, string? note, CancellationToken ct = default)
    {
        var (me, req) = await LoadPendingAsync(id, ct);
        await access.RequireCohortAsync(me, Permissions.UsersCreate, req.CohortId, ct);
        var dup = await users.FindDuplicatesAsync(req.MobileE164, req.Email, null, ct);
        if (dup.Count > 0) throw AppException.Conflict("user.duplicate", "An account with these details already exists. Reject this request.", dup);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var (user, creds) = await users.NewUserAsync(req.FullName, UserKind.Agent, req.MobileE164, req.Email, null, req.Locale, ct);
        if (req.City is not null || req.AgencyCode is not null)
            db.AgentProfiles.Add(new AgentProfile { UserId = user.Id, City = req.City, AgencyCode = req.AgencyCode, UpdatedAt = clock.UtcNow });
        await users.AddAgentRoleAndEnrolmentAsync(user, req.CohortId, ct);
        req.Status = AccessRequestStatus.Approved;
        req.DecidedAt = clock.UtcNow;
        req.DecidedBy = me;
        req.DecisionNote = note;
        req.CreatedUserId = user.Id;
        if (req.Email is not null)
            db.OutboxEmails.Add(new OutboxEmail
            {
                To = req.Email,
                Subject = "Your Sureshot MDRT account is approved",
                Body = $"Hello {req.FullName},\n\nYour access request was approved. Your programme admin will share your temporary password. Sign in with your mobile number and change the password when asked.",
                CreatedAt = clock.UtcNow,
            });
        audit.Record("access_request.approved", "access_request", id, note, after: new { userId = user.Id });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return creds;
    }

    public async Task RejectAsync(Guid id, string reason, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw AppException.Validation("reason.required", "A reason is required.");
        var (me, req) = await LoadPendingAsync(id, ct);
        req.Status = AccessRequestStatus.Rejected;
        req.DecidedAt = clock.UtcNow;
        req.DecidedBy = me;
        req.DecisionNote = reason.Trim();
        if (req.Email is not null)
            db.OutboxEmails.Add(new OutboxEmail
            {
                To = req.Email,
                Subject = "Your Sureshot MDRT access request",
                Body = $"Hello {req.FullName},\n\nYour access request was not approved: {req.DecisionNote}\n\nPlease contact your programme team if you think this is a mistake.",
                CreatedAt = clock.UtcNow,
            });
        audit.Record("access_request.rejected", "access_request", id, reason);
        await db.SaveChangesAsync(ct);
    }

    private async Task<(Guid, AccessRequest)> LoadPendingAsync(Guid id, CancellationToken ct)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.UsersApprove, ct);
        var req = await db.AccessRequests.FirstOrDefaultAsync(r => r.Id == id, ct) ?? throw AppException.NotFound("Request");
        var visible = await access.VisibleCohortIdsAsync(me, Permissions.UsersApprove, ct);
        if (visible is not null && !visible.Contains(req.CohortId)) throw AppException.NotFound("Request");
        if (req.Status != AccessRequestStatus.Pending) throw AppException.Conflict("access_request.decided", "This request has already been decided.");
        return (me, req);
    }
}
