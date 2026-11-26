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
}

public enum LessonKind
{
    Article = 0,
    Video = 1,
    Quiz = 2,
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

public enum QueryStatus
{
    Open = 0,
    Answered = 1,
    Closed = 2,
}

/// <summary>An agent's question to the mentor team, answered in a thread.</summary>
public class MentorQuery : Entity
{
    public Guid AgentId { get; set; }
    public string Category { get; set; } = "General";
    public string Subject { get; set; } = "";
    public QueryStatus Status { get; set; }
    public Guid? AssignedTo { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public List<QueryMessage> Messages { get; set; } = new();
}

public class QueryMessage : Entity
{
    public Guid QueryId { get; set; }
    public Guid AuthorId { get; set; }
    public string Body { get; set; } = "";
    public DateTimeOffset At { get; set; }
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
}

public enum PostKind
{
    Win = 0,
    Tip = 1,
    Question = 2,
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
}

public class PostCheer
{
    public Guid PostId { get; set; }
    public Guid UserId { get; set; }
}

public enum ContentKind
{
    Document = 0,
    Video = 1,
    Link = 2,
    Script = 3,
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
}
