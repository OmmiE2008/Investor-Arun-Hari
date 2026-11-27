namespace Sureshot.Domain.Platform;

public enum PrivacyRequestKind
{
    /// <summary>A copy of everything the platform holds about the person.</summary>
    Export = 0,
    /// <summary>Erase personal details; records the programme must keep are anonymised instead.</summary>
    Deletion = 1,
    /// <summary>Fix wrong personal details.</summary>
    Correction = 2,
}

public enum PrivacyRequestStatus
{
    Pending = 0,
    Completed = 1,
    Rejected = 2,
    Cancelled = 3,
}

/// <summary>A data-subject request (DPDP Act 2023): export, deletion or correction, decided by staff with the privacy.requests permission.</summary>
public class PrivacyRequest : Entity
{
    public Guid UserId { get; set; }
    public PrivacyRequestKind Kind { get; set; }
    public string? Details { get; set; }
    public PrivacyRequestStatus Status { get; set; }
    public DateTimeOffset RequestedAt { get; set; }
    public DateTimeOffset DueAt { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecisionNote { get; set; }
    /// <summary>For a completed export: the download stays open until this time.</summary>
    public DateTimeOffset? DownloadUntil { get; set; }
    public int Downloads { get; set; }
}
