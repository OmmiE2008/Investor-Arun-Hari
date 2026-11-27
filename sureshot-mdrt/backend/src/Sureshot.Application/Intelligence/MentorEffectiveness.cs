using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Intelligence;
using Sureshot.Domain.Learning;
using Sureshot.Domain.Performance;

namespace Sureshot.Application.Intelligence;

/// <summary>
/// One mentor's effectiveness over a period (brief 26-F). Deliberately several indicators side by side, with no single ranking:
/// coaching, responsiveness, agent development and recovery after intervention matter as much as the agents' business.
/// </summary>
public record MentorEffectivenessRow(Guid MentorId, string Mentor, int AssignedAgents, int CoachingSessions, decimal CoachingPerAgent,
    int QueriesHandled, int QueriesResolved, decimal? MedianFirstResponseHours, int? SlaMetPercent, decimal? AverageQueryRating,
    int? PlanCompletionPercent, int AtRiskAgents, int InterventionsClosed, decimal? ImprovementAfterInterventionPoints,
    int PracticeSessions, decimal VerifiedPremiumOfAgents);

public record MentorEffectiveness(DateOnly From, DateOnly To, List<MentorEffectivenessRow> Mentors, string Explanation);

public class MentorEffectivenessService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access)
{
    public const string Explanation =
        "Improvement after intervention compares the share of days an agent reported in the 14 days after an alert was closed with the 14 days before (percentage points). " +
        "Business is shown for context only; mentors are not ranked on it.";

    public async Task<MentorEffectiveness> GetAsync(DateOnly? from, DateOnly? to, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var end = to ?? DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var start = from ?? end.AddDays(-29);
        if (start > end) throw AppException.Validation("range.invalid", "The start date is after the end date.");
        var fromT = new DateTimeOffset(start.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var toT = new DateTimeOffset(end.ToDateTime(TimeOnly.MaxValue), TimeSpan.Zero);

        List<Guid> mentors;
        IQueryable<User>? visible = null;
        if (await access.HasPermissionAsync(me, Permissions.ReportsView, ct))
        {
            visible = await access.VisibleAgentsAsync(me, Permissions.ReportsView, ct);
            var v = visible;
            mentors = await db.AgentAssignments.Where(a => a.Relationship == "mentor" && v.Any(u => u.Id == a.AgentUserId)).Select(a => a.StaffUserId)
                .Union(db.MentorProfiles.Select(p => p.UserId)).Distinct().ToListAsync(ct);
        }
        else
        {
            await access.RequirePermissionAsync(me, Permissions.MentorshipRespond, ct);
            mentors = new() { me };
        }

        var names = await db.Users.Where(u => mentors.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        var rows = new List<MentorEffectivenessRow>();
        var now = clock.UtcNow;
        foreach (var m in mentors)
        {
            var agentQ = db.AgentAssignments.Where(a => a.StaffUserId == m && a.Relationship == "mentor");
            if (visible is not null) { var v = visible; agentQ = agentQ.Where(a => v.Any(u => u.Id == a.AgentUserId)); }
            var agents = await agentQ.Select(a => a.AgentUserId).Distinct().ToListAsync(ct);

            var sessions = await db.MentorSlots.CountAsync(s => s.MentorId == m && s.BookedBy != null && s.StartsAt >= fromT && s.StartsAt <= toT && s.StartsAt <= now, ct);
            var queries = await db.MentorQueries.AsNoTracking().Where(q => q.AssignedTo == m && q.CreatedAt >= fromT && q.CreatedAt <= toT)
                .Select(q => new { q.Status, q.CreatedAt, q.FirstRespondedAt, q.FirstResponseDueAt, q.Rating }).ToListAsync(ct);
            var responded = queries.Where(q => q.FirstRespondedAt != null).ToList();
            var hours = responded.Select(q => (decimal)(q.FirstRespondedAt!.Value - q.CreatedAt).TotalHours).OrderBy(h => h).ToList();
            var ratings = queries.Where(q => q.Rating != null).Select(q => (decimal)q.Rating!.Value).ToList();

            var plans = await db.DevelopmentPlans.AsNoTracking().Where(p => agents.Contains(p.AgentId)).Select(p => p.Items).ToListAsync(ct);
            var items = plans.SelectMany(i => i).ToList();
            var atRisk = await db.InterventionAlerts.Where(a => agents.Contains(a.AgentId) && a.Severity == AlertSeverity.High &&
                                                                 (a.Status == AlertStatus.Open || a.Status == AlertStatus.Acknowledged))
                .Select(a => a.AgentId).Distinct().CountAsync(ct);
            var closed = await db.InterventionAlerts.AsNoTracking()
                .Where(a => agents.Contains(a.AgentId) && a.Status == AlertStatus.Resolved && a.ResolvedAt >= fromT && a.ResolvedAt <= toT)
                .Select(a => new { a.AgentId, a.ResolvedAt }).ToListAsync(ct);
            var deltas = new List<decimal>();
            foreach (var c in closed.Where(c => c.ResolvedAt <= now.AddDays(-14)))
            {
                var day = DateOnly.FromDateTime(c.ResolvedAt!.Value.UtcDateTime);
                var dates = await db.DailyReports.Where(r => db.Enrolments.Any(e => e.Id == r.EnrolmentId && e.UserId == c.AgentId) &&
                                                             r.Date >= day.AddDays(-14) && r.Date < day.AddDays(14)).Select(r => r.Date).ToListAsync(ct);
                deltas.Add(Math.Round((dates.Count(d => d >= day) - dates.Count(d => d < day)) / 14m * 100, 1));
            }
            var practice = await db.RolePlaySessions.CountAsync(s => agents.Contains(s.UserId) && s.Status == RolePlayStatus.Completed && s.StartedAt >= fromT && s.StartedAt <= toT, ct);
            var premium = await db.BusinessEntries.Where(b => b.Status == VerificationStatus.Verified && b.Date >= start && b.Date <= end &&
                                                              db.Enrolments.Any(e => e.Id == b.EnrolmentId && agents.Contains(e.UserId)))
                .SumAsync(b => (decimal?)b.FirstYearPremium, ct) ?? 0;

            rows.Add(new MentorEffectivenessRow(m, names.GetValueOrDefault(m, "Unknown"), agents.Count, sessions,
                agents.Count == 0 ? 0 : Math.Round((decimal)sessions / agents.Count, 1),
                queries.Count, queries.Count(q => q.Status is QueryStatus.Resolved or QueryStatus.Closed),
                Median(hours), responded.Count == 0 ? null : (int)Math.Round(100.0 * responded.Count(q => q.FirstResponseDueAt == null || q.FirstRespondedAt <= q.FirstResponseDueAt) / responded.Count),
                ratings.Count == 0 ? null : Math.Round(ratings.Average(), 1),
                items.Count == 0 ? null : (int)Math.Round(100.0 * items.Count(i => i.Status == PlanItemStatus.Done) / items.Count),
                atRisk, closed.Count, deltas.Count == 0 ? null : Math.Round(deltas.Average(), 1), practice, premium));
        }
        return new MentorEffectiveness(start, end, rows.OrderBy(r => r.Mentor).ToList(), Explanation);
    }

    public static decimal? Median(List<decimal> sorted) =>
        sorted.Count == 0 ? null : Math.Round(sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2, 1);
}
