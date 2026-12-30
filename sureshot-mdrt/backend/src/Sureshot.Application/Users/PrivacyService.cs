using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Platform;

namespace Sureshot.Application.Users;

public record CreatePrivacyRequest(PrivacyRequestKind Kind, string? Details);
public record DecidePrivacyRequest(bool Approve, string? Note);
public record PrivacyRequestDto(Guid Id, Guid UserId, string? UserName, PrivacyRequestKind Kind, string? Details, PrivacyRequestStatus Status, DateTimeOffset RequestedAt,
    DateTimeOffset DueAt, bool Overdue, DateTimeOffset? DecidedAt, string? DecisionNote, DateTimeOffset? DownloadUntil, bool CanDownload);

/// <summary>
/// Data-subject requests under the DPDP Act: a person asks for a copy of their data, its deletion or a correction; staff with
/// privacy.requests decide within privacy.response_days. Deletion erases personal details and private data, and anonymises the
/// programme records that must be kept (reports, verified business, audit trail). Every step is audited.
/// </summary>
public class PrivacyService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit, SettingsService settings,
    NotificationService notifications)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true, Converters = { new JsonStringEnumConverter() }, ReferenceHandler = ReferenceHandler.IgnoreCycles,
    };

    public async Task<PrivacyRequestDto> CreateAsync(CreatePrivacyRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        if (!Enum.IsDefined(req.Kind)) throw AppException.Validation("privacy.kind", "Choose export, deletion or correction.");
        if (req.Kind == PrivacyRequestKind.Correction && string.IsNullOrWhiteSpace(req.Details))
            throw AppException.Validation("privacy.details", "Say what needs correcting.");
        if (await db.PrivacyRequests.AnyAsync(r => r.UserId == me && r.Kind == req.Kind && r.Status == PrivacyRequestStatus.Pending, ct))
            throw AppException.Conflict("privacy.pending", "You already have a request of this kind waiting.");
        var now = clock.UtcNow;
        var r = new PrivacyRequest
        {
            UserId = me, Kind = req.Kind, Details = string.IsNullOrWhiteSpace(req.Details) ? null : req.Details.Trim()[..Math.Min(req.Details.Trim().Length, 1000)],
            Status = PrivacyRequestStatus.Pending, RequestedAt = now, DueAt = now.AddDays(await settings.GetIntAsync("privacy.response_days", ct)),
        };
        db.PrivacyRequests.Add(r);
        audit.Record("privacy.requested", "privacy_request", r.Id, after: new { r.Kind });
        await db.SaveChangesAsync(ct);
        return ToDto(r, null);
    }

    public async Task<List<PrivacyRequestDto>> MineAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var rows = await db.PrivacyRequests.AsNoTracking().Where(r => r.UserId == me).OrderByDescending(r => r.RequestedAt).ToListAsync(ct);
        return rows.Select(r => ToDto(r, null)).ToList();
    }

    public async Task<PrivacyRequestDto> CancelAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var r = await db.PrivacyRequests.FirstOrDefaultAsync(x => x.Id == id && x.UserId == me, ct) ?? throw AppException.NotFound("Request");
        if (r.Status != PrivacyRequestStatus.Pending) throw AppException.Conflict("privacy.decided", "This request was already decided.");
        r.Status = PrivacyRequestStatus.Cancelled; r.DecidedAt = clock.UtcNow; r.DecidedBy = me;
        audit.Record("privacy.cancelled", "privacy_request", r.Id);
        await db.SaveChangesAsync(ct);
        return ToDto(r, null);
    }

    /// <summary>The person's own data as JSON, for a completed export request that is still inside its download window.</summary>
    public async Task<byte[]> DownloadAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var r = await db.PrivacyRequests.FirstOrDefaultAsync(x => x.Id == id && x.UserId == me, ct) ?? throw AppException.NotFound("Request");
        if (r.Kind != PrivacyRequestKind.Export || r.Status != PrivacyRequestStatus.Completed || r.DownloadUntil < clock.UtcNow)
            throw AppException.Conflict("privacy.not_ready", "There is no export ready to download.");
        r.Downloads++;
        audit.Record("privacy.export_downloaded", "privacy_request", r.Id);
        await db.SaveChangesAsync(ct);
        return JsonSerializer.SerializeToUtf8Bytes(await CollectAsync(me, ct), Json);
    }

    public async Task<List<PrivacyRequestDto>> ListAsync(PrivacyRequestStatus? status, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.PrivacyRequests, ct);
        var rows = await db.PrivacyRequests.AsNoTracking().Where(r => status == null || r.Status == status).OrderBy(r => r.DueAt)
            .Join(db.Users, r => r.UserId, u => u.Id, (r, u) => new { r, u.FullName }).Take(500).ToListAsync(ct);
        return rows.Select(x => ToDto(x.r, x.FullName)).ToList();
    }

    public async Task<PrivacyRequestDto> DecideAsync(Guid id, DecidePrivacyRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.PrivacyRequests, ct);
        var r = await db.PrivacyRequests.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Request");
        if (r.Status != PrivacyRequestStatus.Pending) throw AppException.Conflict("privacy.decided", "This request was already decided.");
        if (!req.Approve && string.IsNullOrWhiteSpace(req.Note)) throw AppException.Validation("privacy.reason", "Give the reason for rejecting the request.");
        var now = clock.UtcNow;
        if (req.Approve && r.Kind == PrivacyRequestKind.Deletion)
        {
            if (r.UserId == me) throw AppException.Forbidden("privacy.self", "Someone else must approve the deletion of your own account.");
            if (await access.IsSuperAdminAsync(r.UserId, ct)) throw AppException.Conflict("privacy.owner", "Transfer ownership before the Super Admin account can be deleted.");
            await EraseAsync(r.UserId, ct);
        }
        r.Status = req.Approve ? PrivacyRequestStatus.Completed : PrivacyRequestStatus.Rejected;
        r.DecidedBy = me; r.DecidedAt = now; r.DecisionNote = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim();
        if (req.Approve && r.Kind == PrivacyRequestKind.Export) r.DownloadUntil = now.AddDays(await settings.GetIntAsync("privacy.export_days", ct));
        audit.Record(req.Approve ? "privacy.completed" : "privacy.rejected", "privacy_request", r.Id, r.DecisionNote, after: new { r.Kind, r.UserId });
        if (r.Kind != PrivacyRequestKind.Deletion || !req.Approve)
            notifications.Notify(r.UserId, "privacy", req.Approve ? "Your data request is complete" : "Your data request was not approved",
                r.DecisionNote ?? (r.Kind == PrivacyRequestKind.Export ? "Your data is ready to download in Settings." : "Your request has been handled."), "/more/privacy");
        await db.SaveChangesAsync(ct);
        var name = await db.Users.Where(u => u.Id == r.UserId).Select(u => u.FullName).FirstOrDefaultAsync(ct);
        return ToDto(r, name);
    }

    /// <summary>Erases personal details and private data. Programme records stay, linked to an anonymous account.</summary>
    private async Task EraseAsync(Guid userId, CancellationToken ct)
    {
        var u = await db.Users.Include(x => x.AgentProfile).FirstAsync(x => x.Id == userId, ct);
        u.FullName = "Deleted user";
        u.MobileE164 = null; u.Email = null; u.LoginId = "deleted-" + u.Id.ToString("N")[..12];
        u.PasswordHash = ""; u.MfaSecretProtected = null; u.MfaEnabled = false; u.MustChangePassword = false;
        u.Status = UserStatus.Deactivated; u.SecurityStamp++;
        if (u.AgentProfile is not null) db.AgentProfiles.Remove(u.AgentProfile);
        var now = clock.UtcNow;
        await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now).SetProperty(t => t.RevokedReason, "erased"), ct);
        await db.PrivateMotivations.Where(x => x.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Devices.Where(x => x.UserId == userId).ExecuteDeleteAsync(ct);
        await db.UserPreferences.Where(x => x.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Notifications.Where(x => x.UserId == userId).ExecuteDeleteAsync(ct);
        await db.RolePlaySessions.Where(x => x.UserId == userId).ExecuteDeleteAsync(ct);
        await db.VoiceReports.Where(x => x.UserId == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(v => v.Transcript, "").SetProperty(v => v.ExtractedNote, (string?)null), ct);
        var files = await db.StoredFiles.Where(f => f.OwnerId == userId && f.DeletedAt == null && (f.Purpose == "voice" || f.Purpose == "evidence")).ToListAsync(ct);
        foreach (var f in files) f.DeletedAt = now;
        audit.Record("privacy.erased", "user", userId, after: new { filesMarkedDeleted = files.Count });
    }

    private async Task<object> CollectAsync(Guid userId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().Where(u => u.Id == userId)
            .Select(u => new { u.Id, u.FullName, u.MobileE164, u.Email, u.LoginId, u.Locale, u.Status, u.CreatedAt, u.LastLoginAt }).FirstAsync(ct);
        var enrolments = await db.Enrolments.AsNoTracking().Where(e => e.UserId == userId)
            .Select(e => new { e.Id, e.CohortId, Cohort = e.Cohort!.Name, e.Status, e.EnrolledAt }).ToListAsync(ct);
        var enrolIds = enrolments.Select(e => e.Id).ToList();
        var attempts = await db.AssessmentAttempts.AsNoTracking().Where(a => a.UserId == userId).ToListAsync(ct);
        var attemptIds = attempts.Select(a => a.Id).ToList();
        return new
        {
            exportedAt = clock.UtcNow,
            note = "Your personal data held by SURESHOT MDRT. Figures you reported are shown as reported; verification status is shown where it applies.",
            profile = user,
            agentProfile = await db.AgentProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId, ct),
            enrolments,
            consents = await db.ConsentAcceptances.AsNoTracking().Where(c => c.UserId == userId).ToListAsync(ct),
            assessmentAttempts = attempts,
            assessmentAnswers = await db.Answers.AsNoTracking().Where(a => attemptIds.Contains(a.AttemptId)).ToListAsync(ct),
            goals = await db.GoalVersions.AsNoTracking().Where(g => enrolIds.Contains(g.EnrolmentId)).ToListAsync(ct),
            dailyReports = await db.DailyReports.AsNoTracking().Where(r => enrolIds.Contains(r.EnrolmentId)).OrderBy(r => r.Date).ToListAsync(ct),
            tasks = await db.TaskEntries.AsNoTracking().Where(t => enrolIds.Contains(t.EnrolmentId)).ToListAsync(ct),
            leave = await db.LeaveRequests.AsNoTracking().Where(l => enrolIds.Contains(l.EnrolmentId)).ToListAsync(ct),
            business = await db.BusinessEntries.AsNoTracking().Where(b => enrolIds.Contains(b.EnrolmentId)).ToListAsync(ct),
            lessons = await db.LessonProgress.AsNoTracking().Where(p => p.UserId == userId).ToListAsync(ct),
            webinars = await db.WebinarRegistrations.AsNoTracking().Where(r => r.UserId == userId).ToListAsync(ct),
            queries = await db.MentorQueries.AsNoTracking().Where(q => q.AgentId == userId)
                .Select(q => new { q.Number, q.Category, q.Subject, q.Status, q.CreatedAt, Messages = q.Messages.Where(m => !m.Internal).Select(m => new { m.AuthorId, m.Body, m.At }) })
                .ToListAsync(ct),
            posts = await db.Posts.AsNoTracking().Where(p => p.AuthorId == userId).ToListAsync(ct),
            comments = await db.PostComments.AsNoTracking().Where(c => c.AuthorId == userId).ToListAsync(ct),
            developmentPlan = await db.DevelopmentPlans.AsNoTracking().FirstOrDefaultAsync(p => p.AgentId == userId, ct),
            privateMotivations = await db.PrivateMotivations.AsNoTracking().Where(m => m.UserId == userId).ToListAsync(ct),
            practiceSessions = await db.RolePlaySessions.AsNoTracking().Where(s => s.UserId == userId).ToListAsync(ct),
            voiceReports = await db.VoiceReports.AsNoTracking().Where(v => v.UserId == userId).ToListAsync(ct),
            achievements = await db.AgentAchievements.AsNoTracking().Where(a => a.UserId == userId).ToListAsync(ct),
            notices = await db.Notices.AsNoTracking().Where(n => n.AgentId == userId).ToListAsync(ct),
            preferences = await db.UserPreferences.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId, ct),
        };
    }

    private PrivacyRequestDto ToDto(PrivacyRequest r, string? name)
    {
        var now = clock.UtcNow;
        return new PrivacyRequestDto(r.Id, r.UserId, name, r.Kind, r.Details, r.Status, r.RequestedAt, r.DueAt, r.Status == PrivacyRequestStatus.Pending && r.DueAt < now,
            r.DecidedAt, r.DecisionNote, r.DownloadUntil,
            r.Kind == PrivacyRequestKind.Export && r.Status == PrivacyRequestStatus.Completed && r.DownloadUntil > now);
    }
}
