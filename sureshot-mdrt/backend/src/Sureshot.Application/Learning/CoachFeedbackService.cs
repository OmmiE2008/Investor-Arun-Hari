using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Learning;

namespace Sureshot.Application.Learning;

public record CoachFeedbackRequest(string Question, string Answer, List<string>? Sources, bool Helpful, bool Wrong = false, string? Comment = null);
public record CoachFeedbackDto(Guid Id, string Agent, string Question, string Answer, List<string> Sources, bool Helpful, bool Wrong, string? Comment,
    CoachFeedbackStatus Status, DateTimeOffset CreatedAt, string? ReviewNote);
public record ReviewCoachFeedback(CoachFeedbackStatus Status, string? Note);
public record CoachQuality(int Answers, int Helpful, int NotHelpful, int Wrong, int Open, int? HelpfulPercent);

/// <summary>Agents rate coach answers; unhelpful or wrong ones queue for the content team, who fix the approved material and close the item.</summary>
public class CoachFeedbackService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit, PrivacyGuard guard)
{
    public async Task<Guid> SubmitAsync(CoachFeedbackRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        if (string.IsNullOrWhiteSpace(req.Question) || string.IsNullOrWhiteSpace(req.Answer))
            throw AppException.Validation("coach_feedback.empty", "The question and answer are needed.");
        if (req.Comment is { } c) guard.Check(c);
        var f = new CoachFeedback
        {
            UserId = me, Question = Trim(req.Question, 500), Answer = Trim(req.Answer, 4000), Sources = (req.Sources ?? new()).Take(10).Select(s => Trim(s, 200)).ToList(),
            Helpful = req.Helpful && !req.Wrong, Wrong = req.Wrong, Comment = req.Comment is null ? null : Trim(req.Comment, 1000),
            Status = req.Helpful && !req.Wrong ? CoachFeedbackStatus.Dismissed : CoachFeedbackStatus.Open, CreatedAt = clock.UtcNow,
        };
        db.CoachFeedback.Add(f);
        await db.SaveChangesAsync(ct);
        return f.Id;
    }

    public async Task<(List<CoachFeedbackDto> Items, CoachQuality Quality)> ListAsync(CoachFeedbackStatus? status, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.ContentManage, ct);
        var q = db.CoachFeedback.AsNoTracking().Where(f => !f.Helpful);
        if (status is { } s) q = q.Where(f => f.Status == s);
        var rows = await q.OrderByDescending(f => f.CreatedAt).Take(300)
            .Select(f => new { f, Name = db.Users.Where(u => u.Id == f.UserId).Select(u => u.FullName).FirstOrDefault() }).ToListAsync(ct);
        var all = await db.CoachFeedback.AsNoTracking().GroupBy(_ => 1)
            .Select(g => new { N = g.Count(), H = g.Count(f => f.Helpful), W = g.Count(f => f.Wrong), O = g.Count(f => f.Status == CoachFeedbackStatus.Open) }).FirstOrDefaultAsync(ct);
        var quality = all is null ? new CoachQuality(0, 0, 0, 0, 0, null)
            : new CoachQuality(all.N, all.H, all.N - all.H - all.W, all.W, all.O, (int)Math.Round(100.0 * all.H / all.N));
        return (rows.Select(r => new CoachFeedbackDto(r.f.Id, r.Name ?? "Unknown", r.f.Question, r.f.Answer, r.f.Sources, r.f.Helpful, r.f.Wrong, r.f.Comment,
            r.f.Status, r.f.CreatedAt, r.f.ReviewNote)).ToList(), quality);
    }

    public async Task ReviewAsync(Guid id, ReviewCoachFeedback req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.ContentManage, ct);
        if (req.Status == CoachFeedbackStatus.Open) throw AppException.Validation("coach_feedback.status", "Choose fixed or dismissed.");
        var f = await db.CoachFeedback.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Feedback");
        f.Status = req.Status;
        f.ReviewedBy = me;
        f.ReviewedAt = clock.UtcNow;
        f.ReviewNote = string.IsNullOrWhiteSpace(req.Note) ? null : Trim(req.Note, 1000);
        audit.Record("coach_feedback.reviewed", "coach_feedback", f.Id, after: new { f.Status });
        await db.SaveChangesAsync(ct);
    }

    private static string Trim(string s, int max) => s.Length <= max ? s.Trim() : s[..max].Trim();
}
