using Sureshot.Domain.Identity;
using Sureshot.Domain.Programme;
using Sureshot.Infrastructure.Security;

namespace Sureshot.Tests;

public class IdentifierTests
{
    [Theory]
    [InlineData("9876543210", "+919876543210")]
    [InlineData("+91 98765 43210", "+919876543210")]
    [InlineData("091-9876543210", null)]
    [InlineData("09876543210", "+919876543210")]
    [InlineData("919876543210", "+919876543210")]
    [InlineData("5876543210", null)]
    [InlineData("98765", null)]
    [InlineData("+1 2025550123", null)]
    public void Indian_mobiles_normalise_to_E164(string raw, string? expected) =>
        Assert.Equal(expected, Identifiers.NormaliseIndianMobile(raw));

    [Fact]
    public void Login_screen_input_is_classified()
    {
        Assert.Equal((IdentifierType.Email, "asha@example.com"), Identifiers.Parse(" Asha@Example.com "));
        Assert.Equal((IdentifierType.Mobile, "+919876543210"), Identifiers.Parse("98765 43210"));
        Assert.Equal((IdentifierType.LoginId, "asha.v"), Identifiers.Parse("Asha.V"));
        Assert.Null(Identifiers.Parse(""));
    }

    [Fact]
    public void Password_policy_rejects_short_common_and_identifier_passwords()
    {
        Assert.Contains("password.too_short", PasswordPolicy.Validate("abc12"));
        Assert.Contains("password.too_common", PasswordPolicy.Validate("password123"));
        Assert.Contains("password.equals_identifier", PasswordPolicy.Validate("9876543210", "+919876543210"));
        Assert.Empty(PasswordPolicy.Validate("Mango-River-42", "+919876543210", "asha@example.com"));
    }
}

public class TotpTests
{
    [Fact]
    public void Matches_RFC6238_test_vector()
    {
        // RFC 6238 appendix B, SHA-1, T = 59 s -> 94287082 (8 digits); the last 6 digits are 287082.
        var key = System.Text.Encoding.ASCII.GetBytes("12345678901234567890");
        Assert.Equal("287082", TotpService.Compute(key, 59 / 30));
    }

    [Fact]
    public void Verifies_current_code_and_rejects_wrong_one()
    {
        var svc = new TotpService();
        var secret = svc.GenerateSecret();
        var now = DateTimeOffset.UtcNow;
        var code = TotpService.Compute(TotpService.FromBase32(secret), now.ToUnixTimeSeconds() / 30);
        Assert.True(svc.Verify(secret, code, now));
        Assert.False(svc.Verify(secret, code == "000000" ? "111111" : "000000", now));
        Assert.False(svc.Verify(secret, code, now.AddMinutes(5)));
    }
}

public class CohortTests
{
    [Fact]
    public void End_date_is_day1_plus_length_minus_one()
    {
        var c = new Cohort { Day1Date = new DateOnly(2027, 1, 11), ProgrammeLengthDays = 365 };
        Assert.Equal(new DateOnly(2028, 1, 10), c.EndDate);
        Assert.Null(new Cohort().EndDate);
    }
}

public class TimeZoneStorageTests
{
    [Fact]
    public void Times_built_from_local_clocks_are_utc_so_postgres_can_store_them()
    {
        // 23:00 IST is inside the default quiet hours; the release time must come back in UTC.
        var now = new DateTimeOffset(2027, 1, 12, 17, 30, 0, TimeSpan.Zero);
        var until = Sureshot.Application.Engagement.DeliveryService.QuietUntil(new Sureshot.Domain.Engagement.UserPreference(), "Asia/Kolkata", now);
        Assert.NotNull(until);
        Assert.Equal(TimeSpan.Zero, until!.Value.Offset);
        Assert.Equal(new DateTimeOffset(2027, 1, 13, 1, 30, 0, TimeSpan.Zero), until);
        var cohort = new Cohort { TimeZone = "Asia/Kolkata", Day1Date = new DateOnly(2027, 1, 6) };
        Assert.Equal(TimeSpan.Zero, Sureshot.Application.Daily.DailyService.Deadline(cohort, new DateOnly(2027, 1, 12)).Offset);
    }
}
