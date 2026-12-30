namespace Sureshot.Domain.Engagement;

public enum NotificationCategory
{
    Motivation = 0,
    Reminder = 1,
    Recognition = 2,
    Report = 3,
    Announcement = 4,
    Poke = 5,
}

/// <summary>Approved message text with one variant per language (prompt 10, blueprint FR-NOTIF-003).</summary>
public class NotificationTemplate : Entity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public NotificationCategory Category { get; set; }
    /// <summary>locale → title and body. Tokens: {name}, {day}, {discipline}, {streak}, {calls_target}, {cohort}.</summary>
    public Dictionary<string, MessageVariant> Variants { get; set; } = new();
    public string? Link { get; set; }
    /// <summary>Approved WhatsApp template name at the provider, when the message may also go by WhatsApp.</summary>
    public string? WhatsAppTemplate { get; set; }
    public bool IsApproved { get; set; }
    public Guid? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public record MessageVariant(string Title, string Body);

public enum CampaignStatus
{
    Draft = 0,
    Scheduled = 1,
    Paused = 2,
    Cancelled = 3,
    Completed = 4,
}

public enum Recurrence
{
    Once = 0,
    Daily = 1,
    Weekly = 2,
    Monthly = 3,
}

/// <summary>Who receives a campaign beyond the base audience, evaluated at send time.</summary>
public enum AudienceCondition
{
    Everyone = 0,
    NotReportedToday = 1,
    InactiveThreeDays = 2,
    TasksPending = 3,
    /// <summary>On a streak of three days or more that ends tonight without a report.</summary>
    StreakAtRisk = 4,
    GoalsNotSet = 5,
    AssessmentPending = 6,
    /// <summary>Reported today: for praise.</summary>
    ReportedToday = 7,
}

/// <summary>A scheduled send of one template to a filtered audience (blueprint FR-NOTIF-001/002, AD15/AD16).</summary>
public class NotificationCampaign : Entity
{
    public string Name { get; set; } = "";
    public Guid TemplateId { get; set; }
    public NotificationCategory Category { get; set; }
    public Guid? CohortId { get; set; }
    public List<Guid> GroupIds { get; set; } = new();
    public List<string> Locales { get; set; } = new();
    public int? MinYears { get; set; }
    public int? MaxYears { get; set; }
    /// <summary>Performance colours to include: green, amber, red. Empty = all.</summary>
    public List<string> Bands { get; set; } = new();
    /// <summary>Named agents (an individual send). Empty = everyone matching the filters.</summary>
    public List<Guid> AgentIds { get; set; } = new();
    public AudienceCondition Condition { get; set; }
    /// <summary>in_app is always on; push, whatsapp and email are added when configured and allowed.</summary>
    public List<string> Channels { get; set; } = new() { "in_app", "push" };
    public Recurrence Recurrence { get; set; }
    /// <summary>Local time in the cohort's time zone (India time when no cohort).</summary>
    public TimeOnly SendAt { get; set; } = new(8, 0);
    /// <summary>For Once: the date. For Weekly: ignored (see DayOfWeek). For Monthly: day of month.</summary>
    public DateOnly? Date { get; set; }
    /// <summary>ISO day for weekly sends (1 = Monday).</summary>
    public int? DayOfWeek { get; set; }
    public int? DayOfMonth { get; set; }
    public CampaignStatus Status { get; set; }
    /// <summary>Key of the last run, e.g. 2027-01-12. Prevents a second send in the same period.</summary>
    public string? LastRunKey { get; set; }
    public DateTimeOffset? LastRunAt { get; set; }
    public int LastRunRecipients { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public enum DeliveryStatus
{
    Queued = 0,
    Sent = 1,
    Delivered = 2,
    Failed = 3,
    /// <summary>Held for quiet hours; goes out when they end.</summary>
    Held = 4,
    /// <summary>The person opted out of the channel or category.</summary>
    Skipped = 5,
    /// <summary>The channel's provider account is not set up yet.</summary>
    NotConfigured = 6,
}

/// <summary>One message on one channel to one person, with provider response and retries (FR-NOTIF-005).</summary>
public class NotificationDelivery : Entity
{
    public Guid UserId { get; set; }
    public Guid? NotificationId { get; set; }
    public Guid? CampaignId { get; set; }
    public string Channel { get; set; } = "push";
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public string? Link { get; set; }
    public string? Locale { get; set; }
    public bool LocaleFallback { get; set; }
    public DeliveryStatus Status { get; set; }
    public int Attempts { get; set; }
    public string? ProviderMessageId { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? NextAttemptAt { get; set; }
    public DateTimeOffset? SentAt { get; set; }
}

/// <summary>A person's notification choices (FR-NOTIF-006). Accountability notices and security messages ignore mutes.</summary>
public class UserPreference
{
    public Guid UserId { get; set; }
    public TimeOnly? QuietFrom { get; set; } = new(21, 30);
    public TimeOnly? QuietTo { get; set; } = new(7, 0);
    public bool Push { get; set; } = true;
    public bool Email { get; set; } = true;
    /// <summary>WhatsApp needs an explicit opt-in (official Business Platform rules).</summary>
    public bool WhatsApp { get; set; }
    public DateTimeOffset? WhatsAppOptInAt { get; set; }
    public List<NotificationCategory> MutedCategories { get; set; } = new();
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>A phone or browser registered for push (device token lifecycle, blueprint 13.3).</summary>
public class Device : Entity
{
    public Guid UserId { get; set; }
    public string Platform { get; set; } = "android";
    public string Token { get; set; } = "";
    public string? AppVersion { get; set; }
    public DateTimeOffset RegisteredAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
    /// <summary>Set when the provider reports the token as invalid; the device stops receiving push.</summary>
    public DateTimeOffset? InvalidatedAt { get; set; }
}
