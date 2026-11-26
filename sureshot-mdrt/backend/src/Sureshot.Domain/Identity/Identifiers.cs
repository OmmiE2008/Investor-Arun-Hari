using System.Net.Mail;
using System.Text.RegularExpressions;

namespace Sureshot.Domain.Identity;

public enum IdentifierType
{
    Mobile,
    Email,
    LoginId,
}

/// <summary>Normalises the three ways a person can sign in: mobile number, email or login ID.</summary>
public static partial class Identifiers
{
    [GeneratedRegex(@"^[a-z0-9][a-z0-9._-]{2,39}$")]
    private static partial Regex LoginIdPattern();

    /// <summary>
    /// Indian mobile numbers: 10 digits starting 6-9, optionally prefixed with +91, 91 or 0.
    /// Returns E.164 (+91XXXXXXXXXX) or null when not a valid Indian mobile.
    /// </summary>
    public static string? NormaliseIndianMobile(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var digits = new string(raw.Where(char.IsDigit).ToArray());
        var hadPlus = raw.TrimStart().StartsWith('+');
        if (digits.Length == 12 && digits.StartsWith("91")) digits = digits[2..];
        else if (!hadPlus && digits.Length == 11 && digits.StartsWith('0')) digits = digits[1..];
        else if (hadPlus && digits.Length != 10) return null;
        if (digits.Length != 10 || digits[0] < '6') return null;
        return "+91" + digits;
    }

    public static string? NormaliseEmail(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var trimmed = raw.Trim().ToLowerInvariant();
        if (trimmed.Length > 254) return null;
        try
        {
            var addr = new MailAddress(trimmed);
            return addr.Address == trimmed && trimmed.Contains('.') ? trimmed : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    public static string? NormaliseLoginId(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var trimmed = raw.Trim().ToLowerInvariant();
        return LoginIdPattern().IsMatch(trimmed) ? trimmed : null;
    }

    /// <summary>Works out what kind of identifier someone typed on the login screen.</summary>
    public static (IdentifierType Type, string Value)? Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        if (raw.Contains('@'))
        {
            var email = NormaliseEmail(raw);
            return email is null ? null : (IdentifierType.Email, email);
        }
        var mobile = NormaliseIndianMobile(raw);
        if (mobile is not null && raw.Count(char.IsLetter) == 0) return (IdentifierType.Mobile, mobile);
        var loginId = NormaliseLoginId(raw);
        return loginId is null ? null : (IdentifierType.LoginId, loginId);
    }
}

public static class PasswordPolicy
{
    public const int MinLength = 8;
    public const int MaxLength = 128;

    // A short built-in deny list; the full common-password list is loaded from settings in production.
    private static readonly HashSet<string> Common = new(StringComparer.OrdinalIgnoreCase)
    {
        "password", "password1", "password123", "12345678", "123456789", "1234567890", "qwerty123",
        "11111111", "00000000", "iloveyou", "admin123", "welcome1", "welcome123", "letmein1",
        "abcd1234", "abc12345", "india123", "india@123", "sureshot", "sureshot1", "mdrt2027",
        "lic12345", "pass@123", "password@123", "qwertyuiop", "87654321", "asdfghjk",
    };

    /// <summary>Returns error codes; empty when the password is acceptable.</summary>
    public static IReadOnlyList<string> Validate(string? password, params string?[] identifiers)
    {
        var errors = new List<string>();
        if (string.IsNullOrEmpty(password) || password.Length < MinLength) errors.Add("password.too_short");
        else if (password.Length > MaxLength) errors.Add("password.too_long");
        if (password is not null && Common.Contains(password)) errors.Add("password.too_common");
        if (password is not null && identifiers.Any(i => !string.IsNullOrEmpty(i) &&
                (string.Equals(password, i, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(password, i.TrimStart('+'), StringComparison.OrdinalIgnoreCase) ||
                 (i.StartsWith("+91") && password == i[3..]))))
            errors.Add("password.equals_identifier");
        return errors;
    }
}
