using System.Text.RegularExpressions;

namespace Sureshot.Application.Common;

/// <summary>
/// Blocks text that looks like customer data before it can be shared with other agents (prompt 14, blueprint 9.4):
/// phone numbers, email addresses, policy numbers, Aadhaar and PAN numbers, and medical details.
/// It is a safety net, not a guarantee; moderators still review every post.
/// </summary>
public partial class PrivacyGuard
{
    [GeneratedRegex(@"(?<!\d)(?:\+?91[\s-]?)?[6-9]\d{4}[\s-]?\d{5}(?!\d)")] private static partial Regex Phone();
    [GeneratedRegex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}")] private static partial Regex Email();
    [GeneratedRegex(@"(?i)\b(?:policy|pol)\s*(?:no\.?|number|#)?\s*[:\-]?\s*\d{6,}")] private static partial Regex PolicyNumber();
    [GeneratedRegex(@"(?<!\d)\d{9}(?!\d)")] private static partial Regex NineDigits();
    [GeneratedRegex(@"(?<!\d)\d{4}\s?\d{4}\s?\d{4}(?!\d)")] private static partial Regex Aadhaar();
    [GeneratedRegex(@"\b[A-Z]{5}\d{4}[A-Z]\b")] private static partial Regex Pan();
    [GeneratedRegex(@"(?i)\b(cancer|diabet\w*|hiv|aids|tumou?r|heart attack|kidney failure|dialysis|chemo\w*|pregnan\w*|surgery|medical report|blood sugar)\b")] private static partial Regex Medical();

    public record Finding(string Kind, string Message);

    public static List<Finding> Scan(string text)
    {
        var found = new List<Finding>();
        if (string.IsNullOrEmpty(text)) return found;
        if (Phone().IsMatch(text)) found.Add(new("phone", "Remove the phone number."));
        if (Email().IsMatch(text)) found.Add(new("email", "Remove the email address."));
        if (PolicyNumber().IsMatch(text) || NineDigits().IsMatch(text)) found.Add(new("policy_number", "Remove the policy number."));
        if (Aadhaar().IsMatch(text)) found.Add(new("aadhaar", "Remove the identity number."));
        if (Pan().IsMatch(text)) found.Add(new("pan", "Remove the PAN."));
        if (Medical().IsMatch(text)) found.Add(new("medical", "Remove medical details about a customer."));
        return found;
    }

    /// <summary>Throws a validation error listing everything to remove.</summary>
    public void Check(string text)
    {
        var found = Scan(text);
        if (found.Count > 0)
            throw AppException.Validation("privacy.customer_data",
                "Customer details must never be shared. " + string.Join(" ", found.Select(f => f.Message).Distinct()),
                found.Select(f => f.Kind).Distinct().ToList());
    }
}
