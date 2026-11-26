using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Auth;
using Sureshot.Domain.Daily;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Programme;

namespace Sureshot.Application.Common;

public record NotificationDto(Guid Id, string Kind, string Title, string Body, string? Link, DateTimeOffset CreatedAt, bool Read);
public record NotificationList(int Unread, List<NotificationDto> Items);
public record BroadcastRequest(Guid? CohortId, string Title, string Body, string? Link);

/// <summary>Sends a push message once a push provider is configured. The default does nothing; in-app notifications always work.</summary>
public interface IPushSender
{
    Task SendAsync(Guid userId, string title, string body, string? link, CancellationToken ct);
}

public sealed class NoPushSender : IPushSender
{
    public Task SendAsync(Guid userId, string title, string body, string? link, CancellationToken ct) => Task.CompletedTask;
}

public class NotificationService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit)
{
    /// <summary>Queues an in-app notification in the current unit of work.</summary>
    public void Notify(Guid userId, string kind, string title, string body, string? link = null, string? dedupKey = null) =>
        db.Notifications.Add(new Notification { UserId = userId, Kind = kind, Title = title, Body = body, Link = link, DedupKey = dedupKey, CreatedAt = clock.UtcNow });

    public async Task<NotificationList> ListMineAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var unread = await db.Notifications.CountAsync(n => n.UserId == me && n.ReadAt == null, ct);
        var items = await db.Notifications.AsNoTracking().Where(n => n.UserId == me).OrderByDescending(n => n.CreatedAt).Take(50)
            .Select(n => new NotificationDto(n.Id, n.Kind, n.Title, n.Body, n.Link, n.CreatedAt, n.ReadAt != null)).ToListAsync(ct);
        return new NotificationList(unread, items);
    }

    public async Task MarkReadAsync(Guid? id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var now = clock.UtcNow;
        await db.Notifications.Where(n => n.UserId == me && n.ReadAt == null && (id == null || n.Id == id))
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now), ct);
    }

    public async Task<int> BroadcastAsync(BroadcastRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.NotifySend, ct);
        if (string.IsNullOrWhiteSpace(req.Title) || string.IsNullOrWhiteSpace(req.Body)) throw AppException.Validation("broadcast.invalid", "Add a title and a message.");
        var agents = await access.VisibleAgentsAsync(me, Permissions.NotifySend, ct);
        if (req.CohortId is { } cid) agents = agents.Where(u => db.Enrolments.Any(e => e.UserId == u.Id && e.CohortId == cid && e.Status == EnrolmentStatus.Active));
        var ids = await agents.Where(u => u.Status == UserStatus.Active).Select(u => u.Id).ToListAsync(ct);
        foreach (var id in ids) Notify(id, "announcement", req.Title.Trim(), req.Body.Trim(), req.Link);
        audit.Record("notification.broadcast", "cohort", req.CohortId, after: new { req.Title, recipients = ids.Count });
        await db.SaveChangesAsync(ct);
        return ids.Count;
    }
}
