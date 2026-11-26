namespace Sureshot.Domain.Identity;

public enum UserStatus
{
    /// <summary>Created by an admin; has a temporary password and has not signed in yet.</summary>
    Invited = 0,
    Active = 1,
    Suspended = 2,
    Deactivated = 3,
}

public enum UserKind
{
    Agent = 0,
    Staff = 1,
}

public class User : Entity
{
    public string FullName { get; set; } = "";
    public UserKind Kind { get; set; }

    /// <summary>Mobile number in E.164 form, e.g. +919876543210. Unique when present.</summary>
    public string? MobileE164 { get; set; }
    /// <summary>Lower-cased email. Unique when present.</summary>
    public string? Email { get; set; }
    /// <summary>Lower-cased login ID. Unique when present.</summary>
    public string? LoginId { get; set; }

    public string PasswordHash { get; set; } = "";
    public bool MustChangePassword { get; set; }
    public DateTimeOffset? TemporaryPasswordExpiresAt { get; set; }
    public DateTimeOffset? PasswordChangedAt { get; set; }

    public UserStatus Status { get; set; } = UserStatus.Invited;

    public int FailedLoginCount { get; set; }
    public DateTimeOffset? FirstFailedLoginAt { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }

    /// <summary>Locale code the user picked before login (en, hi, ...).</summary>
    public string Locale { get; set; } = "en";

    /// <summary>TOTP secret, encrypted with ASP.NET Data Protection. Null until enrolled.</summary>
    public string? MfaSecretProtected { get; set; }
    public bool MfaEnabled { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTimeOffset? LastLoginAt { get; set; }

    /// <summary>Bumped on password change, suspension or role change so older access tokens stop working.</summary>
    public int SecurityStamp { get; set; }

    public List<UserRole> Roles { get; set; } = new();
    public AgentProfile? AgentProfile { get; set; }
}
