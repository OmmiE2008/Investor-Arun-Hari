using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Common;
using Sureshot.Application.Daily;
using Sureshot.Application.Programme;
using Sureshot.Domain.Daily;
using Sureshot.Domain.Programme;

namespace Sureshot.Application.Performance;

/// <summary>One measure, 0 to 100, and its colour band (green, amber or red).</summary>
public record PerformancePart(string Key, int Percent, string Band);

/// <summary>
/// How the agent is doing overall. The app colours itself by <see cref="Band"/>.
/// <see cref="Focus"/> is the weakest measure and <see cref="ToNextBand"/> the points it needs to reach the next band.
/// </summary>
public record PerformanceView(int Score, string Band, List<PerformancePart> Parts, string? Focus, int? ToNextBand, int GreenFrom, int AmberFrom);

public record PerformanceInputs(int? Discipline, IReadOnlyDictionary<string, decimal> Targets, IReadOnlyList<IReadOnlyDictionary<string, decimal>> RecentReports,
    int EligibleDays, int MandatoryEvents, int Attended, decimal GoalPremium, decimal Verified, int ProgrammeDay, int ProgrammeLength);

public class PerformanceScoreService(IAppDbContext db, EnrolmentLookup enrolments, DailyService daily, SettingsService settings)
{
    public const int WindowDays = 7;

    public async Task<PerformanceView?> ForAsync(Enrolment e, Discipline? discipline, MdrtProgress? progress, CancellationToken ct)
    {
        var c = e.Cohort ?? await db.Cohorts.AsNoTracking().FirstAsync(x => x.Id == e.CohortId, ct);
        var today = enrolments.Today(c);
        if (c.Day1Date is not { } d1 || today < d1) return null;
        var off = await daily.NonWorkingDaysAsync(e, c, ct);
        var from = new[] { d1, today.AddDays(-(WindowDays - 1)) }.Max();
        var reports = await db.DailyReports.AsNoTracking().Where(r => r.EnrolmentId == e.Id && r.Date >= from && r.Date <= today).ToListAsync(ct);
        var reportedToday = reports.Any(r => r.Date == today);
        // Today only counts once it is reported, so the colour never drops in the morning before the agent has had a chance.
        var eligible = 0;
        for (var d = from; d <= today; d = d.AddDays(1))
            if (!off.Contains(d) && (d < today || reportedToday)) eligible++;
        var targets = await daily.DailyTargetsAsync(e.Id, ct);
        var events = await db.ProgrammeEvents.AsNoTracking()
            .Where(x => x.Mandatory && x.Kind != EventKind.Holiday && (x.CohortId == null || x.CohortId == c.Id) && x.Date >= d1 && x.Date < today && x.Date >= today.AddDays(-30))
            .Select(x => x.Id).ToListAsync(ct);
        var attended = events.Count == 0 ? 0 : await db.EventAttendances.CountAsync(a => a.UserId == e.UserId && events.Contains(a.EventId), ct);
        var inputs = new PerformanceInputs(discipline?.Score, targets, reports.Where(r => !off.Contains(r.Date)).Select(r => (IReadOnlyDictionary<string, decimal>)r.Values).ToList(),
            eligible, events.Count, attended, progress?.GoalPremium ?? 0, progress?.Verified ?? 0, EnrolmentLookup.DayNumber(c, today) ?? 1, c.ProgrammeLengthDays);
        return Compute(inputs, await settings.GetIntAsync("performance.green_from", ct), await settings.GetIntAsync("performance.amber_from", ct));
    }

    /// <summary>
    /// Averages whichever measures exist: discipline, daily tasks (calls, prospects, presentations against target over the last 7 working days),
    /// meetings against target, attendance at required sessions (last 30 days) and verified premium against where the goal should be by today.
    /// </summary>
    public static PerformanceView? Compute(PerformanceInputs x, int greenFrom, int amberFrom)
    {
        var parts = new List<(string Key, int Pct)>();
        if (x.Discipline is { } ds) parts.Add(("discipline", ds));
        int? Against(IEnumerable<string> codes)
        {
            var pcts = codes.Where(k => x.Targets.GetValueOrDefault(k) > 0 && x.EligibleDays > 0)
                .Select(k => Math.Min(100m, 100m * x.RecentReports.Sum(r => r.GetValueOrDefault(k)) / (x.Targets[k] * x.EligibleDays))).ToList();
            return pcts.Count == 0 ? null : (int)Math.Round(pcts.Average());
        }
        if (Against(new[] { "calls", "prospects", "presentations" }) is { } tasks) parts.Add(("tasks", tasks));
        if (Against(new[] { "meetings" }) is { } meet) parts.Add(("meetings", meet));
        if (x.MandatoryEvents > 0) parts.Add(("attendance", (int)Math.Round(100m * x.Attended / x.MandatoryEvents)));
        if (x.GoalPremium > 0 && x.ProgrammeLength > 0)
        {
            var expected = x.GoalPremium * Math.Clamp(x.ProgrammeDay, 1, x.ProgrammeLength) / x.ProgrammeLength;
            parts.Add(("goal", (int)Math.Round(Math.Min(100m, 100m * x.Verified / expected))));
        }
        if (parts.Count == 0) return null;
        var score = (int)Math.Round(parts.Average(p => p.Pct));
        string Band(int v) => v >= greenFrom ? "green" : v >= amberFrom ? "amber" : "red";
        var weakest = parts.OrderBy(p => p.Pct).First();
        int? toNext = score >= greenFrom ? null : (score >= amberFrom ? greenFrom : amberFrom) - score;
        return new PerformanceView(score, Band(score), parts.Select(p => new PerformancePart(p.Key, p.Pct, Band(p.Pct))).ToList(),
            weakest.Pct < greenFrom ? weakest.Key : null, toNext, greenFrom, amberFrom);
    }
}
