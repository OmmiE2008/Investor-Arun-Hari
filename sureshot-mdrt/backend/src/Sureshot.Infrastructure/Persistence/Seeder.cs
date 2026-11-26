using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Sureshot.Application.Common;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Platform;
using Sureshot.Domain.Programme;

namespace Sureshot.Infrastructure.Persistence;

/// <summary>Idempotent reference data: roles, languages, module switches, strings, draft consent texts, and the first Super Admin.</summary>
public class Seeder(AppDbContext db, IPasswordService passwords, IConfiguration config, IClock clock, ILogger<Seeder> log)
{
    public static readonly (string Key, string Description)[] Modules =
    {
        ("onboarding", "Language, sign-in, password, consent and profile (sprint 1)."),
        ("access_requests", "Agents can request an account from the sign-in screen."),
        ("assessment", "Agent Intelligence Assessment (sprint 2)."),
        ("goals", "Annual goals, lock and reset (sprint 2)."),
        ("daily_execution", "Calendar, daily tasks and reports (sprint 3)."),
        ("discipline", "Discipline score (sprint 3)."),
        ("leave", "Leave and holidays (sprint 3)."),
        ("notifications", "Push, in-app and email notifications (sprint 3)."),
        ("academy", "Academy, webinars and quizzes (sprint 4)."),
        ("mentorship", "Query centre and mentor booking (sprint 4)."),
        ("community", "Community feed with pre-moderation (sprint 4)."),
        ("content_library", "Content library (sprint 4)."),
        ("competitions", "Competitions and leaderboards (sprint 5)."),
        ("business_verification", "Business reporting and verification (sprint 5)."),
        ("mdrt_progress", "MDRT progress (needs official criteria, D-05)."),
        ("accountability", "Notices and appeals (monetary penalties need signed policy, D-11)."),
        ("ai_coach", "AI coach (approved content only)."),
        ("whatsapp", "WhatsApp messages (needs provider and templates, D-10)."),
    };

    private static readonly (string Code, string English, string Native, bool Rtl, bool Enabled)[] LanguageSeed =
    {
        ("en", "English", "English", false, true),
        ("hi", "Hindi", "हिन्दी", false, true),
        ("mr", "Marathi", "मराठी", false, false),
        ("gu", "Gujarati", "ગુજરાતી", false, false),
        ("ta", "Tamil", "தமிழ்", false, false),
        ("te", "Telugu", "తెలుగు", false, false),
        ("kn", "Kannada", "ಕನ್ನಡ", false, false),
        ("ml", "Malayalam", "മലയാളം", false, false),
        ("bn", "Bengali", "বাংলা", false, false),
        ("pa", "Punjabi", "ਪੰਜਾਬੀ", false, false),
        ("or", "Odia", "ଓଡ଼ିଆ", false, false),
        ("as", "Assamese", "অসমীয়া", false, false),
        ("ur", "Urdu", "اردو", true, false),
    };

    public async Task SeedAsync(CancellationToken ct = default)
    {
        var now = clock.UtcNow;
        await SeedRolesAsync(ct);

        foreach (var (i, l) in LanguageSeed.Select((l, i) => (i, l)))
            if (!await db.Languages.AnyAsync(x => x.Code == l.Code, ct))
                db.Languages.Add(new Language { Code = l.Code, EnglishName = l.English, NativeName = l.Native, IsRightToLeft = l.Rtl, IsEnabled = l.Enabled, SortOrder = i });

        foreach (var (key, description) in Modules)
            if (!await db.FeatureFlags.AnyAsync(f => f.Key == key, ct))
                db.FeatureFlags.Add(new FeatureFlag { Key = key, Description = description, IsEnabled = key is "onboarding" or "access_requests", UpdatedAt = now });
        await db.SaveChangesAsync(ct);

        if (!await db.TranslationStrings.AnyAsync(ct))
        {
            foreach (var (key, (en, hi)) in SeedStrings.Onboarding)
            {
                db.TranslationStrings.Add(new TranslationString { Key = key, Locale = "en", Version = 1, Text = en, Status = TranslationStatus.Approved, UpdatedAt = now, ReviewedAt = now });
                db.TranslationStrings.Add(new TranslationString { Key = key, Locale = "hi", Version = 1, Text = hi, Status = TranslationStatus.Approved, UpdatedAt = now, ReviewedAt = now });
            }
        }

        if (!await db.ConsentDocuments.AnyAsync(ct))
        {
            AddConsent("privacy_notice", ConsentKind.PrivacyNotice, true, "Privacy notice (draft)",
                "DRAFT for legal review. This notice explains what personal data the Sureshot MDRT programme collects (identity, contact, programme activity, assessment answers and reported business figures), why it is collected (to run your 365-day programme, coach you and measure progress), who can see it (you, your assigned mentor, and authorised programme admins), how long it is kept, and how to ask for a copy, a correction or deletion. Grievance contact: to be named by the programme company.", now);
            AddConsent("programme_terms", ConsentKind.ProgrammeTerms, true, "Programme terms (draft)",
                "DRAFT for legal review. By joining you agree to take part in the programme activities, report your activity honestly, and follow the community rules. Reported business is self-declared until verified. No monetary penalty applies unless a separately signed policy says so.", now);
            AddConsent("purpose.coaching_analytics", ConsentKind.Purpose, false, "Use my assessment for coaching insights",
                "Optional. Allow your assessment answers to be used to suggest learning modules and to match you with a mentor. You can withdraw this at any time.", now);
        }
        await db.SaveChangesAsync(ct);

        await SeedSuperAdminAsync(now, ct);
        if (config.GetValue<bool>("Seed:DemoCohort")) await SeedDemoCohortAsync(now, ct);
    }

    private void AddConsent(string key, ConsentKind kind, bool required, string title, string body, DateTimeOffset now) =>
        db.ConsentDocuments.Add(new ConsentDocument { DocumentKey = key, Kind = kind, Version = 1, Locale = "en", Title = title, Body = body, IsRequired = required, PublishedAt = now, CreatedAt = now });

    private async Task SeedRolesAsync(CancellationToken ct)
    {
        var p = Permissions.All;
        var defs = new (string Code, string Name, string Description, bool Mfa, string[] Perms)[]
        {
            (SystemRoles.SuperAdmin, "Super Admin", "Owns the app and every setting.", true, p.ToArray()),
            (SystemRoles.Admin, "Programme Admin", "Runs the programme day to day.", true,
                p.Except(new[] { Permissions.RolesManage, Permissions.SettingsManage, Permissions.FlagsManage }).ToArray()),
            (SystemRoles.PartnerAdmin, "Partner Admin", "Sees and supports the agents of their own cohort or assignment.", false,
                new[] { Permissions.UsersView, Permissions.CohortsView, Permissions.AssessmentView }),
            (SystemRoles.Mentor, "Mentor", "Coaches assigned agents.", false, new[] { Permissions.UsersView, Permissions.AssessmentView }),
            (SystemRoles.Agent, "Agent", "Programme participant.", false, Array.Empty<string>()),
        };
        foreach (var d in defs)
        {
            if (await db.Roles.AnyAsync(r => r.Code == d.Code, ct)) continue;
            var role = new Role { Code = d.Code, Name = d.Name, Description = d.Description, IsSystem = true, RequiresMfa = d.Mfa };
            foreach (var perm in d.Perms) role.Permissions.Add(new RolePermission { RoleId = role.Id, Permission = perm });
            db.Roles.Add(role);
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Creates the first Super Admin from configuration (environment or secret store). Nothing is hard-coded.</summary>
    private async Task SeedSuperAdminAsync(DateTimeOffset now, CancellationToken ct)
    {
        var email = Identifiers.NormaliseEmail(config["Bootstrap:SuperAdminEmail"]);
        var password = config["Bootstrap:SuperAdminPassword"];
        if (email is null || string.IsNullOrEmpty(password)) return;
        if (await db.UserRoles.AnyAsync(ur => ur.Role!.Code == SystemRoles.SuperAdmin, ct)) return;
        var role = await db.Roles.FirstAsync(r => r.Code == SystemRoles.SuperAdmin, ct);
        var user = new User
        {
            FullName = config["Bootstrap:SuperAdminName"] ?? "Super Admin",
            Kind = UserKind.Staff,
            Email = email,
            PasswordHash = passwords.Hash(password),
            MustChangePassword = true,
            TemporaryPasswordExpiresAt = now.AddDays(7),
            Status = UserStatus.Invited,
            CreatedAt = now,
        };
        db.Users.Add(user);
        db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = role.Id, Scope = ScopeType.All, GrantedAt = now });
        db.AuditLogs.Add(new AuditLog { At = now, Action = "user.bootstrap_super_admin", EntityType = "user", EntityId = user.Id.ToString() });
        await db.SaveChangesAsync(ct);
        log.LogInformation("Bootstrap Super Admin created for {Email}. They must change the password and set up an authenticator on first sign-in.", email);
    }

    private async Task SeedDemoCohortAsync(DateTimeOffset now, CancellationToken ct)
    {
        if (await db.Cohorts.AnyAsync(c => c.Code == "DEMO", ct)) return;
        db.Cohorts.Add(new Cohort { Code = "DEMO", Name = "Demo cohort", InviteCode = "DEMO2027", CreatedAt = now });
        await db.SaveChangesAsync(ct);
    }
}
