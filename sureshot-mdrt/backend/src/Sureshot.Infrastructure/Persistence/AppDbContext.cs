using Sureshot.Domain.Intelligence;
using Sureshot.Domain.Files;
using Sureshot.Domain.Engagement;
using Sureshot.Domain.Governance;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Common;
using Sureshot.Domain.Assessment;
using Sureshot.Domain.Daily;
using Sureshot.Domain.Learning;
using Sureshot.Domain.Performance;
using Sureshot.Domain.Goals;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Platform;
using Sureshot.Domain.Programme;

namespace Sureshot.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IAppDbContext, IDataProtectionKeyContext
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<AgentAssignment> AgentAssignments => Set<AgentAssignment>();
    public DbSet<AgentProfile> AgentProfiles => Set<AgentProfile>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<LoginEvent> LoginEvents => Set<LoginEvent>();
    public DbSet<AccessRequest> AccessRequests => Set<AccessRequest>();
    public DbSet<Cohort> Cohorts => Set<Cohort>();
    public DbSet<Enrolment> Enrolments => Set<Enrolment>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Language> Languages => Set<Language>();
    public DbSet<TranslationString> TranslationStrings => Set<TranslationString>();
    public DbSet<FeatureFlag> FeatureFlags => Set<FeatureFlag>();
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();
    public DbSet<OutboxEmail> OutboxEmails => Set<OutboxEmail>();
    public DbSet<ConsentDocument> ConsentDocuments => Set<ConsentDocument>();
    public DbSet<ConsentAcceptance> ConsentAcceptances => Set<ConsentAcceptance>();
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    public DbSet<AssessmentTemplate> AssessmentTemplates => Set<AssessmentTemplate>();
    public DbSet<AssessmentSection> AssessmentSections => Set<AssessmentSection>();
    public DbSet<Question> Questions => Set<Question>();
    public DbSet<QuestionOption> QuestionOptions => Set<QuestionOption>();
    public DbSet<AssessmentAssignment> AssessmentAssignments => Set<AssessmentAssignment>();
    public DbSet<AssessmentAttempt> AssessmentAttempts => Set<AssessmentAttempt>();
    public DbSet<Answer> Answers => Set<Answer>();
    public DbSet<AgentSkillProfile> SkillProfiles => Set<AgentSkillProfile>();
    public DbSet<CoachingRule> CoachingRules => Set<CoachingRule>();
    public DbSet<GoalMetricDefinition> GoalMetrics => Set<GoalMetricDefinition>();
    public DbSet<GoalDraft> GoalDrafts => Set<GoalDraft>();
    public DbSet<GoalVersion> GoalVersions => Set<GoalVersion>();
    public DbSet<GoalCurrent> GoalCurrents => Set<GoalCurrent>();
    public DbSet<GoalResetRequest> GoalResetRequests => Set<GoalResetRequest>();
    public DbSet<DailyReport> DailyReports => Set<DailyReport>();
    public DbSet<ProgrammeEvent> ProgrammeEvents => Set<ProgrammeEvent>();
    public DbSet<EventAttendance> EventAttendances => Set<EventAttendance>();
    public DbSet<LeaveRequest> LeaveRequests => Set<LeaveRequest>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<Lesson> Lessons => Set<Lesson>();
    public DbSet<LessonProgress> LessonProgress => Set<LessonProgress>();
    public DbSet<MentorQuery> MentorQueries => Set<MentorQuery>();
    public DbSet<QueryMessage> QueryMessages => Set<QueryMessage>();
    public DbSet<MentorSlot> MentorSlots => Set<MentorSlot>();
    public DbSet<Post> Posts => Set<Post>();
    public DbSet<PostCheer> PostCheers => Set<PostCheer>();
    public DbSet<ContentItem> ContentItems => Set<ContentItem>();
    public DbSet<StoredFile> StoredFiles => Set<StoredFile>();
    public DbSet<Webinar> Webinars => Set<Webinar>();
    public DbSet<WebinarRegistration> WebinarRegistrations => Set<WebinarRegistration>();
    public DbSet<LearningFeedback> LearningFeedback => Set<LearningFeedback>();
    public DbSet<MentorProfile> MentorProfiles => Set<MentorProfile>();
    public DbSet<PostComment> PostComments => Set<PostComment>();
    public DbSet<ContentReport> ContentReports => Set<ContentReport>();
    public DbSet<ContentEvent> ContentEvents => Set<ContentEvent>();
    public DbSet<InterventionAlert> InterventionAlerts => Set<InterventionAlert>();
    public DbSet<DevelopmentPlan> DevelopmentPlans => Set<DevelopmentPlan>();
    public DbSet<MdrtCriterion> MdrtCriteria => Set<MdrtCriterion>();
    public DbSet<PrivateMotivation> PrivateMotivations => Set<PrivateMotivation>();
    public DbSet<RolePlaySession> RolePlaySessions => Set<RolePlaySession>();
    public DbSet<VoiceReport> VoiceReports => Set<VoiceReport>();
    public DbSet<PrivacyRequest> PrivacyRequests => Set<PrivacyRequest>();
    public DbSet<CoachFeedback> CoachFeedback => Set<CoachFeedback>();
    public DbSet<BusinessEntry> BusinessEntries => Set<BusinessEntry>();
    public DbSet<Competition> Competitions => Set<Competition>();
    public DbSet<Notice> Notices => Set<Notice>();
    public DbSet<TaskDefinition> TaskDefinitions => Set<TaskDefinition>();
    public DbSet<TaskEntry> TaskEntries => Set<TaskEntry>();
    public DbSet<ReportCorrection> ReportCorrections => Set<ReportCorrection>();
    public DbSet<AccountabilityPolicy> AccountabilityPolicies => Set<AccountabilityPolicy>();
    public DbSet<AccountabilityCase> AccountabilityCases => Set<AccountabilityCase>();
    public DbSet<CaseEvidence> CaseEvidence => Set<CaseEvidence>();
    public DbSet<CaseEvent> CaseEvents => Set<CaseEvent>();
    public DbSet<PenaltyLedgerEntry> PenaltyLedger => Set<PenaltyLedgerEntry>();
    public DbSet<Reward> Rewards => Set<Reward>();
    public DbSet<RewardLedgerEntry> RewardLedger => Set<RewardLedgerEntry>();
    public DbSet<Achievement> Achievements => Set<Achievement>();
    public DbSet<AgentAchievement> AgentAchievements => Set<AgentAchievement>();
    public DbSet<PointRule> PointRules => Set<PointRule>();
    public DbSet<PointEntry> PointEntries => Set<PointEntry>();
    public DbSet<ShopItem> ShopItems => Set<ShopItem>();
    public DbSet<AgentGroup> AgentGroups => Set<AgentGroup>();
    public DbSet<GroupMember> GroupMembers => Set<GroupMember>();
    public DbSet<GroupMessage> GroupMessages => Set<GroupMessage>();
    public DbSet<CompetitionCorrection> CompetitionCorrections => Set<CompetitionCorrection>();
    public DbSet<LeaderboardSnapshot> LeaderboardSnapshots => Set<LeaderboardSnapshot>();
    public DbSet<NotificationTemplate> NotificationTemplates => Set<NotificationTemplate>();
    public DbSet<NotificationCampaign> NotificationCampaigns => Set<NotificationCampaign>();
    public DbSet<NotificationDelivery> NotificationDeliveries => Set<NotificationDelivery>();
    public DbSet<UserPreference> UserPreferences => Set<UserPreference>();
    public DbSet<Device> Devices => Set<Device>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasDefaultSchema("core");

        b.Entity<User>(e =>
        {
            e.ToTable("users");
            e.Property(x => x.FullName).HasMaxLength(120).IsRequired();
            e.Property(x => x.MobileE164).HasMaxLength(16);
            e.Property(x => x.Email).HasMaxLength(254);
            e.Property(x => x.LoginId).HasMaxLength(40);
            e.Property(x => x.Locale).HasMaxLength(8);
            e.HasIndex(x => x.MobileE164).IsUnique().HasFilter("mobile_e164 IS NOT NULL");
            e.HasIndex(x => x.Email).IsUnique().HasFilter("email IS NOT NULL");
            e.HasIndex(x => x.LoginId).IsUnique().HasFilter("login_id IS NOT NULL");
            e.HasMany(x => x.Roles).WithOne().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.AgentProfile).WithOne().HasForeignKey<AgentProfile>(x => x.UserId);
            e.ToTable(t => t.HasCheckConstraint("ck_users_identifier", "mobile_e164 IS NOT NULL OR email IS NOT NULL OR login_id IS NOT NULL"));
        });

        b.Entity<Role>(e =>
        {
            e.ToTable("roles");
            e.Property(x => x.Code).HasMaxLength(40);
            e.HasIndex(x => x.Code).IsUnique();
            e.HasMany(x => x.Permissions).WithOne().HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<RolePermission>(e =>
        {
            e.ToTable("role_permissions");
            e.HasKey(x => new { x.RoleId, x.Permission });
            e.Property(x => x.Permission).HasMaxLength(60);
        });
        b.Entity<UserRole>(e =>
        {
            e.ToTable("user_roles");
            e.HasOne(x => x.Role).WithMany().HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Cohort>().WithMany().HasForeignKey(x => x.CohortId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.UserId);
            e.ToTable(t => t.HasCheckConstraint("ck_user_roles_cohort_scope", "(scope = 2) = (cohort_id IS NOT NULL)"));
        });
        b.Entity<AgentAssignment>(e =>
        {
            e.ToTable("agent_assignments");
            e.HasIndex(x => new { x.StaffUserId, x.AgentUserId }).IsUnique();
            e.HasIndex(x => x.AgentUserId);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.StaffUserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.AgentUserId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<AgentProfile>(e =>
        {
            e.ToTable("agent_profiles");
            e.HasKey(x => x.UserId);
        });
        b.Entity<RefreshToken>(e =>
        {
            e.ToTable("refresh_tokens");
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => x.FamilyId);
            e.HasIndex(x => x.UserId);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<LoginEvent>(e =>
        {
            e.ToTable("login_events");
            e.HasIndex(x => new { x.UserId, x.At });
        });
        b.Entity<AccessRequest>(e =>
        {
            e.ToTable("access_requests");
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.HasIndex(x => x.MobileE164).IsUnique().HasFilter("status = 0").HasDatabaseName("ux_access_requests_pending_mobile");
            e.HasOne<Cohort>().WithMany().HasForeignKey(x => x.CohortId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Cohort>(e =>
        {
            e.ToTable("cohorts", "programme");
            e.Property(x => x.Code).HasMaxLength(30);
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => x.InviteCode).IsUnique().HasFilter("invite_code IS NOT NULL");
            e.Ignore(x => x.EndDate);
        });
        b.Entity<Enrolment>(e =>
        {
            e.ToTable("enrolments", "programme");
            e.HasIndex(x => new { x.UserId, x.CohortId }).IsUnique();
            e.HasIndex(x => x.CohortId);
            e.HasOne(x => x.Cohort).WithMany().HasForeignKey(x => x.CohortId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<AuditLog>(e =>
        {
            e.ToTable("audit_logs", "audit");
            e.HasIndex(x => x.At);
            e.HasIndex(x => new { x.EntityType, x.EntityId });
            e.Property(x => x.BeforeJson).HasColumnType("jsonb");
            e.Property(x => x.AfterJson).HasColumnType("jsonb");
        });
        b.Entity<Language>(e =>
        {
            e.ToTable("languages", "i18n");
            e.HasKey(x => x.Code);
            e.Property(x => x.Code).HasMaxLength(8);
        });
        b.Entity<TranslationString>(e =>
        {
            e.ToTable("translation_strings", "i18n");
            e.Property(x => x.Key).HasMaxLength(200);
            e.HasIndex(x => new { x.Key, x.Locale, x.Version }).IsUnique();
            e.HasIndex(x => new { x.Key, x.Locale }).IsUnique().HasFilter("status = 1").HasDatabaseName("ux_translation_one_approved");
            e.HasOne<Language>().WithMany().HasForeignKey(x => x.Locale).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<FeatureFlag>(e =>
        {
            e.ToTable("feature_flags");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(60);
        });
        b.Entity<SystemSetting>(e =>
        {
            e.ToTable("system_settings");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(80);
        });
        b.Entity<OutboxEmail>(e =>
        {
            e.ToTable("outbox_emails");
            e.HasIndex(x => x.SentAt);
        });
        b.Entity<ConsentDocument>(e =>
        {
            e.ToTable("consent_documents");
            e.HasIndex(x => new { x.DocumentKey, x.Version, x.Locale }).IsUnique();
        });
        b.Entity<ConsentAcceptance>(e =>
        {
            e.ToTable("consent_acceptances");
            e.HasIndex(x => new { x.UserId, x.DocumentKey, x.Version });
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<ConsentDocument>().WithMany().HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<DataProtectionKey>().ToTable("data_protection_keys");

        ConfigureAssessment(b);
        ConfigureGoals(b);
        ConfigureLater(b);

        // Ids are created in code (UUID v7), so a new child added through a navigation is inserted, not updated.
        foreach (var et in b.Model.GetEntityTypes().Where(t => typeof(Sureshot.Domain.Entity).IsAssignableFrom(t.ClrType)))
            b.Entity(et.ClrType).Property(nameof(Sureshot.Domain.Entity.Id)).ValueGeneratedNever();
    }

    private static void ConfigureAssessment(ModelBuilder b)
    {
        const string s = "assessment";
        b.Entity<AssessmentTemplate>(e =>
        {
            e.ToTable("templates", s);
            e.HasIndex(x => new { x.Code, x.Version }).IsUnique();
            e.HasIndex(x => x.Code).IsUnique().HasFilter("status = 1").HasDatabaseName("ux_templates_one_published");
            e.HasIndex(x => x.Code).IsUnique().HasFilter("status = 0").HasDatabaseName("ux_templates_one_draft");
            e.HasMany(x => x.Sections).WithOne().HasForeignKey(x => x.TemplateId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Questions).WithOne().HasForeignKey(x => x.TemplateId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<AssessmentSection>(e =>
        {
            e.ToTable("sections", s);
            e.HasIndex(x => new { x.TemplateId, x.Number }).IsUnique();
            e.Property(x => x.TitleI18n).HasJson();
        });
        b.Entity<Question>(e =>
        {
            e.ToTable("questions", s);
            e.HasIndex(x => new { x.TemplateId, x.Code }).IsUnique();
            e.HasOne<AssessmentSection>().WithMany().HasForeignKey(x => x.SectionId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.TextI18n).HasJson();
            e.Property(x => x.Condition).HasJson();
            e.Property(x => x.Code).HasMaxLength(20);
            e.HasMany(x => x.Options).WithOne().HasForeignKey(x => x.QuestionId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<QuestionOption>(e =>
        {
            e.ToTable("question_options", s);
            e.Property(x => x.LabelI18n).HasJson();
        });
        b.Entity<AssessmentAssignment>(e =>
        {
            e.ToTable("assignments", s);
            e.HasIndex(x => new { x.CohortId, x.TemplateCode }).IsUnique();
            e.HasOne<Cohort>().WithMany().HasForeignKey(x => x.CohortId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<AssessmentAttempt>(e =>
        {
            e.ToTable("attempts", s);
            e.HasIndex(x => new { x.UserId, x.AssignmentId }).IsUnique().HasFilter("status <> 2").HasDatabaseName("ux_attempts_one_live");
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AssessmentTemplate>().WithMany().HasForeignKey(x => x.TemplateId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AssessmentAssignment>().WithMany().HasForeignKey(x => x.AssignmentId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Answers).WithOne().HasForeignKey(x => x.AttemptId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Answer>(e =>
        {
            e.ToTable("answers", s);
            e.HasIndex(x => new { x.AttemptId, x.QuestionId }).IsUnique();
            e.Property(x => x.ValueJson).HasColumnType("jsonb");
        });
        b.Entity<AgentSkillProfile>(e =>
        {
            e.ToTable("skill_profiles", s);
            e.HasIndex(x => x.UserId);
            e.HasIndex(x => x.AttemptId).IsUnique();
            e.Property(x => x.Scores).HasJson();
            e.Property(x => x.Strengths).HasJson();
            e.Property(x => x.DevelopmentAreas).HasJson();
            e.Property(x => x.Recommendations).HasJson();
            e.Property(x => x.Baseline).HasJson();
        });
        b.Entity<CoachingRule>(e => e.ToTable("coaching_rules", s));
    }

    private static void ConfigureLater(ModelBuilder b)
    {
        b.Entity<DailyReport>(e =>
        {
            e.ToTable("daily_reports", "daily");
            e.HasIndex(x => new { x.EnrolmentId, x.Date }).IsUnique();
            e.Property(x => x.Values).HasJson();
            e.HasOne<Enrolment>().WithMany().HasForeignKey(x => x.EnrolmentId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<ProgrammeEvent>(e =>
        {
            e.ToTable("events", "daily");
            e.HasIndex(x => new { x.CohortId, x.Date });
            e.Property(x => x.TitleI18n).HasJson();
        });
        b.Entity<EventAttendance>(e => { e.ToTable("event_attendance", "daily"); e.HasKey(x => new { x.EventId, x.UserId }); });
        b.Entity<LeaveRequest>(e =>
        {
            e.ToTable("leave_requests", "daily");
            e.HasIndex(x => new { x.EnrolmentId, x.From });
            e.Ignore(x => x.Days);
            e.ToTable(t => t.HasCheckConstraint("ck_leave_dates", "\"to\" >= \"from\""));
        });
        b.Entity<Notification>(e =>
        {
            e.ToTable("notifications", "core");
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.HasIndex(x => new { x.UserId, x.DedupKey }).IsUnique().HasFilter("dedup_key IS NOT NULL");
        });
        b.Entity<Course>(e =>
        {
            e.ToTable("courses", "learning");
            e.Property(x => x.TitleI18n).HasJson();
            e.Property(x => x.CohortIds).HasJson();
            e.Property(x => x.GroupIds).HasJson();
            e.HasMany(x => x.Lessons).WithOne().HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Lesson>(e => { e.ToTable("lessons", "learning"); e.Property(x => x.Quiz).HasJson(); });
        b.Entity<LessonProgress>(e => { e.ToTable("lesson_progress", "learning"); e.HasKey(x => new { x.UserId, x.LessonId }); });
        b.Entity<MentorQuery>(e =>
        {
            e.ToTable("queries", "learning");
            e.HasIndex(x => new { x.AgentId, x.Status });
            e.Property(x => x.Number).UseIdentityByDefaultColumn();
            e.HasIndex(x => x.Number).IsUnique();
            e.HasIndex(x => new { x.AssignedTo, x.Status });
            e.HasMany(x => x.Messages).WithOne().HasForeignKey(x => x.QueryId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<QueryMessage>(e => { e.ToTable("query_messages", "learning"); e.Property(x => x.FileIds).HasJson(); });
        b.Entity<MentorProfile>(e => { e.ToTable("mentor_profiles", "learning"); e.HasKey(x => x.UserId); e.Property(x => x.Expertise).HasJson(); e.Property(x => x.Languages).HasJson(); });
        b.Entity<LearningFeedback>(e => { e.ToTable("learning_feedback", "learning"); e.HasIndex(x => new { x.UserId, x.CourseId, x.LessonId }).IsUnique().AreNullsDistinct(false); });
        b.Entity<Webinar>(e =>
        {
            e.ToTable("webinars", "learning");
            e.HasIndex(x => x.StartsAt);
            e.HasIndex(x => x.SeriesId);
            e.Property(x => x.GroupIds).HasJson();
            e.Property(x => x.Locales).HasJson();
            e.Property(x => x.AgentIds).HasJson();
            e.ToTable(t => t.HasCheckConstraint("ck_webinar_times", "ends_at > starts_at"));
        });
        b.Entity<WebinarRegistration>(e =>
        {
            e.ToTable("webinar_registrations", "learning");
            e.HasKey(x => new { x.WebinarId, x.UserId });
            e.HasIndex(x => x.UserId);
            e.HasOne<Webinar>().WithMany().HasForeignKey(x => x.WebinarId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<StoredFile>(e => { e.ToTable("files", "platform"); e.HasIndex(x => x.StorageKey).IsUnique(); e.HasIndex(x => new { x.OwnerId, x.Purpose }); });
        b.Entity<PostComment>(e => { e.ToTable("post_comments", "community"); e.HasIndex(x => new { x.PostId, x.CreatedAt }); });
        b.Entity<ContentReport>(e => { e.ToTable("reports", "community"); e.HasIndex(x => new { x.PostId, x.ResolvedAt }); });
        b.Entity<ContentEvent>(e => { e.ToTable("content_events", "learning"); e.HasIndex(x => new { x.ContentId, x.Kind }); });
        b.Entity<MentorSlot>(e => { e.ToTable("mentor_slots", "learning"); e.HasIndex(x => new { x.MentorId, x.StartsAt }).IsUnique(); });
        b.Entity<Post>(e => { e.ToTable("posts", "community"); e.HasIndex(x => new { x.CohortId, x.Status, x.CreatedAt }); });
        b.Entity<PostCheer>(e => { e.ToTable("post_cheers", "community"); e.HasKey(x => new { x.PostId, x.UserId }); });
        b.Entity<ContentItem>(e =>
        {
            e.ToTable("content_items", "learning");
            e.Property(x => x.Tags).HasJson();
            e.Property(x => x.CohortIds).HasJson();
            e.Property(x => x.GroupIds).HasJson();
            e.HasIndex(x => new { x.Status, x.ExpiresAt });
        });
        b.Entity<BusinessEntry>(e =>
        {
            e.ToTable("business_entries", "performance");
            e.HasIndex(x => x.PolicyNumber).IsUnique().HasFilter("status <> 2").HasDatabaseName("ux_business_policy_live");
            e.HasIndex(x => new { x.EnrolmentId, x.Date });
            e.HasOne<Enrolment>().WithMany().HasForeignKey(x => x.EnrolmentId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Competition>(e => e.ToTable("competitions", "performance"));
        b.Entity<Notice>(e => { e.ToTable("notices", "performance"); e.HasIndex(x => x.AgentId); });
        ConfigureGovernance(b);
        ConfigureEngagement(b);
        b.Entity<CoachFeedback>(e =>
        {
            e.ToTable("coach_feedback", "learning");
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.Property(x => x.Sources).HasJson();
        });
        b.Entity<RolePlaySession>(e =>
        {
            e.ToTable("role_play_sessions", "learning");
            e.HasIndex(x => new { x.UserId, x.StartedAt });
            e.Property(x => x.Turns).HasJson();
            e.Property(x => x.Scores).HasJson();
            e.Property(x => x.Strengths).HasJson();
            e.Property(x => x.Improvements).HasJson();
            e.Property(x => x.EthicsFlags).HasJson();
        });
        b.Entity<VoiceReport>(e =>
        {
            e.ToTable("voice_reports", "daily");
            e.HasIndex(x => new { x.UserId, x.Date });
            e.Property(x => x.Extracted).HasJson();
            e.Property(x => x.Confirmed).HasJson();
        });
        b.Entity<PrivacyRequest>(e => { e.ToTable("privacy_requests"); e.HasIndex(x => new { x.Status, x.DueAt }); e.HasIndex(x => x.UserId); });
        b.Entity<InterventionAlert>(e =>
        {
            e.ToTable("alerts", "intelligence");
            e.HasIndex(x => x.DedupKey).IsUnique();
            e.HasIndex(x => new { x.AgentId, x.Status });
            e.HasIndex(x => new { x.AssignedTo, x.Status });
        });
        b.Entity<DevelopmentPlan>(e => { e.ToTable("development_plans", "intelligence"); e.HasIndex(x => x.AgentId).IsUnique(); e.Property(x => x.Items).HasJson(); });
        b.Entity<MdrtCriterion>(e =>
        {
            e.ToTable("mdrt_criteria", "intelligence");
            e.HasIndex(x => new { x.Year, x.Basis }).IsUnique();
            e.ToTable(t => t.HasCheckConstraint("ck_mdrt_threshold", "threshold > 0"));
        });
        b.Entity<PrivateMotivation>(e => { e.ToTable("private_motivations", "intelligence"); e.HasKey(x => x.UserId); e.Property(x => x.Goals).HasJson(); });
        b.Entity<TaskDefinition>(e =>
        {
            e.ToTable("task_definitions", "daily");
            e.HasIndex(x => new { x.CohortId, x.Code }).IsUnique().AreNullsDistinct(false);
            e.Property(x => x.TitleI18n).HasJson();
            e.Property(x => x.Days).HasJson();
            e.ToTable(t => t.HasCheckConstraint("ck_task_weight", "weight > 0"));
        });
        b.Entity<TaskEntry>(e =>
        {
            e.ToTable("task_entries", "daily");
            e.HasIndex(x => new { x.EnrolmentId, x.Date, x.TaskId }).IsUnique();
            e.HasOne<Enrolment>().WithMany().HasForeignKey(x => x.EnrolmentId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<TaskDefinition>().WithMany().HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<ReportCorrection>(e =>
        {
            e.ToTable("report_corrections", "daily");
            e.HasIndex(x => new { x.EnrolmentId, x.Date });
            e.Property(x => x.Proposed).HasJson();
            e.Property(x => x.Original).HasJson();
        });
    }

    private static void ConfigureGovernance(ModelBuilder b)
    {
        const string s = "governance";
        b.Entity<Competition>(e => e.Property(x => x.GroupIds).HasJson());
        b.Entity<CompetitionCorrection>(e => { e.ToTable("competition_corrections", "performance"); e.HasIndex(x => new { x.CompetitionId, x.AgentId }); });
        b.Entity<LeaderboardSnapshot>(e => { e.ToTable("leaderboard_snapshots", "performance"); e.HasIndex(x => new { x.CompetitionId, x.PublishedAt }); e.Property(x => x.RowsJson).HasColumnType("jsonb"); });
        b.Entity<AccountabilityPolicy>(e =>
        {
            e.ToTable("policies", s);
            e.HasIndex(x => new { x.Code, x.Version }).IsUnique();
            e.Property(x => x.Actions).HasJson();
            e.Ignore(x => x.ConsentKey);
            e.ToTable(t => t.HasCheckConstraint("ck_policy_money", "consequence = 0 OR (max_liability > 0 AND (amount IS NULL OR amount <= max_liability))"));
        });
        b.Entity<AccountabilityCase>(e =>
        {
            e.ToTable("cases", s);
            e.HasIndex(x => x.Number).IsUnique();
            e.HasIndex(x => new { x.AgentId, x.Status });
            e.HasOne<User>().WithMany().HasForeignKey(x => x.AgentId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AccountabilityPolicy>().WithMany().HasForeignKey(x => x.PolicyId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t => t.HasCheckConstraint("ck_case_final_amount", "final_amount IS NULL OR decided_by IS NOT NULL"));
        });
        b.Entity<CaseEvidence>(e => { e.ToTable("case_evidence", s); e.HasIndex(x => x.CaseId); e.Property(x => x.DataJson).HasColumnType("jsonb"); });
        b.Entity<CaseEvent>(e => { e.ToTable("case_events", s); e.HasIndex(x => new { x.CaseId, x.At }); });
        b.Entity<PenaltyLedgerEntry>(e =>
        {
            e.ToTable("penalty_ledger", s);
            e.HasIndex(x => x.AgentId);
            e.HasIndex(x => x.ReversesEntryId).IsUnique().HasFilter("reverses_entry_id IS NOT NULL");
            e.HasOne<AccountabilityCase>().WithMany().HasForeignKey(x => x.CaseId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Reward>(e => { e.ToTable("rewards", s); e.HasIndex(x => new { x.AgentId, x.Status }); });
        b.Entity<RewardLedgerEntry>(e =>
        {
            e.ToTable("reward_ledger", s);
            e.HasIndex(x => x.AgentId);
            e.HasOne<Reward>().WithMany().HasForeignKey(x => x.RewardId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Achievement>(e => { e.ToTable("achievements", s); e.HasIndex(x => x.Code).IsUnique(); e.Property(x => x.NameI18n).HasJson(); });
        b.Entity<AgentAchievement>(e => { e.ToTable("agent_achievements", s); e.HasIndex(x => new { x.UserId, x.AchievementId }).IsUnique(); });
        b.Entity<PointRule>(e => { e.ToTable("point_rules", s); e.HasKey(x => x.Code); });
        b.Entity<PointEntry>(e =>
        {
            e.ToTable("point_entries", s);
            e.HasIndex(x => new { x.UserId, x.SourceKey }).IsUnique();
            e.HasIndex(x => x.At);
        });
        b.Entity<ShopItem>(e =>
        {
            e.ToTable("shop_items", s);
            e.ToTable(t => t.HasCheckConstraint("ck_shop_cost", "cost > 0"));
            e.ToTable(t => t.HasCheckConstraint("ck_shop_stock", "stock IS NULL OR stock >= 0"));
        });
        b.Entity<AgentGroup>(e => { e.ToTable("groups", "programme"); e.HasIndex(x => new { x.CohortId, x.Name }); e.Ignore(x => x.HasRule); });
        b.Entity<GroupMember>(e =>
        {
            e.ToTable("group_members", "programme");
            e.HasKey(x => new { x.GroupId, x.UserId });
            e.HasIndex(x => x.UserId);
            e.HasOne<AgentGroup>().WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<GroupMessage>(e => { e.ToTable("group_messages", "community"); e.HasIndex(x => new { x.GroupId, x.Status, x.CreatedAt }); });
    }

    private static void ConfigureEngagement(ModelBuilder b)
    {
        const string s = "engagement";
        b.Entity<NotificationTemplate>(e => { e.ToTable("templates", s); e.HasIndex(x => x.Code).IsUnique(); e.Property(x => x.Variants).HasJson(); });
        b.Entity<NotificationCampaign>(e =>
        {
            e.ToTable("campaigns", s);
            e.HasIndex(x => x.Status);
            e.Property(x => x.GroupIds).HasJson();
            e.Property(x => x.Locales).HasJson();
            e.Property(x => x.Bands).HasJson();
            e.Property(x => x.AgentIds).HasJson();
            e.Property(x => x.Channels).HasJson();
            e.HasOne<NotificationTemplate>().WithMany().HasForeignKey(x => x.TemplateId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<NotificationDelivery>(e =>
        {
            e.ToTable("deliveries", s);
            e.HasIndex(x => new { x.Status, x.NextAttemptAt });
            e.HasIndex(x => x.CampaignId);
            e.HasIndex(x => x.UserId);
        });
        b.Entity<UserPreference>(e => { e.ToTable("preferences", s); e.HasKey(x => x.UserId); e.Property(x => x.MutedCategories).HasJson(); });
        b.Entity<Device>(e => { e.ToTable("devices", s); e.HasIndex(x => x.Token).IsUnique(); e.HasIndex(x => x.UserId); });
    }

    private static void ConfigureGoals(ModelBuilder b)
    {
        const string s = "goals";
        b.Entity<GoalMetricDefinition>(e =>
        {
            e.ToTable("metric_definitions", s);
            e.HasIndex(x => new { x.CohortId, x.Code }).IsUnique().AreNullsDistinct(false);
            e.Property(x => x.NameI18n).HasJson();
        });
        b.Entity<GoalDraft>(e =>
        {
            e.ToTable("drafts", s);
            e.HasKey(x => x.EnrolmentId);
            e.Property(x => x.Values).HasJson();
            e.HasOne<Enrolment>().WithOne().HasForeignKey<GoalDraft>(x => x.EnrolmentId);
        });
        b.Entity<GoalVersion>(e =>
        {
            e.ToTable("goal_versions", s);
            e.HasIndex(x => new { x.EnrolmentId, x.VersionNumber }).IsUnique();
            e.Property(x => x.Values).HasJson();
            e.Property(x => x.MonthlyBreakdown).HasJson();
            e.Property(x => x.PlannerSnapshotJson).HasColumnType("jsonb");
            e.HasOne<Enrolment>().WithMany().HasForeignKey(x => x.EnrolmentId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<GoalCurrent>(e =>
        {
            e.ToTable("goal_current", s);
            e.HasKey(x => x.EnrolmentId);
            e.HasOne<GoalVersion>().WithMany().HasForeignKey(x => x.GoalVersionId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<GoalResetRequest>(e =>
        {
            e.ToTable("reset_requests", s);
            e.HasIndex(x => x.EnrolmentId).IsUnique().HasFilter("status = 0").HasDatabaseName("ux_reset_one_pending");
            e.Property(x => x.Proposed).HasJson();
        });
    }
}
