using Sureshot.Application.Platform;

namespace Sureshot.Api.Endpoints;

public static class PublicEndpoints
{
    public static void MapPublic(this IEndpointRouteBuilder app)
    {
        app.MapGet("/v1/languages", (PlatformService svc, CancellationToken ct) => svc.EnabledLanguagesAsync(ct)).WithTags("Languages");
        app.MapGet("/v1/i18n/{locale}", async (string locale, PlatformService svc, CancellationToken ct) =>
        {
            var (strings, fallback) = await svc.GetBundleAsync(locale, ct);
            return Results.Ok(new { locale, strings, fallbackKeys = fallback });
        }).WithTags("Languages");
        app.MapGet("/health", () => Results.Ok(new { status = "ok" })).WithTags("Health");
    }
}
