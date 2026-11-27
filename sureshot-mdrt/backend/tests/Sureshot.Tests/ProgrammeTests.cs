using System.Net;
using System.Net.Http.Json;
using Sureshot.Application.Daily;
using Sureshot.Domain.Daily;
using Sureshot.Domain.Programme;
using Sureshot.Application.Performance;

namespace Sureshot.Tests;

[Collection("api")]
public class ProgrammeTests(TestApp app)
{
    [Fact]
    public void Performance_colour_follows_discipline_tasks_meetings_attendance_and_goal()
    {
        var targets = new Dictionary<string, decimal> { ["calls"] = 10, ["prospects"] = 2, ["meetings"] = 1, ["presentations"] = 1 };
        IReadOnlyDictionary<string, decimal> Day(decimal calls, decimal pros, decimal meet, decimal pres) =>
            new Dictionary<string, decimal> { ["calls"] = calls, ["prospects"] = pros, ["meetings"] = meet, ["presentations"] = pres };
        var full = Enumerable.Range(0, 6).Select(_ => Day(10, 2, 1, 1)).ToList();
        // Every measure met: green, nothing to focus on.
        var g = PerformanceScoreService.Compute(new(95, targets, full, 6, 4, 4, 1_200_000, 40_000, 12, 365), 80, 50)!;
        Assert.Equal("green", g.Band);
        Assert.Null(g.Focus);
        Assert.Null(g.ToNextBand);
        Assert.Equal(new[] { "discipline", "tasks", "meetings", "attendance", "goal" }, g.Parts.Select(p => p.Key));
        // Half the activity and half the sessions: orange, with the gap to green.
        var half = Enumerable.Range(0, 6).Select(_ => Day(5, 1, 0.5m, 0.5m)).ToList();
        var a = PerformanceScoreService.Compute(new(70, targets, half, 6, 4, 2, 0, 0, 12, 365), 80, 50)!;
        Assert.Equal("amber", a.Band);
        Assert.Equal(80 - a.Score, a.ToNextBand);
        // Barely reporting, no sessions, nothing verified against a goal: red, and the focus is the weakest measure.
        var r = PerformanceScoreService.Compute(new(20, targets, new List<IReadOnlyDictionary<string, decimal>> { Day(2, 0, 0, 0) }, 6, 3, 0, 1_200_000, 0, 60, 365), 80, 50)!;
        Assert.Equal("red", r.Band);
        Assert.Contains(r.Focus, new[] { "meetings", "attendance", "goal" });
        // Nothing measurable yet: no colour at all.
        Assert.Null(PerformanceScoreService.Compute(new(null, new Dictionary<string, decimal>(), [], 0, 0, 0, 0, 0, 1, 365), 80, 50));
    }

    private static TaskDefinition T(string code, TaskType type, decimal weight, string? activity = null, decimal? target = null, int cap = 100) =>
        new() { Code = code, Title = code, Type = type, Weight = weight, ActivityCode = activity, Target = target, MaxCreditPercent = cap, Days = new() { 1, 2, 3, 4, 5, 6, 7 } };

    [Fact]
    public void Discipline_matches_the_blueprint_worked_example()
    {
        // Blueprint 8.3: planning 1 done, prospecting 2 done, meetings 2 half, follow-ups 2 missed, learning 1 done, review 1 done = 6 / 9 = 66.7%.
        var day = new DateOnly(2027, 1, 12);
        var tasks = new List<TaskDefinition>
        {
            T("plan", TaskType.Checkbox, 1), T("prospects", TaskType.Numeric, 2, "prospects"), T("meetings", TaskType.Numeric, 2, "meetings"),
            T("followups", TaskType.Numeric, 2, "followups", 3), T("learning", TaskType.Duration, 1, null, 20), T("review", TaskType.Notes, 1),
        };
        var report = new DailyReport { Date = day, Values = new() { ["prospects"] = 6, ["meetings"] = 1, ["followups"] = 0 } };
        var entries = new List<TaskEntry>
        {
            new() { Date = day, TaskId = tasks[0].Id, Done = true },
            new() { Date = day, TaskId = tasks[4].Id, Value = 25 },
            new() { Date = day, TaskId = tasks[5].Id, Notes = "Referrals worked; call earlier tomorrow." },
        };
        var targets = new Dictionary<string, decimal> { ["prospects"] = 5, ["meetings"] = 2 };
        var results = DailyService.DayResults(day, report, entries, tasks, targets);
        var sum = DisciplineCalculator.Sum(results);
        Assert.Equal(6m, sum.Earned);   // prospects 6/5 is capped at 100%, learning 25/20 too
        Assert.Equal(9m, sum.Possible);
        Assert.Equal(67, sum.Percent);
        // A task allowed to overachieve can give more than its weight; a task with no target is not applicable.
        var over = T("calls", TaskType.Numeric, 1, "calls", 10, cap: 150);
        var none = T("policies", TaskType.Numeric, 1, "policies");
        var r2 = DailyService.DayResults(day, new DailyReport { Date = day, Values = new() { ["calls"] = 20, ["policies"] = 1 } }, new List<TaskEntry>(), new List<TaskDefinition> { over, none }, new Dictionary<string, decimal>());
        Assert.Equal(1.5m, r2.Single(r => r.Code == "calls").Completion);
        Assert.False(r2.Single(r => r.Code == "policies").Applicable);
        // Nothing applicable reads "not applicable", never 0%.
        Assert.Null(DisciplineCalculator.Sum(r2.Where(r => r.Code == "policies")).Percent);
    }

    [Fact]
    public void Discipline_excludes_leave_holidays_and_open_days_and_sums_periods()
    {
        var day1 = new DateOnly(2027, 1, 4); // Monday
        var c = new Cohort { Day1Date = day1, TimeZone = "Asia/Kolkata", DailyReportCutoff = new TimeOnly(23, 59), ReportGraceMinutes = 120 };
        var today = day1.AddDays(9); // Wednesday of week 2, still open
        var now = DailyService.Cutoff(c, today).AddHours(-5);
        var calls = T("calls", TaskType.Numeric, 2, "calls", 10);
        var plan = T("plan", TaskType.Checkbox, 1);
        var tasks = new List<TaskDefinition> { calls, plan };
        var reports = new List<DailyReport>();
        var entries = new List<TaskEntry>();
        // Days 1-5 full marks; day 6 late with half the calls; days 7-8 approved leave (would score 0); day 9 missed; day 10 open.
        for (var i = 0; i < 5; i++)
        {
            reports.Add(new DailyReport { Date = day1.AddDays(i), Values = new() { ["calls"] = 10 } });
            entries.Add(new TaskEntry { Date = day1.AddDays(i), TaskId = plan.Id, Done = true });
        }
        reports.Add(new DailyReport { Date = day1.AddDays(5), Status = ReportStatus.Late, Values = new() { ["calls"] = 5 } });
        var off = new HashSet<DateOnly> { day1.AddDays(6), day1.AddDays(7) };
        var d = DailyService.ComputeDiscipline(c, today, now, reports, entries, tasks, off, new Dictionary<string, decimal>());
        // Counted days: 1-6 and 9 → earned 5×3 + 1 + 0 = 16 of 7×3 = 21 → 76%.
        Assert.Equal(7, d.EligibleDays);
        Assert.Equal((5, 1, 1), (d.OnTime, d.Late, d.Missed));
        Assert.Equal(76, d.Score);
        Assert.Equal(16m, d.Earned);
        Assert.Equal(21m, d.Possible);
        Assert.Equal(0, d.Streak);
        // Week 2 so far is only day 9 (missed): 0 of 3. Today has nothing recorded: 0 of 3 (shown, not counted overall).
        Assert.Equal(0, d.Week);
        Assert.Equal(0, d.Today);
        Assert.Contains(d.MissedTasks!, m => m.Date == day1.AddDays(8) && m.Code == "calls");
        // Not a simple average of daily percentages: day 6 scored 2 of 3 but carries the same weight as the others.
        Assert.Equal(76, (int)Math.Round(100m * 16 / 21));
    }

    [Fact]
    public async Task Agent_reports_today_and_closed_days_are_locked()
    {
        var (_, agent, _) = await app.RunningCohortAgentAsync(5);
        var today = TestApp.TodayIst();
        var home = await agent.GetJsonAsync("/v1/today");
        Assert.Equal(6, home["programmeDay"]!.GetValue<int>());
        Assert.Equal("due", home["reportState"]!.GetValue<string>());

        var saved = await Session.ReadAsync(await agent.Client.PutAsJsonAsync("/v1/daily/report",
            new { date = today.ToString("yyyy-MM-dd"), values = new Dictionary<string, decimal> { ["calls"] = 12, ["meetings"] = 2, ["unknown"] = 5 } }), HttpStatusCode.OK);
        Assert.True(saved["editable"]!.GetValue<bool>());
        Assert.Null(saved["values"]!["unknown"]);
        await Session.ReadAsync(await agent.Client.PutAsJsonAsync("/v1/daily/report",
            new { date = today.ToString("yyyy-MM-dd"), values = new Dictionary<string, decimal> { ["calls"] = 14 } }), HttpStatusCode.OK);
        Assert.Single((await agent.GetJsonAsync("/v1/daily/reports")).AsArray());

        Assert.Equal(HttpStatusCode.BadRequest, (await agent.Client.PutAsJsonAsync("/v1/daily/report", new { date = today.AddDays(1).ToString("yyyy-MM-dd"), values = new { } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await agent.Client.PutAsJsonAsync("/v1/daily/report", new { date = today.AddDays(-9).ToString("yyyy-MM-dd"), values = new { } })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await agent.Client.PutAsJsonAsync("/v1/daily/report", new { date = today.AddDays(-3).ToString("yyyy-MM-dd"), values = new { } })).StatusCode);

        home = await agent.GetJsonAsync("/v1/today");
        Assert.Equal("done", home["reportState"]!.GetValue<string>());
        var cal = await agent.GetJsonAsync($"/v1/daily/calendar?from={today.AddDays(-6):yyyy-MM-dd}&to={today.AddDays(2):yyyy-MM-dd}");
        Assert.Equal("outside", cal[0]!["state"]!.GetValue<string>());
        Assert.Equal("missed", cal[1]!["state"]!.GetValue<string>());
        Assert.Equal("reported", cal[6]!["state"]!.GetValue<string>());
        Assert.Equal("upcoming", cal[7]!["state"]!.GetValue<string>());
    }

    [Fact]
    public async Task Leave_is_requested_approved_and_notified()
    {
        var (_, agent, _) = await app.RunningCohortAgentAsync();
        var owner = await app.OwnerAsync();
        var from = TestApp.TodayIst().AddDays(3);
        var l = await Session.ReadAsync(await agent.Client.PostAsJsonAsync("/v1/leave", new { from = from.ToString("yyyy-MM-dd"), to = from.AddDays(1).ToString("yyyy-MM-dd"), reason = "Family wedding" }), HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.Conflict, (await agent.Client.PostAsJsonAsync("/v1/leave", new { from = from.AddDays(1).ToString("yyyy-MM-dd"), to = from.AddDays(2).ToString("yyyy-MM-dd"), reason = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.Client.PostAsJsonAsync($"/v1/admin/daily/leave/{l["id"]}/reject", new { note = "" })).StatusCode);
        var decided = await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/daily/leave/{l["id"]}/approve", new { note = "Enjoy" }), HttpStatusCode.OK);
        Assert.Equal("Approved", decided["status"]!.GetValue<string>());
        var notes = await agent.GetJsonAsync("/v1/notifications");
        Assert.True(notes["unread"]!.GetValue<int>() >= 1);
        Assert.Contains(notes["items"]!.AsArray(), x => x!["kind"]!.GetValue<string>() == "leave");
        Assert.Equal(HttpStatusCode.NoContent, (await agent.Client.PostAsync("/v1/notifications/read", null)).StatusCode);
        Assert.Equal(0, (await agent.GetJsonAsync("/v1/notifications"))["unread"]!.GetValue<int>());
    }

    [Fact]
    public async Task Community_posts_stay_hidden_until_approved()
    {
        var (cohortId, author, _) = await app.RunningCohortAgentAsync();
        var (peer, _) = await app.OnboardedAgentAsync(cohortId);
        var owner = await app.OwnerAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await author.Client.PostAsJsonAsync("/v1/community/posts", new { kind = "Win", body = "Closed a policy, call me on 9876543210" })).StatusCode);
        var post = await Session.ReadAsync(await author.Client.PostAsJsonAsync("/v1/community/posts", new { kind = "Win", body = "Closed my first term plan this week!" }), HttpStatusCode.OK);
        Assert.Equal("Pending", post["status"]!.GetValue<string>());
        Assert.DoesNotContain((await peer.GetJsonAsync("/v1/community/posts")).AsArray(), p => p!["id"]!.GetValue<string>() == post["id"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.Client.PostAsJsonAsync($"/v1/admin/community/posts/{post["id"]}/moderate", new { approve = false })).StatusCode);
        await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/community/posts/{post["id"]}/moderate", new { approve = true }), HttpStatusCode.OK);
        Assert.Contains((await peer.GetJsonAsync("/v1/community/posts")).AsArray(), p => p!["id"]!.GetValue<string>() == post["id"]!.GetValue<string>());
        var cheer = await Session.ReadAsync(await peer.Client.PostAsync($"/v1/community/posts/{post["id"]}/cheer", null), HttpStatusCode.OK);
        Assert.Equal(1, cheer["cheers"]!.GetValue<int>());
    }

    [Fact]
    public async Task Business_is_verified_into_progress_and_competition_ranking()
    {
        var (cohortId, a1, a1Id) = await app.RunningCohortAgentAsync();
        var (a2, _) = await app.OnboardedAgentAsync(cohortId);
        var owner = await app.OwnerAsync();
        var today = TestApp.TodayIst().ToString("yyyy-MM-dd");
        var policy = "P" + Random.Shared.Next(10_000_000, 99_999_999);
        var b1 = await Session.ReadAsync(await a1.Client.PostAsJsonAsync("/v1/business", new { date = today, policyNumber = policy, customerInitials = "R K", planName = "Term", firstYearPremium = 50000 }), HttpStatusCode.OK);
        Assert.Equal("RK", b1["customerInitials"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.Conflict, (await a2.Client.PostAsJsonAsync("/v1/business", new { date = today, policyNumber = policy, customerInitials = "X", planName = "Term", firstYearPremium = 1000 })).StatusCode);
        var b2 = await Session.ReadAsync(await a2.Client.PostAsJsonAsync("/v1/business", new { date = today, policyNumber = policy + "9", customerInitials = "S", planName = "Endowment", firstYearPremium = 20000 }), HttpStatusCode.OK);
        await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/business/{b1["id"]}/verify", new { verify = true }), HttpStatusCode.OK);
        await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/business/{b2["id"]}/verify", new { verify = true }), HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.Client.PostAsJsonAsync($"/v1/admin/business/{b1["id"]}/verify", new { verify = true })).StatusCode);

        var home = await a1.GetJsonAsync("/v1/today");
        Assert.Equal(50000, home["progress"]!["verified"]!.GetValue<decimal>());

        var comp = await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/competitions", new
        {
            cohortId, name = "Test sprint", metric = "VerifiedPremium", startDate = TestApp.TodayIst().AddDays(-3).ToString("yyyy-MM-dd"),
            endDate = TestApp.TodayIst().AddDays(3).ToString("yyyy-MM-dd"), isPublished = true,
        }), HttpStatusCode.OK);
        var board = await a2.GetJsonAsync($"/v1/competitions/{comp["id"]}/leaderboard");
        Assert.Equal(a1Id.ToString(), board["top"]![0]!["agentId"]!.GetValue<string>());
        Assert.Equal(2, board["myRow"]!["rank"]!.GetValue<int>());

        var a360 = await owner.GetJsonAsync($"/v1/admin/agents/{a1Id}/360");
        Assert.Equal(50000, a360["progress"]!["verified"]!.GetValue<decimal>());
        var summary = await owner.GetJsonAsync($"/v1/admin/reports/summary?cohortId={cohortId}");
        Assert.Equal(2, summary["verifiedPolicies"]!.GetValue<int>());
        var csv = await owner.Client.GetStringAsync($"/v1/admin/reports/agents.csv?cohortId={cohortId}");
        Assert.Contains("Premium (verified)", csv);
        Assert.Equal(HttpStatusCode.Forbidden, (await a1.Client.GetAsync("/v1/admin/reports/summary")).StatusCode);
    }

    [Fact]
    public async Task Notice_appeal_is_decided_by_someone_other_than_the_issuer()
    {
        var (_, agent, agentId) = await app.RunningCohortAgentAsync();
        var owner = await app.OwnerAsync();
        var n = await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/notices", new { agentId, kind = "Reminder", reason = "Three daily reports missed this week." }), HttpStatusCode.OK);
        var appealed = await Session.ReadAsync(await agent.Client.PostAsJsonAsync($"/v1/notices/{n["id"]}/appeal", new { text = "I was in hospital, I have the discharge note." }), HttpStatusCode.OK);
        Assert.Equal("Appealed", appealed["status"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.Client.PostAsJsonAsync($"/v1/admin/notices/{n["id"]}/decide", new { uphold = false, decision = "ok" })).StatusCode);
    }

    [Fact]
    public async Task Mentor_query_thread_and_coach_answers_only_from_approved_content()
    {
        var (_, agent, _) = await app.RunningCohortAgentAsync();
        var owner = await app.OwnerAsync();
        var q = await Session.ReadAsync(await agent.Client.PostAsJsonAsync("/v1/mentor/queries", new { category = "Sales", subject = "Pension plans", body = "How do I explain annuity options?" }), HttpStatusCode.OK);
        await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/mentor/queries/{q["id"]}/reply", new { body = "Start with the customer's retirement age." }), HttpStatusCode.OK);
        var mine = await agent.GetJsonAsync("/v1/mentor/queries");
        Assert.Equal("Answered", mine[0]!["status"]!.GetValue<string>());
        Assert.Equal(2, mine[0]!["messages"]!.AsArray().Count);

        var word = "zebracrossing" + Random.Shared.Next(1000, 9999);
        await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/library", new { title = "Draft note", kind = "Script", body = $"About {word} handling.", isPublished = true, coachApproved = false }), HttpStatusCode.OK);
        var ans = await Session.ReadAsync(await agent.Client.PostAsJsonAsync("/v1/coach/ask", new { question = $"How to handle {word}?" }), HttpStatusCode.OK);
        Assert.False(ans["found"]!.GetValue<bool>());
        await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/library", new { title = $"Approved {word}", kind = "Script", body = $"Approved guidance on {word}: listen first.", isPublished = true, coachApproved = true }), HttpStatusCode.OK);
        ans = await Session.ReadAsync(await agent.Client.PostAsJsonAsync("/v1/coach/ask", new { question = $"How to handle {word}?" }), HttpStatusCode.OK);
        Assert.True(ans["found"]!.GetValue<bool>());
        Assert.Contains("listen first", ans["answer"]!.GetValue<string>());
        Assert.Single(ans["sources"]!.AsArray());
    }

    [Fact]
    public async Task Academy_quiz_must_be_passed_to_count()
    {
        var (_, agent, _) = await app.RunningCohortAgentAsync();
        var owner = await app.OwnerAsync();
        var course = await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/academy/courses", new { title = "Quiz course", isPublished = true, sortOrder = 9 }), HttpStatusCode.OK);
        var lesson = await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/academy/courses/{course["id"]}/lessons", new
        {
            order = 1, title = "Check", kind = "Quiz", minutes = 2, passMark = 100,
            quiz = new[] { new { question = "2+2?", options = new[] { "3", "4" }, correctIndex = 1 } },
        }), HttpStatusCode.OK);
        var fail = await Session.ReadAsync(await agent.Client.PostAsJsonAsync($"/v1/academy/lessons/{lesson["id"]}/complete", new { answers = new[] { 0 } }), HttpStatusCode.OK);
        Assert.False(fail["passed"]!.GetValue<bool>());
        Assert.Null(fail["correctIndexes"]);
        var pass = await Session.ReadAsync(await agent.Client.PostAsJsonAsync($"/v1/academy/lessons/{lesson["id"]}/complete", new { answers = new[] { 1 } }), HttpStatusCode.OK);
        Assert.True(pass["passed"]!.GetValue<bool>());
        var detail = await agent.GetJsonAsync($"/v1/academy/courses/{course["id"]}");
        Assert.Equal(1, detail["course"]!["completed"]!.GetValue<int>());
    }
}
