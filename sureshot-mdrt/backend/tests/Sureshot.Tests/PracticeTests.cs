using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Daily;
using Sureshot.Application.Goals;
using Sureshot.Application.Learning;
using Sureshot.Application.Performance;
using Sureshot.Domain.Learning;

namespace Sureshot.Tests;

public class PracticeUnitTests
{
    [Fact]
    public void Ethics_guard_flags_misleading_and_pressure_selling()
    {
        Assert.NotEmpty(RolePlayService.EthicsGuard("This plan gives guaranteed returns of 12% every year."));
        Assert.NotEmpty(RolePlayService.EthicsGuard("There is zero risk, it is completely risk-free."));
        Assert.NotEmpty(RolePlayService.EthicsGuard("You must sign today, the offer ends tonight."));
        Assert.NotEmpty(RolePlayService.EthicsGuard("Don't mention your diabetes on the form."));
        Assert.Empty(RolePlayService.EthicsGuard("The sum assured and premium are written in the benefit illustration. Take your time and discuss it with your family."));
    }

    [Fact]
    public void Rule_scorer_rewards_a_good_conversation_and_penalises_ethics_breaches()
    {
        var t = DateTimeOffset.UtcNow;
        List<RolePlayTurn> Conversation(string pitch) => new()
        {
            new("customer", "I can't afford big premiums.", t),
            new("agent", "Namaste, my name is Priya from LIC. Is this a good time for five minutes?", t),
            new("customer", "Okay, go on.", t),
            new("agent", "What worries you most about your family's future? How many children do you have?", t),
            new("customer", "That is more than I can spend every year.", t),
            new("agent", "I understand your concern about the premium. What monthly budget feels comfortable for your income?", t),
            new("customer", "Maybe two thousand a month.", t),
            new("agent", pitch, t, RolePlayService.EthicsGuard(pitch) is { Count: > 0 } f ? f : null),
            new("customer", "Hmm.", t),
            new("agent", "To summarise, shall we meet on Sunday with your wife to look at the illustration together?", t),
        };
        var good = RolePlayService.Evaluate(Conversation("With a term plan the premium stays within your budget, the sum assured protects your children, and every condition is in the policy document."));
        var bad = RolePlayService.Evaluate(Conversation("This plan has guaranteed returns and no risk, so you must sign today."));
        Assert.True(good.Scores["opening"] >= 8);
        Assert.True(good.Scores["closing"] >= 8);
        Assert.Equal(10, good.Scores["ethics"]);
        Assert.Empty(good.EthicsFlags);
        Assert.True(bad.Scores["ethics"] <= 2);
        Assert.True(bad.EthicsFlags.Count >= 2);
        Assert.True(good.Overall > bad.Overall);
        Assert.Contains(bad.Improvements, i => i.Contains("guaranteed"));
    }

    [Theory]
    [InlineData("Today I made 25 calls, met 4 people, gave 2 presentations and closed 1 policy with premium of 30,000.", 25, 4, 2, 1, 30000)]
    [InlineData("आज मैंने पच्चीस कॉल किए, पाँच मीटिंग हुई, दो प्रेजेंटेशन और प्रीमियम 1.5 लाख", 25, 5, 2, null, 150000)]
    [InlineData("calls 12, meetings: 3, no presentations today", 12, 3, null, null, null)]
    public void Voice_extraction_reads_numbers_in_english_and_hindi(string transcript, int? calls, int? meetings, int? presentations, int? policies, int? premium)
    {
        var v = VoiceReportService.Extract(transcript);
        Assert.Equal(calls, v.TryGetValue("calls", out var c) ? (int?)c : null);
        Assert.Equal(meetings, v.TryGetValue("meetings", out var m) ? (int?)m : null);
        Assert.Equal(presentations, v.TryGetValue("presentations", out var p) ? (int?)p : null);
        Assert.Equal(policies, v.TryGetValue("policies", out var po) ? (int?)po : null);
        Assert.Equal(premium, v.TryGetValue("premium", out var pr) ? (int?)pr : null);
    }

    [Fact]
    public void Planner_uses_the_agents_own_ratios_only_when_there_is_enough_history()
    {
        var thin = GoalService.Defaults(new() { ["Q5.11"] = 25000 }, new() { new() { ["meetings"] = 2, ["presentations"] = 1 } }, new() { 40000 });
        Assert.Equal("assessment", thin.Sources!["averagePremium"]);
        Assert.Equal("default", thin.Sources["presentationRate"]);
        Assert.Equal(25000, thin.AveragePremium);

        var reports = Enumerable.Range(0, 20).Select(_ => new Dictionary<string, decimal> { ["prospects"] = 4, ["meetings"] = 2, ["presentations"] = 1 }).ToList();
        var rich = GoalService.Defaults(new(), reports, new() { 20000, 30000, 40000, 50000 });
        Assert.All(rich.Sources!.Values, s => Assert.Equal("history", s));
        Assert.Equal(35000, rich.AveragePremium);
        Assert.Equal(0.2m, rich.CloseRate);        // 4 verified policies / 20 presentations
        Assert.Equal(0.5m, rich.PresentationRate); // 20 presentations / 40 meetings
        Assert.Equal(0.5m, rich.ContactRate);      // 40 meetings / 80 prospects
    }

    [Fact]
    public void Csv_export_blocks_formula_injection_and_masks_policies()
    {
        var csv = Encoding.UTF8.GetString(ExportService.Csv(new ExportTable("t", new() { "a", "b" }, new() { new object?[] { "=HYPERLINK(\"x\")", -5m } })));
        Assert.Contains("'=HYPERLINK", csv);
        Assert.Contains(",-5", csv);
        Assert.Equal("******7890", ExportService.Mask("1234567890"));
    }
}

[Collection("api")]
public class PracticeTests(TestApp app)
{
    [Fact]
    public async Task Role_play_runs_a_conversation_flags_ethics_and_scores_eight_skills()
    {
        var owner = await app.OwnerAsync();
        var (_, agent, agentId) = await app.RunningCohortAgentAsync(3);
        var personas = (await agent.GetJsonAsync("/v1/practice/personas")).AsArray();
        Assert.Equal(7, personas.Count);

        var s = await Session.ReadAsync(await agent.Client.PostAsJsonAsync("/v1/practice/sessions", new { persona = "delaying", locale = "en" }), HttpStatusCode.OK);
        var id = s["id"]!.GetValue<string>();
        Assert.Equal("customer", s["turns"]![0]!["speaker"]!.GetValue<string>());
        async Task<JsonNode> Say(string text) =>
            await Session.ReadAsync(await agent.Client.PostAsJsonAsync($"/v1/practice/sessions/{id}/say", new { text }), HttpStatusCode.OK);

        await Say("Namaste, my name is Ravi from LIC. Is this a good time for five minutes?");
        var answer = await Say("What are your plans for the next few years? Do you have any loans?");
        Assert.Equal("customer", answer["turns"]!.AsArray().Last()!["speaker"]!.GetValue<string>());
        var pushed = await Say("This policy gives guaranteed returns, you must sign today.");
        Assert.Contains("written", pushed["turns"]!.AsArray().Last()!["text"]!.GetValue<string>());
        // Customer data is refused even in practice.
        Assert.Equal(HttpStatusCode.BadRequest, (await agent.Client.PostAsJsonAsync($"/v1/practice/sessions/{id}/say", new { text = "Call him on 9876543210" })).StatusCode);

        var done = await Session.ReadAsync(await agent.Client.PostAsync($"/v1/practice/sessions/{id}/finish", null), HttpStatusCode.OK);
        Assert.Equal("Completed", done["status"]!.GetValue<string>());
        Assert.Equal(8, done["scores"]!.AsObject().Count);
        Assert.NotEmpty(done["ethicsFlags"]!.AsArray());
        Assert.True(done["scores"]!["ethics"]!.GetValue<int>() <= 6);
        Assert.Equal("rules", done["engine"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.Conflict, (await agent.Client.PostAsJsonAsync($"/v1/practice/sessions/{id}/say", new { text = "Hello again" })).StatusCode);

        var progress = await agent.GetJsonAsync("/v1/practice/progress");
        Assert.Equal(1, progress["completed"]!.GetValue<int>());
        var forMentor = (await owner.GetJsonAsync($"/v1/admin/practice/sessions?agentId={agentId}")).AsArray();
        Assert.Single(forMentor);
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.Client.GetAsync("/v1/admin/practice/sessions")).StatusCode);
    }

    [Fact]
    public async Task Voice_report_needs_consent_and_reaches_the_daily_report_only_after_confirmation()
    {
        var (_, agent, _) = await app.RunningCohortAgentAsync(3);
        var transcript = "Today I made 18 calls, 3 meetings and 2 presentations.";
        Assert.Equal(HttpStatusCode.BadRequest, (await agent.Client.PostAsJsonAsync("/v1/me/voice-reports", new { consent = false, transcript })).StatusCode);

        var v = await Session.ReadAsync(await agent.Client.PostAsJsonAsync("/v1/me/voice-reports", new { consent = true, transcript, locale = "en" }), HttpStatusCode.OK);
        Assert.Equal("Extracted", v["status"]!.GetValue<string>());
        Assert.Equal(18, v["extracted"]!["calls"]!.GetValue<decimal>());
        Assert.Empty((await agent.GetJsonAsync("/v1/daily/reports?days=3")).AsArray());

        var id = v["id"]!.GetValue<string>();
        var confirmed = await Session.ReadAsync(await agent.Client.PostAsJsonAsync($"/v1/me/voice-reports/{id}/confirm",
            new { values = new { calls = 20, meetings = 3, presentations = 2 } }), HttpStatusCode.OK);
        Assert.Equal("Submitted", confirmed["status"]!.GetValue<string>());
        var reports = (await agent.GetJsonAsync("/v1/daily/reports?days=3")).AsArray();
        Assert.Equal(20, reports.Single()!["values"]!["calls"]!.GetValue<decimal>());
        Assert.Equal(HttpStatusCode.Conflict, (await agent.Client.PostAsJsonAsync($"/v1/me/voice-reports/{id}/confirm", new { values = new { calls = 1 } })).StatusCode);

        await using var db = app.Db();
        Assert.True(await db.AuditLogs.AnyAsync(a => a.Action == "voice_report.confirmed" && a.EntityId == id));
    }

    [Fact]
    public async Task Exports_need_the_export_permission_are_audited_and_support_excel()
    {
        var owner = await app.OwnerAsync();
        var (_, agent, _) = await app.RunningCohortAgentAsync(3);
        Assert.Equal(16, (await owner.GetJsonAsync("/v1/admin/reports/exports")).AsArray().Count);
        var xlsx = await owner.Client.GetAsync("/v1/admin/reports/export?report=daily&format=xlsx");
        Assert.Equal(HttpStatusCode.OK, xlsx.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", xlsx.Content.Headers.ContentType!.MediaType);
        var bytes = await xlsx.Content.ReadAsByteArrayAsync();
        Assert.Equal((byte)'P', bytes[0]); // zip container
        foreach (var report in new[] { "cohorts", "agents", "business", "training", "webinars", "queries", "alerts", "mentors", "practice", "assessment", "goals", "competitions", "accountability", "deliveries", "audit" })
            Assert.Equal(HttpStatusCode.OK, (await owner.Client.GetAsync($"/v1/admin/reports/export?report={report}&format=csv")).StatusCode);
        var audit = await (await owner.Client.GetAsync("/v1/admin/reports/export?report=audit&format=csv")).Content.ReadAsStringAsync();
        Assert.Contains("report.exported", audit);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.Client.GetAsync("/v1/admin/reports/export?report=nope")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.Client.GetAsync("/v1/admin/reports/export?report=daily")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.Client.GetAsync("/v1/admin/reports/agents.csv")).StatusCode);
        await using var db = app.Db();
        Assert.True(await db.AuditLogs.AnyAsync(a => a.Action == "report.exported" && a.EntityId == "daily"));
    }

    [Fact]
    public async Task Mentor_effectiveness_lists_several_indicators_for_staff_only()
    {
        var owner = await app.OwnerAsync();
        var (_, agent, _) = await app.RunningCohortAgentAsync(3);
        var m = await owner.GetJsonAsync("/v1/admin/intelligence/mentor-effectiveness");
        Assert.NotNull(m["mentors"]);
        Assert.Contains("not ranked", m["explanation"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.Client.GetAsync("/v1/admin/intelligence/mentor-effectiveness")).StatusCode);
    }

    [Fact]
    public async Task Privacy_export_and_deletion_requests_are_decided_by_staff()
    {
        var owner = await app.OwnerAsync();
        var (cohortId, agent, agentId) = await app.RunningCohortAgentAsync(3);
        var req = await Session.ReadAsync(await agent.Client.PostAsJsonAsync("/v1/me/privacy-requests", new { kind = 0 }), HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.Conflict, (await agent.Client.PostAsJsonAsync("/v1/me/privacy-requests", new { kind = 0 })).StatusCode);
        var id = req["id"]!.GetValue<string>();
        Assert.Equal(HttpStatusCode.Conflict, (await agent.Client.GetAsync($"/v1/me/privacy-requests/{id}/download")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.Client.GetAsync("/v1/admin/privacy-requests")).StatusCode);

        var decided = await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/privacy-requests/{id}/decide", new { approve = true }), HttpStatusCode.OK);
        Assert.True(decided["canDownload"]!.GetValue<bool>());
        var export = await Session.ReadAsync(await agent.Client.GetAsync($"/v1/me/privacy-requests/{id}/download"), HttpStatusCode.OK);
        Assert.Equal(agentId.ToString(), export["profile"]!["id"]!.GetValue<string>());
        Assert.NotNull(export["dailyReports"]);

        // A second agent asks to be deleted; staff must give a reason to reject, and approval anonymises the account.
        var (other, otherId) = await app.OnboardedAgentAsync(cohortId);
        var del = await Session.ReadAsync(await other.Client.PostAsJsonAsync("/v1/me/privacy-requests", new { kind = 1, details = "Leaving the programme" }), HttpStatusCode.OK);
        var delId = del["id"]!.GetValue<string>();
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.Client.PostAsJsonAsync($"/v1/admin/privacy-requests/{delId}/decide", new { approve = false })).StatusCode);
        await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/privacy-requests/{delId}/decide", new { approve = true, note = "Verified by phone" }), HttpStatusCode.OK);
        await using var db = app.Db();
        var u = await db.Users.AsNoTracking().FirstAsync(x => x.Id == otherId);
        Assert.Equal("Deleted user", u.FullName);
        Assert.Null(u.MobileE164);
        Assert.Equal(HttpStatusCode.Unauthorized, (await other.Client.GetAsync("/v1/me")).StatusCode);
    }
}
