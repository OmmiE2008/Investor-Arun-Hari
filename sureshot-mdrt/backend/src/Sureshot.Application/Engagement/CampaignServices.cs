using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Application.Daily;
using Sureshot.Application.Performance;
using Sureshot.Application.Programme;
using Sureshot.Domain.Daily;
using Sureshot.Domain.Engagement;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Programme;

namespace Sureshot.Application.Engagement;

// ---------- Channel providers ----------

public record ChannelMessage(Guid UserId, string Address, string Title, string Body, string? Link, string? Locale, string? WhatsAppTemplate);
public record ChannelResult(bool Ok, string? MessageId, string? Error, bool InvalidAddress = false);

/// <summary>A delivery channel (push, WhatsApp, email). Each is switched on by configuration the Super Admin provides; none is required to run.</summary>
public interface IChannelSender
{
    string Channel { get; }
    bool IsConfigured { get; }
    Task<ChannelResult> SendAsync(ChannelMessage message, CancellationToken ct);
}

/// <summary>The server's public key that browsers need before they accept its notifications.</summary>
public interface IWebPushKeys
{
    Task<string> PublicKeyAsync(CancellationToken ct = default);
}

/// <summary>Browser push addresses are supplied by the browser, so only the real push services are ever contacted.</summary>
public static class WebPushEndpoint
{
    private static readonly string[] Hosts = { "fcm.googleapis.com", "updates.push.services.mozilla.com" };
    private static readonly string[] Suffixes = { ".push.services.mozilla.com", ".notify.windows.com", ".push.apple.com" };

    public static bool IsAllowed(string subscriptionJson)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(subscriptionJson);
            var root = doc.RootElement;
            return Uri.TryCreate(root.GetProperty("endpoint").GetString(), UriKind.Absolute, out var u) && u.Scheme == "https" && u.IsDefaultPort && u.UserInfo.Length == 0
                && (Hosts.Contains(u.Host) || Suffixes.Any(s => u.Host.EndsWith(s, StringComparison.Ordinal)))
                && root.GetProperty("keys").GetProperty("p256dh").GetString() is { Length: > 0 } && root.GetProperty("keys").GetProperty("auth").GetString() is { Length: > 0 };
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException) { return false; }
    }
}

// ---------- Templates ----------

public record TemplateDto(Guid Id, string Code, string Name, NotificationCategory Category, Dictionary<string, MessageVariant> Variants, string? Link,
    string? WhatsAppTemplate, bool IsApproved, DateTimeOffset? ApprovedAt);
public record SaveTemplateRequest(string Code, string Name, NotificationCategory Category, Dictionary<string, MessageVariant> Variants, string? Link, string? WhatsAppTemplate);

// ---------- Campaigns ----------

public record CampaignDto(Guid Id, string Name, Guid TemplateId, string TemplateName, NotificationCategory Category, Guid? CohortId, List<Guid> GroupIds, List<string> Locales,
    int? MinYears, int? MaxYears, List<string> Bands, List<Guid> AgentIds, AudienceCondition Condition, List<string> Channels, Recurrence Recurrence, TimeOnly SendAt,
    DateOnly? Date, int? DayOfWeek, int? DayOfMonth, CampaignStatus Status, DateTimeOffset? LastRunAt, int LastRunRecipients);
public record SaveCampaignRequest(string Name, Guid TemplateId, Guid? CohortId, List<Guid>? GroupIds, List<string>? Locales, int? MinYears, int? MaxYears,
    List<string>? Bands, List<Guid>? AgentIds, AudienceCondition Condition, List<string>? Channels, Recurrence Recurrence, TimeOnly SendAt, DateOnly? Date,
    int? DayOfWeek, int? DayOfMonth);
public record PreviewSample(string Locale, int Recipients, string Title, string Body, bool Fallback);
public record CampaignPreview(int Recipients, List<PreviewSample> Samples, List<string> ChannelsReady, List<string> ChannelsNotConfigured);
public record PokeRequest(string Message);
/// <summary>A message written now, to a chosen audience. The request id makes a double tap harmless.</summary>
public record QuickMessageRequest(Guid RequestId, string Title, string Body, string? Link, AudienceCondition Condition, Guid? CohortId, List<Guid>? GroupIds, List<string>? Bands, List<Guid>? AgentIds, bool Push);
public record QuickAudienceRequest(AudienceCondition Condition, Guid? CohortId, List<Guid>? GroupIds, List<string>? Bands, List<Guid>? AgentIds);
public record QuickAudience(int Recipients, List<string> Names, List<Guid> AgentIds, int WithPhone);
public record DeliveryRow(Guid Id, Guid UserId, string Name, string Channel, string Title, DeliveryStatus Status, int Attempts, string? LastError, string? Locale,
    bool LocaleFallback, DateTimeOffset CreatedAt, DateTimeOffset? SentAt, Guid? CampaignId);
public record DeliveryStats(Dictionary<string, Dictionary<string, int>> ByChannel, List<DeliveryRow> Recent);
public record PreferencesDto(TimeOnly? QuietFrom, TimeOnly? QuietTo, bool Push, bool Email, bool WhatsApp, DateTimeOffset? WhatsAppOptInAt, List<NotificationCategory> MutedCategories);
public record RegisterDeviceRequest(string Platform, string Token, string? AppVersion);
public record SessionDto(Guid FamilyId, string? DeviceName, DateTimeOffset StartedAt, DateTimeOffset LastUsedAt, bool Current);

/// <summary>
/// Motivation engine and notification scheduler (prompt 10, blueprint 4.5). Every send is idempotent per campaign and period,
/// chooses each person's language variant (falling back to English, and saying so), and records a delivery row per channel.
/// </summary>
public class CampaignService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit, DeliveryService deliveries,
    EnrolmentLookup enrolments, DailyService daily, PerformanceScoreService performance, BusinessService business)
{
    public static readonly string[] KnownChannels = { "in_app", "push", "whatsapp", "email" };

    // ----- templates -----

    public async Task<List<TemplateDto>> TemplatesAsync(CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.NotifySend, ct);
        return (await db.NotificationTemplates.AsNoTracking().OrderBy(t => t.Category).ThenBy(t => t.Name).ToListAsync(ct)).Select(ToDto).ToList();
    }

    public async Task<TemplateDto> SaveTemplateAsync(Guid? id, SaveTemplateRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.NotifySend, ct);
        if (string.IsNullOrWhiteSpace(req.Code) || string.IsNullOrWhiteSpace(req.Name)) throw AppException.Validation("template.name", "Give the template a code and a name.");
        if (req.Variants is null || !req.Variants.TryGetValue("en", out var en) || string.IsNullOrWhiteSpace(en.Title) || string.IsNullOrWhiteSpace(en.Body))
            throw AppException.Validation("template.english", "An English title and message are required; they are the fallback for every language.");
        if (req.Variants.Values.Any(v => string.IsNullOrWhiteSpace(v.Title) || string.IsNullOrWhiteSpace(v.Body) || v.Body.Length > 1000))
            throw AppException.Validation("template.variant", "Each language needs a title and a message of up to 1000 characters.");
        if (!Links.IsSafe(req.Link) && !(req.Link?.StartsWith('/') ?? false)) throw AppException.Validation("template.link", "Links must be an app path or start with https://");
        var code = req.Code.Trim().ToLowerInvariant();
        if (await db.NotificationTemplates.AnyAsync(t => t.Code == code && t.Id != id, ct)) throw AppException.Conflict("template.code", "That code is in use.");
        NotificationTemplate t;
        if (id is { } tid) t = await db.NotificationTemplates.FirstOrDefaultAsync(x => x.Id == tid, ct) ?? throw AppException.NotFound("Template");
        else { t = new NotificationTemplate(); db.NotificationTemplates.Add(t); }
        t.Code = code; t.Name = req.Name.Trim(); t.Category = req.Category; t.Variants = req.Variants.ToDictionary(k => k.Key, v => new MessageVariant(v.Value.Title.Trim(), v.Value.Body.Trim()));
        t.Link = req.Link; t.WhatsAppTemplate = req.WhatsAppTemplate?.Trim(); t.UpdatedAt = clock.UtcNow;
        // Any edit needs approval again before it can be sent.
        t.IsApproved = false; t.ApprovedBy = null; t.ApprovedAt = null;
        audit.Record(id is null ? "template.created" : "template.updated", "notification_template", t.Id, after: new { t.Code, locales = t.Variants.Keys });
        await db.SaveChangesAsync(ct);
        return ToDto(t);
    }

    public async Task<TemplateDto> ApproveTemplateAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.NotifySend, ct);
        var t = await db.NotificationTemplates.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Template");
        t.IsApproved = true; t.ApprovedBy = me; t.ApprovedAt = clock.UtcNow;
        audit.Record("template.approved", "notification_template", t.Id);
        await db.SaveChangesAsync(ct);
        return ToDto(t);
    }

    private static TemplateDto ToDto(NotificationTemplate t) => new(t.Id, t.Code, t.Name, t.Category, t.Variants, t.Link, t.WhatsAppTemplate, t.IsApproved, t.ApprovedAt);

    // ----- campaigns -----

    public async Task<List<CampaignDto>> ListAsync(CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.NotifySend, ct);
        var rows = await db.NotificationCampaigns.AsNoTracking().OrderByDescending(c => c.UpdatedAt)
            .Join(db.NotificationTemplates, c => c.TemplateId, t => t.Id, (c, t) => new { c, t.Name }).ToListAsync(ct);
        return rows.Select(x => ToDto(x.c, x.Name)).ToList();
    }

    public async Task<CampaignDto> SaveAsync(Guid? id, SaveCampaignRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        if (req.CohortId is { } cid) await access.RequireCohortAsync(me, Permissions.NotifySend, cid, ct);
        else await access.RequirePermissionAsync(me, Permissions.NotifySend, ct);
        if (string.IsNullOrWhiteSpace(req.Name)) throw AppException.Validation("campaign.name", "Name the campaign.");
        var t = await db.NotificationTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == req.TemplateId, ct) ?? throw AppException.NotFound("Template");
        var channels = (req.Channels ?? new() { "in_app", "push" }).Distinct().ToList();
        if (channels.Any(c => !KnownChannels.Contains(c))) throw AppException.Validation("campaign.channel", "Unknown channel.");
        if (!channels.Contains("in_app")) channels.Insert(0, "in_app");
        if (channels.Contains("whatsapp") && string.IsNullOrWhiteSpace(t.WhatsAppTemplate))
            throw AppException.Validation("campaign.whatsapp", "WhatsApp needs a template approved by WhatsApp; add its name to the message template first.");
        if (req.Bands?.Any(b => b is not ("green" or "amber" or "red")) == true) throw AppException.Validation("campaign.band", "Bands are green, amber or red.");
        switch (req.Recurrence)
        {
            case Recurrence.Once when req.Date is null: throw AppException.Validation("campaign.date", "Pick the date to send.");
            case Recurrence.Weekly when req.DayOfWeek is not (>= 1 and <= 7): throw AppException.Validation("campaign.day", "Pick the day of the week.");
            case Recurrence.Monthly when req.DayOfMonth is not (>= 1 and <= 31): throw AppException.Validation("campaign.day", "Pick the day of the month.");
        }
        NotificationCampaign c;
        if (id is { } campId)
        {
            c = await db.NotificationCampaigns.FirstOrDefaultAsync(x => x.Id == campId, ct) ?? throw AppException.NotFound("Campaign");
            if (c.Status is CampaignStatus.Cancelled or CampaignStatus.Completed) throw AppException.Conflict("campaign.closed", "This campaign has ended.");
        }
        else { c = new NotificationCampaign { CreatedBy = me, CreatedAt = clock.UtcNow, Status = CampaignStatus.Draft }; db.NotificationCampaigns.Add(c); }
        c.Name = req.Name.Trim(); c.TemplateId = t.Id; c.Category = t.Category; c.CohortId = req.CohortId; c.GroupIds = req.GroupIds ?? new(); c.Locales = req.Locales ?? new();
        c.MinYears = req.MinYears; c.MaxYears = req.MaxYears; c.Bands = req.Bands ?? new(); c.AgentIds = req.AgentIds ?? new(); c.Condition = req.Condition;
        c.Channels = channels; c.Recurrence = req.Recurrence; c.SendAt = req.SendAt; c.Date = req.Date; c.DayOfWeek = req.DayOfWeek; c.DayOfMonth = req.DayOfMonth;
        c.UpdatedAt = clock.UtcNow;
        audit.Record(id is null ? "campaign.created" : "campaign.updated", "campaign", c.Id, after: new { c.Name, c.Recurrence, c.SendAt, c.Channels });
        await db.SaveChangesAsync(ct);
        return ToDto(c, t.Name);
    }

    public async Task<CampaignDto> SetStatusAsync(Guid id, CampaignStatus status, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.NotifySend, ct);
        var c = await db.NotificationCampaigns.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Campaign");
        var t = await db.NotificationTemplates.AsNoTracking().FirstAsync(x => x.Id == c.TemplateId, ct);
        if (c.Status is CampaignStatus.Cancelled or CampaignStatus.Completed) throw AppException.Conflict("campaign.closed", "This campaign has ended.");
        if (status == CampaignStatus.Scheduled && !t.IsApproved) throw AppException.Conflict("template.not_approved", "Approve the message template before scheduling.");
        if (status is not (CampaignStatus.Scheduled or CampaignStatus.Paused or CampaignStatus.Cancelled)) throw AppException.Validation("campaign.status", "Schedule, pause or cancel.");
        audit.Record("campaign." + status.ToString().ToLowerInvariant(), "campaign", c.Id, before: new { c.Status }, after: new { Status = status });
        c.Status = status; c.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return ToDto(c, t.Name);
    }

    /// <summary>Who would receive it now, and the exact text in each of their languages.</summary>
    public async Task<CampaignPreview> PreviewAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.NotifySend, ct);
        var c = await db.NotificationCampaigns.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Campaign");
        var t = await db.NotificationTemplates.AsNoTracking().FirstAsync(x => x.Id == c.TemplateId, ct);
        var audience = await AudienceAsync(c, me, ct);
        var samples = audience.GroupBy(a => a.Locale).Select(g =>
        {
            var (v, fb) = Pick(t, g.Key);
            var first = g.First();
            return new PreviewSample(g.Key, g.Count(), Render(v.Title, first.Tokens), Render(v.Body, first.Tokens), fb);
        }).OrderByDescending(s => s.Recipients).ToList();
        var ready = c.Channels.Where(ch => ch == "in_app" || deliveries.IsConfigured(ch)).ToList();
        return new CampaignPreview(audience.Count, samples, ready, c.Channels.Except(ready).ToList());
    }

    public async Task<int> SendNowAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.NotifySend, ct);
        var c = await db.NotificationCampaigns.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Campaign");
        var t = await db.NotificationTemplates.AsNoTracking().FirstAsync(x => x.Id == c.TemplateId, ct);
        if (!t.IsApproved) throw AppException.Conflict("template.not_approved", "Approve the message template before sending.");
        if (c.Status is CampaignStatus.Cancelled or CampaignStatus.Completed) throw AppException.Conflict("campaign.closed", "This campaign has ended.");
        var n = await RunAsync(c, t, "manual:" + clock.UtcNow.ToString("yyyyMMddHHmm"), me, ct);
        audit.Record("campaign.sent_now", "campaign", c.Id, after: new { recipients = n });
        await db.SaveChangesAsync(ct);
        return n;
    }

    /// <summary>Sends every scheduled campaign whose time has come. Safe to run every few minutes.</summary>
    public async Task<int> RunDueAsync(CancellationToken ct = default)
    {
        var now = clock.UtcNow;
        var total = 0;
        var due = await db.NotificationCampaigns.Where(c => c.Status == CampaignStatus.Scheduled).ToListAsync(ct);
        foreach (var c in due)
        {
            var tzId = c.CohortId is { } cid ? await db.Cohorts.Where(x => x.Id == cid).Select(x => x.TimeZone).FirstOrDefaultAsync(ct) ?? "Asia/Kolkata" : "Asia/Kolkata";
            var local = TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(tzId));
            var today = DateOnly.FromDateTime(local.DateTime);
            if (TimeOnly.FromDateTime(local.DateTime) < c.SendAt) continue;
            var key = DueKey(c, today);
            if (key is null || c.LastRunKey == key) continue;
            var t = await db.NotificationTemplates.AsNoTracking().FirstAsync(x => x.Id == c.TemplateId, ct);
            if (!t.IsApproved) continue;
            total += await RunAsync(c, t, key, c.CreatedBy, ct);
            if (c.Recurrence == Recurrence.Once) c.Status = CampaignStatus.Completed;
            await db.SaveChangesAsync(ct);
        }
        return total;
    }

    /// <summary>The period key when the campaign is due on this local date, or null.</summary>
    public static string? DueKey(NotificationCampaign c, DateOnly today)
    {
        var dow = (int)today.DayOfWeek == 0 ? 7 : (int)today.DayOfWeek;
        return c.Recurrence switch
        {
            Recurrence.Once => c.Date == today ? $"once:{today:yyyy-MM-dd}" : null,
            Recurrence.Daily => $"day:{today:yyyy-MM-dd}",
            Recurrence.Weekly => dow == c.DayOfWeek ? $"week:{today:yyyy-MM-dd}" : null,
            Recurrence.Monthly => today.Day == Math.Min(c.DayOfMonth ?? 1, DateTime.DaysInMonth(today.Year, today.Month)) ? $"month:{today:yyyy-MM}" : null,
            _ => null,
        };
    }

    private async Task<int> RunAsync(NotificationCampaign c, NotificationTemplate t, string key, Guid actor, CancellationToken ct)
    {
        var audience = await AudienceAsync(c, actor, ct);
        var dedup = $"campaign:{c.Id}:{key}";
        var already = (await db.Notifications.Where(n => n.DedupKey == dedup).Select(n => n.UserId).ToListAsync(ct)).ToHashSet();
        var n = 0;
        foreach (var a in audience.Where(a => !already.Contains(a.UserId)))
        {
            var (v, fb) = Pick(t, a.Locale);
            var title = Render(v.Title, a.Tokens);
            var body = Render(v.Body, a.Tokens);
            await deliveries.SendAsync(a.UserId, c.Category, title, body, t.Link, c.Channels, a.Locale, fb, t.WhatsAppTemplate, c.Id, dedup, ct);
            n++;
        }
        c.LastRunKey = key; c.LastRunAt = clock.UtcNow; c.LastRunRecipients = n; c.UpdatedAt = clock.UtcNow;
        return n;
    }

    private record Recipient(Guid UserId, string Locale, Dictionary<string, string> Tokens);

    /// <summary>Active agents matching every filter, within the sender's scope.</summary>
    private async Task<List<Recipient>> AudienceAsync(NotificationCampaign c, Guid actor, CancellationToken ct)
    {
        var agents = await access.VisibleAgentsAsync(actor, Permissions.NotifySend, ct);
        var q = agents.Where(u => u.Status == UserStatus.Active)
            .Join(db.Enrolments.Include(e => e.Cohort).Where(e => e.Status == EnrolmentStatus.Active), u => u.Id, e => e.UserId, (u, e) => new { u, e });
        if (c.CohortId is { } cid) q = q.Where(x => x.e.CohortId == cid);
        if (c.AgentIds.Count > 0) q = q.Where(x => c.AgentIds.Contains(x.u.Id));
        if (c.GroupIds.Count > 0) q = q.Where(x => db.GroupMembers.Any(m => c.GroupIds.Contains(m.GroupId) && m.UserId == x.u.Id));
        if (c.Locales.Count > 0) q = q.Where(x => c.Locales.Contains(x.u.Locale));
        if (c.MinYears is { } lo) q = q.Where(x => x.u.AgentProfile != null && x.u.AgentProfile.YearsAsAgent >= lo);
        if (c.MaxYears is { } hi) q = q.Where(x => x.u.AgentProfile != null && x.u.AgentProfile.YearsAsAgent <= hi);
        var rows = await q.Select(x => new { x.u.Id, x.u.FullName, x.u.Locale, x.e }).ToListAsync(ct);
        var list = new List<Recipient>();
        foreach (var r in rows)
        {
            var cohort = r.e.Cohort!;
            var today = enrolments.Today(cohort);
            var dayNumber = EnrolmentLookup.DayNumber(cohort, today);
            // Before day 1 and after the last day there is nothing to report or plan, so routine messages stay quiet.
            if (dayNumber is null && (c.Category is NotificationCategory.Reminder or NotificationCategory.Motivation || c.Condition is AudienceCondition.NotReportedToday or AudienceCondition.TasksPending
                or AudienceCondition.InactiveThreeDays or AudienceCondition.StreakAtRisk)) continue;
            // Nobody owes a report on a holiday or approved leave.
            if (c.Condition is AudienceCondition.NotReportedToday or AudienceCondition.TasksPending or AudienceCondition.StreakAtRisk
                && (await daily.NonWorkingDaysAsync(r.e, cohort, ct)).Contains(today)) continue;
            switch (c.Condition)
            {
                case AudienceCondition.StreakAtRisk or AudienceCondition.NotReportedToday when await db.DailyReports.AnyAsync(x => x.EnrolmentId == r.e.Id && x.Date == today, ct): continue;
                case AudienceCondition.ReportedToday when !await db.DailyReports.AnyAsync(x => x.EnrolmentId == r.e.Id && x.Date == today, ct): continue;
                case AudienceCondition.GoalsNotSet when await db.GoalCurrents.AnyAsync(g => g.EnrolmentId == r.e.Id, ct): continue;
                case AudienceCondition.AssessmentPending when !await db.AssessmentAssignments.AnyAsync(a => a.CohortId == cohort.Id, ct)
                    || await db.AssessmentAttempts.AnyAsync(a => a.UserId == r.Id && a.Status == Sureshot.Domain.Assessment.AttemptStatus.Submitted, ct): continue;
                // Someone who joined or started less than three days ago has not gone quiet.
                case AudienceCondition.InactiveThreeDays when dayNumber <= 3 || r.e.EnrolledAt > clock.UtcNow.AddDays(-3): continue;
                case AudienceCondition.InactiveThreeDays when await db.DailyReports.AnyAsync(x => x.EnrolmentId == r.e.Id && x.Date >= today.AddDays(-3), ct): continue;
                case AudienceCondition.TasksPending when await db.DailyReports.AnyAsync(x => x.EnrolmentId == r.e.Id && x.Date == today, ct)
                                                         && await db.TaskEntries.AnyAsync(x => x.EnrolmentId == r.e.Id && x.Date == today, ct): continue;
            }
            if (await db.LeaveRequests.AnyAsync(l => l.EnrolmentId == r.e.Id && l.Status == LeaveStatus.Approved && l.From <= today && l.To >= today, ct)
                && c.Category is NotificationCategory.Reminder or NotificationCategory.Motivation) continue;
            var disc = await daily.DisciplineAsync(r.e, ct);
            if (c.Condition == AudienceCondition.StreakAtRisk && disc.Streak < 3) continue;
            if (c.Bands.Count > 0)
            {
                var perf = await performance.ForAsync(r.e, disc, await business.ProgressAsync(r.e, ct), ct);
                if (perf is null || !c.Bands.Contains(perf.Band)) continue;
            }
            var targets = await daily.DailyTargetsAsync(r.e.Id, ct);
            list.Add(new Recipient(r.Id, r.Locale, new Dictionary<string, string>
            {
                ["name"] = r.FullName.Split(' ')[0],
                ["day"] = (EnrolmentLookup.DayNumber(cohort, today) ?? 0).ToString(),
                ["discipline"] = disc.Score is { } s ? s + "%" : "–",
                ["streak"] = disc.Streak.ToString(),
                ["calls_target"] = targets.TryGetValue("calls", out var calls) ? calls.ToString("0") : "–",
                ["cohort"] = cohort.Name,
            }));
        }
        return list;
    }

    public static (MessageVariant Variant, bool Fallback) Pick(NotificationTemplate t, string locale) =>
        t.Variants.TryGetValue(locale, out var v) ? (v, false) : (t.Variants.GetValueOrDefault("en") ?? t.Variants.Values.First(), locale != "en");

    public static string Render(string text, IReadOnlyDictionary<string, string> tokens)
    {
        foreach (var (k, v) in tokens) text = text.Replace("{" + k + "}", v);
        return text;
    }

    private static CampaignDto ToDto(NotificationCampaign c, string templateName) => new(c.Id, c.Name, c.TemplateId, templateName, c.Category, c.CohortId, c.GroupIds, c.Locales,
        c.MinYears, c.MaxYears, c.Bands, c.AgentIds, c.Condition, c.Channels, c.Recurrence, c.SendAt, c.Date, c.DayOfWeek, c.DayOfMonth, c.Status, c.LastRunAt, c.LastRunRecipients);

    // ----- quick messages -----

    private static NotificationCampaign QuickFilter(AudienceCondition condition, Guid? cohortId, List<Guid>? groups, List<string>? bands, List<Guid>? agents)
    {
        if (bands?.Any(b => b is not ("green" or "amber" or "red")) == true) throw AppException.Validation("campaign.band", "Bands are green, amber or red.");
        return new NotificationCampaign { Category = NotificationCategory.Announcement, Condition = condition, CohortId = cohortId, GroupIds = groups ?? new(), Bands = bands ?? new(), AgentIds = agents ?? new() };
    }

    private async Task RequireSendAsync(Guid me, Guid? cohortId, CancellationToken ct)
    {
        if (cohortId is { } cid) await access.RequireCohortAsync(me, Permissions.NotifySend, cid, ct);
        else await access.RequirePermissionAsync(me, Permissions.NotifySend, ct);
    }

    /// <summary>Who a quick message would reach right now, before anything is sent.</summary>
    public async Task<QuickAudience> QuickAudienceAsync(QuickAudienceRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await RequireSendAsync(me, req.CohortId, ct);
        var audience = await AudienceAsync(QuickFilter(req.Condition, req.CohortId, req.GroupIds, req.Bands, req.AgentIds), me, ct);
        var ids = audience.Select(a => a.UserId).ToList();
        var names = await db.Users.Where(u => ids.Contains(u.Id)).OrderBy(u => u.FullName).Select(u => u.FullName).Take(8).ToListAsync(ct);
        var phones = await db.Devices.Where(d => ids.Contains(d.UserId) && d.InvalidatedAt == null).Select(d => d.UserId).Distinct().CountAsync(ct);
        return new QuickAudience(ids.Count, names, ids, phones);
    }

    /// <summary>Writes and sends a message at once. {name}, {streak} and the other tokens are filled in per person.</summary>
    public async Task<int> QuickSendAsync(QuickMessageRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await RequireSendAsync(me, req.CohortId, ct);
        var title = req.Title?.Trim() ?? "";
        var body = req.Body?.Trim() ?? "";
        if (title.Length is < 2 or > 120 || body.Length is < 2 or > 1000) throw AppException.Validation("message.text", "Add a title (up to 120 characters) and a message (up to 1000).");
        if (req.RequestId == Guid.Empty) throw AppException.Validation("message.request", "The request id is missing.");
        if (!Links.IsSafe(req.Link) && !(req.Link?.StartsWith('/') ?? false)) throw AppException.Validation("template.link", "Links must be an app path or start with https://");
        var link = string.IsNullOrWhiteSpace(req.Link) ? null : req.Link.Trim();
        var audience = await AudienceAsync(QuickFilter(req.Condition, req.CohortId, req.GroupIds, req.Bands, req.AgentIds), me, ct);
        var dedup = "quick:" + req.RequestId;
        var already = (await db.Notifications.Where(n => n.DedupKey == dedup).Select(n => n.UserId).ToListAsync(ct)).ToHashSet();
        var channels = req.Push ? new List<string> { "in_app", "push" } : new List<string> { "in_app" };
        var n = 0;
        foreach (var a in audience.Where(a => !already.Contains(a.UserId)))
        {
            await deliveries.SendAsync(a.UserId, NotificationCategory.Announcement, Render(title, a.Tokens), Render(body, a.Tokens), link, channels, a.Locale, false, null, null, dedup, ct);
            n++;
        }
        audit.Record("message.quick_sent", "notification", null, after: new { title, req.Condition, req.CohortId, req.Bands, recipients = n, req.Push });
        await db.SaveChangesAsync(ct);
        return n;
    }

    // ----- personal pokes -----

    /// <summary>A personal message or motivational nudge from an admin or mentor to one agent.</summary>
    public async Task PokeAsync(Guid agentId, PokeRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var perm = await access.HasPermissionAsync(me, Permissions.NotifySend, ct) ? Permissions.NotifySend : Permissions.MentorshipRespond;
        var agent = await access.RequireAgentAsync(me, perm, agentId, ct);
        var text = req.Message?.Trim() ?? "";
        if (text.Length is < 3 or > 500) throw AppException.Validation("poke.message", "Write a short message (up to 500 characters).");
        var from = await db.Users.Where(u => u.Id == me).Select(u => u.FullName).FirstAsync(ct);
        await deliveries.SendAsync(agent.Id, NotificationCategory.Poke, $"A note from {from}", text, "/home", new() { "in_app", "push" }, agent.Locale, false, null, null, null, ct);
        audit.Record("notification.poke", "user", agent.Id, after: new { length = text.Length });
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>Creates in-app notifications and per-channel delivery rows, and sends queued deliveries with retries.</summary>
public class DeliveryService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, IEnumerable<IChannelSender> senders)
{
    public const int MaxAttempts = 5;

    /// <summary>Push is ready when either Firebase (store apps) or web push (the web app) is available.</summary>
    public bool IsConfigured(string channel) => senders.Any(s => (s.Channel == channel || (channel == "push" && s.Channel == "webpush")) && s.IsConfigured);

    private static NotificationCategory CategoryOf(string kind) => kind switch
    {
        "motivation" => NotificationCategory.Motivation,
        "recognition" or "achievement" or "reward" or "points" => NotificationCategory.Recognition,
        "report" => NotificationCategory.Report,
        "reminder" or "report_due" or "report_missed" or "task" or "assessment" or "goal" or "webinar" or "competition" or "slot" => NotificationCategory.Reminder,
        _ => NotificationCategory.Announcement,
    };

    /// <summary>
    /// Sends the phone copy of every other notification (query replies, approvals, badges, reminders). Campaigns and pokes queue their own.
    /// Only looks one hour back, so a restart never floods anyone with old news.
    /// </summary>
    public async Task<int> FanOutAsync(CancellationToken ct = default)
    {
        var now = clock.UtcNow;
        var since = now.AddHours(-1);
        var fresh = await db.Notifications.Where(n => n.PushedAt == null && n.ReadAt == null && n.CreatedAt > since).OrderBy(n => n.CreatedAt).Take(1000).ToListAsync(ct);
        if (fresh.Count == 0) return 0;
        var users = fresh.Select(n => n.UserId).Distinct().ToList();
        // People without a registered phone or browser get no delivery row: there is nothing to deliver to.
        var reachable = (await db.Devices.Where(d => users.Contains(d.UserId) && d.InvalidatedAt == null).Select(d => d.UserId).Distinct().ToListAsync(ct)).ToHashSet();
        var queued = 0;
        foreach (var n in fresh)
        {
            n.PushedAt = now;
            if (!reachable.Contains(n.UserId)) continue;
            await QueueAsync(n, CategoryOf(n.Kind), new() { "push" }, null, false, null, null, ct);
            queued++;
        }
        await db.SaveChangesAsync(ct);
        return queued;
    }

    /// <summary>Queues one message: in-app at once, other channels as deliveries that respect opt-outs and quiet hours.</summary>
    public async Task SendAsync(Guid userId, NotificationCategory category, string title, string body, string? link, List<string> channels, string? locale, bool fallback,
        string? whatsAppTemplate, Guid? campaignId, string? dedupKey, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var n = new Domain.Daily.Notification { UserId = userId, Kind = category.ToString().ToLowerInvariant(), Title = title, Body = body, Link = link, DedupKey = dedupKey, CreatedAt = now, PushedAt = now };
        db.Notifications.Add(n);
        await QueueAsync(n, category, channels, locale, fallback, whatsAppTemplate, campaignId, ct);
    }

    private async Task QueueAsync(Domain.Daily.Notification n, NotificationCategory category, List<string> channels, string? locale, bool fallback, string? whatsAppTemplate, Guid? campaignId, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var (userId, title, body, link) = (n.UserId, n.Title, n.Body, n.Link);
        var pref = await db.UserPreferences.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId, ct) ?? new UserPreference { UserId = userId };
        var muted = pref.MutedCategories.Contains(category) && category is not (NotificationCategory.Poke or NotificationCategory.Announcement);
        var tz = await db.Enrolments.Where(e => e.UserId == userId && e.Status == EnrolmentStatus.Active).Select(e => e.Cohort!.TimeZone).FirstOrDefaultAsync(ct) ?? "Asia/Kolkata";
        foreach (var ch in channels.Where(c => c != "in_app").Distinct())
        {
            var d = new NotificationDelivery { UserId = userId, NotificationId = n.Id, CampaignId = campaignId, Channel = ch, Title = title, Body = body, Link = link,
                Locale = locale, LocaleFallback = fallback, CreatedAt = now };
            var allowed = ch switch { "push" => pref.Push, "email" => pref.Email, "whatsapp" => pref.WhatsApp && pref.WhatsAppOptInAt != null, _ => false };
            if (!allowed || muted) { d.Status = DeliveryStatus.Skipped; d.LastError = muted ? "category muted" : ch == "whatsapp" ? "no WhatsApp opt-in" : "channel turned off"; }
            else if (!IsConfigured(ch)) { d.Status = DeliveryStatus.NotConfigured; d.LastError = $"{ch} provider not set up"; }
            else if (QuietUntil(pref, tz, now) is { } until && ch != "email") { d.Status = DeliveryStatus.Held; d.NextAttemptAt = until; }
            else { d.Status = DeliveryStatus.Queued; d.NextAttemptAt = now; }
            if (ch == "whatsapp") d.Body = whatsAppTemplate is null ? body : $"[{whatsAppTemplate}] {body}";
            db.NotificationDeliveries.Add(d);
        }
    }

    /// <summary>When quiet hours end for this person, if they are in quiet hours now.</summary>
    public static DateTimeOffset? QuietUntil(UserPreference p, string timeZone, DateTimeOffset now)
    {
        if (p.QuietFrom is not { } from || p.QuietTo is not { } to || from == to) return null;
        var tz = TimeZoneInfo.FindSystemTimeZoneById(timeZone);
        var local = TimeZoneInfo.ConvertTime(now, tz);
        var t = TimeOnly.FromDateTime(local.DateTime);
        var inQuiet = from < to ? t >= from && t < to : t >= from || t < to;
        if (!inQuiet) return null;
        var date = DateOnly.FromDateTime(local.DateTime);
        if (from > to && t >= from) date = date.AddDays(1);
        var endLocal = date.ToDateTime(to);
        return new DateTimeOffset(endLocal, tz.GetUtcOffset(endLocal)).ToUniversalTime();
    }

    /// <summary>Sends due deliveries. Failures retry with growing gaps; invalid device tokens are retired.</summary>
    public async Task<int> ProcessQueueAsync(CancellationToken ct = default)
    {
        var now = clock.UtcNow;
        var due = await db.NotificationDeliveries.Where(d => (d.Status == DeliveryStatus.Queued || d.Status == DeliveryStatus.Held) && d.NextAttemptAt <= now)
            .OrderBy(d => d.NextAttemptAt).Take(500).ToListAsync(ct);
        var sent = 0;
        foreach (var d in due)
        {
            // One bad message must not hold up the rest, and each result is saved at once so a restart never sends twice.
            try { if (await DeliverAsync(d, now, ct)) sent++; }
            catch (Exception ex) when (ex is not OperationCanceledException) { Failed(d, now, ex.Message); }
            await db.SaveChangesAsync(ct);
        }
        return sent;
    }

    private static void Failed(NotificationDelivery d, DateTimeOffset now, string? error)
    {
        d.LastError = error ?? "unknown error";
        if (d.Attempts >= MaxAttempts) d.Status = DeliveryStatus.Failed;
        else { d.Status = DeliveryStatus.Queued; d.NextAttemptAt = now.AddMinutes(Math.Pow(2, d.Attempts) * 5); }
    }

    private async Task<bool> DeliverAsync(NotificationDelivery d, DateTimeOffset now, CancellationToken ct)
    {
        if (!IsConfigured(d.Channel)) { d.Status = DeliveryStatus.NotConfigured; d.LastError = $"{d.Channel} provider not set up"; return false; }
        var addresses = await AddressesAsync(d, ct);
        if (addresses.Count == 0) { d.Status = DeliveryStatus.Skipped; d.LastError = d.Channel == "push" ? "no registered device" : "no address"; return false; }
        d.Attempts++;
        ChannelResult? ok = null, last = null;
        foreach (var (address, deviceId) in addresses)
        {
            var wa = d.Channel == "whatsapp" && d.Body.StartsWith('[') ? d.Body[1..d.Body.IndexOf(']')] : null;
            // A browser's push address is a small JSON document; a store app's is a Firebase token.
            var channel = d.Channel == "push" && address.StartsWith('{') ? "webpush" : d.Channel;
            var sender = senders.FirstOrDefault(s => s.Channel == channel && s.IsConfigured);
            if (sender is null) { last ??= new ChannelResult(false, null, $"{channel} provider not set up"); continue; }
            var result = await sender.SendAsync(new ChannelMessage(d.UserId, address, d.Title, d.Body, d.Link, d.Locale, wa), ct);
            if (result.InvalidAddress && deviceId is { } dev)
                await db.Devices.Where(x => x.Id == dev).ExecuteUpdateAsync(s => s.SetProperty(x => x.InvalidatedAt, now), ct);
            if (result.Ok) ok ??= result; else last = result;
        }
        if (ok is null) { Failed(d, now, last?.Error); return false; }
        d.Status = DeliveryStatus.Sent; d.SentAt = now; d.ProviderMessageId = ok.MessageId; d.LastError = null;
        return true;
    }

    private async Task<List<(string Address, Guid? DeviceId)>> AddressesAsync(NotificationDelivery d, CancellationToken ct)
    {
        switch (d.Channel)
        {
            case "push":
                return (await db.Devices.AsNoTracking().Where(x => x.UserId == d.UserId && x.InvalidatedAt == null).OrderByDescending(x => x.LastSeenAt).Take(5)
                    .Select(x => new { x.Token, x.Id }).ToListAsync(ct)).Select(x => (x.Token, (Guid?)x.Id)).ToList();
            case "whatsapp":
                var mobile = await db.Users.Where(u => u.Id == d.UserId).Select(u => u.MobileE164).FirstOrDefaultAsync(ct);
                return mobile is null ? new() : new() { (mobile, null) };
            case "email":
                var email = await db.Users.Where(u => u.Id == d.UserId).Select(u => u.Email).FirstOrDefaultAsync(ct);
                return email is null ? new() : new() { (email, null) };
            default: return new();
        }
    }

    public async Task<DeliveryStats> StatsAsync(Guid? campaignId, DeliveryStatus? status, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.NotifySend, ct);
        var q = db.NotificationDeliveries.AsNoTracking().Where(d => campaignId == null || d.CampaignId == campaignId);
        var counts = await q.GroupBy(d => new { d.Channel, d.Status }).Select(g => new { g.Key.Channel, g.Key.Status, N = g.Count() }).ToListAsync(ct);
        var by = counts.GroupBy(x => x.Channel).ToDictionary(g => g.Key, g => g.ToDictionary(x => x.Status.ToString(), x => x.N));
        var recent = await q.Where(d => status == null || d.Status == status).OrderByDescending(d => d.CreatedAt).Take(200)
            .Join(db.Users, d => d.UserId, u => u.Id, (d, u) => new { d, u.FullName }).ToListAsync(ct);
        return new DeliveryStats(by, recent.Select(x => new DeliveryRow(x.d.Id, x.d.UserId, x.FullName, x.d.Channel, x.d.Title, x.d.Status, x.d.Attempts, x.d.LastError,
            x.d.Locale, x.d.LocaleFallback, x.d.CreatedAt, x.d.SentAt, x.d.CampaignId)).ToList());
    }

    /// <summary>Puts failed deliveries back in the queue (after a provider outage is fixed).</summary>
    public async Task<int> RetryFailedAsync(Guid? campaignId, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.NotifySend, ct);
        var now = clock.UtcNow;
        return await db.NotificationDeliveries.Where(d => (d.Status == DeliveryStatus.Failed || d.Status == DeliveryStatus.NotConfigured) && (campaignId == null || d.CampaignId == campaignId))
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, DeliveryStatus.Queued).SetProperty(d => d.Attempts, 0).SetProperty(d => d.NextAttemptAt, now), ct);
    }
}

/// <summary>A person's notification preferences, push devices and signed-in sessions.</summary>
public class PreferenceService(IAppDbContext db, ICurrentUser current, IClock clock, AuditService audit)
{
    public async Task<PreferencesDto> GetAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var p = await db.UserPreferences.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == me, ct) ?? new UserPreference { UserId = me };
        return ToDto(p);
    }

    public async Task<PreferencesDto> SaveAsync(PreferencesDto req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var p = await db.UserPreferences.FirstOrDefaultAsync(x => x.UserId == me, ct);
        if (p is null) { p = new UserPreference { UserId = me }; db.UserPreferences.Add(p); }
        var optingIn = req.WhatsApp && !p.WhatsApp;
        p.QuietFrom = req.QuietFrom; p.QuietTo = req.QuietTo; p.Push = req.Push; p.Email = req.Email; p.WhatsApp = req.WhatsApp;
        if (optingIn) p.WhatsAppOptInAt = clock.UtcNow;
        if (!req.WhatsApp) p.WhatsAppOptInAt = null;
        p.MutedCategories = (req.MutedCategories ?? new()).Where(c => c is not (NotificationCategory.Announcement or NotificationCategory.Poke)).Distinct().ToList();
        p.UpdatedAt = clock.UtcNow;
        if (optingIn || (!req.WhatsApp && p.WhatsAppOptInAt is null)) audit.Record(optingIn ? "whatsapp.opt_in" : "whatsapp.opt_out", "user", me);
        await db.SaveChangesAsync(ct);
        return ToDto(p);
    }

    public async Task RegisterDeviceAsync(RegisterDeviceRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        if (string.IsNullOrWhiteSpace(req.Token) || req.Token.Length > 4096) throw AppException.Validation("device.token", "Invalid device token.");
        if (req.Platform is not ("android" or "ios" or "web")) throw AppException.Validation("device.platform", "Platform is android, ios or web.");
        if ((req.Platform == "web" || req.Token.StartsWith('{')) && !WebPushEndpoint.IsAllowed(req.Token)) throw AppException.Validation("device.endpoint", "This browser's push service is not supported.");
        var d = await db.Devices.FirstOrDefaultAsync(x => x.Token == req.Token, ct);
        if (d is null) { d = new Device { Token = req.Token, RegisteredAt = clock.UtcNow }; db.Devices.Add(d); }
        d.UserId = me; d.Platform = req.Platform; d.AppVersion = req.AppVersion; d.LastSeenAt = clock.UtcNow; d.InvalidatedAt = null;
        await db.SaveChangesAsync(ct);
    }

    public async Task UnregisterDeviceAsync(string token, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await db.Devices.Where(x => x.UserId == me && x.Token == token).ExecuteDeleteAsync(ct);
    }

    public async Task<List<SessionDto>> SessionsAsync(Guid? currentFamily, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var now = clock.UtcNow;
        var rows = await db.RefreshTokens.AsNoTracking().Where(t => t.UserId == me).ToListAsync(ct);
        return rows.GroupBy(t => t.FamilyId)
            .Where(g => g.Any(t => t.RevokedAt == null && t.ExpiresAt > now))
            .Select(g => new SessionDto(g.Key, g.OrderByDescending(t => t.CreatedAt).First().DeviceName, g.Min(t => t.CreatedAt), g.Max(t => t.CreatedAt), g.Key == currentFamily))
            .OrderByDescending(s => s.LastUsedAt).ToList();
    }

    /// <summary>Signs one device out: every token in that session is revoked.</summary>
    public async Task SignOutSessionAsync(Guid familyId, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var now = clock.UtcNow;
        var n = await db.RefreshTokens.Where(t => t.UserId == me && t.FamilyId == familyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now).SetProperty(t => t.RevokedReason, "signed out from devices screen"), ct);
        if (n == 0) throw AppException.NotFound("Session");
        audit.Record("session.signed_out", "user", me, after: new { familyId });
        await db.SaveChangesAsync(ct);
    }

    private static PreferencesDto ToDto(UserPreference p) => new(p.QuietFrom, p.QuietTo, p.Push, p.Email, p.WhatsApp, p.WhatsAppOptInAt, p.MutedCategories);
}
