namespace Sureshot.Domain.Learning;

public enum RolePlayStatus
{
    Active = 0,
    Completed = 1,
    Abandoned = 2,
}

public record RolePlayTurn(string Speaker, string Text, DateTimeOffset At, List<string>? Flags = null);

/// <summary>An AI sales role-play: the agent talks to a simulated customer persona, then gets scored feedback on eight skills.</summary>
public class RolePlaySession : Entity
{
    public Guid UserId { get; set; }
    /// <summary>One of the persona codes in RolePlayService.Personas.</summary>
    public string Persona { get; set; } = "";
    public string Locale { get; set; } = "en";
    /// <summary>Optional product or need the agent wants to practise, e.g. "term plan for a young family".</summary>
    public string? Scenario { get; set; }
    public RolePlayStatus Status { get; set; }
    public List<RolePlayTurn> Turns { get; set; } = new();
    /// <summary>Skill code to score out of 10 (opening, discovery, listening, needs_analysis, explanation, objection_handling, ethics, closing).</summary>
    public Dictionary<string, int> Scores { get; set; } = new();
    public int? Overall { get; set; }
    public List<string> Strengths { get; set; } = new();
    public List<string> Improvements { get; set; } = new();
    /// <summary>Things the agent said that could mislead or pressure a customer.</summary>
    public List<string> EthicsFlags { get; set; } = new();
    /// <summary>"claude" or "rules": who played the customer and scored the session.</summary>
    public string Engine { get; set; } = "rules";
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
}
