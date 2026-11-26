using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Sureshot.Application.Common;
using Sureshot.Domain.Identity;

namespace Sureshot.Infrastructure.Security;

public class JwtOptions
{
    public const string Section = "Jwt";
    public string Issuer { get; set; } = "sureshot-mdrt";
    public string Audience { get; set; } = "sureshot-mdrt";
    /// <summary>At least 32 random bytes, base64. Supplied by environment or secret store, never committed.</summary>
    public string SigningKey { get; set; } = "";
    public int AccessTokenMinutes { get; set; } = 15;

    public SymmetricSecurityKey GetKey()
    {
        if (string.IsNullOrWhiteSpace(SigningKey)) throw new InvalidOperationException("Jwt:SigningKey is not configured. Set the Jwt__SigningKey environment variable.");
        var bytes = Convert.FromBase64String(SigningKey);
        if (bytes.Length < 32) throw new InvalidOperationException("Jwt:SigningKey must be at least 32 bytes.");
        return new SymmetricSecurityKey(bytes);
    }
}

public static class SureshotClaims
{
    public const string SecurityStamp = "stamp";
    public const string Mfa = "mfa";
    public const string Session = "sid";
    public const string Purpose = "purpose";
}

public class PasswordService : IPasswordService
{
    private readonly PasswordHasher<object> _hasher = new(Options.Create(new PasswordHasherOptions { IterationCount = 210_000 }));
    private static readonly object Subject = new();

    public string Hash(string password) => _hasher.HashPassword(Subject, password);

    public bool Verify(string hash, string password)
    {
        if (string.IsNullOrEmpty(hash)) return false;
        try { return _hasher.VerifyHashedPassword(Subject, hash, password) != PasswordVerificationResult.Failed; }
        catch (FormatException) { return false; }
    }

    /// <summary>Four groups of letters and digits without look-alike characters, e.g. "Kp7m-4Rta-x9Qe".</summary>
    public string GenerateTemporary()
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789";
        var groups = Enumerable.Range(0, 3).Select(_ => new string(Enumerable.Range(0, 4)
            .Select(__ => alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)]).ToArray()));
        return string.Join("-", groups);
    }
}

public class SecretProtector(IDataProtectionProvider provider) : ISecretProtector
{
    private readonly IDataProtector _protector = provider.CreateProtector("Sureshot.MfaSecret.v1");
    public string Protect(string plaintext) => _protector.Protect(plaintext);
    public string Unprotect(string protectedText) => _protector.Unprotect(protectedText);
}

/// <summary>RFC 6238 time-based one-time passwords (30 s step, 6 digits, SHA-1), compatible with Google and Microsoft Authenticator.</summary>
public class TotpService : ITotpService
{
    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public string GenerateSecret() => ToBase32(RandomNumberGenerator.GetBytes(20));

    public bool Verify(string base32Secret, string code, DateTimeOffset now)
    {
        code = new string((code ?? "").Where(char.IsDigit).ToArray());
        if (code.Length != 6) return false;
        var key = FromBase32(base32Secret);
        var step = now.ToUnixTimeSeconds() / 30;
        for (var drift = -1; drift <= 1; drift++)
            if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Compute(key, step + drift)), Encoding.ASCII.GetBytes(code)))
                return true;
        return false;
    }

    public static string Compute(byte[] key, long step)
    {
        var counter = BitConverter.GetBytes(step);
        if (BitConverter.IsLittleEndian) Array.Reverse(counter);
        var hash = HMACSHA1.HashData(key, counter);
        var offset = hash[^1] & 0x0F;
        var binary = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (binary % 1_000_000).ToString("D6");
    }

    public string BuildOtpAuthUri(string base32Secret, string accountName) =>
        $"otpauth://totp/{Uri.EscapeDataString("Sureshot MDRT:" + accountName)}?secret={base32Secret}&issuer={Uri.EscapeDataString("Sureshot MDRT")}&digits=6&period=30";

    public static string ToBase32(byte[] data)
    {
        var sb = new StringBuilder();
        int buffer = 0, bits = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5) { sb.Append(Base32Alphabet[(buffer >> (bits - 5)) & 31]); bits -= 5; }
        }
        if (bits > 0) sb.Append(Base32Alphabet[(buffer << (5 - bits)) & 31]);
        return sb.ToString();
    }

    public static byte[] FromBase32(string s)
    {
        s = s.TrimEnd('=').ToUpperInvariant();
        var output = new List<byte>();
        int buffer = 0, bits = 0;
        foreach (var c in s)
        {
            var v = Base32Alphabet.IndexOf(c);
            if (v < 0) throw new FormatException("Invalid base32.");
            buffer = (buffer << 5) | v;
            bits += 5;
            if (bits >= 8) { output.Add((byte)((buffer >> (bits - 8)) & 0xFF)); bits -= 8; }
        }
        return output.ToArray();
    }
}

public class TokenService(IOptions<JwtOptions> options, IClock clock) : ITokenService
{
    private readonly JwtOptions _o = options.Value;
    private readonly JwtSecurityTokenHandler _handler = new() { MapInboundClaims = false };

    public string CreateAccessToken(User user, bool mfaVerified, Guid sessionFamilyId, out DateTimeOffset expiresAt)
    {
        var now = clock.UtcNow;
        expiresAt = now.AddMinutes(_o.AccessTokenMinutes);
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new Claim(SureshotClaims.SecurityStamp, user.SecurityStamp.ToString()),
            new Claim(SureshotClaims.Mfa, mfaVerified ? "1" : "0"),
            new Claim(SureshotClaims.Session, sessionFamilyId.ToString()),
            new Claim(SureshotClaims.Purpose, "access"),
        };
        return Write(claims, now, expiresAt);
    }

    public string CreateMfaChallengeToken(Guid userId)
    {
        var now = clock.UtcNow;
        return Write(new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new Claim(SureshotClaims.Purpose, "mfa_challenge"),
        }, now, now.AddMinutes(5));
    }

    public Guid? ValidateMfaChallengeToken(string token)
    {
        try
        {
            var principal = _handler.ValidateToken(token, ValidationParameters(_o), out _);
            if (principal.FindFirst(SureshotClaims.Purpose)?.Value != "mfa_challenge") return null;
            return Guid.TryParse(principal.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var id) ? id : null;
        }
        catch (Exception ex) when (ex is SecurityTokenException or ArgumentException)
        {
            return null;
        }
    }

    public string GenerateRefreshToken() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

    public string HashRefreshToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private string Write(IEnumerable<Claim> claims, DateTimeOffset now, DateTimeOffset expires)
    {
        var token = new JwtSecurityToken(_o.Issuer, _o.Audience, claims, now.UtcDateTime, expires.UtcDateTime,
            new SigningCredentials(_o.GetKey(), SecurityAlgorithms.HmacSha256));
        return _handler.WriteToken(token);
    }

    public static TokenValidationParameters ValidationParameters(JwtOptions o) => new()
    {
        ValidIssuer = o.Issuer,
        ValidAudience = o.Audience,
        IssuerSigningKey = o.GetKey(),
        ValidateIssuerSigningKey = true,
        ValidateLifetime = true,
        ClockSkew = TimeSpan.FromSeconds(30),
        NameClaimType = JwtRegisteredClaimNames.Sub,
        ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 },
    };
}
