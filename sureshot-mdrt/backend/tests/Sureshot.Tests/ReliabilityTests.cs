using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sureshot.Application.Engagement;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Performance;

namespace Sureshot.Tests;

[Collection("api")]
public class ReliabilityTests(TestApp app)
{
    [Fact]
    public async Task Task_evidence_must_be_the_agents_own_evidence_upload()
    {
        var (cohortId, agent, _) = await app.RunningCohortAgentAsync(2);
        var (other, _) = await app.OnboardedAgentAsync(cohortId);
        static MultipartFormDataContent Pdf()
        {
            var form = new MultipartFormDataContent();
            var part = new ByteArrayContent(Encoding.UTF8.GetBytes("%PDF-1.4 proof"));
            part.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(part, "file", "proof.pdf");
            return form;
        }
        var theirs = (await Session.ReadAsync(await other.Client.PostAsync("/v1/files?purpose=evidence", Pdf()), HttpStatusCode.OK))["id"]!.GetValue<string>();
        var mine = (await Session.ReadAsync(await agent.Client.PostAsync("/v1/files?purpose=evidence", Pdf()), HttpStatusCode.OK))["id"]!.GetValue<string>();
        var day = await agent.GetJsonAsync("/v1/daily/tasks");
        var task = day["tasks"]!.AsArray().First(t => t!["activityCode"] is null)!["id"]!.GetValue<string>();
        var date = TestApp.TodayIst().ToString("yyyy-MM-dd");
        Assert.Equal(HttpStatusCode.BadRequest, (await agent.Client.PutAsJsonAsync("/v1/daily/tasks", new { date, tasks = new[] { new { taskId = task, evidenceFileId = theirs } } })).StatusCode);
        var ok = await Session.ReadAsync(await agent.Client.PutAsJsonAsync("/v1/daily/tasks", new { date, tasks = new[] { new { taskId = task, evidenceFileId = mine } } }), HttpStatusCode.OK);
        Assert.Contains(ok["tasks"]!.AsArray(), t => t!["evidenceFileId"]?.GetValue<string>() == mine);
    }

    [Fact]
    public async Task Lifecycle_job_sends_welcome_goal_competition_and_missed_report_once()
    {
        var (cohortId, _, agentId) = await app.RunningCohortAgentAsync(3);
        var (mentor, mentorId) = await app.StaffAsync(SystemRoles.Mentor, "Assigned");
        var today = TestApp.TodayIst();
        await using (var db = app.Db())
        {
            // Enrolled before yesterday, so yesterday counts as a missed day.
            var enrolment = await db.Enrolments.FirstAsync(e => e.UserId == agentId);
            enrolment.EnrolledAt = DateTimeOffset.UtcNow.AddDays(-3);
            // No grace after midnight, so yesterday is closed whatever the time of day this test runs.
            await db.Cohorts.Where(c => c.Id == cohortId).ExecuteUpdateAsync(s => s.SetProperty(c => c.ReportGraceMinutes, 0));
            db.AgentAssignments.Add(new AgentAssignment { StaffUserId = mentorId, AgentUserId = agentId, AssignedAt = DateTimeOffset.UtcNow });
            db.Competitions.Add(new Competition { CohortId = cohortId, Name = "Sprint", Description = "", Metric = CompetitionMetric.VerifiedPolicies, StartDate = today.AddDays(-1), EndDate = today.AddDays(5), IsPublished = true, CreatedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
        }
        int Run() { using var scope = app.Services.CreateScope(); return scope.ServiceProvider.GetRequiredService<LifecycleNotificationJob>().RunAsync().GetAwaiter().GetResult(); }
        Assert.True(Run() > 0);
        Run(); // a second run sends nothing new
        await using var check = app.Db();
        var mine = await check.Notifications.AsNoTracking().Where(n => n.UserId == agentId).ToListAsync();
        Assert.Single(mine, n => n.Kind == "welcome");
        Assert.Single(mine, n => n.Kind == "competition");
        // The next onboarding step is nudged: the assessment when one is assigned, otherwise goals.
        Assert.Single(mine, n => n.DedupKey!.Contains("-pending:"));
        // Yesterday had no report, so the agent and their mentor hear about it.
        Assert.Single(mine, n => n.Kind == "report_missed" && n.DedupKey == $"report-missed:{today.AddDays(-1):yyyy-MM-dd}");
        Assert.True(await check.Notifications.AnyAsync(n => n.UserId == mentorId && n.Kind == "report_missed" && n.Link == $"/admin/agents/{agentId}"));
    }

    [Fact]
    public async Task Sign_in_from_a_new_device_raises_a_security_notice()
    {
        var (cohortId, _, _) = await app.RunningCohortAgentAsync(1);
        var (id, mobile, temp) = await app.CreateAgentAsync(cohortId);
        var client = app.CreateClient();
        await Session.ReadAsync(await client.PostAsJsonAsync("/v1/auth/login", new { identifier = mobile, password = temp, deviceName = "Pixel 8" }), HttpStatusCode.OK);
        await Session.ReadAsync(await client.PostAsJsonAsync("/v1/auth/login", new { identifier = mobile, password = temp, deviceName = "Pixel 8" }), HttpStatusCode.OK);
        await using (var db = app.Db())
            Assert.False(await db.Notifications.AnyAsync(n => n.UserId == id && n.Kind == "security"));
        await Session.ReadAsync(await client.PostAsJsonAsync("/v1/auth/login", new { identifier = mobile, password = temp, deviceName = "Unknown laptop" }), HttpStatusCode.OK);
        await using (var db = app.Db())
            Assert.Single(await db.Notifications.Where(n => n.UserId == id && n.Kind == "security").ToListAsync());
    }

    [Fact]
    public async Task Every_response_carries_a_request_id()
    {
        var client = app.CreateClient();
        var res = await client.GetAsync("/health");
        Assert.True(res.Headers.TryGetValues("X-Request-Id", out var ids) && ids.Single().Length >= 8);
        var req = new HttpRequestMessage(HttpMethod.Get, "/health");
        req.Headers.Add("X-Request-Id", "support-ticket-1234");
        Assert.Equal("support-ticket-1234", (await client.SendAsync(req)).Headers.GetValues("X-Request-Id").Single());
        var bad = new HttpRequestMessage(HttpMethod.Get, "/health");
        bad.Headers.TryAddWithoutValidation("X-Request-Id", "<script>");
        Assert.NotEqual("<script>", (await client.SendAsync(bad)).Headers.GetValues("X-Request-Id").Single());
    }

    [Fact]
    public async Task Staff_list_shows_roles_and_assigned_agents_to_role_managers_only()
    {
        var owner = await app.OwnerAsync();
        var (cohortId, agent, agentId) = await app.RunningCohortAgentAsync(1);
        var (_, mentorId) = await app.StaffAsync(SystemRoles.Mentor, "Assigned");
        Assert.True((await owner.Client.PostAsJsonAsync($"/v1/admin/staff/{mentorId}/agents", new { agentUserId = agentId, relationship = "mentor" })).IsSuccessStatusCode);
        var list = (await owner.GetJsonAsync("/v1/admin/staff")).AsArray();
        var row = list.First(x => x!["id"]!.GetValue<string>() == mentorId.ToString())!;
        Assert.Equal(1, row["assignedAgents"]!.GetValue<int>());
        Assert.Equal("mentor", row["roles"]![0]!["roleCode"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.Client.GetAsync("/v1/admin/staff")).StatusCode);
    }
}
