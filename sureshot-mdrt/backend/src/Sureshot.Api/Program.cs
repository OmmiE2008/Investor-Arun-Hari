using System.IdentityModel.Tokens.Jwt;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using System.Net;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Sureshot.Api.Endpoints;
using Sureshot.Api.Infrastructure;
using Sureshot.Application.Common;
using Sureshot.Domain.Identity;
using Sureshot.Infrastructure;
using Sureshot.Infrastructure.Persistence;
using Sureshot.Infrastructure.Security;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

builder.Services.AddSureshot(config);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<HttpCurrentUser>();
builder.Services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<HttpCurrentUser>());
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
if (config.GetValue("Workers:Enabled", true)) { builder.Services.AddHostedService<ReminderWorker>(); builder.Services.AddHostedService<DeliveryWorker>(); }
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>>((o, jwt) =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = TokenService.ValidationParameters(jwt.Value);
        o.Events = new JwtBearerEvents
        {
            // Every request re-checks the account so suspension, password resets and role changes take effect at once.
            OnTokenValidated = async ctx =>
            {
                var p = ctx.Principal!;
                if (p.FindFirst(SureshotClaims.Purpose)?.Value != "access") { ctx.Fail("wrong token purpose"); return; }
                var db = ctx.HttpContext.RequestServices.GetRequiredService<IAppDbContext>();
                var id = Guid.Parse(p.FindFirst(JwtRegisteredClaimNames.Sub)!.Value);
                var sid = Guid.Parse(p.FindFirst(SureshotClaims.Session)!.Value);
                var user = await db.Users.AsNoTracking().Where(u => u.Id == id).Select(u => new { u.Status, u.SecurityStamp }).FirstOrDefaultAsync();
                if (user is null || user.Status is UserStatus.Suspended or UserStatus.Deactivated ||
                    user.SecurityStamp.ToString() != p.FindFirst(SureshotClaims.SecurityStamp)?.Value)
                { ctx.Fail("session no longer valid"); return; }
                if (!await db.RefreshTokens.AnyAsync(t => t.FamilyId == sid && t.RevokedAt == null))
                    ctx.Fail("session ended");
            },
        };
    });
builder.Services.AddAuthorization();

// The web app reaches the API through its own server, so every request arrives from that server's address.
// Trust its X-Forwarded-For (loopback by default, more via Proxy:KnownProxies) so limits apply per real client.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    foreach (var ip in config.GetSection("Proxy:KnownProxies").Get<string[]>() ?? [])
        if (IPAddress.TryParse(ip, out var addr)) o.KnownProxies.Add(addr);
});

var rateLimitsOn = config.GetValue("RateLimits:Enabled", true);
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("login", ctx => !rateLimitsOn ? RateLimitPartition.GetNoLimiter("off") :
        RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
    // Refresh needs a valid secret token, so it gets a looser limit than password sign-in.
    o.AddPolicy("refresh", ctx => !rateLimitsOn ? RateLimitPartition.GetNoLimiter("off") :
        RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1) }));
    o.AddPolicy("public-form", ctx => !rateLimitsOn ? RateLimitPartition.GetNoLimiter("off") :
        RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(10) }));
});

var origins = config.GetSection("Cors:Origins").Get<string[]>() ?? Array.Empty<string>();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();
app.UseForwardedHeaders();
app.UseCorrelationId();

app.UseExceptionHandler(e => e.Run(async ctx =>
{
    var ex = ctx.Features.Get<IExceptionHandlerFeature>()?.Error;
    if (ex is BadHttpRequestException bad)
    {
        ctx.Response.StatusCode = 400;
        await ctx.Response.WriteAsJsonAsync(new { status = 400, code = "request.invalid", message = "The request could not be read." });
        return;
    }
    if (ex is AppException app)
    {
        ctx.Response.StatusCode = app.Status;
        await ctx.Response.WriteAsJsonAsync(new { status = app.Status, code = app.Code, message = app.Message, details = app.Details });
        return;
    }
    if (ex is DbUpdateException { InnerException: Npgsql.PostgresException { SqlState: "23505" } })
    {
        ctx.Response.StatusCode = 409;
        await ctx.Response.WriteAsJsonAsync(new { status = 409, code = "conflict.duplicate", message = "This change conflicts with an existing record." });
        return;
    }
    ctx.RequestServices.GetRequiredService<ILogger<Program>>().LogError(ex, "Unhandled error {RequestId}", ctx.TraceIdentifier);
    ctx.Response.StatusCode = 500;
    await ctx.Response.WriteAsJsonAsync(new { status = 500, code = "server.error", message = "Something went wrong. Please try again.", requestId = ctx.TraceIdentifier });
}));

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
if (app.Environment.IsDevelopment()) app.MapOpenApi();

app.MapPublic();
app.MapAuth();
app.MapAdmin();
app.MapAssessmentAndGoals();
app.MapProgramme();
app.MapGovernance();
app.MapEngagement();
app.MapLearning();
app.MapIntelligence();
app.MapPractice();

if (config.GetValue("Database:MigrateOnStartup", false))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<Seeder>().SeedAsync();
}

app.Run();

public partial class Program;
