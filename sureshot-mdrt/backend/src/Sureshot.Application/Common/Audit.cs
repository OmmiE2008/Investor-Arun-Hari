using System.Text.Json;
using Sureshot.Domain.Platform;

namespace Sureshot.Application.Common;

public class AuditService(IAppDbContext db, ICurrentUser current, IClock clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Adds an audit entry to the current unit of work; it is saved with the change it describes.</summary>
    public void Record(string action, string entityType, object? entityId, string? reason = null, object? before = null, object? after = null, Guid? actorOverride = null)
    {
        db.AuditLogs.Add(new AuditLog
        {
            At = clock.UtcNow,
            ActorUserId = actorOverride ?? current.UserId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId?.ToString(),
            Reason = reason,
            BeforeJson = before is null ? null : JsonSerializer.Serialize(before, Json),
            AfterJson = after is null ? null : JsonSerializer.Serialize(after, Json),
            IpAddress = current.IpAddress,
        });
    }
}
