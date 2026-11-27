using System.Text.RegularExpressions;

namespace Sureshot.Api.Infrastructure;

/// <summary>
/// Gives every request an ID: the caller's X-Request-Id when it is a safe short token, otherwise a new one.
/// It is echoed in the response header, added to every log line for the request, and shown in error replies,
/// so a support ticket can be matched to the server logs.
/// </summary>
public static partial class CorrelationId
{
    public const string Header = "X-Request-Id";

    [GeneratedRegex("^[A-Za-z0-9._-]{8,64}$")]
    private static partial Regex Safe();

    public static IApplicationBuilder UseCorrelationId(this IApplicationBuilder app) => app.Use(async (ctx, next) =>
    {
        var incoming = ctx.Request.Headers[Header].ToString();
        var id = Safe().IsMatch(incoming) ? incoming : Guid.NewGuid().ToString("N");
        ctx.TraceIdentifier = id;
        ctx.Response.OnStarting(() => { ctx.Response.Headers[Header] = id; return Task.CompletedTask; });
        var log = ctx.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Sureshot.Request");
        using (log.BeginScope(new Dictionary<string, object> { ["RequestId"] = id }))
            await next();
    });
}
