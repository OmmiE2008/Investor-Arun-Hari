namespace Sureshot.Domain.Goals;

public enum MetricKind
{
    Outcome = 0,
    Activity = 1,
}

public enum MetricPeriod
{
    Annual = 0,
    Weekly = 1,
    Daily = 2,
}

/// <summary>A goal measure, configurable per cohort (null cohort = programme default).</summary>
public class GoalMetricDefinition : Entity
{
    public Guid? CohortId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public Dictionary<string, string> NameI18n { get; set; } = new();
    public string Unit { get; set; } = "";
    public MetricKind Kind { get; set; }
    public MetricPeriod Period { get; set; }
    public string Definition { get; set; } = "";
    public bool Required { get; set; }
    public decimal Min { get; set; }
    public decimal Max { get; set; } = 1_000_000_000;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Work in progress before submission. Discarded once the goal is locked.</summary>
public class GoalDraft
{
    public Guid EnrolmentId { get; set; }
    public Dictionary<string, decimal> Values { get; set; } = new();
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>A locked goal. Rows are insert-only: the database rejects updates and deletes.</summary>
public class GoalVersion : Entity
{
    public Guid EnrolmentId { get; set; }
    public int VersionNumber { get; set; }
    public DateTimeOffset LockedAt { get; set; }
    public Guid SubmittedBy { get; set; }
    public string DeclarationText { get; set; } = "";
    public Guid? ResetRequestId { get; set; }
    public Dictionary<string, decimal> Values { get; set; } = new();
    /// <summary>Month-by-month split of annual outcomes: metric code → 12 values from the programme start month.</summary>
    public Dictionary<string, decimal[]> MonthlyBreakdown { get; set; } = new();
    /// <summary>Planner output at the time of locking, labelled as a projection.</summary>
    public string PlannerSnapshotJson { get; set; } = "{}";
}

/// <summary>Points at the current version. Exactly one row per enrolment; the only goal row ever updated.</summary>
public class GoalCurrent
{
    public Guid EnrolmentId { get; set; }
    public Guid GoalVersionId { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public enum ResetStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
}

public class GoalResetRequest : Entity
{
    public Guid EnrolmentId { get; set; }
    public Guid CurrentVersionId { get; set; }
    public Guid RequestedBy { get; set; }
    public string Reason { get; set; } = "";
    public Dictionary<string, decimal> Proposed { get; set; } = new();
    public ResetStatus Status { get; set; }
    public DateTimeOffset RequestedAt { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecisionNote { get; set; }
    public Guid? NewVersionId { get; set; }
}
