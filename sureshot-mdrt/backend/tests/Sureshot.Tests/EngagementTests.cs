using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sureshot.Application.Engagement;
using Sureshot.Domain.Engagement;

namespace Sureshot.Tests;

[Collection("api")]
public class EngagementTests(TestApp app)
{
    private static object Template(string code) => new
    {
        code, name = "Test morning " + code, category = 0, link = "/today",
        variants = new Dictionary<string, object>
        {
            ["en"] = new { title = "Day {day}: plan your day, {name}", body = "Call target {calls_target}. Cohort {cohort}." },
            ["hi"] = new { title = "दिन {day}: योजना बनाएँ, {name}", body = "कॉल लक्ष्य {calls_target}।" },
        },
    };

    [Fact]
    public async Task Campaign_needs_approval_renders_each_language_and_sends_once_per_period()
    {
        var owner = await app.OwnerAsync();
        var (cohortId, agent, agentId) = await app.RunningCohortAgentAsync(4);
        var code = "t_" + Guid.NewGuid().ToString("N")[..6];
        var t = await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/engagement/templates", Template(code)), HttpStatusCode.OK);
        var tid = t["id"]!.GetValue<string>();
        Assert.False(t["isApproved"]!.GetValue<bool>());

        var c = await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/engagement/campaigns", new
        {
            name = "Morning " + code, templateId = tid, cohortId, condition = 0, recurrence = 1, sendAt = "08:00", channels = new[] { "in_app", "push" },
        }), HttpStatusCode.OK);
        var cid = c["id"]!.GetValue<string>();

        // Not approved: cannot be sent.
        var res = await owner.Client.PostAsync($"/v1/admin/engagement/campaigns/{cid}/send-now", null);
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        await Session.ReadAsync(await owner.Client.PostAsync($"/v1/admin/engagement/templates/{tid}/approve", null), HttpStatusCode.OK);

        // Preview: one recipient in English with tokens filled.
        var pv = await owner.GetJsonAsync($"/v1/admin/engagement/campaigns/{cid}/preview");
        Assert.Equal(1, pv["recipients"]!.GetValue<int>());
        var sample = pv["samples"]![0]!;
        Assert.Equal("en", sample["locale"]!.GetValue<string>());
        Assert.StartsWith("Day 5: plan your day,", sample["title"]!.GetValue<string>());
        Assert.DoesNotContain("{", sample["body"]!.GetValue<string>());

        // The agent switches to Hindi; the next send uses the Hindi variant.
        Assert.True((await agent.Client.PutAsJsonAsync("/v1/me/language", new { locale = "hi" })).IsSuccessStatusCode);
        var sent = await Session.ReadAsync(await owner.Client.PostAsync($"/v1/admin/engagement/campaigns/{cid}/send-now", null), HttpStatusCode.OK);
        Assert.Equal(1, sent["recipients"]!.GetValue<int>());
        var inbox = await agent.GetJsonAsync("/v1/notifications");
        Assert.Contains(inbox["items"]!.AsArray(), n => n!["title"]!.GetValue<string>().StartsWith("दिन 5"));

        // Scheduled runs are idempotent per period.
        await using (var db = app.Db())
        {
            var camp = await db.NotificationCampaigns.FirstAsync(x => x.Id == Guid.Parse(cid));
            camp.Status = CampaignStatus.Scheduled; camp.SendAt = new TimeOnly(0, 0);
            await db.SaveChangesAsync();
        }
        using (var scope = app.Services.CreateScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<CampaignService>();
            var first = await svc.RunDueAsync();
            var second = await svc.RunDueAsync();
            Assert.True(first >= 1);
            Assert.Equal(0, second);
        }

        // Language fallback is recorded when a variant is missing.
        await using (var db = app.Db())
            await db.Users.Where(u => u.Id == agentId).ExecuteUpdateAsync(s => s.SetProperty(u => u.Locale, "ta"));
        pv = await owner.GetJsonAsync($"/v1/admin/engagement/campaigns/{cid}/preview");
        Assert.True(pv["samples"]![0]!["fallback"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Deliveries_respect_preferences_retire_bad_tokens_and_can_be_tracked()
    {
        var owner = await app.OwnerAsync();
        var (_, agent, agentId) = await app.RunningCohortAgentAsync(2);

        // No quiet hours so push goes out now; WhatsApp is not opted in.
        await Session.ReadAsync(await agent.Client.PutAsJsonAsync("/v1/me/preferences", new
        {
            quietFrom = (string?)null, quietTo = (string?)null, push = true, email = true, whatsApp = false, mutedCategories = new int[0],
        }), HttpStatusCode.OK);
        var good = "tok-" + Guid.NewGuid().ToString("N");
        Assert.Equal(HttpStatusCode.NoContent, (await agent.Client.PostAsJsonAsync("/v1/me/devices", new { platform = "android", token = "bad-token", appVersion = "1.0" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await agent.Client.PostAsJsonAsync("/v1/me/devices", new { platform = "android", token = good, appVersion = "1.0" })).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await owner.Client.PostAsJsonAsync($"/v1/admin/engagement/agents/{agentId}/poke", new { message = "Great work yesterday, keep going!" })).StatusCode);
        await using (var db = app.Db())
        {
            // Make the bad token the most recent so it is tried first.
            await db.Devices.Where(d => d.Token == "bad-token").ExecuteUpdateAsync(s => s.SetProperty(d => d.LastSeenAt, DateTimeOffset.UtcNow.AddMinutes(5)));
        }
        using (var scope = app.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<DeliveryService>().ProcessQueueAsync();

        Assert.Contains(app.Push.Sent, m => m.Address == good && m.Body == "Great work yesterday, keep going!");
        await using (var db = app.Db())
        {
            Assert.NotNull((await db.Devices.FirstAsync(d => d.Token == "bad-token")).InvalidatedAt);
            var d = await db.NotificationDeliveries.Where(x => x.UserId == agentId && x.Channel == "push").SingleAsync();
            Assert.Equal(DeliveryStatus.Sent, d.Status);
        }

        // Muting motivation skips push for campaigns but a personal poke still arrives.
        await Session.ReadAsync(await agent.Client.PutAsJsonAsync("/v1/me/preferences", new
        {
            quietFrom = (string?)null, quietTo = (string?)null, push = true, email = true, whatsApp = true, mutedCategories = new[] { 0 },
        }), HttpStatusCode.OK);
        var prefs = await agent.GetJsonAsync("/v1/me/preferences");
        Assert.NotNull(prefs["whatsAppOptInAt"]);
        using (var scope = app.Services.CreateScope())
        {
            var ds = scope.ServiceProvider.GetRequiredService<DeliveryService>();
            await ds.SendAsync(agentId, NotificationCategory.Motivation, "Morning", "Plan your day", "/today", new() { "in_app", "push", "whatsapp" }, "en", false, null, null, null, default);
            await scope.ServiceProvider.GetRequiredService<Sureshot.Application.Common.IAppDbContext>().SaveChangesAsync();
        }
        await using (var db = app.Db())
        {
            var rows = await db.NotificationDeliveries.Where(x => x.UserId == agentId && x.Title == "Morning").ToListAsync();
            Assert.All(rows, r => Assert.Equal(DeliveryStatus.Skipped, r.Status));
        }

        var stats = await owner.GetJsonAsync("/v1/admin/engagement/deliveries");
        Assert.True(stats["byChannel"]!["push"]!["Sent"]!.GetValue<int>() >= 1);
        // Agents cannot see delivery tracking.
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.Client.GetAsync("/v1/admin/engagement/deliveries")).StatusCode);
    }

    [Fact]
    public async Task Sessions_can_be_listed_and_signed_out()
    {
        var (_, agent, _) = await app.RunningCohortAgentAsync(1);
        var list = (await agent.GetJsonAsync("/v1/me/sessions")).AsArray();
        Assert.NotEmpty(list);
        Assert.Contains(list, s => s!["current"]!.GetValue<bool>());
        var fam = list[0]!["familyId"]!.GetValue<string>();
        Assert.Equal(HttpStatusCode.NoContent, (await agent.Client.DeleteAsync($"/v1/me/sessions/{fam}")).StatusCode);
        // Signing out the current session ends it at once.
        Assert.Equal(HttpStatusCode.Unauthorized, (await agent.Client.GetAsync("/v1/me/sessions")).StatusCode);
    }

    [Theory]
    [InlineData(21, 30, 7, 0, 23, 0, true)]
    [InlineData(21, 30, 7, 0, 6, 59, true)]
    [InlineData(21, 30, 7, 0, 12, 0, false)]
    public void Quiet_hours_cross_midnight(int fh, int fm, int th, int tm, int nowH, int nowM, bool quiet)
    {
        var p = new UserPreference { QuietFrom = new(fh, fm), QuietTo = new(th, tm) };
        var ist = TimeSpan.FromHours(5.5);
        var now = new DateTimeOffset(2027, 1, 12, nowH, nowM, 0, ist);
        var until = DeliveryService.QuietUntil(p, "Asia/Kolkata", now);
        Assert.Equal(quiet, until is not null);
        if (until is { } u) Assert.Equal(new TimeSpan(th, tm, 0), u.ToOffset(ist).TimeOfDay);
    }

    [Fact]
    public void Due_keys_follow_recurrence()
    {
        var monday = new DateOnly(2027, 1, 11);
        Assert.Equal("week:2027-01-11", CampaignService.DueKey(new NotificationCampaign { Recurrence = Recurrence.Weekly, DayOfWeek = 1 }, monday));
        Assert.Null(CampaignService.DueKey(new NotificationCampaign { Recurrence = Recurrence.Weekly, DayOfWeek = 3 }, monday));
        Assert.Equal("month:2027-02", CampaignService.DueKey(new NotificationCampaign { Recurrence = Recurrence.Monthly, DayOfMonth = 31 }, new DateOnly(2027, 2, 28)));
        Assert.Null(CampaignService.DueKey(new NotificationCampaign { Recurrence = Recurrence.Once, Date = monday }, monday.AddDays(1)));
    }
}
