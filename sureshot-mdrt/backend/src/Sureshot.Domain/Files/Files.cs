namespace Sureshot.Domain.Files;

/// <summary>
/// A file in private object storage. Nothing is public: downloads go through short-lived signed links
/// issued only to people allowed to see the file (blueprint 13.4).
/// </summary>
public class StoredFile : Entity
{
    public Guid OwnerId { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "application/octet-stream";
    public long Size { get; set; }
    public string Sha256 { get; set; } = "";
    public string StorageKey { get; set; } = "";
    /// <summary>query, post, content, lesson, evidence, recording, voice, export.</summary>
    public string Purpose { get; set; } = "";
    /// <summary>What the file is attached to (a query, post or content item), set when it is attached.</summary>
    public Guid? ParentId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
}
