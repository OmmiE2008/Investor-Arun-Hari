using Sureshot.Api.Infrastructure;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Application.Daily;
using Sureshot.Application.Governance;
using Sureshot.Application.Learning;
using Sureshot.Application.Platform;
using Sureshot.Application.Performance;
using Sureshot.Application.Programme;
using Sureshot.Domain.Daily;
using Sureshot.Domain.Learning;
using Sureshot.Domain.Performance;

namespace Sureshot.Api.Endpoints;

public record QuizAnswers(List<int>? Answers);
public record CalendarQuery(DateOnly From, DateOnly To);

/// <summary>Sprints 3 to 5: daily execution, learning, community and performance. Each group is behind its module switch.</summary>
public static class ProgrammeEndpoints
{
    private static RouteGroupBuilder Agent(IEndpointRouteBuilder app, string prefix, string tag, string feature) =>
        app.MapGroup(prefix).WithTags(tag).RequireStep(OnboardingStep.Complete).RequireFeature(feature);

    private static RouteGroupBuilder Admin(IEndpointRouteBuilder app, string prefix, string tag) =>
        app.MapGroup(prefix).WithTags(tag).RequireStep(OnboardingStep.Complete);

    public static void MapProgramme(this IEndpointRouteBuilder app)
    {
        // Home: one call for the agent's whole day
        app.MapGet("/v1/today", (HomeService svc, CancellationToken ct) => svc.TodayAsync(ct)).WithTags("Home").RequireStep(OnboardingStep.Complete);

        // Notifications
        var n = Admin(app, "/v1/notifications", "Notifications");
        n.MapGet("", (NotificationService svc, CancellationToken ct) => svc.ListMineAsync(ct));
        n.MapPost("/read", async (Guid? id, NotificationService svc, CancellationToken ct) => { await svc.MarkReadAsync(id, ct); return Results.NoContent(); });
        app.MapPost("/v1/admin/notifications/broadcast", async (BroadcastRequest req, NotificationService svc, CancellationToken ct) => new { recipients = await svc.BroadcastAsync(req, ct) })
            .WithTags("Notifications").RequireStep(OnboardingStep.Complete);

        // Daily execution
        var d = Agent(app, "/v1/daily", "Daily", "daily_execution");
        d.MapPut("/report", async (SaveReportRequest req, DailyService svc, PlatformService flags, ICurrentUser me, IServiceScopeFactory scopes, ILogger<PointsService> log, CancellationToken ct) =>
        {
            var saved = await svc.SaveReportAsync(req, ct);
            if (!await flags.IsEnabledAsync("points")) return saved;
            // The report is already saved. If the points cannot be worked out now, the background job adds them within minutes.
            try
            {
                using var scope = scopes.CreateScope();
                var a = await scope.ServiceProvider.GetRequiredService<PointsService>().AwardAfterReportAsync(me.RequireUserId(), ct);
                return saved with { Award = new ReportAward(a.Points, a.Badges, a.NewLevel) };
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogWarning(ex, "Points after a report failed; the background job will add them.");
                return saved;
            }
        });
        d.MapGet("/reports", (int? days, DailyService svc, CancellationToken ct) => svc.MyReportsAsync(days ?? 30, ct));
        d.MapGet("/calendar", (DateOnly from, DateOnly to, DailyService svc, CancellationToken ct) => svc.MyCalendarAsync(from, to, ct));
        d.MapPost("/events/{id:guid}/attend", async (Guid id, DailyService svc, CancellationToken ct) => new { joinUrl = await svc.AttendAsync(id, ct) });
        d.MapGet("/tasks", (DateOnly? date, DailyService svc, CancellationToken ct) => svc.MyTasksAsync(date, ct));
        d.MapPut("/tasks", (SaveTasksRequest req, DailyService svc, CancellationToken ct) => svc.SaveTasksAsync(req, ct));
        d.MapGet("/discipline", async (DailyService svc, EnrolmentLookup en, ICurrentUser me, CancellationToken ct) => await svc.DisciplineAsync(await en.RequireActiveAsync(me.RequireUserId(), ct), ct));
        d.MapGet("/corrections", (DailyService svc, CancellationToken ct) => svc.MyCorrectionsAsync(ct));
        d.MapPost("/corrections", (CorrectionInput req, DailyService svc, CancellationToken ct) => svc.RequestCorrectionAsync(req, ct));
        var leave = Agent(app, "/v1/leave", "Leave", "leave");
        leave.MapGet("", (DailyService svc, CancellationToken ct) => svc.MyLeaveAsync(ct));
        leave.MapGet("/balance", (DailyService svc, CancellationToken ct) => svc.MyLeaveBalanceAsync(ct));
        leave.MapPost("", (LeaveInput req, DailyService svc, CancellationToken ct) => svc.RequestLeaveAsync(req, ct));
        leave.MapPost("/{id:guid}/cancel", async (Guid id, DailyService svc, CancellationToken ct) => { await svc.CancelLeaveAsync(id, ct); return Results.NoContent(); });

        var ad = Admin(app, "/v1/admin/daily", "Admin daily");
        ad.MapGet("/compliance", (Guid? cohortId, DailyService svc, CancellationToken ct) => svc.ComplianceAsync(cohortId, ct));
        ad.MapGet("/events", (Guid? cohortId, DateOnly from, DateOnly to, DailyService svc, CancellationToken ct) => svc.ListEventsAsync(cohortId, from, to, ct));
        ad.MapPost("/events", (SaveEventRequest req, DailyService svc, CancellationToken ct) => svc.SaveEventAsync(null, req, ct));
        ad.MapPut("/events/{id:guid}", (Guid id, SaveEventRequest req, DailyService svc, CancellationToken ct) => svc.SaveEventAsync(id, req, ct));
        ad.MapDelete("/events/{id:guid}", async (Guid id, DailyService svc, CancellationToken ct) => { await svc.DeleteEventAsync(id, ct); return Results.NoContent(); });
        ad.MapGet("/leave", (LeaveStatus? status, DailyService svc, CancellationToken ct) => svc.ListLeaveAsync(status, ct));
        ad.MapPost("/leave/{id:guid}/approve", (Guid id, DecisionRequest req, DailyService svc, CancellationToken ct) => svc.DecideLeaveAsync(id, true, req.Note, ct));
        ad.MapPost("/leave/{id:guid}/reject", (Guid id, DecisionRequest req, DailyService svc, CancellationToken ct) => svc.DecideLeaveAsync(id, false, req.Note, ct));
        ad.MapPost("/leave/emergency", (EmergencyLeaveRequest req, DailyService svc, CancellationToken ct) => svc.EmergencyLeaveAsync(req, ct));
        ad.MapGet("/tasks", (Guid? cohortId, DailyService svc, CancellationToken ct) => svc.ListTaskDefinitionsAsync(cohortId, ct));
        ad.MapPost("/tasks", (SaveTaskDefinitionRequest req, DailyService svc, CancellationToken ct) => svc.SaveTaskDefinitionAsync(null, req, ct));
        ad.MapPut("/tasks/{id:guid}", (Guid id, SaveTaskDefinitionRequest req, DailyService svc, CancellationToken ct) => svc.SaveTaskDefinitionAsync(id, req, ct));
        ad.MapGet("/corrections", (CorrectionStatus? status, DailyService svc, CancellationToken ct) => svc.ListCorrectionsAsync(status, ct));
        ad.MapPost("/corrections/{id:guid}/approve", (Guid id, DecisionRequest req, DailyService svc, CancellationToken ct) => svc.DecideCorrectionAsync(id, true, req.Note, ct));
        ad.MapPost("/corrections/{id:guid}/reject", (Guid id, DecisionRequest req, DailyService svc, CancellationToken ct) => svc.DecideCorrectionAsync(id, false, req.Note, ct));

        // Academy
        var ac = Agent(app, "/v1/academy", "Academy", "academy");
        ac.MapGet("/courses", (string? category, string? language, string? search, AcademyService svc, CancellationToken ct) => svc.ListForMeAsync(category, language, search, ct));
        ac.MapGet("/courses/{id:guid}", (Guid id, AcademyService svc, CancellationToken ct) => svc.CourseAsync(id, ct));
        ac.MapGet("/lessons/{id:guid}", (Guid id, AcademyService svc, CancellationToken ct) => svc.LessonAsync(id, ct));
        ac.MapPost("/lessons/{id:guid}/complete", (Guid id, QuizAnswers req, AcademyService svc, CancellationToken ct) => svc.CompleteAsync(id, req.Answers, ct));
        var aac = Admin(app, "/v1/admin/academy", "Admin academy");
        aac.MapGet("/courses", (AcademyService svc, CancellationToken ct) => svc.AdminListAsync(ct));
        aac.MapPost("/courses", async (SaveCourseRequest req, AcademyService svc, CancellationToken ct) => new { id = await svc.SaveCourseAsync(null, req, ct) });
        aac.MapPut("/courses/{id:guid}", async (Guid id, SaveCourseRequest req, AcademyService svc, CancellationToken ct) => new { id = await svc.SaveCourseAsync(id, req, ct) });
        aac.MapGet("/courses/{id:guid}/lessons", (Guid id, AcademyService svc, CancellationToken ct) => svc.AdminLessonsAsync(id, ct));
        aac.MapPost("/courses/{id:guid}/lessons", async (Guid id, SaveLessonRequest req, AcademyService svc, CancellationToken ct) => new { id = await svc.SaveLessonAsync(id, null, req, ct) });
        aac.MapPut("/courses/{id:guid}/lessons/{lid:guid}", async (Guid id, Guid lid, SaveLessonRequest req, AcademyService svc, CancellationToken ct) => new { id = await svc.SaveLessonAsync(id, lid, req, ct) });
        aac.MapDelete("/courses/{id:guid}/lessons/{lid:guid}", async (Guid id, Guid lid, AcademyService svc, CancellationToken ct) => { await svc.DeleteLessonAsync(id, lid, ct); return Results.NoContent(); });

        // Mentorship
        var m = Agent(app, "/v1/mentor", "Mentorship", "mentorship");
        m.MapGet("/queries", (MentorService svc, CancellationToken ct) => svc.MineAsync(ct));
        m.MapPost("/queries", (NewQueryRequest req, MentorService svc, CancellationToken ct) => svc.AskAsync(req, ct));
        m.MapPost("/queries/{id:guid}/reply", (Guid id, ReplyRequest req, MentorService svc, CancellationToken ct) => svc.ReplyAsync(id, req, ct));
        m.MapGet("/slots", (MentorService svc, CancellationToken ct) => svc.OpenSlotsForMeAsync(ct));
        m.MapPost("/slots/{id:guid}/book", (Guid id, BookRequest req, MentorService svc, CancellationToken ct) => svc.BookAsync(id, req.Topic, ct));
        m.MapPost("/slots/{id:guid}/cancel", async (Guid id, MentorService svc, CancellationToken ct) => { await svc.CancelBookingAsync(id, ct); return Results.NoContent(); });
        var am = Admin(app, "/v1/admin/mentor", "Admin mentorship");
        am.MapGet("/queries", (QueryStatus? status, string? category, Guid? assignedTo, bool? overdue, MentorService svc, CancellationToken ct) => svc.InboxAsync(status, category, assignedTo, overdue ?? false, ct));
        am.MapGet("/queries/{id:guid}", (Guid id, MentorService svc, CancellationToken ct) => svc.GetAsync(id, ct));
        am.MapPost("/queries/{id:guid}/reply", (Guid id, ReplyRequest req, MentorService svc, CancellationToken ct) => svc.ReplyAsync(id, req, ct));
        am.MapGet("/slots", (MentorService svc, CancellationToken ct) => svc.MySlotsAsMentorAsync(ct));
        am.MapPost("/slots", async (NewSlotsRequest req, MentorService svc, CancellationToken ct) => new { added = await svc.AddSlotsAsync(req, ct) });

        // Community
        var c = Agent(app, "/v1/community", "Community", "community");
        c.MapGet("/posts", (PostKind? kind, Guid? groupId, string? locale, CommunityService svc, CancellationToken ct) => svc.FeedAsync(kind, groupId, locale, ct));
        c.MapPost("/posts", (NewPostRequest req, CommunityService svc, CancellationToken ct) => svc.CreateAsync(req, ct));
        c.MapPost("/posts/{id:guid}/cheer", async (Guid id, CommunityService svc, CancellationToken ct) => new { cheers = await svc.CheerAsync(id, ct) });
        c.MapDelete("/posts/{id:guid}", async (Guid id, CommunityService svc, CancellationToken ct) => { await svc.DeleteOwnAsync(id, ct); return Results.NoContent(); });
        var acm = Admin(app, "/v1/admin/community", "Admin community");
        acm.MapGet("/posts", (PostStatus? status, CommunityService svc, CancellationToken ct) => svc.QueueAsync(status, ct));
        acm.MapPost("/posts/{id:guid}/moderate", (Guid id, ModerateRequest req, CommunityService svc, CancellationToken ct) => svc.ModerateAsync(id, req, ct));

        // Content library and coach
        var cl = Agent(app, "/v1/library", "Library", "content_library");
        cl.MapGet("", (string? search, string? tag, string? category, string? locale, ContentService svc, CancellationToken ct) => svc.ListAsync(search, tag, category, locale, false, ct));
        app.MapPost("/v1/coach/ask", (AskCoachRequest req, CoachService svc, CancellationToken ct) => svc.AskAsync(req.Question, ct))
            .WithTags("Coach").RequireStep(OnboardingStep.Complete).RequireFeature("ai_coach");
        var acl = Admin(app, "/v1/admin/library", "Admin library");
        acl.MapGet("", (string? search, string? tag, string? category, string? locale, ContentService svc, CancellationToken ct) => svc.ListAsync(search, tag, category, locale, true, ct));
        acl.MapPost("", (SaveContentRequest req, ContentService svc, CancellationToken ct) => svc.SaveAsync(null, req, ct));
        acl.MapPut("/{id:guid}", (Guid id, SaveContentRequest req, ContentService svc, CancellationToken ct) => svc.SaveAsync(id, req, ct));
        acl.MapDelete("/{id:guid}", async (Guid id, ContentService svc, CancellationToken ct) => { await svc.DeleteAsync(id, ct); return Results.NoContent(); });

        // Business and MDRT progress
        var b = Agent(app, "/v1/business", "Business", "business_verification");
        b.MapGet("", (BusinessService svc, CancellationToken ct) => svc.MineAsync(ct));
        b.MapPost("", (ReportBusinessRequest req, BusinessService svc, CancellationToken ct) => svc.ReportAsync(req, ct));
        var ab = Admin(app, "/v1/admin/business", "Admin business");
        ab.MapGet("", (VerificationStatus? status, BusinessService svc, CancellationToken ct) => svc.QueueAsync(status, ct));
        ab.MapPost("/{id:guid}/verify", (Guid id, VerifyRequest req, BusinessService svc, CancellationToken ct) => svc.VerifyAsync(id, req, ct));

        // Competitions
        var co = Agent(app, "/v1/competitions", "Competitions", "competitions");
        co.MapGet("", (CompetitionService svc, CancellationToken ct) => svc.ListForMeAsync(ct));
        co.MapGet("/{id:guid}/leaderboard", (Guid id, CompetitionService svc, CancellationToken ct) => svc.LeaderboardAsync(id, false, ct));
        var aco = Admin(app, "/v1/admin/competitions", "Admin competitions");
        aco.MapGet("", (CompetitionService svc, CancellationToken ct) => svc.AdminListAsync(ct));
        aco.MapPost("", (SaveCompetitionRequest req, CompetitionService svc, CancellationToken ct) => svc.SaveAsync(null, req, ct));
        aco.MapPut("/{id:guid}", (Guid id, SaveCompetitionRequest req, CompetitionService svc, CancellationToken ct) => svc.SaveAsync(id, req, ct));
        aco.MapGet("/{id:guid}/leaderboard", (Guid id, CompetitionService svc, CancellationToken ct) => svc.LeaderboardAsync(id, true, ct));

        // Accountability
        var no = Agent(app, "/v1/notices", "Notices", "accountability");
        no.MapGet("", (NoticeService svc, CancellationToken ct) => svc.MineAsync(ct));
        no.MapPost("/{id:guid}/acknowledge", (Guid id, NoticeService svc, CancellationToken ct) => svc.RespondAsync(id, null, ct));
        no.MapPost("/{id:guid}/appeal", (Guid id, AppealRequest req, NoticeService svc, CancellationToken ct) => svc.RespondAsync(id, req.Text ?? "", ct));
        var ano = Admin(app, "/v1/admin/notices", "Admin notices");
        ano.MapGet("", (NoticeStatus? status, NoticeService svc, CancellationToken ct) => svc.ListAsync(status, ct));
        ano.MapPost("", (IssueNoticeRequest req, NoticeService svc, CancellationToken ct) => svc.IssueAsync(req, ct));
        ano.MapPost("/{id:guid}/decide", (Guid id, DecideAppealRequest req, NoticeService svc, CancellationToken ct) => svc.DecideAsync(id, req, ct));

        // Agent 360 and reports
        app.MapGet("/v1/admin/agents/{id:guid}/360", (Guid id, Agent360Service svc, CancellationToken ct) => svc.GetAsync(id, ct))
            .WithTags("Admin reports").RequireStep(OnboardingStep.Complete);
        var r = Admin(app, "/v1/admin/reports", "Admin reports");
        r.MapGet("/summary", (Guid? cohortId, ReportService svc, CancellationToken ct) => svc.SummaryAsync(cohortId, ct));
        r.MapGet("/agents", (Guid? cohortId, ReportService svc, CancellationToken ct) => svc.AgentsAsync(cohortId, ct));
        r.MapGet("/agents.csv", async (Guid? cohortId, ExportService svc, CancellationToken ct) =>
        {
            var file = await svc.ExportAsync("agents", "csv", cohortId, null, null, ct);
            return Results.File(file.Content, file.ContentType, $"sureshot-agents-{DateTime.UtcNow:yyyyMMdd}.csv");
        });
    }
}
