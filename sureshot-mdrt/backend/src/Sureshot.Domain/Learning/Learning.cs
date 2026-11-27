namespace Sureshot.Domain.Learning;

public class Course : Entity
{
    public string Title { get; set; } = "";
    public Dictionary<string, string> TitleI18n { get; set; } = new();
    public string Description { get; set; } = "";
    /// <summary>Links the course to a profile dimension so the coach can recommend it.</summary>
    public string? Dimension { get; set; }
    public int SortOrder { get; set; }
    public bool IsPublished { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public List<Lesson> Lessons { get; set; } = new();
    /// <summary>One of <see cref="AcademyCategories.All"/>.</summary>
    public string Category { get; set; } = "insurance_fundamentals";
    /// <summary>Language the course is taught in.</summary>
    public string Locale { get; set; } = "en";
    public string? Trainer { get; set; }
    /// <summary>Hidden from agents until this time (scheduled publication).</summary>
    public DateTimeOffset? PublishAt { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
    public bool Mandatory { get; set; }
    /// <summary>Access: empty = every enrolled agent.</summary>
    public List<Guid> CohortIds { get; set; } = new();
    public List<Guid> GroupIds { get; set; } = new();
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>The 15 training categories from the brief (prompt section 11).</summary>
public static class AcademyCategories
{
    public static readonly string[] All =
    {
        "lic_products", "insurance_fundamentals", "prospecting", "lead_generation", "sales_conversion", "objection_handling", "case_studies",
        "customer_relationship", "cross_selling", "referrals", "mdrt_preparation", "time_management", "mindset_motivation", "financial_planning",
        "professional_development",
    };
}

/// <summary>An agent's rating and comment on a course or a lesson.</summary>
public class LearningFeedback : Entity
{
    public Guid UserId { get; set; }
    public Guid CourseId { get; set; }
    public Guid? LessonId { get; set; }
    public int Rating { get; set; }
    public string? Comment { get; set; }
    public DateTimeOffset At { get; set; }
}

public enum LessonKind
{
    Article = 0,
    Video = 1,
    Quiz = 2,
    /// <summary>A PDF or document from private storage.</summary>
    Document = 3,
}

public record QuizItem(string Question, List<string> Options, int CorrectIndex);

public class Lesson : Entity
{
    public Guid CourseId { get; set; }
    public int Order { get; set; }
    public string Title { get; set; } = "";
    public LessonKind Kind { get; set; }
    public string Body { get; set; } = "";
    public string? VideoUrl { get; set; }
    public int Minutes { get; set; } = 5;
    public Guid? FileId { get; set; }
    public List<QuizItem> Quiz { get; set; } = new();
    /// <summary>Quiz pass mark in percent.</summary>
    public int PassMark { get; set; } = 60;
}

public class LessonProgress
{
    public Guid UserId { get; set; }
    public Guid LessonId { get; set; }
    public DateTimeOffset CompletedAt { get; set; }
    public int? Score { get; set; }
    public int Attempts { get; set; }
}

/// <summary>Ticket statuses from the brief. Open is "Submitted"; Answered is "Awaiting agent response".</summary>
public enum QueryStatus
{
    Open = 0,
    Answered = 1,
    Closed = 2,
    Assigned = 3,
    InProgress = 4,
    Resolved = 5,
}

public enum QueryPriority
{
    Low = 0,
    Normal = 1,
    High = 2,
    Urgent = 3,
}

/// <summary>The 11 query categories from the brief (prompt section 13).</summary>
public static class QueryCategories
{
    public static readonly string[] All =
    {
        "product_knowledge", "sales_objection", "prospecting", "customer_handling", "case_study", "underwriting", "policy_servicing", "claims",
        "motivation", "business_planning", "other",
    };
}

/// <summary>An agent's query ticket to the mentor team, answered in a thread, with SLA and escalation.</summary>
public class MentorQuery : Entity
{
    /// <summary>Sequential ticket number, shown as Q-000123.</summary>
    public int Number { get; set; }
    public Guid AgentId { get; set; }
    public string Category { get; set; } = "other";
    public string Subject { get; set; } = "";
    public QueryStatus Status { get; set; }
    public QueryPriority Priority { get; set; } = QueryPriority.Normal;
    public string Locale { get; set; } = "en";
    public Guid? AssignedTo { get; set; }
    public string? AssignmentReason { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? FirstResponseDueAt { get; set; }
    public DateTimeOffset? ResolutionDueAt { get; set; }
    public DateTimeOffset? FirstRespondedAt { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public int EscalationLevel { get; set; }
    public DateTimeOffset? EscalatedAt { get; set; }
    public int? Rating { get; set; }
    public string? Feedback { get; set; }
    public List<QueryMessage> Messages { get; set; } = new();
}

public class QueryMessage : Entity
{
    public Guid QueryId { get; set; }
    public Guid AuthorId { get; set; }
    public string Body { get; set; } = "";
    public List<Guid> FileIds { get; set; } = new();
    /// <summary>Internal note between staff; never shown to the agent.</summary>
    public bool Internal { get; set; }
    public DateTimeOffset At { get; set; }
}

/// <summary>What a mentor can answer, in which languages, and how many open tickets they take (assignment engine).</summary>
public class MentorProfile
{
    public Guid UserId { get; set; }
    public List<string> Expertise { get; set; } = new();
    public List<string> Languages { get; set; } = new() { "en" };
    public int MaxOpenQueries { get; set; } = 25;
    public bool Available { get; set; } = true;
    public DateTimeOffset UpdatedAt { get; set; }
}

public class MentorSlot : Entity
{
    public Guid MentorId { get; set; }
    public DateTimeOffset StartsAt { get; set; }
    public int Minutes { get; set; } = 30;
    public Guid? BookedBy { get; set; }
    public string? Topic { get; set; }
    public string? JoinUrl { get; set; }
}

public enum PostStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
    /// <summary>A moderator asked the author to edit and resubmit.</summary>
    ChangesRequested = 3,
    /// <summary>Hidden after reports or archived by a moderator.</summary>
    Hidden = 4,
}

/// <summary>Post categories from the brief (prompt section 14). The first three are kept for older posts.</summary>
public enum PostKind
{
    Win = 0,
    Tip = 1,
    Question = 2,
    SuccessStory = 3,
    CustomerExperience = 4,
    SalesLearning = 5,
    ObjectionHandling = 6,
    Motivation = 7,
    Milestone = 8,
    CaseStudy = 9,
}

/// <summary>Community post. Nothing is visible to other agents until a moderator approves it.</summary>
public class Post : Entity
{
    public Guid AuthorId { get; set; }
    public Guid CohortId { get; set; }
    public PostKind Kind { get; set; }
    public string Body { get; set; } = "";
    public PostStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? ModeratedBy { get; set; }
    public DateTimeOffset? ModeratedAt { get; set; }
    public string? ModerationNote { get; set; }
    public int Cheers { get; set; }
    /// <summary>Set for a post in a group room's feed; null = whole cohort.</summary>
    public Guid? GroupId { get; set; }
    public string Locale { get; set; } = "en";
    public Guid? FileId { get; set; }
    public bool IsFeatured { get; set; }
    public int Comments { get; set; }
    public int Reports { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
}

/// <summary>A reaction on a post (one per person). Kinds: like, celebrate, insightful, support.</summary>
public class PostCheer
{
    public Guid PostId { get; set; }
    public Guid UserId { get; set; }
    public string Reaction { get; set; } = "like";
}

public class PostComment : Entity
{
    public Guid PostId { get; set; }
    public Guid AuthorId { get; set; }
    public string Body { get; set; } = "";
    public bool Hidden { get; set; }
    public int Reports { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Someone reported a post or comment. Enough reports hide it until a moderator looks.</summary>
public class ContentReport : Entity
{
    public Guid ReporterId { get; set; }
    public Guid? PostId { get; set; }
    public Guid? CommentId { get; set; }
    public string Reason { get; set; } = "";
    public DateTimeOffset At { get; set; }
    public Guid? ResolvedBy { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public string? Resolution { get; set; }
}

public enum ContentKind
{
    Document = 0,
    Video = 1,
    Link = 2,
    Script = 3,
    Image = 4,
}

public enum ContentStatus
{
    Draft = 0,
    PendingApproval = 1,
    /// <summary>Approved; live from PublishAt.</summary>
    Approved = 2,
    Withdrawn = 3,
    Expired = 4,
}

/// <summary>The 11 content categories from the brief (prompt section 16).</summary>
public static class ContentCategories
{
    public static readonly string[] All =
    {
        "whatsapp_status", "poster", "reel", "short_video", "pdf", "product_explainer", "sales_script", "objection_script", "case_study",
        "training_document", "motivational",
    };
    /// <summary>Categories that carry product claims and need a second person to approve, with a source reference.</summary>
    public static readonly string[] Product = { "product_explainer", "sales_script", "objection_script" };
}

/// <summary>A view, download or share of a content item, for the distribution report.</summary>
public class ContentEvent
{
    public long Id { get; set; }
    public Guid ContentId { get; set; }
    public Guid UserId { get; set; }
    public string Kind { get; set; } = "download";
    public DateTimeOffset At { get; set; }
}

/// <summary>Approved material. Also the only knowledge the AI coach may answer from.</summary>
public class ContentItem : Entity
{
    public string Title { get; set; } = "";
    public ContentKind Kind { get; set; }
    public string? Url { get; set; }
    public string Body { get; set; } = "";
    public List<string> Tags { get; set; } = new();
    public string Locale { get; set; } = "en";
    public bool IsPublished { get; set; }
    /// <summary>Approved for the AI coach to quote.</summary>
    public bool CoachApproved { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public string Category { get; set; } = "training_document";
    public int Version { get; set; } = 1;
    public ContentStatus Status { get; set; }
    public Guid? UploadedBy { get; set; }
    public string? Owner { get; set; }
    /// <summary>Where product facts come from (circular, brochure, effective date).</summary>
    public string? SourceReference { get; set; }
    public Guid? FileId { get; set; }
    public List<Guid> CohortIds { get; set; } = new();
    public List<Guid> GroupIds { get; set; } = new();
    public DateTimeOffset? PublishAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public Guid? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public string? WithdrawnReason { get; set; }
    public int Downloads { get; set; }
    public int Shares { get; set; }
}
