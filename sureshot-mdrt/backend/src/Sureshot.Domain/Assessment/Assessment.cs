namespace Sureshot.Domain.Assessment;

public enum TemplateStatus
{
    Draft = 0,
    Published = 1,
    Archived = 2,
}

/// <summary>
/// One version of a question set. Templates sharing a <see cref="Code"/> are versions of the same assessment.
/// An attempt is pinned to the version it started on.
/// </summary>
public class AssessmentTemplate : Entity
{
    public string Code { get; set; } = "AGENT_ASSESSMENT";
    public string Name { get; set; } = "";
    public int Version { get; set; } = 1;
    public TemplateStatus Status { get; set; }
    public Guid? CopiedFromId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    public Guid? PublishedBy { get; set; }
    public List<AssessmentSection> Sections { get; set; } = new();
    public List<Question> Questions { get; set; } = new();
}

public class AssessmentSection : Entity
{
    public Guid TemplateId { get; set; }
    public int Number { get; set; }
    public string Title { get; set; } = "";
    /// <summary>Translations of the title keyed by locale (en is <see cref="Title"/>).</summary>
    public Dictionary<string, string> TitleI18n { get; set; } = new();
    public string? Description { get; set; }
    public bool AllOptional { get; set; }
    /// <summary>Answers visible only to the agent, their assigned mentor and the Super Admin.</summary>
    public bool Restricted { get; set; }
}

public enum QuestionType
{
    ShortText = 0,
    LongText = 1,
    SingleChoice = 2,
    MultipleChoice = 3,
    YesNo = 4,
    Numeric = 5,
    Rating = 6,
    Frequency = 7,
    Knowledge = 8,
    Scenario = 9,
}

public enum ConditionOp
{
    Equals = 0,
    NotEquals = 1,
}

/// <summary>Show this question only when another question's answer matches.</summary>
public record QuestionCondition(string QuestionCode, ConditionOp Op, string Value);

public class Question : Entity
{
    public Guid TemplateId { get; set; }
    public Guid SectionId { get; set; }
    /// <summary>Stable code across versions, e.g. Q5.2.</summary>
    public string Code { get; set; } = "";
    public int Order { get; set; }
    public QuestionType Type { get; set; }
    public string Text { get; set; } = "";
    public Dictionary<string, string> TextI18n { get; set; } = new();
    public string? WhyWeAsk { get; set; }
    public bool Required { get; set; }
    public bool Sensitive { get; set; }
    public QuestionCondition? Condition { get; set; }
    /// <summary>Option value that is correct, for knowledge and scenario questions.</summary>
    public string? CorrectAnswer { get; set; }
    public string Dimension { get; set; } = "";
    /// <summary>For ratings and frequency scales where a higher answer is worse (e.g. "fear stops me").</summary>
    public bool ReverseScored { get; set; }
    public decimal? Min { get; set; }
    public decimal? Max { get; set; }
    public List<QuestionOption> Options { get; set; } = new();
}

public class QuestionOption : Entity
{
    public Guid QuestionId { get; set; }
    public int Order { get; set; }
    /// <summary>Stored in answers; stays the English label so analytics are language-independent.</summary>
    public string Value { get; set; } = "";
    public Dictionary<string, string> LabelI18n { get; set; } = new();
}

/// <summary>Assigns the latest published version of an assessment to a cohort.</summary>
public class AssessmentAssignment : Entity
{
    public Guid CohortId { get; set; }
    public string TemplateCode { get; set; } = "AGENT_ASSESSMENT";
    public DateOnly? DueDate { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
}

public enum AttemptStatus
{
    InProgress = 0,
    Submitted = 1,
    /// <summary>Superseded by a reopened copy; kept as the prior version.</summary>
    Superseded = 2,
}

public class AssessmentAttempt : Entity
{
    public Guid UserId { get; set; }
    public Guid AssignmentId { get; set; }
    public Guid TemplateId { get; set; }
    public AttemptStatus Status { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? SubmittedAt { get; set; }
    public string? LastQuestionCode { get; set; }
    public Guid? ReopenedFromId { get; set; }
    public string? ReopenReason { get; set; }
    public List<Answer> Answers { get; set; } = new();
}

public class Answer : Entity
{
    public Guid AttemptId { get; set; }
    public Guid QuestionId { get; set; }
    public string QuestionCode { get; set; } = "";
    /// <summary>
    /// Typed by question: text → string; single choice, yes/no, frequency, knowledge, scenario → option value;
    /// multiple choice → string[]; numeric and rating → number. Null means skipped / prefer not to say.
    /// </summary>
    public string ValueJson { get; set; } = "null";
    public DateTimeOffset UpdatedAt { get; set; }
}

public record DimensionScore(string Dimension, decimal Score, int ScoredAnswers, string Evidence);

public class AgentSkillProfile : Entity
{
    public Guid UserId { get; set; }
    public Guid AttemptId { get; set; }
    public List<DimensionScore> Scores { get; set; } = new();
    public List<string> Strengths { get; set; } = new();
    public List<string> DevelopmentAreas { get; set; } = new();
    public List<string> Recommendations { get; set; } = new();
    /// <summary>Self-reported baseline figures from the business section, never scored.</summary>
    public Dictionary<string, decimal> Baseline { get; set; } = new();
    public string RubricVersion { get; set; } = "1";
    public DateTimeOffset GeneratedAt { get; set; }
}

/// <summary>Admin-editable rule: when a dimension scores below the threshold, recommend this.</summary>
public class CoachingRule : Entity
{
    public string Dimension { get; set; } = "";
    public decimal BelowScore { get; set; }
    public string Recommendation { get; set; } = "";
    public bool IsActive { get; set; } = true;
}
