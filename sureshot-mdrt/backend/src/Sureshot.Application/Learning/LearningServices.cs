using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Application.Programme;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Learning;

namespace Sureshot.Application.Learning;

// ---------- Academy ----------

public record CourseCard(Guid Id, string Title, string Description, string? Dimension, int Lessons, int Completed, bool Recommended, bool IsPublished);
public record LessonSummary(Guid Id, int Order, string Title, LessonKind Kind, int Minutes, bool Completed, int? Score);
public record CourseDetail(CourseCard Course, List<LessonSummary> Lessons);
public record QuizItemView(string Question, List<string> Options);
public record LessonView(Guid Id, Guid CourseId, string Title, LessonKind Kind, string Body, string? VideoUrl, int Minutes, List<QuizItemView> Quiz, int PassMark,
    bool Completed, int? Score, Guid? NextLessonId);
public record LessonResult(bool Passed, int Score, Guid? NextLessonId, List<int>? CorrectIndexes);
public record SaveCourseRequest(string Title, Dictionary<string, string>? TitleI18n, string? Description, string? Dimension, int SortOrder, bool IsPublished);
public record SaveLessonRequest(int Order, string Title, LessonKind Kind, string? Body, string? VideoUrl, int Minutes, List<QuizItem>? Quiz, int? PassMark);
public record AdminLesson(Guid Id, int Order, string Title, LessonKind Kind, string Body, string? VideoUrl, int Minutes, List<QuizItem> Quiz, int PassMark, int Completions);

public class AcademyService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit)
{
    public async Task<List<CourseCard>> ListForMeAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var locale = await db.Users.Where(u => u.Id == me).Select(u => u.Locale).FirstAsync(ct);
        var dev = await db.SkillProfiles.AsNoTracking().Where(p => p.UserId == me).OrderByDescending(p => p.GeneratedAt).Select(p => p.DevelopmentAreas).FirstOrDefaultAsync(ct) ?? new();
        var courses = await db.Courses.AsNoTracking().Include(c => c.Lessons).Where(c => c.IsPublished).OrderBy(c => c.SortOrder).ToListAsync(ct);
        var done = await db.LessonProgress.Where(p => p.UserId == me).Select(p => p.LessonId).ToListAsync(ct);
        return courses.Select(c => new CourseCard(c.Id, Title(c, locale), c.Description, c.Dimension, c.Lessons.Count, c.Lessons.Count(l => done.Contains(l.Id)),
                c.Dimension is not null && dev.Contains(c.Dimension), true))
            .OrderByDescending(c => c.Recommended && c.Completed < c.Lessons).ThenBy(c => c.Completed == c.Lessons).ToList();
    }

    public async Task<CourseDetail> CourseAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var c = await db.Courses.AsNoTracking().Include(x => x.Lessons).FirstOrDefaultAsync(x => x.Id == id && x.IsPublished, ct) ?? throw AppException.NotFound("Course");
        var progress = await db.LessonProgress.AsNoTracking().Where(p => p.UserId == me).ToDictionaryAsync(p => p.LessonId, ct);
        var locale = await db.Users.Where(u => u.Id == me).Select(u => u.Locale).FirstAsync(ct);
        var lessons = c.Lessons.OrderBy(l => l.Order).Select(l => new LessonSummary(l.Id, l.Order, l.Title, l.Kind, l.Minutes, progress.ContainsKey(l.Id), progress.GetValueOrDefault(l.Id)?.Score)).ToList();
        return new CourseDetail(new CourseCard(c.Id, Title(c, locale), c.Description, c.Dimension, lessons.Count, lessons.Count(l => l.Completed), false, true), lessons);
    }

    public async Task<LessonView> LessonAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var l = await db.Lessons.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Lesson");
        if (!await db.Courses.AnyAsync(c => c.Id == l.CourseId && c.IsPublished, ct)) throw AppException.NotFound("Lesson");
        var p = await db.LessonProgress.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == me && x.LessonId == id, ct);
        return new LessonView(l.Id, l.CourseId, l.Title, l.Kind, l.Body, l.VideoUrl, l.Minutes, l.Quiz.Select(q => new QuizItemView(q.Question, q.Options)).ToList(),
            l.PassMark, p is not null, p?.Score, await NextAsync(l, ct));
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
        return rows.Select(c => new CourseCard(c.Id, c.Title, c.Description, c.Dimension, c.Lessons.Count, c.Lessons.Sum(l => completions.GetValueOrDefault(l.Id)), false, c.IsPublished)).ToList();
    }

    public async Task<List<AdminLesson>> AdminLessonsAsync(Guid courseId, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.AcademyManage, ct);
        var lessons = await db.Lessons.AsNoTracking().Where(l => l.CourseId == courseId).OrderBy(l => l.Order).ToListAsync(ct);
        var ids = lessons.Select(l => l.Id).ToList();
        var completions = await db.LessonProgress.Where(p => ids.Contains(p.LessonId)).GroupBy(p => p.LessonId).Select(g => new { g.Key, n = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.n, ct);
        return lessons.Select(l => new AdminLesson(l.Id, l.Order, l.Title, l.Kind, l.Body, l.VideoUrl, l.Minutes, l.Quiz, l.PassMark, completions.GetValueOrDefault(l.Id))).ToList();
    }

    public async Task<Guid> SaveCourseAsync(Guid? id, SaveCourseRequest req, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.AcademyManage, ct);
        if (string.IsNullOrWhiteSpace(req.Title)) throw AppException.Validation("course.title", "Add a title.");
        Course c;
        if (id is { } cid) c = await db.Courses.FirstOrDefaultAsync(x => x.Id == cid, ct) ?? throw AppException.NotFound("Course");
        else { c = new Course { CreatedAt = clock.UtcNow }; db.Courses.Add(c); }
        c.Title = req.Title.Trim(); c.TitleI18n = req.TitleI18n ?? new(); c.Description = req.Description?.Trim() ?? "";
        c.Dimension = string.IsNullOrWhiteSpace(req.Dimension) ? null : req.Dimension.Trim(); c.SortOrder = req.SortOrder; c.IsPublished = req.IsPublished;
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
        l.Minutes = Math.Clamp(req.Minutes, 1, 240); l.Quiz = quiz; l.PassMark = Math.Clamp(req.PassMark ?? 60, 0, 100);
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

public record QueryMessageDto(Guid Id, Guid AuthorId, string AuthorName, bool FromAgent, string Body, DateTimeOffset At);
public record QueryDto(Guid Id, Guid AgentId, string AgentName, string Category, string Subject, QueryStatus Status, Guid? AssignedTo, string? AssignedName,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, List<QueryMessageDto> Messages);
public record NewQueryRequest(string Category, string Subject, string Body);
public record ReplyRequest(string Body, bool Close = false);
public record SlotDto(Guid Id, Guid MentorId, string MentorName, DateTimeOffset StartsAt, int Minutes, bool Booked, bool Mine, string? Topic, string? JoinUrl);
public record NewSlotsRequest(List<DateTimeOffset> Starts, int Minutes, string? JoinUrl);
public record BookRequest(string? Topic);

public class MentorService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit, NotificationService notifications)
{
    public async Task<QueryDto> AskAsync(NewQueryRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        if (string.IsNullOrWhiteSpace(req.Subject) || string.IsNullOrWhiteSpace(req.Body)) throw AppException.Validation("query.invalid", "Add a subject and your question.");
        var assigned = await db.AgentAssignments.Where(a => a.AgentUserId == me).Select(a => (Guid?)a.StaffUserId).FirstOrDefaultAsync(ct);
        var now = clock.UtcNow;
        var q = new MentorQuery { AgentId = me, Category = req.Category.Trim(), Subject = req.Subject.Trim(), AssignedTo = assigned, CreatedAt = now, UpdatedAt = now };
        q.Messages.Add(new QueryMessage { QueryId = q.Id, AuthorId = me, Body = req.Body.Trim(), At = now });
        db.MentorQueries.Add(q);
        if (assigned is { } staff) notifications.Notify(staff, "query", "New question from an agent", q.Subject, $"/admin/queries?id={q.Id}");
        await db.SaveChangesAsync(ct);
        return await GetAsync(q.Id, ct);
    }

    public async Task<List<QueryDto>> MineAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var ids = await db.MentorQueries.Where(q => q.AgentId == me).OrderByDescending(q => q.UpdatedAt).Select(q => q.Id).ToListAsync(ct);
        return await LoadAsync(ids, ct);
    }

    public async Task<List<QueryDto>> InboxAsync(QueryStatus? status, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.MentorshipRespond, ct);
        var agents = await access.VisibleAgentsAsync(me, Permissions.MentorshipRespond, ct);
        var ids = await db.MentorQueries.Where(q => (status == null || q.Status == status) && agents.Any(a => a.Id == q.AgentId))
            .OrderBy(q => q.Status).ThenBy(q => q.UpdatedAt).Select(q => q.Id).Take(200).ToListAsync(ct);
        return await LoadAsync(ids, ct);
    }

    public async Task<QueryDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        await RequireAccessAsync(id, ct);
        return (await LoadAsync(new List<Guid> { id }, ct)).Single();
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
        if (q.Status == QueryStatus.Closed && !isAgent) throw AppException.Conflict("query.closed", "This question is closed.");
        if (!string.IsNullOrWhiteSpace(req.Body))
            db.QueryMessages.Add(new QueryMessage { QueryId = q.Id, AuthorId = me, Body = req.Body.Trim(), At = clock.UtcNow });
        q.Status = req.Close ? QueryStatus.Closed : isAgent ? QueryStatus.Open : QueryStatus.Answered;
        q.UpdatedAt = clock.UtcNow;
        if (!isAgent)
        {
            q.AssignedTo ??= me;
            notifications.Notify(q.AgentId, "query", "Your mentor replied", q.Subject, "/mentor");
        }
        else if (q.AssignedTo is { } staff) notifications.Notify(staff, "query", "Agent replied", q.Subject, $"/admin/queries?id={q.Id}");
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    private async Task<List<QueryDto>> LoadAsync(List<Guid> ids, CancellationToken ct)
    {
        var rows = await db.MentorQueries.AsNoTracking().Include(q => q.Messages).Where(q => ids.Contains(q.Id)).ToListAsync(ct);
        var people = rows.SelectMany(q => q.Messages.Select(m => m.AuthorId).Append(q.AgentId).Concat(q.AssignedTo is { } a ? new[] { a } : Array.Empty<Guid>())).Distinct().ToList();
        var names = await db.Users.Where(u => people.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        return ids.Select(id => rows.First(r => r.Id == id)).Select(q => new QueryDto(q.Id, q.AgentId, names.GetValueOrDefault(q.AgentId, ""), q.Category, q.Subject, q.Status,
            q.AssignedTo, q.AssignedTo is { } a ? names.GetValueOrDefault(a) : null, q.CreatedAt, q.UpdatedAt,
            q.Messages.OrderBy(m => m.At).Select(m => new QueryMessageDto(m.Id, m.AuthorId, names.GetValueOrDefault(m.AuthorId, ""), m.AuthorId == q.AgentId, m.Body, m.At)).ToList())).ToList();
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
        notifications.Notify(slot.MentorId, "slot", "Mentor call booked", $"{slot.StartsAt:dd MMM HH:mm} UTC" + (topic is null ? "" : $": {topic}"), "/admin/queries");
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
    int Cheers, bool CheeredByMe, bool Mine, string? ModerationNote);
public record NewPostRequest(PostKind Kind, string Body);
public record ModerateRequest(bool Approve, string? Note);

public class CommunityService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit,
    EnrolmentLookup enrolments, NotificationService notifications, SettingsService settings)
{
    private static readonly Regex PhoneOrEmail = new(@"(\+?\d[\d\s-]{8,}\d)|([\w.+-]+@[\w-]+\.[\w.]+)", RegexOptions.Compiled);

    public async Task<List<PostDto>> FeedAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var e = await enrolments.RequireActiveAsync(me, ct);
        var rows = await db.Posts.AsNoTracking().Where(p => p.CohortId == e.CohortId && (p.Status == PostStatus.Approved || p.AuthorId == me))
            .OrderByDescending(p => p.CreatedAt).Take(100).ToListAsync(ct);
        return await MapAsync(rows, me, ct);
    }

    public async Task<PostDto> CreateAsync(NewPostRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var e = await enrolments.RequireActiveAsync(me, ct);
        var body = req.Body?.Trim() ?? "";
        if (body.Length < 3) throw AppException.Validation("post.empty", "Write a little more.");
        if (body.Length > await settings.GetIntAsync("community.max_post_length", ct)) throw AppException.Validation("post.too_long", "That post is too long.");
        if (PhoneOrEmail.IsMatch(body)) throw AppException.Validation("post.personal_data", "Remove phone numbers and email addresses. Customer details must never be posted.");
        if (await db.Posts.CountAsync(p => p.AuthorId == me && p.Status == PostStatus.Pending, ct) >= 5)
            throw AppException.Conflict("post.queue_full", "You have 5 posts waiting for review. Please wait for them first.");
        var p = new Post { AuthorId = me, CohortId = e.CohortId, Kind = req.Kind, Body = body, CreatedAt = clock.UtcNow };
        db.Posts.Add(p);
        await db.SaveChangesAsync(ct);
        return (await MapAsync(new List<Post> { p }, me, ct)).Single();
    }

    public async Task<int> CheerAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var e = await enrolments.RequireActiveAsync(me, ct);
        var p = await db.Posts.FirstOrDefaultAsync(x => x.Id == id && x.CohortId == e.CohortId && x.Status == PostStatus.Approved, ct) ?? throw AppException.NotFound("Post");
        var existing = await db.PostCheers.FirstOrDefaultAsync(c => c.PostId == id && c.UserId == me, ct);
        if (existing is null) { db.PostCheers.Add(new PostCheer { PostId = id, UserId = me }); p.Cheers++; }
        else { db.PostCheers.Remove(existing); p.Cheers = Math.Max(0, p.Cheers - 1); }
        await db.SaveChangesAsync(ct);
        return p.Cheers;
    }

    public async Task DeleteOwnAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var p = await db.Posts.FirstOrDefaultAsync(x => x.Id == id && x.AuthorId == me, ct) ?? throw AppException.NotFound("Post");
        db.Posts.Remove(p);
        await db.PostCheers.Where(c => c.PostId == id).ExecuteDeleteAsync(ct);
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
        p.Status = req.Approve ? PostStatus.Approved : PostStatus.Rejected;
        p.ModeratedBy = me; p.ModeratedAt = clock.UtcNow; p.ModerationNote = req.Note?.Trim();
        notifications.Notify(p.AuthorId, "community", req.Approve ? "Your post is live" : "Your post was not approved",
            req.Approve ? "Your cohort can see it now." : req.Note!.Trim(), "/community");
        audit.Record(req.Approve ? "post.approved" : "post.rejected", "post", p.Id, req.Note);
        await db.SaveChangesAsync(ct);
        return (await MapAsync(new List<Post> { p }, me, ct)).Single();
    }

    private async Task<List<PostDto>> MapAsync(List<Post> rows, Guid me, CancellationToken ct)
    {
        var authors = rows.Select(r => r.AuthorId).Distinct().ToList();
        var people = await db.Users.Where(u => authors.Contains(u.Id)).Select(u => new { u.Id, u.FullName, City = u.AgentProfile != null ? u.AgentProfile.City : null }).ToDictionaryAsync(x => x.Id, ct);
        var ids = rows.Select(r => r.Id).ToList();
        var cheered = await db.PostCheers.Where(c => c.UserId == me && ids.Contains(c.PostId)).Select(c => c.PostId).ToListAsync(ct);
        return rows.Select(p => new PostDto(p.Id, p.AuthorId, people.GetValueOrDefault(p.AuthorId)?.FullName ?? "", people.GetValueOrDefault(p.AuthorId)?.City, p.Kind, p.Body,
            p.Status, p.CreatedAt, p.Cheers, cheered.Contains(p.Id), p.AuthorId == me, p.AuthorId == me ? p.ModerationNote : null)).ToList();
    }
}

// ---------- Content library and coach ----------

public record ContentDto(Guid Id, string Title, ContentKind Kind, string? Url, string Body, List<string> Tags, string Locale, bool IsPublished, bool CoachApproved, DateTimeOffset UpdatedAt);
public record SaveContentRequest(string Title, ContentKind Kind, string? Url, string? Body, List<string>? Tags, string? Locale, bool IsPublished, bool CoachApproved);
public record CoachSource(string Kind, Guid Id, string Title);
public record CoachAnswer(bool Found, string Answer, List<CoachSource> Sources, List<string> Suggestions);
public record AskCoachRequest(string Question);

public class ContentService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit)
{
    public async Task<List<ContentDto>> ListAsync(string? search, string? tag, bool admin, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        if (admin) await access.RequirePermissionAsync(me, Permissions.ContentManage, ct);
        var q = db.ContentItems.AsNoTracking().Where(c => admin || c.IsPublished);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLower();
            q = q.Where(c => c.Title.ToLower().Contains(s) || c.Body.ToLower().Contains(s));
        }
        var rows = await q.OrderByDescending(c => c.UpdatedAt).Take(300).ToListAsync(ct);
        if (!string.IsNullOrWhiteSpace(tag)) rows = rows.Where(c => c.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase)).ToList();
        return rows.Select(ToDto).ToList();
    }

    public async Task<ContentDto> SaveAsync(Guid? id, SaveContentRequest req, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.ContentManage, ct);
        if (string.IsNullOrWhiteSpace(req.Title)) throw AppException.Validation("content.title", "Add a title.");
        if (!Links.IsSafe(req.Url)) throw AppException.Validation("content.url", "Links must start with https://");
        if (string.IsNullOrWhiteSpace(req.Url) && string.IsNullOrWhiteSpace(req.Body)) throw AppException.Validation("content.empty", "Add a link or some text.");
        ContentItem c;
        if (id is { } cid) c = await db.ContentItems.FirstOrDefaultAsync(x => x.Id == cid, ct) ?? throw AppException.NotFound("Content");
        else { c = new ContentItem { CreatedAt = clock.UtcNow }; db.ContentItems.Add(c); }
        c.Title = req.Title.Trim(); c.Kind = req.Kind; c.Url = req.Url?.Trim(); c.Body = req.Body?.Trim() ?? "";
        c.Tags = (req.Tags ?? new()).Select(t => t.Trim()).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        c.Locale = req.Locale ?? "en"; c.IsPublished = req.IsPublished; c.CoachApproved = req.CoachApproved && req.IsPublished; c.UpdatedAt = clock.UtcNow;
        audit.Record(id is null ? "content.created" : "content.updated", "content", c.Id, after: new { c.Title, c.IsPublished, c.CoachApproved });
        await db.SaveChangesAsync(ct);
        return ToDto(c);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        await access.RequirePermissionAsync(current.RequireUserId(), Permissions.ContentManage, ct);
        var c = await db.ContentItems.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Content");
        db.ContentItems.Remove(c);
        audit.Record("content.deleted", "content", id, before: new { c.Title });
        await db.SaveChangesAsync(ct);
    }

    private static ContentDto ToDto(ContentItem c) => new(c.Id, c.Title, c.Kind, c.Url, c.Body, c.Tags, c.Locale, c.IsPublished, c.CoachApproved, c.UpdatedAt);
}

/// <summary>
/// Coach that answers only from approved material: coach-approved library items and published lessons.
/// It never invents an answer; when nothing matches it offers to send the question to a mentor.
/// A language model can later rephrase the retrieved passages, behind the same "approved sources only" rule.
/// </summary>
public class CoachService(IAppDbContext db, ICurrentUser current)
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
        return new CoachAnswer(true, Excerpt(best.Text, terms), candidates.Select(c => new CoachSource(c.x.Kind, c.x.Id, c.x.Title)).ToList(), dev.Take(2).ToList());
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
