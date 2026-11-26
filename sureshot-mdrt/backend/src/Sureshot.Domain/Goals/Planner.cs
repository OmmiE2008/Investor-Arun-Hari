namespace Sureshot.Domain.Goals;

public record PlannerInput(decimal AnnualPremium, decimal AveragePremium, decimal CloseRate, decimal PresentationRate, decimal ContactRate,
    int WorkingWeeks = 48, int WorkingDays = 288);

public record PlannerScenario(string Name, decimal CloseRate, decimal Policies, decimal Presentations, decimal Meetings, decimal Prospects,
    decimal PerMonthPolicies, decimal PerWeekPresentations, decimal PerWeekMeetings, decimal PerDayProspects);

/// <summary>
/// Reverse planner: works back from a premium target to the activity needed. Every output is a projection.
/// policies = premium ÷ average premium; presentations = policies ÷ close rate;
/// meetings = presentations ÷ meeting-to-presentation rate; prospects = meetings ÷ contact rate.
/// </summary>
public static class Planner
{
    public static IReadOnlyList<PlannerScenario> Run(PlannerInput i)
    {
        if (i.AveragePremium <= 0 || i.CloseRate <= 0 || i.PresentationRate <= 0 || i.ContactRate <= 0)
            throw new ArgumentException("Rates and average premium must be above zero.");
        return new[] { ("Conservative", 0.8m), ("Expected", 1m), ("Ambitious", 1.2m) }
            .Select(s => Scenario(s.Item1, Math.Min(1m, i.CloseRate * s.Item2), i)).ToList();
    }

    private static PlannerScenario Scenario(string name, decimal close, PlannerInput i)
    {
        var policies = Math.Ceiling(i.AnnualPremium / i.AveragePremium);
        var presentations = Math.Ceiling(policies / close);
        var meetings = Math.Ceiling(presentations / i.PresentationRate);
        var prospects = Math.Ceiling(meetings / i.ContactRate);
        return new PlannerScenario(name, Math.Round(close, 3), policies, presentations, meetings, prospects,
            Math.Round(policies / 12, 1), Math.Round(presentations / i.WorkingWeeks, 1), Math.Round(meetings / i.WorkingWeeks, 1),
            Math.Round(prospects / i.WorkingDays, 1));
    }

    /// <summary>Splits an annual figure across 12 months by weights (even when null). Rounds so the months add up exactly.</summary>
    public static decimal[] SplitMonthly(decimal annual, IReadOnlyList<decimal>? weights = null)
    {
        var w = weights is { Count: 12 } && weights.Sum() > 0 ? weights : Enumerable.Repeat(1m, 12).ToList();
        var total = w.Sum();
        var months = w.Select(x => Math.Floor(annual * x / total)).ToArray();
        var remainder = annual - months.Sum();
        for (var m = 0; remainder > 0; m = (m + 1) % 12) { var step = Math.Min(1, remainder); months[m] += step; remainder -= step; }
        return months;
    }
}
