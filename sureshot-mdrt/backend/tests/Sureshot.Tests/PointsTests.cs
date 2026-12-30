using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sureshot.Application.Common;
using Sureshot.Application.Engagement;
using Sureshot.Application.Governance;
using Sureshot.Domain.Daily;
using Sureshot.Domain.Engagement;
using Sureshot.Domain.Governance;
using Sureshot.Infrastructure.Messaging;

namespace Sureshot.Tests;

[Collection("api")]
public class PointsTests(TestApp app)
{
    private static object Report(int calls = 3) => new { date = TestApp.TodayIst().ToString("yyyy-MM-dd"), values = new Dictionary<string, decimal> { ["calls"] = calls } };

    private async Task<T> With<T>(Func<IServiceProvider, Task<T>> f) { using var scope = app.Services.CreateScope(); return await f(scope.ServiceProvider); }

    [Fact]
    public async Task Report_earns_points_once_and_shows_in_balance_and_league()
    {
        var (_, agent, agentId) = await app.RunningCohortAgentAsync(3);
        var first = await Session.ReadAsync(await agent.Client.PutAsJsonAsync("/v1/daily/report", Report()), HttpStatusCode.OK);
        // Late in the evening (India time) a report counts as late and earns nothing, so follow what the server recorded.
        var onTime = first["status"]!.GetValue<string>() == "Submitted";
        Assert.Equal(onTime ? 10 : 0, first["award"]!["points"]!.GetValue<int>());
        var again = await Session.ReadAsync(await agent.Client.PutAsJsonAsync("/v1/daily/report", Report(9)), HttpStatusCode.OK);
        Assert.Equal(0, again["award"]!["points"]!.GetValue<int>());
        await With(sp => sp.GetRequiredService<PointsService>().AwardAllAsync(true));
        var mine = await agent.GetJsonAsync("/v1/points");
        Assert.Equal(onTime ? 10 : 0, mine["balance"]!.GetValue<int>());
        Assert.Equal("starter", mine["level"]!["code"]!.GetValue<string>());
        Assert.Equal(1, mine["league"]!["mine"]!["rank"]!.GetValue<int>());
        await using var db = app.Db();
        Assert.Equal(onTime ? 1 : 0, await db.PointEntries.CountAsync(p => p.UserId == agentId));
    }

    [Fact]
    public async Task Bonus_points_level_up_and_a_repeat_of_the_same_request_gives_nothing()
    {
        var owner = await app.OwnerAsync();
        var (_, agent, agentId) = await app.RunningCohortAgentAsync(2);
        var give = new { agentIds = new[] { agentId }, points = 250, reason = "Helped three new agents", requestId = Guid.NewGuid() };
        Assert.Equal(1, (await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/points/give", give), HttpStatusCode.OK))["agents"]!.GetValue<int>());
        Assert.Equal(0, (await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/points/give", give), HttpStatusCode.OK))["agents"]!.GetValue<int>());
        var mine = await agent.GetJsonAsync("/v1/points");
        Assert.Equal(250, mine["balance"]!.GetValue<int>());
        Assert.Equal("bronze", mine["level"]!["code"]!.GetValue<string>());
        var inbox = (await agent.GetJsonAsync("/v1/notifications"))["items"]!.AsArray();
        Assert.Contains(inbox, n => n!["title"]!.GetValue<string>() == "You reached Bronze level");
        Assert.Contains(inbox, n => n!["body"]!.GetValue<string>() == "Helped three new agents");
        // Agents cannot give points, and the ledger cannot be edited.
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.Client.PostAsJsonAsync("/v1/admin/points/give", give)).StatusCode);
        await using var db = app.Db();
        await Assert.ThrowsAnyAsync<Exception>(() => db.PointEntries.Where(p => p.UserId == agentId).ExecuteUpdateAsync(s => s.SetProperty(p => p.Points, 9999)));
    }

    [Fact]
    public async Task Shop_spends_points_checks_balance_and_stock_and_refunds_a_refusal()
    {
        var owner = await app.OwnerAsync();
        var (cohortId, agent, agentId) = await app.RunningCohortAgentAsync(2);
        var (other, otherId) = await app.OnboardedAgentAsync(cohortId);
        var item = await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/points/shop", new { name = "Signed book", description = "", icon = "book", cost = 100, stock = 1, isActive = true, sortOrder = 0 }), HttpStatusCode.OK);
        var itemId = item["id"]!.GetValue<string>();
        Assert.Equal(HttpStatusCode.Conflict, (await agent.Client.PostAsJsonAsync("/v1/points/redeem", new { itemId })).StatusCode);
        await owner.Client.PostAsJsonAsync("/v1/admin/points/give", new { agentIds = new[] { agentId, otherId }, points = 150, reason = "Event helpers", requestId = Guid.NewGuid() });

        // Two taps at the same moment: only one goes through.
        var taps = await Task.WhenAll(agent.Client.PostAsJsonAsync("/v1/points/redeem", new { itemId }), agent.Client.PostAsJsonAsync("/v1/points/redeem", new { itemId }));
        Assert.Single(taps, t => t.StatusCode == HttpStatusCode.OK);
        Assert.Equal(50, (await agent.GetJsonAsync("/v1/points"))["balance"]!.GetValue<int>());
        // Sold out: the other agent keeps their points.
        Assert.Equal(HttpStatusCode.Conflict, (await other.Client.PostAsJsonAsync("/v1/points/redeem", new { itemId })).StatusCode);
        Assert.Equal(150, (await other.GetJsonAsync("/v1/points"))["balance"]!.GetValue<int>());

        var reward = (await agent.GetJsonAsync("/v1/achievements/rewards")).AsArray().Single(r => r!["title"]!.GetValue<string>() == "Signed book")!["id"]!.GetValue<string>();
        await Session.ReadAsync(await owner.Client.PostAsJsonAsync($"/v1/admin/rewards/{reward}/decide", new { approve = false, note = "Out of print." }), HttpStatusCode.OK);
        var after = await agent.GetJsonAsync("/v1/points");
        Assert.Equal(150, after["balance"]!.GetValue<int>());
        Assert.Equal(1, after["shop"]!.AsArray().Single(i => i!["id"]!.GetValue<string>() == itemId)!["stock"]!.GetValue<int>());
        // Spending and refunds never change the level or the league.
        Assert.Equal(150, after["earned"]!.GetValue<int>());
        Assert.Contains((await agent.GetJsonAsync("/v1/notifications"))["items"]!.AsArray(), n => n!["title"]!.GetValue<string>() == "Signed book: not approved");
    }

    [Theory]
    [InlineData(0, "starter", 0)]
    [InlineData(199, "starter", 99)]
    [InlineData(200, "bronze", 0)]
    [InlineData(6000, "diamond", 100)]
    public void Levels_follow_lifetime_points(int points, string level, int percent)
    {
        var l = PointsService.LevelFor(points);
        Assert.Equal(level, l.Code);
        Assert.Equal(percent, l.Percent);
    }

    [Fact]
    public async Task Quick_message_previews_filters_and_sends_once()
    {
        var owner = await app.OwnerAsync();
        var (cohortId, agent, agentId) = await app.RunningCohortAgentAsync(4);
        var (reporter, reporterId) = await app.OnboardedAgentAsync(cohortId);
        await Session.ReadAsync(await reporter.Client.PutAsJsonAsync("/v1/daily/report", Report()), HttpStatusCode.OK);

        async Task<List<Guid>> Audience(string condition) =>
            (await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/engagement/quick/audience", new { condition, cohortId }), HttpStatusCode.OK))["agentIds"]!.AsArray().Select(x => x!.GetValue<Guid>()).ToList();
        Assert.Equal(2, (await Audience("Everyone")).Count);
        Assert.Equal(new[] { agentId }, await Audience("NotReportedToday"));
        Assert.Equal(new[] { reporterId }, await Audience("ReportedToday"));
        Assert.Empty(await Audience("StreakAtRisk"));
        // Both accounts were created today, so neither has gone quiet.
        Assert.Empty(await Audience("InactiveThreeDays"));

        var msg = new { requestId = Guid.NewGuid(), title = "Hello {name}", body = "Please report before 9 pm.", link = "/home#report", condition = "NotReportedToday", cohortId, push = true };
        Assert.Equal(1, (await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/engagement/quick", msg), HttpStatusCode.OK))["recipients"]!.GetValue<int>());
        Assert.Equal(0, (await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/engagement/quick", msg), HttpStatusCode.OK))["recipients"]!.GetValue<int>());
        Assert.Single((await agent.GetJsonAsync("/v1/notifications"))["items"]!.AsArray(), n => n!["title"]!.GetValue<string>() == "Hello Agent");
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.Client.PostAsJsonAsync("/v1/admin/engagement/quick", msg)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.Client.PostAsJsonAsync("/v1/admin/engagement/quick", new { requestId = Guid.NewGuid(), title = "x", body = "", condition = "Everyone", push = false })).StatusCode);
    }

    [Fact]
    public async Task Every_new_notification_reaches_each_registered_phone_once()
    {
        var (_, agent, agentId) = await app.RunningCohortAgentAsync(1);
        string a = "phone-" + Guid.NewGuid(), b = "tablet-" + Guid.NewGuid();
        foreach (var token in new[] { a, b }) await agent.Client.PostAsJsonAsync("/v1/me/devices", new { platform = "android", token });
        await agent.Client.PutAsJsonAsync("/v1/me/preferences", new { quietFrom = (string?)null, quietTo = (string?)null, push = true, email = false, whatsApp = false, mutedCategories = Array.Empty<int>() });
        var title = "Reply " + Guid.NewGuid().ToString("N")[..6];
        await using (var db = app.Db())
        {
            db.Notifications.Add(new Notification { UserId = agentId, Kind = "query", Title = title, Body = "Your mentor replied", Link = "/mentor", CreatedAt = DateTimeOffset.UtcNow });
            db.Notifications.Add(new Notification { UserId = agentId, Kind = "query", Title = title + " old", Body = "Yesterday", CreatedAt = DateTimeOffset.UtcNow.AddHours(-20) });
            await db.SaveChangesAsync();
        }
        for (var i = 0; i < 2; i++)
        {
            await With(sp => sp.GetRequiredService<DeliveryService>().FanOutAsync());
            await With(sp => sp.GetRequiredService<DeliveryService>().ProcessQueueAsync());
        }
        Assert.Single(app.Push.Sent, m => m.Title == title && m.Address == a);
        Assert.Single(app.Push.Sent, m => m.Title == title && m.Address == b);
        Assert.DoesNotContain(app.Push.Sent, m => m.Title == title + " old");
    }

    [Fact]
    public async Task Browser_push_accepts_only_real_push_services()
    {
        var (_, agent, _) = await app.RunningCohortAgentAsync(1);
        static string Sub(string endpoint) => System.Text.Json.JsonSerializer.Serialize(new { endpoint, keys = new { p256dh = "BA", auth = "AA" } });
        foreach (var bad in new[] { "http://fcm.googleapis.com/x", "https://169.254.169.254/latest", "https://localhost:5432/", "https://evil.example/fcm.googleapis.com", "https://fcm.googleapis.com.evil.example/x" })
            Assert.Equal(HttpStatusCode.BadRequest, (await agent.Client.PostAsJsonAsync("/v1/me/devices", new { platform = "web", token = Sub(bad) })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await agent.Client.PostAsJsonAsync("/v1/me/devices", new { platform = "web", token = Sub("https://fcm.googleapis.com/fcm/send/" + Guid.NewGuid()) })).StatusCode);
        var k1 = (await agent.GetJsonAsync("/v1/me/devices/key"))["publicKey"]!.GetValue<string>();
        Assert.Equal(65, WebPushSender.FromB64(k1).Length);
        Assert.Equal(k1, (await agent.GetJsonAsync("/v1/me/devices/key"))["publicKey"]!.GetValue<string>());
        // The private key is stored encrypted and never listed with the settings.
        await using var db = app.Db();
        Assert.True(await db.SystemSettings.AnyAsync(s => s.Key == "push.vapid_private_key"));
        Assert.DoesNotContain("vapid", await (await (await app.OwnerAsync()).Client.GetAsync("/v1/admin/settings")).Content.ReadAsStringAsync());
    }

    [Fact]
    public void Web_push_encryption_matches_the_standard()
    {
        // The worked example in RFC 8291, section 5.
        var asPublic = WebPushSender.FromB64("BP4z9KsN6nGRTbVYI_c7VJSPQTBtkgcy27mlmlMoZIIgDll6e3vCYLocInmYWAmS6TlzAC8wEqKK6PBru3jl7A8");
        using var server = ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256, D = WebPushSender.FromB64("yfWPiYE-n46HLnH0KqZOF1fJJU3MYrct3AELtAQ-oRw"), Q = new ECPoint { X = asPublic[1..33], Y = asPublic[33..] },
        });
        var got = WebPushSender.Encrypt(Encoding.UTF8.GetBytes("When I grow up, I want to be a watermelon"),
            WebPushSender.FromB64("BCVxsr7N_eNgVRqvHtD0zTZsEc6-VV-JvLexhqUzORcxaOzi6-AYWXvTBHm4bjyPjs7Vd8pZGH6SRpkNtoIAiw4"),
            WebPushSender.FromB64("BTBZMqHH6r4Tts7J_aSIgg"), server, WebPushSender.FromB64("DGv6ra1nlYgDCS1FRnbzlw"));
        Assert.Equal("DGv6ra1nlYgDCS1FRnbzlwAAEABBBP4z9KsN6nGRTbVYI_c7VJSPQTBtkgcy27mlmlMoZIIgDll6e3vCYLocInmYWAmS6TlzAC8wEqKK6PBru3jl7A_yl95bQpu6cVPTpK4Mqgkf1CXztLVBSt2Ks3oZwbuwXPXLWyouBWLVWGNWQexSgSxsj_Qulcy4a-fN",
            Convert.ToBase64String(got).TrimEnd('=').Replace('+', '-').Replace('/', '_'));
    }

    [Fact]
    public async Task Links_in_starter_messages_open_real_pages()
    {
        await using var db = app.Db();
        var links = await db.NotificationTemplates.Where(t => !t.Code.StartsWith("t_")).Select(t => t.Link).ToListAsync();
        Assert.All(links, l => Assert.Contains(l, new[] { "/home", "/home#report", "/plan", "/more/rewards" }));
    }
}
