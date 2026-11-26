using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Common;
using Sureshot.Domain.Platform;

namespace Sureshot.Application.Auth;

public record ConsentDocumentDto(Guid Id, string DocumentKey, string Kind, int Version, string Locale, string Title, string Body, bool IsRequired, bool AlreadyAccepted);
public record ConsentDecision(string DocumentKey, int Version, bool Accepted);
public record ConsentTranslationInput(string Locale, string Title, string Body);
public record PublishConsentRequest(string DocumentKey, ConsentKind Kind, bool IsRequired, List<ConsentTranslationInput> Translations);

public class ConsentService(IAppDbContext db, ICurrentUser current, IClock clock, AuditService audit)
{
    /// <summary>The latest published version of every required document.</summary>
    public static async Task<List<(string Key, int Version)>> CurrentRequiredKeysAsync(IAppDbContext db, CancellationToken ct)
    {
        var rows = await db.ConsentDocuments
            .Where(d => d.PublishedAt != null)
            .GroupBy(d => d.DocumentKey)
            .Select(g => new { Key = g.Key, Version = g.Max(d => d.Version) })
            .ToListAsync(ct);
        var required = await db.ConsentDocuments
            .Where(d => d.PublishedAt != null && d.IsRequired)
            .Select(d => new { d.DocumentKey, d.Version })
            .ToListAsync(ct);
        return rows.Where(r => required.Any(q => q.DocumentKey == r.Key && q.Version == r.Version))
                   .Select(r => (r.Key, r.Version)).ToList();
    }

    public async Task<List<ConsentDocumentDto>> GetCurrentAsync(string locale, CancellationToken ct = default)
    {
        var userId = current.RequireUserId();
        var published = await db.ConsentDocuments.AsNoTracking().Where(d => d.PublishedAt != null).ToListAsync(ct);
        var accepted = await db.ConsentAcceptances.AsNoTracking().Where(a => a.UserId == userId && a.Accepted)
            .Select(a => new { a.DocumentKey, a.Version }).ToListAsync(ct);

        return published
            .GroupBy(d => d.DocumentKey)
            .Select(g =>
            {
                var latest = g.Max(d => d.Version);
                var versions = g.Where(d => d.Version == latest).ToList();
                var doc = versions.FirstOrDefault(d => d.Locale == locale) ?? versions.FirstOrDefault(d => d.Locale == "en") ?? versions[0];
                return new ConsentDocumentDto(doc.Id, doc.DocumentKey, doc.Kind.ToString(), doc.Version, doc.Locale, doc.Title, doc.Body, doc.IsRequired,
                    accepted.Any(a => a.DocumentKey == doc.DocumentKey && a.Version == doc.Version));
            })
            .OrderBy(d => d.Kind).ThenBy(d => d.DocumentKey)
            .ToList();
    }

    public async Task RecordAsync(List<ConsentDecision> decisions, CancellationToken ct = default)
    {
        var userId = current.RequireUserId();
        var published = await db.ConsentDocuments.AsNoTracking().Where(d => d.PublishedAt != null).ToListAsync(ct);
        foreach (var d in decisions)
        {
            var doc = published.Where(p => p.DocumentKey == d.DocumentKey && p.Version == d.Version)
                .OrderBy(p => p.Locale == "en" ? 0 : 1).FirstOrDefault()
                ?? throw AppException.Validation("consent.unknown_document", $"Unknown consent document {d.DocumentKey} v{d.Version}.");
            var latest = published.Where(p => p.DocumentKey == d.DocumentKey).Max(p => p.Version);
            if (d.Version != latest) throw AppException.Conflict("consent.outdated", "A newer version of this document has been published. Reload and review it.");
            if (doc.IsRequired && !d.Accepted) throw AppException.Validation("consent.required", $"{doc.Title} must be accepted to use the programme.");
            db.ConsentAcceptances.Add(new ConsentAcceptance
            {
                UserId = userId,
                DocumentKey = d.DocumentKey,
                Version = d.Version,
                DocumentId = doc.Id,
                Accepted = d.Accepted,
                At = clock.UtcNow,
                IpAddress = current.IpAddress,
            });
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task<int> PublishAsync(PublishConsentRequest req, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.DocumentKey) || req.Translations.Count == 0 || !req.Translations.Any(t => t.Locale == "en"))
            throw AppException.Validation("consent.invalid", "A document key and an English text are required.");
        var version = (await db.ConsentDocuments.Where(d => d.DocumentKey == req.DocumentKey).MaxAsync(d => (int?)d.Version, ct) ?? 0) + 1;
        var now = clock.UtcNow;
        foreach (var t in req.Translations)
        {
            db.ConsentDocuments.Add(new ConsentDocument
            {
                DocumentKey = req.DocumentKey.Trim(),
                Kind = req.Kind,
                Version = version,
                Locale = t.Locale,
                Title = t.Title,
                Body = t.Body,
                IsRequired = req.IsRequired,
                PublishedAt = now,
                CreatedAt = now,
            });
        }
        audit.Record("consent.published", "consent_document", req.DocumentKey, after: new { version, locales = req.Translations.Select(t => t.Locale) });
        await db.SaveChangesAsync(ct);
        return version;
    }
}
