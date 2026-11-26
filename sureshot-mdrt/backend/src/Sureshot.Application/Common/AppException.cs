namespace Sureshot.Application.Common;

/// <summary>An expected failure that becomes an HTTP problem response.</summary>
public class AppException : Exception
{
    public int Status { get; }
    public string Code { get; }
    public object? Details { get; }

    public AppException(int status, string code, string message, object? details = null) : base(message)
    {
        Status = status;
        Code = code;
        Details = details;
    }

    public static AppException Validation(string code, string message, object? details = null) => new(400, code, message, details);
    public static AppException Unauthorized(string code = "auth.unauthorized", string message = "Sign in required.") => new(401, code, message);
    public static AppException Forbidden(string code = "auth.forbidden", string message = "You do not have permission to do this.") => new(403, code, message);
    /// <summary>Also used for records outside the caller's scope, so their existence is not revealed.</summary>
    public static AppException NotFound(string what = "Record") => new(404, "not_found", $"{what} not found.");
    public static AppException Conflict(string code, string message, object? details = null) => new(409, code, message, details);
    public static AppException Locked(string message) => new(423, "auth.locked", message);
}

public static class Links
{
    /// <summary>Empty, or an absolute http(s) URL. Blocks javascript: and other schemes in admin-entered links.</summary>
    public static bool IsSafe(string? url) =>
        string.IsNullOrWhiteSpace(url) || (Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u) && u.Scheme is "https" or "http");
}
