namespace Sureshot.Domain.Identity;

public class AgentProfile
{
    public Guid UserId { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
    /// <summary>LIC agency code.</summary>
    public string? AgencyCode { get; set; }
    public string? Branch { get; set; }
    public string? Division { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public int? YearsAsAgent { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
