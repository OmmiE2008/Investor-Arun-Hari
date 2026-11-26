using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Domain.Assessment;
using Sureshot.Domain.Identity;

namespace Sureshot.Application.Assessment;

public record OptionDto(string Value, Dictionary<string, string> LabelI18n);
public record SectionDto(Guid Id, int Number, string Title, Dictionary<string, string> TitleI18n, string? Description, bool AllOptional, bool Restricted, int QuestionCount);
public record QuestionDto(Guid Id, string Code, Guid SectionId, int SectionNumber, int Order, QuestionType Type, string Text, Dictionary<string, string> TextI18n,
    string? WhyWeAsk, bool Required, bool Sensitive, QuestionCondition? Condition, string? CorrectAnswer, string Dimension, bool ReverseScored,
    decimal? Min, decimal? Max, List<OptionDto> Options);
public record TemplateSummary(Guid Id, string Code, string Name, int Version, TemplateStatus Status, DateTimeOffset CreatedAt, DateTimeOffset? PublishedAt,
    int QuestionCount, int AttemptCount);
public record TemplateDetail(TemplateSummary Template, List<SectionDto> Sections, List<QuestionDto> Questions);

public record OptionInput(string Value, Dictionary<string, string>? LabelI18n);
public record SaveQuestionRequest(string Code, int SectionNumber, int? Order, QuestionType Type, string Text, Dictionary<string, string>? TextI18n,
    string? WhyWeAsk, bool Required, bool Sensitive, QuestionCondition? Condition, string? CorrectAnswer, string? Dimension, bool ReverseScored,
    decimal? Min, decimal? Max, List<OptionInput>? Options);
public record SaveSectionRequest(string Title, Dictionary<string, string>? TitleI18n, string? Description, bool AllOptional, bool Restricted);
public record ImportIssue(int Row, string Field, string Message);
public record ImportQuestionsResult(TemplateSummary Template, int Questions, int Sections);

/// <summary>
/// Question bank with versioning. Admins edit a draft version; publishing it archives the previous version.
/// Attempts stay pinned to the version they started on, so editing never changes an answered questionnaire.
/// </summary>
public class QuestionBankService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit)
{
    public const string DefaultCode = "AGENT_ASSESSMENT";
    private static readonly HashSet<string> DefaultReverseScored = new() { "Q11.14", "Q14.3", "Q14.4" };

    private async Task<Guid> RequireConfigureAsync(CancellationToken ct)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.AssessmentConfigure, ct);
        return me;
    }

    public async Task<List<TemplateSummary>> ListAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        if (!await access.HasPermissionAsync(me, Permissions.AssessmentConfigure, ct))
            await access.RequirePermissionAsync(me, Permissions.AssessmentView, ct);
        return await db.AssessmentTemplates.AsNoTracking().OrderByDescending(t => t.Version)
            .Select(t => new TemplateSummary(t.Id, t.Code, t.Name, t.Version, t.Status, t.CreatedAt, t.PublishedAt,
                t.Questions.Count, db.AssessmentAttempts.Count(a => a.TemplateId == t.Id)))
            .ToListAsync(ct);
    }

    public async Task<TemplateDetail> GetAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        if (!await access.HasPermissionAsync(me, Permissions.AssessmentConfigure, ct))
            await access.RequirePermissionAsync(me, Permissions.AssessmentView, ct);
        return await LoadDetailAsync(id, ct);
    }

    internal async Task<TemplateDetail> LoadDetailAsync(Guid id, CancellationToken ct)
    {
        var t = await db.AssessmentTemplates.AsNoTracking()
            .Include(x => x.Sections).Include(x => x.Questions).ThenInclude(q => q.Options)
            .FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Template");
        var attempts = await db.AssessmentAttempts.CountAsync(a => a.TemplateId == id, ct);
        return ToDetail(t, attempts);
    }

    public static TemplateDetail ToDetail(AssessmentTemplate t, int attempts)
    {
        var sections = t.Sections.OrderBy(s => s.Number).ToList();
        var numberById = sections.ToDictionary(s => s.Id, s => s.Number);
        var questions = t.Questions.OrderBy(q => numberById.GetValueOrDefault(q.SectionId)).ThenBy(q => q.Order)
            .Select(q => new QuestionDto(q.Id, q.Code, q.SectionId, numberById.GetValueOrDefault(q.SectionId), q.Order, q.Type, q.Text, q.TextI18n,
                q.WhyWeAsk, q.Required, q.Sensitive, q.Condition, q.CorrectAnswer, q.Dimension, q.ReverseScored, q.Min, q.Max,
                q.Options.OrderBy(o => o.Order).Select(o => new OptionDto(o.Value, o.LabelI18n)).ToList()))
            .ToList();
        return new TemplateDetail(
            new TemplateSummary(t.Id, t.Code, t.Name, t.Version, t.Status, t.CreatedAt, t.PublishedAt, t.Questions.Count, attempts),
            sections.Select(s => new SectionDto(s.Id, s.Number, s.Title, s.TitleI18n, s.Description, s.AllOptional, s.Restricted,
                t.Questions.Count(q => q.SectionId == s.Id))).ToList(),
            questions);
    }

    /// <summary>The draft admins edit. Created from the published version on first use, so edits never touch live questions.</summary>
    public async Task<TemplateDetail> GetOrCreateDraftAsync(CancellationToken ct = default)
    {
        await RequireConfigureAsync(ct);
        var draft = await db.AssessmentTemplates.FirstOrDefaultAsync(t => t.Code == DefaultCode && t.Status == TemplateStatus.Draft, ct);
        if (draft is not null) return await LoadDetailAsync(draft.Id, ct);

        var source = await db.AssessmentTemplates
            .Include(x => x.Sections).Include(x => x.Questions).ThenInclude(q => q.Options)
            .Where(t => t.Code == DefaultCode).OrderByDescending(t => t.Version).FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound("Question bank. Import the question spreadsheet first");
        var copy = new AssessmentTemplate
        {
            Code = source.Code, Name = source.Name, Version = source.Version + 1, Status = TemplateStatus.Draft,
            CopiedFromId = source.Id, CreatedAt = clock.UtcNow,
        };
        var sectionMap = new Dictionary<Guid, Guid>();
        foreach (var s in source.Sections)
        {
            var ns = new AssessmentSection
            {
                TemplateId = copy.Id, Number = s.Number, Title = s.Title, TitleI18n = new(s.TitleI18n), Description = s.Description,
                AllOptional = s.AllOptional, Restricted = s.Restricted,
            };
            sectionMap[s.Id] = ns.Id;
            copy.Sections.Add(ns);
        }
        foreach (var q in source.Questions)
        {
            var nq = new Question
            {
                TemplateId = copy.Id, SectionId = sectionMap[q.SectionId], Code = q.Code, Order = q.Order, Type = q.Type, Text = q.Text,
                TextI18n = new(q.TextI18n), WhyWeAsk = q.WhyWeAsk, Required = q.Required, Sensitive = q.Sensitive, Condition = q.Condition,
                CorrectAnswer = q.CorrectAnswer, Dimension = q.Dimension, ReverseScored = q.ReverseScored, Min = q.Min, Max = q.Max,
            };
            foreach (var o in q.Options) nq.Options.Add(new QuestionOption { QuestionId = nq.Id, Order = o.Order, Value = o.Value, LabelI18n = new(o.LabelI18n) });
            copy.Questions.Add(nq);
        }
        db.AssessmentTemplates.Add(copy);
        audit.Record("assessment.draft_created", "assessment_template", copy.Id, after: new { copy.Version, from = source.Version });
        await db.SaveChangesAsync(ct);
        return await LoadDetailAsync(copy.Id, ct);
    }

    private async Task<AssessmentTemplate> RequireDraftAsync(Guid templateId, CancellationToken ct)
    {
        var t = await db.AssessmentTemplates.Include(x => x.Sections).Include(x => x.Questions).ThenInclude(q => q.Options)
            .FirstOrDefaultAsync(x => x.Id == templateId, ct) ?? throw AppException.NotFound("Template");
        if (t.Status != TemplateStatus.Draft)
            throw AppException.Conflict("template.not_draft", "Published versions cannot be edited. Edit the draft instead.");
        return t;
    }

    public async Task<QuestionDto> AddQuestionAsync(Guid templateId, SaveQuestionRequest req, CancellationToken ct = default)
    {
        await RequireConfigureAsync(ct);
        var t = await RequireDraftAsync(templateId, ct);
        var code = req.Code.Trim();
        if (t.Questions.Any(q => q.Code.Equals(code, StringComparison.OrdinalIgnoreCase)))
            throw AppException.Conflict("question.code_taken", $"Question code {code} is already used.");
        var q = new Question { TemplateId = t.Id };
        Apply(t, q, req);
        q.Order = req.Order ?? (t.Questions.Where(x => x.SectionId == q.SectionId).Select(x => x.Order).DefaultIfEmpty(0).Max() + 1);
        db.Questions.Add(q);
        audit.Record("assessment.question_added", "question", q.Id, after: new { t.Version, q.Code, q.Text });
        await db.SaveChangesAsync(ct);
        return (await LoadDetailAsync(t.Id, ct)).Questions.First(x => x.Id == q.Id);
    }

    public async Task<QuestionDto> UpdateQuestionAsync(Guid templateId, Guid questionId, SaveQuestionRequest req, CancellationToken ct = default)
    {
        await RequireConfigureAsync(ct);
        var t = await RequireDraftAsync(templateId, ct);
        var q = t.Questions.FirstOrDefault(x => x.Id == questionId) ?? throw AppException.NotFound("Question");
        var before = new { q.Code, q.Text, q.Type, q.Required };
        var newCode = req.Code.Trim();
        if (!newCode.Equals(q.Code, StringComparison.OrdinalIgnoreCase))
        {
            if (t.Questions.Any(x => x.Id != q.Id && x.Code.Equals(newCode, StringComparison.OrdinalIgnoreCase)))
                throw AppException.Conflict("question.code_taken", $"Question code {newCode} is already used.");
            if (t.Questions.Any(x => x.Condition?.QuestionCode == q.Code))
                throw AppException.Conflict("question.referenced", "Other questions depend on this code. Update their conditions first.");
        }
        db.QuestionOptions.RemoveRange(q.Options);
        q.Options.Clear();
        Apply(t, q, req);
        if (req.Order is { } o) q.Order = o;
        audit.Record("assessment.question_updated", "question", q.Id, before: before, after: new { q.Code, q.Text, q.Type, q.Required });
        await db.SaveChangesAsync(ct);
        return (await LoadDetailAsync(t.Id, ct)).Questions.First(x => x.Id == q.Id);
    }

    public async Task DeleteQuestionAsync(Guid templateId, Guid questionId, CancellationToken ct = default)
    {
        await RequireConfigureAsync(ct);
        var t = await RequireDraftAsync(templateId, ct);
        var q = t.Questions.FirstOrDefault(x => x.Id == questionId) ?? throw AppException.NotFound("Question");
        var dependants = t.Questions.Where(x => x.Condition?.QuestionCode == q.Code).Select(x => x.Code).ToList();
        if (dependants.Count > 0)
            throw AppException.Conflict("question.referenced", $"Questions {string.Join(", ", dependants)} are shown based on this one. Change them first.", dependants);
        db.Questions.Remove(q);
        audit.Record("assessment.question_deleted", "question", q.Id, before: new { t.Version, q.Code, q.Text });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Moves a question up or down within its section, swapping with its neighbour.</summary>
    public async Task MoveQuestionAsync(Guid templateId, Guid questionId, int direction, CancellationToken ct = default)
    {
        await RequireConfigureAsync(ct);
        var t = await RequireDraftAsync(templateId, ct);
        var q = t.Questions.FirstOrDefault(x => x.Id == questionId) ?? throw AppException.NotFound("Question");
        var siblings = t.Questions.Where(x => x.SectionId == q.SectionId).OrderBy(x => x.Order).ToList();
        var i = siblings.IndexOf(q);
        var j = i + Math.Sign(direction);
        if (j < 0 || j >= siblings.Count) return;
        for (var k = 0; k < siblings.Count; k++) siblings[k].Order = k + 1;
        (siblings[i].Order, siblings[j].Order) = (siblings[j].Order, siblings[i].Order);
        await db.SaveChangesAsync(ct);
    }

    public async Task<SectionDto> SaveSectionAsync(Guid templateId, int number, SaveSectionRequest req, CancellationToken ct = default)
    {
        await RequireConfigureAsync(ct);
        var t = await RequireDraftAsync(templateId, ct);
        if (string.IsNullOrWhiteSpace(req.Title)) throw AppException.Validation("section.title", "Give the section a title.");
        var s = t.Sections.FirstOrDefault(x => x.Number == number);
        if (s is null)
        {
            s = new AssessmentSection { TemplateId = t.Id, Number = number };
            db.AssessmentSections.Add(s);
        }
        s.Title = req.Title.Trim();
        s.TitleI18n = req.TitleI18n ?? new();
        s.Description = req.Description;
        s.AllOptional = req.AllOptional;
        s.Restricted = req.Restricted;
        audit.Record("assessment.section_saved", "assessment_section", s.Id, after: new { number, s.Title, s.Restricted });
        await db.SaveChangesAsync(ct);
        return new SectionDto(s.Id, s.Number, s.Title, s.TitleI18n, s.Description, s.AllOptional, s.Restricted, t.Questions.Count(q => q.SectionId == s.Id));
    }

    public async Task DiscardDraftAsync(Guid templateId, CancellationToken ct = default)
    {
        await RequireConfigureAsync(ct);
        var t = await RequireDraftAsync(templateId, ct);
        db.QuestionOptions.RemoveRange(t.Questions.SelectMany(q => q.Options));
        db.Questions.RemoveRange(t.Questions);
        db.AssessmentSections.RemoveRange(t.Sections);
        db.AssessmentTemplates.Remove(t);
        audit.Record("assessment.draft_discarded", "assessment_template", t.Id, before: new { t.Version });
        await db.SaveChangesAsync(ct);
    }

    public async Task<TemplateSummary> PublishAsync(Guid templateId, CancellationToken ct = default)
    {
        var me = await RequireConfigureAsync(ct);
        var t = await RequireDraftAsync(templateId, ct);
        var problems = Validate(t);
        if (problems.Count > 0) throw AppException.Validation("template.invalid", "Fix these questions before publishing.", problems);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var previous = await db.AssessmentTemplates.Where(x => x.Code == t.Code && x.Status == TemplateStatus.Published).ToListAsync(ct);
        foreach (var p in previous) p.Status = TemplateStatus.Archived;
        await db.SaveChangesAsync(ct);
        t.Status = TemplateStatus.Published;
        t.PublishedAt = clock.UtcNow;
        t.PublishedBy = me;
        audit.Record("assessment.published", "assessment_template", t.Id, after: new { t.Version, questions = t.Questions.Count });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new TemplateSummary(t.Id, t.Code, t.Name, t.Version, t.Status, t.CreatedAt, t.PublishedAt, t.Questions.Count, 0);
    }

    public static List<ImportIssue> Validate(AssessmentTemplate t)
    {
        var issues = new List<ImportIssue>();
        var codes = t.Questions.Select(q => q.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (t.Questions.Count == 0) issues.Add(new(0, "questions", "Add at least one question."));
        foreach (var q in t.Questions)
        {
            void Add(string field, string msg) => issues.Add(new(q.Order, $"{q.Code}.{field}", msg));
            if (string.IsNullOrWhiteSpace(q.Text)) Add("text", "Question text is empty.");
            if (IsChoice(q.Type) && q.Options.Count < 2) Add("options", "Add at least two options.");
            if (q.Type is QuestionType.Knowledge or QuestionType.Scenario &&
                (q.CorrectAnswer is null || q.Options.All(o => o.Value != q.CorrectAnswer))) Add("correctAnswer", "Pick the correct option.");
            if (q.Condition is { } c && !codes.Contains(c.QuestionCode)) Add("condition", $"Shown only if {c.QuestionCode}, which does not exist.");
            if (q.Type == QuestionType.Rating && (q.Min is null || q.Max is null || q.Min >= q.Max)) Add("range", "Set a rating range such as 1 to 5.");
            if (Scoring.IsScored(q.Type) && string.IsNullOrWhiteSpace(q.Dimension)) Add("dimension", "Scored questions need a profile dimension.");
        }
        return issues;
    }

    public static bool IsChoice(QuestionType t) =>
        t is QuestionType.SingleChoice or QuestionType.MultipleChoice or QuestionType.YesNo or QuestionType.Frequency or QuestionType.Knowledge or QuestionType.Scenario;

    private void Apply(AssessmentTemplate t, Question q, SaveQuestionRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Code) || req.Code.Trim().Length > 20) throw AppException.Validation("question.code", "Give the question a short code such as Q5.13.");
        if (string.IsNullOrWhiteSpace(req.Text)) throw AppException.Validation("question.text", "Question text is required.");
        var section = t.Sections.FirstOrDefault(s => s.Number == req.SectionNumber)
                      ?? throw AppException.Validation("question.section", $"Section {req.SectionNumber} does not exist.");
        var options = (req.Options ?? new()).Where(o => !string.IsNullOrWhiteSpace(o.Value)).ToList();
        if (req.Type == QuestionType.YesNo && options.Count == 0) options = new() { new("Yes", null), new("No", null) };
        if (IsChoice(req.Type) && options.Count < 2) throw AppException.Validation("question.options", "Add at least two options.");
        if (options.Select(o => o.Value.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != options.Count)
            throw AppException.Validation("question.options", "Options must be different from each other.");
        if (req.Type is QuestionType.Knowledge or QuestionType.Scenario && options.All(o => o.Value.Trim() != req.CorrectAnswer?.Trim()))
            throw AppException.Validation("question.correct_answer", "Pick which option is correct.");
        if (req.Condition is { } c && !t.Questions.Any(x => x.Id != q.Id && x.Code.Equals(c.QuestionCode, StringComparison.OrdinalIgnoreCase)))
            throw AppException.Validation("question.condition", $"Question {c.QuestionCode} does not exist in this version.");

        q.Code = req.Code.Trim();
        q.SectionId = section.Id;
        q.Type = req.Type;
        q.Text = req.Text.Trim();
        q.TextI18n = req.TextI18n?.Where(kv => !string.IsNullOrWhiteSpace(kv.Value)).ToDictionary(kv => kv.Key, kv => kv.Value.Trim()) ?? new();
        q.WhyWeAsk = string.IsNullOrWhiteSpace(req.WhyWeAsk) ? null : req.WhyWeAsk.Trim();
        q.Required = req.Required && !section.AllOptional;
        q.Sensitive = req.Sensitive;
        q.Condition = req.Condition;
        q.CorrectAnswer = req.Type is QuestionType.Knowledge or QuestionType.Scenario ? req.CorrectAnswer?.Trim() : null;
        q.Dimension = req.Dimension?.Trim() ?? "";
        q.ReverseScored = req.ReverseScored;
        q.Min = req.Type == QuestionType.Rating ? req.Min ?? 1 : req.Min;
        q.Max = req.Type == QuestionType.Rating ? req.Max ?? 5 : req.Max;
        for (var i = 0; i < options.Count; i++)
            q.Options.Add(new QuestionOption { QuestionId = q.Id, Order = i + 1, Value = options[i].Value.Trim(), LabelI18n = options[i].LabelI18n ?? new() });
    }

    // ---------- Import from the reviewed spreadsheet ----------

    private static readonly Regex ConditionPattern = new(@"^\s*(Q[\d.]+)\s*(=|is not|!=)\s*(.+?)\s*$", RegexOptions.IgnoreCase);
    private static readonly Regex RangePattern = new(@"\((\d+)\s*-\s*(\d+)\)");

    public static QuestionType? ParseType(string raw) => raw.Trim().ToLowerInvariant() switch
    {
        "short text" => QuestionType.ShortText,
        "long text" => QuestionType.LongText,
        "single choice" => QuestionType.SingleChoice,
        "multiple choice" => QuestionType.MultipleChoice,
        "yes/no" or "yes / no" => QuestionType.YesNo,
        "numeric" or "number" => QuestionType.Numeric,
        "rating 1-5" or "rating" => QuestionType.Rating,
        "frequency scale" or "frequency" => QuestionType.Frequency,
        "knowledge test" or "knowledge" => QuestionType.Knowledge,
        "scenario" => QuestionType.Scenario,
        _ => null,
    };

    /// <summary>Imports the question spreadsheet (sheet "Questions") as a new draft version. Replaces any existing draft.</summary>
    public async Task<ImportQuestionsResult> ImportAsync(Stream stream, string fileName, CancellationToken ct = default)
    {
        await RequireConfigureAsync(ct);
        var rows = TabularFile.Read(stream, fileName, "Questions");
        var (template, issues) = BuildFromRows(rows, clock.UtcNow);
        if (issues.Count > 0) throw AppException.Validation("import.invalid", $"{issues.Count} problem(s) in the file. Nothing was imported.", issues);

        var existingDraft = await db.AssessmentTemplates.Include(t => t.Questions).ThenInclude(q => q.Options).Include(t => t.Sections)
            .FirstOrDefaultAsync(t => t.Code == template.Code && t.Status == TemplateStatus.Draft, ct);
        if (existingDraft is not null)
        {
            db.QuestionOptions.RemoveRange(existingDraft.Questions.SelectMany(q => q.Options));
            db.Questions.RemoveRange(existingDraft.Questions);
            db.AssessmentSections.RemoveRange(existingDraft.Sections);
            db.AssessmentTemplates.Remove(existingDraft);
            await db.SaveChangesAsync(ct);
        }
        var maxVersion = await db.AssessmentTemplates.Where(t => t.Code == template.Code).Select(t => (int?)t.Version).MaxAsync(ct) ?? 0;
        template.Version = maxVersion + 1;
        db.AssessmentTemplates.Add(template);
        audit.Record("assessment.imported", "assessment_template", template.Id, after: new { template.Version, questions = template.Questions.Count, fileName });
        await db.SaveChangesAsync(ct);
        return new ImportQuestionsResult(
            new TemplateSummary(template.Id, template.Code, template.Name, template.Version, template.Status, template.CreatedAt, null, template.Questions.Count, 0),
            template.Questions.Count, template.Sections.Count);
    }

    public static (AssessmentTemplate Template, List<ImportIssue> Issues) BuildFromRows(IReadOnlyList<TabularFile.Row> rows, DateTimeOffset now)
    {
        var issues = new List<ImportIssue>();
        var t = new AssessmentTemplate { Code = DefaultCode, Name = "Agent Intelligence Assessment", Status = TemplateStatus.Draft, CreatedAt = now };
        var sections = new Dictionary<int, AssessmentSection>();
        var hasReverseColumn = rows.Count > 0 && rows[0].Cells.ContainsKey("reverse_scored");
        string Cell(TabularFile.Row r, params string[] keys) => keys.Select(k => r.Cells.GetValueOrDefault(k, "")).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim() ?? "";
        bool Yes(string v) => v.Equals("yes", StringComparison.OrdinalIgnoreCase) || v.Equals("y", StringComparison.OrdinalIgnoreCase) || v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);

        foreach (var r in rows)
        {
            var status = Cell(r, "status").ToLowerInvariant();
            if (status is "retired" or "removed" or "deleted" or "rejected") continue;
            var code = Cell(r, "question_id", "code");
            var text = Cell(r, "question_english", "question", "text");
            if (code.Length == 0 && text.Length == 0) continue;
            if (code.Length == 0 || code.Length > 20) { issues.Add(new(r.Number, "Question ID", "Missing or too long.")); continue; }
            if (t.Questions.Any(q => q.Code.Equals(code, StringComparison.OrdinalIgnoreCase))) { issues.Add(new(r.Number, "Question ID", $"{code} appears twice.")); continue; }
            if (text.Length == 0) { issues.Add(new(r.Number, "Question", "Question text is empty.")); continue; }
            var type = ParseType(Cell(r, "type"));
            if (type is null) { issues.Add(new(r.Number, "Type", $"Unknown type '{Cell(r, "type")}'.")); continue; }
            if (!int.TryParse(Cell(r, "section_no", "section_number"), out var sectionNo)) { issues.Add(new(r.Number, "Section no", "Must be a number.")); continue; }

            if (!sections.TryGetValue(sectionNo, out var section))
            {
                section = new AssessmentSection { TemplateId = t.Id, Number = sectionNo, Title = Cell(r, "section") is { Length: > 0 } st ? st : $"Section {sectionNo}" };
                sections[sectionNo] = section;
                t.Sections.Add(section);
            }
            var q = new Question
            {
                TemplateId = t.Id, SectionId = section.Id, Code = code, Type = type.Value, Text = text,
                Order = int.TryParse(Cell(r, "order"), out var o) ? o : t.Questions.Count(x => x.SectionId == section.Id) + 1,
                Required = Yes(Cell(r, "required")), Sensitive = Yes(Cell(r, "sensitive")),
                WhyWeAsk = Cell(r, "why_we_ask_shown_to_agent", "why_we_ask") is { Length: > 0 } w ? w : null,
                Dimension = Cell(r, "profile_dimension", "dimension"),
                ReverseScored = hasReverseColumn ? Yes(Cell(r, "reverse_scored")) : DefaultReverseScored.Contains(code),
            };
            var hindi = Cell(r, "hindi_translation", "hindi");
            if (hindi.Length > 0) q.TextI18n["hi"] = hindi;

            var options = Cell(r, "options_separated_by", "options").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            if (type == QuestionType.YesNo && options.Count == 0) options = new() { "Yes", "No" };
            if (type == QuestionType.Frequency && options.Count == 0) options = new() { "Never", "Rarely", "Sometimes", "Often", "Always" };
            for (var i = 0; i < options.Count; i++) q.Options.Add(new QuestionOption { QuestionId = q.Id, Order = i + 1, Value = options[i] });
            if (IsChoice(type.Value) && q.Options.Count < 2) issues.Add(new(r.Number, "Options", "Needs at least two options separated by ;"));

            if (type == QuestionType.Rating) { q.Min = 1; q.Max = 5; }
            if (type == QuestionType.Numeric && RangePattern.Match(text) is { Success: true } m)
            { q.Min = decimal.Parse(m.Groups[1].Value); q.Max = decimal.Parse(m.Groups[2].Value); }
            else if (type == QuestionType.Numeric) q.Min = 0;

            if (type is QuestionType.Knowledge or QuestionType.Scenario)
            {
                var correct = Cell(r, "correct_answer");
                if (q.Options.All(x => x.Value != correct)) issues.Add(new(r.Number, "Correct answer", "Must match one of the options exactly."));
                q.CorrectAnswer = correct;
            }
            var cond = Cell(r, "show_only_if", "condition");
            if (cond.Length > 0)
            {
                var cm = ConditionPattern.Match(cond);
                if (!cm.Success) issues.Add(new(r.Number, "Show only if", $"Write it like 'Q2.2 = No' or 'Q3.5 is not Never' (got '{cond}')."));
                else q.Condition = new QuestionCondition(cm.Groups[1].Value, cm.Groups[2].Value == "=" ? ConditionOp.Equals : ConditionOp.NotEquals, cm.Groups[3].Value);
            }
            t.Questions.Add(q);
        }
        var codes = t.Questions.Select(q => q.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var q in t.Questions.Where(q => q.Condition is not null && !codes.Contains(q.Condition.QuestionCode)))
            issues.Add(new(0, q.Code, $"Shown only if {q.Condition!.QuestionCode}, which is not in the file."));
        foreach (var s in t.Sections)
        {
            var qs = t.Questions.Where(q => q.SectionId == s.Id).ToList();
            s.AllOptional = qs.Count > 0 && qs.All(q => !q.Required);
            s.Restricted = qs.Count > 0 && qs.All(q => q.Sensitive);
        }
        if (t.Questions.Count == 0 && issues.Count == 0) issues.Add(new(0, "file", "No questions found. Use the 'Questions' sheet layout."));
        return (t, issues);
    }
}
