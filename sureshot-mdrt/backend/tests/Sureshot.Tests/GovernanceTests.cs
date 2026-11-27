using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Common;

namespace Sureshot.Tests;

[Collection("api")]
public class GovernanceTests(TestApp app)
{
    private static object Policy(string code, bool monetary) => new
    {
        code, name = monetary ? "Missed mandatory event" : "Repeated missed reports",
        trigger = monetary ? "Absent from a mandatory event day without approved leave." : "Five or more missed daily reports in a calendar month.",
        evidenceRequired = monetary ? "Attendance register signed by the trainer." : "Daily report history from the app.",
        consequence = monetary ? 1 : 0,
        actions = monetary ? new string[0] : new[] { "warning", "mandatory_mentoring" },
        amount = monetary ? 5000m : (decimal?)null, maxLiability = monetary ? 10000m : (decimal?)null,
        noticePeriodDays = 0, responseWindowDays = 7, appealWindowDays = 7,
        appealProcess = "Write to the appeals reviewer within 7 days.", finalAuthority = "Super Admin or a designated independent reviewer",
    };

    [Fact]
    public async Task Monetary_policy_needs_legal_review_agent_acceptance_and_an_independent_decision()
    {
        var owner = await app.OwnerAsync();
        var (cohortId, agent, agentId) = await app.RunningCohortAgentAsync(3);
        var code = "event_" + Guid.NewGuid().ToString("N")[..6];

        var p = await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/accountability/policies", Policy(code, true)), HttpStatusCode.OK);
        var pid = p["id"]!.GetValue<string>();
        // Not publishable until legal review is recorded.
        Assert.Equal(HttpStatusCode.Conflict, (await owner.Client.PostAsync($"/v1/admin/accountability/policies/{pid}/publish", null)).StatusCode);
        await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/accountability/policies/{pid}/legal-review", new { note = "Reviewed by counsel, opinion dated 2 Dec 2026." }), HttpStatusCode.OK);
        await Session.ReadAsync(await owner.Client.PostAsync($"/v1/admin/accountability/policies/{pid}/publish", null), HttpStatusCode.OK);

        // Raise, review, add evidence. The agent does not see a flagged case: it is not a finding.
        var c = await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/accountability/cases",
            new { agentId, policyId = pid, summary = "Absent on event day 2 without leave.", evidence = "Register for 7 Jan shows absent." }), HttpStatusCode.OK);
        var cid = c["id"]!.GetValue<string>();
        Assert.Equal("Flagged", c["status"]!.GetValue<string>());
        Assert.Empty((await agent.GetJsonAsync("/v1/accountability/cases")).AsArray());
        Assert.Equal(HttpStatusCode.Conflict, (await owner.Client.PostAsJsonAsync($"/v1/admin/accountability/cases/{cid}/notice", new { noticeText = "x".PadRight(30, 'x') })).StatusCode);
        await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/accountability/cases/{cid}/review", new { note = "Checking the register." }), HttpStatusCode.OK);

        // Money cannot be proposed until the agent has accepted this policy version.
        var notice = new { noticeText = "You were absent from the mandatory event on 7 Jan without approved leave (policy " + code + ").", proposedAmount = 5000m };
        var res = await owner.Client.PostAsJsonAsync($"/v1/admin/accountability/cases/{cid}/notice", notice);
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.Contains("policy.not_accepted", await res.Content.ReadAsStringAsync());
        var policies = (await agent.GetJsonAsync("/v1/accountability/policies")).AsArray();
        var mine = policies.First(x => x!["code"]!.GetValue<string>() == code)!;
        Assert.False(mine["accepted"]!.GetValue<bool>());
        Assert.Equal(HttpStatusCode.NoContent, (await agent.Client.PostAsJsonAsync("/v1/consents", new[] { new { documentKey = "policy." + code, version = 1, accepted = true } })).StatusCode);
        // Above the policy amount is refused.
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.Client.PostAsJsonAsync($"/v1/admin/accountability/cases/{cid}/notice", notice with { proposedAmount = 6000m })).StatusCode);
        c = await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/accountability/cases/{cid}/notice", notice), HttpStatusCode.OK);
        Assert.Equal("NoticeIssued", c["status"]!.GetValue<string>());

        // The agent now sees it, with the policy and deadlines, and appeals.
        var seen = (await agent.GetJsonAsync("/v1/accountability/cases")).AsArray().Single()!;
        Assert.Equal(code, seen["policy"]!["code"]!.GetValue<string>());
        Assert.NotNull(seen["appealDueAt"]);
        await Session.ReadAsync(await agent.Client.PostAsJsonAsync($"/v1/accountability/cases/{cid}/appeal", new { text = "I was in hospital; the discharge note is attached." }), HttpStatusCode.OK);

        // The person who raised and reviewed it cannot decide it.
        res = await owner.Client.PostAsJsonAsync($"/v1/admin/accountability/cases/{cid}/decide", new { uphold = true, reason = "Absence confirmed by register.", finalAmount = 5000m });
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
        var (reviewer, _) = await app.StaffAsync("admin");
        res = await reviewer.Client.PostAsJsonAsync($"/v1/admin/accountability/cases/{cid}/decide", new { uphold = true, reason = "Absence confirmed; no evidence of hospital stay.", finalAmount = 5000m });
        c = await Session.ReadAsync(res, HttpStatusCode.OK);
        Assert.Equal("Upheld", c["status"]!.GetValue<string>());

        // One charge on the ledger, effective from the settlement date, and the ledger cannot be edited.
        var ledger = (await agent.GetJsonAsync("/v1/accountability/ledger")).AsArray();
        var entry = Assert.Single(ledger)!;
        Assert.Equal(5000m, entry["amount"]!.GetValue<decimal>());
        Assert.Equal("2028-01-01", entry["effectiveFrom"]!.GetValue<string>());
        await using (var db = app.Db())
        {
            await Assert.ThrowsAnyAsync<Exception>(() => db.Database.ExecuteSqlRawAsync("UPDATE governance.penalty_ledger SET amount = 1"));
            await Assert.ThrowsAnyAsync<Exception>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM governance.penalty_ledger"));
        }

        // Overturning after a further appeal posts a reversal, never an edit.
        await Session.ReadAsync(await agent.Client.PostAsJsonAsync($"/v1/accountability/cases/{cid}/appeal", new { text = "New evidence: hospital discharge summary dated 7 Jan." }), HttpStatusCode.OK);
        c = await Session.ReadAsync(await reviewer.Client.PostAsJsonAsync($"/v1/admin/accountability/cases/{cid}/decide", new { uphold = false, reason = "Hospital record verified; absence excused." }), HttpStatusCode.OK);
        Assert.Equal("Overturned", c["status"]!.GetValue<string>());
        ledger = (await agent.GetJsonAsync("/v1/accountability/ledger")).AsArray();
        Assert.Equal(2, ledger.Count);
        Assert.Equal(0m, ledger.Sum(x => x!["amount"]!.GetValue<decimal>()));
        // Every step is in the history.
        var history = c["history"]!.AsArray().Select(h => h!["to"]!.GetValue<string>()).ToList();
        Assert.Equal(new[] { "Flagged", "UnderReview", "NoticeIssued", "AppealPending", "Upheld", "AppealPending", "Overturned" }, history);
    }

    [Fact]
    public async Task Non_monetary_case_follows_the_permitted_path_and_waits_for_the_response_window()
    {
        var owner = await app.OwnerAsync();
        var (_, agent, agentId) = await app.RunningCohortAgentAsync(3);
        var code = "reports_" + Guid.NewGuid().ToString("N")[..6];
        var p = await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/accountability/policies", Policy(code, false)), HttpStatusCode.OK);
        var pid = p["id"]!.GetValue<string>();
        await Session.ReadAsync(await owner.Client.PostAsync($"/v1/admin/accountability/policies/{pid}/publish", null), HttpStatusCode.OK);
        var c = await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/accountability/cases",
            new { agentId, policyId = pid, summary = "Six missed reports in January.", evidence = "Report history export." }), HttpStatusCode.OK);
        var cid = c["id"]!.GetValue<string>();
        // Cannot skip review.
        Assert.Equal(HttpStatusCode.Conflict, (await owner.Client.PostAsJsonAsync($"/v1/admin/accountability/cases/{cid}/notice",
            new { noticeText = "Six missed daily reports in January under the reporting policy.", proposedAction = "warning" })).StatusCode);
        await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/accountability/cases/{cid}/review", new { }), HttpStatusCode.OK);
        // An action the policy does not allow is refused; money under a non-monetary policy is refused.
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.Client.PostAsJsonAsync($"/v1/admin/accountability/cases/{cid}/notice",
            new { noticeText = "Six missed daily reports in January under the reporting policy.", proposedAction = "programme_review" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.Client.PostAsJsonAsync($"/v1/admin/accountability/cases/{cid}/notice",
            new { noticeText = "Six missed daily reports in January under the reporting policy.", proposedAmount = 100m })).StatusCode);
        await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/accountability/cases/{cid}/notice",
            new { noticeText = "Six missed daily reports in January under the reporting policy.", proposedAction = "warning" }), HttpStatusCode.OK);

        // Nobody can decide before the agent's response window closes unless the agent has responded.
        var (reviewer, _) = await app.StaffAsync("admin");
        Assert.Equal(HttpStatusCode.Conflict, (await reviewer.Client.PostAsJsonAsync($"/v1/admin/accountability/cases/{cid}/decide",
            new { uphold = true, reason = "Reports were missed.", finalAction = "warning" })).StatusCode);
        await Session.ReadAsync(await agent.Client.PostAsJsonAsync($"/v1/accountability/cases/{cid}/respond", new { text = "I was travelling; I will report daily from now." }), HttpStatusCode.OK);
        c = await Session.ReadAsync(await reviewer.Client.PostAsJsonAsync($"/v1/admin/accountability/cases/{cid}/decide",
            new { uphold = true, reason = "Reports were missed; warning only.", finalAction = "warning" }), HttpStatusCode.OK);
        Assert.Equal("Upheld", c["status"]!.GetValue<string>());
        Assert.Null(c["finalAmount"]);
        // Mentors cannot see or decide cases.
        var (mentor, _) = await app.StaffAsync("mentor", "Assigned");
        Assert.Equal(HttpStatusCode.Forbidden, (await mentor.Client.GetAsync("/v1/admin/accountability/cases")).StatusCode);
        // Another agent cannot read it.
        var (_, other, _) = await app.RunningCohortAgentAsync(3);
        Assert.Equal(HttpStatusCode.NotFound, (await other.Client.GetAsync($"/v1/accountability/cases/{cid}")).StatusCode);
    }

    [Fact]
    public async Task Language_group_fills_by_rule_and_room_messages_wait_for_a_moderator()
    {
        var owner = await app.OwnerAsync();
        var (cohortId, hindi, hindiId) = await app.RunningCohortAgentAsync(3);
        var (english, _) = await app.OnboardedAgentAsync(cohortId);
        Assert.True((await hindi.Client.PutAsJsonAsync("/v1/me/language", new { locale = "hi" })).IsSuccessStatusCode);

        var g = await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/groups",
            new { cohortId, name = "Hindi speakers", kind = "Language", ruleLocale = "hi", hasRoom = true, isActive = true }), HttpStatusCode.OK);
        var gid = g["id"]!.GetValue<string>();
        Assert.Equal(1, g["members"]!.GetValue<int>());
        var members = (await owner.GetJsonAsync($"/v1/admin/groups/{gid}/members")).AsArray();
        Assert.Equal(hindiId.ToString(), members.Single()!["userId"]!.GetValue<string>());

        Assert.Single((await hindi.GetJsonAsync("/v1/groups")).AsArray());
        Assert.Equal(HttpStatusCode.NotFound, (await english.Client.GetAsync($"/v1/groups/{gid}/room")).StatusCode);
        // Customer data is blocked before it is ever stored.
        var res = await hindi.Client.PostAsJsonAsync($"/v1/groups/{gid}/room", new { body = "Call my client on 9876543210 about policy no 123456789" });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("privacy.customer_data", await res.Content.ReadAsStringAsync());
        var m = await Session.ReadAsync(await hindi.Client.PostAsJsonAsync($"/v1/groups/{gid}/room", new { body = "Closed my first term plan today after three follow-ups!" }), HttpStatusCode.OK);
        Assert.Equal("Pending", m["status"]!.GetValue<string>());
        await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/groups/messages/{m["id"]!.GetValue<string>()}/moderate", new { approve = true }), HttpStatusCode.OK);
        var room = await hindi.GetJsonAsync($"/v1/groups/{gid}/room");
        Assert.Equal("Approved", room["messages"]!.AsArray().Single()!["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task Group_competition_ranks_groups_by_member_average_and_corrections_are_audited()
    {
        var owner = await app.OwnerAsync();
        var (cohortId, a1, a1Id) = await app.RunningCohortAgentAsync(3);
        var (a2, a2Id) = await app.OnboardedAgentAsync(cohortId);
        var (a3, a3Id) = await app.OnboardedAgentAsync(cohortId);
        async Task<string> Group(string name, params Guid[] ids)
        {
            var g = await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/groups", new { cohortId, name, kind = "Custom", hasRoom = false, isActive = true }), HttpStatusCode.OK);
            var id = g["id"]!.GetValue<string>();
            await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/groups/{id}/members", new { userIds = ids }), HttpStatusCode.OK);
            return id;
        }
        var gA = await Group("Team A", a1Id);
        var gB = await Group("Team B", a2Id, a3Id);
        var today = TestApp.TodayIst();
        foreach (var (s, calls) in new[] { (a1, 10), (a2, 30), (a3, 0) })
            await Session.ReadAsync(await s.Client.PutAsJsonAsync("/v1/daily/report", new { date = today.ToString("yyyy-MM-dd"), values = new Dictionary<string, decimal> { ["calls"] = calls } }), HttpStatusCode.OK);
        var comp = await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/competitions", new
        {
            cohortId, name = "Call sprint", metric = "Activity", activityCode = "calls", startDate = today.AddDays(-1).ToString("yyyy-MM-dd"),
            endDate = today.AddDays(5).ToString("yyyy-MM-dd"), isPublished = true, mode = "Group", groupIds = new[] { gA, gB }, pointsPerUnit = 1, capPerAgent = 20, tieBreak = "name",
        }), HttpStatusCode.OK);
        var id = comp["id"]!.GetValue<string>();
        var board = await a1.GetJsonAsync($"/v1/competitions/{id}/leaderboard");
        // a2 is capped at 20, so Team B averages (20 + 0) / 2 = 10, tied with Team A on 10.
        var groups = board["groups"]!.AsArray();
        Assert.All(groups, x => Assert.Equal(10m, x!["value"]!.GetValue<decimal>()));
        Assert.Contains("capped at 20", board["explanation"]!.GetValue<string>());

        // Rules are locked once started.
        var res = await owner.Client.PutAsJsonAsync($"/v1/admin/competitions/{id}", new
        {
            cohortId, name = "Call sprint", metric = "Activity", activityCode = "calls", startDate = today.AddDays(-1).ToString("yyyy-MM-dd"),
            endDate = today.AddDays(5).ToString("yyyy-MM-dd"), isPublished = true, mode = "Group", groupIds = new[] { gA, gB }, pointsPerUnit = 2, capPerAgent = 20, tieBreak = "name",
        });
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);

        // Disqualify a1 with a reason; Team A drops to 0. A snapshot keeps the published standings.
        var snap1 = await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/competitions/{id}/snapshots", new { label = "Week 1", isFinal = false }), HttpStatusCode.OK);
        board = await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/competitions/{id}/corrections",
            new { agentId = a1Id, pointsAdjustment = 0, disqualified = true, reason = "Calls reported for a day on approved leave." }), HttpStatusCode.OK);
        Assert.Equal("Team B", board["groups"]!.AsArray()[0]!["name"]!.GetValue<string>());
        var snaps = (await a1.GetJsonAsync($"/v1/competitions/{id}/snapshots")).AsArray();
        Assert.Equal(3, snaps.Single()!["rows"]!.AsArray().Count);
        await using var db = app.Db();
        Assert.True(await db.AuditLogs.AnyAsync(l => l.Action == "competition.disqualified" && l.EntityId == id));
        _ = snap1;
    }

    [Fact]
    public async Task Achievements_are_earned_from_evidence_and_rewards_need_approval()
    {
        var owner = await app.OwnerAsync();
        var (_, agent, agentId) = await app.RunningCohortAgentAsync(3);
        var code = "first_report_" + Guid.NewGuid().ToString("N")[..6];
        await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/achievements", new
        {
            code, name = "First report", description = "Reported your first day.", kind = "Consistency", criterion = "ReportingStreak", threshold = 1, proposeReward = true, isActive = true, sortOrder = 99,
        }), HttpStatusCode.OK);
        var mine = (await agent.GetJsonAsync("/v1/achievements")).AsArray();
        Assert.Null(mine.First(x => x!["code"]!.GetValue<string>() == code)!["earnedAt"]);

        await Session.ReadAsync(await agent.Client.PutAsJsonAsync("/v1/daily/report", new { date = TestApp.TodayIst().ToString("yyyy-MM-dd"), values = new Dictionary<string, decimal> { ["calls"] = 5 } }), HttpStatusCode.OK);
        var awarded = await Session.ReadAsync(await owner.Client.PostAsync("/v1/admin/achievements/evaluate", null), HttpStatusCode.OK);
        Assert.True(awarded["awarded"]!.GetValue<int>() >= 1);
        // Evaluating again awards nothing new for this badge.
        await Session.ReadAsync(await owner.Client.PostAsync("/v1/admin/achievements/evaluate", null), HttpStatusCode.OK);
        mine = (await agent.GetJsonAsync("/v1/achievements")).AsArray();
        Assert.NotNull(mine.First(x => x!["code"]!.GetValue<string>() == code)!["earnedAt"]);

        var proposals = (await owner.GetJsonAsync("/v1/admin/rewards?status=Proposed")).AsArray().Where(r => r!["agentId"]!.GetValue<string>() == agentId.ToString()).ToList();
        var reward = Assert.Single(proposals, r => r!["sourceKey"]!.GetValue<string>() == "achievement:" + code)!;
        var rid = reward["id"]!.GetValue<string>();
        Assert.Equal(HttpStatusCode.Conflict, (await owner.Client.PostAsJsonAsync($"/v1/admin/rewards/{rid}/fulfil", new { note = "Given at event" })).StatusCode);
        await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/rewards/{rid}/decide", new { approve = true, note = "Well done" }), HttpStatusCode.OK);
        await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/rewards/{rid}/fulfil", new { note = "Certificate presented on 8 Jan." }), HttpStatusCode.OK);
        Assert.Contains((await agent.GetJsonAsync("/v1/achievements/rewards")).AsArray(), r => r!["status"]!.GetValue<string>() == "Fulfilled");

        // A money reward goes on the append-only reward ledger.
        var money = await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/rewards", new { agentId, kind = "Competition", title = "Week 1 winner", value = 2000m, evidence = "Snapshot Week 1" }), HttpStatusCode.OK);
        await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/rewards/{money["id"]!.GetValue<string>()}/decide", new { approve = true }), HttpStatusCode.OK);
        var ledger = (await owner.GetJsonAsync("/v1/admin/rewards/ledger")).AsArray();
        Assert.Contains(ledger, l => l!["agentId"]!.GetValue<string>() == agentId.ToString() && l["amount"]!.GetValue<decimal>() == 2000m);
    }

    [Theory]
    [InlineData("Call him on 98765 43210", "phone")]
    [InlineData("Customer email: ravi@example.com", "email")]
    [InlineData("Policy no: 912345678 lapsed", "policy_number")]
    [InlineData("Her Aadhaar is 1234 5678 9012", "aadhaar")]
    [InlineData("PAN ABCDE1234F", "pan")]
    [InlineData("The customer has diabetes so the premium went up", "medical")]
    public void Privacy_guard_finds_customer_data(string text, string kind) =>
        Assert.Contains(PrivacyGuard.Scan(text), f => f.Kind == kind);

    [Fact]
    public void Privacy_guard_allows_ordinary_sales_talk() =>
        Assert.Empty(PrivacyGuard.Scan("Closed 3 policies this week with 12 meetings; follow-ups on Thursday worked best."));
}
