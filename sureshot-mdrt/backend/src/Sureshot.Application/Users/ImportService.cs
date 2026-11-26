using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Domain.Identity;

namespace Sureshot.Application.Users;

public record ImportRowError(int Row, string Field, string Message);
public record ImportReport(bool DryRun, int TotalRows, int ValidRows, int CreatedCount, IReadOnlyList<ImportRowError> Errors, IReadOnlyList<IssuedCredentials> Credentials);

/// <summary>Bulk agent onboarding from the CSV/XLSX template. Valid rows are created; invalid rows are reported and skipped.</summary>
public class ImportService(IAppDbContext db, ICurrentUser current, AccessService access, AuditService audit, SettingsService settings, UserAdminService users)
{
    public static readonly string[] TemplateColumns = { "full_name", "mobile", "email", "login_id", "cohort_code", "city", "agency_code", "language" };

    public async Task<ImportReport> ImportAgentsAsync(Stream file, string fileName, bool dryRun, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.UsersCreate, ct);
        var rows = TabularFile.Read(file, fileName);
        var maxRows = await settings.GetIntAsync("import.max_rows", ct);
        if (rows.Count > maxRows) throw AppException.Validation("import.too_many_rows", $"A file can hold at most {maxRows} rows; this one has {rows.Count}.");
        if (rows.Count > 0 && !rows[0].Cells.ContainsKey("full_name"))
            throw AppException.Validation("import.missing_columns", "The file must use the template columns: " + string.Join(", ", TemplateColumns));

        var cohorts = await db.Cohorts.AsNoTracking().Where(c => !c.IsArchived).ToDictionaryAsync(c => c.Code.ToLower(), c => c.Id, ct);
        var visibleCohorts = await access.VisibleCohortIdsAsync(me, Permissions.UsersCreate, ct);

        // Existing identifiers, loaded once so 2,000 rows need no per-row queries.
        var existingMobiles = (await db.Users.Where(u => u.MobileE164 != null).Select(u => u.MobileE164!).ToListAsync(ct)).ToHashSet();
        var existingEmails = (await db.Users.Where(u => u.Email != null).Select(u => u.Email!).ToListAsync(ct)).ToHashSet();
        var existingLogins = (await db.Users.Where(u => u.LoginId != null).Select(u => u.LoginId!).ToListAsync(ct)).ToHashSet();
        var seenMobiles = new Dictionary<string, int>();
        var seenEmails = new Dictionary<string, int>();
        var seenLogins = new Dictionary<string, int>();

        var errors = new List<ImportRowError>();
        var valid = new List<(TabularFile.Row Row, string Name, string? M, string? E, string? L, Guid CohortId)>();

        foreach (var row in rows)
        {
            string Get(string k) => row.Cells.TryGetValue(k, out var v) ? v : "";
            var rowErrors = UserAdminService.ValidateIdentifierFormat(Get("full_name"), Get("mobile"), Get("email"), Get("login_id"), out var m, out var e, out var l)
                .Select(kv => new ImportRowError(row.Number, kv.Key, kv.Value)).ToList();

            var cohortCode = Get("cohort_code").ToLower();
            Guid cohortId = default;
            if (string.IsNullOrEmpty(cohortCode)) rowErrors.Add(new(row.Number, "cohort_code", "Cohort code is required."));
            else if (!cohorts.TryGetValue(cohortCode, out cohortId) || (visibleCohorts is not null && !visibleCohorts.Contains(cohortId)))
                rowErrors.Add(new(row.Number, "cohort_code", $"Cohort '{Get("cohort_code")}' does not exist."));

            void CheckDup(string? value, HashSet<string> existing, Dictionary<string, int> seen, string field, string label)
            {
                if (value is null) return;
                if (existing.Contains(value)) rowErrors.Add(new(row.Number, field, $"{label} already belongs to an existing account."));
                else if (seen.TryGetValue(value, out var first)) rowErrors.Add(new(row.Number, field, $"{label} repeats row {first} of this file."));
            }
            CheckDup(m, existingMobiles, seenMobiles, "mobile", "Mobile number");
            CheckDup(e, existingEmails, seenEmails, "email", "Email");
            CheckDup(l, existingLogins, seenLogins, "login_id", "Login ID");
            if (m is not null) seenMobiles.TryAdd(m, row.Number);
            if (e is not null) seenEmails.TryAdd(e, row.Number);
            if (l is not null) seenLogins.TryAdd(l, row.Number);

            if (rowErrors.Count > 0) errors.AddRange(rowErrors);
            else valid.Add((row, Get("full_name").Trim(), m, e, l, cohortId));
        }

        var creds = new List<IssuedCredentials>();
        if (!dryRun && valid.Count > 0)
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            foreach (var v in valid)
            {
                string Get(string k) => v.Row.Cells.TryGetValue(k, out var val) ? val : "";
                var locale = await users.ResolveLocaleAsync(Get("language"), ct);
                var (user, c) = await users.NewUserAsync(v.Name, UserKind.Agent, v.M, v.E, v.L, locale, ct);
                if (!string.IsNullOrWhiteSpace(Get("city")) || !string.IsNullOrWhiteSpace(Get("agency_code")))
                    db.AgentProfiles.Add(new AgentProfile { UserId = user.Id, City = NullIfEmpty(Get("city")), AgencyCode = NullIfEmpty(Get("agency_code")), UpdatedAt = DateTimeOffset.UtcNow });
                await users.AddAgentRoleAndEnrolmentAsync(user, v.CohortId, ct);
                creds.Add(c);
            }
            audit.Record("user.bulk_imported", "import", fileName, after: new { created = creds.Count, rejected = rows.Count - valid.Count });
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        return new ImportReport(dryRun, rows.Count, valid.Count, creds.Count, errors, creds);
    }

    private static string? NullIfEmpty(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
