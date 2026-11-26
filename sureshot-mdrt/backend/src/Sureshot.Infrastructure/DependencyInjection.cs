using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Sureshot.Application.Assessment;
using Sureshot.Application.Auth;
using Sureshot.Application.Goals;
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
        services.AddScoped<Seeder>();
        return services;
    }
}
