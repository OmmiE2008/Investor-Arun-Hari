namespace Sureshot.Domain.Identity;

public enum AccessRequestStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
}

/// <summary>An agent asking for an account from the login screen; an admin approves or rejects it.</summary>
public class AccessRequest : Entity
{
    public string FullName { get; set; } = "";
    public string MobileE164 { get; set; } = "";
    public string? Email { get; set; }
    public string? City { get; set; }
    public string? AgencyCode { get; set; }
    public Guid CohortId { get; set; }
    public string Locale { get; set; } = "en";
    public AccessRequestStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecisionNote { get; set; }
    public Guid? CreatedUserId { get; set; }
}
