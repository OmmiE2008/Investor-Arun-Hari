using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Domain.Files;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Learning;

namespace Sureshot.Application.Files;

/// <summary>Private object storage (S3 in production, a local folder in development).</summary>
public interface IFileStore
{
    string Name { get; }
    Task PutAsync(string key, Stream content, string contentType, CancellationToken ct);
    Task<Stream?> OpenAsync(string key, CancellationToken ct);
    /// <summary>A direct, expiring link from the store itself, or null when downloads go through the API.</summary>
    string? PresignedUrl(string key, string fileName, string contentType, TimeSpan ttl);
    Task DeleteAsync(string key, CancellationToken ct);
}

/// <summary>Signs and checks short-lived download tokens for files served through the API.</summary>
public interface IUrlSigner
{
    string Sign(Guid fileId, TimeSpan ttl);
    Guid? Verify(string token);
}

public record FileDto(Guid Id, string FileName, string ContentType, long Size, string Purpose, DateTimeOffset CreatedAt);
public record FileLink(Guid Id, string FileName, string ContentType, string Url, DateTimeOffset ExpiresAt);

public class FileService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, IFileStore store, IUrlSigner signer, SettingsService settings, AuditService audit)
{
    public static readonly TimeSpan LinkLifetime = TimeSpan.FromMinutes(10);

    /// <summary>File types allowed per purpose. Anything else is refused.</summary>
    private static readonly Dictionary<string, string[]> Allowed = new()
    {
        ["image"] = new[] { "image/jpeg", "image/png", "image/webp" },
        ["video"] = new[] { "video/mp4", "video/webm", "video/quicktime" },
        ["audio"] = new[] { "audio/mpeg", "audio/mp4", "audio/ogg", "audio/webm", "audio/wav", "audio/x-m4a" },
        ["doc"] = new[]
        {
            "application/pdf", "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "application/vnd.openxmlformats-officedocument.presentationml.presentation",
            "text/csv",
        },
    };
    public static readonly Dictionary<string, string[]> PurposeKinds = new()
    {
        ["query"] = new[] { "image", "doc", "audio" },
        ["post"] = new[] { "image", "video" },
        ["content"] = new[] { "image", "video", "doc" },
        ["lesson"] = new[] { "doc", "video" },
        ["recording"] = new[] { "video", "audio" },
        ["evidence"] = new[] { "image", "doc" },
        ["voice"] = new[] { "audio" },
        ["export"] = new[] { "doc" },
    };

    public static bool IsAllowed(string purpose, string contentType) =>
        PurposeKinds.TryGetValue(purpose, out var kinds) && kinds.Any(k => Allowed[k].Contains(contentType));

    public async Task<FileDto> UploadAsync(Stream content, string fileName, string contentType, long size, string purpose, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        purpose = purpose.Trim().ToLowerInvariant();
        contentType = contentType.Split(';')[0].Trim().ToLowerInvariant();
        if (!PurposeKinds.ContainsKey(purpose)) throw AppException.Validation("file.purpose", "Unknown file purpose.");
        if (!IsAllowed(purpose, contentType)) throw AppException.Validation("file.type", "This type of file is not allowed here.");
        if (purpose is "content" or "lesson" or "recording")
            await access.RequirePermissionAsync(me, purpose == "content" ? Permissions.ContentManage : purpose == "lesson" ? Permissions.AcademyManage : Permissions.WebinarsManage, ct);
        var maxMb = await settings.GetIntAsync("files.max_mb", ct);
        if (size <= 0 || size > maxMb * 1024L * 1024L) throw AppException.Validation("file.size", $"Files can be up to {maxMb} MB.");

        var safeName = Path.GetFileName(fileName).Replace("\"", "").Trim();
        if (safeName.Length == 0) safeName = "file";
        if (safeName.Length > 120) safeName = safeName[^120..];
        var file = new StoredFile { OwnerId = me, FileName = safeName, ContentType = contentType, Purpose = purpose, CreatedAt = clock.UtcNow };
        file.StorageKey = $"{purpose}/{clock.UtcNow:yyyy/MM}/{file.Id:N}";

        // Hash while copying to a buffer so the stored size and checksum are what was actually received.
        await using var buffer = new MemoryStream();
        using (var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
        {
            var chunk = new byte[81920];
            int read;
            while ((read = await content.ReadAsync(chunk, ct)) > 0)
            {
                if (buffer.Length + read > maxMb * 1024L * 1024L) throw AppException.Validation("file.size", $"Files can be up to {maxMb} MB.");
                sha.AppendData(chunk, 0, read);
                buffer.Write(chunk, 0, read);
            }
            file.Sha256 = Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
        }
        file.Size = buffer.Length;
        buffer.Position = 0;
        await store.PutAsync(file.StorageKey, buffer, contentType, ct);
        db.StoredFiles.Add(file);
        audit.Record("file.uploaded", "file", file.Id, after: new { file.Purpose, file.Size, file.ContentType });
        await db.SaveChangesAsync(ct);
        return ToDto(file);
    }

    /// <summary>A link valid for ten minutes, only for someone allowed to see the file.</summary>
    public async Task<FileLink> LinkAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var f = await db.StoredFiles.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, ct) ?? throw AppException.NotFound("File");
        if (!await CanReadAsync(me, f, ct)) throw AppException.NotFound("File");
        var expires = clock.UtcNow.Add(LinkLifetime);
        var url = store.PresignedUrl(f.StorageKey, f.FileName, f.ContentType, LinkLifetime) ?? $"/v1/files/download/{signer.Sign(f.Id, LinkLifetime)}";
        return new FileLink(f.Id, f.FileName, f.ContentType, url, expires);
    }

    /// <summary>Streams a file for a valid signed token (the token is the permission).</summary>
    public async Task<(Stream Content, StoredFile File)?> OpenSignedAsync(string token, CancellationToken ct = default)
    {
        if (signer.Verify(token) is not { } id) return null;
        var f = await db.StoredFiles.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, ct);
        if (f is null) return null;
        var s = await store.OpenAsync(f.StorageKey, ct);
        return s is null ? null : (s, f);
    }

    public async Task DeleteOwnAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var f = await db.StoredFiles.FirstOrDefaultAsync(x => x.Id == id && x.OwnerId == me && x.DeletedAt == null, ct) ?? throw AppException.NotFound("File");
        f.DeletedAt = clock.UtcNow;
        await store.DeleteAsync(f.StorageKey, ct);
        audit.Record("file.deleted", "file", f.Id);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Owner; staff with the permission for that kind of file; or anyone who can see the thing the file is attached to
    /// (a published content item or lesson, an approved post, a query they are part of, a webinar recording).
    /// </summary>
    public async Task<bool> CanReadAsync(Guid me, StoredFile f, CancellationToken ct)
    {
        if (f.OwnerId == me) return true;
        switch (f.Purpose)
        {
            case "content":
                return await access.HasPermissionAsync(me, Permissions.ContentManage, ct)
                       || await db.ContentItems.AnyAsync(c => c.FileId == f.Id && c.IsPublished, ct);
            case "lesson":
                return await access.HasPermissionAsync(me, Permissions.AcademyManage, ct)
                       || await db.Lessons.AnyAsync(l => l.FileId == f.Id && db.Courses.Any(c => c.Id == l.CourseId && c.IsPublished && c.ArchivedAt == null), ct);
            case "recording":
                return await access.HasPermissionAsync(me, Permissions.WebinarsManage, ct)
                       || await db.Webinars.AnyAsync(w => w.RecordingFileId == f.Id && db.WebinarRegistrations.Any(r => r.WebinarId == w.Id && r.UserId == me && r.CancelledAt == null), ct)
                       || await db.Webinars.AnyAsync(w => w.RecordingFileId == f.Id && !w.RegistrationRequired, ct);
            case "post":
                return await access.HasPermissionAsync(me, Permissions.CommunityModerate, ct)
                       || await db.Posts.AnyAsync(p => p.FileId == f.Id && p.Status == PostStatus.Approved, ct);
            case "query":
                var q = f.ParentId is { } qid ? await db.MentorQueries.AsNoTracking().Where(x => x.Id == qid).Select(x => new { x.AgentId, x.AssignedTo }).FirstOrDefaultAsync(ct) : null;
                if (q is null) return false;
                return q.AgentId == me || q.AssignedTo == me || await AgentVisibleAsync(me, q.AgentId, Permissions.MentorshipRespond, ct);
            default:
                // Evidence, voice notes and exports: the owner, or staff who can see the owner.
                return await AgentVisibleAsync(me, f.OwnerId, Permissions.DailyView, ct);
        }
    }

    private async Task<bool> AgentVisibleAsync(Guid me, Guid agentId, string permission, CancellationToken ct) =>
        await access.HasPermissionAsync(me, permission, ct) && await (await access.VisibleAgentsAsync(me, permission, ct)).AnyAsync(u => u.Id == agentId, ct);

    /// <summary>Checks that the caller owns each attachment, and records what it is attached to (saved with the caller's unit of work).</summary>
    public async Task RequireOwnAsync(IEnumerable<Guid> ids, string purpose, CancellationToken ct, Guid? parentId = null)
    {
        var me = current.RequireUserId();
        var list = ids.Distinct().ToList();
        if (list.Count == 0) return;
        var rows = await db.StoredFiles.Where(f => list.Contains(f.Id) && f.OwnerId == me && f.Purpose == purpose && f.DeletedAt == null).ToListAsync(ct);
        if (rows.Count != list.Count) throw AppException.Validation("file.attachment", "Attach files you uploaded for this purpose.");
        if (parentId is { } pid) foreach (var f in rows) f.ParentId ??= pid;
    }

    public static FileDto ToDto(StoredFile f) => new(f.Id, f.FileName, f.ContentType, f.Size, f.Purpose, f.CreatedAt);
}
