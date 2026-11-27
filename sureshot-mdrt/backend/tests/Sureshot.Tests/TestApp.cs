using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sureshot.Application.Engagement;
using Sureshot.Infrastructure.Persistence;
using Sureshot.Infrastructure.Security;

namespace Sureshot.Tests;

/// <summary>
/// Runs the real API against a throwaway PostgreSQL database.
/// Set SURESHOT_TEST_DB to a server connection string (without Database=) to point at another server.
/// </summary>
public class TestApp : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string OwnerEmail = "owner@test.local";
    public const string OwnerTempPassword = "Owner-Temp-9xQ";
    public const string OwnerPassword = "Owner-Real-Pass-7";

    private readonly string _dbName = "sureshot_test_" + Guid.NewGuid().ToString("N")[..12];
    private string ServerCs => Environment.GetEnvironmentVariable("SURESHOT_TEST_DB") ?? "Host=localhost;Username=sureshot;Password=devonly";
    public string ConnectionString => $"{ServerCs};Database={_dbName}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Main", ConnectionString);
        builder.UseSetting("Jwt:SigningKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        builder.UseSetting("RateLimits:Enabled", "false");
        builder.UseSetting("Workers:Enabled", "false");
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("Seed:DemoCohort", "false");
        builder.UseSetting("Bootstrap:SuperAdminEmail", OwnerEmail);
        builder.UseSetting("Bootstrap:SuperAdminPassword", OwnerTempPassword);
        builder.UseSetting("Bootstrap:SuperAdminName", "Test Owner");
        builder.ConfigureServices(s => s.AddSingleton<IChannelSender>(Push));
    }

    /// <summary>A push provider that records what it was asked to send. The token "bad-token" is reported invalid.</summary>
    public FakePushSender Push { get; } = new();

    public Task InitializeAsync()
    {
        _ = Server; // starts the host, which migrates and seeds
        return Task.CompletedTask;
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await using var conn = new NpgsqlConnection(ServerCs + ";Database=postgres");
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_dbName}\" WITH (FORCE)", conn);
        await cmd.ExecuteNonQueryAsync();
    }

    public AppDbContext Db()
    {
        var scope = Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<AppDbContext>();
    }

    private Session? _owner;

    /// <summary>The bootstrap Super Admin, fully onboarded (own password, authenticator, consent).</summary>
    public async Task<Session> OwnerAsync()
    {
        if (_owner is not null) return _owner;
        var s = await LoginAsync(OwnerEmail, OwnerTempPassword);
        await s.ChangePasswordAsync(OwnerTempPassword, OwnerPassword);
        Assert.Equal("mfa_setup", s.NextStep);
        await s.EnableMfaAsync();
        Assert.Equal("consent", s.NextStep);
        await s.AcceptRequiredConsentsAsync();
        _owner = s;
        return s;
    }

    public async Task<Session> LoginAsync(string identifier, string password, string? mfaSecret = null)
    {
        var client = CreateClient();
        var res = await client.PostAsJsonAsync("/v1/auth/login", new { identifier, password });
        var body = await Session.ReadAsync(res, HttpStatusCode.OK);
        var session = new Session(client) { MfaSecret = mfaSecret };
        if (body["status"]!.GetValue<string>() == "mfa_required")
        {
            var code = Totp(mfaSecret ?? throw new InvalidOperationException("MFA secret needed"));
            res = await client.PostAsJsonAsync("/v1/auth/mfa/verify", new { mfaToken = body["mfaToken"]!.GetValue<string>(), code });
            body = await Session.ReadAsync(res, HttpStatusCode.OK);
        }
        session.Apply(body);
        return session;
    }

    public static string Totp(string secret) => TotpService.Compute(TotpService.FromBase32(secret), DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30);

    /// <summary>Creates a cohort as the owner and returns its id and code.</summary>
    public async Task<(Guid Id, string Code, string InviteCode)> CreateCohortAsync(string? code = null)
    {
        var owner = await OwnerAsync();
        code ??= "C" + Guid.NewGuid().ToString("N")[..6].ToUpper();
        var res = await owner.Client.PostAsJsonAsync("/v1/admin/cohorts", new { code, name = "Cohort " + code, day1Date = "2027-01-11", day1Time = "09:00:00" });
        var body = await Session.ReadAsync(res, HttpStatusCode.OK);
        return (Guid.Parse(body["id"]!.GetValue<string>()), code, body["inviteCode"]!.GetValue<string>());
    }

    private static int _mobileSeq = 1000;
    public static string NewMobile() => "98" + Interlocked.Increment(ref _mobileSeq).ToString("D8");

    /// <summary>Creates an agent as the owner and returns id, mobile and temporary password.</summary>
    public async Task<(Guid Id, string Mobile, string TempPassword)> CreateAgentAsync(Guid cohortId)
    {
        var owner = await OwnerAsync();
        var mobile = NewMobile();
        var res = await owner.Client.PostAsJsonAsync("/v1/admin/agents", new { fullName = "Agent " + mobile, mobile, cohortId });
        var body = await Session.ReadAsync(res, HttpStatusCode.OK);
        return (Guid.Parse(body["userId"]!.GetValue<string>()), mobile, body["temporaryPassword"]!.GetValue<string>());
    }

    private readonly SemaphoreSlim _bankLock = new(1, 1);
    private bool _bankReady;

    public static string QuestionBankPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "docs", "assessment", "question-bank-v0.2.xlsx"))) dir = dir.Parent;
        return Path.Combine(dir?.FullName ?? throw new FileNotFoundException("question-bank-v0.2.xlsx"), "docs", "assessment", "question-bank-v0.2.xlsx");
    }

    /// <summary>Imports and publishes the reviewed question bank once, and switches the sprint 2 modules on.</summary>
    public async Task EnsureQuestionBankAsync()
    {
        await _bankLock.WaitAsync();
        try
        {
            if (_bankReady) return;
            var owner = await OwnerAsync();
            foreach (var flag in new[] { "assessment", "goals" })
                Assert.Equal(HttpStatusCode.NoContent, (await owner.Client.PutAsJsonAsync($"/v1/admin/feature-flags/{flag}", new { enabled = true, reason = "tests" })).StatusCode);
            using var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(await File.ReadAllBytesAsync(QuestionBankPath()));
            form.Add(file, "file", "question-bank-v0.2.xlsx");
            var body = await Session.ReadAsync(await owner.Client.PostAsync("/v1/admin/assessment/import", form), HttpStatusCode.OK);
            var id = body["template"]!["id"]!.GetValue<string>();
            await Session.ReadAsync(await owner.Client.PostAsync($"/v1/admin/assessment/templates/{id}/publish", null), HttpStatusCode.OK);
            _bankReady = true;
        }
        finally { _bankLock.Release(); }
    }

    private bool _modulesOn;

    /// <summary>Switches every module on (they ship switched off).</summary>
    public async Task EnableAllModulesAsync()
    {
        if (_modulesOn) return;
        var owner = await OwnerAsync();
        foreach (var flag in Sureshot.Infrastructure.Persistence.Seeder.Modules.Select(m => m.Key))
            await owner.Client.PutAsJsonAsync($"/v1/admin/feature-flags/{flag}", new { enabled = true, reason = "tests" });
        _modulesOn = true;
    }

    /// <summary>A cohort that started some days ago (in India time), with an onboarded agent in it.</summary>
    public async Task<(Guid CohortId, Session Agent, Guid AgentId)> RunningCohortAgentAsync(int startedDaysAgo = 5)
    {
        await EnableAllModulesAsync();
        var owner = await OwnerAsync();
        var ist = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"));
        var day1 = DateOnly.FromDateTime(ist.DateTime).AddDays(-startedDaysAgo);
        var code = "R" + Guid.NewGuid().ToString("N")[..6].ToUpper();
        var res = await owner.Client.PostAsJsonAsync("/v1/admin/cohorts", new { code, name = "Running " + code, day1Date = day1.ToString("yyyy-MM-dd"), day1Time = "09:00:00" });
        var cohortId = Guid.Parse((await Session.ReadAsync(res, HttpStatusCode.OK))["id"]!.GetValue<string>());
        var (agent, id) = await OnboardedAgentAsync(cohortId);
        return (cohortId, agent, id);
    }

    public static DateOnly TodayIst() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata")).DateTime);

    /// <summary>A staff member with one role, fully onboarded (own password, authenticator if the role needs it, consent).</summary>
    public async Task<(Session Session, Guid Id)> StaffAsync(string roleCode, string scope = "All", Guid? cohortId = null)
    {
        var owner = await OwnerAsync();
        var res = await owner.Client.PostAsJsonAsync("/v1/admin/staff", new { fullName = "Staff " + roleCode, email = $"{roleCode}{Guid.NewGuid():N}@example.com", roleCode, scope, cohortId });
        var creds = await Session.ReadAsync(res, HttpStatusCode.OK);
        var temp = creds["temporaryPassword"]!.GetValue<string>();
        var s = await LoginAsync(creds["identifier"]!.GetValue<string>(), temp);
        await s.ChangePasswordAsync(temp, "Staff-Strong-Pass-" + Guid.NewGuid().ToString("N")[..6]);
        if (s.NextStep == "mfa_setup") await s.EnableMfaAsync();
        await s.AcceptRequiredConsentsAsync();
        return (s, Guid.Parse(creds["userId"]!.GetValue<string>()));
    }

    /// <summary>An agent who has finished onboarding.</summary>
    public async Task<(Session Session, Guid Id)> OnboardedAgentAsync(Guid cohortId)
    {
        var (id, mobile, temp) = await CreateAgentAsync(cohortId);
        var s = await LoginAsync(mobile, temp);
        await s.ChangePasswordAsync(temp, "Agent-Pass-" + mobile[^4..]);
        await s.AcceptRequiredConsentsAsync();
        var res = await s.Client.PatchAsJsonAsync("/v1/me/profile", new { city = "Pune", agencyCode = "LIC123" });
        await Session.ReadAsync(res, HttpStatusCode.OK);
        return (s, id);
    }
}

public class Session(HttpClient client)
{
    public HttpClient Client { get; } = client;
    public string? AccessToken { get; private set; }
    public string? RefreshToken { get; private set; }
    public string? NextStep { get; private set; }
    public string? MfaSecret { get; set; }

    public void Apply(JsonNode body)
    {
        AccessToken = body["accessToken"]!.GetValue<string>();
        RefreshToken = body["refreshToken"]!.GetValue<string>();
        NextStep = body["nextStep"]?.GetValue<string>();
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
    }

    public async Task ChangePasswordAsync(string current, string next)
    {
        var res = await Client.PostAsJsonAsync("/v1/auth/password/change", new { currentPassword = current, newPassword = next });
        Apply(await ReadAsync(res, HttpStatusCode.OK));
    }

    public async Task EnableMfaAsync()
    {
        var res = await Client.PostAsync("/v1/auth/mfa/setup", null);
        var setup = await ReadAsync(res, HttpStatusCode.OK);
        MfaSecret = setup["secret"]!.GetValue<string>();
        res = await Client.PostAsJsonAsync("/v1/auth/mfa/enable", new { code = TestApp.Totp(MfaSecret) });
        Apply(await ReadAsync(res, HttpStatusCode.OK));
    }

    public async Task AcceptRequiredConsentsAsync()
    {
        var docs = (await ReadAsync(await Client.GetAsync("/v1/consents/current?locale=en"), HttpStatusCode.OK)).AsArray();
        var decisions = docs.Select(d => new { documentKey = d!["documentKey"]!.GetValue<string>(), version = d["version"]!.GetValue<int>(), accepted = true });
        var res = await Client.PostAsJsonAsync("/v1/consents", decisions);
        Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);
        var me = await ReadAsync(await Client.GetAsync("/v1/me"), HttpStatusCode.OK);
        NextStep = me["nextStep"]!.GetValue<string>();
    }

    public async Task<JsonNode> GetJsonAsync(string url, HttpStatusCode expected = HttpStatusCode.OK) => await ReadAsync(await Client.GetAsync(url), expected);

    public static async Task<JsonNode> ReadAsync(HttpResponseMessage res, HttpStatusCode expected)
    {
        var text = await res.Content.ReadAsStringAsync();
        Assert.True(res.StatusCode == expected, $"Expected {(int)expected} but got {(int)res.StatusCode}: {text}");
        return string.IsNullOrEmpty(text) ? new JsonObject() : JsonNode.Parse(text)!;
    }
}

[CollectionDefinition("api")]
public class ApiCollection : ICollectionFixture<TestApp>;

public class FakePushSender : IChannelSender
{
    public System.Collections.Concurrent.ConcurrentBag<ChannelMessage> Sent { get; } = new();
    public string Channel => "push";
    public bool IsConfigured => true;
    public Task<ChannelResult> SendAsync(ChannelMessage message, CancellationToken ct)
    {
        if (message.Address == "bad-token") return Task.FromResult(new ChannelResult(false, null, "UNREGISTERED", true));
        Sent.Add(message);
        return Task.FromResult(new ChannelResult(true, "msg-" + Sent.Count, null));
    }
}
