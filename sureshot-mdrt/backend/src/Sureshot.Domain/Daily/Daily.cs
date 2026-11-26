namespace Sureshot.Domain.Daily;

public enum ReportStatus
{
    Submitted = 0,
    Late = 1,
}

/// <summary>An agent's activity for one programme day. Editable until the cohort's cut-off plus grace, then locked.</summary>
public class DailyReport : Entity
{
    public Guid EnrolmentId { get; set; }
    public DateOnly Date { get; set; }
    public int ProgrammeDay { get; set; }
    /// <summary>Activity counts keyed by activity code (calls, prospects, meetings, presentations, policies, premium).</summary>
    public Dictionary<string, decimal> Values { get; set; } = new();
    public string? Note { get; set; }
    public ReportStatus Status { get; set; }
    public DateTimeOffset SubmittedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public enum EventKind
{
    Task = 0,
    Webinar = 1,
    Deadline = 2,
    Event = 3,
    Holiday = 4,
}

/// <summary>A dated item on a cohort calendar (or every cohort when CohortId is null). Holidays pause reporting.</summary>
public class ProgrammeEvent : Entity
{
    public Guid? CohortId { get; set; }
    public DateOnly Date { get; set; }
    public TimeOnly? StartTime { get; set; }
    public int? DurationMinutes { get; set; }
    public EventKind Kind { get; set; }
    public string Title { get; set; } = "";
    public Dictionary<string, string> TitleI18n { get; set; } = new();
    public string? Description { get; set; }
    public string? JoinUrl { get; set; }
    public bool Mandatory { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Marks an agent as having joined a webinar or completed a calendar task.</summary>
public class EventAttendance
{
    public Guid EventId { get; set; }
    public Guid UserId { get; set; }
    public DateTimeOffset At { get; set; }
}

public enum LeaveStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
    Cancelled = 3,
}

public class LeaveRequest : Entity
{
    public Guid EnrolmentId { get; set; }
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public string Reason { get; set; } = "";
    public LeaveStatus Status { get; set; }
    public DateTimeOffset RequestedAt { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecisionNote { get; set; }
    public int Days => To.DayNumber - From.DayNumber + 1;
}

/// <summary>In-app notification. Push and WhatsApp delivery go through providers configured later by the Super Admin.</summary>
public class Notification : Entity
{
    public Guid UserId { get; set; }
    public string Kind { get; set; } = "";
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public string? Link { get; set; }
    /// <summary>Prevents the same reminder being sent twice (e.g. report-due:2027-01-12).</summary>
    public string? DedupKey { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
}
