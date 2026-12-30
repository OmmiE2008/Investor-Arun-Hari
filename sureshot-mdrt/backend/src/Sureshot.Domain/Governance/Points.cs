namespace Sureshot.Domain.Governance;

/// <summary>How many points one kind of recorded activity earns. The codes are fixed; admins change the points or switch a rule off.</summary>
public class PointRule
{
    public const string ReportOnTime = "report_on_time", TargetsHit = "targets_hit", StreakWeek = "streak_week", LessonDone = "lesson_done",
        SessionAttended = "session_attended", PolicyVerified = "policy_verified", BadgeEarned = "badge_earned";

    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public int Points { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
}

public enum PointKind
{
    /// <summary>Earned from recorded activity.</summary>
    Earned = 0,
    /// <summary>Given by a person, with a reason.</summary>
    Bonus = 1,
    /// <summary>Spent in the reward shop (negative).</summary>
    Spent = 2,
    /// <summary>Returned because a shop request was not approved.</summary>
    Refund = 3,
}

/// <summary>Points ledger. Append-only (the database rejects updates); one entry per person and source, so nothing is counted twice.</summary>
public class PointEntry : Entity
{
    public Guid UserId { get; set; }
    public PointKind Kind { get; set; }
    public int Points { get; set; }
    public string? RuleCode { get; set; }
    public string Reason { get; set; } = "";
    /// <summary>What earned it, e.g. report:2027-01-12 or policy:{id}. Unique per person.</summary>
    public string SourceKey { get; set; } = "";
    public Guid? ByUserId { get; set; }
    public DateTimeOffset At { get; set; }
}

/// <summary>Something agents can ask for with their points. Each request goes through the normal reward approval.</summary>
public class ShopItem : Entity
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Icon { get; set; } = "trophy";
    public int Cost { get; set; }
    /// <summary>Null means no limit.</summary>
    public int? Stock { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
}
