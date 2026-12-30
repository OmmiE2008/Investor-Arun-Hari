using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Sureshot.Application.Common;
using Sureshot.Application.Assessment;
using Sureshot.Domain.Assessment;
using Sureshot.Domain.Goals;
using Sureshot.Domain.Daily;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Learning;
using Sureshot.Domain.Performance;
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
        ("groups", "Language, experience and other groups with moderated group rooms."),
        ("achievements", "Achievement badges and the agent's rewards."),
        ("points", "Points, levels, the weekly league and the reward shop."),
        ("role_play", "AI sales role-play practice with seven customer personas and scored feedback."),
        ("voice_reporting", "Daily report by voice: consent, transcript, extracted figures, agent confirms before submitting."),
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

        // Adds any UI string that does not exist yet; never overwrites an admin's edits. The first list to name a key wins.
        var existingKeys = (await db.TranslationStrings.Select(t => t.Key + "|" + t.Locale).ToListAsync(ct)).ToHashSet();
        foreach (var (key, (en, hi)) in SeedStrings.Onboarding.Concat(SeedStringsAgent.All))
        {
            if (existingKeys.Add(key + "|en"))
                db.TranslationStrings.Add(new TranslationString { Key = key, Locale = "en", Version = 1, Text = en, Status = TranslationStatus.Approved, UpdatedAt = now, ReviewedAt = now });
            if (existingKeys.Add(key + "|hi"))
                db.TranslationStrings.Add(new TranslationString { Key = key, Locale = "hi", Version = 1, Text = hi, Status = TranslationStatus.Approved, UpdatedAt = now, ReviewedAt = now });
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

        await SeedGoalMetricsAsync(ct);
        await SeedCoachingRulesAsync(ct);
        await SeedAchievementsAsync(ct);
        await SeedPointsAsync(ct);
        await SeedTasksAsync(ct);
        await SeedQuestionBankAsync(now, ct);
        await SeedSuperAdminAsync(now, ct);
        await SeedMotivationAsync(now, ct);
        if (config.GetValue<bool>("Seed:DemoCohort"))
        {
            await SeedDemoCohortAsync(now, ct);
            await SeedSampleContentAsync(now, ct);
        }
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
                p.Except(new[] { Permissions.RolesManage, Permissions.SettingsManage, Permissions.FlagsManage, Permissions.AccountabilityPolicies, Permissions.MdrtConfigure, Permissions.AuditorRead }).ToArray()),
            (SystemRoles.PartnerAdmin, "Partner Admin", "Sees and supports the agents of their own cohort or assignment.", false,
                PartnerPermissions),
            (SystemRoles.Mentor, "Mentor", "Coaches assigned agents.", false, MentorPermissions),
            (SystemRoles.DepartmentAdmin, "Department Admin", "Runs one area (training, content, performance or operations); give the role only the permissions of that area.", true,
                new[] { Permissions.UsersView, Permissions.AcademyManage, Permissions.WebinarsManage, Permissions.ContentManage, Permissions.NotifySend, Permissions.ReportsView }),
            (SystemRoles.Moderator, "Moderator", "Reviews community posts, comments and reports. No profile access beyond names.", false,
                new[] { Permissions.CommunityModerate }),
            (SystemRoles.Verifier, "Business Verifier", "Checks reported business against evidence.", true,
                new[] { Permissions.BusinessVerify }),
            (SystemRoles.Auditor, "Auditor", "Read-only: reports, audit log and accountability records. Cannot change anything.", true,
                new[] { Permissions.AuditorRead, Permissions.AuditView, Permissions.ReportsView, Permissions.UsersView, Permissions.GoalsView, Permissions.DailyView }),
            (SystemRoles.Agent, "Agent", "Programme participant.", false, Array.Empty<string>()),
        };
        // Permissions added in later releases are granted to system roles once; an owner's later removal sticks.
        var knownSetting = await db.SystemSettings.FirstOrDefaultAsync(s => s.Key == "seed.known_permissions", ct);
        var known = knownSetting?.Value.Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet() ?? new HashSet<string>();
        foreach (var d in defs)
        {
            var existing = await db.Roles.Include(r => r.Permissions).FirstOrDefaultAsync(r => r.Code == d.Code, ct);
            if (existing is not null)
            {
                if (knownSetting is null) continue;
                foreach (var perm in d.Perms.Where(x => !known.Contains(x) && existing.Permissions.All(rp => rp.Permission != x)))
                    existing.Permissions.Add(new RolePermission { RoleId = existing.Id, Permission = perm });
                continue;
            }
            var role = new Role { Code = d.Code, Name = d.Name, Description = d.Description, IsSystem = true, RequiresMfa = d.Mfa };
            foreach (var perm in d.Perms) role.Permissions.Add(new RolePermission { RoleId = role.Id, Permission = perm });
            db.Roles.Add(role);
        }
        var all = string.Join(',', Permissions.All);
        if (knownSetting is null) db.SystemSettings.Add(new SystemSetting { Key = "seed.known_permissions", Value = all, UpdatedAt = clock.UtcNow });
        else { knownSetting.Value = all; knownSetting.UpdatedAt = clock.UtcNow; }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Starter daily routine from the brief (morning, afternoon, evening, weekly and monthly). Every row is admin-editable;
    /// numbers linked to an activity take their target from the agent's own goal.
    /// </summary>
    private async Task SeedTasksAsync(CancellationToken ct)
    {
        if (await db.TaskDefinitions.AnyAsync(ct)) return;
        var m = TaskSection.Morning; var a = TaskSection.Afternoon; var ev = TaskSection.Evening;
        var rows = new (string Code, string Title, TaskSection S, TaskType T, TaskFrequency F, string? Act, decimal? Target, string? Unit, decimal W, TaskPriority P, int Due)[]
        {
            ("plan_day", "Morning planning", m, TaskType.Checkbox, TaskFrequency.Daily, null, null, null, 1, TaskPriority.High, 930),
            ("review_targets", "Review today's targets", m, TaskType.Checkbox, TaskFrequency.Daily, null, null, null, 1, TaskPriority.Normal, 930),
            ("prospects", "Identify new prospects", m, TaskType.Numeric, TaskFrequency.Daily, "prospects", null, "prospects", 2, TaskPriority.High, 1200),
            ("calls", "New prospect calls", m, TaskType.Numeric, TaskFrequency.Daily, "calls", null, "calls", 2, TaskPriority.High, 1300),
            ("followups", "Follow-ups", a, TaskType.Numeric, TaskFrequency.Daily, "followups", 3, "follow-ups", 2, TaskPriority.Normal, 1700),
            ("meetings", "Customer meetings", a, TaskType.Numeric, TaskFrequency.Daily, "meetings", null, "meetings", 2, TaskPriority.High, 1800),
            ("presentations", "Presentations and proposals", a, TaskType.Numeric, TaskFrequency.Daily, "presentations", null, "presentations", 2, TaskPriority.Normal, 1800),
            ("servicing", "Customer servicing", a, TaskType.Checkbox, TaskFrequency.Daily, null, null, null, 1, TaskPriority.Normal, 1800),
            ("learning", "Learning", ev, TaskType.Duration, TaskFrequency.Daily, null, 20, "minutes", 1, TaskPriority.Normal, 2100),
            ("daily_review", "Daily review: what worked, what to change", ev, TaskType.Notes, TaskFrequency.Daily, null, null, null, 1, TaskPriority.Normal, 2200),
            ("plan_tomorrow", "Plan tomorrow", ev, TaskType.Checkbox, TaskFrequency.Daily, null, null, null, 1, TaskPriority.Normal, 2230),
            ("weekly_review", "Weekly review against your goal", ev, TaskType.Notes, TaskFrequency.Weekly, null, null, null, 2, TaskPriority.High, 2000),
            ("monthly_review", "Monthly goal review", ev, TaskType.Notes, TaskFrequency.Monthly, null, null, null, 2, TaskPriority.High, 2000),
        };
        var i = 0;
        foreach (var r in rows)
            db.TaskDefinitions.Add(new TaskDefinition
            {
                Code = r.Code, Title = r.Title, Section = r.S, Type = r.T, Frequency = r.F, ActivityCode = r.Act, Target = r.Target, Unit = r.Unit, Weight = r.W,
                Priority = r.P, DueTime = new TimeOnly(r.Due / 100, r.Due % 100), SortOrder = i++,
                Days = r.F == TaskFrequency.Weekly ? new() { 6 } : new() { 1, 2, 3, 4, 5, 6 }, DayOfMonth = r.F == TaskFrequency.Monthly ? 31 : null,
            });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Starter badges an admin can edit or switch off. Consistency, learning and improvement first, not only sales.</summary>
    private async Task SeedAchievementsAsync(CancellationToken ct)
    {
        if (await db.Achievements.AnyAsync(ct)) return;
        var defs = new (string Code, string Name, string Desc, Sureshot.Domain.Governance.RewardKind Kind, Sureshot.Domain.Governance.AchievementCriterion C, decimal T, string Icon)[]
        {
            ("assessment_done", "Know yourself", "Submitted the Agent Intelligence Assessment.", Sureshot.Domain.Governance.RewardKind.Achievement, Sureshot.Domain.Governance.AchievementCriterion.AssessmentSubmitted, 1, "compass"),
            ("streak_7", "7-day streak", "Reported every working day for a week.", Sureshot.Domain.Governance.RewardKind.Consistency, Sureshot.Domain.Governance.AchievementCriterion.ReportingStreak, 7, "flame"),
            ("streak_30", "30-day streak", "Reported every working day for 30 days.", Sureshot.Domain.Governance.RewardKind.Consistency, Sureshot.Domain.Governance.AchievementCriterion.ReportingStreak, 30, "flame"),
            ("streak_100", "100-day streak", "100 working days without a gap.", Sureshot.Domain.Governance.RewardKind.Consistency, Sureshot.Domain.Governance.AchievementCriterion.ReportingStreak, 100, "flame"),
            ("discipline_80", "Disciplined", "Overall discipline of 80% or more.", Sureshot.Domain.Governance.RewardKind.Consistency, Sureshot.Domain.Governance.AchievementCriterion.DisciplineAtLeast, 80, "target"),
            ("learner_5", "Learner", "Completed 5 lessons.", Sureshot.Domain.Governance.RewardKind.Learning, Sureshot.Domain.Governance.AchievementCriterion.LessonsCompleted, 5, "book"),
            ("learner_25", "Scholar", "Completed 25 lessons.", Sureshot.Domain.Governance.RewardKind.Learning, Sureshot.Domain.Governance.AchievementCriterion.LessonsCompleted, 25, "book"),
            ("webinars_4", "Regular", "Attended 4 live sessions.", Sureshot.Domain.Governance.RewardKind.Learning, Sureshot.Domain.Governance.AchievementCriterion.WebinarsAttended, 4, "video"),
            ("improver_10", "Improver", "Discipline up 10 points on the previous 4 weeks.", Sureshot.Domain.Governance.RewardKind.Improvement, Sureshot.Domain.Governance.AchievementCriterion.ImprovementPoints, 10, "trend"),
            ("first_policy", "First verified policy", "First policy verified in the programme.", Sureshot.Domain.Governance.RewardKind.BusinessMilestone, Sureshot.Domain.Governance.AchievementCriterion.VerifiedPolicies, 1, "shield"),
            ("policies_25", "25 families protected", "25 verified policies.", Sureshot.Domain.Governance.RewardKind.BusinessMilestone, Sureshot.Domain.Governance.AchievementCriterion.VerifiedPolicies, 25, "shield"),
        };
        var i = 0;
        foreach (var d in defs)
            db.Achievements.Add(new Sureshot.Domain.Governance.Achievement { Code = d.Code, Name = d.Name, Description = d.Desc, Kind = d.Kind, Criterion = d.C, Threshold = d.T, Icon = d.Icon, SortOrder = i++ });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Point rules (missing ones are added on upgrade) and a few starter shop rewards that cost nothing to give. Admins change them all.</summary>
    private async Task SeedPointsAsync(CancellationToken ct)
    {
        var first = !await db.PointRules.AnyAsync(ct);
        var have = await db.PointRules.Select(r => r.Code).ToListAsync(ct);
        var rules = new (string Code, string Name, int Points)[]
        {
            (Sureshot.Domain.Governance.PointRule.ReportOnTime, "Daily report sent on time", 10),
            (Sureshot.Domain.Governance.PointRule.TargetsHit, "All of the day's targets met", 5),
            (Sureshot.Domain.Governance.PointRule.StreakWeek, "A week on a 7-day streak", 30),
            (Sureshot.Domain.Governance.PointRule.LessonDone, "Lesson finished", 10),
            (Sureshot.Domain.Governance.PointRule.SessionAttended, "Live session attended", 20),
            (Sureshot.Domain.Governance.PointRule.PolicyVerified, "Policy verified", 50),
            (Sureshot.Domain.Governance.PointRule.BadgeEarned, "Badge earned", 25),
        };
        foreach (var (i, r) in rules.Select((r, i) => (i, r)))
            if (!have.Contains(r.Code)) db.PointRules.Add(new Sureshot.Domain.Governance.PointRule { Code = r.Code, Name = r.Name, Points = r.Points, SortOrder = i });
        if (first && !await db.ShopItems.AnyAsync(ct))
            db.ShopItems.AddRange(
                new Sureshot.Domain.Governance.ShopItem { Name = "Shout-out in the community", Description = "Your story on the community page for a day.", Icon = "megaphone", Cost = 150, SortOrder = 0 },
                new Sureshot.Domain.Governance.ShopItem { Name = "Extra 1-to-1 mentor session", Description = "30 minutes with a mentor on a topic you choose.", Icon = "chat", Cost = 400, SortOrder = 1 },
                new Sureshot.Domain.Governance.ShopItem { Name = "Front-row seat at the next event", Description = "A reserved seat in the first row.", Icon = "trophy", Cost = 1000, Stock = 10, SortOrder = 2 });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Starter motivation templates (English and Hindi; other languages fall back to English until an admin adds them)
    /// and the matching campaigns, paused. Templates start unapproved: an admin reviews, approves and schedules them.
    /// </summary>
    private async Task SeedMotivationAsync(DateTimeOffset now, CancellationToken ct)
    {
        var hasTemplates = await db.NotificationTemplates.AnyAsync(ct);
        var hasCampaigns = await db.NotificationCampaigns.AnyAsync(ct);
        static Dictionary<string, Sureshot.Domain.Engagement.MessageVariant> V(string enT, string enB, string hiT, string hiB) =>
            new() { ["en"] = new(enT, enB), ["hi"] = new(hiT, hiB) };
        var defs = new (string Code, string Name, Sureshot.Domain.Engagement.NotificationCategory Cat, Dictionary<string, Sureshot.Domain.Engagement.MessageVariant> V,
            string Link, Sureshot.Domain.Engagement.Recurrence R, TimeOnly At, int? Dow, int? Dom, Sureshot.Domain.Engagement.AudienceCondition Cond)[]
        {
            ("morning", "Morning plan", Sureshot.Domain.Engagement.NotificationCategory.Motivation,
                V("Day {day}: plan your day, {name}", "Today's call target is {calls_target}. Open your task list and set your top three priorities.",
                  "दिन {day}: अपना दिन तय करें, {name}", "आज का कॉल लक्ष्य {calls_target} है। अपनी कार्य सूची खोलें और तीन सबसे ज़रूरी काम तय करें।"),
                "/home", Sureshot.Domain.Engagement.Recurrence.Daily, new(8, 0), null, null, Sureshot.Domain.Engagement.AudienceCondition.Everyone),
            ("afternoon", "Afternoon check", Sureshot.Domain.Engagement.NotificationCategory.Reminder,
                V("Halfway check, {name}", "Tasks are still open for today. A few calls now keep your {streak}-day streak alive.",
                  "आधे दिन की जाँच, {name}", "आज के कुछ काम अभी बाकी हैं। अभी कुछ कॉल करके अपनी {streak} दिन की लय बनाए रखें।"),
                "/home", Sureshot.Domain.Engagement.Recurrence.Daily, new(14, 0), null, null, Sureshot.Domain.Engagement.AudienceCondition.TasksPending),
            ("evening", "Evening report", Sureshot.Domain.Engagement.NotificationCategory.Reminder,
                V("Close the day, {name}", "Submit today's report and plan tomorrow. Your discipline score is {discipline}.",
                  "दिन पूरा करें, {name}", "आज की रिपोर्ट भेजें और कल की योजना बनाएँ। आपका अनुशासन स्कोर {discipline} है।"),
                "/home#report", Sureshot.Domain.Engagement.Recurrence.Daily, new(19, 30), null, null, Sureshot.Domain.Engagement.AudienceCondition.NotReportedToday),
            ("monday", "Monday focus", Sureshot.Domain.Engagement.NotificationCategory.Motivation,
                V("A new week, {name}", "Set this week's targets and book your meetings early. Small steps every day build an MDRT year.",
                  "नया सप्ताह, {name}", "इस सप्ताह के लक्ष्य तय करें और मीटिंग जल्दी तय करें। हर दिन के छोटे कदम MDRT वर्ष बनाते हैं।"),
                "/plan", Sureshot.Domain.Engagement.Recurrence.Weekly, new(8, 30), 1, null, Sureshot.Domain.Engagement.AudienceCondition.Everyone),
            ("midweek", "Midweek push", Sureshot.Domain.Engagement.NotificationCategory.Motivation,
                V("Midweek, {name}", "Look at your week so far. Which follow-ups can you close by Friday?",
                  "सप्ताह का मध्य, {name}", "अब तक का सप्ताह देखें। शुक्रवार तक कौन से फ़ॉलो-अप पूरे कर सकते हैं?"),
                "/home", Sureshot.Domain.Engagement.Recurrence.Weekly, new(9, 0), 3, null, Sureshot.Domain.Engagement.AudienceCondition.Everyone),
            ("friday", "Friday finish", Sureshot.Domain.Engagement.NotificationCategory.Motivation,
                V("Finish strong, {name}", "One more good day closes the week. Check your pending proposals.",
                  "मज़बूती से पूरा करें, {name}", "एक और अच्छा दिन सप्ताह पूरा करेगा। अपने बाकी प्रस्ताव देखें।"),
                "/home", Sureshot.Domain.Engagement.Recurrence.Weekly, new(9, 0), 5, null, Sureshot.Domain.Engagement.AudienceCondition.Everyone),
            ("weekend", "Weekly review", Sureshot.Domain.Engagement.NotificationCategory.Reminder,
                V("Your weekly review, {name}", "Take ten minutes: what worked this week and what will you change next week?",
                  "आपकी साप्ताहिक समीक्षा, {name}", "दस मिनट निकालें: इस सप्ताह क्या अच्छा रहा और अगले सप्ताह क्या बदलेंगे?"),
                "/home", Sureshot.Domain.Engagement.Recurrence.Weekly, new(10, 0), 6, null, Sureshot.Domain.Engagement.AudienceCondition.Everyone),
            ("monthly", "Monthly reset", Sureshot.Domain.Engagement.NotificationCategory.Report,
                V("New month, {name}", "Review last month's results with your mentor and confirm this month's targets.",
                  "नया महीना, {name}", "पिछले महीने के नतीजे अपने मेंटर के साथ देखें और इस महीने के लक्ष्य पक्के करें।"),
                "/plan", Sureshot.Domain.Engagement.Recurrence.Monthly, new(9, 0), null, 1, Sureshot.Domain.Engagement.AudienceCondition.Everyone),
            ("inactive", "We miss you", Sureshot.Domain.Engagement.NotificationCategory.Reminder,
                V("We haven't heard from you, {name}", "No report for three days. Reply to your mentor or file today's report; every restart counts.",
                  "आपकी खबर नहीं मिली, {name}", "तीन दिन से कोई रिपोर्ट नहीं आई। अपने मेंटर को जवाब दें या आज की रिपोर्ट भरें; हर नई शुरुआत मायने रखती है।"),
                "/home#report", Sureshot.Domain.Engagement.Recurrence.Daily, new(11, 0), null, null, Sureshot.Domain.Engagement.AudienceCondition.InactiveThreeDays),
            ("streak_risk", "Streak saver", Sureshot.Domain.Engagement.NotificationCategory.Reminder,
                V("Save your {streak}-day streak, {name}", "It ends tonight without a report. It takes 30 seconds.",
                  "अपनी {streak} दिन की लय बचाएँ, {name}", "रिपोर्ट के बिना यह आज रात टूट जाएगी। इसमें 30 सेकंड लगते हैं।"),
                "/home#report", Sureshot.Domain.Engagement.Recurrence.Daily, new(20, 30), null, null, Sureshot.Domain.Engagement.AudienceCondition.StreakAtRisk),
            ("league_sunday", "League reminder", Sureshot.Domain.Engagement.NotificationCategory.Motivation,
                V("Last day of this week's league, {name}", "See your place and what earns the next points.",
                  "इस सप्ताह की लीग का आख़िरी दिन, {name}", "अपना स्थान देखें और जानें कि अगले अंक कैसे मिलेंगे।"),
                "/more/rewards", Sureshot.Domain.Engagement.Recurrence.Weekly, new(11, 0), 7, null, Sureshot.Domain.Engagement.AudienceCondition.Everyone),
        };
        var owner = await db.UserRoles.Where(r => r.Role!.Code == SystemRoles.SuperAdmin).OrderBy(r => r.GrantedAt).Select(r => (Guid?)r.UserId).FirstOrDefaultAsync(ct);
        if (hasTemplates && owner is null) return;
        var campaignTemplates = (await db.NotificationCampaigns.Select(c => c.TemplateId).ToListAsync(ct)).ToHashSet();
        var existing = await db.NotificationTemplates.ToDictionaryAsync(t => t.Code, ct);
        foreach (var d in defs)
        {
            // Templates cannot be deleted, so a missing one is new in this release.
            if (!existing.TryGetValue(d.Code, out var t))
            {
                t = new Sureshot.Domain.Engagement.NotificationTemplate { Code = d.Code, Name = d.Name, Category = d.Cat, Variants = d.V, Link = d.Link, UpdatedAt = now };
                db.NotificationTemplates.Add(t);
            }
            if (owner is { } o && !campaignTemplates.Contains(t.Id) && (!hasCampaigns || !existing.ContainsKey(d.Code)))
                db.NotificationCampaigns.Add(new Sureshot.Domain.Engagement.NotificationCampaign
                {
                    Name = d.Name, TemplateId = t.Id, Category = d.Cat, Condition = d.Cond, Recurrence = d.R, SendAt = d.At, DayOfWeek = d.Dow, DayOfMonth = d.Dom,
                    Status = Sureshot.Domain.Engagement.CampaignStatus.Paused, CreatedBy = o, CreatedAt = now, UpdatedAt = now,
                });
        }
        await db.SaveChangesAsync(ct);
    }

    private static readonly string[] PartnerPermissions =
        { Permissions.UsersView, Permissions.CohortsView, Permissions.AssessmentView, Permissions.GoalsView, Permissions.DailyView, Permissions.ReportsView };
    private static readonly string[] MentorPermissions =
        { Permissions.UsersView, Permissions.AssessmentView, Permissions.GoalsView, Permissions.DailyView, Permissions.MentorshipRespond, Permissions.AlertsManage };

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

    private async Task SeedGoalMetricsAsync(CancellationToken ct)
    {
        if (await db.GoalMetrics.AnyAsync(ct)) return;
        var defs = new (string Code, string Name, string Hindi, string Unit, MetricKind Kind, MetricPeriod Period, bool Required, decimal Min, decimal Max, string Definition)[]
        {
            ("annual_fyp", "First-year premium", "प्रथम वर्ष प्रीमियम", "₹", MetricKind.Outcome, MetricPeriod.Annual, true, 10000, 100_000_000, "New first-year premium completed in the programme year."),
            ("annual_policies", "Policies", "पॉलिसियाँ", "policies", MetricKind.Outcome, MetricPeriod.Annual, true, 1, 5000, "New policies completed in the programme year."),
            ("weekly_meetings", "Customer meetings per week", "प्रति सप्ताह ग्राहक मीटिंग", "meetings", MetricKind.Activity, MetricPeriod.Weekly, true, 1, 200, "Face-to-face or video meetings with prospects or customers."),
            ("weekly_presentations", "Presentations per week", "प्रति सप्ताह प्रेज़ेंटेशन", "presentations", MetricKind.Activity, MetricPeriod.Weekly, true, 1, 100, "Full needs-based presentations of a plan."),
            ("daily_prospects", "New prospects per day", "प्रति दिन नए संभावित ग्राहक", "prospects", MetricKind.Activity, MetricPeriod.Daily, false, 0, 100, "New names added to your prospect list."),
            ("daily_calls", "Calls per day", "प्रति दिन कॉल", "calls", MetricKind.Activity, MetricPeriod.Daily, false, 0, 200, "Calls to prospects or customers."),
        };
        var i = 0;
        foreach (var d in defs)
            db.GoalMetrics.Add(new GoalMetricDefinition
            {
                Code = d.Code, Name = d.Name, NameI18n = new() { ["hi"] = d.Hindi }, Unit = d.Unit, Kind = d.Kind, Period = d.Period,
                Required = d.Required, Min = d.Min, Max = d.Max, Definition = d.Definition, SortOrder = ++i,
            });
        await db.SaveChangesAsync(ct);
    }

    private async Task SeedCoachingRulesAsync(CancellationToken ct)
    {
        if (await db.CoachingRules.AnyAsync(ct)) return;
        var rules = new (string Dim, decimal Below, string Text)[]
        {
            ("Prospecting", 60, "Build a referral habit: ask every satisfied customer for two names this month (Academy: Prospecting track)."),
            ("Sales", 60, "Practise needs-based selling: use a fact-find on every presentation (Academy: Needs analysis)."),
            ("Knowledge", 60, "Refresh product knowledge on term, endowment and riders (Academy: Product foundations)."),
            ("Discipline", 60, "Plan tomorrow every evening and report daily for 21 days straight."),
            ("Customer relationships", 60, "Set premium-due and birthday reminders for every customer."),
            ("Confidence", 50, "Pair with a mentor for weekly call practice."),
            ("Motivation", 50, "Write down your MDRT reason and review it every Monday."),
        };
        foreach (var r in rules) db.CoachingRules.Add(new CoachingRule { Dimension = r.Dim, BelowScore = r.Below, Recommendation = r.Text });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Loads the reviewed question spreadsheet as a draft on first start, when a path is configured. Admins review and publish it.</summary>
    private async Task SeedQuestionBankAsync(DateTimeOffset now, CancellationToken ct)
    {
        var path = config["Seed:QuestionBankPath"];
        if (string.IsNullOrEmpty(path) || await db.AssessmentTemplates.AnyAsync(ct)) return;
        if (!File.Exists(path)) { log.LogWarning("Question bank file {Path} not found; skipping.", path); return; }
        await using var stream = File.OpenRead(path);
        var (template, issues) = QuestionBankService.BuildFromRows(TabularFile.Read(stream, path, "Questions"), now);
        if (issues.Count > 0) { log.LogWarning("Question bank file has {Count} problems; skipping.", issues.Count); return; }
        if (config.GetValue<bool>("Seed:PublishQuestionBank")) { template.Status = TemplateStatus.Published; template.PublishedAt = now; }
        db.AssessmentTemplates.Add(template);
        await db.SaveChangesAsync(ct);
        log.LogInformation("Seeded question bank with {Count} questions.", template.Questions.Count);
    }

    /// <summary>Sample learning and calendar content for local demos only. Marked SAMPLE so it is replaced before launch.</summary>
    private async Task SeedSampleContentAsync(DateTimeOffset now, CancellationToken ct)
    {
        if (await db.Courses.AnyAsync(ct)) return;
        var start = new Course { Title = "SAMPLE: Your first week", Description = "How the 365 days work and how to report in 30 seconds.", SortOrder = 1, IsPublished = true, Category = "professional_development", CreatedAt = now };
        start.Lessons.Add(new Lesson { CourseId = start.Id, Order = 1, Title = "How the programme works", Kind = LessonKind.Article, Minutes = 4,
            Body = "Every day has one job: do your activity and report it before the cut-off.\n\nYour home screen always shows the next thing to do. Tap it, finish it, and you are done for the day.\n\nApproved leave and holidays never count against you." });
        start.Lessons.Add(new Lesson { CourseId = start.Id, Order = 2, Title = "Quick check", Kind = LessonKind.Quiz, Minutes = 2, PassMark = 50,
            Quiz = new() { new QuizItem("When must you report your day?", new() { "Before the cut-off time", "At the end of the week", "Only when you sell" }, 0),
                           new QuizItem("Does approved leave hurt your discipline score?", new() { "Yes", "No" }, 1) } });
        var obj = new Course { Title = "SAMPLE: Handling objections", Description = "Answer the six most common objections calmly and honestly.", Dimension = "Sales", SortOrder = 2, IsPublished = true, Category = "objection_handling", CreatedAt = now };
        obj.Lessons.Add(new Lesson { CourseId = obj.Id, Order = 1, Title = "\"I'll think about it\"", Kind = LessonKind.Article, Minutes = 5,
            Body = "When a customer says they will think about it, ask what they would like to think over. Listen fully before you answer.\n\nAddress the real concern, then agree a specific time to talk again. Never pressure the customer into signing." });
        db.Courses.AddRange(start, obj);

        db.ContentItems.AddRange(
            new ContentItem { Title = "SAMPLE: Script for \"I'll think about it\"", Kind = ContentKind.Script, Tags = new() { "objections", "think" }, IsPublished = true, Status = ContentStatus.Approved, Category = "objection_script", SourceReference = "Programme sample", CoachApproved = true, CreatedAt = now, UpdatedAt = now,
                Body = "Customer: I'll think about it.\n\nYou: Of course. So I can help, what would you like to think over: the cover amount, the premium, or something else?\n\nThen answer that concern and agree a time to speak again." },
            new ContentItem { Title = "SAMPLE: Asking for referrals", Kind = ContentKind.Script, Tags = new() { "referrals", "prospecting" }, IsPublished = true, Status = ContentStatus.Approved, Category = "sales_script", SourceReference = "Programme sample", CoachApproved = true, CreatedAt = now, UpdatedAt = now,
                Body = "Ask for referrals after the customer says they are happy with your service.\n\nSay: Who else in your family or at work would value the same protection? How would you like me to approach them?" });

        var demo = await db.Cohorts.FirstOrDefaultAsync(c => c.Code == "DEMO", ct);
        db.ProgrammeEvents.Add(new ProgrammeEvent { Date = new DateOnly(2027, 1, 26), Kind = EventKind.Holiday, Title = "Republic Day", TitleI18n = new() { ["hi"] = "गणतंत्र दिवस" }, CreatedAt = now });
        if (demo is not null)
            db.Competitions.Add(new Competition { CohortId = demo.Id, Name = "SAMPLE: January sprint", Description = "Most verified first-year premium in January.",
                Metric = CompetitionMetric.VerifiedPremium, StartDate = new DateOnly(2027, 1, 1), EndDate = new DateOnly(2027, 1, 31), Prize = "Recognition at the monthly review", IsPublished = true, CreatedAt = now });
        await db.SaveChangesAsync(ct);
    }

    private async Task SeedDemoCohortAsync(DateTimeOffset now, CancellationToken ct)
    {
        if (await db.Cohorts.AnyAsync(c => c.Code == "DEMO", ct)) return;
        db.Cohorts.Add(new Cohort { Code = "DEMO", Name = "Demo cohort", InviteCode = "DEMO2027", CreatedAt = now });
        await db.SaveChangesAsync(ct);
    }
}
