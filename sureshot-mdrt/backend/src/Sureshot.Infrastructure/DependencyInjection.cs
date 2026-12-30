using Sureshot.Application.Ai;
using Sureshot.Infrastructure.Ai;
using Sureshot.Application.Intelligence;
using Sureshot.Application.Files;
using Sureshot.Infrastructure.Storage;
using Sureshot.Application.Engagement;
using Sureshot.Infrastructure.Messaging;
using Sureshot.Application.Governance;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Sureshot.Application.Assessment;
using Sureshot.Application.Auth;
using Sureshot.Application.Daily;
using Sureshot.Application.Goals;
using Sureshot.Application.Learning;
using Sureshot.Application.Performance;
using Sureshot.Application.Common;
using Sureshot.Application.Platform;
using Sureshot.Application.Programme;
using Sureshot.Application.Users;
using Sureshot.Infrastructure.Persistence;
using Sureshot.Infrastructure.Security;

namespace Sureshot.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddSureshot(this IServiceCollection services, IConfiguration config)
    {
        var cs = config.GetConnectionString("Main")
                 ?? throw new InvalidOperationException("ConnectionStrings:Main is not configured. Set ConnectionStrings__Main.");
        services.AddDbContext<AppDbContext>(o => o.UseNpgsql(cs, npg => npg.MigrationsHistoryTable("__ef_migrations", "core").UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)).UseSnakeCaseNamingConvention());
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddDataProtection().SetApplicationName("sureshot-mdrt").PersistKeysToDbContext<AppDbContext>();

        services.AddOptions<JwtOptions>().Bind(config.GetSection(JwtOptions.Section));
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<IPasswordService, PasswordService>();
        services.AddSingleton<ITotpService, TotpService>();
        services.AddSingleton<ISecretProtector, SecretProtector>();
        services.AddSingleton<ITokenService, TokenService>();

        services.AddScoped<AuditService>();
        services.AddScoped<SettingsService>();
        services.AddScoped<AccessService>();
        services.AddScoped<OnboardingService>();
        services.AddScoped<AuthService>();
        services.AddScoped<ConsentService>();
        services.AddScoped<MeService>();
        services.AddScoped<UserAdminService>();
        services.AddScoped<ImportService>();
        services.AddScoped<AccessRequestService>();
        services.AddScoped<RoleService>();
        services.AddScoped<CohortService>();
        services.AddScoped<PlatformService>();
        services.AddScoped<EnrolmentLookup>();
        services.AddScoped<QuestionBankService>();
        services.AddScoped<AssessmentService>();
        services.AddScoped<AssessmentAdminService>();
        services.AddScoped<GoalService>();
        services.AddScoped<NotificationService>();
        services.AddScoped<DailyService>();
        services.AddScoped<ReminderJob>();
        services.AddScoped<Sureshot.Application.Engagement.LifecycleNotificationJob>();
        services.AddScoped<AcademyService>();
        services.AddScoped<MentorService>();
        services.AddScoped<CommunityService>();
        services.AddScoped<ContentService>();
        services.AddScoped<CoachService>();
        services.AddScoped<BusinessService>();
        services.AddScoped<CompetitionService>();
        services.AddScoped<NoticeService>();
        services.AddScoped<HomeService>();
        services.AddScoped<PerformanceScoreService>();
        services.AddScoped<Agent360Service>();
        services.AddScoped<ReportService>();
        services.AddSingleton<PrivacyGuard>();
        services.AddScoped<GroupService>();
        services.AddScoped<PolicyService>();
        services.AddScoped<CaseService>();
        services.AddScoped<RewardService>();
        services.AddScoped<AchievementService>();
        services.AddScoped<PointsService>();
        services.AddOptions<ChannelOptions>().Bind(config.GetSection(ChannelOptions.Section));
        services.AddHttpClient("channels", c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddSingleton<IChannelSender, FcmSender>();
        services.AddSingleton<WebPushSender>();
        services.AddSingleton<IChannelSender>(sp => sp.GetRequiredService<WebPushSender>());
        services.AddSingleton<IWebPushKeys>(sp => sp.GetRequiredService<WebPushSender>());
        services.AddSingleton<IChannelSender, WhatsAppSender>();
        services.AddSingleton<IChannelSender, SmtpEmailSender>();
        services.AddScoped<DeliveryService>();
        services.AddScoped<CampaignService>();
        services.AddScoped<PreferenceService>();
        services.AddOptions<FileStorageOptions>().Bind(config.GetSection(FileStorageOptions.Section));
        if (!string.IsNullOrWhiteSpace(config[$"{FileStorageOptions.Section}:S3Bucket"])) services.AddSingleton<IFileStore, S3FileStore>();
        else services.AddSingleton<IFileStore, LocalFileStore>();
        services.AddSingleton<IUrlSigner, UrlSigner>();
        services.AddScoped<FileService>();
        services.AddScoped<WebinarService>();
        services.AddScoped<IntelligenceService>();
        services.AddScoped<MentorEffectivenessService>();
        services.AddScoped<ExportService>();
        services.AddScoped<PrivacyService>();
        services.AddScoped<RolePlayService>();
        services.AddScoped<CoachFeedbackService>();
        services.AddScoped<RetentionJob>();
        services.AddScoped<VoiceReportService>();
        // Language model for role-play and voice extraction: Claude when a key is configured (Ai:ApiKey or ANTHROPIC_API_KEY), rules otherwise.
        services.AddOptions<AiOptions>().Bind(config.GetSection(AiOptions.Section))
            .PostConfigure(o => o.ApiKey = string.IsNullOrWhiteSpace(o.ApiKey) ? Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY") : o.ApiKey);
        if (!string.IsNullOrWhiteSpace(config[$"{AiOptions.Section}:ApiKey"]) || !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY")))
            services.AddSingleton<ILanguageModel, ClaudeLanguageModel>();
        else services.AddSingleton<ILanguageModel, NoLanguageModel>();
        services.AddSingleton<ISpeechTranscriber, NoSpeechTranscriber>();
        services.AddScoped<Seeder>();
        return services;
    }
}
