using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Application.Engagement;
using Sureshot.Application.Programme;
using Sureshot.Domain.Engagement;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Learning;
using Sureshot.Domain.Programme;

namespace Sureshot.Application.Learning;

public record WebinarCard(Guid Id, string Title, string Description, WebinarKind Kind, string? Category, string Trainer, string Locale, DateTimeOffset StartsAt,
    DateTimeOffset EndsAt, string TimeZone, string Provider, WebinarStatus Status, bool Mandatory, int? Capacity, int Registered, bool RegistrationRequired,
    bool IsRegistered, bool Attended, string? JoinUrl, bool CanJoin, string? RecordingUrl, Guid? RecordingFileId, string? Resources, Guid? QuizLessonId,
    int? MyRating, Guid? SeriesId);
public record SaveWebinarRequest(string Title, string? Description, WebinarKind Kind, string? Category, string Trainer, Guid? TrainerUserId, string? Locale,
    DateTimeOffset StartsAt, DateTimeOffset EndsAt, string? TimeZone, string? Provider, string? JoinUrl, Guid? CohortId, List<Guid>? GroupIds, List<string>? Locales,
    List<Guid>? AgentIds, int? Capacity, bool RegistrationRequired, bool Mandatory, int? MinAttendanceMinutes, Guid? QuizLessonId,
    /// <summary>For a new session: also create this many following weekly sessions (the fixed weekly calendar).</summary>
    int? RepeatWeeks);
public record WebinarAdminRow(WebinarCard Card, int Attended, double? AverageRating, string? JoinUrl);
public record RegistrantRow(Guid UserId, string Name, string? Mobile, DateTimeOffset RegisteredAt, bool Cancelled, DateTimeOffset? JoinedAt, int? MinutesPresent,
    bool Attended, AttendanceSource Source, string? CorrectionReason, int? Rating, string? Feedback);
public record AttendanceMark(Guid UserId, bool Attended, int? MinutesPresent);
public record AttendanceRequest(List<AttendanceMark> Marks, AttendanceSource Source, string? Reason);
public record RecordingRequest(string? RecordingUrl, Guid? RecordingFileId, string? Resources);
public record WebinarFeedbackRequest(int Rating, string? Comment);
public record CancelWebinarRequest(string Reason);

/// <summary>Webinars and live training (prompt 12, blueprint FR-LEARN-002/003, AD18/AD19).</summary>
public class WebinarService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit, SettingsService settings,
    NotificationService notifications, DeliveryService deliveries)
{
    // ----- agent -----

    public async Task<List<WebinarCard>> UpcomingAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var now = clock.UtcNow;
        var list = await VisibleAsync(me, db.Webinars.Where(w => w.EndsAt >= now.AddHours(-2) && w.Status != WebinarStatus.Cancelled), ct);
        return await CardsAsync(list.OrderBy(w => w.StartsAt).Take(50).ToList(), me, ct);
    }

    /// <summary>Past sessions the agent could attend: attendance history and recordings.</summary>
    public async Task<List<WebinarCard>> HistoryAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var now = clock.UtcNow;
        var list = await VisibleAsync(me, db.Webinars.Where(w => w.EndsAt < now && w.Status != WebinarStatus.Cancelled), ct);
        return await CardsAsync(list.OrderByDescending(w => w.StartsAt).Take(100).ToList(), me, ct);
    }

    public async Task<WebinarCard> GetAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var w = await RequireVisibleAsync(me, id, ct);
        return (await CardsAsync(new() { w }, me, ct)).Single();
    }

    public async Task<WebinarCard> RegisterAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var w = await RequireVisibleAsync(me, id, ct);
        if (w.Status is WebinarStatus.Cancelled or WebinarStatus.Completed || w.EndsAt <= clock.UtcNow)
            throw AppException.Conflict("webinar.closed", "Registration for this session is closed.");
        var reg = await db.WebinarRegistrations.FirstOrDefaultAsync(r => r.WebinarId == id && r.UserId == me, ct);
        if (reg is { CancelledAt: null }) return await GetAsync(id, ct);
        if (w.Capacity is { } cap && await db.WebinarRegistrations.CountAsync(r => r.WebinarId == id && r.CancelledAt == null, ct) >= cap)
            throw AppException.Conflict("webinar.full", "This session is full.");
        if (reg is null) db.WebinarRegistrations.Add(new WebinarRegistration { WebinarId = id, UserId = me, RegisteredAt = clock.UtcNow });
        else { reg.CancelledAt = null; reg.RegisteredAt = clock.UtcNow; }
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task CancelRegistrationAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var reg = await db.WebinarRegistrations.FirstOrDefaultAsync(r => r.WebinarId == id && r.UserId == me && r.CancelledAt == null, ct)
                  ?? throw AppException.NotFound("Registration");
        reg.CancelledAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Gives the join link (from shortly before the start until the end) and records that the agent joined.</summary>
    public async Task<WebinarCard> JoinAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var w = await RequireVisibleAsync(me, id, ct);
        var openMinutes = await settings.GetIntAsync("webinars.join_open_minutes", ct);
        var now = clock.UtcNow;
        if (w.Status == WebinarStatus.Cancelled || now < w.StartsAt.AddMinutes(-openMinutes) || now > w.EndsAt)
            throw AppException.Conflict("webinar.not_open", $"The link opens {openMinutes} minutes before the start.");
        var reg = await db.WebinarRegistrations.FirstOrDefaultAsync(r => r.WebinarId == id && r.UserId == me, ct);
        if (reg is null || reg.CancelledAt is not null)
        {
            if (w.RegistrationRequired) throw AppException.Conflict("webinar.not_registered", "Register for this session first.");
            if (reg is null) { reg = new WebinarRegistration { WebinarId = id, UserId = me, RegisteredAt = now }; db.WebinarRegistrations.Add(reg); }
            reg.CancelledAt = null;
        }
        reg.JoinedAt ??= now;
        if (reg.Source == AttendanceSource.None) reg.Source = AttendanceSource.SelfJoin;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<WebinarCard> FeedbackAsync(Guid id, WebinarFeedbackRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        if (req.Rating is < 1 or > 5) throw AppException.Validation("webinar.rating", "Choose a rating from 1 to 5.");
        var reg = await db.WebinarRegistrations.FirstOrDefaultAsync(r => r.WebinarId == id && r.UserId == me && (r.Attended || r.JoinedAt != null), ct)
                  ?? throw AppException.Conflict("webinar.not_attended", "Feedback opens once you have joined the session.");
        reg.Rating = req.Rating;
        reg.Feedback = string.IsNullOrWhiteSpace(req.Comment) ? null : req.Comment.Trim()[..Math.Min(1000, req.Comment.Trim().Length)];
        reg.FeedbackAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    private async Task<Webinar> RequireVisibleAsync(Guid me, Guid id, CancellationToken ct)
    {
        var list = await VisibleAsync(me, db.Webinars.Where(w => w.Id == id), ct);
        return list.SingleOrDefault() ?? throw AppException.NotFound("Webinar");
    }

    /// <summary>Sessions whose audience includes this agent: cohort, groups, languages and named agents.</summary>
    private async Task<List<Webinar>> VisibleAsync(Guid me, IQueryable<Webinar> q, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().Where(u => u.Id == me).Select(u => new { u.Locale, u.Kind }).FirstAsync(ct);
        var rows = await q.AsNoTracking().ToListAsync(ct);
        if (user.Kind != UserKind.Agent) return rows;
        var cohorts = await db.Enrolments.Where(e => e.UserId == me && e.Status == EnrolmentStatus.Active).Select(e => e.CohortId).ToListAsync(ct);
        var groups = await db.GroupMembers.Where(m => m.UserId == me).Select(m => m.GroupId).ToListAsync(ct);
        return rows.Where(w => InAudience(w, me, cohorts, groups, user.Locale)).ToList();
    }

    public static bool InAudience(Webinar w, Guid userId, ICollection<Guid> cohortIds, ICollection<Guid> groupIds, string locale) =>
        (w.AgentIds.Count == 0 || w.AgentIds.Contains(userId))
        && (w.CohortId is null || cohortIds.Contains(w.CohortId.Value))
        && (w.GroupIds.Count == 0 || w.GroupIds.Any(groupIds.Contains))
        && (w.Locales.Count == 0 || w.Locales.Contains(locale))
        && (w.AgentIds.Count > 0 || cohortIds.Count > 0);

    private async Task<List<WebinarCard>> CardsAsync(List<Webinar> list, Guid me, CancellationToken ct)
    {
        var ids = list.Select(w => w.Id).ToList();
        var counts = await db.WebinarRegistrations.Where(r => ids.Contains(r.WebinarId) && r.CancelledAt == null).GroupBy(r => r.WebinarId)
            .Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        var mine = await db.WebinarRegistrations.AsNoTracking().Where(r => ids.Contains(r.WebinarId) && r.UserId == me).ToDictionaryAsync(r => r.WebinarId, ct);
        var openMinutes = await settings.GetIntAsync("webinars.join_open_minutes", ct);
        var now = clock.UtcNow;
        return list.Select(w =>
        {
            mine.TryGetValue(w.Id, out var r);
            var registered = r is { CancelledAt: null };
            var window = w.Status != WebinarStatus.Cancelled && now >= w.StartsAt.AddMinutes(-openMinutes) && now <= w.EndsAt;
            var canJoin = window && (registered || !w.RegistrationRequired);
            return new WebinarCard(w.Id, w.Title, w.Description, w.Kind, w.Category, w.Trainer, w.Locale, w.StartsAt, w.EndsAt, w.TimeZone, w.Provider, w.Status,
                w.Mandatory, w.Capacity, counts.GetValueOrDefault(w.Id), w.RegistrationRequired, registered, r?.Attended ?? false, canJoin ? w.JoinUrl : null, canJoin,
                w.RecordingUrl, w.RecordingFileId, w.Resources, w.QuizLessonId, r?.Rating, w.SeriesId);
        }).ToList();
    }

    // ----- admin -----

    public async Task<List<WebinarAdminRow>> ListAsync(DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.WebinarsManage, ct);
        var f = from ?? clock.UtcNow.AddDays(-30);
        var t = to ?? clock.UtcNow.AddDays(90);
        var rows = await db.Webinars.AsNoTracking().Where(w => w.StartsAt >= f && w.StartsAt <= t).OrderBy(w => w.StartsAt).Take(500).ToListAsync(ct);
        var cohorts = await access.VisibleCohortIdsAsync(me, Permissions.WebinarsManage, ct);
        if (cohorts is not null) rows = rows.Where(w => w.CohortId is null || cohorts.Contains(w.CohortId.Value)).ToList();
        var cards = await CardsAsync(rows, me, ct);
        var ids = rows.Select(w => w.Id).ToList();
        var stats = await db.WebinarRegistrations.Where(r => ids.Contains(r.WebinarId)).GroupBy(r => r.WebinarId)
            .Select(g => new { g.Key, Attended = g.Count(r => r.Attended), Avg = g.Average(r => (double?)r.Rating) }).ToDictionaryAsync(x => x.Key, ct);
        return cards.Select(c => new WebinarAdminRow(c, stats.TryGetValue(c.Id, out var s) ? s.Attended : 0, stats.TryGetValue(c.Id, out var s2) ? s2.Avg : null,
            rows.First(w => w.Id == c.Id).JoinUrl)).ToList();
    }

    public async Task<List<WebinarAdminRow>> SaveAsync(Guid? id, SaveWebinarRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.WebinarsManage, ct);
        if (req.CohortId is { } cid) await access.RequireCohortAsync(me, Permissions.WebinarsManage, cid, ct);
        if (string.IsNullOrWhiteSpace(req.Title) || string.IsNullOrWhiteSpace(req.Trainer)) throw AppException.Validation("webinar.invalid", "Add a title and a trainer.");
        if (req.EndsAt <= req.StartsAt) throw AppException.Validation("webinar.time", "The end must be after the start.");
        if (req.Capacity is < 1) throw AppException.Validation("webinar.capacity", "Capacity must be at least 1, or empty for no limit.");
        if (req.JoinUrl is { Length: > 0 } u && !u.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            throw AppException.Validation("webinar.link", "Meeting links must start with https://.");
        if (req.Category is { Length: > 0 } cat && !AcademyCategories.All.Contains(cat) && !QueryCategories.All.Contains(cat))
            throw AppException.Validation("webinar.category", "Unknown category.");
        if (req.Kind == WebinarKind.OneToOne && (req.AgentIds?.Count ?? 0) != 1) throw AppException.Validation("webinar.one_to_one", "A one-to-one session needs exactly one agent.");
        var now = clock.UtcNow;
        var created = new List<Webinar>();
        if (id is { } wid)
        {
            var w = await db.Webinars.FirstOrDefaultAsync(x => x.Id == wid, ct) ?? throw AppException.NotFound("Webinar");
            var before = new { w.StartsAt, w.EndsAt, w.JoinUrl };
            Apply(w, req);
            w.UpdatedAt = now;
            if (before.StartsAt != w.StartsAt || before.JoinUrl != w.JoinUrl)
                foreach (var uid in await db.WebinarRegistrations.Where(r => r.WebinarId == wid && r.CancelledAt == null).Select(r => r.UserId).ToListAsync(ct))
                    notifications.Notify(uid, "webinar", "Session updated: " + w.Title, $"Now starts {w.StartsAt:dd MMM, HH:mm} UTC. Check the app for the latest details.", $"/learn/webinars/{w.Id}");
            audit.Record("webinar.updated", "webinar", w.Id, before: before, after: new { w.StartsAt, w.EndsAt, w.JoinUrl });
            created.Add(w);
        }
        else
        {
            var weeks = Math.Clamp(req.RepeatWeeks ?? 0, 0, 52);
            Guid? series = weeks > 0 ? Guid.NewGuid() : null;
            for (var i = 0; i <= weeks; i++)
            {
                var w = new Webinar { CreatedBy = me, CreatedAt = now, UpdatedAt = now, SeriesId = series };
                Apply(w, req with { StartsAt = req.StartsAt.AddDays(7 * i), EndsAt = req.EndsAt.AddDays(7 * i) });
                db.Webinars.Add(w);
                created.Add(w);
            }
            audit.Record("webinar.created", "webinar", created[0].Id, after: new { req.Title, sessions = created.Count });
        }
        await db.SaveChangesAsync(ct);
        var all = await ListAsync(created.Min(w => w.StartsAt).AddMinutes(-1), created.Max(w => w.StartsAt).AddMinutes(1), ct);
        return all.Where(r => created.Any(w => w.Id == r.Card.Id)).ToList();
    }

    private static void Apply(Webinar w, SaveWebinarRequest r)
    {
        w.Title = r.Title.Trim(); w.Description = r.Description?.Trim() ?? ""; w.Kind = r.Kind; w.Category = string.IsNullOrWhiteSpace(r.Category) ? null : r.Category;
        w.Trainer = r.Trainer.Trim(); w.TrainerUserId = r.TrainerUserId; w.Locale = r.Locale ?? "en"; w.StartsAt = r.StartsAt; w.EndsAt = r.EndsAt;
        w.TimeZone = r.TimeZone ?? "Asia/Kolkata"; w.Provider = r.Provider ?? "meet"; w.JoinUrl = string.IsNullOrWhiteSpace(r.JoinUrl) ? null : r.JoinUrl.Trim();
        w.CohortId = r.CohortId; w.GroupIds = r.GroupIds ?? new(); w.Locales = r.Locales ?? new(); w.AgentIds = r.AgentIds ?? new(); w.Capacity = r.Capacity;
        w.RegistrationRequired = r.RegistrationRequired; w.Mandatory = r.Mandatory; w.MinAttendanceMinutes = r.MinAttendanceMinutes ?? 30; w.QuizLessonId = r.QuizLessonId;
    }

    public async Task CancelAsync(Guid id, CancelWebinarRequest req, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.WebinarsManage, ct);
        if (string.IsNullOrWhiteSpace(req.Reason)) throw AppException.Validation("webinar.reason", "Give a reason; registered agents are told.");
        var w = await db.Webinars.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Webinar");
        w.Status = WebinarStatus.Cancelled; w.UpdatedAt = clock.UtcNow;
        foreach (var uid in await db.WebinarRegistrations.Where(r => r.WebinarId == id && r.CancelledAt == null).Select(r => r.UserId).ToListAsync(ct))
            notifications.Notify(uid, "webinar", "Session cancelled: " + w.Title, req.Reason.Trim(), "/learn/webinars");
        audit.Record("webinar.cancelled", "webinar", id, reason: req.Reason);
        await db.SaveChangesAsync(ct);
    }

    public async Task<List<RegistrantRow>> RegistrantsAsync(Guid id, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.WebinarsManage, ct);
        return await db.WebinarRegistrations.AsNoTracking().Where(r => r.WebinarId == id).Join(db.Users, r => r.UserId, u => u.Id, (r, u) => new { r, u })
            .OrderBy(x => x.u.FullName)
            .Select(x => new RegistrantRow(x.r.UserId, x.u.FullName, x.u.MobileE164, x.r.RegisteredAt, x.r.CancelledAt != null, x.r.JoinedAt, x.r.MinutesPresent,
                x.r.Attended, x.r.Source, x.r.CorrectionReason, x.r.Rating, x.r.Feedback)).ToListAsync(ct);
    }

    /// <summary>
    /// Records attendance from a provider import or by hand. Changing a value that was already recorded is a correction:
    /// it needs a reason and is audited (AD19).
    /// </summary>
    public async Task<int> MarkAttendanceAsync(Guid id, AttendanceRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.WebinarsManage, ct);
        var w = await db.Webinars.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Webinar");
        if (w.StartsAt > clock.UtcNow) throw AppException.Conflict("webinar.not_started", "Attendance can be recorded once the session has started.");
        var regs = await db.WebinarRegistrations.Where(r => r.WebinarId == id).ToDictionaryAsync(r => r.UserId, ct);
        var changed = 0;
        foreach (var m in req.Marks)
        {
            var attended = m.MinutesPresent is { } mins ? mins >= w.MinAttendanceMinutes && m.Attended : m.Attended;
            if (!regs.TryGetValue(m.UserId, out var r))
            {
                r = new WebinarRegistration { WebinarId = id, UserId = m.UserId, RegisteredAt = clock.UtcNow };
                db.WebinarRegistrations.Add(r);
                regs[m.UserId] = r;
            }
            var isCorrection = r.Source is AttendanceSource.ProviderImport or AttendanceSource.Manual && r.Attended != attended;
            if (isCorrection && string.IsNullOrWhiteSpace(req.Reason))
                throw AppException.Validation("attendance.reason", "Changing recorded attendance needs a reason.");
            if (isCorrection)
            {
                audit.Record("webinar.attendance_corrected", "webinar", id, reason: req.Reason, before: new { m.UserId, r.Attended }, after: new { m.UserId, attended });
                r.CorrectedBy = me; r.CorrectionReason = req.Reason!.Trim();
            }
            if (r.Attended != attended || r.MinutesPresent != m.MinutesPresent) changed++;
            r.Attended = attended; r.MinutesPresent = m.MinutesPresent;
            r.Source = req.Source == AttendanceSource.ProviderImport ? AttendanceSource.ProviderImport : AttendanceSource.Manual;
        }
        audit.Record("webinar.attendance_recorded", "webinar", id, after: new { marks = req.Marks.Count, req.Source });
        await db.SaveChangesAsync(ct);
        return changed;
    }

    /// <summary>Marks the session complete; agents who joined through the app and were not otherwise recorded count as attended.</summary>
    public async Task<WebinarAdminRow> CompleteAsync(Guid id, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.WebinarsManage, ct);
        var w = await db.Webinars.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Webinar");
        w.Status = WebinarStatus.Completed; w.UpdatedAt = clock.UtcNow;
        await db.WebinarRegistrations.Where(r => r.WebinarId == id && r.Source == AttendanceSource.SelfJoin && r.JoinedAt != null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Attended, true), ct);
        audit.Record("webinar.completed", "webinar", id);
        await db.SaveChangesAsync(ct);
        return (await ListAsync(w.StartsAt.AddMinutes(-1), w.StartsAt.AddMinutes(1), ct)).First(r => r.Card.Id == id);
    }

    public async Task<WebinarAdminRow> SetRecordingAsync(Guid id, RecordingRequest req, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.WebinarsManage, ct);
        var w = await db.Webinars.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Webinar");
        if (req.RecordingUrl is { Length: > 0 } u && !u.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            throw AppException.Validation("webinar.link", "Recording links must start with https://.");
        var first = w.RecordingUrl is null && w.RecordingFileId is null;
        w.RecordingUrl = string.IsNullOrWhiteSpace(req.RecordingUrl) ? null : req.RecordingUrl.Trim();
        w.RecordingFileId = req.RecordingFileId;
        w.Resources = req.Resources?.Trim();
        w.UpdatedAt = clock.UtcNow;
        if (first && (w.RecordingUrl is not null || w.RecordingFileId is not null))
            foreach (var uid in await db.WebinarRegistrations.Where(r => r.WebinarId == id && r.CancelledAt == null).Select(r => r.UserId).ToListAsync(ct))
                notifications.Notify(uid, "webinar", "Recording ready: " + w.Title, "Watch it again or catch up if you missed it.", $"/learn/webinars/{w.Id}", $"webinar:{w.Id}:recording");
        audit.Record("webinar.recording_set", "webinar", id);
        await db.SaveChangesAsync(ct);
        return (await ListAsync(w.StartsAt.AddMinutes(-1), w.StartsAt.AddMinutes(1), ct)).First(r => r.Card.Id == id);
    }

    /// <summary>Reminders a day before and shortly before each session, to registered agents (or the whole audience for open sessions).</summary>
    public async Task<int> SendRemindersAsync(CancellationToken ct = default)
    {
        var now = clock.UtcNow;
        var soon = await db.Webinars.AsNoTracking().Where(w => w.Status == WebinarStatus.Scheduled && w.StartsAt > now && w.StartsAt <= now.AddHours(24)).ToListAsync(ct);
        var sent = 0;
        foreach (var w in soon)
        {
            var stage = w.StartsAt <= now.AddMinutes(20) ? "start" : w.StartsAt <= now.AddHours(24) && w.StartsAt > now.AddHours(20) ? "day" : null;
            if (stage is null) continue;
            var dedup = $"webinar:{w.Id}:{stage}";
            var done = (await db.Notifications.Where(n => n.DedupKey == dedup).Select(n => n.UserId).ToListAsync(ct)).ToHashSet();
            List<Guid> users;
            if (w.RegistrationRequired)
                users = await db.WebinarRegistrations.Where(r => r.WebinarId == w.Id && r.CancelledAt == null).Select(r => r.UserId).ToListAsync(ct);
            else
            {
                var candidates = await db.Enrolments.Where(e => e.Status == EnrolmentStatus.Active && (w.CohortId == null || e.CohortId == w.CohortId))
                    .Join(db.Users, e => e.UserId, u => u.Id, (e, u) => new { u.Id, u.Locale, e.CohortId }).ToListAsync(ct);
                var members = await db.GroupMembers.Where(m => w.GroupIds.Contains(m.GroupId)).Select(m => new { m.UserId, m.GroupId }).ToListAsync(ct);
                users = candidates.Where(c => InAudience(w, c.Id, new[] { c.CohortId }, members.Where(m => m.UserId == c.Id).Select(m => m.GroupId).ToList(), c.Locale))
                    .Select(c => c.Id).Distinct().ToList();
            }
            foreach (var uid in users.Where(u => !done.Contains(u)))
            {
                var title = stage == "start" ? "Starting soon: " + w.Title : "Tomorrow: " + w.Title;
                await deliveries.SendAsync(uid, NotificationCategory.Reminder, title, $"With {w.Trainer}. Open the app to join.", $"/learn/webinars/{w.Id}",
                    new() { "in_app", "push" }, null, false, null, null, dedup, ct);
                sent++;
            }
        }
        if (sent > 0) await db.SaveChangesAsync(ct);
        return sent;
    }
}
