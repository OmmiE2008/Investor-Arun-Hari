namespace Sureshot.Domain.Learning;

/// <summary>Session types from the brief (prompt section 12).</summary>
public enum WebinarKind
{
    Weekly = 0,
    Product = 1,
    Motivation = 2,
    QuerySession = 3,
    Workshop = 4,
    OneToOne = 5,
    Category = 6,
}

public enum WebinarStatus
{
    Scheduled = 0,
    Live = 1,
    Completed = 2,
    Cancelled = 3,
}

/// <summary>A live session with audience, registration, capacity, attendance, recording and feedback (FR-LEARN-002/003).</summary>
public class Webinar : Entity
{
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public WebinarKind Kind { get; set; }
    /// <summary>Academy category, or the query category for a query-solving session.</summary>
    public string? Category { get; set; }
    public string Trainer { get; set; } = "";
    public Guid? TrainerUserId { get; set; }
    public string Locale { get; set; } = "en";
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
    public string TimeZone { get; set; } = "Asia/Kolkata";
    /// <summary>meet, zoom or other. The link is shown to registered agents only, shortly before the start.</summary>
    public string Provider { get; set; } = "meet";
    public string? JoinUrl { get; set; }
    public Guid? CohortId { get; set; }
    public List<Guid> GroupIds { get; set; } = new();
    public List<string> Locales { get; set; } = new();
    /// <summary>Named agents (a one-to-one or invited session). Empty = everyone matching the audience.</summary>
    public List<Guid> AgentIds { get; set; } = new();
    public int? Capacity { get; set; }
    public bool RegistrationRequired { get; set; } = true;
    public bool Mandatory { get; set; }
    /// <summary>Minutes present needed to count as attended.</summary>
    public int MinAttendanceMinutes { get; set; } = 30;
    public string? RecordingUrl { get; set; }
    public Guid? RecordingFileId { get; set; }
    public string? Resources { get; set; }
    /// <summary>Optional quiz lesson to take after the session.</summary>
    public Guid? QuizLessonId { get; set; }
    public WebinarStatus Status { get; set; }
    /// <summary>Shared by every session of a weekly series.</summary>
    public Guid? SeriesId { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public enum AttendanceSource
{
    None = 0,
    SelfJoin = 1,
    ProviderImport = 2,
    Manual = 3,
}

public class WebinarRegistration
{
    public Guid WebinarId { get; set; }
    public Guid UserId { get; set; }
    public DateTimeOffset RegisteredAt { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public DateTimeOffset? JoinedAt { get; set; }
    public int? MinutesPresent { get; set; }
    public bool Attended { get; set; }
    public AttendanceSource Source { get; set; }
    public Guid? CorrectedBy { get; set; }
    public string? CorrectionReason { get; set; }
    public int? Rating { get; set; }
    public string? Feedback { get; set; }
    public DateTimeOffset? FeedbackAt { get; set; }
}
