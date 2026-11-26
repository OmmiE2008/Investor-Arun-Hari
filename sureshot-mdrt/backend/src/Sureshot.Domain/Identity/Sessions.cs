namespace Sureshot.Domain.Identity;

/// <summary>One row per issued refresh token. Tokens in one device session share a FamilyId.</summary>
public class RefreshToken : Entity
{
    public Guid UserId { get; set; }
    public Guid FamilyId { get; set; }
    public string TokenHash { get; set; } = "";
    public string? DeviceName { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string? RevokedReason { get; set; }
    public Guid? ReplacedById { get; set; }
    /// <summary>True when this session passed the authenticator check.</summary>
    public bool MfaVerified { get; set; }
}

public class LoginEvent : Entity
{
    public Guid? UserId { get; set; }
    public string IdentifierTried { get; set; } = "";
    public bool Succeeded { get; set; }
    public string Reason { get; set; } = "";
    public string? IpAddress { get; set; }
    public DateTimeOffset At { get; set; }
}
