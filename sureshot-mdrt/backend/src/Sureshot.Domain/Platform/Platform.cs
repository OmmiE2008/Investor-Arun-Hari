namespace Sureshot.Domain.Platform;

/// <summary>Append-only record of every sensitive change. The database rejects updates and deletes.</summary>
public class AuditLog : Entity
{
    public DateTimeOffset At { get; set; }
    public Guid? ActorUserId { get; set; }
    public string Action { get; set; } = "";
    public string EntityType { get; set; } = "";
    public string? EntityId { get; set; }
    public string? Reason { get; set; }
    public string? BeforeJson { get; set; }
    public string? AfterJson { get; set; }
    public string? IpAddress { get; set; }
}

public class Language
{
    public string Code { get; set; } = "";
    public string EnglishName { get; set; } = "";
    public string NativeName { get; set; } = "";
    public bool IsRightToLeft { get; set; }
    /// <summary>Shown to users only once its translations have been reviewed.</summary>
    public bool IsEnabled { get; set; }
    public int SortOrder { get; set; }
}

public enum TranslationStatus
{
    Draft = 0,
    Approved = 1,
    Retired = 2,
}

/// <summary>One UI string in one locale and version. The app is served only approved strings.</summary>
public class TranslationString : Entity
{
    public string Key { get; set; } = "";
    public string Locale { get; set; } = "en";
    public int Version { get; set; } = 1;
    public string Text { get; set; } = "";
    public TranslationStatus Status { get; set; }
    public Guid? ReviewedBy { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Module switch. A module is visible to agents only while its switch is on.</summary>
public class FeatureFlag
{
    public string Key { get; set; } = "";
    public string Description { get; set; } = "";
    public bool IsEnabled { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
}

public class SystemSetting
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
    public string Description { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Email queued for delivery. A background sender delivers it once an email provider is configured.</summary>
public class OutboxEmail : Entity
{
    public string To { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Body { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? SentAt { get; set; }
    public int Attempts { get; set; }
    public string? LastError { get; set; }
}

public enum ConsentKind
{
    PrivacyNotice = 0,
    ProgrammeTerms = 1,
    Purpose = 2,
}

/// <summary>A versioned consent text in one locale. Publishing a new version forces re-acceptance.</summary>
public class ConsentDocument : Entity
{
    /// <summary>Stable key, e.g. privacy_notice, programme_terms, purpose.assessment.</summary>
    public string DocumentKey { get; set; } = "";
    public ConsentKind Kind { get; set; }
    public int Version { get; set; }
    public string Locale { get; set; } = "en";
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public bool IsRequired { get; set; } = true;
    public DateTimeOffset? PublishedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class ConsentAcceptance : Entity
{
    public Guid UserId { get; set; }
    public string DocumentKey { get; set; } = "";
    public int Version { get; set; }
    public Guid DocumentId { get; set; }
    public bool Accepted { get; set; }
    public DateTimeOffset At { get; set; }
    public string? IpAddress { get; set; }
}
