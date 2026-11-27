namespace Sureshot.Domain.Governance;

public enum ConsequenceType
{
    /// <summary>Reminder, coaching, warning, mandatory mentoring, improvement plan, disqualification or programme review.</summary>
    NonMonetary = 0,
    /// <summary>A money amount. Only allowed once the policy is marked legally reviewed and the agent has accepted it.</summary>
    Monetary = 1,
}

/// <summary>
/// What a breach is and how it is handled. Configured separately from cases (blueprint 10.3).
/// Editing a published policy creates a new version; cases keep the version they were opened under.
/// </summary>
public class AccountabilityPolicy : Entity
{
    public string Code { get; set; } = "";
    public int Version { get; set; } = 1;
    public string Name { get; set; } = "";
    /// <summary>The exact trigger, in plain words.</summary>
    public string Trigger { get; set; } = "";
    public string EvidenceRequired { get; set; } = "";
    public ConsequenceType Consequence { get; set; }
    /// <summary>Non-monetary actions allowed, e.g. warning, mandatory_mentoring, improvement_plan.</summary>
    public List<string> Actions { get; set; } = new();
    public decimal? Amount { get; set; }
    /// <summary>How the amount is calculated when it is not fixed.</summary>
    public string? AmountFormula { get; set; }
    /// <summary>Most an agent can be liable for under this policy over the programme.</summary>
    public decimal? MaxLiability { get; set; }
    public int NoticePeriodDays { get; set; } = 3;
    public int ResponseWindowDays { get; set; } = 7;
    public int AppealWindowDays { get; set; } = 7;
    public string AppealProcess { get; set; } = "";
    /// <summary>Who makes the final decision, e.g. "Super Admin or a designated independent reviewer".</summary>
    public string FinalAuthority { get; set; } = "";
    /// <summary>Monetary policies stay unusable until Indian legal counsel has reviewed them (decision D-11).</summary>
    public bool LegallyReviewed { get; set; }
    public string? LegalReviewNote { get; set; }
    public Guid? LegalReviewRecordedBy { get; set; }
    public DateTimeOffset? LegalReviewRecordedAt { get; set; }
    /// <summary>Rewards and penalties take effect from this date (the brief sets settlement for January 2028).</summary>
    public DateOnly? EffectiveFrom { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset? PublishedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedBy { get; set; }

    /// <summary>The consent key agents accept to agree to this policy.</summary>
    public string ConsentKey => "policy." + Code;
}

public enum CaseStatus
{
    Flagged = 0,
    UnderReview = 1,
    NoticeIssued = 2,
    ResponseReceived = 3,
    AppealPending = 4,
    Upheld = 5,
    Overturned = 6,
    Closed = 7,
}

/// <summary>What happened under a policy to one agent. Moves only along <see cref="CaseRules.Allowed"/>.</summary>
public class AccountabilityCase : Entity
{
    public string Number { get; set; } = "";
    public Guid AgentId { get; set; }
    public Guid PolicyId { get; set; }
    public int PolicyVersion { get; set; }
    public CaseStatus Status { get; set; }
    public string Summary { get; set; } = "";
    /// <summary>"system" when raised by the early warning engine, otherwise "admin".</summary>
    public string Source { get; set; } = "admin";
    public Guid RaisedBy { get; set; }
    public DateTimeOffset RaisedAt { get; set; }
    public Guid? ReviewerId { get; set; }
    public string? NoticeText { get; set; }
    public DateTimeOffset? NoticeIssuedAt { get; set; }
    public DateTimeOffset? ResponseDueAt { get; set; }
    public string? AgentResponse { get; set; }
    public DateTimeOffset? RespondedAt { get; set; }
    public string? AppealText { get; set; }
    public DateTimeOffset? AppealedAt { get; set; }
    public DateTimeOffset? AppealDueAt { get; set; }
    /// <summary>The proposed consequence, stated in the notice.</summary>
    public string? ProposedAction { get; set; }
    public decimal? ProposedAmount { get; set; }
    /// <summary>Set only by an authorised, independent decision.</summary>
    public decimal? FinalAmount { get; set; }
    public string? FinalAction { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecisionReason { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public static class CaseRules
{
    /// <summary>Permitted next states (blueprint 10.3 table).</summary>
    public static readonly IReadOnlyDictionary<CaseStatus, CaseStatus[]> Allowed = new Dictionary<CaseStatus, CaseStatus[]>
    {
        [CaseStatus.Flagged] = new[] { CaseStatus.UnderReview, CaseStatus.Closed },
        [CaseStatus.UnderReview] = new[] { CaseStatus.NoticeIssued, CaseStatus.Closed },
        [CaseStatus.NoticeIssued] = new[] { CaseStatus.ResponseReceived, CaseStatus.AppealPending, CaseStatus.Upheld, CaseStatus.Overturned },
        [CaseStatus.ResponseReceived] = new[] { CaseStatus.AppealPending, CaseStatus.Upheld, CaseStatus.Overturned },
        [CaseStatus.AppealPending] = new[] { CaseStatus.Upheld, CaseStatus.Overturned },
        [CaseStatus.Upheld] = new[] { CaseStatus.Closed, CaseStatus.AppealPending },
        [CaseStatus.Overturned] = new[] { CaseStatus.Closed },
        [CaseStatus.Closed] = Array.Empty<CaseStatus>(),
    };

    public static bool CanMove(CaseStatus from, CaseStatus to) => Allowed.TryGetValue(from, out var next) && next.Contains(to);
}

/// <summary>Evidence attached to a case. Never edited; a correction is a new item.</summary>
public class CaseEvidence : Entity
{
    public Guid CaseId { get; set; }
    public Guid AddedBy { get; set; }
    /// <summary>admin, agent or system.</summary>
    public string Party { get; set; } = "admin";
    public string Description { get; set; } = "";
    public Guid? FileId { get; set; }
    public string? DataJson { get; set; }
    public DateTimeOffset At { get; set; }
}

/// <summary>Every status change of a case, in order. Insert-only.</summary>
public class CaseEvent : Entity
{
    public Guid CaseId { get; set; }
    public DateTimeOffset At { get; set; }
    public Guid ActorId { get; set; }
    public CaseStatus? From { get; set; }
    public CaseStatus To { get; set; }
    public string? Note { get; set; }
}

public enum LedgerEntryType
{
    Charge = 0,
    Reversal = 1,
    Adjustment = 2,
    Settlement = 3,
}

/// <summary>Penalty ledger. Append-only (the database rejects updates and deletes); corrections are reversal entries.</summary>
public class PenaltyLedgerEntry : Entity
{
    public Guid AgentId { get; set; }
    public Guid? CaseId { get; set; }
    public LedgerEntryType Type { get; set; }
    /// <summary>Positive owes the programme; reversals are negative.</summary>
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "INR";
    public string Reference { get; set; } = "";
    public string? Note { get; set; }
    public Guid? ReversesEntryId { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public Guid PostedBy { get; set; }
    public DateTimeOffset PostedAt { get; set; }
}

public enum RewardKind
{
    Achievement = 0,
    Consistency = 1,
    Learning = 2,
    Improvement = 3,
    Competition = 4,
    BusinessMilestone = 5,
    Recognition = 6,
}

public enum RewardStatus
{
    Proposed = 0,
    Approved = 1,
    Rejected = 2,
    Fulfilled = 3,
}

/// <summary>A reward moving through approval and fulfilment. Each money or item movement is also posted to the reward ledger.</summary>
public class Reward : Entity
{
    public Guid AgentId { get; set; }
    public RewardKind Kind { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public decimal? Value { get; set; }
    public string? Evidence { get; set; }
    /// <summary>Where it came from, e.g. achievement:streak_30 or competition:{id}.</summary>
    public string? SourceKey { get; set; }
    public RewardStatus Status { get; set; }
    public Guid ProposedBy { get; set; }
    public DateTimeOffset ProposedAt { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecisionNote { get; set; }
    public DateTimeOffset? FulfilledAt { get; set; }
    public string? FulfilmentNote { get; set; }
}

/// <summary>Reward ledger. Append-only, like the penalty ledger.</summary>
public class RewardLedgerEntry : Entity
{
    public Guid AgentId { get; set; }
    public Guid RewardId { get; set; }
    public LedgerEntryType Type { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "INR";
    public string Reference { get; set; } = "";
    public DateOnly EffectiveFrom { get; set; }
    public Guid PostedBy { get; set; }
    public DateTimeOffset PostedAt { get; set; }
}

public enum AchievementCriterion
{
    ReportingStreak = 0,
    LessonsCompleted = 1,
    VerifiedPolicies = 2,
    VerifiedPremium = 3,
    DisciplineAtLeast = 4,
    WebinarsAttended = 5,
    ImprovementPoints = 6,
    AssessmentSubmitted = 7,
}

/// <summary>A configurable badge. Earned automatically when the criterion is met, from recorded evidence.</summary>
public class Achievement : Entity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public Dictionary<string, string> NameI18n { get; set; } = new();
    public string Description { get; set; } = "";
    public RewardKind Kind { get; set; }
    public AchievementCriterion Criterion { get; set; }
    public decimal Threshold { get; set; }
    public string Icon { get; set; } = "trophy";
    /// <summary>Also proposes a reward for approval when earned.</summary>
    public bool ProposeReward { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
}

public class AgentAchievement : Entity
{
    public Guid UserId { get; set; }
    public Guid AchievementId { get; set; }
    public DateTimeOffset EarnedAt { get; set; }
    /// <summary>The measured value that met the threshold, e.g. "streak 30 days".</summary>
    public string Evidence { get; set; } = "";
}
