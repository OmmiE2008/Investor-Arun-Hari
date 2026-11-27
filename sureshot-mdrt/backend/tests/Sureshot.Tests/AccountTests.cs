using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sureshot.Application.Platform;
using Sureshot.Domain.Daily;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Learning;

namespace Sureshot.Tests;

[Collection("api")]
public class AccountTests(TestApp app)
{
    [Fact]
    public async Task Agent_sees_signed_in_devices_and_can_sign_one_out()
    {
        var (cohortId, _, _) = await app.CreateCohortAsync();
        var (_, mobile, temp) = await app.CreateAgentAsync(cohortId);
        var phone = await app.LoginAsync(mobile, temp);
        var laptop = await app.LoginAsync(mobile, temp);

        var list = await Session.ReadAsync(await phone.Client.GetAsync("/v1/me/sessions"), HttpStatusCode.OK);
        Assert.Equal(2, list.AsArray().Count);
        var mine = list.AsArray().Single(d => d!["current"]!.GetValue<bool>());
        var other = list.AsArray().Single(d => !d!["current"]!.GetValue<bool>());

        // Signing the other device out ends its access at once; the current device keeps working.
        Assert.Equal(HttpStatusCode.NoContent, (await phone.Client.DeleteAsync($"/v1/me/sessions/{other!["familyId"]}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await laptop.Client.GetAsync("/v1/me/sessions")).StatusCode);
        var after = await Session.ReadAsync(await phone.Client.GetAsync("/v1/me/sessions"), HttpStatusCode.OK);
        Assert.Single(after.AsArray());
        Assert.Equal(mine!["familyId"]!.ToString(), after[0]!["familyId"]!.ToString());

        // Someone else's sign-in cannot be touched.
        var (_, mobile2, temp2) = await app.CreateAgentAsync(cohortId);
        var stranger = await app.LoginAsync(mobile2, temp2);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.Client.DeleteAsync($"/v1/me/sessions/{mine["familyId"]}")).StatusCode);
    }

    [Fact]
    public async Task Wrong_coach_answers_queue_for_the_content_team()
    {
        var owner = await app.OwnerAsync();
        var (_, agent, _) = await app.RunningCohortAgentAsync(3);
        await Session.ReadAsync(await agent.Client.PostAsJsonAsync("/v1/coach/feedback",
            new { question = "Is the bonus guaranteed?", answer = "Yes, always.", sources = new[] { "Bonus basics" }, helpful = false, wrong = true }), HttpStatusCode.OK);
        await Session.ReadAsync(await agent.Client.PostAsJsonAsync("/v1/coach/feedback",
            new { question = "How do I open a call?", answer = "Introduce yourself and ask for two minutes.", helpful = true }), HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.BadRequest, (await agent.Client.PostAsJsonAsync("/v1/coach/feedback",
            new { question = "x", answer = "y", helpful = false, comment = "Customer 9876543210 asked this" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.Client.GetAsync("/v1/admin/coach/feedback")).StatusCode);

        var open = await Session.ReadAsync(await owner.Client.GetAsync("/v1/admin/coach/feedback?status=Open"), HttpStatusCode.OK);
        var item = open["items"]!.AsArray().Single(i => i!["question"]!.GetValue<string>() == "Is the bonus guaranteed?");
        Assert.True(item!["wrong"]!.GetValue<bool>());
        Assert.DoesNotContain(open["items"]!.AsArray(), i => i!["question"]!.GetValue<string>() == "How do I open a call?");
        Assert.True(open["quality"]!["answers"]!.GetValue<int>() >= 2);

        Assert.Equal(HttpStatusCode.NoContent, (await owner.Client.PostAsJsonAsync($"/v1/admin/coach/feedback/{item["id"]}/review",
            new { status = "Fixed", note = "Bonus lesson corrected: bonuses are not guaranteed." })).StatusCode);
        var fixedItems = await Session.ReadAsync(await owner.Client.GetAsync("/v1/admin/coach/feedback?status=Fixed"), HttpStatusCode.OK);
        Assert.Contains(fixedItems["items"]!.AsArray(), i => i!["id"]!.ToString() == item["id"]!.ToString());
    }

    [Fact]
    public async Task Retention_removes_old_personal_data_but_keeps_programme_records()
    {
        var (_, _, agentId) = await app.RunningCohortAgentAsync(3);
        Guid oldVoice, newVoice, oldNote, unreadNote, oldPractice;
        var now = DateTimeOffset.UtcNow;
        await using (var db = app.Db())
        {
            var enrolment = await db.Enrolments.Where(e => e.UserId == agentId).Select(e => e.Id).FirstAsync();
            VoiceReport V(int daysAgo) => new() { UserId = agentId, EnrolmentId = enrolment, Date = DateOnly.FromDateTime(now.UtcDateTime).AddDays(-daysAgo),
                Transcript = "calls 10", Status = VoiceReportStatus.Submitted, CreatedAt = now.AddDays(-daysAgo), ConsentAt = now.AddDays(-daysAgo) };
            var v1 = V(200); var v2 = V(5);
            var n1 = new Notification { UserId = agentId, Kind = "x", Title = "old", Body = "", CreatedAt = now.AddDays(-400), ReadAt = now.AddDays(-399) };
            var n2 = new Notification { UserId = agentId, Kind = "x", Title = "old unread", Body = "", CreatedAt = now.AddDays(-400) };
            var p = new RolePlaySession { UserId = agentId, Persona = "skeptical", Locale = "en", Status = RolePlayStatus.Completed, StartedAt = now.AddDays(-500),
                Turns = new() { new RolePlayTurn("agent", "Hello", now.AddDays(-500), null) }, Scores = new() { ["opening"] = 7 }, Overall = 70 };
            db.AddRange(v1, v2, n1, n2, p);
            await db.SaveChangesAsync();
            (oldVoice, newVoice, oldNote, unreadNote, oldPractice) = (v1.Id, v2.Id, n1.Id, n2.Id, p.Id);
        }

        using (var scope = app.Services.CreateScope())
            Assert.True(await scope.ServiceProvider.GetRequiredService<RetentionJob>().RunAsync() >= 3);

        await using var check = app.Db();
        Assert.False(await check.VoiceReports.AnyAsync(v => v.Id == oldVoice));
        Assert.True(await check.VoiceReports.AnyAsync(v => v.Id == newVoice));
        Assert.False(await check.Notifications.AnyAsync(n => n.Id == oldNote));
        Assert.True(await check.Notifications.AnyAsync(n => n.Id == unreadNote));
        var practice = await check.RolePlaySessions.AsNoTracking().FirstAsync(s => s.Id == oldPractice);
        Assert.Empty(practice.Turns);
        Assert.NotNull(practice.TranscriptDeletedAt);
        Assert.Equal(70, practice.Overall);
    }
}
