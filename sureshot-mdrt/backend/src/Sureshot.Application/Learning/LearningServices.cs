using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Application.Programme;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Learning;
using Sureshot.Domain.Programme;

namespace Sureshot.Application.Learning;

// ---------- Academy ----------

public record CourseCard(Guid Id, string Title, string Description, string? Dimension, int Lessons, int Completed, bool Recommended, bool IsPublished,
    string Category = "insurance_fundamentals", string Locale = "en", string? Trainer = null, int Minutes = 0, bool Mandatory = false,
    DateTimeOffset? PublishAt = null, DateTimeOffset? ArchivedAt = null, double? Rating = null, int Ratings = 0);
public record LessonSummary(Guid Id, int Order, string Title, LessonKind Kind, int Minutes, bool Completed, int? Score);
public record CourseDetail(CourseCard Course, List<LessonSummary> Lessons);
public record QuizItemView(string Question, List<string> Options);
public record LessonView(Guid Id, Guid CourseId, string Title, LessonKind Kind, string Body, string? VideoUrl, int Minutes, List<QuizItemView> Quiz, int PassMark,
    bool Completed, int? Score, Guid? NextLessonId, Guid? FileId = null);
public record LessonResult(bool Passed, int Score, Guid? NextLessonId, List<int>? CorrectIndexes);
public record SaveCourseRequest(string Title, Dictionary<string, string>? TitleI18n, string? Description, string? Dimension, int SortOrder, bool IsPublished,
    string? Category = null, string? Locale = null, string? Trainer = null, DateTimeOffset? PublishAt = null, bool Mandatory = false, List<Guid>? CohortIds = null,
    List<Guid>? GroupIds = null);
public record SaveLessonRequest(int Order, string Title, LessonKind Kind, string? Body, string? VideoUrl, int Minutes, List<QuizItem>? Quiz, int? PassMark, Guid? FileId = null);
public record AdminLesson(Guid Id, int Order, string Title, LessonKind Kind, string Body, string? VideoUrl, int Minutes, List<QuizItem> Quiz, int PassMark, int Completions, Guid? FileId = null);
public record LearningFeedbackRequest(int Rating, string? Comment, Guid? LessonId);
public record ArchiveRequest(bool Archived);

public class AcademyService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit)
{
    public async Task<List<CourseCard>> ListForMeAsync(CancellationToken ct = default) => await ListForMeAsync(null, null, null, ct);

    /// <summary>Published, current courses the agent may see, with category, language and search filters; recommended first.</summary>
    public async Task<List<CourseCard>> ListForMeAsync(string? category, string? language, string? search, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var locale = await db.Users.Where(u => u.Id == me).Select(u => u.Locale).FirstAsync(ct);
        var dev = await db.SkillProfiles.AsNoTracking().Where(p => p.UserId == me).OrderByDescending(p => p.GeneratedAt).Select(p => p.DevelopmentAreas).FirstOrDefaultAsync(ct) ?? new();
        var courses = await VisibleCoursesAsync(me, ct);
        if (!string.IsNullOrWhiteSpace(category)) courses = courses.Where(c => c.Category == category).ToList();
        if (!string.IsNullOrWhiteSpace(language)) courses = courses.Where(c => c.Locale == language).ToList();
        if (!string.IsNullOrWhiteSpace(search)) courses = courses.Where(c => c.Title.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase)
                                                                          || c.Description.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        var done = await db.LessonProgress.Where(p => p.UserId == me).Select(p => p.LessonId).ToListAsync(ct);
        var ratings = await RatingsAsync(courses.Select(c => c.Id).ToList(), ct);
        return courses.Select(c => Card(c, Title(c, locale), c.Lessons.Count(l => done.Contains(l.Id)), (c.Dimension is not null && dev.Contains(c.Dimension)) || c.Mandatory, ratings))
            .OrderByDescending(c => c.Recommended && c.Completed < c.Lessons).ThenBy(c => c.Completed == c.Lessons).ToList();
    }

    private async Task<List<Course>> VisibleCoursesAsync(Guid me, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var courses = await db.Courses.AsNoTracking().Include(c => c.Lessons).Where(c => c.IsPublished && c.ArchivedAt == null && (c.PublishAt == null || c.PublishAt <= now))
            .OrderBy(c => c.SortOrder).ToListAsync(ct);
        var cohorts = await db.Enrolments.Where(e => e.UserId == me && e.Status == EnrolmentStatus.Active).Select(e => e.CohortId).ToListAsync(ct);
        var groups = await db.GroupMembers.Where(m => m.UserId == me).Select(m => m.GroupId).ToListAsync(ct);
        var staff = await db.Users.AnyAsync(u => u.Id == me && u.Kind == UserKind.Staff, ct);
        return staff ? courses : courses.Where(c => (c.CohortIds.Count == 0 || c.CohortIds.Any(cohorts.Contains)) && (c.GroupIds.Count == 0 || c.GroupIds.Any(groups.Contains))).ToList();
    }

    private async Task<Dictionary<Guid, (double Avg, int N)>> RatingsAsync(List<Guid> ids, CancellationToken ct) =>
        (await db.LearningFeedback.Where(f => ids.Contains(f.CourseId) && f.LessonId == null).GroupBy(f => f.CourseId)
            .Select(g => new { g.Key, Avg = g.Average(f => (double)f.Rating), N = g.Count() }).ToListAsync(ct)).ToDictionary(x => x.Key, x => (x.Avg, x.N));

    private static CourseCard Card(Course c, string title, int completed, bool recommended, Dictionary<Guid, (double Avg, int N)> ratings) =>
        new(c.Id, title, c.Description, c.Dimension, c.Lessons.Count, completed, recommended, c.IsPublished, c.Category, c.Locale, c.Trainer, c.Lessons.Sum(l => l.Minutes),
            c.Mandatory, c.PublishAt, c.ArchivedAt, ratings.TryGetValue(c.Id, out var r) ? Math.Round(r.Avg, 1) : null, ratings.TryGetValue(c.Id, out var r2) ? r2.N : 0);

    /// <summary>One rating per agent per course (or lesson); a new rating replaces the old one.</summary>
    public async Task FeedbackAsync(Guid courseId, LearningFeedbackRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        if (req.Rating is < 1 or > 5) throw AppException.Validation("feedback.rating", "Choose a rating from 1 to 5.");
        if ((await VisibleCoursesAsync(me, ct)).All(c => c.Id != courseId)) throw AppException.NotFound("Course");
        var f = await db.LearningFeedback.FirstOrDefaultAsync(x => x.UserId == me && x.CourseId == courseId && x.LessonId == req.LessonId, ct);
        if (f is null) { f = new LearningFeedback { UserId = me, CourseId = courseId, LessonId = req.LessonId }; db.LearningFeedback.Add(f); }
        f.Rating = req.Rating; f.Comment = string.IsNullOrWhiteSpace(req.Comment) ? null : req.Comment.Trim(); f.At = clock.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task<List<LearningFeedback>> FeedbackListAsync(Guid courseId, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.AcademyManage, ct);
        return await db.LearningFeedback.AsNoTracking().Where(f => f.CourseId == courseId).OrderByDescending(f => f.At).Take(500).ToListAsync(ct);
    }

    public async Task ArchiveAsync(Guid courseId, ArchiveRequest req, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.AcademyManage, ct);
        var c = await db.Courses.FirstOrDefaultAsync(x => x.Id == courseId, ct) ?? throw AppException.NotFound("Course");
        c.ArchivedAt = req.Archived ? clock.UtcNow : null; c.UpdatedAt = clock.UtcNow;
        audit.Record(req.Archived ? "course.archived" : "course.restored", "course", c.Id);
        await db.SaveChangesAsync(ct);
    }

    public async Task<CourseDetail> CourseAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var c = (await VisibleCoursesAsync(me, ct)).FirstOrDefault(x => x.Id == id) ?? throw AppException.NotFound("Course");
        var progress = await db.LessonProgress.AsNoTracking().Where(p => p.UserId == me).ToDictionaryAsync(p => p.LessonId, ct);
        var locale = await db.Users.Where(u => u.Id == me).Select(u => u.Locale).FirstAsync(ct);
        var lessons = c.Lessons.OrderBy(l => l.Order).Select(l => new LessonSummary(l.Id, l.Order, l.Title, l.Kind, l.Minutes, progress.ContainsKey(l.Id), progress.GetValueOrDefault(l.Id)?.Score)).ToList();
        return new CourseDetail(Card(c, Title(c, locale), lessons.Count(l => l.Completed), false, await RatingsAsync(new() { c.Id }, ct)), lessons);
    }

    public async Task<LessonView> LessonAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var l = await db.Lessons.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Lesson");
        if ((await VisibleCoursesAsync(me, ct)).All(c => c.Id != l.CourseId)) throw AppException.NotFound("Lesson");
        var p = await db.LessonProgress.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == me && x.LessonId == id, ct);
        return new LessonView(l.Id, l.CourseId, l.Title, l.Kind, l.Body, l.VideoUrl, l.Minutes, l.Quiz.Select(q => new QuizItemView(q.Question, q.Options)).ToList(),
            l.PassMark, p is not null, p?.Score, await NextAsync(l, ct), l.FileId);
    }

    private async Task<Guid?> NextAsync(Lesson l, CancellationToken ct) =>
        await db.Lessons.Where(x => x.CourseId == l.CourseId && x.Order > l.Order).OrderBy(x => x.Order).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);

    /// <summary>Marks an article or video done, or grades a quiz (answers are option indexes). A quiz counts as done once passed.</summary>
    public async Task<LessonResult> CompleteAsync(Guid id, List<int>? answers, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var l = await db.Lessons.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Lesson");
        var score = 100;
        if (l.Kind == LessonKind.Quiz)
        {
            if (answers is null || answers.Count != l.Quiz.Count) throw AppException.Validation("quiz.incomplete", "Answer every question.");
            var right = l.Quiz.Where((q, i) => q.CorrectIndex == answers[i]).Count();
            score = l.Quiz.Count == 0 ? 100 : (int)Math.Round(100.0 * right / l.Quiz.Count);
        }
        var passed = score >= l.PassMark;
        var p = await db.LessonProgress.FirstOrDefaultAsync(x => x.UserId == me && x.LessonId == id, ct);
        if (passed)
        {
            if (p is null) db.LessonProgress.Add(new LessonProgress { UserId = me, LessonId = id, CompletedAt = clock.UtcNow, Score = l.Kind == LessonKind.Quiz ? score : null, Attempts = 1 });
            else { p.Attempts++; if (l.Kind == LessonKind.Quiz && score > (p.Score ?? 0)) p.Score = score; }
            await db.SaveChangesAsync(ct);
        }
        return new LessonResult(passed, score, await NextAsync(l, ct), l.Kind == LessonKind.Quiz && passed ? l.Quiz.Select(q => q.CorrectIndex).ToList() : null);
    }

    // Admin
    public async Task<List<CourseCard>> AdminListAsync(CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.AcademyManage, ct);
        var rows = await db.Courses.AsNoTracking().Include(c => c.Lessons).OrderBy(c => c.SortOrder).ToListAsync(ct);
        var ids = rows.SelectMany(c => c.Lessons).Select(l => l.Id).ToList();
        var completions = await db.LessonProgress.Where(p => ids.Contains(p.LessonId)).GroupBy(p => p.LessonId).Select(g => new { g.Key, n = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.n, ct);
        var ratings = await RatingsAsync(rows.Select(c => c.Id).ToList(), ct);
        return rows.Select(c => Card(c, c.Title, c.Lessons.Sum(l => completions.GetValueOrDefault(l.Id)), false, ratings)).ToList();
    }

    public async Task<List<AdminLesson>> AdminLessonsAsync(Guid courseId, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.AcademyManage, ct);
        var lessons = await db.Lessons.AsNoTracking().Where(l => l.CourseId == courseId).OrderBy(l => l.Order).ToListAsync(ct);
        var ids = lessons.Select(l => l.Id).ToList();
        var completions = await db.LessonProgress.Where(p => ids.Contains(p.LessonId)).GroupBy(p => p.LessonId).Select(g => new { g.Key, n = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.n, ct);
        return lessons.Select(l => new AdminLesson(l.Id, l.Order, l.Title, l.Kind, l.Body, l.VideoUrl, l.Minutes, l.Quiz, l.PassMark, completions.GetValueOrDefault(l.Id), l.FileId)).ToList();
    }

    public async Task<Guid> SaveCourseAsync(Guid? id, SaveCourseRequest req, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.AcademyManage, ct);
        if (string.IsNullOrWhiteSpace(req.Title)) throw AppException.Validation("course.title", "Add a title.");
        if (req.Category is { } cat && !AcademyCategories.All.Contains(cat)) throw AppException.Validation("course.category", "Unknown category.");
        Course c;
        if (id is { } cid) c = await db.Courses.FirstOrDefaultAsync(x => x.Id == cid, ct) ?? throw AppException.NotFound("Course");
        else { c = new Course { CreatedAt = clock.UtcNow }; db.Courses.Add(c); }
        c.Title = req.Title.Trim(); c.TitleI18n = req.TitleI18n ?? new(); c.Description = req.Description?.Trim() ?? "";
        c.Dimension = string.IsNullOrWhiteSpace(req.Dimension) ? null : req.Dimension.Trim(); c.SortOrder = req.SortOrder; c.IsPublished = req.IsPublished;
        if (req.Category is not null) c.Category = req.Category;
        if (req.Locale is not null) c.Locale = req.Locale;
        c.Trainer = req.Trainer?.Trim(); c.PublishAt = req.PublishAt; c.Mandatory = req.Mandatory; c.CohortIds = req.CohortIds ?? new(); c.GroupIds = req.GroupIds ?? new();
        c.UpdatedAt = clock.UtcNow;
        audit.Record(id is null ? "course.created" : "course.updated", "course", c.Id, after: new { c.Title, c.IsPublished });
        await db.SaveChangesAsync(ct);
        return c.Id;
    }

    public async Task<Guid> SaveLessonAsync(Guid courseId, Guid? id, SaveLessonRequest req, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.AcademyManage, ct);
        if (!await db.Courses.AnyAsync(c => c.Id == courseId, ct)) throw AppException.NotFound("Course");
        if (string.IsNullOrWhiteSpace(req.Title)) throw AppException.Validation("lesson.title", "Add a title.");
        if (!Links.IsSafe(req.VideoUrl)) throw AppException.Validation("lesson.url", "The video link must start with https://");
        var quiz = req.Quiz ?? new();
        if (req.Kind == LessonKind.Quiz && (quiz.Count == 0 || quiz.Any(q => q.Options.Count < 2 || q.CorrectIndex < 0 || q.CorrectIndex >= q.Options.Count)))
            throw AppException.Validation("lesson.quiz", "Each quiz question needs two or more options and a correct one.");
        Lesson l;
        if (id is { } lid) l = await db.Lessons.FirstOrDefaultAsync(x => x.Id == lid && x.CourseId == courseId, ct) ?? throw AppException.NotFound("Lesson");
        else { l = new Lesson { CourseId = courseId }; db.Lessons.Add(l); }
        l.Order = req.Order; l.Title = req.Title.Trim(); l.Kind = req.Kind; l.Body = req.Body ?? ""; l.VideoUrl = req.VideoUrl?.Trim();
        l.Minutes = Math.Clamp(req.Minutes, 1, 240); l.Quiz = quiz; l.PassMark = Math.Clamp(req.PassMark ?? 60, 0, 100); l.FileId = req.FileId;
        if (req.Kind == LessonKind.Document && req.FileId is null) throw AppException.Validation("lesson.file", "Upload the document for this lesson.");
        audit.Record(id is null ? "lesson.created" : "lesson.updated", "lesson", l.Id, after: new { l.Title, l.Kind });
        await db.SaveChangesAsync(ct);
        return l.Id;
    }

    public async Task DeleteLessonAsync(Guid courseId, Guid id, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.AcademyManage, ct);
        var l = await db.Lessons.FirstOrDefaultAsync(x => x.Id == id && x.CourseId == courseId, ct) ?? throw AppException.NotFound("Lesson");
        db.Lessons.Remove(l);
        await db.LessonProgress.Where(p => p.LessonId == id).ExecuteDeleteAsync(ct);
        audit.Record("lesson.deleted", "lesson", id, before: new { l.Title });
        await db.SaveChangesAsync(ct);
    }

    private static string Title(Course c, string locale) => locale != "en" && c.TitleI18n.TryGetValue(locale, out var t) ? t : c.Title;
}

// ---------- Mentor queries and slots ----------

public record QueryMessageDto(Guid Id, Guid AuthorId, string AuthorName, bool FromAgent, string Body, DateTimeOffset At, List<Guid> FileIds, bool Internal);
public record QueryDto(Guid Id, string Ticket, Guid AgentId, string AgentName, string Category, string Subject, QueryStatus Status, QueryPriority Priority,
    Guid? AssignedTo, string? AssignedName, string? AssignmentReason, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, DateTimeOffset? FirstResponseDueAt,
    DateTimeOffset? ResolutionDueAt, DateTimeOffset? FirstRespondedAt, DateTimeOffset? ResolvedAt, DateTimeOffset? ClosedAt, int EscalationLevel, bool Overdue,
    int? Rating, string? Feedback, List<QueryMessageDto> Messages);
public record NewQueryRequest(string Category, string Subject, string Body, QueryPriority Priority = QueryPriority.Normal, List<Guid>? FileIds = null);
/// <summary>Close is kept for older clients: from staff it now means "resolved", from the agent "closed".</summary>
public record ReplyRequest(string Body, bool Close = false, bool Resolve = false, bool Internal = false, List<Guid>? FileIds = null);
public record AssignRequest(Guid MentorId, string? Reason);
public record PriorityRequest(QueryPriority Priority);
public record QueryFeedbackRequest(int Rating, string? Comment);
public record MentorProfileDto(Guid UserId, string Name, List<string> Expertise, List<string> Languages, int MaxOpenQueries, bool Available, int OpenQueries);
public record SaveMentorProfileRequest(List<string> Expertise, List<string> Languages, int MaxOpenQueries, bool Available);
public record MentorCandidate(Guid UserId, List<string> Expertise, List<string> Languages, int Open, int Max, bool Available, bool IsAgentsMentor);
public record SlotDto(Guid Id, Guid MentorId, string MentorName, DateTimeOffset StartsAt, int Minutes, bool Booked, bool Mine, string? Topic, string? JoinUrl);
public record NewSlotsRequest(List<DateTimeOffset> Starts, int Minutes, string? JoinUrl);
public record BookRequest(string? Topic);

public class MentorService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit, NotificationService notifications,
    SettingsService settings, Sureshot.Application.Files.FileService files)
{
    private static readonly QueryStatus[] Live = { QueryStatus.Open, QueryStatus.Assigned, QueryStatus.InProgress, QueryStatus.Answered };

    public async Task<QueryDto> AskAsync(NewQueryRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        if (string.IsNullOrWhiteSpace(req.Subject) || string.IsNullOrWhiteSpace(req.Body)) throw AppException.Validation("query.invalid", "Add a subject and your question.");
        var category = NormaliseCategory(req.Category);
        var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == me, ct);
        var now = clock.UtcNow;
        var q = new MentorQuery { AgentId = me, Category = category, Subject = req.Subject.Trim(), Priority = req.Priority, Locale = user.Locale, CreatedAt = now, UpdatedAt = now };
        await SetDueDatesAsync(q, ct);
        q.Messages.Add(new QueryMessage { QueryId = q.Id, AuthorId = me, Body = req.Body.Trim(), FileIds = req.FileIds ?? new(), At = now });
        await files.RequireOwnAsync(req.FileIds ?? new(), "query", ct, q.Id);
        db.MentorQueries.Add(q);
        var pick = Choose(await CandidatesAsync(q, null, ct), q.Category, q.Locale);
        if (pick is { } p)
        {
            q.AssignedTo = p.UserId; q.AssignmentReason = p.Reason; q.Status = QueryStatus.Assigned;
        }
        await db.SaveChangesAsync(ct);
        if (q.AssignedTo is { } mentor)
        {
            notifications.Notify(mentor, "query", $"New query {Ticket(q)} assigned to you", q.Subject, "/admin/mentoring");
            await db.SaveChangesAsync(ct);
        }
        return await GetAsync(q.Id, ct);
    }

    public static string Ticket(MentorQuery q) => $"Q-{q.Number:D6}";

    public static string NormaliseCategory(string? raw)
    {
        var c = (raw ?? "").Trim().ToLowerInvariant().Replace(' ', '_');
        return QueryCategories.All.Contains(c) ? c : "other";
    }

    private async Task SetDueDatesAsync(MentorQuery q, CancellationToken ct)
    {
        var first = await settings.GetIntAsync("queries.first_response_hours." + q.Priority.ToString().ToLowerInvariant(), ct);
        var resolve = await settings.GetIntAsync("queries.resolution_hours", ct);
        q.FirstResponseDueAt = q.CreatedAt.AddHours(first);
        q.ResolutionDueAt = q.CreatedAt.AddHours(Math.Max(resolve, first));
    }

    /// <summary>
    /// Mentor assignment engine (prompt 13): the agent's own mentor first, then expertise in the category, then language,
    /// then lightest workload. Mentors who are away or at capacity are skipped.
    /// </summary>
    public static (Guid UserId, string Reason)? Choose(IEnumerable<MentorCandidate> candidates, string category, string locale)
    {
        var best = candidates.Where(c => c.Available && c.Open < c.Max)
            .Select(c =>
            {
                var score = (c.IsAgentsMentor ? 6.0 : 0) + (c.Expertise.Contains(category) ? 3 : 0) + (c.Languages.Contains(locale) ? 2 : 0) - 3.0 * c.Open / Math.Max(1, c.Max);
                var why = new List<string>();
                if (c.IsAgentsMentor) why.Add("assigned mentor");
                if (c.Expertise.Contains(category)) why.Add("expertise");
                if (c.Languages.Contains(locale)) why.Add("language");
                why.Add($"workload {c.Open}/{c.Max}");
                return (c, score, why);
            })
            .OrderByDescending(x => x.score).ThenBy(x => x.c.Open).FirstOrDefault();
        return best.c is null ? null : (best.c.UserId, string.Join(", ", best.why));
    }

    private async Task<List<MentorCandidate>> CandidatesAsync(MentorQuery q, Guid? exclude, CancellationToken ct)
    {
        var profiles = await db.MentorProfiles.AsNoTracking().ToListAsync(ct);
        var assigned = await db.AgentAssignments.Where(a => a.AgentUserId == q.AgentId && a.Relationship == "mentor").Select(a => a.StaffUserId).ToListAsync(ct);
        var ids = profiles.Select(p => p.UserId).Concat(assigned).Distinct().Where(id => id != exclude).ToList();
        var open = await db.MentorQueries.Where(x => x.AssignedTo != null && ids.Contains(x.AssignedTo.Value) && Live.Contains(x.Status))
            .GroupBy(x => x.AssignedTo!.Value).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        var list = new List<MentorCandidate>();
        foreach (var id in ids)
        {
            if (!await access.HasPermissionAsync(id, Permissions.MentorshipRespond, ct)) continue;
            if (!await (await access.VisibleAgentsAsync(id, Permissions.MentorshipRespond, ct)).AnyAsync(u => u.Id == q.AgentId, ct)) continue;
            var p = profiles.FirstOrDefault(x => x.UserId == id) ?? new MentorProfile { UserId = id };
            list.Add(new MentorCandidate(id, p.Expertise, p.Languages, open.GetValueOrDefault(id), p.MaxOpenQueries, p.Available, assigned.Contains(id)));
        }
        return list;
    }

    public async Task<List<QueryDto>> MineAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var ids = await db.MentorQueries.Where(q => q.AgentId == me).OrderByDescending(q => q.UpdatedAt).Select(q => q.Id).ToListAsync(ct);
        return await LoadAsync(ids, true, ct);
    }

    public async Task<List<QueryDto>> InboxAsync(QueryStatus? status, CancellationToken ct = default) => await InboxAsync(status, null, null, false, ct);

    /// <summary>The query queue (AD20): by status, category, assignee, or only overdue tickets.</summary>
    public async Task<List<QueryDto>> InboxAsync(QueryStatus? status, string? category, Guid? assignedTo, bool overdueOnly, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.MentorshipRespond, ct);
        var agents = await access.VisibleAgentsAsync(me, Permissions.MentorshipRespond, ct);
        var now = clock.UtcNow;
        var q = db.MentorQueries.Where(x => agents.Any(a => a.Id == x.AgentId));
        if (status is { } st) q = st == QueryStatus.Open ? q.Where(x => x.Status == QueryStatus.Open || x.Status == QueryStatus.Assigned || x.Status == QueryStatus.InProgress) : q.Where(x => x.Status == st);
        if (!string.IsNullOrWhiteSpace(category)) q = q.Where(x => x.Category == category);
        if (assignedTo is { } at) q = q.Where(x => x.AssignedTo == at);
        if (overdueOnly) q = q.Where(x => Live.Contains(x.Status) && ((x.FirstRespondedAt == null && x.FirstResponseDueAt < now) || x.ResolutionDueAt < now));
        var ids = await q.OrderByDescending(x => x.Priority).ThenBy(x => x.FirstResponseDueAt).Select(x => x.Id).Take(300).ToListAsync(ct);
        return await LoadAsync(ids, false, ct);
    }

    public async Task<QueryDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var (_, isAgent) = await RequireAccessAsync(id, ct);
        return (await LoadAsync(new List<Guid> { id }, isAgent, ct)).Single();
    }

    private async Task<(MentorQuery Query, bool IsAgent)> RequireAccessAsync(Guid id, CancellationToken ct)
    {
        var me = current.RequireUserId();
        var q = await db.MentorQueries.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Question");
        if (q.AgentId == me) return (q, true);
        await access.RequireAgentAsync(me, Permissions.MentorshipRespond, q.AgentId, ct);
        return (q, false);
    }

    public async Task<QueryDto> ReplyAsync(Guid id, ReplyRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var (q, isAgent) = await RequireAccessAsync(id, ct);
        if (q.Status == QueryStatus.Closed) throw AppException.Conflict("query.closed", "This query is closed. Ask a new one if you need more help.");
        if (isAgent && req.Internal) throw AppException.Forbidden("Internal notes are for staff.");
        await files.RequireOwnAsync(req.FileIds ?? new(), "query", ct, q.Id);
        var now = clock.UtcNow;
        if (!string.IsNullOrWhiteSpace(req.Body))
            db.QueryMessages.Add(new QueryMessage { QueryId = q.Id, AuthorId = me, Body = req.Body.Trim(), FileIds = req.FileIds ?? new(), Internal = req.Internal, At = now });
        q.UpdatedAt = now;
        if (isAgent)
        {
            if (req.Close) { q.Status = QueryStatus.Closed; q.ClosedAt = now; q.ResolvedAt ??= now; }
            else
            {
                // A reply reopens a resolved ticket.
                if (q.Status == QueryStatus.Resolved) { q.ResolvedAt = null; await SetDueDatesFromAsync(q, now, ct); }
                q.Status = q.AssignedTo is null ? QueryStatus.Open : QueryStatus.InProgress;
            }
            if (q.AssignedTo is { } staff) notifications.Notify(staff, "query", $"Agent replied on {Ticket(q)}", q.Subject, "/admin/mentoring");
        }
        else if (!req.Internal)
        {
            q.AssignedTo ??= me;
            q.FirstRespondedAt ??= now;
            if (req.Resolve || req.Close) { q.Status = QueryStatus.Resolved; q.ResolvedAt = now; }
            else q.Status = QueryStatus.Answered;
            notifications.Notify(q.AgentId, "query", q.Status == QueryStatus.Resolved ? $"Query {Ticket(q)} resolved" : "Your mentor replied", q.Subject, "/mentor");
        }
        else if (q.Status == QueryStatus.Assigned) q.Status = QueryStatus.InProgress;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    private async Task SetDueDatesFromAsync(MentorQuery q, DateTimeOffset from, CancellationToken ct)
    {
        var resolve = await settings.GetIntAsync("queries.resolution_hours", ct);
        q.ResolutionDueAt = from.AddHours(resolve);
    }

    public async Task<QueryDto> AssignAsync(Guid id, AssignRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var (q, isAgent) = await RequireAccessAsync(id, ct);
        if (isAgent) throw AppException.Forbidden("Only staff can assign queries.");
        if (!await access.HasPermissionAsync(req.MentorId, Permissions.MentorshipRespond, ct)
            || !await (await access.VisibleAgentsAsync(req.MentorId, Permissions.MentorshipRespond, ct)).AnyAsync(u => u.Id == q.AgentId, ct))
            throw AppException.Validation("query.assignee", "That person cannot answer this agent's queries.");
        var before = q.AssignedTo;
        q.AssignedTo = req.MentorId; q.AssignmentReason = string.IsNullOrWhiteSpace(req.Reason) ? "assigned by staff" : req.Reason.Trim();
        if (q.Status == QueryStatus.Open) q.Status = QueryStatus.Assigned;
        q.UpdatedAt = clock.UtcNow;
        audit.Record("query.assigned", "query", q.Id, before: new { assignedTo = before }, after: new { assignedTo = req.MentorId });
        notifications.Notify(req.MentorId, "query", $"Query {Ticket(q)} assigned to you", q.Subject, "/admin/mentoring");
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<QueryDto> SetPriorityAsync(Guid id, PriorityRequest req, CancellationToken ct = default)
    {
        var (q, isAgent) = await RequireAccessAsync(id, ct);
        if (isAgent) throw AppException.Forbidden("Only staff can change priority.");
        q.Priority = req.Priority;
        if (q.FirstRespondedAt is null) await SetDueDatesAsync(q, ct);
        q.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<QueryDto> FeedbackAsync(Guid id, QueryFeedbackRequest req, CancellationToken ct = default)
    {
        var (q, isAgent) = await RequireAccessAsync(id, ct);
        if (!isAgent) throw AppException.Forbidden("Only the agent can rate the answer.");
        if (q.Status is not (QueryStatus.Resolved or QueryStatus.Closed)) throw AppException.Conflict("query.open", "You can rate a query once it is resolved.");
        if (req.Rating is < 1 or > 5) throw AppException.Validation("query.rating", "Choose a rating from 1 to 5.");
        q.Rating = req.Rating; q.Feedback = req.Comment?.Trim();
        if (q.Status == QueryStatus.Resolved) { q.Status = QueryStatus.Closed; q.ClosedAt = clock.UtcNow; }
        q.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>
    /// SLA watch: overdue tickets escalate one level a day, the assignee and the programme admins are told, and from
    /// level 2 the ticket is re-routed to another mentor. Resolved tickets close after the set number of days.
    /// </summary>
    public async Task<int> EscalateAsync(CancellationToken ct = default)
    {
        var now = clock.UtcNow;
        var overdue = await db.MentorQueries.Where(x => Live.Contains(x.Status) && x.Status != QueryStatus.Answered
                && ((x.FirstRespondedAt == null && x.FirstResponseDueAt < now) || x.ResolutionDueAt < now)
                && (x.EscalatedAt == null || x.EscalatedAt < now.AddHours(-24)))
            .ToListAsync(ct);
        var admins = await db.UserRoles.Where(ur => ur.Scope == ScopeType.All && db.RolePermissions.Any(rp => rp.RoleId == ur.RoleId && rp.Permission == Permissions.UsersManage))
            .Select(ur => ur.UserId).Distinct().ToListAsync(ct);
        foreach (var q in overdue)
        {
            q.EscalationLevel++; q.EscalatedAt = now; q.UpdatedAt = now;
            if (q.EscalationLevel >= 2 && Choose(await CandidatesAsync(q, q.AssignedTo, ct), q.Category, q.Locale) is { } p)
            {
                q.AssignedTo = p.UserId; q.AssignmentReason = "re-routed after escalation; " + p.Reason;
                if (q.Status == QueryStatus.Open) q.Status = QueryStatus.Assigned;
            }
            var title = $"Query {Ticket(q)} is overdue (level {q.EscalationLevel})";
            foreach (var uid in admins.Append(q.AssignedTo ?? Guid.Empty).Where(x => x != Guid.Empty).Distinct())
                notifications.Notify(uid, "query", title, q.Subject, "/admin/mentoring", $"query:{q.Id}:esc{q.EscalationLevel}:{uid}");
            audit.Record("query.escalated", "query", q.Id, after: new { q.EscalationLevel, q.AssignedTo });
        }
        var closeDays = await settings.GetIntAsync("queries.auto_close_days", ct);
        var closed = await db.MentorQueries.Where(x => x.Status == QueryStatus.Resolved && x.ResolvedAt < now.AddDays(-closeDays))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, QueryStatus.Closed).SetProperty(x => x.ClosedAt, now), ct);
        if (overdue.Count > 0) await db.SaveChangesAsync(ct);
        return overdue.Count + closed;
    }

    // Mentor profiles (expertise, languages, capacity)
    public async Task<List<MentorProfileDto>> MentorProfilesAsync(CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.UsersManage, ct);
        var mentorRoleIds = await db.RolePermissions.Where(rp => rp.Permission == Permissions.MentorshipRespond).Select(rp => rp.RoleId).ToListAsync(ct);
        var staff = await db.UserRoles.Where(ur => mentorRoleIds.Contains(ur.RoleId)).Select(ur => ur.UserId).Distinct().ToListAsync(ct);
        var users = await db.Users.AsNoTracking().Where(u => staff.Contains(u.Id) && u.Status != UserStatus.Deactivated).OrderBy(u => u.FullName).ToListAsync(ct);
        var profiles = await db.MentorProfiles.AsNoTracking().Where(p => staff.Contains(p.UserId)).ToDictionaryAsync(p => p.UserId, ct);
        var open = await db.MentorQueries.Where(x => x.AssignedTo != null && Live.Contains(x.Status)).GroupBy(x => x.AssignedTo!.Value)
            .Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        return users.Select(u =>
        {
            var p = profiles.GetValueOrDefault(u.Id) ?? new MentorProfile { UserId = u.Id };
            return new MentorProfileDto(u.Id, u.FullName, p.Expertise, p.Languages, p.MaxOpenQueries, p.Available, open.GetValueOrDefault(u.Id));
        }).ToList();
    }

    public async Task SaveMentorProfileAsync(Guid userId, SaveMentorProfileRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        if (me != userId) await access.RequirePermissionAsync(me, Permissions.UsersManage, ct);
        if (req.Expertise.Any(e => !QueryCategories.All.Contains(e))) throw AppException.Validation("mentor.expertise", "Unknown query category.");
        if (req.MaxOpenQueries is < 1 or > 500) throw AppException.Validation("mentor.capacity", "Capacity must be between 1 and 500.");
        var p = await db.MentorProfiles.FirstOrDefaultAsync(x => x.UserId == userId, ct);
        if (p is null) { p = new MentorProfile { UserId = userId }; db.MentorProfiles.Add(p); }
        p.Expertise = req.Expertise.Distinct().ToList(); p.Languages = req.Languages.Distinct().ToList(); p.MaxOpenQueries = req.MaxOpenQueries;
        p.Available = req.Available; p.UpdatedAt = clock.UtcNow;
        audit.Record("mentor.profile_saved", "user", userId, after: new { p.Expertise, p.Languages, p.MaxOpenQueries, p.Available });
        await db.SaveChangesAsync(ct);
    }

    private async Task<List<QueryDto>> LoadAsync(List<Guid> ids, bool forAgent, CancellationToken ct)
    {
        var rows = await db.MentorQueries.AsNoTracking().Include(q => q.Messages).Where(q => ids.Contains(q.Id)).ToListAsync(ct);
        var people = rows.SelectMany(q => q.Messages.Select(m => m.AuthorId).Append(q.AgentId).Concat(q.AssignedTo is { } a ? new[] { a } : Array.Empty<Guid>())).Distinct().ToList();
        var names = await db.Users.Where(u => people.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        var now = clock.UtcNow;
        return ids.Select(id => rows.First(r => r.Id == id)).Select(q => new QueryDto(q.Id, Ticket(q), q.AgentId, names.GetValueOrDefault(q.AgentId, ""), q.Category, q.Subject,
            q.Status, q.Priority, q.AssignedTo, q.AssignedTo is { } a ? names.GetValueOrDefault(a) : null, forAgent ? null : q.AssignmentReason, q.CreatedAt, q.UpdatedAt,
            q.FirstResponseDueAt, q.ResolutionDueAt, q.FirstRespondedAt, q.ResolvedAt, q.ClosedAt, q.EscalationLevel,
            Live.Contains(q.Status) && ((q.FirstRespondedAt == null && q.FirstResponseDueAt < now) || q.ResolutionDueAt < now), q.Rating, q.Feedback,
            q.Messages.Where(m => !forAgent || !m.Internal).OrderBy(m => m.At)
                .Select(m => new QueryMessageDto(m.Id, m.AuthorId, names.GetValueOrDefault(m.AuthorId, ""), m.AuthorId == q.AgentId, m.Body, m.At, m.FileIds, m.Internal)).ToList())).ToList();
    }

    // Slots
    public async Task<List<SlotDto>> OpenSlotsForMeAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var now = clock.UtcNow;
        var mentors = await db.AgentAssignments.Where(a => a.AgentUserId == me).Select(a => a.StaffUserId).ToListAsync(ct);
        var rows = await db.MentorSlots.AsNoTracking().Where(s => s.StartsAt > now && ((s.BookedBy == null && (mentors.Count == 0 || mentors.Contains(s.MentorId))) || s.BookedBy == me))
            .OrderBy(s => s.StartsAt).Take(60).ToListAsync(ct);
        return await SlotsAsync(rows, me, ct);
    }

    public async Task<List<SlotDto>> MySlotsAsMentorAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.MentorshipRespond, ct);
        var rows = await db.MentorSlots.AsNoTracking().Where(s => s.MentorId == me && s.StartsAt > clock.UtcNow.AddDays(-1)).OrderBy(s => s.StartsAt).ToListAsync(ct);
        return await SlotsAsync(rows, me, ct);
    }

    public async Task<int> AddSlotsAsync(NewSlotsRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.MentorshipRespond, ct);
        if (!Links.IsSafe(req.JoinUrl)) throw AppException.Validation("slot.url", "The call link must start with https://");
        var existing = await db.MentorSlots.Where(s => s.MentorId == me).Select(s => s.StartsAt).ToListAsync(ct);
        var added = 0;
        foreach (var start in req.Starts.Distinct().Where(s => s > clock.UtcNow && !existing.Contains(s)))
        {
            db.MentorSlots.Add(new MentorSlot { MentorId = me, StartsAt = start, Minutes = Math.Clamp(req.Minutes, 10, 120), JoinUrl = req.JoinUrl?.Trim() });
            added++;
        }
        await db.SaveChangesAsync(ct);
        return added;
    }

    public async Task<SlotDto> BookAsync(Guid slotId, string? topic, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var now = clock.UtcNow;
        if (await db.MentorSlots.AnyAsync(s => s.BookedBy == me && s.StartsAt > now, ct))
            throw AppException.Conflict("slot.limit", "You already have a call booked. Cancel it to pick another time.");
        var rows = await db.MentorSlots.Where(s => s.Id == slotId && s.BookedBy == null && s.StartsAt > now)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.BookedBy, me).SetProperty(x => x.Topic, topic), ct);
        if (rows == 0) throw AppException.Conflict("slot.taken", "Someone just booked that time. Pick another.");
        var slot = await db.MentorSlots.AsNoTracking().FirstAsync(s => s.Id == slotId, ct);
        notifications.Notify(slot.MentorId, "slot", "Mentor call booked", $"{slot.StartsAt:dd MMM HH:mm} UTC" + (topic is null ? "" : $": {topic}"), "/admin/mentoring");
        await db.SaveChangesAsync(ct);
        return (await SlotsAsync(new List<MentorSlot> { slot }, me, ct)).Single();
    }

    public async Task CancelBookingAsync(Guid slotId, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var rows = await db.MentorSlots.Where(s => s.Id == slotId && s.BookedBy == me && s.StartsAt > clock.UtcNow)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.BookedBy, (Guid?)null).SetProperty(x => x.Topic, (string?)null), ct);
        if (rows == 0) throw AppException.NotFound("Booking");
    }

    private async Task<List<SlotDto>> SlotsAsync(List<MentorSlot> rows, Guid me, CancellationToken ct)
    {
        var ids = rows.Select(r => r.MentorId).Distinct().ToList();
        var names = await db.Users.Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        return rows.Select(s => new SlotDto(s.Id, s.MentorId, names.GetValueOrDefault(s.MentorId, ""), s.StartsAt, s.Minutes, s.BookedBy != null,
            s.BookedBy == me || s.MentorId == me, s.BookedBy == me || s.MentorId == me ? s.Topic : null, s.BookedBy == me || s.MentorId == me ? s.JoinUrl : null)).ToList();
    }
}

// ---------- Community ----------

public record PostDto(Guid Id, Guid AuthorId, string AuthorName, string? City, PostKind Kind, string Body, PostStatus Status, DateTimeOffset CreatedAt,
    int Cheers, bool CheeredByMe, bool Mine, string? ModerationNote, string? MyReaction = null, Dictionary<string, int>? Reactions = null, int Comments = 0,
    bool IsFeatured = false, Guid? GroupId = null, string Locale = "en", Guid? FileId = null, int Reports = 0);
public record NewPostRequest(PostKind Kind, string Body, Guid? GroupId = null, Guid? FileId = null);
/// <summary>Approve, reject, or (with RequestChanges) send back to the author for an edit.</summary>
public record ModerateRequest(bool Approve, string? Note, bool RequestChanges = false);
public record ReactRequest(string Reaction);
public record CommentDto(Guid Id, Guid AuthorId, string AuthorName, string Body, DateTimeOffset CreatedAt, bool Mine, bool Hidden);
public record NewCommentRequest(string Body);
public record ReportRequest(string Reason);
public record ReportDto(Guid Id, Guid? PostId, Guid? CommentId, string Excerpt, string Reason, string ReporterName, DateTimeOffset At);
public record ResolveReportRequest(bool Remove, string? Note);
public record FeatureRequest(bool Featured);
public record EditPostRequest(string Body, PostKind Kind);

public class CommunityService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit,
    EnrolmentLookup enrolments, NotificationService notifications, SettingsService settings, PrivacyGuard privacy, Sureshot.Application.Files.FileService files)
{
    public static readonly string[] Reactions = { "like", "celebrate", "insightful", "support" };
    public const string PrivacyNotice = "Never share customer names, phone numbers, policy numbers, medical details or other confidential information. A moderator reviews every post.";

    /// <summary>Approved posts in the agent's cohort and groups (featured first), plus the agent's own posts in any state.</summary>
    public async Task<List<PostDto>> FeedAsync(CancellationToken ct = default) => await FeedAsync(null, null, null, ct);

    public async Task<List<PostDto>> FeedAsync(PostKind? kind, Guid? groupId, string? locale, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var e = await enrolments.RequireActiveAsync(me, ct);
        var myGroups = await db.GroupMembers.Where(m => m.UserId == me).Select(m => m.GroupId).ToListAsync(ct);
        var q = db.Posts.AsNoTracking().Where(p => p.CohortId == e.CohortId && (p.GroupId == null || myGroups.Contains(p.GroupId.Value))
                                                   && (p.Status == PostStatus.Approved || p.AuthorId == me));
        if (kind is { } k) q = q.Where(p => p.Kind == k);
        if (groupId is { } g) q = q.Where(p => p.GroupId == g);
        if (!string.IsNullOrWhiteSpace(locale)) q = q.Where(p => p.Locale == locale);
        var rows = await q.OrderByDescending(p => p.IsFeatured && p.Status == PostStatus.Approved).ThenByDescending(p => p.CreatedAt).Take(100).ToListAsync(ct);
        return await MapAsync(rows, me, ct);
    }

    public async Task<PostDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var p = await RequireReadableAsync(me, id, ct);
        return (await MapAsync(new List<Post> { p }, me, ct)).Single();
    }

    private async Task<Post> RequireReadableAsync(Guid me, Guid id, CancellationToken ct, bool tracked = false)
    {
        var q = tracked ? db.Posts : db.Posts.AsNoTracking();
        var p = await q.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Post");
        if (p.AuthorId == me) return p;
        if (await access.HasPermissionAsync(me, Permissions.CommunityModerate, ct)) { await access.RequireCohortAsync(me, Permissions.CommunityModerate, p.CohortId, ct); return p; }
        var e = await enrolments.RequireActiveAsync(me, ct);
        if (p.Status != PostStatus.Approved || p.CohortId != e.CohortId) throw AppException.NotFound("Post");
        if (p.GroupId is { } g && !await db.GroupMembers.AnyAsync(m => m.GroupId == g && m.UserId == me, ct)) throw AppException.NotFound("Post");
        return p;
    }

    public async Task<PostDto> CreateAsync(NewPostRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var e = await enrolments.RequireActiveAsync(me, ct);
        var body = await CheckBodyAsync(req.Body, ct);
        if (req.GroupId is { } g && !await db.GroupMembers.AnyAsync(m => m.GroupId == g && m.UserId == me, ct)) throw AppException.NotFound("Group");
        if (req.FileId is { } f) await files.RequireOwnAsync(new[] { f }, "post", ct);
        if (await db.Posts.CountAsync(p => p.AuthorId == me && p.Status == PostStatus.Pending, ct) >= 5)
            throw AppException.Conflict("post.queue_full", "You have 5 posts waiting for review. Please wait for them first.");
        var locale = await db.Users.Where(u => u.Id == me).Select(u => u.Locale).FirstAsync(ct);
        var p = new Post { AuthorId = me, CohortId = e.CohortId, Kind = req.Kind, Body = body, CreatedAt = clock.UtcNow, GroupId = req.GroupId, FileId = req.FileId, Locale = locale };
        db.Posts.Add(p);
        await db.SaveChangesAsync(ct);
        return (await MapAsync(new List<Post> { p }, me, ct)).Single();
    }

    /// <summary>The author edits a post a moderator sent back; it goes into the queue again.</summary>
    public async Task<PostDto> EditAsync(Guid id, EditPostRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var p = await db.Posts.FirstOrDefaultAsync(x => x.Id == id && x.AuthorId == me, ct) ?? throw AppException.NotFound("Post");
        if (p.Status is not (PostStatus.ChangesRequested or PostStatus.Pending or PostStatus.Rejected))
            throw AppException.Conflict("post.locked", "Published posts cannot be edited. Delete it and post again.");
        p.Body = await CheckBodyAsync(req.Body, ct);
        p.Kind = req.Kind; p.Status = PostStatus.Pending; p.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return (await MapAsync(new List<Post> { p }, me, ct)).Single();
    }

    private async Task<string> CheckBodyAsync(string? raw, CancellationToken ct)
    {
        var body = raw?.Trim() ?? "";
        if (body.Length < 3) throw AppException.Validation("post.empty", "Write a little more.");
        if (body.Length > await settings.GetIntAsync("community.max_post_length", ct)) throw AppException.Validation("post.too_long", "That post is too long.");
        privacy.Check(body);
        return body;
    }

    /// <summary>Kept for older clients: toggles a "like".</summary>
    public async Task<int> CheerAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var existing = await db.PostCheers.AsNoTracking().FirstOrDefaultAsync(c => c.PostId == id && c.UserId == me, ct);
        return (await ReactAsync(id, new ReactRequest(existing is null ? "like" : ""), ct)).Cheers;
    }

    /// <summary>One reaction per person; the same reaction again (or an empty one) removes it.</summary>
    public async Task<PostDto> ReactAsync(Guid id, ReactRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var p = await RequireReadableAsync(me, id, ct, tracked: true);
        if (p.Status != PostStatus.Approved) throw AppException.NotFound("Post");
        var reaction = (req.Reaction ?? "").Trim().ToLowerInvariant();
        if (reaction.Length > 0 && !Reactions.Contains(reaction)) throw AppException.Validation("post.reaction", "Unknown reaction.");
        var existing = await db.PostCheers.FirstOrDefaultAsync(c => c.PostId == id && c.UserId == me, ct);
        if (existing is not null && (reaction.Length == 0 || existing.Reaction == reaction)) { db.PostCheers.Remove(existing); p.Cheers = Math.Max(0, p.Cheers - 1); }
        else if (existing is not null) existing.Reaction = reaction;
        else if (reaction.Length > 0) { db.PostCheers.Add(new PostCheer { PostId = id, UserId = me, Reaction = reaction }); p.Cheers++; }
        await db.SaveChangesAsync(ct);
        return (await MapAsync(new List<Post> { p }, me, ct)).Single();
    }

    public async Task<List<CommentDto>> CommentsAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await RequireReadableAsync(me, id, ct);
        var mod = await access.HasPermissionAsync(me, Permissions.CommunityModerate, ct);
        return await db.PostComments.AsNoTracking().Where(c => c.PostId == id && (!c.Hidden || mod || c.AuthorId == me)).OrderBy(c => c.CreatedAt)
            .Join(db.Users, c => c.AuthorId, u => u.Id, (c, u) => new CommentDto(c.Id, c.AuthorId, u.FullName, c.Body, c.CreatedAt, c.AuthorId == me, c.Hidden))
            .ToListAsync(ct);
    }

    /// <summary>Comments appear at once on approved posts but pass the same customer-data check; reports hide them for review.</summary>
    public async Task<CommentDto> CommentAsync(Guid id, NewCommentRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var p = await RequireReadableAsync(me, id, ct, tracked: true);
        if (p.Status != PostStatus.Approved) throw AppException.Conflict("post.not_live", "Comments open once the post is approved.");
        var body = req.Body?.Trim() ?? "";
        if (body.Length is < 1 or > 1000) throw AppException.Validation("comment.length", "Comments are 1 to 1000 characters.");
        privacy.Check(body);
        var c = new PostComment { PostId = id, AuthorId = me, Body = body, CreatedAt = clock.UtcNow };
        db.PostComments.Add(c);
        p.Comments++;
        if (p.AuthorId != me) notifications.Notify(p.AuthorId, "community", "New comment on your post", body.Length > 80 ? body[..80] + "…" : body, $"/community/{p.Id}");
        await db.SaveChangesAsync(ct);
        var name = await db.Users.Where(u => u.Id == me).Select(u => u.FullName).FirstAsync(ct);
        return new CommentDto(c.Id, me, name, c.Body, c.CreatedAt, true, false);
    }

    public async Task DeleteCommentAsync(Guid commentId, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var c = await db.PostComments.FirstOrDefaultAsync(x => x.Id == commentId, ct) ?? throw AppException.NotFound("Comment");
        if (c.AuthorId != me)
        {
            var p = await db.Posts.AsNoTracking().FirstAsync(x => x.Id == c.PostId, ct);
            await access.RequireCohortAsync(me, Permissions.CommunityModerate, p.CohortId, ct);
            audit.Record("comment.removed", "comment", c.Id);
        }
        db.PostComments.Remove(c);
        await db.Posts.Where(x => x.Id == c.PostId).ExecuteUpdateAsync(s => s.SetProperty(x => x.Comments, x => x.Comments > 0 ? x.Comments - 1 : 0), ct);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Anyone who can see a post or comment can report it. At the threshold it is hidden until a moderator decides.</summary>
    public async Task ReportAsync(Guid? postId, Guid? commentId, ReportRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        if (string.IsNullOrWhiteSpace(req.Reason)) throw AppException.Validation("report.reason", "Say what is wrong.");
        var threshold = await settings.GetIntAsync("community.report_threshold", ct);
        if (commentId is { } cid)
        {
            var c = await db.PostComments.FirstOrDefaultAsync(x => x.Id == cid, ct) ?? throw AppException.NotFound("Comment");
            await RequireReadableAsync(me, c.PostId, ct);
            if (await db.ContentReports.AnyAsync(r => r.CommentId == cid && r.ReporterId == me, ct)) return;
            db.ContentReports.Add(new ContentReport { ReporterId = me, PostId = c.PostId, CommentId = cid, Reason = req.Reason.Trim(), At = clock.UtcNow });
            if (++c.Reports >= threshold) c.Hidden = true;
        }
        else if (postId is { } pid)
        {
            var p = await RequireReadableAsync(me, pid, ct, tracked: true);
            if (await db.ContentReports.AnyAsync(r => r.PostId == pid && r.CommentId == null && r.ReporterId == me, ct)) return;
            db.ContentReports.Add(new ContentReport { ReporterId = me, PostId = pid, Reason = req.Reason.Trim(), At = clock.UtcNow });
            if (++p.Reports >= threshold && p.Status == PostStatus.Approved) p.Status = PostStatus.Hidden;
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteOwnAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var p = await db.Posts.FirstOrDefaultAsync(x => x.Id == id && x.AuthorId == me, ct) ?? throw AppException.NotFound("Post");
        db.Posts.Remove(p);
        await db.PostCheers.Where(c => c.PostId == id).ExecuteDeleteAsync(ct);
        await db.PostComments.Where(c => c.PostId == id).ExecuteDeleteAsync(ct);
        await db.SaveChangesAsync(ct);
    }

    public async Task<List<PostDto>> QueueAsync(PostStatus? status, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.CommunityModerate, ct);
        var cohorts = await access.VisibleCohortIdsAsync(me, Permissions.CommunityModerate, ct);
        var rows = await db.Posts.AsNoTracking().Where(p => p.Status == (status ?? PostStatus.Pending) && (cohorts == null || cohorts.Contains(p.CohortId)))
            .OrderBy(p => p.CreatedAt).Take(200).ToListAsync(ct);
        return await MapAsync(rows, me, ct);
    }

    public async Task<PostDto> ModerateAsync(Guid id, ModerateRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var p = await db.Posts.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Post");
        await access.RequireCohortAsync(me, Permissions.CommunityModerate, p.CohortId, ct);
        if (!req.Approve && string.IsNullOrWhiteSpace(req.Note)) throw AppException.Validation("reason.required", "Tell the agent why, so they can repost.");
        if (req.Approve) privacy.Check(p.Body);
        p.Status = req.Approve ? PostStatus.Approved : req.RequestChanges ? PostStatus.ChangesRequested : PostStatus.Rejected;
        p.ModeratedBy = me; p.ModeratedAt = clock.UtcNow; p.ModerationNote = req.Note?.Trim();
        var (title, text) = p.Status switch
        {
            PostStatus.Approved => ("Your post is live", "Your cohort can see it now."),
            PostStatus.ChangesRequested => ("Please edit your post", req.Note!.Trim()),
            _ => ("Your post was not approved", req.Note!.Trim()),
        };
        notifications.Notify(p.AuthorId, "community", title, text, "/community");
        audit.Record("post." + p.Status.ToString().ToLowerInvariant(), "post", p.Id, req.Note);
        await db.SaveChangesAsync(ct);
        return (await MapAsync(new List<Post> { p }, me, ct)).Single();
    }

    public async Task<PostDto> FeatureAsync(Guid id, FeatureRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var p = await db.Posts.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Post");
        await access.RequireCohortAsync(me, Permissions.CommunityModerate, p.CohortId, ct);
        if (p.Status != PostStatus.Approved) throw AppException.Conflict("post.not_live", "Only approved posts can be featured.");
        p.IsFeatured = req.Featured;
        audit.Record(req.Featured ? "post.featured" : "post.unfeatured", "post", p.Id);
        await db.SaveChangesAsync(ct);
        return (await MapAsync(new List<Post> { p }, me, ct)).Single();
    }

    /// <summary>Archive (hide) a live post without deleting it.</summary>
    public async Task<PostDto> ArchiveAsync(Guid id, ModerateRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var p = await db.Posts.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Post");
        await access.RequireCohortAsync(me, Permissions.CommunityModerate, p.CohortId, ct);
        p.Status = PostStatus.Hidden; p.IsFeatured = false; p.ModeratedBy = me; p.ModeratedAt = clock.UtcNow; p.ModerationNote = req.Note?.Trim();
        audit.Record("post.archived", "post", p.Id, req.Note);
        await db.SaveChangesAsync(ct);
        return (await MapAsync(new List<Post> { p }, me, ct)).Single();
    }

    public async Task<List<ReportDto>> ReportsAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.CommunityModerate, ct);
        var cohorts = await access.VisibleCohortIdsAsync(me, Permissions.CommunityModerate, ct);
        var rows = await db.ContentReports.AsNoTracking().Where(r => r.ResolvedAt == null)
            .Join(db.Posts, r => r.PostId, p => p.Id, (r, p) => new { r, p })
            .Where(x => cohorts == null || cohorts.Contains(x.p.CohortId))
            .Join(db.Users, x => x.r.ReporterId, u => u.Id, (x, u) => new { x.r, x.p, u.FullName })
            .OrderBy(x => x.r.At).Take(200).ToListAsync(ct);
        var commentIds = rows.Where(x => x.r.CommentId != null).Select(x => x.r.CommentId!.Value).ToList();
        var comments = await db.PostComments.Where(c => commentIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Body, ct);
        return rows.Select(x =>
        {
            var text = x.r.CommentId is { } c ? comments.GetValueOrDefault(c, "") : x.p.Body;
            return new ReportDto(x.r.Id, x.r.PostId, x.r.CommentId, text.Length > 160 ? text[..160] + "…" : text, x.r.Reason, x.FullName, x.r.At);
        }).ToList();
    }

    /// <summary>Remove the reported item, or dismiss the reports and restore it.</summary>
    public async Task ResolveReportAsync(Guid reportId, ResolveReportRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var r = await db.ContentReports.FirstOrDefaultAsync(x => x.Id == reportId, ct) ?? throw AppException.NotFound("Report");
        var p = await db.Posts.FirstAsync(x => x.Id == r.PostId, ct);
        await access.RequireCohortAsync(me, Permissions.CommunityModerate, p.CohortId, ct);
        var related = await db.ContentReports.Where(x => x.ResolvedAt == null && x.PostId == r.PostId && x.CommentId == r.CommentId).ToListAsync(ct);
        foreach (var x in related) { x.ResolvedAt = clock.UtcNow; x.ResolvedBy = me; x.Resolution = req.Remove ? "removed" : "dismissed"; }
        if (r.CommentId is { } cid)
        {
            var c = await db.PostComments.FirstOrDefaultAsync(x => x.Id == cid, ct);
            if (c is not null) { c.Hidden = req.Remove; if (!req.Remove) c.Reports = 0; }
        }
        else
        {
            p.Status = req.Remove ? PostStatus.Hidden : PostStatus.Approved;
            if (!req.Remove) p.Reports = 0;
            p.ModerationNote = req.Note?.Trim();
        }
        audit.Record(req.Remove ? "report.upheld" : "report.dismissed", r.CommentId is null ? "post" : "comment", r.CommentId ?? r.PostId, req.Note);
        await db.SaveChangesAsync(ct);
    }

    private async Task<List<PostDto>> MapAsync(List<Post> rows, Guid me, CancellationToken ct)
    {
        var authors = rows.Select(r => r.AuthorId).Distinct().ToList();
        var people = await db.Users.Where(u => authors.Contains(u.Id)).Select(u => new { u.Id, u.FullName, City = u.AgentProfile != null ? u.AgentProfile.City : null }).ToDictionaryAsync(x => x.Id, ct);
        var ids = rows.Select(r => r.Id).ToList();
        var reactions = await db.PostCheers.Where(c => ids.Contains(c.PostId)).ToListAsync(ct);
        var mod = await access.HasPermissionAsync(me, Permissions.CommunityModerate, ct);
        return rows.Select(p =>
        {
            var mine = reactions.FirstOrDefault(r => r.PostId == p.Id && r.UserId == me);
            var counts = reactions.Where(r => r.PostId == p.Id).GroupBy(r => r.Reaction).ToDictionary(g => g.Key, g => g.Count());
            return new PostDto(p.Id, p.AuthorId, people.GetValueOrDefault(p.AuthorId)?.FullName ?? "", people.GetValueOrDefault(p.AuthorId)?.City, p.Kind, p.Body,
                p.Status, p.CreatedAt, p.Cheers, mine is not null, p.AuthorId == me, p.AuthorId == me || mod ? p.ModerationNote : null, mine?.Reaction, counts, p.Comments,
                p.IsFeatured, p.GroupId, p.Locale, p.FileId, mod ? p.Reports : 0);
        }).ToList();
    }
}

// ---------- Content library and coach ----------

public record ContentDto(Guid Id, string Title, ContentKind Kind, string? Url, string Body, List<string> Tags, string Locale, bool IsPublished, bool CoachApproved,
    DateTimeOffset UpdatedAt, string Category = "training_document", int Version = 1, ContentStatus Status = ContentStatus.Draft, string? Owner = null,
    string? SourceReference = null, Guid? FileId = null, List<Guid>? CohortIds = null, List<Guid>? GroupIds = null, DateTimeOffset? PublishAt = null,
    DateTimeOffset? ExpiresAt = null, string? UploadedByName = null, string? ApprovedByName = null, DateTimeOffset? ApprovedAt = null, int Downloads = 0,
    int Shares = 0, string? WithdrawnReason = null);
/// <summary>IsPublished asks for publication: allowed at once for ordinary material, but product material needs a second approver.</summary>
public record SaveContentRequest(string Title, ContentKind Kind, string? Url, string? Body, List<string>? Tags, string? Locale, bool IsPublished, bool CoachApproved,
    string? Category = null, string? Owner = null, string? SourceReference = null, Guid? FileId = null, List<Guid>? CohortIds = null, List<Guid>? GroupIds = null,
    DateTimeOffset? PublishAt = null, DateTimeOffset? ExpiresAt = null);
public record WithdrawRequest(string Reason);
public record ContentUse(string Kind);
public record ContentUseResult(int Downloads, int Shares, Sureshot.Application.Files.FileLink? File);
public record CoachSource(string Kind, Guid Id, string Title);
public record CoachAnswer(bool Found, string Answer, List<CoachSource> Sources, List<string> Suggestions, string Engine = "retrieval");
public record AskCoachRequest(string Question);

/// <summary>Content distribution centre (prompt 16, blueprint 9.5, AD25): metadata, approval, audience, schedule, expiry and usage tracking.</summary>
public class ContentService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit, Sureshot.Application.Files.FileService files)
{
    public async Task<List<ContentDto>> ListAsync(string? search, string? tag, bool admin, CancellationToken ct = default) =>
        await ListAsync(search, tag, null, null, admin, ct);

    public async Task<List<ContentDto>> ListAsync(string? search, string? tag, string? category, string? locale, bool admin, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        if (admin) await access.RequirePermissionAsync(me, Permissions.ContentManage, ct);
        else await RefreshAsync(ct);
        var q = db.ContentItems.AsNoTracking().Where(c => admin || c.IsPublished);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLower();
            q = q.Where(c => c.Title.ToLower().Contains(s) || c.Body.ToLower().Contains(s));
        }
        if (!string.IsNullOrWhiteSpace(category)) q = q.Where(c => c.Category == category);
        if (!string.IsNullOrWhiteSpace(locale)) q = q.Where(c => c.Locale == locale);
        var rows = await q.OrderByDescending(c => c.UpdatedAt).Take(300).ToListAsync(ct);
        if (!string.IsNullOrWhiteSpace(tag)) rows = rows.Where(c => c.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase)).ToList();
        if (!admin)
        {
            var cohorts = await db.Enrolments.Where(e => e.UserId == me && e.Status == EnrolmentStatus.Active).Select(e => e.CohortId).ToListAsync(ct);
            var groups = await db.GroupMembers.Where(m => m.UserId == me).Select(m => m.GroupId).ToListAsync(ct);
            rows = rows.Where(c => (c.CohortIds.Count == 0 || c.CohortIds.Any(cohorts.Contains)) && (c.GroupIds.Count == 0 || c.GroupIds.Any(groups.Contains))).ToList();
        }
        return await MapAsync(rows, ct);
    }

    public async Task<ContentDto> SaveAsync(Guid? id, SaveContentRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.ContentManage, ct);
        if (string.IsNullOrWhiteSpace(req.Title)) throw AppException.Validation("content.title", "Add a title.");
        if (!Links.IsSafe(req.Url)) throw AppException.Validation("content.url", "Links must start with https://");
        if (string.IsNullOrWhiteSpace(req.Url) && string.IsNullOrWhiteSpace(req.Body) && req.FileId is null) throw AppException.Validation("content.empty", "Add a file, a link or some text.");
        var category = req.Category ?? "training_document";
        if (!ContentCategories.All.Contains(category)) throw AppException.Validation("content.category", "Unknown content category.");
        if (req.ExpiresAt is { } exp && exp <= (req.PublishAt ?? clock.UtcNow)) throw AppException.Validation("content.expiry", "The expiry date must be after publication.");
        var isProduct = ContentCategories.Product.Contains(category);
        if (isProduct && string.IsNullOrWhiteSpace(req.SourceReference))
            throw AppException.Validation("content.source", "Product material needs a source reference (circular, brochure or effective date).");
        if (req.FileId is { } fid && !await db.StoredFiles.AnyAsync(f => f.Id == fid && f.Purpose == "content" && f.DeletedAt == null, ct))
            throw AppException.Validation("content.file", "Upload the file for content first.");
        ContentItem c;
        if (id is { } cid)
        {
            c = await db.ContentItems.FirstOrDefaultAsync(x => x.Id == cid, ct) ?? throw AppException.NotFound("Content");
            // A substantive change to approved material is a new version and needs approval again.
            if (c.Status == ContentStatus.Approved && (c.Body != (req.Body?.Trim() ?? "") || c.Url != req.Url?.Trim() || c.FileId != req.FileId || c.Title != req.Title.Trim()))
            {
                c.Version++; c.Status = ContentStatus.Draft; c.ApprovedBy = null; c.ApprovedAt = null;
            }
        }
        else { c = new ContentItem { CreatedAt = clock.UtcNow, UploadedBy = me }; db.ContentItems.Add(c); }
        c.Title = req.Title.Trim(); c.Kind = req.Kind; c.Url = req.Url?.Trim(); c.Body = req.Body?.Trim() ?? "";
        c.Tags = (req.Tags ?? new()).Select(t => t.Trim()).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        c.Locale = req.Locale ?? "en"; c.Category = category; c.Owner = req.Owner?.Trim(); c.SourceReference = req.SourceReference?.Trim(); c.FileId = req.FileId;
        c.CohortIds = req.CohortIds ?? new(); c.GroupIds = req.GroupIds ?? new(); c.PublishAt = req.PublishAt; c.ExpiresAt = req.ExpiresAt;
        c.CoachApproved = req.CoachApproved; c.UpdatedAt = clock.UtcNow;
        if (!req.IsPublished && c.Status == ContentStatus.Approved) { c.Status = ContentStatus.Withdrawn; c.WithdrawnReason = "unpublished by an editor"; }
        if (req.IsPublished && c.Status != ContentStatus.Approved)
        {
            if (isProduct) c.Status = ContentStatus.PendingApproval;
            else { c.Status = ContentStatus.Approved; c.ApprovedBy = me; c.ApprovedAt = clock.UtcNow; c.WithdrawnReason = null; }
        }
        Live(c, clock.UtcNow);
        audit.Record(id is null ? "content.created" : "content.updated", "content", c.Id, after: new { c.Title, c.Status, c.Version, c.IsPublished, c.CoachApproved });
        await db.SaveChangesAsync(ct);
        return (await MapAsync(new() { c }, ct)).Single();
    }

    /// <summary>Second-person approval for product material; anyone with content rights may approve other material.</summary>
    public async Task<ContentDto> ApproveAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.ContentManage, ct);
        var c = await db.ContentItems.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Content");
        if (ContentCategories.Product.Contains(c.Category) && c.UploadedBy == me)
            throw AppException.Forbidden("Product material must be approved by someone other than the uploader.");
        c.Status = ContentStatus.Approved; c.ApprovedBy = me; c.ApprovedAt = clock.UtcNow; c.WithdrawnReason = null; c.UpdatedAt = clock.UtcNow;
        Live(c, clock.UtcNow);
        audit.Record("content.approved", "content", c.Id, after: new { c.Version });
        await db.SaveChangesAsync(ct);
        return (await MapAsync(new() { c }, ct)).Single();
    }

    public async Task<ContentDto> WithdrawAsync(Guid id, WithdrawRequest req, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.ContentManage, ct);
        if (string.IsNullOrWhiteSpace(req.Reason)) throw AppException.Validation("content.reason", "Say why it is withdrawn.");
        var c = await db.ContentItems.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Content");
        c.Status = ContentStatus.Withdrawn; c.WithdrawnReason = req.Reason.Trim(); c.IsPublished = false; c.UpdatedAt = clock.UtcNow;
        audit.Record("content.withdrawn", "content", c.Id, reason: req.Reason);
        await db.SaveChangesAsync(ct);
        return (await MapAsync(new() { c }, ct)).Single();
    }

    private static void Live(ContentItem c, DateTimeOffset now)
    {
        if (c.Status == ContentStatus.Approved && c.ExpiresAt is { } e && e <= now) { c.Status = ContentStatus.Expired; c.WithdrawnReason = "expired"; }
        c.IsPublished = c.Status == ContentStatus.Approved && (c.PublishAt is null || c.PublishAt <= now);
    }

    /// <summary>Publishes scheduled items whose time has come and withdraws expired ones. Runs in the background and before agent lists.</summary>
    public async Task<int> RefreshAsync(CancellationToken ct = default)
    {
        var now = clock.UtcNow;
        var expired = await db.ContentItems.Where(c => c.Status == ContentStatus.Approved && c.ExpiresAt != null && c.ExpiresAt <= now)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, ContentStatus.Expired).SetProperty(c => c.IsPublished, false)
                .SetProperty(c => c.WithdrawnReason, "expired").SetProperty(c => c.UpdatedAt, now), ct);
        var published = await db.ContentItems.Where(c => c.Status == ContentStatus.Approved && !c.IsPublished && (c.PublishAt == null || c.PublishAt <= now))
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.IsPublished, true), ct);
        return expired + published;
    }

    /// <summary>Records a view, download or share by an agent; a download returns a short-lived file link.</summary>
    public async Task<ContentUseResult> UseAsync(Guid id, ContentUse req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var kind = req.Kind is "download" or "share" or "view" ? req.Kind : throw AppException.Validation("content.use", "Use is view, download or share.");
        var visible = await ListAsync(null, null, null, null, false, ct);
        if (visible.All(v => v.Id != id)) throw AppException.NotFound("Content");
        db.ContentEvents.Add(new ContentEvent { ContentId = id, UserId = me, Kind = kind, At = clock.UtcNow });
        if (kind == "download") await db.ContentItems.Where(c => c.Id == id).ExecuteUpdateAsync(s => s.SetProperty(c => c.Downloads, c => c.Downloads + 1), ct);
        if (kind == "share") await db.ContentItems.Where(c => c.Id == id).ExecuteUpdateAsync(s => s.SetProperty(c => c.Shares, c => c.Shares + 1), ct);
        await db.SaveChangesAsync(ct);
        var item = await db.ContentItems.AsNoTracking().FirstAsync(c => c.Id == id, ct);
        var link = kind == "download" && item.FileId is { } fid ? await files.LinkAsync(fid, ct) : null;
        return new ContentUseResult(item.Downloads, item.Shares, link);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.ContentManage, ct);
        var c = await db.ContentItems.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Content");
        db.ContentItems.Remove(c);
        audit.Record("content.deleted", "content", id, before: new { c.Title });
        await db.SaveChangesAsync(ct);
    }

    private async Task<List<ContentDto>> MapAsync(List<ContentItem> rows, CancellationToken ct)
    {
        var people = rows.SelectMany(c => new[] { c.UploadedBy, c.ApprovedBy }).Where(x => x != null).Select(x => x!.Value).Distinct().ToList();
        var names = await db.Users.Where(u => people.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        return rows.Select(c => new ContentDto(c.Id, c.Title, c.Kind, c.Url, c.Body, c.Tags, c.Locale, c.IsPublished, c.CoachApproved, c.UpdatedAt, c.Category, c.Version,
            c.Status, c.Owner, c.SourceReference, c.FileId, c.CohortIds, c.GroupIds, c.PublishAt, c.ExpiresAt,
            c.UploadedBy is { } u ? names.GetValueOrDefault(u) : null, c.ApprovedBy is { } a ? names.GetValueOrDefault(a) : null, c.ApprovedAt, c.Downloads, c.Shares,
            c.WithdrawnReason)).ToList();
    }
}

/// <summary>
/// Coach that answers only from approved material: coach-approved library items and published lessons.
/// It never invents an answer; when nothing matches it offers to send the question to a mentor.
/// A language model can later rephrase the retrieved passages, behind the same "approved sources only" rule.
/// </summary>
public class CoachService(IAppDbContext db, ICurrentUser current, Sureshot.Application.Ai.ILanguageModel model)
{
    private static readonly HashSet<string> Stop = new(StringComparer.OrdinalIgnoreCase)
    { "the", "a", "an", "to", "of", "and", "or", "is", "are", "how", "what", "do", "i", "my", "for", "in", "on", "can", "with", "when", "why", "should", "about", "me", "it", "be" };

    public static List<string> Terms(string text) =>
        Regex.Split(text.ToLowerInvariant(), @"[^\p{L}\p{N}]+").Where(t => t.Length > 2 && !Stop.Contains(t)).Distinct().ToList();

    public async Task<CoachAnswer> AskAsync(string question, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var terms = Terms(question ?? "");
        if (terms.Count == 0) return new CoachAnswer(false, "Ask a full question, for example: how do I handle \"I'll think about it\"?", new(), new());

        var content = await db.ContentItems.AsNoTracking().Where(c => c.IsPublished && c.CoachApproved).ToListAsync(ct);
        var lessons = await db.Lessons.AsNoTracking().Where(l => l.Kind != Domain.Learning.LessonKind.Quiz && db.Courses.Any(c => c.Id == l.CourseId && c.IsPublished)).ToListAsync(ct);
        var candidates = content.Select(c => (Kind: "content", c.Id, c.Title, Text: c.Body, Tags: c.Tags))
            .Concat(lessons.Select(l => (Kind: "lesson", l.Id, l.Title, Text: l.Body, Tags: new List<string>())))
            .Select(x => (x, Score: terms.Sum(t => (x.Title.Contains(t, StringComparison.OrdinalIgnoreCase) ? 3 : 0) +
                                              (x.Tags.Any(g => g.Equals(t, StringComparison.OrdinalIgnoreCase)) ? 3 : 0) +
                                              Regex.Matches(x.Text, Regex.Escape(t), RegexOptions.IgnoreCase).Count)))
            .Where(r => r.Score > 0).OrderByDescending(r => r.Score).Take(3).ToList();

        var dev = await db.SkillProfiles.AsNoTracking().Where(p => p.UserId == me).OrderByDescending(p => p.GeneratedAt).Select(p => p.Recommendations).FirstOrDefaultAsync(ct) ?? new();
        if (candidates.Count == 0)
            return new CoachAnswer(false, "I don't have approved material on that yet. Send it to your mentor and they will answer.", new(), dev.Take(2).ToList());

        var best = candidates[0].x;
        var sources = candidates.Select(c => new CoachSource(c.x.Kind, c.x.Id, c.x.Title)).ToList();
        if (model.IsConfigured)
        {
            // Retrieval-augmented answer: the model sees only the approved passages and must cite them; anything else goes to a mentor.
            var locale = await db.Users.Where(u => u.Id == me).Select(u => u.Locale).FirstAsync(ct);
            var passages = string.Join("\n\n", candidates.Select((c, i) => $"[{i + 1}] {c.x.Title}\n{(c.x.Text.Length > 4000 ? c.x.Text[..4000] : c.x.Text)}"));
            var system = $"""
                You are the SURESHOT MDRT coach for life insurance agents in India. Answer only from the numbered approved passages below and cite them like [1].
                If the passages do not answer the question, say so in one sentence and suggest asking a mentor. Never invent policy benefits, premiums,
                product terms, regulatory rules or MDRT criteria, and never encourage misrepresentation or pressure selling.
                Reply in {Sureshot.Application.Learning.RolePlayService.LanguageNames.GetValueOrDefault(locale, "English")}, in under 150 words.

                {passages}
                """;
            var text = await model.CompleteAsync(system, new[] { new Sureshot.Application.Ai.LmTurn("user", question!.Trim()) }, 1000, ct);
            if (text is not null) return new CoachAnswer(true, text, sources, dev.Take(2).ToList(), model.Engine);
        }
        return new CoachAnswer(true, Excerpt(best.Text, terms), sources, dev.Take(2).ToList());
    }

    /// <summary>The paragraph that mentions the most search terms, trimmed to a readable length.</summary>
    public static string Excerpt(string text, List<string> terms)
    {
        var paragraphs = text.Split(new[] { "\n\n", "\r\n\r\n" }, StringSplitOptions.RemoveEmptyEntries);
        var best = paragraphs.OrderByDescending(p => terms.Count(t => p.Contains(t, StringComparison.OrdinalIgnoreCase))).FirstOrDefault() ?? text;
        best = best.Trim();
        return best.Length <= 600 ? best : best[..600].TrimEnd() + "…";
    }
}
