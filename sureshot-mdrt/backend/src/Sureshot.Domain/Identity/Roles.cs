namespace Sureshot.Domain.Identity;

/// <summary>How far a role assignment reaches over agent data.</summary>
public enum ScopeType
{
    /// <summary>Only the user's own records.</summary>
    Own = 0,
    /// <summary>Agents explicitly assigned to this user (mentors, partners).</summary>
    Assigned = 1,
    /// <summary>All agents enrolled in one cohort.</summary>
    Cohort = 2,
    /// <summary>Every agent.</summary>
    All = 3,
}

public class Role : Entity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    /// <summary>System roles cannot be deleted or renamed.</summary>
    public bool IsSystem { get; set; }
    /// <summary>Holders must sign in with an authenticator code.</summary>
    public bool RequiresMfa { get; set; }
    public List<RolePermission> Permissions { get; set; } = new();
}

public class RolePermission
{
    public Guid RoleId { get; set; }
    public string Permission { get; set; } = "";
}

public class UserRole : Entity
{
    public Guid UserId { get; set; }
    public Guid RoleId { get; set; }
    public Role? Role { get; set; }
    public ScopeType Scope { get; set; }
    /// <summary>Set when <see cref="Scope"/> is <see cref="ScopeType.Cohort"/>.</summary>
    public Guid? CohortId { get; set; }
    public DateTimeOffset GrantedAt { get; set; }
    public Guid? GrantedBy { get; set; }
}

/// <summary>Links a mentor or partner to an agent for <see cref="ScopeType.Assigned"/> roles.</summary>
public class AgentAssignment : Entity
{
    public Guid StaffUserId { get; set; }
    public Guid AgentUserId { get; set; }
    /// <summary>mentor or partner.</summary>
    public string Relationship { get; set; } = "mentor";
    public DateTimeOffset AssignedAt { get; set; }
}

public static class SystemRoles
{
    public const string SuperAdmin = "super_admin";
    public const string Admin = "admin";
    public const string PartnerAdmin = "partner_admin";
    public const string Mentor = "mentor";
    public const string DepartmentAdmin = "department_admin";
    public const string Moderator = "moderator";
    public const string Verifier = "business_verifier";
    public const string Auditor = "auditor";
    public const string Agent = "agent";
}
