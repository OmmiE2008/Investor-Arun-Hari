using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Assessment;
using Sureshot.Application.Common;
using Sureshot.Domain.Goals;

namespace Sureshot.Tests;

[Collection("api")]
public class AssessmentGoalTests(TestApp app)
{
    private async Task<(Session Agent, Guid AgentId, Guid CohortId)> AssignedAgentAsync()
    {
        await app.EnsureQuestionBankAsync();
        var owner = await app.OwnerAsync();
        var c = await app.CreateCohortAsync();
        await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/assessment/assignments", new { cohortId = c.Id, dueDate = "2027-01-05" }), HttpStatusCode.OK);
        var (agent, id) = await app.OnboardedAgentAsync(c.Id);
        return (agent, id, c.Id);
    }

    private static object? ValidAnswer(JsonNode q)
    {
        var type = q["type"]!.GetValue<string>();
        var options = q["options"]!.AsArray();
        return type switch
        {
            "ShortText" or "LongText" => "My answer",
            "MultipleChoice" => new[] { options[0]!["value"]!.GetValue<string>() },
            "Numeric" => q["max"] is JsonValue mx ? mx.GetValue<decimal>() : 12m,
            "Rating" => 4,
            "Frequency" => "Often",
            _ => options[0]!["value"]!.GetValue<string>(),
        };
    }

    private static async Task AnswerAllAsync(Session agent, string attemptId, JsonNode mine)
    {
        foreach (var q in mine["questions"]!.AsArray())
        {
            var res = await agent.Client.PutAsJsonAsync($"/v1/assessment/attempts/{attemptId}/answers/{q!["code"]}", new { value = ValidAnswer(q) });
            await Session.ReadAsync(res, HttpStatusCode.OK);
        }
    }

    [Fact]
    public void Spreadsheet_imports_all_184_questions_with_conditions_and_ranges()
    {
        using var stream = File.OpenRead(TestApp.QuestionBankPath());
        var (t, issues) = QuestionBankService.BuildFromRows(TabularFile.Read(stream, "bank.xlsx", "Questions"), DateTimeOffset.UtcNow);
        Assert.Empty(issues);
        Assert.Equal(184, t.Questions.Count);
        Assert.Equal(15, t.Sections.Count);
        Assert.Equal(7, t.Questions.Count(q => q.Condition is not null));
        var hours = t.Questions.Single(q => q.Code == "Q2.4");
        Assert.Equal((0m, 80m), (hours.Min!.Value, hours.Max!.Value));
        Assert.True(t.Questions.Single(q => q.Code == "Q14.3").ReverseScored);
        Assert.True(t.Sections.Single(s => s.Number == 13).AllOptional);
        Assert.True(t.Sections.Single(s => s.Number == 14).Restricted);
    }

    [Fact]
    public void Planner_matches_the_worked_example()
    {
        var expected = Planner.Run(new PlannerInput(1_200_000, 30_000, 0.30m, 0.6m, 0.5m)).Single(s => s.Name == "Expected");
        Assert.Equal(40, expected.Policies);
        Assert.Equal(134, expected.Presentations);
        Assert.Equal(1_200_000, Planner.SplitMonthly(1_200_000).Sum());
        Assert.Equal(1001, Planner.SplitMonthly(1001).Sum());
    }

    [Fact]
    public async Task Agent_answers_resumes_and_submits_once_then_edits_are_blocked()
    {
        var (agent, _, _) = await AssignedAgentAsync();
        var mine = await agent.GetJsonAsync("/v1/assessment");
        Assert.True(mine["assigned"]!.GetValue<bool>());
        Assert.Null(mine["attemptId"]);
        Assert.Equal(184, mine["questions"]!.AsArray().Count);

        var start = await Session.ReadAsync(await agent.Client.PostAsync("/v1/assessment/start", null), HttpStatusCode.OK);
        var attemptId = start["attemptId"]!.GetValue<string>();
        var again = await Session.ReadAsync(await agent.Client.PostAsync("/v1/assessment/start", null), HttpStatusCode.OK);
        Assert.Equal(attemptId, again["attemptId"]!.GetValue<string>());

        // Type checks and ranges
        var res = await agent.Client.PutAsJsonAsync($"/v1/assessment/attempts/{attemptId}/answers/Q2.4", new { value = 120 });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        res = await agent.Client.PutAsJsonAsync($"/v1/assessment/attempts/{attemptId}/answers/Q1.2", new { value = "Klingon" });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);

        // Conditional question appears only after its trigger answer
        res = await agent.Client.PutAsJsonAsync($"/v1/assessment/attempts/{attemptId}/answers/Q2.2", new { value = "Yes" });
        var saved = await Session.ReadAsync(res, HttpStatusCode.OK);
        Assert.NotEqual("Q2.3", saved["nextCode"]!.GetValue<string>());

        // Submitting early lists what is missing
        res = await agent.Client.PostAsync($"/v1/assessment/attempts/{attemptId}/submit", null);
        var err = await Session.ReadAsync(res, HttpStatusCode.BadRequest);
        Assert.Equal("attempt.incomplete", err["code"]!.GetValue<string>());

        await AnswerAllAsync(agent, attemptId, mine);
        var resumed = await agent.GetJsonAsync("/v1/assessment");
        Assert.Equal(0, resumed["progress"]!["requiredMissing"]!.GetValue<int>());

        var profile = await Session.ReadAsync(await agent.Client.PostAsync($"/v1/assessment/attempts/{attemptId}/submit", null), HttpStatusCode.OK);
        Assert.NotEmpty(profile["scores"]!.AsArray());
        var profile2 = await Session.ReadAsync(await agent.Client.PostAsync($"/v1/assessment/attempts/{attemptId}/submit", null), HttpStatusCode.OK);
        Assert.Equal(profile["id"]!.GetValue<string>(), profile2["id"]!.GetValue<string>());

        res = await agent.Client.PutAsJsonAsync($"/v1/assessment/attempts/{attemptId}/answers/Q1.1", new { value = "Changed" });
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.NotNull((await agent.GetJsonAsync("/v1/assessment/profile"))["scores"]);
    }

    [Fact]
    public async Task Admin_reopens_with_reason_and_history_is_kept()
    {
        var (agent, agentId, _) = await AssignedAgentAsync();
        var owner = await app.OwnerAsync();
        var mine = await agent.GetJsonAsync("/v1/assessment");
        var attemptId = (await Session.ReadAsync(await agent.Client.PostAsync("/v1/assessment/start", null), HttpStatusCode.OK))["attemptId"]!.GetValue<string>();
        await AnswerAllAsync(agent, attemptId, mine);
        await Session.ReadAsync(await agent.Client.PostAsync($"/v1/assessment/attempts/{attemptId}/submit", null), HttpStatusCode.OK);

        var res = await owner.Client.PostAsJsonAsync($"/v1/admin/assessment/attempts/{attemptId}/reopen", new { reason = "" });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var reopened = await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/assessment/attempts/{attemptId}/reopen", new { reason = "Agent typed wrong FY figures" }), HttpStatusCode.OK);
        var newId = reopened["attemptId"]!.GetValue<string>();
        Assert.NotEqual(attemptId, newId);

        res = await agent.Client.PutAsJsonAsync($"/v1/assessment/attempts/{newId}/answers/Q5.2", new { value = 450000 });
        await Session.ReadAsync(res, HttpStatusCode.OK);
        var view = await owner.GetJsonAsync($"/v1/admin/assessment/agents/{agentId}");
        Assert.Equal("in_progress", view["state"]!.GetValue<string>());
        Assert.Equal(2, view["history"]!.AsArray().Count);
        Assert.Contains(view["history"]!.AsArray(), h => h!["status"]!.GetValue<string>() == "Superseded");
    }

    [Fact]
    public async Task Editing_a_published_bank_creates_a_new_version_and_live_attempts_stay_pinned()
    {
        var (agent, _, _) = await AssignedAgentAsync();
        var owner = await app.OwnerAsync();
        var attemptId = (await Session.ReadAsync(await agent.Client.PostAsync("/v1/assessment/start", null), HttpStatusCode.OK))["attemptId"]!.GetValue<string>();

        var draft = await Session.ReadAsync(await owner.Client.PostAsync("/v1/admin/assessment/draft", null), HttpStatusCode.OK);
        var draftId = draft["template"]!["id"]!.GetValue<string>();
        Assert.Equal("Draft", draft["template"]!["status"]!.GetValue<string>());
        // Same draft on a second call
        var draft2 = await Session.ReadAsync(await owner.Client.PostAsync("/v1/admin/assessment/draft", null), HttpStatusCode.OK);
        Assert.Equal(draftId, draft2["template"]!["id"]!.GetValue<string>());

        var code = "QX" + Random.Shared.Next(100, 999);
        var added = await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/assessment/templates/{draftId}/questions",
            new { code, sectionNumber = 7, type = "SingleChoice", text = "Which day do you plan prospecting?", required = false, sensitive = false, dimension = "Prospecting",
                  reverseScored = false, options = new[] { new { value = "Monday" }, new { value = "Saturday" } } }), HttpStatusCode.OK);
        var qid = added["id"]!.GetValue<string>();
        var edited = await Session.ReadAsync(await owner.Client.PutAsJsonAsync($"/v1/admin/assessment/templates/{draftId}/questions/{qid}",
            new { code, sectionNumber = 7, type = "SingleChoice", text = "Which day do you usually prospect?", textI18n = new Dictionary<string, string> { ["hi"] = "आप आमतौर पर किस दिन प्रॉस्पेक्टिंग करते हैं?" },
                  required = true, sensitive = false, dimension = "Prospecting", reverseScored = false, options = new[] { new { value = "Monday" }, new { value = "Saturday" }, new { value = "Daily" } } }), HttpStatusCode.OK);
        Assert.Equal(3, edited["options"]!.AsArray().Count);

        // A question others depend on cannot be deleted
        var q22 = draft["questions"]!.AsArray().First(q => q!["code"]!.GetValue<string>() == "Q2.2")!["id"]!.GetValue<string>();
        Assert.Equal(HttpStatusCode.Conflict, (await owner.Client.DeleteAsync($"/v1/admin/assessment/templates/{draftId}/questions/{q22}")).StatusCode);
        var q11 = draft["questions"]!.AsArray().First(q => q!["code"]!.GetValue<string>() == "Q1.6")!["id"]!.GetValue<string>();
        Assert.Equal(HttpStatusCode.NoContent, (await owner.Client.DeleteAsync($"/v1/admin/assessment/templates/{draftId}/questions/{q11}")).StatusCode);

        var published = await Session.ReadAsync(await owner.Client.PostAsync($"/v1/admin/assessment/templates/{draftId}/publish", null), HttpStatusCode.OK);
        Assert.Equal("Published", published["status"]!.GetValue<string>());
        // Published versions are read-only
        var res = await owner.Client.DeleteAsync($"/v1/admin/assessment/templates/{draftId}/questions/{qid}");
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);

        // The agent who started earlier still sees the version they started on
        var mine = await agent.GetJsonAsync("/v1/assessment");
        Assert.Equal(attemptId, mine["attemptId"]!.GetValue<string>());
        Assert.DoesNotContain(mine["questions"]!.AsArray(), q => q!["code"]!.GetValue<string>() == code);
        Assert.Contains(mine["questions"]!.AsArray(), q => q!["code"]!.GetValue<string>() == "Q1.6");

        // A new agent gets the new version, in Hindi where translated
        var (agent2, _) = await app.OnboardedAgentAsync(Guid.Parse((await owner.GetJsonAsync("/v1/admin/assessment/assignments")).AsArray()[0]!["cohortId"]!.GetValue<string>()));
        var mine2 = await agent2.GetJsonAsync("/v1/assessment?locale=hi");
        var newQ = mine2["questions"]!.AsArray().First(q => q!["code"]!.GetValue<string>() == code)!;
        Assert.StartsWith("आप", newQ["text"]!.GetValue<string>());
    }

    [Fact]
    public async Task Restricted_sections_are_hidden_from_admins_who_are_not_assigned()
    {
        var (agent, agentId, _) = await AssignedAgentAsync();
        var owner = await app.OwnerAsync();
        var attemptId = (await Session.ReadAsync(await agent.Client.PostAsync("/v1/assessment/start", null), HttpStatusCode.OK))["attemptId"]!.GetValue<string>();
        await Session.ReadAsync(await agent.Client.PutAsJsonAsync($"/v1/assessment/attempts/{attemptId}/answers/Q14.3", new { value = "Often" }), HttpStatusCode.OK);

        var creds = await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/staff",
            new { fullName = "Ops", email = $"ops{Guid.NewGuid():N}@example.com", roleCode = "admin", scope = "All" }), HttpStatusCode.OK);
        var temp = creds["temporaryPassword"]!.GetValue<string>();
        var ops = await app.LoginAsync(creds["identifier"]!.GetValue<string>(), temp);
        await ops.ChangePasswordAsync(temp, "Ops-Strong-Pass-2");
        await ops.EnableMfaAsync();
        await ops.AcceptRequiredConsentsAsync();

        var view = await ops.GetJsonAsync($"/v1/admin/assessment/agents/{agentId}");
        var s14 = view["sections"]!.AsArray().First(s => s!["number"]!.GetValue<int>() == 14)!;
        Assert.True(s14["hidden"]!.GetValue<bool>());
        Assert.Empty(s14["answers"]!.AsArray());
        var ownerView = await owner.GetJsonAsync($"/v1/admin/assessment/agents/{agentId}");
        Assert.False(ownerView["sections"]!.AsArray().First(s => s!["number"]!.GetValue<int>() == 14)!["hidden"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Goals_lock_once_and_reset_needs_a_different_approver()
    {
        var (agent, agentId, _) = await AssignedAgentAsync();
        var owner = await app.OwnerAsync();
        var mine = await agent.GetJsonAsync("/v1/goals");
        Assert.True(mine["metrics"]!.AsArray().Count >= 4);

        var plan = await Session.ReadAsync(await agent.Client.PostAsJsonAsync("/v1/goals/plan",
            new { annualPremium = 1_200_000, averagePremium = 30_000, closeRate = 0.3, presentationRate = 0.6, contactRate = 0.5 }), HttpStatusCode.OK);
        Assert.Equal(134, plan.AsArray().First(s => s!["name"]!.GetValue<string>() == "Expected")!["presentations"]!.GetValue<decimal>());

        var values = new Dictionary<string, decimal> { ["annual_fyp"] = 1_200_000, ["annual_policies"] = 40, ["weekly_meetings"] = 5, ["weekly_presentations"] = 3 };
        Assert.Equal(HttpStatusCode.NoContent, (await agent.Client.PutAsJsonAsync("/v1/goals/draft", values)).StatusCode);
        Assert.Equal(1_200_000, (await agent.GetJsonAsync("/v1/goals"))["draft"]!["annual_fyp"]!.GetValue<decimal>());

        var res = await agent.Client.PostAsJsonAsync("/v1/goals/submit", new { values, declarationAccepted = false });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var bad = new Dictionary<string, decimal>(values) { ["annual_policies"] = 0 };
        res = await agent.Client.PostAsJsonAsync("/v1/goals/submit", new { values = bad, declarationAccepted = true });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);

        var v1 = await Session.ReadAsync(await agent.Client.PostAsJsonAsync("/v1/goals/submit",
            new { values, declarationAccepted = true, plan = new { annualPremium = 1_200_000, averagePremium = 30_000, closeRate = 0.3, presentationRate = 0.6, contactRate = 0.5 } }), HttpStatusCode.OK);
        Assert.Equal(1, v1["version"]!.GetValue<int>());
        Assert.Equal(100_000, v1["monthly"]!["annual_fyp"]![0]!.GetValue<decimal>());
        Assert.Equal(HttpStatusCode.Conflict, (await agent.Client.PostAsJsonAsync("/v1/goals/submit", new { values, declarationAccepted = true })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await agent.Client.PutAsJsonAsync("/v1/goals/draft", values)).StatusCode);

        // The database itself refuses to change a locked goal
        await using (var db = app.Db())
        {
            var ex = await Assert.ThrowsAnyAsync<Exception>(() =>
                db.Database.ExecuteSqlRawAsync("UPDATE goals.goal_versions SET version_number = 9 WHERE id = {0}", Guid.Parse(v1["id"]!.GetValue<string>())));
            Assert.Contains("insert-only", ex.Message);
        }

        // Agent asks for a reset; the owner approves; a new version becomes current
        var proposed = new Dictionary<string, decimal>(values) { ["annual_fyp"] = 1_500_000 };
        res = await agent.Client.PostAsJsonAsync("/v1/goals/reset-requests", new { reason = "short", proposed });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var reset = await Session.ReadAsync(await agent.Client.PostAsJsonAsync("/v1/goals/reset-requests",
            new { reason = "Two big corporate clients confirmed for March.", proposed }), HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.Conflict, (await agent.Client.PostAsJsonAsync("/v1/goals/reset-requests", new { reason = "Another reason that is long enough", proposed })).StatusCode);

        // An agent cannot approve
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.Client.PostAsJsonAsync($"/v1/admin/goals/reset-requests/{reset["id"]}/approve", new { note = "ok" })).StatusCode);
        var decided = await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/goals/reset-requests/{reset["id"]}/approve", new { note = "Agreed" }), HttpStatusCode.OK);
        Assert.Equal("Approved", decided["status"]!.GetValue<string>());
        var after = await agent.GetJsonAsync("/v1/goals");
        Assert.Equal(2, after["current"]!["version"]!.GetValue<int>());
        Assert.Equal(1_500_000, after["current"]!["values"]!["annual_fyp"]!.GetValue<decimal>());
        Assert.Equal(2, (await agent.GetJsonAsync("/v1/goals/history")).AsArray().Count);

        // When the owner raises a reset on the agent's behalf, the owner cannot approve it
        var own = await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/goals/agents/{agentId}/reset-requests",
            new { reason = "Correcting a typo in the policies figure.", proposed = values }), HttpStatusCode.OK);
        res = await owner.Client.PostAsJsonAsync($"/v1/admin/goals/reset-requests/{own["id"]}/approve", new { note = "self" });
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);

        var register = await owner.GetJsonAsync("/v1/admin/goals");
        var row = register.AsArray().First(r => r!["agentId"]!.GetValue<string>() == agentId.ToString())!;
        Assert.True(row["pendingReset"]!.GetValue<bool>());
        Assert.Equal(2, row["version"]!.GetValue<int>());
    }

    [Fact]
    public async Task Modules_answer_404_while_switched_off()
    {
        var (agent, _, _) = await AssignedAgentAsync();
        var owner = await app.OwnerAsync();
        await owner.Client.PutAsJsonAsync("/v1/admin/feature-flags/goals", new { enabled = false, reason = "test" });
        try { Assert.Equal(HttpStatusCode.NotFound, (await agent.Client.GetAsync("/v1/goals")).StatusCode); }
        finally { await owner.Client.PutAsJsonAsync("/v1/admin/feature-flags/goals", new { enabled = true, reason = "test" }); }
    }
}
