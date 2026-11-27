using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Ai;
using Sureshot.Application.Common;
using Sureshot.Application.Files;
using Sureshot.Application.Programme;
using Sureshot.Domain.Daily;

namespace Sureshot.Application.Daily;

public record StartVoiceReportRequest(DateOnly? Date, string? Locale, bool Consent, string? Transcript, Guid? AudioFileId, string? TranscriptSource);
public record ConfirmVoiceReportRequest(Dictionary<string, decimal> Values, string? Note);
public record VoiceReportDto(Guid Id, DateOnly Date, string Locale, string TranscriptSource, string Transcript, Dictionary<string, decimal> Extracted,
    string? ExtractedNote, string Engine, Dictionary<string, decimal>? Confirmed, VoiceReportStatus Status, DateTimeOffset CreatedAt, DateTimeOffset? ConfirmedAt,
    string Notice);

/// <summary>
/// Voice reporting (brief 26-H): consent, recording, transcription, structured extraction, agent confirmation, submission.
/// The transcript and the extracted figures are suggestions only. Nothing reaches the daily report until the agent confirms,
/// and even then the figures are agent-reported activity: business still goes through verification.
/// </summary>
public partial class VoiceReportService(IAppDbContext db, ICurrentUser current, IClock clock, EnrolmentLookup enrolments, DailyService daily,
    FileService files, IFileStore store, ISpeechTranscriber transcriber, ILanguageModel model, AuditService audit)
{
    public const string Notice = "Check every figure. The transcript is automatic and may be wrong. Nothing is submitted until you confirm, and business figures still need verification.";

    public async Task<VoiceReportDto> StartAsync(StartVoiceReportRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        if (!req.Consent) throw AppException.Validation("voice.consent", "Agree to the recording being processed to use voice reporting.");
        var e = await enrolments.RequireActiveAsync(me, ct);
        var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == me, ct);
        var now = clock.UtcNow;
        var v = new VoiceReport
        {
            UserId = me, EnrolmentId = e.Id, Date = req.Date ?? enrolments.Today(e.Cohort!), Locale = string.IsNullOrWhiteSpace(req.Locale) ? user.Locale : req.Locale.Trim(),
            ConsentAt = now, CreatedAt = now, Status = VoiceReportStatus.Received,
        };
        if (req.AudioFileId is { } fileId)
        {
            await files.RequireOwnAsync(new[] { fileId }, "voice", ct, v.Id);
            v.AudioFileId = fileId;
        }
        var transcript = (req.Transcript ?? "").Trim();
        if (transcript.Length > 0)
            v.TranscriptSource = req.TranscriptSource is "typed" ? "typed" : "device";
        else if (v.AudioFileId is { } audioId && transcriber.IsConfigured)
        {
            var f = await db.StoredFiles.AsNoTracking().FirstAsync(x => x.Id == audioId, ct);
            await using var audio = await store.OpenAsync(f.StorageKey, ct);
            if (audio is not null) transcript = (await transcriber.TranscribeAsync(audio, f.ContentType, v.Locale, ct))?.Trim() ?? "";
            v.TranscriptSource = "server";
        }
        if (transcript.Length == 0)
            throw AppException.Validation("voice.no_transcript", "We could not get the words from the recording. Use your phone's voice typing or type the report instead.");
        v.Transcript = transcript[..Math.Min(transcript.Length, 4000)];

        var (values, note, engine) = await ExtractAsync(v.Transcript, v.Locale, ct);
        v.Extracted = values; v.ExtractedNote = note; v.Engine = engine; v.Status = VoiceReportStatus.Extracted;
        db.VoiceReports.Add(v);
        audit.Record("voice_report.received", "voice_report", v.Id, after: new { v.Date, v.TranscriptSource, v.Engine, consent = true });
        await db.SaveChangesAsync(ct);
        return ToDto(v);
    }

    public async Task<VoiceReportDto> ConfirmAsync(Guid id, ConfirmVoiceReportRequest req, CancellationToken ct = default)
    {
        var v = await MineAsync(id, ct);
        if (v.Status != VoiceReportStatus.Extracted) throw AppException.Conflict("voice.closed", "This voice report was already submitted or discarded.");
        var values = (req.Values ?? new()).Where(kv => DailyService.ActivityCodes.Contains(kv.Key) && kv.Value >= 0).ToDictionary(kv => kv.Key, kv => kv.Value);
        if (values.Count == 0) throw AppException.Validation("voice.empty", "Confirm at least one figure.");
        await daily.SaveReportAsync(new SaveReportRequest(v.Date, values, req.Note ?? v.ExtractedNote), ct);
        v.Confirmed = values; v.ConfirmedAt = clock.UtcNow; v.Status = VoiceReportStatus.Submitted;
        var edited = values.Where(kv => v.Extracted.GetValueOrDefault(kv.Key, -1) != kv.Value).Select(kv => kv.Key).ToList();
        audit.Record("voice_report.confirmed", "voice_report", v.Id, after: new { values, editedByAgent = edited });
        await db.SaveChangesAsync(ct);
        return ToDto(v);
    }

    public async Task<VoiceReportDto> DiscardAsync(Guid id, CancellationToken ct = default)
    {
        var v = await MineAsync(id, ct);
        if (v.Status == VoiceReportStatus.Submitted) throw AppException.Conflict("voice.closed", "This voice report was already submitted.");
        v.Status = VoiceReportStatus.Discarded;
        await db.SaveChangesAsync(ct);
        if (v.AudioFileId is { } fid) await files.DeleteOwnAsync(fid, ct);
        return ToDto(v);
    }

    public async Task<List<VoiceReportDto>> MineAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var rows = await db.VoiceReports.AsNoTracking().Where(v => v.UserId == me).OrderByDescending(v => v.CreatedAt).Take(60).ToListAsync(ct);
        return rows.Select(ToDto).ToList();
    }

    private async Task<VoiceReport> MineAsync(Guid id, CancellationToken ct)
    {
        var me = current.RequireUserId();
        return await db.VoiceReports.FirstOrDefaultAsync(v => v.Id == id && v.UserId == me, ct) ?? throw AppException.NotFound("Voice report");
    }

    private static VoiceReportDto ToDto(VoiceReport v) => new(v.Id, v.Date, v.Locale, v.TranscriptSource, v.Transcript, v.Extracted, v.ExtractedNote, v.Engine,
        v.Confirmed, v.Status, v.CreatedAt, v.ConfirmedAt, Notice);

    // ---------- Extraction ----------

    private const string Schema = """
        {"type":"object","additionalProperties":false,"required":["calls","prospects","meetings","presentations","followups","proposals","policies","premium","note"],
         "properties":{"calls":{"type":["integer","null"]},"prospects":{"type":["integer","null"]},"meetings":{"type":["integer","null"]},
           "presentations":{"type":["integer","null"]},"followups":{"type":["integer","null"]},"proposals":{"type":["integer","null"]},
           "policies":{"type":["integer","null"]},"premium":{"type":["number","null"]},"note":{"type":["string","null"]}}}
        """;

    private async Task<(Dictionary<string, decimal>, string?, string)> ExtractAsync(string transcript, string locale, CancellationToken ct)
    {
        var rules = Extract(transcript);
        if (!model.IsConfigured) return (rules, null, "rules");
        const string system = """
            You read a life insurance agent's spoken daily activity report (it may be in any Indian language or mixed with English) and pull out the numbers.
            Fields: calls made, new prospects identified, meetings held, presentations given, follow-ups done, proposals submitted, policies closed, total first-year premium in rupees.
            Use null for anything the agent did not clearly say. Never guess or add up numbers that were not spoken. Convert words like "dus", "पाँच", "thirty thousand", "1.5 lakh" to numbers.
            note: one short English sentence with anything else the agent said about their day, or null. Leave out customer names, phone numbers and policy numbers.
            """;
        var json = await model.CompleteJsonAsync(system, new[] { new LmTurn("user", transcript) }, Schema, 800, ct);
        if (json is not { } j) return (rules, null, "rules");
        var values = new Dictionary<string, decimal>();
        foreach (var code in DailyService.ActivityCodes)
            if (j.TryGetProperty(code, out var p) && p.ValueKind == JsonValueKind.Number && p.GetDecimal() >= 0) values[code] = p.GetDecimal();
        var note = j.TryGetProperty("note", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
        if (note is not null && PrivacyGuard.Scan(note).Count > 0) note = null;
        return (values, note, model.Engine);
    }

    private static readonly (string Code, string Words)[] Synonyms =
    {
        ("calls", @"phone\s*calls?|calls?|कॉल|काल|फोन|फ़ोन"),
        ("prospects", @"prospects?|new\s+names?|leads?|लीड|प्रॉस्पेक्ट"),
        ("meetings", @"meetings?|met|मीटिंग|मुलाकात|मुलाक़ात"),
        ("presentations", @"presentations?|demos?|प्रेजेंटेशन|प्रेज़ेंटेशन"),
        ("followups", @"follow[\s-]?ups?|फॉलो\s*अप|फॉलोअप"),
        ("proposals", @"proposals?|प्रपोजल|प्रपोज़ल|प्रस्ताव"),
        ("policies", @"policies|policy|पॉलिसी|पालिसी"),
        ("premium", @"premium|प्रीमियम"),
    };

    private static readonly Dictionary<string, int> NumberWords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["zero"] = 0, ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9, ["ten"] = 10,
        ["eleven"] = 11, ["twelve"] = 12, ["fifteen"] = 15, ["twenty"] = 20, ["thirty"] = 30, ["forty"] = 40, ["fifty"] = 50,
        ["ek"] = 1, ["teen"] = 3, ["char"] = 4, ["chaar"] = 4, ["paanch"] = 5, ["panch"] = 5, ["chhe"] = 6, ["saat"] = 7, ["aath"] = 8, ["nau"] = 9,
        ["das"] = 10, ["dus"] = 10, ["bees"] = 20, ["pachees"] = 25, ["tees"] = 30, ["chalis"] = 40, ["pachas"] = 50,
        ["एक"] = 1, ["दो"] = 2, ["तीन"] = 3, ["चार"] = 4, ["पाँच"] = 5, ["पांच"] = 5, ["छह"] = 6, ["छः"] = 6, ["सात"] = 7, ["आठ"] = 8, ["नौ"] = 9,
        ["दस"] = 10, ["बीस"] = 20, ["पच्चीस"] = 25, ["तीस"] = 30, ["चालीस"] = 40, ["पचास"] = 50,
    };

    private const string Num = @"(?<n>\d+(?:,\d+)*(?:\.\d+)?)\s*(?<m>thousand|hazaa?r|हज़ार|हजार|lakhs?|lacs?|लाख|k\b)?";

    /// <summary>Rule-based extraction: finds "25 calls", "calls 25", "पाँच मीटिंग", "premium 1.5 lakh". Devanagari and English digits and words.</summary>
    public static Dictionary<string, decimal> Extract(string transcript)
    {
        var text = " " + transcript.ToLowerInvariant().Replace("₹", " ").Replace("rs.", " ").Replace("rupees", " ") + " ";
        text = Regex.Replace(text, "[०-९]", m => ((int)m.Value[0] - '०').ToString(CultureInfo.InvariantCulture));
        foreach (var (word, n) in NumberWords.OrderByDescending(w => w.Key.Length))
            text = Regex.Replace(text, $@"(?<![\p{{L}}\p{{M}}]){Regex.Escape(word)}(?![\p{{L}}\p{{M}}])", n.ToString(CultureInfo.InvariantCulture), RegexOptions.IgnoreCase);
        var values = new Dictionary<string, decimal>();
        foreach (var (code, words) in Synonyms)
        {
            var before = new Regex($@"{Num}\s+(?:[\p{{L}}\p{{M}}]+\s+){{0,2}}?(?:{words})(?![\p{{L}}])", RegexOptions.IgnoreCase);
            var after = new Regex($@"(?:{words})\s*(?:[:=\-]|was|were|is|are|of|tha|the|thi|हुई|हुए|था|थे)?\s*{Num}", RegexOptions.IgnoreCase);
            var m = code == "premium" ? (after.Match(text) is { Success: true } a ? a : before.Match(text)) : before.Match(text) is { Success: true } b ? b : after.Match(text);
            if (!m.Success) continue;
            if (!decimal.TryParse(m.Groups["n"].Value.Replace(",", ""), NumberStyles.Number, CultureInfo.InvariantCulture, out var value)) continue;
            var mult = m.Groups["m"].Value;
            if (mult.Length > 0)
                value *= mult.StartsWith("l", StringComparison.OrdinalIgnoreCase) || mult == "लाख" ? 100_000 : 1_000;
            if (code != "premium" && (value > 500 || value != Math.Floor(value))) continue;
            values[code] = value;
        }
        return values;
    }
}
