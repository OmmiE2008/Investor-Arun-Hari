using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sureshot.Application.Learning;
using Sureshot.Domain.Learning;

namespace Sureshot.Tests;

[Collection("api")]
public class LearningDeskTests(TestApp app)
{
    private static MultipartFormDataContent Upload(string name, string type, string text)
    {
        var form = new MultipartFormDataContent();
        var part = new ByteArrayContent(Encoding.UTF8.GetBytes(text));
        part.Headers.ContentType = new MediaTypeHeaderValue(type);
        form.Add(part, "file", name);
        return form;
    }

    [Fact]
    public async Task Files_are_private_and_served_only_through_short_lived_links()
    {
        var (cohortId, agent, _) = await app.RunningCohortAgentAsync(2);
        var (other, _) = await app.OnboardedAgentAsync(cohortId);

        Assert.Equal(HttpStatusCode.BadRequest, (await agent.Client.PostAsync("/v1/files?purpose=query", Upload("run.exe", "application/x-msdownload", "MZ"))).StatusCode);
        // Agents cannot upload library material.
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.Client.PostAsync("/v1/files?purpose=content", Upload("a.pdf", "application/pdf", "%PDF-1.4"))).StatusCode);

        var f = await Session.ReadAsync(await agent.Client.PostAsync("/v1/files?purpose=query", Upload("note.pdf", "application/pdf", "%PDF-1.4 hello")), HttpStatusCode.OK);
        var id = f["id"]!.GetValue<string>();
        Assert.Equal(14, f["size"]!.GetValue<long>());

        var link = await agent.GetJsonAsync($"/v1/files/{id}/link");
        var url = link["url"]!.GetValue<string>();
        Assert.StartsWith("/v1/files/download/", url);
        var anon = app.CreateClient();
        var body = await anon.GetStringAsync(url);
        Assert.Equal("%PDF-1.4 hello", body);
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync("/v1/files/download/not-a-token")).StatusCode);

        // Another agent cannot get a link to it.
        Assert.Equal(HttpStatusCode.NotFound, (await other.Client.GetAsync($"/v1/files/{id}/link")).StatusCode);
    }

    [Fact]
    public async Task Webinars_handle_series_capacity_join_window_attendance_corrections_and_feedback()
    {
        var owner = await app.OwnerAsync();
        var (cohortId, agent, agentId) = await app.RunningCohortAgentAsync(3);
        var (second, _) = await app.OnboardedAgentAsync(cohortId);
        var start = DateTimeOffset.UtcNow.AddDays(1);
        var created = (await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/webinars", new
        {
            title = "Weekly product hour", description = "Jeevan Anand walkthrough", kind = 0, category = "lic_products", trainer = "R. Mehta", locale = "en",
            startsAt = start, endsAt = start.AddHours(1), joinUrl = "https://meet.google.com/abc-defg-hij", cohortId, capacity = 1,
            registrationRequired = true, mandatory = false, minAttendanceMinutes = 30, repeatWeeks = 2,
        }), HttpStatusCode.OK)).AsArray();
        Assert.Equal(3, created.Count);
        var wid = created[0]!["card"]!["id"]!.GetValue<string>();
        Assert.NotNull(created[0]!["card"]!["seriesId"]);

        var upcoming = (await agent.GetJsonAsync("/v1/webinars")).AsArray();
        Assert.Contains(upcoming, w => w!["id"]!.GetValue<string>() == wid);
        // The link is hidden until shortly before the start.
        Assert.Null(upcoming.First(w => w!["id"]!.GetValue<string>() == wid)!["joinUrl"]);

        await Session.ReadAsync(await agent.Client.PostAsync($"/v1/webinars/{wid}/register", null), HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.Conflict, (await second.Client.PostAsync($"/v1/webinars/{wid}/register", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await agent.Client.PostAsync($"/v1/webinars/{wid}/join", null)).StatusCode);

        // Move the session to now: the agent can join and gets the link.
        await using (var db = app.Db())
            await db.Webinars.Where(w => w.Id == Guid.Parse(wid)).ExecuteUpdateAsync(s => s.SetProperty(w => w.StartsAt, DateTimeOffset.UtcNow.AddMinutes(-5)).SetProperty(w => w.EndsAt, DateTimeOffset.UtcNow.AddMinutes(55)));
        var joined = await Session.ReadAsync(await agent.Client.PostAsync($"/v1/webinars/{wid}/join", null), HttpStatusCode.OK);
        Assert.Equal("https://meet.google.com/abc-defg-hij", joined["joinUrl"]!.GetValue<string>());
        await Session.ReadAsync(await agent.Client.PostAsJsonAsync($"/v1/webinars/{wid}/feedback", new { rating = 5, comment = "Clear and practical." }), HttpStatusCode.OK);

        // Provider import says 20 minutes: below the 30-minute rule, so not attended.
        await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/webinars/{wid}/attendance",
            new { marks = new[] { new { userId = agentId, attended = true, minutesPresent = 20 } }, source = 2 }), HttpStatusCode.OK);
        // Changing it is a correction and needs a reason.
        var fix = new { marks = new[] { new { userId = agentId, attended = true, minutesPresent = (int?)null } }, source = 3, reason = (string?)null };
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.Client.PostAsJsonAsync($"/v1/admin/webinars/{wid}/attendance", fix)).StatusCode);
        await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/webinars/{wid}/attendance", fix with { reason = "Joined by phone; host confirmed." }), HttpStatusCode.OK);
        var regs = (await owner.GetJsonAsync($"/v1/admin/webinars/{wid}/registrants")).AsArray();
        var r = regs.Single(x => x!["userId"]!.GetValue<string>() == agentId.ToString())!;
        Assert.True(r["attended"]!.GetValue<bool>());
        Assert.Equal("Joined by phone; host confirmed.", r["correctionReason"]!.GetValue<string>());
        await using (var db = app.Db())
            Assert.True(await db.AuditLogs.AnyAsync(a => a.Action == "webinar.attendance_corrected" && a.EntityId == wid));

        // Recording is shared with registrants.
        await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/webinars/{wid}/recording", new { recordingUrl = "https://example.org/rec/1" }), HttpStatusCode.OK);
        var inbox = await agent.GetJsonAsync("/v1/notifications");
        Assert.Contains(inbox["items"]!.AsArray(), n => n!["title"]!.GetValue<string>().StartsWith("Recording ready"));
    }

    [Fact]
    public async Task Queries_route_by_expertise_hide_internal_notes_close_with_feedback_and_escalate()
    {
        var owner = await app.OwnerAsync();
        var (cohortId, agent, agentId) = await app.RunningCohortAgentAsync(2);
        var (mentor, mentorId) = await app.StaffAsync("mentor");
        Assert.Equal(HttpStatusCode.NoContent, (await owner.Client.PutAsJsonAsync($"/v1/admin/mentor/mentors/{mentorId}",
            new { expertise = new[] { "claims", "underwriting" }, languages = new[] { "en", "hi" }, maxOpenQueries = 10, available = true })).StatusCode);

        var q = await Session.ReadAsync(await agent.Client.PostAsJsonAsync("/v1/mentor/queries",
            new { category = "claims", subject = "Death claim documents", body = "Which documents does the nominee need?", priority = 2 }), HttpStatusCode.OK);
        var qid = q["id"]!.GetValue<string>();
        Assert.Matches(@"^Q-\d{6}$", q["ticket"]!.GetValue<string>());
        Assert.Equal("Assigned", q["status"]!.GetValue<string>());
        Assert.Equal(mentorId.ToString(), q["assignedTo"]!.GetValue<string>());
        Assert.NotNull(q["firstResponseDueAt"]);

        await Session.ReadAsync(await mentor.Client.PostAsJsonAsync($"/v1/admin/mentor/queries/{qid}/reply", new { body = "Check the latest claim circular first.", @internal = true }), HttpStatusCode.OK);
        var seen = await agent.GetJsonAsync($"/v1/mentor/queries/{qid}");
        Assert.Single(seen["messages"]!.AsArray());
        Assert.Equal(HttpStatusCode.Conflict, (await agent.Client.PostAsJsonAsync($"/v1/mentor/queries/{qid}/feedback", new { rating = 4 })).StatusCode);

        var resolved = await Session.ReadAsync(await mentor.Client.PostAsJsonAsync($"/v1/admin/mentor/queries/{qid}/reply",
            new { body = "Claim form, death certificate, policy bond and the nominee's ID and bank proof.", resolve = true }), HttpStatusCode.OK);
        Assert.Equal("Resolved", resolved["status"]!.GetValue<string>());
        var closed = await Session.ReadAsync(await agent.Client.PostAsJsonAsync($"/v1/mentor/queries/{qid}/feedback", new { rating = 5, comment = "Very clear" }), HttpStatusCode.OK);
        Assert.Equal("Closed", closed["status"]!.GetValue<string>());
        Assert.Equal(5, closed["rating"]!.GetValue<int>());

        // An overdue ticket escalates and the assignee is told.
        var q2 = await Session.ReadAsync(await agent.Client.PostAsJsonAsync("/v1/mentor/queries", new { category = "underwriting", subject = "Medical limits", body = "What are the non-medical limits?" }), HttpStatusCode.OK);
        var q2id = Guid.Parse(q2["id"]!.GetValue<string>());
        await using (var db = app.Db())
            await db.MentorQueries.Where(x => x.Id == q2id).ExecuteUpdateAsync(s => s.SetProperty(x => x.FirstResponseDueAt, DateTimeOffset.UtcNow.AddHours(-1)));
        using (var scope = app.Services.CreateScope())
            Assert.True(await scope.ServiceProvider.GetRequiredService<MentorService>().EscalateAsync() >= 1);
        var after = await mentor.GetJsonAsync($"/v1/admin/mentor/queries/{q2id}");
        Assert.Equal(1, after["escalationLevel"]!.GetValue<int>());
        Assert.True(after["overdue"]!.GetValue<bool>());
        var overdue = (await mentor.GetJsonAsync("/v1/admin/mentor/queries?overdue=true")).AsArray();
        Assert.Contains(overdue, x => x!["id"]!.GetValue<string>() == q2id.ToString());
    }

    [Fact]
    public void Assignment_engine_prefers_own_mentor_then_expertise_language_and_light_workload()
    {
        var a = new MentorCandidate(Guid.NewGuid(), new() { "claims" }, new() { "hi" }, 2, 10, true, false);
        var b = new MentorCandidate(Guid.NewGuid(), new(), new() { "en" }, 0, 10, true, false);
        var full = new MentorCandidate(Guid.NewGuid(), new() { "claims" }, new() { "hi" }, 10, 10, true, true);
        Assert.Equal(a.UserId, MentorService.Choose(new[] { a, b, full }, "claims", "hi")!.Value.UserId);
        var own = new MentorCandidate(Guid.NewGuid(), new(), new(), 1, 10, true, true);
        Assert.Equal(own.UserId, MentorService.Choose(new[] { a, b, own }, "claims", "hi")!.Value.UserId);
        Assert.Null(MentorService.Choose(new[] { full }, "claims", "hi"));
    }

    [Fact]
    public async Task Community_blocks_customer_data_supports_comments_reactions_reports_and_edit_requests()
    {
        var owner = await app.OwnerAsync();
        var (cohortId, author, _) = await app.RunningCohortAgentAsync(2);
        var (peer, _) = await app.OnboardedAgentAsync(cohortId);

        var res = await author.Client.PostAsJsonAsync("/v1/community/posts", new { kind = 3, body = "Closed a policy for Mr Rao, call him on 98765 43210 for a testimonial." });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("privacy.customer_data", await res.Content.ReadAsStringAsync());

        var post = await Session.ReadAsync(await author.Client.PostAsJsonAsync("/v1/community/posts", new { kind = 6, body = "When a prospect says 'I will think about it', I ask what they would need to decide today." }), HttpStatusCode.OK);
        var pid = post["id"]!.GetValue<string>();
        // Not visible to peers until approved; moderator asks for an edit first.
        Assert.Equal(HttpStatusCode.NotFound, (await peer.Client.GetAsync($"/v1/community/posts/{pid}")).StatusCode);
        var sent = await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/community/posts/{pid}/moderate", new { approve = false, requestChanges = true, note = "Add one line on what happened next." }), HttpStatusCode.OK);
        Assert.Equal("ChangesRequested", sent["status"]!.GetValue<string>());
        var edited = await Session.ReadAsync(await author.Client.PutAsJsonAsync($"/v1/community/posts/{pid}", new { kind = 6, body = "When a prospect says 'I will think about it', I ask what they would need to decide today. Two of five decided that week." }), HttpStatusCode.OK);
        Assert.Equal("Pending", edited["status"]!.GetValue<string>());
        await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/community/posts/{pid}/moderate", new { approve = true }), HttpStatusCode.OK);

        var reacted = await Session.ReadAsync(await peer.Client.PostAsJsonAsync($"/v1/community/posts/{pid}/react", new { reaction = "insightful" }), HttpStatusCode.OK);
        Assert.Equal("insightful", reacted["myReaction"]!.GetValue<string>());
        Assert.Equal(1, reacted["reactions"]!["insightful"]!.GetValue<int>());
        Assert.Equal(HttpStatusCode.BadRequest, (await peer.Client.PostAsJsonAsync($"/v1/community/posts/{pid}/comments", new { body = "Email me at someone@example.com" })).StatusCode);
        await Session.ReadAsync(await peer.Client.PostAsJsonAsync($"/v1/community/posts/{pid}/comments", new { body = "Trying this tomorrow, thanks." }), HttpStatusCode.OK);
        Assert.Single((await author.GetJsonAsync($"/v1/community/posts/{pid}/comments")).AsArray());

        // Reports: at the threshold (3) the post is hidden for review.
        var (r2, _) = await app.OnboardedAgentAsync(cohortId);
        var (r3, _) = await app.OnboardedAgentAsync(cohortId);
        foreach (var s in new[] { peer, r2, r3 })
            Assert.Equal(HttpStatusCode.NoContent, (await s.Client.PostAsJsonAsync($"/v1/community/posts/{pid}/report", new { reason = "Off topic" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await r2.Client.GetAsync($"/v1/community/posts/{pid}")).StatusCode);
        var reports = (await owner.GetJsonAsync("/v1/admin/community/reports")).AsArray();
        var rep = reports.First(x => x!["postId"]!.GetValue<string>() == pid)!;
        Assert.Equal(HttpStatusCode.NoContent, (await owner.Client.PostAsJsonAsync($"/v1/admin/community/reports/{rep["id"]!.GetValue<string>()}/resolve", new { remove = false, note = "Relevant learning." })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await r2.Client.GetAsync($"/v1/community/posts/{pid}")).StatusCode);
    }

    [Fact]
    public async Task Product_content_needs_a_source_and_a_second_approver_and_expires_automatically()
    {
        var owner = await app.OwnerAsync();
        var (_, agent, _) = await app.RunningCohortAgentAsync(2);
        var (editor, _) = await app.StaffAsync("admin");
        var item = new
        {
            title = "Jeevan Labh explainer " + Guid.NewGuid().ToString("N")[..4], kind = 3, body = "Limited premium endowment plan: key features.", tags = new[] { "product" },
            locale = "en", isPublished = true, coachApproved = false, category = "product_explainer", owner = "Training team",
            sourceReference = (string?)null, expiresAt = DateTimeOffset.UtcNow.AddDays(30),
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await editor.Client.PostAsJsonAsync("/v1/admin/library", item)).StatusCode);
        var c = await Session.ReadAsync(await editor.Client.PostAsJsonAsync("/v1/admin/library", item with { sourceReference = "LIC brochure, effective 1 Apr 2026" }), HttpStatusCode.OK);
        var cid = c["id"]!.GetValue<string>();
        Assert.Equal("PendingApproval", c["status"]!.GetValue<string>());
        Assert.False(c["isPublished"]!.GetValue<bool>());
        Assert.Equal(HttpStatusCode.Forbidden, (await editor.Client.PostAsync($"/v1/admin/library/{cid}/approve", null)).StatusCode);
        var ok = await Session.ReadAsync(await owner.Client.PostAsync($"/v1/admin/library/{cid}/approve", null), HttpStatusCode.OK);
        Assert.True(ok["isPublished"]!.GetValue<bool>());

        var lib = (await agent.GetJsonAsync("/v1/library?category=product_explainer")).AsArray();
        Assert.Contains(lib, x => x!["id"]!.GetValue<string>() == cid);
        var use = await Session.ReadAsync(await agent.Client.PostAsJsonAsync($"/v1/library/{cid}/use", new { kind = "share" }), HttpStatusCode.OK);
        Assert.Equal(1, use["shares"]!.GetValue<int>());

        await using (var db = app.Db())
            await db.ContentItems.Where(x => x.Id == Guid.Parse(cid)).ExecuteUpdateAsync(s => s.SetProperty(x => x.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(-1)));
        lib = (await agent.GetJsonAsync("/v1/library")).AsArray();
        Assert.DoesNotContain(lib, x => x!["id"]!.GetValue<string>() == cid);
        await using (var db = app.Db())
            Assert.Equal(ContentStatus.Expired, (await db.ContentItems.FirstAsync(x => x.Id == Guid.Parse(cid))).Status);
    }

    [Fact]
    public async Task Academy_courses_filter_by_category_hide_scheduled_and_archived_and_take_feedback()
    {
        var owner = await app.OwnerAsync();
        var (_, agent, _) = await app.RunningCohortAgentAsync(2);
        var tag = Guid.NewGuid().ToString("N")[..5];
        async Task<string> Course(string title, DateTimeOffset? publishAt) =>
            (await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/academy/courses", new
            {
                title, description = "d", sortOrder = 1, isPublished = true, category = "mdrt_preparation", locale = "en", trainer = "A. Iyer", publishAt,
            }), HttpStatusCode.OK))["id"]!.GetValue<string>();
        var now = await Course("Now " + tag, null);
        var later = await Course("Later " + tag, DateTimeOffset.UtcNow.AddDays(3));
        var list = (await agent.GetJsonAsync($"/v1/academy/courses?category=mdrt_preparation&search={tag}")).AsArray();
        Assert.Single(list);
        Assert.Equal("A. Iyer", list[0]!["trainer"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.NotFound, (await agent.Client.GetAsync($"/v1/academy/courses/{later}")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await agent.Client.PostAsJsonAsync($"/v1/academy/courses/{now}/feedback", new { rating = 4, comment = "Useful" })).StatusCode);
        var detail = await agent.GetJsonAsync($"/v1/academy/courses/{now}");
        Assert.Equal(4.0, detail["course"]!["rating"]!.GetValue<double>());

        Assert.Equal(HttpStatusCode.NoContent, (await owner.Client.PostAsJsonAsync($"/v1/admin/academy/courses/{now}/archive", new { archived = true })).StatusCode);
        Assert.Empty((await agent.GetJsonAsync($"/v1/academy/courses?search={tag}")).AsArray());
    }
}
