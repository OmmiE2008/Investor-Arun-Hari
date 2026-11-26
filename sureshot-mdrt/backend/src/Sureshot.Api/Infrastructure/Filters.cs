using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Application.Platform;

namespace Sureshot.Api.Infrastructure;

public static class FilterExtensions
{
    /// <summary>
    /// Blocks the endpoint until the caller has finished onboarding up to <paramref name="minimum"/>.
    /// Calling a later step's API directly returns 403 with the step the user must do next.
    /// </summary>
    public static TBuilder RequireStep<TBuilder>(this TBuilder builder, OnboardingStep minimum) where TBuilder : IEndpointConventionBuilder
    {
        builder.RequireAuthorization();
        builder.AddEndpointFilter(async (ctx, next) =>
        {
            var sp = ctx.HttpContext.RequestServices;
            var current = (HttpCurrentUser)sp.GetRequiredService<ICurrentUser>();
            var db = sp.GetRequiredService<IAppDbContext>();
            var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == ((ICurrentUser)current).RequireUserId());
            var step = await sp.GetRequiredService<OnboardingService>().GetNextStepAsync(user);
            if (step < minimum)
                throw new AppException(403, "onboarding.incomplete", "Finish the earlier onboarding step first.", new { nextStep = AuthService.ToWire(step) });
            if (minimum == OnboardingStep.Complete && !current.MfaVerified && await sp.GetRequiredService<AccessService>().RequiresMfaAsync(user.Id))
                throw new AppException(403, "mfa.session_not_verified", "Sign in again with your authenticator code.");
            return await next(ctx);
        });
        return builder;
    }

    /// <summary>The endpoint answers 404 while its module switch is off.</summary>
    public static TBuilder RequireFeature<TBuilder>(this TBuilder builder, string key) where TBuilder : IEndpointConventionBuilder
    {
        builder.AddEndpointFilter(async (ctx, next) =>
        {
            var flags = ctx.HttpContext.RequestServices.GetRequiredService<PlatformService>();
            if (!await flags.IsEnabledAsync(key)) throw new AppException(404, "feature.disabled", "This feature is not available yet.");
            return await next(ctx);
        });
        return builder;
    }
}
