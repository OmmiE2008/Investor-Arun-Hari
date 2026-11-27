namespace Sureshot.Domain.Programme;

public enum GroupKind
{
    Language = 0,
    Experience = 1,
    Geography = 2,
    Performance = 3,
    DevelopmentNeed = 4,
    Achievement = 5,
    Custom = 6,
}

/// <summary>
/// A set of agents used for community rooms, group competitions, targeted notifications and webinars.
/// Membership is either filled by a rule (language, experience band, state) or picked by hand.
/// </summary>
public class AgentGroup : Entity
{
    public Guid? CohortId { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public GroupKind Kind { get; set; }
    /// <summary>Rule: preferred language code.</summary>
    public string? RuleLocale { get; set; }
    /// <summary>Rule: years as agent, inclusive.</summary>
    public int? RuleMinYears { get; set; }
    public int? RuleMaxYears { get; set; }
    /// <summary>Rule: state or city.</summary>
    public string? RuleRegion { get; set; }
    /// <summary>Has a group room agents can post in (messages are moderated).</summary>
    public bool HasRoom { get; set; } = true;
    public string? PinnedMessage { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }

    public bool HasRule => RuleLocale is not null || RuleMinYears is not null || RuleMaxYears is not null || RuleRegion is not null;
}

public class GroupMember
{
    public Guid GroupId { get; set; }
    public Guid UserId { get; set; }
    public bool IsModerator { get; set; }
    public DateTimeOffset AddedAt { get; set; }
}

public enum GroupMessageStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
}

/// <summary>A message in a group room. Hidden from other members until a moderator approves it.</summary>
public class GroupMessage : Entity
{
    public Guid GroupId { get; set; }
    public Guid AuthorId { get; set; }
    public string Body { get; set; } = "";
    public GroupMessageStatus Status { get; set; }
    public Guid? ModeratedBy { get; set; }
    public string? ModerationNote { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
