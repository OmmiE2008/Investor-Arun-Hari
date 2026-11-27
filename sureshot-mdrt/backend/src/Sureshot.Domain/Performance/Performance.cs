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
    /// <summary>Individual ranks agents; Group ranks the competition's groups by the average of their members.</summary>
    public CompetitionMode Mode { get; set; }
    /// <summary>Only members of these groups take part (empty = everyone in the cohort).</summary>
    public List<Guid> GroupIds { get; set; } = new();
    /// <summary>Points per unit of the metric (e.g. 1 point per verified policy).</summary>
    public decimal PointsPerUnit { get; set; } = 1;
    /// <summary>Most points one agent can score, so raw volume alone cannot run away with it.</summary>
    public decimal? CapPerAgent { get; set; }
    /// <summary>Order for equal scores, published with the rules: "verified_then_name" or "name".</summary>
    public string TieBreak { get; set; } = "verified_then_name";
    /// <summary>Published scoring rules in plain words; fixed once the competition starts except by an audited correction.</summary>
    public string Rules { get; set; } = "";
    public int RulesVersion { get; set; } = 1;
    /// <summary>"weekly", "monthly" or "custom". Weekly and monthly competitions name winners per period.</summary>
    public string Period { get; set; } = "custom";
}

public enum CompetitionMode
{
    Individual = 0,
    Group = 1,
}

/// <summary>Audited correction to one agent's score: points added or removed, or disqualification for a verified rule breach.</summary>
public class CompetitionCorrection : Entity
{
    public Guid CompetitionId { get; set; }
    public Guid AgentId { get; set; }
    public decimal PointsAdjustment { get; set; }
    public bool Disqualified { get; set; }
    public string Reason { get; set; } = "";
    public Guid By { get; set; }
    public DateTimeOffset At { get; set; }
}

/// <summary>A published leaderboard. Later corrections create a new snapshot instead of rewriting this one.</summary>
public class LeaderboardSnapshot : Entity
{
    public Guid CompetitionId { get; set; }
    public string Label { get; set; } = "";
    public DateTimeOffset PublishedAt { get; set; }
    public Guid PublishedBy { get; set; }
    public string RowsJson { get; set; } = "[]";
    public bool IsFinal { get; set; }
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
