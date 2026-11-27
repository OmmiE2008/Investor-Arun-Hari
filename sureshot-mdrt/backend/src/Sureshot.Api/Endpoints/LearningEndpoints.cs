using Microsoft.AspNetCore.Mvc;
using Sureshot.Api.Infrastructure;
using Sureshot.Application.Auth;
using Sureshot.Application.Files;
using Sureshot.Application.Learning;
using Sureshot.Domain.Learning;

namespace Sureshot.Api.Endpoints;

/// <summary>Private files, webinars, academy extras, the query ticket desk, community extras and content distribution.</summary>
public static class LearningEndpoints
{
    private static RouteGroupBuilder Agent(IEndpointRouteBuilder app, string prefix, string tag, string feature) =>
        app.MapGroup(prefix).WithTags(tag).RequireStep(OnboardingStep.Complete).RequireFeature(feature);

    private static RouteGroupBuilder Admin(IEndpointRouteBuilder app, string prefix, string tag) =>
        app.MapGroup(prefix).WithTags(tag).RequireStep(OnboardingStep.Complete);

    public static void MapLearning(this IEndpointRouteBuilder app)
    {
        // Files: upload (multipart), a short-lived link, and the signed download itself.
        var f = app.MapGroup("/v1/files").WithTags("Files");
        f.MapPost("", async (IFormFile file, [FromQuery] string purpose, FileService svc, CancellationToken ct) =>
        {
            await using var s = file.OpenReadStream();
            return await svc.UploadAsync(s, file.FileName, file.ContentType, file.Length, purpose, ct);
        }).RequireStep(OnboardingStep.Complete).DisableAntiforgery().WithMetadata(new RequestSizeLimitAttribute(210L * 1024 * 1024));
        f.MapGet("/{id:guid}/link", (Guid id, FileService svc, CancellationToken ct) => svc.LinkAsync(id, ct)).RequireStep(OnboardingStep.Complete);
        f.MapDelete("/{id:guid}", async (Guid id, FileService svc, CancellationToken ct) => { await svc.DeleteOwnAsync(id, ct); return Results.NoContent(); })
            .RequireStep(OnboardingStep.Complete);
        // The signed token is the permission, so this works from a plain link (image tag, download button, share sheet).
        f.MapGet("/download/{token}", async (string token, FileService svc, CancellationToken ct) =>
        {
            var opened = await svc.OpenSignedAsync(token, ct);
            return opened is { } o ? Results.File(o.Content, o.File.ContentType, o.File.FileName, enableRangeProcessing: true) : Results.NotFound();
        }).AllowAnonymous();

        // Webinars
        var w = Agent(app, "/v1/webinars", "Webinars", "academy");
        w.MapGet("", (WebinarService svc, CancellationToken ct) => svc.UpcomingAsync(ct));
        w.MapGet("/history", (WebinarService svc, CancellationToken ct) => svc.HistoryAsync(ct));
        w.MapGet("/{id:guid}", (Guid id, WebinarService svc, CancellationToken ct) => svc.GetAsync(id, ct));
        w.MapPost("/{id:guid}/register", (Guid id, WebinarService svc, CancellationToken ct) => svc.RegisterAsync(id, ct));
        w.MapPost("/{id:guid}/unregister", async (Guid id, WebinarService svc, CancellationToken ct) => { await svc.CancelRegistrationAsync(id, ct); return Results.NoContent(); });
        w.MapPost("/{id:guid}/join", (Guid id, WebinarService svc, CancellationToken ct) => svc.JoinAsync(id, ct));
        w.MapPost("/{id:guid}/feedback", (Guid id, WebinarFeedbackRequest req, WebinarService svc, CancellationToken ct) => svc.FeedbackAsync(id, req, ct));
        var aw = Admin(app, "/v1/admin/webinars", "Admin webinars");
        aw.MapGet("", (DateTimeOffset? from, DateTimeOffset? to, WebinarService svc, CancellationToken ct) => svc.ListAsync(from, to, ct));
        aw.MapPost("", (SaveWebinarRequest req, WebinarService svc, CancellationToken ct) => svc.SaveAsync(null, req, ct));
        aw.MapPut("/{id:guid}", (Guid id, SaveWebinarRequest req, WebinarService svc, CancellationToken ct) => svc.SaveAsync(id, req, ct));
        aw.MapPost("/{id:guid}/cancel", async (Guid id, CancelWebinarRequest req, WebinarService svc, CancellationToken ct) => { await svc.CancelAsync(id, req, ct); return Results.NoContent(); });
        aw.MapGet("/{id:guid}/registrants", (Guid id, WebinarService svc, CancellationToken ct) => svc.RegistrantsAsync(id, ct));
        aw.MapPost("/{id:guid}/attendance", async (Guid id, AttendanceRequest req, WebinarService svc, CancellationToken ct) => new { changed = await svc.MarkAttendanceAsync(id, req, ct) });
        aw.MapPost("/{id:guid}/complete", (Guid id, WebinarService svc, CancellationToken ct) => svc.CompleteAsync(id, ct));
        aw.MapPost("/{id:guid}/recording", (Guid id, RecordingRequest req, WebinarService svc, CancellationToken ct) => svc.SetRecordingAsync(id, req, ct));

        // Academy extras
        var ac = Agent(app, "/v1/academy", "Academy", "academy");
        ac.MapGet("/categories", () => AcademyCategories.All);
        ac.MapPost("/courses/{id:guid}/feedback", async (Guid id, LearningFeedbackRequest req, AcademyService svc, CancellationToken ct) => { await svc.FeedbackAsync(id, req, ct); return Results.NoContent(); });
        var aac = Admin(app, "/v1/admin/academy", "Admin academy");
        aac.MapPost("/courses/{id:guid}/archive", async (Guid id, ArchiveRequest req, AcademyService svc, CancellationToken ct) => { await svc.ArchiveAsync(id, req, ct); return Results.NoContent(); });
        aac.MapGet("/courses/{id:guid}/feedback", (Guid id, AcademyService svc, CancellationToken ct) => svc.FeedbackListAsync(id, ct));

        // Query tickets
        var m = Agent(app, "/v1/mentor", "Mentorship", "mentorship");
        m.MapGet("/categories", () => QueryCategories.All);
        m.MapGet("/queries/{id:guid}", (Guid id, MentorService svc, CancellationToken ct) => svc.GetAsync(id, ct));
        m.MapPost("/queries/{id:guid}/feedback", (Guid id, QueryFeedbackRequest req, MentorService svc, CancellationToken ct) => svc.FeedbackAsync(id, req, ct));
        var am = Admin(app, "/v1/admin/mentor", "Admin mentorship");
        am.MapPost("/queries/{id:guid}/assign", (Guid id, AssignRequest req, MentorService svc, CancellationToken ct) => svc.AssignAsync(id, req, ct));
        am.MapPost("/queries/{id:guid}/priority", (Guid id, PriorityRequest req, MentorService svc, CancellationToken ct) => svc.SetPriorityAsync(id, req, ct));
        am.MapGet("/mentors", (MentorService svc, CancellationToken ct) => svc.MentorProfilesAsync(ct));
        am.MapPut("/mentors/{userId:guid}", async (Guid userId, SaveMentorProfileRequest req, MentorService svc, CancellationToken ct) => { await svc.SaveMentorProfileAsync(userId, req, ct); return Results.NoContent(); });

        // Community extras
        var c = Agent(app, "/v1/community", "Community", "community");
        c.MapGet("/privacy-notice", () => new { text = CommunityService.PrivacyNotice });
        c.MapGet("/posts/{id:guid}", (Guid id, CommunityService svc, CancellationToken ct) => svc.GetAsync(id, ct));
        c.MapPut("/posts/{id:guid}", (Guid id, EditPostRequest req, CommunityService svc, CancellationToken ct) => svc.EditAsync(id, req, ct));
        c.MapPost("/posts/{id:guid}/react", (Guid id, ReactRequest req, CommunityService svc, CancellationToken ct) => svc.ReactAsync(id, req, ct));
        c.MapGet("/posts/{id:guid}/comments", (Guid id, CommunityService svc, CancellationToken ct) => svc.CommentsAsync(id, ct));
        c.MapPost("/posts/{id:guid}/comments", (Guid id, NewCommentRequest req, CommunityService svc, CancellationToken ct) => svc.CommentAsync(id, req, ct));
        c.MapDelete("/comments/{id:guid}", async (Guid id, CommunityService svc, CancellationToken ct) => { await svc.DeleteCommentAsync(id, ct); return Results.NoContent(); });
        c.MapPost("/posts/{id:guid}/report", async (Guid id, ReportRequest req, CommunityService svc, CancellationToken ct) => { await svc.ReportAsync(id, null, req, ct); return Results.NoContent(); });
        c.MapPost("/comments/{id:guid}/report", async (Guid id, ReportRequest req, CommunityService svc, CancellationToken ct) => { await svc.ReportAsync(null, id, req, ct); return Results.NoContent(); });
        var acm = Admin(app, "/v1/admin/community", "Admin community");
        acm.MapPost("/posts/{id:guid}/feature", (Guid id, FeatureRequest req, CommunityService svc, CancellationToken ct) => svc.FeatureAsync(id, req, ct));
        acm.MapPost("/posts/{id:guid}/archive", (Guid id, ModerateRequest req, CommunityService svc, CancellationToken ct) => svc.ArchiveAsync(id, req, ct));
        acm.MapGet("/reports", (CommunityService svc, CancellationToken ct) => svc.ReportsAsync(ct));
        acm.MapPost("/reports/{id:guid}/resolve", async (Guid id, ResolveReportRequest req, CommunityService svc, CancellationToken ct) => { await svc.ResolveReportAsync(id, req, ct); return Results.NoContent(); });
        acm.MapDelete("/comments/{id:guid}", async (Guid id, CommunityService svc, CancellationToken ct) => { await svc.DeleteCommentAsync(id, ct); return Results.NoContent(); });

        // Content distribution
        var cl = Agent(app, "/v1/library", "Library", "content_library");
        cl.MapGet("/categories", () => ContentCategories.All);
        cl.MapPost("/{id:guid}/use", (Guid id, ContentUse req, ContentService svc, CancellationToken ct) => svc.UseAsync(id, req, ct));
        var acl = Admin(app, "/v1/admin/library", "Admin library");
        acl.MapPost("/{id:guid}/approve", (Guid id, ContentService svc, CancellationToken ct) => svc.ApproveAsync(id, ct));
        acl.MapPost("/{id:guid}/withdraw", (Guid id, WithdrawRequest req, ContentService svc, CancellationToken ct) => svc.WithdrawAsync(id, req, ct));
    }
}
