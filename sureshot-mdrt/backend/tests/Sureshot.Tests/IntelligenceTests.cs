using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Intelligence;

namespace Sureshot.Tests;

[Collection("api")]
public class IntelligenceTests(TestApp app)
{
    [Fact]
    public async Task Scan_raises_alerts_once_and_staff_resolve_them_with_a_note()
    {
        var owner = await app.OwnerAsync();
        var (_, _, agentId) = await app.RunningCohortAgentAsync(10);
        var first = await Session.ReadAsync(await owner.Client.PostAsync("/v1/admin/intelligence/scan", null), HttpStatusCode.OK);
        Assert.True(first["raised"]!.GetValue<int>() >= 2);
        var again = await Session.ReadAsync(await owner.Client.PostAsync("/v1/admin/intelligence/scan", null), HttpStatusCode.OK);
        var alerts = (await owner.GetJsonAsync($"/v1/admin/intelligence/alerts?agentId={agentId}")).AsArray();
        Assert.Contains(alerts, a => a!["kind"]!.GetValue<string>() == "no_report");
        Assert.Contains(alerts, a => a!["kind"]!.GetValue<string>() == "assessment_pending");
        Assert.Equal(alerts.Count, alerts.Select(a => a!["kind"]!.GetValue<string>()).Distinct().Count());

        var id = alerts[0]!["id"]!.GetValue<string>();
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.Client.PostAsJsonAsync($"/v1/admin/intelligence/alerts/{id}", new { status = 2 })).StatusCode);
        var done = await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/intelligence/alerts/{id}", new { status = 2, note = "Called; restarting tomorrow." }), HttpStatusCode.OK);
        Assert.Equal("Resolved", done["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task Development_plan_is_generated_edited_by_staff_and_progressed_by_the_agent()
    {
        var owner = await app.OwnerAsync();
        var (cohortId, agent, agentId) = await app.RunningCohortAgentAsync(3);
        var (peer, _) = await app.OnboardedAgentAsync(cohortId);
        var plan = await agent.GetJsonAsync("/v1/me/plan");
        Assert.NotEmpty(plan["items"]!.AsArray());
        var item = plan["items"]![0]!;
        var edited = await Session.ReadAsync(await owner.Client.PutAsJsonAsync($"/v1/admin/intelligence/agents/{agentId}/plan", new
        {
            items = new object[]
            {
                new { id = item["id"]!.GetValue<string>(), area = "Discipline", goal = "Report every day for 21 days", actions = new[] { "Plan tomorrow each evening" }, courseIds = new string[0], dueDate = "2027-02-01", status = 0, mentorNote = "Start small" },
                new { id = Guid.Empty, area = "Prospecting", goal = "Ten new names a week", actions = new[] { "Ask two referrals per meeting" }, courseIds = new string[0], dueDate = (string?)null, status = 0, mentorNote = (string?)null },
            },
        }), HttpStatusCode.OK);
        Assert.Equal(2, edited["items"]!.AsArray().Count);
        Assert.Equal(2, edited["version"]!.GetValue<int>());
        var newId = edited["items"]![1]!["id"]!.GetValue<string>();
        Assert.NotEqual(Guid.Empty.ToString(), newId);
        var mine = await Session.ReadAsync(await agent.Client.PostAsJsonAsync($"/v1/me/plan/items/{newId}/status", new { status = 2 }), HttpStatusCode.OK);
        Assert.Equal("Done", mine["items"]![1]!["status"]!.GetValue<string>());
        // Another agent cannot open this plan.
        Assert.Equal(HttpStatusCode.Forbidden, (await peer.Client.GetAsync($"/v1/admin/intelligence/agents/{agentId}/plan")).StatusCode);
    }

    [Fact]
    public async Task Mdrt_criterion_sets_the_target_and_is_provisional_until_verified()
    {
        var owner = await app.OwnerAsync();
        var (_, agent, agentId) = await app.RunningCohortAgentAsync(3);
        var year = DateTime.UtcNow.Year;
        await using (var db = app.Db()) await db.MdrtCriteria.ExecuteDeleteAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.Client.PostAsJsonAsync("/v1/admin/intelligence/mdrt-criteria", new { year, basis = 0, threshold = 1m, source = "x" })).StatusCode);
        var list = (await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/intelligence/mdrt-criteria",
            new { year, basis = 0, threshold = 1234567m, source = "MDRT requirements page, checked 27 Nov 2026" }), HttpStatusCode.OK)).AsArray();
        var cid = list.Single()!["id"]!.GetValue<string>();
        var a360 = await owner.GetJsonAsync($"/v1/admin/agents/{agentId}/360");
        Assert.Equal(1234567m, a360["progress"]!["target"]!.GetValue<decimal>());
        Assert.False(a360["progress"]!["criterionVerified"]!.GetValue<bool>());
        await Session.ReadAsync(await owner.Client.PostAsync($"/v1/admin/intelligence/mdrt-criteria/{cid}/verify", null), HttpStatusCode.OK);
        a360 = await owner.GetJsonAsync($"/v1/admin/agents/{agentId}/360");
        Assert.True(a360["progress"]!["criterionVerified"]!.GetValue<bool>());
        // Any edit clears verification.
        list = (await Session.ReadAsync(await owner.Client.PutAsJsonAsync($"/v1/admin/intelligence/mdrt-criteria/{cid}",
            new { year, basis = 0, threshold = 1300000m, source = "MDRT requirements page, checked 28 Nov 2026" }), HttpStatusCode.OK)).AsArray();
        Assert.False(list.Single()!["verified"]!.GetValue<bool>());
        await using (var db = app.Db()) await db.MdrtCriteria.ExecuteDeleteAsync();
    }

    [Fact]
    public async Task Dashboards_segments_comparison_timeline_and_private_motivation()
    {
        var owner = await app.OwnerAsync();
        var (cohortId, agent, agentId) = await app.RunningCohortAgentAsync(4);
        var (other, otherId) = await app.OnboardedAgentAsync(cohortId);

        var seg = (await owner.GetJsonAsync($"/v1/admin/intelligence/segments?by=experience&cohortId={cohortId}")).AsArray();
        Assert.Equal(2, seg.Sum(s => s!["count"]!.GetValue<int>()));
        var exec = await owner.GetJsonAsync($"/v1/admin/intelligence/executive?cohortId={cohortId}");
        Assert.Equal(2, exec["agents"]!.GetValue<int>());
        var cmp = (await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/intelligence/compare", new { agentIds = new[] { agentId, otherId } }), HttpStatusCode.OK)).AsArray();
        Assert.Equal(2, cmp.Count);
        Assert.NotNull(cmp[0]!["engagement"]!["score"]);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.Client.PostAsJsonAsync("/v1/admin/intelligence/compare", new { agentIds = new[] { agentId } })).StatusCode);

        var timeline = (await agent.GetJsonAsync("/v1/me/timeline")).AsArray();
        Assert.Contains(timeline, t => t!["kind"]!.GetValue<string>() == "enrolled");
        Assert.Contains(timeline, t => t!["kind"]!.GetValue<string>() == "day1");

        await Session.ReadAsync(await agent.Client.PutAsJsonAsync("/v1/me/motivation", new { text = "A house for my parents by 2028.", goals = new[] { "House", "Kids' education" } }), HttpStatusCode.OK);
        Assert.Equal("A house for my parents by 2028.", (await agent.GetJsonAsync("/v1/me/motivation"))["text"]!.GetValue<string>());
        Assert.Equal("", (await other.GetJsonAsync("/v1/me/motivation"))["text"]!.GetValue<string>());
        var dash = await owner.GetJsonAsync("/v1/admin/intelligence/mentor-dashboard");
        Assert.True(dash["agents"]!.GetValue<int>() >= 2);
    }

    [Fact]
    public void Learning_profile_reads_preferences_and_picks_a_mentor_category()
    {
        JsonElement J(string json) => JsonDocument.Parse(json).RootElement.Clone();
        var answers = new Dictionary<string, JsonElement>
        {
            ["Q11.10"] = J("[\"Short videos\",\"Role-play\"]"), ["Q12.1"] = J("\"Direct and quick\""), ["Q12.3"] = J("\"With a mentor\""),
            ["Q12.11"] = J("\"Evening\""), ["Q4.12"] = J("[\"Term assurance\"]"), ["Q6.10"] = J("6"), ["Q6.8"] = J("\"Yes\""), ["Q12.13"] = J("\"No\""),
        };
        var p = IntelligenceService.BuildLearningProfile(answers, new[] { "Prospecting", "Sales" }, 3);
        Assert.Equal(new[] { "Short videos", "Role-play" }, p.LearningPreferences);
        Assert.Equal("Prospecting coach", p.RecommendedMentorCategory);
        Assert.True(p.WantsMdrtMentor);
        Assert.False(p.WantsSameLanguageMentor);
        Assert.Equal(6, p.LearningHoursPerWeek);
        Assert.Equal("Foundation mentor", IntelligenceService.BuildLearningProfile(new Dictionary<string, JsonElement>(), Array.Empty<string>(), 1).RecommendedMentorCategory);
    }

    [Fact]
    public void Engagement_weights_reporting_learning_sessions_and_activity()
    {
        var full = IntelligenceService.Engagement(12, 12, 8, 2, 2, 10, 5);
        Assert.Equal(100, full.Score);
        Assert.Equal("high", full.Level);
        var low = IntelligenceService.Engagement(2, 12, 0, 0, 2, 1, 0);
        Assert.Equal("low", low.Level);
        Assert.Equal(7, low.Parts["reporting"]);
    }
}
