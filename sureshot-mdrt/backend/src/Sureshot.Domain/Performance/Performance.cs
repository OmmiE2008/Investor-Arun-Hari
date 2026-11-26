namespace Sureshot.Domain.Performance;

public enum VerificationStatus
{
    Pending = 0,
    Verified = 1,
    Rejected = 2,
}

/// <summary>A policy the agent reports. Counts towards MDRT progress and competitions once verified.</summary>
public class BusinessEntry : Entity
{
    public Guid EnrolmentId { get; set; }
    public DateOnly Date { get; set; }
    public string PolicyNumber { get; set; } = "";
    public string CustomerInitials { get; set; } = "";
    public string PlanName { get; set; } = "";
    public decimal FirstYearPremium { get; set; }
    public decimal? SumAssured { get; set; }
    public VerificationStatus Status { get; set; }
    public DateTimeOffset ReportedAt { get; set; }
    public Guid? VerifiedBy { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public string? Note { get; set; }
}

public enum CompetitionMetric
{
    VerifiedPremium = 0,
    VerifiedPolicies = 1,
    ReportingStreak = 2,
    DisciplineScore = 3,
    Activity = 4,
}

public class Competition : Entity
{
    public Guid? CohortId { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public CompetitionMetric Metric { get; set; }
    /// <summary>Daily-report activity code when Metric is Activity.</summary>
    public string? ActivityCode { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public string? Prize { get; set; }
    public bool IsPublished { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public enum NoticeStatus
{
    Open = 0,
    Acknowledged = 1,
    Appealed = 2,
    Upheld = 3,
    Withdrawn = 4,
}

/// <summary>Accountability notice. No monetary penalty is attached unless a signed policy allows it (decision D-11).</summary>
public class Notice : Entity
{
    public Guid AgentId { get; set; }
    public string Kind { get; set; } = "Reminder";
    public string Reason { get; set; } = "";
    public Guid IssuedBy { get; set; }
    public DateTimeOffset IssuedAt { get; set; }
    public NoticeStatus Status { get; set; }
    public string? AppealText { get; set; }
    public DateTimeOffset? AppealedAt { get; set; }
    public Guid? DecidedBy { get; set; }
    public string? Decision { get; set; }
}
