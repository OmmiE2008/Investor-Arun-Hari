namespace Sureshot.Domain.Daily;

public enum VoiceReportStatus
{
    /// <summary>Consent recorded and audio or transcript received; nothing extracted yet.</summary>
    Received = 0,
    /// <summary>Figures extracted and waiting for the agent to check them.</summary>
    Extracted = 1,
    /// <summary>The agent confirmed the figures and they were submitted as their daily report.</summary>
    Submitted = 2,
    Discarded = 3,
}

/// <summary>
/// A daily report spoken in the agent's language (brief section H). The transcript and extracted figures are only a suggestion:
/// nothing reaches the daily report until the agent confirms it, and business figures are still agent-reported, never verified.
/// </summary>
public class VoiceReport : Entity
{
    public Guid UserId { get; set; }
    public Guid EnrolmentId { get; set; }
    public DateOnly Date { get; set; }
    public string Locale { get; set; } = "en";
    public DateTimeOffset ConsentAt { get; set; }
    public Guid? AudioFileId { get; set; }
    /// <summary>"device" (the phone's speech-to-text), "server" (configured transcriber) or "typed".</summary>
    public string TranscriptSource { get; set; } = "device";
    public string Transcript { get; set; } = "";
    public Dictionary<string, decimal> Extracted { get; set; } = new();
    public string? ExtractedNote { get; set; }
    /// <summary>"claude" or "rules".</summary>
    public string Engine { get; set; } = "rules";
    public Dictionary<string, decimal>? Confirmed { get; set; }
    public VoiceReportStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ConfirmedAt { get; set; }
}
