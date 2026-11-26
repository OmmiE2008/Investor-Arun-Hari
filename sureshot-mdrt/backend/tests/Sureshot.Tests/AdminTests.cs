using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Sureshot.Tests;

[Collection("api")]
public class AdminTests(TestApp app)
{
    private static MultipartFormDataContent Csv(string content, string name = "agents.csv")
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(content));
        file.Headers.ContentType = new("text/csv");
        form.Add(file, "file", name);
        return form;
    }

    [Fact]
    public async Task AC01_import_150_rows_with_5_bad_creates_145_and_reimport_creates_none()
    {
        var owner = await app.OwnerAsync();
        var cohort = await app.CreateCohortAsync();
        var sb = new StringBuilder("full_name,mobile,email,login_id,cohort_code,city,agency_code,language\n");
        var baseNo = 7000000000L + Random.Shared.Next(1, 90_000_000);
        for (var i = 0; i < 150; i++)
        {
            var mobile = (baseNo + i).ToString();
            var line = i switch
            {
                10 => $",{mobile},,,{cohort.Code},Pune,,en",                           // missing name
                20 => $"Bad Mobile,12345,,,{cohort.Code},Pune,,en",                      // invalid mobile
                30 => $"Bad Cohort,{mobile},,,NOPE,Pune,,en",                            // unknown cohort
                40 => $"Bad Email,{mobile},not-an-email,,{cohort.Code},Pune,,en",        // invalid email
                50 => $"Dup Mobile,{baseNo + 49},,,{cohort.Code},Pune,,en",              // repeats row 49's mobile
                _ => $"\"Agent, {i}\",{mobile},a{mobile}@example.com,,{cohort.Code},Pune,LIC{i},hi",
            };
            sb.AppendLine(line);
        }
        var csv = sb.ToString();

        // Dry run creates nothing.
        var res = await owner.Client.PostAsync("/v1/admin/users/import?dryRun=true", Csv(csv));
        var dry = await Session.ReadAsync(res, HttpStatusCode.OK);
        Assert.Equal(150, dry["totalRows"]!.GetValue<int>());
        Assert.Equal(145, dry["validRows"]!.GetValue<int>());
        Assert.Equal(0, dry["createdCount"]!.GetValue<int>());

        res = await owner.Client.PostAsync("/v1/admin/users/import?dryRun=false", Csv(csv));
        var report = await Session.ReadAsync(res, HttpStatusCode.OK);
        Assert.Equal(145, report["createdCount"]!.GetValue<int>());
        var errors = report["errors"]!.AsArray();
        Assert.Equal(5, errors.Select(e => e!["row"]!.GetValue<int>()).Distinct().Count());
        Assert.Equal(145, report["credentials"]!.AsArray().Count);

        await using (var db = app.Db())
            Assert.Equal(145, await db.Enrolments.CountAsync(e => e.CohortId == cohort.Id));

        // Re-importing the same file creates no duplicates.
        res = await owner.Client.PostAsync("/v1/admin/users/import?dryRun=false", Csv(csv));
        var again = await Session.ReadAsync(res, HttpStatusCode.OK);
        Assert.Equal(0, again["createdCount"]!.GetValue<int>());
        await using (var db = app.Db())
            Assert.Equal(145, await db.Enrolments.CountAsync(e => e.CohortId == cohort.Id));

        // The imported language and name with a comma survive.
        var list = await owner.GetJsonAsync($"/v1/admin/agents?cohortId={cohort.Id}&search=agent,%200&pageSize=5");
        Assert.Equal("hi", list["items"]![0]!["locale"]!.GetValue<string>());
    }

    [Fact]
    public async Task AC09_partner_admin_scoped_to_cohort_A_cannot_see_cohort_B()
    {
        var owner = await app.OwnerAsync();
        var a = await app.CreateCohortAsync();
        var b = await app.CreateCohortAsync();
        var (agentA, _, _) = await app.CreateAgentAsync(a.Id);
        var (agentB, _, _) = await app.CreateAgentAsync(b.Id);

        var res = await owner.Client.PostAsJsonAsync("/v1/admin/staff", new { fullName = "Partner A", email = $"partner{Guid.NewGuid():N}@example.com", roleCode = "partner_admin", scope = "Cohort", cohortId = a.Id });
        var creds = await Session.ReadAsync(res, HttpStatusCode.OK);
        var temp = creds["temporaryPassword"]!.GetValue<string>();
        var partner = await app.LoginAsync(creds["identifier"]!.GetValue<string>(), temp);
        await partner.ChangePasswordAsync(temp, "Partner-Strong-55");
        await partner.AcceptRequiredConsentsAsync();
        Assert.Equal("complete", partner.NextStep);

        Assert.Equal(HttpStatusCode.OK, (await partner.Client.GetAsync($"/v1/admin/agents/{agentA}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await partner.Client.GetAsync($"/v1/admin/agents/{agentB}")).StatusCode);

        var list = await partner.GetJsonAsync("/v1/admin/agents?pageSize=200");
        var ids = list["items"]!.AsArray().Select(i => Guid.Parse(i!["id"]!.GetValue<string>())).ToList();
        Assert.Contains(agentA, ids);
        Assert.DoesNotContain(agentB, ids);
        // Filtering by the other cohort returns nothing rather than leaking.
        Assert.Equal(0, (await partner.GetJsonAsync($"/v1/admin/agents?cohortId={b.Id}"))["total"]!.GetValue<int>());

        var cohorts = (await partner.GetJsonAsync("/v1/admin/cohorts")).AsArray().Select(c => Guid.Parse(c!["id"]!.GetValue<string>())).ToList();
        Assert.Equal(new[] { a.Id }, cohorts);

        // Partner admins cannot manage, approve or grant.
        Assert.Equal(HttpStatusCode.Forbidden, (await partner.Client.PatchAsJsonAsync($"/v1/admin/users/{agentA}/status", new { status = "Suspended", reason = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await partner.Client.GetAsync("/v1/admin/access-requests")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await partner.Client.GetAsync("/v1/admin/roles")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await partner.Client.GetAsync("/v1/admin/audit")).StatusCode);
    }

    [Fact]
    public async Task Mentor_with_assigned_scope_sees_only_assigned_agents()
    {
        var owner = await app.OwnerAsync();
        var c = await app.CreateCohortAsync();
        var (mine, _, _) = await app.CreateAgentAsync(c.Id);
        var (other, _, _) = await app.CreateAgentAsync(c.Id);
        var res = await owner.Client.PostAsJsonAsync("/v1/admin/staff", new { fullName = "Mentor M", loginId = "mentor" + Guid.NewGuid().ToString("N")[..8], roleCode = "mentor", scope = "Assigned" });
        var creds = await Session.ReadAsync(res, HttpStatusCode.OK);
        var mentorId = creds["userId"]!.GetValue<string>();
        res = await owner.Client.PostAsJsonAsync($"/v1/admin/staff/{mentorId}/agents", new { agentUserId = mine, relationship = "mentor" });
        Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);

        var temp = creds["temporaryPassword"]!.GetValue<string>();
        var mentor = await app.LoginAsync(creds["identifier"]!.GetValue<string>(), temp);
        await mentor.ChangePasswordAsync(temp, "Mentor-Strong-66");
        await mentor.AcceptRequiredConsentsAsync();
        Assert.Equal(HttpStatusCode.OK, (await mentor.Client.GetAsync($"/v1/admin/agents/{mine}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await mentor.Client.GetAsync($"/v1/admin/agents/{other}")).StatusCode);
    }

    [Fact]
    public async Task Access_request_is_approved_into_an_agent_account()
    {
        var owner = await app.OwnerAsync();
        var cohort = await app.CreateCohortAsync();
        var mobile = TestApp.NewMobile();
        var anon = app.CreateClient();

        var res = await anon.PostAsJsonAsync("/v1/access-requests", new { fullName = "Meena Shah", mobile, email = $"meena{mobile}@example.com", city = "Surat", agencyCode = "LIC77", inviteCode = "WRONG", locale = "hi" });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        res = await anon.PostAsJsonAsync("/v1/access-requests", new { fullName = "Meena Shah", mobile, email = $"meena{mobile}@example.com", city = "Surat", agencyCode = "LIC77", inviteCode = cohort.InviteCode, locale = "hi" });
        Assert.Equal(HttpStatusCode.Accepted, res.StatusCode);
        // A second request for the same mobile is accepted silently but not duplicated.
        res = await anon.PostAsJsonAsync("/v1/access-requests", new { fullName = "Meena Shah", mobile, inviteCode = cohort.InviteCode });
        Assert.Equal(HttpStatusCode.Accepted, res.StatusCode);

        var pending = (await owner.GetJsonAsync("/v1/admin/access-requests?status=Pending")).AsArray()
            .Where(r => r!["mobile"]!.GetValue<string>() == "+91" + mobile).ToList();
        var request = Assert.Single(pending)!;
        var id = request["id"]!.GetValue<string>();

        res = await owner.Client.PostAsJsonAsync($"/v1/admin/access-requests/{id}/approve", new { note = "Verified with branch" });
        var creds = await Session.ReadAsync(res, HttpStatusCode.OK);
        res = await owner.Client.PostAsJsonAsync($"/v1/admin/access-requests/{id}/approve", new { note = "again" });
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);

        var agent = await app.LoginAsync(mobile, creds["temporaryPassword"]!.GetValue<string>());
        var me = await agent.GetJsonAsync("/v1/me");
        Assert.Equal("hi", me["locale"]!.GetValue<string>());
        Assert.Equal(cohort.Id.ToString(), me["cohort"]!["id"]!.GetValue<string>());

        await using var db = app.Db();
        Assert.True(await db.OutboxEmails.AnyAsync(e => e.To == $"meena{mobile}@example.com"));
    }

    [Fact]
    public async Task Access_requests_switch_off_hides_the_form()
    {
        var owner = await app.OwnerAsync();
        var res = await owner.Client.PutAsJsonAsync("/v1/admin/feature-flags/access_requests", new { enabled = false, reason = "Test switch" });
        Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);
        try
        {
            res = await app.CreateClient().PostAsJsonAsync("/v1/access-requests", new { fullName = "X Y", mobile = TestApp.NewMobile(), inviteCode = "ANY" });
            Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        }
        finally
        {
            await owner.Client.PutAsJsonAsync("/v1/admin/feature-flags/access_requests", new { enabled = true, reason = "Restore" });
        }
    }

    [Fact]
    public async Task Audit_log_is_append_only_in_the_database()
    {
        await app.OwnerAsync();
        await using var conn = new NpgsqlConnection(app.ConnectionString);
        await conn.OpenAsync();
        await using var update = new NpgsqlCommand("UPDATE audit.audit_logs SET reason = 'tampered'", conn);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => update.ExecuteNonQueryAsync());
        Assert.Contains("append-only", ex.MessageText);
        await using var delete = new NpgsqlCommand("DELETE FROM audit.audit_logs", conn);
        await Assert.ThrowsAsync<PostgresException>(() => delete.ExecuteNonQueryAsync());
    }

    [Fact]
    public async Task Role_changes_need_a_fresh_authenticator_code_and_never_apply_to_yourself()
    {
        var owner = await app.OwnerAsync();
        var res = await owner.Client.PostAsJsonAsync("/v1/admin/staff", new { fullName = "Ops Admin", email = $"ops{Guid.NewGuid():N}@example.com", roleCode = "admin", scope = "All" });
        var creds = await Session.ReadAsync(res, HttpStatusCode.OK);
        var userId = creds["userId"]!.GetValue<string>();
        var c = await app.CreateCohortAsync();

        res = await owner.Client.PostAsJsonAsync($"/v1/admin/users/{userId}/roles", new { roleCode = "partner_admin", scope = "Cohort", cohortId = c.Id });
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
        res = await owner.Client.PostAsJsonAsync($"/v1/admin/users/{userId}/roles", new { roleCode = "partner_admin", scope = "Cohort", cohortId = c.Id, mfaCode = TestApp.Totp(owner.MfaSecret!) });
        await Session.ReadAsync(res, HttpStatusCode.OK);

        var me = await owner.GetJsonAsync("/v1/me");
        res = await owner.Client.PostAsJsonAsync($"/v1/admin/users/{me["id"]!.GetValue<string>()}/roles", new { roleCode = "admin", scope = "All", mfaCode = TestApp.Totp(owner.MfaSecret!) });
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);

        // A Programme Admin must set up an authenticator before reaching admin pages.
        var temp = creds["temporaryPassword"]!.GetValue<string>();
        var ops = await app.LoginAsync(creds["identifier"]!.GetValue<string>(), temp);
        await ops.ChangePasswordAsync(temp, "Ops-Strong-Pass-1");
        Assert.Equal("mfa_setup", ops.NextStep);
        Assert.Equal(HttpStatusCode.Forbidden, (await ops.Client.GetAsync("/v1/admin/agents")).StatusCode);

        // An Admin cannot suspend the Super Admin.
        await ops.EnableMfaAsync();
        await ops.AcceptRequiredConsentsAsync();
        res = await ops.Client.PatchAsJsonAsync($"/v1/admin/users/{me["id"]!.GetValue<string>()}/status", new { status = "Suspended", reason = "test" });
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }

    [Fact]
    public async Task Cohort_day1_is_admin_set_and_changes_need_a_reason()
    {
        var owner = await app.OwnerAsync();
        var c = await app.CreateCohortAsync();
        var res = await owner.Client.PutAsJsonAsync($"/v1/admin/cohorts/{c.Id}", new { code = c.Code, name = "Renamed", day1Date = "2027-01-06" });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        res = await owner.Client.PutAsJsonAsync($"/v1/admin/cohorts/{c.Id}", new { code = c.Code, name = "Renamed", day1Date = "2027-01-06", day1Time = "10:30:00", reason = "Start at the event" });
        var body = await Session.ReadAsync(res, HttpStatusCode.OK);
        Assert.Equal("2027-01-06", body["day1Date"]!.GetValue<string>());
        Assert.Equal("2028-01-05", body["endDate"]!.GetValue<string>());
    }

    [Fact]
    public async Task Translations_are_versioned_and_missing_hindi_falls_back_to_english()
    {
        var owner = await app.OwnerAsync();
        var key = "test.greeting." + Guid.NewGuid().ToString("N")[..6];
        await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/translations", new { key, locale = "en", text = "Hello", approve = true }), HttpStatusCode.OK);

        var hi = await app.CreateClient().GetFromJsonAsync<System.Text.Json.Nodes.JsonNode>("/v1/i18n/hi");
        Assert.Equal("Hello", hi!["strings"]![key]!.GetValue<string>());
        Assert.Contains(key, hi["fallbackKeys"]!.AsArray().Select(k => k!.GetValue<string>()));

        await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/translations", new { key, locale = "hi", text = "नमस्ते", approve = false }), HttpStatusCode.OK);
        hi = await app.CreateClient().GetFromJsonAsync<System.Text.Json.Nodes.JsonNode>("/v1/i18n/hi");
        Assert.Equal("Hello", hi!["strings"]![key]!.GetValue<string>()); // drafts are not served

        var v = await Session.ReadAsync(await owner.Client.PostAsJsonAsync("/v1/admin/translations", new { key, locale = "hi", text = "नमस्ते!", approve = true }), HttpStatusCode.OK);
        Assert.Equal(2, v["version"]!.GetValue<int>());
        hi = await app.CreateClient().GetFromJsonAsync<System.Text.Json.Nodes.JsonNode>("/v1/i18n/hi");
        Assert.Equal("नमस्ते!", hi!["strings"]![key]!.GetValue<string>());
    }

    [Fact]
    public async Task New_privacy_notice_version_forces_re_acceptance()
    {
        var owner = await app.OwnerAsync();
        var c = await app.CreateCohortAsync();
        var (agent, _) = await app.OnboardedAgentAsync(c.Id);
        try
        {
            var res = await owner.Client.PostAsJsonAsync("/v1/admin/consent-documents", new
            {
                documentKey = "programme_terms", kind = "ProgrammeTerms", isRequired = true,
                translations = new[] { new { locale = "en", title = "Programme terms v2", body = "Updated terms." } },
            });
            await Session.ReadAsync(res, HttpStatusCode.OK);
            Assert.Equal("consent", (await agent.GetJsonAsync("/v1/me"))["nextStep"]!.GetValue<string>());
            await agent.AcceptRequiredConsentsAsync();
            Assert.Equal("complete", agent.NextStep);
        }
        finally
        {
            // Other tests share the database; the owner accepts the new version too.
            await owner.AcceptRequiredConsentsAsync();
        }
    }
}
