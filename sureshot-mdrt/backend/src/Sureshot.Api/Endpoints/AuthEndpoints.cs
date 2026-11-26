using Sureshot.Api.Infrastructure;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Application.Users;

namespace Sureshot.Api.Endpoints;

public record RefreshRequest(string RefreshToken);
public record MfaVerifyRequest(string MfaToken, string Code, string? DeviceName);
public record CodeRequest(string Code);
public record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public record LanguageRequest(string Locale);

public static class AuthEndpoints
{
    public static void MapAuth(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/v1/auth").WithTags("Auth");

        auth.MapPost("/login", (LoginRequest req, AuthService svc, CancellationToken ct) => svc.LoginAsync(req, ct))
            .RequireRateLimiting("login");
        auth.MapPost("/mfa/verify", (MfaVerifyRequest req, AuthService svc, CancellationToken ct) => svc.VerifyMfaAsync(req.MfaToken, req.Code, req.DeviceName, ct))
            .RequireRateLimiting("login");
        auth.MapPost("/refresh", (RefreshRequest req, AuthService svc, CancellationToken ct) => svc.RefreshAsync(req.RefreshToken, ct))
            .RequireRateLimiting("refresh");
        auth.MapPost("/logout", async (RefreshRequest req, AuthService svc, CancellationToken ct) =>
        {
            await svc.LogoutAsync(req.RefreshToken, ct);
            return Results.NoContent();
        });

        auth.MapPost("/password/change", (ChangePasswordRequest req, AuthService svc, ICurrentUser cu, CancellationToken ct) =>
        {
            var c = (HttpCurrentUser)cu;
            return svc.ChangePasswordAsync(req.CurrentPassword, req.NewPassword, c.SessionId, c.MfaVerified, ct);
        }).RequireAuthorization();

        auth.MapPost("/mfa/setup", (AuthService svc, CancellationToken ct) => svc.BeginMfaSetupAsync(ct))
            .RequireStep(OnboardingStep.MfaSetup);
        auth.MapPost("/mfa/enable", (CodeRequest req, AuthService svc, ICurrentUser cu, CancellationToken ct) =>
            svc.EnableMfaAsync(req.Code, ((HttpCurrentUser)cu).SessionId, ct)).RequireStep(OnboardingStep.MfaSetup);

        var me = app.MapGroup("/v1/me").WithTags("Me");
        me.MapGet("", (MeService svc, CancellationToken ct) => svc.GetAsync(ct)).RequireAuthorization();
        me.MapPut("/language", async (LanguageRequest req, MeService svc, CancellationToken ct) =>
        {
            await svc.SetLanguageAsync(req.Locale, ct);
            return Results.NoContent();
        }).RequireAuthorization();
        me.MapPatch("/profile", (UpdateProfileRequest req, MeService svc, CancellationToken ct) => svc.UpdateProfileAsync(req, ct))
            .RequireStep(OnboardingStep.Profile);

        var consents = app.MapGroup("/v1/consents").WithTags("Consent");
        consents.MapGet("/current", (string? locale, ConsentService svc, ICurrentUser cu, IAppDbContext db, CancellationToken ct) =>
            svc.GetCurrentAsync(locale ?? "en", ct)).RequireStep(OnboardingStep.Consent);
        consents.MapPost("", async (List<ConsentDecision> decisions, ConsentService svc, CancellationToken ct) =>
        {
            await svc.RecordAsync(decisions, ct);
            return Results.NoContent();
        }).RequireStep(OnboardingStep.Consent);

        app.MapPost("/v1/access-requests", async (SubmitAccessRequest req, AccessRequestService svc, CancellationToken ct) =>
        {
            await svc.SubmitAsync(req, ct);
            return Results.Accepted();
        }).WithTags("Access requests").RequireRateLimiting("public-form").RequireFeature("access_requests");
    }
}
