using Sureshot.Domain.Intelligence;
using Sureshot.Domain.Files;
using Sureshot.Domain.Engagement;
using Sureshot.Domain.Governance;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Sureshot.Domain.Assessment;
using Sureshot.Domain.Daily;
using Sureshot.Domain.Learning;
using Sureshot.Domain.Performance;
using Sureshot.Domain.Goals;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Platform;
using Sureshot.Domain.Programme;

namespace Sureshot.Application.Common;

public interface IAppDbContext
{
    DbSet<User> Users { get; }
    DbSet<Role> Roles { get; }
    DbSet<RolePermission> RolePermissions { get; }
    DbSet<UserRole> UserRoles { get; }
    DbSet<AgentAssignment> AgentAssignments { get; }
    DbSet<AgentProfile> AgentProfiles { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<LoginEvent> LoginEvents { get; }
    DbSet<AccessRequest> AccessRequests { get; }
    DbSet<Cohort> Cohorts { get; }
    DbSet<Enrolment> Enrolments { get; }
    DbSet<AuditLog> AuditLogs { get; }
    DbSet<Language> Languages { get; }
    DbSet<TranslationString> TranslationStrings { get; }
    DbSet<FeatureFlag> FeatureFlags { get; }
    DbSet<SystemSetting> SystemSettings { get; }
    DbSet<OutboxEmail> OutboxEmails { get; }
    DbSet<ConsentDocument> ConsentDocuments { get; }
    DbSet<ConsentAcceptance> ConsentAcceptances { get; }

    DbSet<AssessmentTemplate> AssessmentTemplates { get; }
    DbSet<AssessmentSection> AssessmentSections { get; }
    DbSet<Question> Questions { get; }
    DbSet<QuestionOption> QuestionOptions { get; }
    DbSet<AssessmentAssignment> AssessmentAssignments { get; }
    DbSet<AssessmentAttempt> AssessmentAttempts { get; }
    DbSet<Answer> Answers { get; }
    DbSet<AgentSkillProfile> SkillProfiles { get; }
    DbSet<CoachingRule> CoachingRules { get; }
    DbSet<GoalMetricDefinition> GoalMetrics { get; }
    DbSet<GoalDraft> GoalDrafts { get; }
    DbSet<GoalVersion> GoalVersions { get; }
    DbSet<GoalCurrent> GoalCurrents { get; }
    DbSet<GoalResetRequest> GoalResetRequests { get; }
    DbSet<DailyReport> DailyReports { get; }
    DbSet<ProgrammeEvent> ProgrammeEvents { get; }
    DbSet<EventAttendance> EventAttendances { get; }
    DbSet<LeaveRequest> LeaveRequests { get; }
    DbSet<Notification> Notifications { get; }
    DbSet<Course> Courses { get; }
    DbSet<Lesson> Lessons { get; }
    DbSet<LessonProgress> LessonProgress { get; }
    DbSet<MentorQuery> MentorQueries { get; }
    DbSet<QueryMessage> QueryMessages { get; }
    DbSet<MentorSlot> MentorSlots { get; }
    DbSet<Post> Posts { get; }
    DbSet<PostCheer> PostCheers { get; }
    DbSet<ContentItem> ContentItems { get; }
    DbSet<BusinessEntry> BusinessEntries { get; }
    DbSet<Competition> Competitions { get; }
    DbSet<Notice> Notices { get; }
    DbSet<TaskDefinition> TaskDefinitions { get; }
    DbSet<TaskEntry> TaskEntries { get; }
    DbSet<ReportCorrection> ReportCorrections { get; }
    DbSet<AccountabilityPolicy> AccountabilityPolicies { get; }
    DbSet<AccountabilityCase> AccountabilityCases { get; }
    DbSet<CaseEvidence> CaseEvidence { get; }
    DbSet<CaseEvent> CaseEvents { get; }
    DbSet<PenaltyLedgerEntry> PenaltyLedger { get; }
    DbSet<Reward> Rewards { get; }
    DbSet<RewardLedgerEntry> RewardLedger { get; }
    DbSet<Achievement> Achievements { get; }
    DbSet<AgentAchievement> AgentAchievements { get; }
    DbSet<PointRule> PointRules { get; }
    DbSet<PointEntry> PointEntries { get; }
    DbSet<ShopItem> ShopItems { get; }
    DbSet<AgentGroup> AgentGroups { get; }
    DbSet<GroupMember> GroupMembers { get; }
    DbSet<GroupMessage> GroupMessages { get; }
    DbSet<CompetitionCorrection> CompetitionCorrections { get; }
    DbSet<LeaderboardSnapshot> LeaderboardSnapshots { get; }
    DbSet<NotificationTemplate> NotificationTemplates { get; }
    DbSet<NotificationCampaign> NotificationCampaigns { get; }
    DbSet<NotificationDelivery> NotificationDeliveries { get; }
    DbSet<UserPreference> UserPreferences { get; }
    DbSet<Device> Devices { get; }
    DbSet<StoredFile> StoredFiles { get; }
    DbSet<Webinar> Webinars { get; }
    DbSet<WebinarRegistration> WebinarRegistrations { get; }
    DbSet<LearningFeedback> LearningFeedback { get; }
    DbSet<MentorProfile> MentorProfiles { get; }
    DbSet<PostComment> PostComments { get; }
    DbSet<ContentReport> ContentReports { get; }
    DbSet<ContentEvent> ContentEvents { get; }
    DbSet<InterventionAlert> InterventionAlerts { get; }
    DbSet<DevelopmentPlan> DevelopmentPlans { get; }
    DbSet<MdrtCriterion> MdrtCriteria { get; }
    DbSet<PrivateMotivation> PrivateMotivations { get; }
    DbSet<RolePlaySession> RolePlaySessions { get; }
    DbSet<VoiceReport> VoiceReports { get; }
    DbSet<PrivacyRequest> PrivacyRequests { get; }
    DbSet<Sureshot.Domain.Learning.CoachFeedback> CoachFeedback { get; }

    DatabaseFacade Database { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}

/// <summary>The signed-in caller, resolved from the access token.</summary>
public interface ICurrentUser
{
    Guid? UserId { get; }
    bool MfaVerified { get; }
    string? IpAddress { get; }
    Guid RequireUserId() => UserId ?? throw AppException.Unauthorized();
}

public interface IPasswordService
{
    string Hash(string password);
    bool Verify(string hash, string password);
    /// <summary>Readable random password for admin-issued temporary credentials.</summary>
    string GenerateTemporary();
}

public interface ISecretProtector
{
    string Protect(string plaintext);
    string Unprotect(string protectedText);
}

public interface ITotpService
{
    string GenerateSecret();
    bool Verify(string base32Secret, string code, DateTimeOffset now);
    string BuildOtpAuthUri(string base32Secret, string accountName);
}

public record IssuedTokens(string AccessToken, DateTimeOffset AccessTokenExpiresAt, string RefreshToken, DateTimeOffset RefreshTokenExpiresAt);

public interface ITokenService
{
    string CreateAccessToken(User user, bool mfaVerified, Guid sessionFamilyId, out DateTimeOffset expiresAt);
    /// <summary>Short-lived token proving the password step passed, exchanged for a session after the authenticator code.</summary>
    string CreateMfaChallengeToken(Guid userId);
    Guid? ValidateMfaChallengeToken(string token);
    string GenerateRefreshToken();
    string HashRefreshToken(string token);
}
