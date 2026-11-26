using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Programme;

namespace Sureshot.Application.Programme;

public record CohortDto(Guid Id, string Code, string Name, string TimeZone, DateOnly? Day1Date, TimeOnly Day1Time, int ProgrammeLengthDays, DateOnly? EndDate,
    TimeOnly DailyReportCutoff, int ReportGraceMinutes, string? InviteCode, bool IsArchived, int AgentCount);
public record SaveCohortRequest(string Code, string Name, string? TimeZone, DateOnly? Day1Date, TimeOnly? Day1Time, int? ProgrammeLengthDays,
    TimeOnly? DailyReportCutoff, int? ReportGraceMinutes, string? Reason);

public class CohortService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit, SettingsService settings)
{
    public async Task<List<CohortDto>> ListAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.CohortsView, ct);
        var visible = await access.VisibleCohortIdsAsync(me, Permissions.CohortsView, ct);
        var q = db.Cohorts.AsNoTracking().AsQueryable();
        if (visible is not null) q = q.Where(c => visible.Contains(c.Id));
        var rows = await q.OrderBy(c => c.Name)
            .Select(c => new { c, Count = db.Enrolments.Count(e => e.CohortId == c.Id && e.Status == EnrolmentStatus.Active) })
            .ToListAsync(ct);
        return rows.Select(x => ToDto(x.c, x.Count)).ToList();
    }

    public async Task<CohortDto> CreateAsync(SaveCohortRequest req, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.CohortsManage, ct);
        var defaultLength = await settings.GetIntAsync("programme.default_length_days", ct);
        var cohort = new Cohort { CreatedAt = clock.UtcNow, ProgrammeLengthDays = defaultLength, InviteCode = NewInviteCode() };
        await ApplyAsync(cohort, req, ct);
        db.Cohorts.Add(cohort);
        audit.Record("cohort.created", "cohort", cohort.Id, req.Reason, after: Snapshot(cohort));
        await db.SaveChangesAsync(ct);
        return ToDto(cohort, 0);
    }

    public async Task<CohortDto> UpdateAsync(Guid id, SaveCohortRequest req, CancellationToken ct = default)
    {
        await access.RequireCohortAsync(current.RequireUserId(), Permissions.CohortsManage, id, ct);
        var cohort = await db.Cohorts.FirstOrDefaultAsync(c => c.Id == id, ct) ?? throw AppException.NotFound("Cohort");
        var before = Snapshot(cohort);
        var day1Changing = req.Day1Date != cohort.Day1Date || (req.Day1Time ?? cohort.Day1Time) != cohort.Day1Time;
        if (day1Changing && cohort.Day1Date is not null && string.IsNullOrWhiteSpace(req.Reason))
            throw AppException.Validation("reason.required", "Give a reason for changing the day 1 date.");
        await ApplyAsync(cohort, req, ct);
        audit.Record("cohort.updated", "cohort", id, req.Reason, before, Snapshot(cohort));
        await db.SaveChangesAsync(ct);
        var count = await db.Enrolments.CountAsync(e => e.CohortId == id && e.Status == EnrolmentStatus.Active, ct);
        return ToDto(cohort, count);
    }

    public async Task<string> RotateInviteCodeAsync(Guid id, CancellationToken ct = default)
    {
        await access.RequireCohortAsync(current.RequireUserId(), Permissions.CohortsManage, id, ct);
        var cohort = await db.Cohorts.FirstOrDefaultAsync(c => c.Id == id, ct) ?? throw AppException.NotFound("Cohort");
        cohort.InviteCode = NewInviteCode();
        audit.Record("cohort.invite_code_rotated", "cohort", id);
        await db.SaveChangesAsync(ct);
        return cohort.InviteCode;
    }

    private async Task ApplyAsync(Cohort cohort, SaveCohortRequest req, CancellationToken ct)
    {
        var errors = new Dictionary<string, string>();
        var code = req.Code?.Trim().ToUpperInvariant() ?? "";
        if (code.Length is < 2 or > 30 || !code.All(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_'))
            errors["code"] = "Code must be 2 to 30 letters, numbers, dashes or underscores.";
        else if (await db.Cohorts.AnyAsync(c => c.Code == code && c.Id != cohort.Id, ct))
            errors["code"] = "Another cohort already uses this code.";
        if (string.IsNullOrWhiteSpace(req.Name) || req.Name.Trim().Length > 120) errors["name"] = "Name is required (up to 120 characters).";
        var tz = req.TimeZone ?? cohort.TimeZone;
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(tz, out _)) errors["timeZone"] = "Unknown time zone.";
        var length = req.ProgrammeLengthDays ?? cohort.ProgrammeLengthDays;
        if (length is < 1 or > 1000) errors["programmeLengthDays"] = "Length must be between 1 and 1000 days.";
        var grace = req.ReportGraceMinutes ?? cohort.ReportGraceMinutes;
        if (grace is < 0 or > 1440) errors["reportGraceMinutes"] = "Grace must be between 0 and 1440 minutes.";
        if (errors.Count > 0) throw AppException.Validation("cohort.invalid", "Please correct the highlighted fields.", errors);

        cohort.Code = code;
        cohort.Name = req.Name!.Trim();
        cohort.TimeZone = tz;
        cohort.Day1Date = req.Day1Date;
        cohort.Day1Time = req.Day1Time ?? cohort.Day1Time;
        cohort.ProgrammeLengthDays = length;
        cohort.DailyReportCutoff = req.DailyReportCutoff ?? cohort.DailyReportCutoff;
        cohort.ReportGraceMinutes = grace;
    }

    private static object Snapshot(Cohort c) => new { c.Code, c.Name, c.TimeZone, c.Day1Date, c.Day1Time, c.ProgrammeLengthDays, c.DailyReportCutoff, c.ReportGraceMinutes };

    private static string NewInviteCode()
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        return new string(Enumerable.Range(0, 8).Select(_ => alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)]).ToArray());
    }

    private static CohortDto ToDto(Cohort c, int count) => new(c.Id, c.Code, c.Name, c.TimeZone, c.Day1Date, c.Day1Time, c.ProgrammeLengthDays, c.EndDate,
        c.DailyReportCutoff, c.ReportGraceMinutes, c.InviteCode, c.IsArchived, count);
}
