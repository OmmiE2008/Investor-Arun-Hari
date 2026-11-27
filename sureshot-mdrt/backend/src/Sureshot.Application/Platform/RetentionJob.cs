using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Common;
using Sureshot.Application.Files;

namespace Sureshot.Application.Platform;

/// <summary>
/// Deletes personal data once it has served its purpose (DPDP Act storage limitation). Periods are settings under <c>retention.*</c>.
/// Programme records (reports, verified business, audit log, ledgers) are not touched here.
/// </summary>
public class RetentionJob(IAppDbContext db, IClock clock, SettingsService settings, IFileStore store)
{
    public async Task<int> RunAsync(CancellationToken ct = default)
    {
        var now = clock.UtcNow;
        var removed = 0;

        var voiceBefore = DateOnly.FromDateTime(now.UtcDateTime).AddDays(-await settings.GetIntAsync("retention.voice_days", ct));
        foreach (var v in await db.VoiceReports.Where(v => v.Date < voiceBefore).Take(500).ToListAsync(ct))
        {
            if (v.AudioFileId is { } fid && await db.StoredFiles.FirstOrDefaultAsync(f => f.Id == fid && f.DeletedAt == null, ct) is { } file)
            {
                file.DeletedAt = now;
                await store.DeleteAsync(file.StorageKey, ct);
            }
            db.VoiceReports.Remove(v);
            removed++;
        }

        var readBefore = now.AddDays(-await settings.GetIntAsync("retention.notifications_days", ct));
        removed += await db.Notifications.Where(n => n.ReadAt != null && n.CreatedAt < readBefore).ExecuteDeleteAsync(ct);

        var practiceBefore = now.AddDays(-await settings.GetIntAsync("retention.practice_days", ct));
        foreach (var s in await db.RolePlaySessions.Where(s => s.StartedAt < practiceBefore && s.TranscriptDeletedAt == null).Take(500).ToListAsync(ct))
        {
            s.Turns = new();
            s.TranscriptDeletedAt = now;
            removed++;
        }

        var sessionsBefore = now.AddDays(-await settings.GetIntAsync("retention.sessions_days", ct));
        removed += await db.RefreshTokens.Where(t => (t.RevokedAt != null && t.RevokedAt < sessionsBefore) || t.ExpiresAt < sessionsBefore).ExecuteDeleteAsync(ct);

        await db.SaveChangesAsync(ct);
        return removed;
    }
}
