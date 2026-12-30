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
    /// <summary>When the phone copy was queued (or decided against). Null means the delivery job still has to look at it.</summary>
    public DateTimeOffset? PushedAt { get; set; }
}

public enum TaskType
{
    Checkbox = 0,
    Numeric = 1,
    Duration = 2,
    Notes = 3,
    Evidence = 4,
}

public enum TaskFrequency
{
    Daily = 0,
    Weekly = 1,
    Monthly = 2,
}

public enum TaskSection
{
    Morning = 0,
    Afternoon = 1,
    Evening = 2,
}

public enum TaskPriority
{
    Low = 0,
    Normal = 1,
    High = 2,
}

/// <summary>
/// An admin-configured task in the daily, weekly or monthly routine (prompt 9, blueprint FR-EXEC-001..003).
/// A numeric task linked to an activity code reads the agent's reported count; its target comes from the task or from the agent's goal.
/// </summary>
public class TaskDefinition : Entity
{
    public Guid? CohortId { get; set; }
    public string Code { get; set; } = "";
    public string Title { get; set; } = "";
    public Dictionary<string, string> TitleI18n { get; set; } = new();
    public string? Help { get; set; }
    public TaskSection Section { get; set; }
    public TaskType Type { get; set; }
    public TaskFrequency Frequency { get; set; }
    /// <summary>Days the task applies (ISO: 1 = Monday ... 7 = Sunday). For weekly tasks, the day it is due.</summary>
    public List<int> Days { get; set; } = new() { 1, 2, 3, 4, 5, 6 };
    /// <summary>For monthly tasks: day of month it is due (31 = last day).</summary>
    public int? DayOfMonth { get; set; }
    /// <summary>Daily report activity this task reads (calls, prospects, meetings...).</summary>
    public string? ActivityCode { get; set; }
    /// <summary>Fixed target for numeric or duration tasks; when empty, the agent's goal-based daily target is used.</summary>
    public decimal? Target { get; set; }
    public string? Unit { get; set; }
    public decimal Weight { get; set; } = 1;
    public TaskPriority Priority { get; set; } = TaskPriority.Normal;
    public TimeOnly? DueTime { get; set; }
    /// <summary>Most credit a task can give, in percent of its weight. 100 unless the task allows overachievement.</summary>
    public int MaxCreditPercent { get; set; } = 100;
    public bool EvidenceRequired { get; set; }
    public DateOnly? ActiveFrom { get; set; }
    public DateOnly? ActiveTo { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }

    public bool AppliesOn(DateOnly date)
    {
        if (!IsActive || (ActiveFrom is { } f && date < f) || (ActiveTo is { } t && date > t)) return false;
        var dow = (int)date.DayOfWeek == 0 ? 7 : (int)date.DayOfWeek;
        return Frequency switch
        {
            TaskFrequency.Daily => Days.Count == 0 || Days.Contains(dow),
            TaskFrequency.Weekly => Days.Count > 0 ? dow == Days[0] : dow == 6,
            TaskFrequency.Monthly => date.Day == Math.Min(DayOfMonth ?? 31, DateTime.DaysInMonth(date.Year, date.Month)),
            _ => false,
        };
    }
}

/// <summary>What the agent recorded against one task on one day (non-activity tasks; activity counts live on the daily report).</summary>
public class TaskEntry : Entity
{
    public Guid EnrolmentId { get; set; }
    public DateOnly Date { get; set; }
    public Guid TaskId { get; set; }
    public bool Done { get; set; }
    public decimal? Value { get; set; }
    public string? Notes { get; set; }
    public Guid? EvidenceFileId { get; set; }
    public string? EvidenceNote { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public enum CorrectionStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
}

/// <summary>A request to change a closed daily report. The original values are kept on the request when it is applied.</summary>
public class ReportCorrection : Entity
{
    public Guid EnrolmentId { get; set; }
    public DateOnly Date { get; set; }
    public Dictionary<string, decimal> Proposed { get; set; } = new();
    public Dictionary<string, decimal>? Original { get; set; }
    public string Reason { get; set; } = "";
    public CorrectionStatus Status { get; set; }
    public DateTimeOffset RequestedAt { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecisionNote { get; set; }
}

/// <summary>
/// The brief's discipline formula: (weighted completed applicable tasks ÷ applicable task weights) × 100.
/// Approved leave, holidays and tasks without a target are excluded from the denominator; numeric tasks score
/// min(actual ÷ target, cap) where the cap is 100% unless the task allows more. Period scores add up units; they are
/// never an average of daily percentages. A zero denominator means "not applicable", not 0%.
/// </summary>
public static class DisciplineCalculator
{
    public record TaskResult(DateOnly Date, Guid TaskId, string Code, string Title, decimal Weight, decimal Completion, bool Applicable, string? Detail);

    public record Period(decimal Earned, decimal Possible)
    {
        public int? Percent => Possible <= 0 ? null : (int)Math.Round(100 * Earned / Possible, MidpointRounding.AwayFromZero);
    }

    /// <summary>Completion (0..cap) of one task on one day, or null when the task is not applicable (no target).</summary>
    public static decimal? Completion(TaskDefinition t, decimal? value, bool done, string? notes, bool hasEvidence, decimal? goalTarget)
    {
        var cap = Math.Max(100, t.MaxCreditPercent) / 100m;
        switch (t.Type)
        {
            case TaskType.Checkbox:
                return done ? 1 : 0;
            case TaskType.Notes:
                return string.IsNullOrWhiteSpace(notes) ? 0 : 1;
            case TaskType.Evidence:
                return hasEvidence ? 1 : 0;
            default:
                var target = t.Target ?? goalTarget;
                if (target is not > 0) return null;
                var v = value ?? 0;
                if (t.EvidenceRequired && !hasEvidence) v = 0;
                return Math.Min(Math.Max(0, v) / target.Value, cap);
        }
    }

    public static Period Sum(IEnumerable<TaskResult> results)
    {
        var applicable = results.Where(r => r.Applicable).ToList();
        return new Period(applicable.Sum(r => r.Weight * r.Completion), applicable.Sum(r => r.Weight));
    }
}
