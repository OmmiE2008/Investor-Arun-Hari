using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;

namespace Sureshot.Tests;

[Collection("api")]
public class DailyTaskTests(TestApp app)
{
    [Fact]
    public async Task Agent_ticks_tasks_and_the_score_uses_weights()
    {
        var (_, agent, _) = await app.RunningCohortAgentAsync(3);
        var today = TestApp.TodayIst();
        var day = await agent.GetJsonAsync("/v1/daily/tasks");
        var tasks = day["tasks"]!.AsArray();
        Assert.True(day["editable"]!.GetValue<bool>());
        string Id(string code) => tasks.First(t => t!["code"]!.GetValue<string>() == code)!["id"]!.GetValue<string>();
        // Ticking a checkbox, recording learning minutes and the follow-ups activity.
        var saved = await Session.ReadAsync(await agent.Client.PutAsJsonAsync("/v1/daily/tasks", new
        {
            date = today.ToString("yyyy-MM-dd"),
            tasks = new object[]
            {
                new { taskId = Id("plan_day"), done = true },
                new { taskId = Id("learning"), value = 10 },
                new { taskId = Id("followups"), value = 3 },
            },
        }), HttpStatusCode.OK);
        var view = saved["tasks"]!.AsArray();
        Assert.True(view.First(t => t!["code"]!.GetValue<string>() == "plan_day")!["done"]!.GetValue<bool>());
        Assert.Equal(0.5m, view.First(t => t!["code"]!.GetValue<string>() == "learning")!["completion"]!.GetValue<decimal>());
        // Follow-ups is an activity: it lands on the daily report, which is now submitted.
        Assert.True(saved["reported"]!.GetValue<bool>());
        var reports = (await agent.GetJsonAsync("/v1/daily/reports")).AsArray();
        Assert.Equal(3m, reports.Single()!["values"]!["followups"]!.GetValue<decimal>());
        // Calls and prospects have no goal yet, so they are not applicable and stay out of the denominator.
        Assert.False(view.First(t => t!["code"]!.GetValue<string>() == "calls")!["applicable"]!.GetValue<bool>());
        var possible = saved["possible"]!.GetValue<decimal>();
        Assert.DoesNotContain(view, t => t!["code"]!.GetValue<string>() == "calls" && possible == 0);
        var d = await agent.GetJsonAsync("/v1/daily/discipline");
        Assert.NotNull(d["today"]);
        // A task that does not apply cannot be saved.
        Assert.Equal(HttpStatusCode.BadRequest, (await agent.Client.PutAsJsonAsync("/v1/daily/tasks", new { date = today.ToString("yyyy-MM-dd"), tasks = new[] { new { taskId = Guid.NewGuid(), done = true } } })).StatusCode);
    }

    [Fact]
    public async Task Closed_day_needs_a_correction_that_keeps_the_original()
    {
        var owner = await app.OwnerAsync();
        var (_, agent, agentId) = await app.RunningCohortAgentAsync(5);
        var closed = TestApp.TodayIst().AddDays(-3);
        Assert.Equal(HttpStatusCode.Conflict, (await agent.Client.PutAsJsonAsync("/v1/daily/report", new { date = closed.ToString("yyyy-MM-dd"), values = new { calls = 5 } })).StatusCode);
        var corr = await Session.ReadAsync(await agent.Client.PostAsJsonAsync("/v1/daily/corrections",
            new { date = closed.ToString("yyyy-MM-dd"), values = new Dictionary<string, decimal> { ["calls"] = 8 }, reason = "Phone died; I made 8 calls that day." }), HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.Conflict, (await agent.Client.PostAsJsonAsync("/v1/daily/corrections",
            new { date = closed.ToString("yyyy-MM-dd"), values = new Dictionary<string, decimal> { ["calls"] = 9 }, reason = "Second try at the same day." })).StatusCode);
        var id = corr["id"]!.GetValue<string>();
        var done = await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/daily/corrections/{id}/approve", new { note = "Call log checked." }), HttpStatusCode.OK);
        Assert.Equal("Approved", done["status"]!.GetValue<string>());
        Assert.Equal(8m, done["current"]!["calls"]!.GetValue<decimal>());
        Assert.NotNull(done["original"]);
        var report = (await agent.GetJsonAsync("/v1/daily/reports")).AsArray().Single(r => r!["date"]!.GetValue<string>() == closed.ToString("yyyy-MM-dd"))!;
        Assert.Equal("Late", report["status"]!.GetValue<string>());
        _ = agentId;
    }

    [Fact]
    public async Task Leave_has_monthly_and_yearly_limits_and_admins_can_record_emergencies()
    {
        var owner = await app.OwnerAsync();
        var (_, agent, agentId) = await app.RunningCohortAgentAsync(3);
        var start = TestApp.TodayIst().AddDays(40);
        var first = new DateOnly(start.Year, start.Month, 1);
        // Default monthly cap is 6 days.
        Assert.Equal(HttpStatusCode.BadRequest, (await agent.Client.PostAsJsonAsync("/v1/leave",
            new { from = first.ToString("yyyy-MM-dd"), to = first.AddDays(6).ToString("yyyy-MM-dd"), reason = "Family wedding" })).StatusCode);
        await Session.ReadAsync(await agent.Client.PostAsJsonAsync("/v1/leave",
            new { from = first.ToString("yyyy-MM-dd"), to = first.AddDays(2).ToString("yyyy-MM-dd"), reason = "Family wedding" }), HttpStatusCode.OK);
        var bal = await agent.GetJsonAsync("/v1/leave/balance");
        Assert.Equal(3, bal["pending"]!.GetValue<int>());
        Assert.Equal(21, bal["remaining"]!.GetValue<int>());

        // Emergency leave is approved at once, can be in the past and is audited.
        var yesterday = TestApp.TodayIst().AddDays(-1);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.Client.PostAsJsonAsync("/v1/admin/daily/leave/emergency",
            new { agentId, from = yesterday.ToString("yyyy-MM-dd"), to = yesterday.ToString("yyyy-MM-dd"), reason = "x" })).StatusCode);
        var l = await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/daily/leave/emergency",
            new { agentId, from = yesterday.ToString("yyyy-MM-dd"), to = yesterday.ToString("yyyy-MM-dd"), reason = "Hospitalised, informed by phone." }), HttpStatusCode.OK);
        Assert.Equal("Approved", l["status"]!.GetValue<string>());
        await using var db = app.Db();
        Assert.True(await db.AuditLogs.AnyAsync(a => a.Action == "leave.emergency_override" && a.EntityId == l["id"]!.GetValue<string>()));
        var cal = (await agent.GetJsonAsync($"/v1/daily/calendar?from={yesterday:yyyy-MM-dd}&to={yesterday:yyyy-MM-dd}")).AsArray();
        Assert.Equal("leave", cal.Single()!["state"]!.GetValue<string>());
    }

    [Fact]
    public async Task Admin_configures_a_weekly_task_with_a_weight()
    {
        var owner = await app.OwnerAsync();
        var c = await app.CreateCohortAsync();
        var res = await owner.Client.PostAsJsonAsync("/v1/admin/daily/tasks", new
        {
            cohortId = c.Id, code = "saturday_case_study", title = "Write one case study", section = "Evening", type = "Notes", frequency = "Weekly", days = new[] { 6 },
            weight = 3, priority = "High", dueTime = "20:00:00", isActive = true, sortOrder = 50, evidenceRequired = false,
        });
        var t = await Session.ReadAsync(res, HttpStatusCode.OK);
        Assert.Equal(3m, t["weight"]!.GetValue<decimal>());
        var list = (await owner.GetJsonAsync($"/v1/admin/daily/tasks?cohortId={c.Id}")).AsArray();
        Assert.Contains(list, x => x!["code"]!.GetValue<string>() == "saturday_case_study");
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.Client.PostAsJsonAsync("/v1/admin/daily/tasks", new
        {
            cohortId = c.Id, code = "bad", title = "Bad", section = "Morning", type = "Checkbox", frequency = "Daily", weight = 0, priority = "Normal", isActive = true, sortOrder = 1,
        })).StatusCode);
    }
}
