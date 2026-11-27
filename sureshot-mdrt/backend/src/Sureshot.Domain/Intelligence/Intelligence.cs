namespace Sureshot.Domain.Intelligence;

public enum AlertSeverity
{
    Low = 0,
    Medium = 1,
    High = 2,
}

public enum AlertStatus
{
    Open = 0,
    Acknowledged = 1,
    Resolved = 2,
    Dismissed = 3,
}

/// <summary>Early-warning signal about an agent who may need help (blueprint 4.9, intervention_alerts). Never a penalty.</summary>
public class InterventionAlert : Entity
{
    public Guid AgentId { get; set; }
    /// <summary>no_report, low_discipline, discipline_drop, no_business, missed_session, assessment_pending, inactive, query_overdue.</summary>
    public string Kind { get; set; } = "";
    public AlertSeverity Severity { get; set; }
    public string Title { get; set; } = "";
    public string Detail { get; set; } = "";
    public string? SuggestedAction { get; set; }
    public AlertStatus Status { get; set; }
    public Guid? AssignedTo { get; set; }
    /// <summary>One alert per agent, kind and period, so the daily scan never repeats itself.</summary>
    public string DedupKey { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? AcknowledgedAt { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public Guid? ResolvedBy { get; set; }
    public string? ResolutionNote { get; set; }
}

public enum PlanItemStatus
{
    NotStarted = 0,
    InProgress = 1,
    Done = 2,
}

public record PlanItem(Guid Id, string Area, string Goal, List<string> Actions, List<Guid> CourseIds, DateOnly? DueDate, PlanItemStatus Status, string? MentorNote);

/// <summary>An agent's individual development plan, generated from the profile and edited by the mentor (blueprint 4.9).</summary>
public class DevelopmentPlan : Entity
{
    public Guid AgentId { get; set; }
    public List<PlanItem> Items { get; set; } = new();
    public int Version { get; set; } = 1;
    public DateTimeOffset GeneratedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
}

public enum MdrtBasis
{
    FirstYearPremium = 0,
    FirstYearCommission = 1,
    TotalIncome = 2,
}

/// <summary>
/// MDRT qualification requirement for a year, entered by the Super Admin from the official MDRT publication.
/// Progress shows it as provisional until someone marks it verified against that source.
/// </summary>
public class MdrtCriterion : Entity
{
    public int Year { get; set; }
    public MdrtBasis Basis { get; set; }
    public decimal Threshold { get; set; }
    public string Currency { get; set; } = "INR";
    public string Source { get; set; } = "";
    public string? Notes { get; set; }
    public bool Verified { get; set; }
    public Guid? VerifiedBy { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>An agent's private reasons ("my why"). Only the agent can read it; it is never shown to staff or other agents.</summary>
public class PrivateMotivation
{
    public Guid UserId { get; set; }
    public string Text { get; set; } = "";
    public List<string> Goals { get; set; } = new();
    public DateTimeOffset UpdatedAt { get; set; }
}
