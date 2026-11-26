using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Platform;

namespace Sureshot.Application.Platform;

public record LanguageDto(string Code, string EnglishName, string NativeName, bool IsRightToLeft, bool IsEnabled);
public record TranslationDto(Guid Id, string Key, string Locale, int Version, string Text, string Status, DateTimeOffset UpdatedAt);
public record SaveTranslationRequest(string Key, string Locale, string Text, bool Approve);
public record FeatureFlagDto(string Key, string Description, bool IsEnabled, DateTimeOffset UpdatedAt);
public record SettingDto(string Key, string Value, string Description);
public record AuditDto(Guid Id, DateTimeOffset At, Guid? ActorUserId, string? ActorName, string Action, string EntityType, string? EntityId, string? Reason, string? BeforeJson, string? AfterJson);

public class PlatformService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit)
{
    public Task<List<LanguageDto>> EnabledLanguagesAsync(CancellationToken ct = default) =>
        db.Languages.AsNoTracking().Where(l => l.IsEnabled).OrderBy(l => l.SortOrder)
            .Select(l => new LanguageDto(l.Code, l.EnglishName, l.NativeName, l.IsRightToLeft, l.IsEnabled)).ToListAsync(ct);

    public async Task<List<LanguageDto>> AllLanguagesAsync(CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.TranslationsManage, ct);
        return await db.Languages.AsNoTracking().OrderBy(l => l.SortOrder)
            .Select(l => new LanguageDto(l.Code, l.EnglishName, l.NativeName, l.IsRightToLeft, l.IsEnabled)).ToListAsync(ct);
    }

    public async Task SetLanguageEnabledAsync(string code, bool enabled, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.TranslationsManage, ct);
        var lang = await db.Languages.FirstOrDefaultAsync(l => l.Code == code, ct) ?? throw AppException.NotFound("Language");
        if (code == "en" && !enabled) throw AppException.Validation("language.english", "English is the fallback language and stays on.");
        audit.Record("language.toggled", "language", code, before: new { lang.IsEnabled }, after: new { IsEnabled = enabled });
        lang.IsEnabled = enabled;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Approved strings for a locale. Missing keys fall back to English and are listed so the app can flag them.</summary>
    public async Task<(Dictionary<string, string> Strings, List<string> FallbackKeys)> GetBundleAsync(string locale, CancellationToken ct = default)
    {
        var rows = await db.TranslationStrings.AsNoTracking()
            .Where(t => t.Status == TranslationStatus.Approved && (t.Locale == locale || t.Locale == "en"))
            .Select(t => new { t.Key, t.Locale, t.Version, t.Text }).ToListAsync(ct);
        var latest = rows.GroupBy(r => (r.Key, r.Locale)).ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.Version).First().Text);
        var result = new Dictionary<string, string>();
        var fallback = new List<string>();
        foreach (var key in latest.Keys.Select(k => k.Key).Distinct().Order())
        {
            if (latest.TryGetValue((key, locale), out var text)) result[key] = text;
            else if (latest.TryGetValue((key, "en"), out var en)) { result[key] = en; if (locale != "en") fallback.Add(key); }
        }
        return (result, fallback);
    }

    public async Task<List<TranslationDto>> ListTranslationsAsync(string? locale, string? search, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.TranslationsManage, ct);
        var q = db.TranslationStrings.AsNoTracking().Where(t => t.Status != TranslationStatus.Retired);
        if (!string.IsNullOrEmpty(locale)) q = q.Where(t => t.Locale == locale);
        if (!string.IsNullOrWhiteSpace(search)) q = q.Where(t => t.Key.Contains(search) || t.Text.Contains(search));
        return await q.OrderBy(t => t.Key).ThenBy(t => t.Locale).Take(1000)
            .Select(t => new TranslationDto(t.Id, t.Key, t.Locale, t.Version, t.Text, t.Status.ToString(), t.UpdatedAt)).ToListAsync(ct);
    }

    /// <summary>Saves a new version of a string. Approving it retires the previous approved version.</summary>
    public async Task<TranslationDto> SaveTranslationAsync(SaveTranslationRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.TranslationsManage, ct);
        if (string.IsNullOrWhiteSpace(req.Key) || string.IsNullOrWhiteSpace(req.Text)) throw AppException.Validation("translation.invalid", "Key and text are required.");
        if (!await db.Languages.AnyAsync(l => l.Code == req.Locale, ct)) throw AppException.Validation("translation.locale", "Unknown language.");
        var existing = await db.TranslationStrings.Where(t => t.Key == req.Key && t.Locale == req.Locale).ToListAsync(ct);
        var now = clock.UtcNow;
        if (req.Approve)
            foreach (var old in existing.Where(t => t.Status == TranslationStatus.Approved)) old.Status = TranslationStatus.Retired;
        var row = new TranslationString
        {
            Key = req.Key.Trim(),
            Locale = req.Locale,
            Version = (existing.Count == 0 ? 0 : existing.Max(t => t.Version)) + 1,
            Text = req.Text,
            Status = req.Approve ? TranslationStatus.Approved : TranslationStatus.Draft,
            ReviewedBy = req.Approve ? me : null,
            ReviewedAt = req.Approve ? now : null,
            UpdatedAt = now,
        };
        db.TranslationStrings.Add(row);
        audit.Record("translation.saved", "translation", $"{row.Key}/{row.Locale}", after: new { row.Version, row.Text, row.Status });
        await db.SaveChangesAsync(ct);
        return new TranslationDto(row.Id, row.Key, row.Locale, row.Version, row.Text, row.Status.ToString(), row.UpdatedAt);
    }

    public async Task<List<FeatureFlagDto>> ListFlagsAsync(CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.FlagsManage, ct);
        return await db.FeatureFlags.AsNoTracking().OrderBy(f => f.Key)
            .Select(f => new FeatureFlagDto(f.Key, f.Description, f.IsEnabled, f.UpdatedAt)).ToListAsync(ct);
    }

    public async Task SetFlagAsync(string key, bool enabled, string? reason, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.FlagsManage, ct);
        if (string.IsNullOrWhiteSpace(reason)) throw AppException.Validation("reason.required", "A reason is required to switch a module on or off.");
        var flag = await db.FeatureFlags.FirstOrDefaultAsync(f => f.Key == key, ct) ?? throw AppException.NotFound("Feature switch");
        audit.Record("feature_flag.changed", "feature_flag", key, reason, new { flag.IsEnabled }, new { IsEnabled = enabled });
        flag.IsEnabled = enabled;
        flag.UpdatedAt = clock.UtcNow;
        flag.UpdatedBy = me;
        await db.SaveChangesAsync(ct);
    }

    public Task<bool> IsEnabledAsync(string key, CancellationToken ct = default) =>
        db.FeatureFlags.AsNoTracking().AnyAsync(f => f.Key == key && f.IsEnabled, ct);

    public async Task<List<SettingDto>> ListSettingsAsync(CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.SettingsManage, ct);
        var stored = await db.SystemSettings.AsNoTracking().ToDictionaryAsync(s => s.Key, s => s.Value, ct);
        return SettingsService.Known.Select(k => new SettingDto(k.Key, stored.GetValueOrDefault(k.Key, k.Value.Default), k.Value.Description)).OrderBy(s => s.Key).ToList();
    }

    public async Task SaveSettingAsync(string key, string value, string? reason, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.SettingsManage, ct);
        if (!SettingsService.Known.TryGetValue(key, out var meta)) throw AppException.NotFound("Setting");
        if (int.TryParse(meta.Default, out _) && (!int.TryParse(value, out var n) || n < 0))
            throw AppException.Validation("setting.invalid", "Enter a whole number.");
        var row = await db.SystemSettings.FirstOrDefaultAsync(s => s.Key == key, ct);
        var before = row?.Value ?? meta.Default;
        if (row is null) db.SystemSettings.Add(row = new SystemSetting { Key = key, Description = meta.Description });
        row.Value = value;
        row.UpdatedAt = clock.UtcNow;
        audit.Record("setting.changed", "setting", key, reason, new { value = before }, new { value });
        await db.SaveChangesAsync(ct);
    }

    public async Task<PagedAudit> QueryAuditAsync(string? action, string? entityType, string? entityId, int page, int pageSize, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.AuditView, ct);
        var q = db.AuditLogs.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(action)) q = q.Where(a => a.Action.StartsWith(action));
        if (!string.IsNullOrWhiteSpace(entityType)) q = q.Where(a => a.EntityType == entityType);
        if (!string.IsNullOrWhiteSpace(entityId)) q = q.Where(a => a.EntityId == entityId);
        pageSize = Math.Clamp(pageSize, 1, 200);
        page = Math.Max(1, page);
        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(a => a.At).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(a => new AuditDto(a.Id, a.At, a.ActorUserId, db.Users.Where(u => u.Id == a.ActorUserId).Select(u => u.FullName).FirstOrDefault(),
                a.Action, a.EntityType, a.EntityId, a.Reason, a.BeforeJson, a.AfterJson)).ToListAsync(ct);
        return new PagedAudit(items, total, page, pageSize);
    }
}

public record PagedAudit(IReadOnlyList<AuditDto> Items, int Total, int Page, int PageSize);
