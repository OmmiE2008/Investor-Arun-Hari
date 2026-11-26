using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;

namespace Sureshot.Tests;

[Collection("api")]
public class AuthTests(TestApp app)
{
    [Fact]
    public async Task AC02_agent_onboarding_steps_cannot_be_skipped()
    {
        var cohort = await app.CreateCohortAsync();
        var (_, mobile, temp) = await app.CreateAgentAsync(cohort.Id);

        var s = await app.LoginAsync(mobile, temp);
        Assert.Equal("change_password", s.NextStep);

        // Later steps are refused until the password is changed.
        var res = await s.Client.GetAsync("/v1/consents/current");
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
        var body = await Session.ReadAsync(res, HttpStatusCode.Forbidden);
        Assert.Equal("change_password", body["details"]!["nextStep"]!.GetValue<string>());
        res = await s.Client.PatchAsJsonAsync("/v1/me/profile", new { city = "Pune", agencyCode = "X1" });
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);

        await s.ChangePasswordAsync(temp, "Lotus-Bridge-81");
        Assert.Equal("consent", s.NextStep);

        // Profile before consent is refused.
        res = await s.Client.PatchAsJsonAsync("/v1/me/profile", new { city = "Pune", agencyCode = "X1" });
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);

        // Required consent cannot be declined.
        var docs = (await s.GetJsonAsync("/v1/consents/current")).AsArray();
        var privacy = docs.First(d => d!["documentKey"]!.GetValue<string>() == "privacy_notice")!;
        res = await s.Client.PostAsJsonAsync("/v1/consents", new[] { new { documentKey = "privacy_notice", version = privacy["version"]!.GetValue<int>(), accepted = false } });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);

        await s.AcceptRequiredConsentsAsync();
        Assert.Equal("profile", s.NextStep);

        res = await s.Client.PatchAsJsonAsync("/v1/me/profile", new { city = "", agencyCode = "" });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        res = await s.Client.PatchAsJsonAsync("/v1/me/profile", new { city = "Pune", agencyCode = "LIC9", yearsAsAgent = 6 });
        await Session.ReadAsync(res, HttpStatusCode.OK);

        var me = await s.GetJsonAsync("/v1/me");
        Assert.Equal("complete", me["nextStep"]!.GetValue<string>());
        Assert.Equal("Active", me["status"]!.GetValue<string>());
        Assert.Equal("2027-01-11", me["cohort"]!["day1Date"]!.GetValue<string>());

        // An agent has no admin permissions.
        res = await s.Client.GetAsync("/v1/admin/agents");
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }

    [Fact]
    public async Task Login_works_with_mobile_email_or_login_id_and_rejects_wrong_password()
    {
        var owner = await app.OwnerAsync();
        var cohort = await app.CreateCohortAsync();
        var mobile = TestApp.NewMobile();
        var res = await owner.Client.PostAsJsonAsync("/v1/admin/agents", new { fullName = "Ravi Kumar", mobile, email = $"ravi{mobile}@example.com", loginId = $"ravi{mobile}", cohortId = cohort.Id });
        var temp = (await Session.ReadAsync(res, HttpStatusCode.OK))["temporaryPassword"]!.GetValue<string>();

        foreach (var id in new[] { mobile, "+91 " + mobile, $"RAVI{mobile}@example.com", $"ravi{mobile}" })
            await app.LoginAsync(id, temp);

        var client = app.CreateClient();
        res = await client.PostAsJsonAsync("/v1/auth/login", new { identifier = mobile, password = "wrong-password" });
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        res = await client.PostAsJsonAsync("/v1/auth/login", new { identifier = "9000000000", password = "whatever" });
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Five_failed_logins_lock_the_account_and_admin_can_unlock()
    {
        var owner = await app.OwnerAsync();
        var cohort = await app.CreateCohortAsync();
        var (id, mobile, temp) = await app.CreateAgentAsync(cohort.Id);
        var client = app.CreateClient();
        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/v1/auth/login", new { identifier = mobile, password = "bad" + i })).StatusCode);

        // Even the right password is refused while locked.
        var res = await client.PostAsJsonAsync("/v1/auth/login", new { identifier = mobile, password = temp });
        Assert.Equal((HttpStatusCode)423, res.StatusCode);

        res = await owner.Client.PostAsJsonAsync($"/v1/admin/users/{id}/unlock", new { reason = "Agent called the helpdesk" });
        Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);
        await app.LoginAsync(mobile, temp);

        await using var db = app.Db();
        Assert.True(await db.AuditLogs.AnyAsync(a => a.Action == "auth.locked" && a.EntityId == id.ToString()));
        Assert.True(await db.AuditLogs.AnyAsync(a => a.Action == "user.unlocked" && a.EntityId == id.ToString() && a.Reason == "Agent called the helpdesk"));
    }

    [Fact]
    public async Task Refresh_token_rotates_and_reuse_revokes_the_device_session()
    {
        var cohort = await app.CreateCohortAsync();
        var (s, _) = await app.OnboardedAgentAsync(cohort.Id);
        var original = s.RefreshToken!;
        var client = app.CreateClient();

        var res = await client.PostAsJsonAsync("/v1/auth/refresh", new { refreshToken = original });
        var rotated = await Session.ReadAsync(res, HttpStatusCode.OK);
        var newRefresh = rotated["refreshToken"]!.GetValue<string>();
        Assert.NotEqual(original, newRefresh);

        // Within a minute of rotation the old token is tolerated (a lost response or a second tab).
        res = await client.PostAsJsonAsync("/v1/auth/refresh", new { refreshToken = original });
        await Session.ReadAsync(res, HttpStatusCode.OK);

        // After that window, presenting the old token again ends the whole session, including the new token.
        await using (var db = app.Db())
            await db.Database.ExecuteSqlRawAsync("UPDATE core.refresh_tokens SET revoked_at = revoked_at - interval '5 minutes' WHERE revoked_reason = 'rotated'");
        res = await client.PostAsJsonAsync("/v1/auth/refresh", new { refreshToken = original });
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        res = await client.PostAsJsonAsync("/v1/auth/refresh", new { refreshToken = newRefresh });
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        // The access token for that session stops working too.
        Assert.Equal(HttpStatusCode.Unauthorized, (await s.Client.GetAsync("/v1/me")).StatusCode);
    }

    [Fact]
    public async Task Super_admin_must_use_authenticator_on_every_sign_in()
    {
        var owner = await app.OwnerAsync();
        var client = app.CreateClient();
        var res = await client.PostAsJsonAsync("/v1/auth/login", new { identifier = TestApp.OwnerEmail, password = TestApp.OwnerPassword });
        var body = await Session.ReadAsync(res, HttpStatusCode.OK);
        Assert.Equal("mfa_required", body["status"]!.GetValue<string>());
        Assert.Null(body["accessToken"]?.GetValue<string>());

        res = await client.PostAsJsonAsync("/v1/auth/mfa/verify", new { mfaToken = body["mfaToken"]!.GetValue<string>(), code = "000000" });
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);

        var s = await app.LoginAsync(TestApp.OwnerEmail, TestApp.OwnerPassword, owner.MfaSecret);
        Assert.Equal("complete", s.NextStep);
    }

    [Fact]
    public async Task Suspended_user_is_signed_out_immediately()
    {
        var owner = await app.OwnerAsync();
        var cohort = await app.CreateCohortAsync();
        var (s, id) = await app.OnboardedAgentAsync(cohort.Id);
        Assert.Equal(HttpStatusCode.OK, (await s.Client.GetAsync("/v1/me")).StatusCode);

        var res = await owner.Client.PatchAsJsonAsync($"/v1/admin/users/{id}/status", new { status = "Suspended", reason = "" });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        res = await owner.Client.PatchAsJsonAsync($"/v1/admin/users/{id}/status", new { status = "Suspended", reason = "Left the programme pending review" });
        Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await s.Client.GetAsync("/v1/me")).StatusCode);
        res = await app.CreateClient().PostAsJsonAsync("/v1/auth/refresh", new { refreshToken = s.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);

        await using var db = app.Db();
        var entry = await db.AuditLogs.SingleAsync(a => a.Action == "user.status_changed" && a.EntityId == id.ToString());
        Assert.Contains("Active", entry.BeforeJson);
        Assert.Contains("Suspended", entry.AfterJson);
        Assert.NotNull(entry.ActorUserId);
    }

    [Fact]
    public async Task Admin_password_reset_issues_new_temporary_password()
    {
        var owner = await app.OwnerAsync();
        var cohort = await app.CreateCohortAsync();
        var (s, id) = await app.OnboardedAgentAsync(cohort.Id);
        var res = await owner.Client.PostAsJsonAsync($"/v1/admin/users/{id}/reset-password", new { reason = "Forgot password" });
        var creds = await Session.ReadAsync(res, HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.Unauthorized, (await s.Client.GetAsync("/v1/me")).StatusCode);
        var me = await app.LoginAsync(creds["identifier"]!.GetValue<string>(), creds["temporaryPassword"]!.GetValue<string>());
        Assert.Equal("change_password", me.NextStep);
    }
}
