namespace Sureshot.Domain.Identity;

/// <summary>Every permission code the API checks. Roles are built from these in the admin.</summary>
public static class Permissions
{
    public const string UsersView = "users.view";
    public const string UsersCreate = "users.create";
    public const string UsersManage = "users.manage";
    public const string UsersApprove = "users.approve";
    public const string RolesManage = "roles.manage";
    public const string CohortsView = "cohorts.view";
    public const string CohortsManage = "cohorts.manage";
    public const string SettingsManage = "settings.manage";
    public const string FlagsManage = "flags.manage";
    public const string TranslationsManage = "translations.manage";
    public const string ConsentManage = "consent.manage";
    public const string AuditView = "audit.view";
    public const string AssessmentConfigure = "assessment.configure";
    public const string AssessmentView = "assessment.view";
    public const string AssessmentReopen = "assessment.reopen";
    public const string GoalsView = "goals.view";
    public const string GoalsConfigure = "goals.configure";
    public const string GoalsResetApprove = "goals.reset.approve";

    public static readonly IReadOnlyList<string> All = new[]
    {
        UsersView, UsersCreate, UsersManage, UsersApprove, RolesManage,
        CohortsView, CohortsManage, SettingsManage, FlagsManage, TranslationsManage,
        ConsentManage, AuditView, AssessmentConfigure, AssessmentView, AssessmentReopen,
        GoalsView, GoalsConfigure, GoalsResetApprove,
    };

    /// <summary>Permissions whose holders must use MFA (approve, export or configure).</summary>
    public static readonly IReadOnlySet<string> Sensitive = new HashSet<string>
    {
        UsersApprove, UsersManage, RolesManage, CohortsManage, SettingsManage, FlagsManage,
        TranslationsManage, ConsentManage, AssessmentConfigure, AssessmentReopen, GoalsConfigure, GoalsResetApprove,
    };
}
