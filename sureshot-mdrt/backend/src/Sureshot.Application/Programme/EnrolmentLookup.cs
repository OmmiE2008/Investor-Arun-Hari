using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Common;
using Sureshot.Domain.Programme;

namespace Sureshot.Application.Programme;

/// <summary>Finds the caller's active enrolment and works out programme dates in the cohort's time zone.</summary>
public class EnrolmentLookup(IAppDbContext db, IClock clock)
{
    public async Task<Enrolment> RequireActiveAsync(Guid userId, CancellationToken ct = default) =>
        await db.Enrolments.Include(e => e.Cohort)
            .Where(e => e.UserId == userId && e.Status == EnrolmentStatus.Active)
            .OrderByDescending(e => e.EnrolledAt).FirstOrDefaultAsync(ct)
        ?? throw AppException.Validation("enrolment.none", "You are not in an active programme cohort yet. Ask your programme admin.");

    public DateOnly Today(Cohort c)
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.UtcNow, tz).DateTime);
    }

    public DateTime LocalNow(Cohort c) => TimeZoneInfo.ConvertTime(clock.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone)).DateTime;

    /// <summary>Programme day number for a date (1-based), or null outside the programme.</summary>
    public static int? DayNumber(Cohort c, DateOnly date)
    {
        if (c.Day1Date is not { } d1) return null;
        var n = date.DayNumber - d1.DayNumber + 1;
        return n >= 1 && n <= c.ProgrammeLengthDays ? n : null;
    }
}
