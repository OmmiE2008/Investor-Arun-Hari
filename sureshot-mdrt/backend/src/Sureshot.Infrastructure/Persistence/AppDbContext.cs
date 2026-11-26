using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Common;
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
    }
}
