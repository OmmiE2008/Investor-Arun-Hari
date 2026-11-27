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
    public const string DailyView = "daily.view";
    public const string CalendarManage = "calendar.manage";
    public const string LeaveApprove = "leave.approve";
    public const string NotifySend = "notify.send";
    public const string AcademyManage = "academy.manage";
    public const string MentorshipRespond = "mentorship.respond";
    public const string CommunityModerate = "community.moderate";
    public const string ContentManage = "content.manage";
    public const string CompetitionsManage = "competitions.manage";
    public const string BusinessVerify = "business.verify";
    public const string NoticesManage = "notices.manage";
    public const string ReportsView = "reports.view";
    public const string ReportsExport = "reports.export";
    public const string GroupsManage = "groups.manage";
    public const string AccountabilityPolicies = "accountability.policies";
    public const string AccountabilityCases = "accountability.cases";
    public const string AccountabilityDecide = "accountability.decide";
    public const string RewardsApprove = "rewards.approve";
    public const string AlertsManage = "alerts.manage";
    public const string WebinarsManage = "webinars.manage";
    public const string MdrtConfigure = "mdrt.configure";
    public const string PrivacyRequests = "privacy.requests";
    public const string AuditorRead = "auditor.read";

    public static readonly IReadOnlyList<string> All = new[]
    {
        UsersView, UsersCreate, UsersManage, UsersApprove, RolesManage,
        CohortsView, CohortsManage, SettingsManage, FlagsManage, TranslationsManage,
        ConsentManage, AuditView, AssessmentConfigure, AssessmentView, AssessmentReopen,
        GoalsView, GoalsConfigure, GoalsResetApprove,
        DailyView, CalendarManage, LeaveApprove, NotifySend, AcademyManage, MentorshipRespond, CommunityModerate,
        ContentManage, CompetitionsManage, BusinessVerify, NoticesManage, ReportsView,
        ReportsExport, GroupsManage, AccountabilityPolicies, AccountabilityCases, AccountabilityDecide, RewardsApprove,
        AlertsManage, WebinarsManage, MdrtConfigure, PrivacyRequests, AuditorRead,
    };

    /// <summary>Permissions whose holders must use MFA (approve, export or configure).</summary>
    public static readonly IReadOnlySet<string> Sensitive = new HashSet<string>
    {
        UsersApprove, UsersManage, RolesManage, CohortsManage, SettingsManage, FlagsManage,
        TranslationsManage, ConsentManage, AssessmentConfigure, AssessmentReopen, GoalsConfigure, GoalsResetApprove,
        CalendarManage, LeaveApprove, NotifySend, AcademyManage, CommunityModerate, ContentManage, CompetitionsManage,
        BusinessVerify, NoticesManage, ReportsExport, GroupsManage, AccountabilityPolicies, AccountabilityCases,
        AccountabilityDecide, RewardsApprove, AlertsManage, WebinarsManage, MdrtConfigure, PrivacyRequests,
    };
}
