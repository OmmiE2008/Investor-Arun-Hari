using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Common;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Platform;

namespace Sureshot.Application.Auth;

public record LoginRequest(string Identifier, string Password, string? Locale, string? DeviceName);
public record SessionResponse(
    string Status, // "ok" or "mfa_required"
    string? AccessToken, DateTimeOffset? AccessTokenExpiresAt,
    string? RefreshToken, DateTimeOffset? RefreshTokenExpiresAt,
    string? MfaToken, string? NextStep);
public record MfaSetupResponse(string Secret, string OtpAuthUri);

public class AuthService(
    IAppDbContext db,
    IPasswordService passwords,
    ITokenService tokens,
    ITotpService totp,
    ISecretProtector protector,
    IClock clock,
    ICurrentUser current,
    SettingsService settings,
    OnboardingService onboarding,
    AccessService access,
    AuditService audit)
{
    public static readonly TimeSpan RotationGrace = TimeSpan.FromSeconds(60);

    // Used to make a sign-in for an unknown identifier take as long as a real one.
    private static string? _dummyHash;

    public async Task<SessionResponse> LoginAsync(LoginRequest req, CancellationToken ct = default)
    {
        var now = clock.UtcNow;
        var parsed = Identifiers.Parse(req.Identifier);
        User? user = null;
        if (parsed is { } p)
        {
            user = p.Type switch
            {
                IdentifierType.Mobile => await db.Users.FirstOrDefaultAsync(u => u.MobileE164 == p.Value, ct),
                IdentifierType.Email => await db.Users.FirstOrDefaultAsync(u => u.Email == p.Value, ct),
                _ => await db.Users.FirstOrDefaultAsync(u => u.LoginId == p.Value, ct),
            };
        }

        if (user is null)
        {
            _dummyHash ??= passwords.Hash(Guid.NewGuid().ToString());
            passwords.Verify(_dummyHash, req.Password ?? "");
            await LogAsync(null, req.Identifier, false, "unknown_identifier", ct);
            throw InvalidCredentials();
        }

        if (user.LockedUntil is { } until && until > now)
        {
            await LogAsync(user.Id, req.Identifier, false, "locked", ct);
            throw AppException.Locked($"Too many failed attempts. Try again after {until:HH:mm} UTC or ask an admin to unlock.");
        }

        if (!passwords.Verify(user.PasswordHash, req.Password ?? ""))
        {
            await RegisterFailureAsync(user, now, ct);
            await LogAsync(user.Id, req.Identifier, false, "bad_password", ct);
            throw InvalidCredentials();
        }

        if (user.Status is UserStatus.Suspended or UserStatus.Deactivated)
        {
            await LogAsync(user.Id, req.Identifier, false, "disabled", ct);
            throw AppException.Forbidden("auth.account_disabled", "This account is not active. Contact your programme admin.");
        }

        if (user.MustChangePassword && user.TemporaryPasswordExpiresAt is { } exp && exp < now)
        {
            await LogAsync(user.Id, req.Identifier, false, "temp_password_expired", ct);
            throw AppException.Forbidden("auth.temp_password_expired", "Your temporary password has expired. Ask your programme admin to reset it.");
        }

        user.FailedLoginCount = 0;
        user.FirstFailedLoginAt = null;
        user.LockedUntil = null;
        if (!string.IsNullOrWhiteSpace(req.Locale) && await db.Languages.AnyAsync(l => l.Code == req.Locale && l.IsEnabled, ct))
            user.Locale = req.Locale!;

        if (user.MfaEnabled)
        {
            await LogAsync(user.Id, req.Identifier, true, "password_ok_mfa_pending", ct);
            return new SessionResponse("mfa_required", null, null, null, null, tokens.CreateMfaChallengeToken(user.Id), null);
        }

        user.LastLoginAt = now;
        await LogAsync(user.Id, req.Identifier, true, "ok", ct);
        await AlertNewDeviceAsync(user, req.DeviceName, ct);
        return await IssueSessionAsync(user, mfaVerified: false, familyId: null, req.DeviceName, ct);
    }

    public async Task<SessionResponse> VerifyMfaAsync(string mfaToken, string code, string? deviceName, CancellationToken ct = default)
    {
        var userId = tokens.ValidateMfaChallengeToken(mfaToken) ?? throw AppException.Unauthorized("auth.mfa_token_invalid", "Sign-in step expired. Start again.");
        var user = await db.Users.FirstAsync(u => u.Id == userId, ct);
        var now = clock.UtcNow;
        if (user.LockedUntil is { } until && until > now) throw AppException.Locked("Too many failed attempts.");
        if (!user.MfaEnabled || user.MfaSecretProtected is null || !totp.Verify(protector.Unprotect(user.MfaSecretProtected), code, now))
        {
            await RegisterFailureAsync(user, now, ct);
            await LogAsync(user.Id, user.LoginId ?? user.Email ?? "", false, "bad_mfa_code", ct);
            throw AppException.Unauthorized("auth.mfa_invalid", "That code is not valid.");
        }
        user.FailedLoginCount = 0;
        user.LastLoginAt = now;
        await LogAsync(user.Id, user.LoginId ?? user.Email ?? "", true, "ok_mfa", ct);
        await AlertNewDeviceAsync(user, deviceName, ct);
        return await IssueSessionAsync(user, mfaVerified: true, familyId: null, deviceName, ct);
    }

    public async Task<SessionResponse> RefreshAsync(string refreshToken, CancellationToken ct = default)
    {
        var now = clock.UtcNow;
        var hash = tokens.HashRefreshToken(refreshToken ?? "");
        var row = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct)
                  ?? throw AppException.Unauthorized("auth.refresh_invalid", "Session expired. Sign in again.");

        // A token rotated moments ago is presented again when a response was lost (page closed mid-request,
        // mobile network drop) or two tabs refreshed together. Within this short window, continue the session
        // instead of treating it as theft. Outside it, or for any other revocation, end the device session.
        if (row.RevokedAt is { } revokedAt && row.RevokedReason == "rotated" && now - revokedAt <= RotationGrace)
        {
            var graceUser = await db.Users.FirstAsync(u => u.Id == row.UserId, ct);
            if (graceUser.Status is UserStatus.Suspended or UserStatus.Deactivated)
                throw AppException.Unauthorized("auth.account_disabled", "This account is not active.");
            if (await db.RefreshTokens.AnyAsync(t => t.FamilyId == row.FamilyId && t.RevokedAt == null && t.ExpiresAt > now, ct))
                return await IssueSessionAsync(graceUser, row.MfaVerified, row.FamilyId, row.DeviceName, ct);
        }

        if (row.RevokedAt is not null)
        {
            // An old token was presented again: assume it was stolen and end the whole device session.
            await RevokeFamilyAsync(row.FamilyId, "reuse_detected", ct);
            audit.Record("auth.refresh_reuse", "user", row.UserId, "Revoked refresh token presented again; device session revoked", actorOverride: row.UserId);
            await db.SaveChangesAsync(ct);
            throw AppException.Unauthorized("auth.refresh_reused", "Session ended for security. Sign in again.");
        }
        if (row.ExpiresAt <= now) throw AppException.Unauthorized("auth.refresh_expired", "Session expired. Sign in again.");

        var user = await db.Users.FirstAsync(u => u.Id == row.UserId, ct);
        if (user.Status is UserStatus.Suspended or UserStatus.Deactivated)
            throw AppException.Unauthorized("auth.account_disabled", "This account is not active.");

        row.RevokedAt = now;
        row.RevokedReason = "rotated";
        var session = await IssueSessionAsync(user, row.MfaVerified, row.FamilyId, row.DeviceName, ct, replaced: row);
        return session;
    }

    public async Task LogoutAsync(string refreshToken, CancellationToken ct = default)
    {
        var hash = tokens.HashRefreshToken(refreshToken ?? "");
        var row = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (row is null) return;
        await RevokeFamilyAsync(row.FamilyId, "logout", ct);
        await db.SaveChangesAsync(ct);
    }

    public async Task<SessionResponse> ChangePasswordAsync(string currentPassword, string newPassword, Guid sessionFamilyId, bool mfaVerified, CancellationToken ct = default)
    {
        var user = await db.Users.FirstAsync(u => u.Id == current.RequireUserId(), ct);
        if (!passwords.Verify(user.PasswordHash, currentPassword ?? ""))
            throw AppException.Validation("password.current_wrong", "Current password is not correct.");
        if (currentPassword == newPassword)
            throw AppException.Validation("password.unchanged", "Choose a password different from the current one.");
        var errors = PasswordPolicy.Validate(newPassword, user.MobileE164, user.Email, user.LoginId);
        if (errors.Count > 0) throw AppException.Validation("password.invalid", "Password does not meet the rules.", errors);

        var wasFirstLogin = user.MustChangePassword;
        user.PasswordHash = passwords.Hash(newPassword);
        user.MustChangePassword = false;
        user.TemporaryPasswordExpiresAt = null;
        user.PasswordChangedAt = clock.UtcNow;
        user.SecurityStamp++;
        if (user.Status == UserStatus.Invited) user.Status = UserStatus.Active;

        // End every other device session; this one continues with fresh tokens.
        var others = await db.RefreshTokens.Where(t => t.UserId == user.Id && t.FamilyId != sessionFamilyId && t.RevokedAt == null).ToListAsync(ct);
        foreach (var t in others) { t.RevokedAt = clock.UtcNow; t.RevokedReason = "password_changed"; }
        var mine = await db.RefreshTokens.Where(t => t.FamilyId == sessionFamilyId && t.RevokedAt == null).ToListAsync(ct);
        foreach (var t in mine) { t.RevokedAt = clock.UtcNow; t.RevokedReason = "rotated"; }

        audit.Record(wasFirstLogin ? "auth.first_password_set" : "auth.password_changed", "user", user.Id);
        return await IssueSessionAsync(user, mfaVerified, sessionFamilyId, null, ct);
    }

    public async Task<MfaSetupResponse> BeginMfaSetupAsync(CancellationToken ct = default)
    {
        var user = await db.Users.FirstAsync(u => u.Id == current.RequireUserId(), ct);
        if (user.MfaEnabled) throw AppException.Conflict("mfa.already_enabled", "Authenticator is already set up. Ask a Super Admin to reset it.");
        // Reuse a pending secret so opening the setup screen twice does not invalidate the first QR code.
        string secret;
        if (user.MfaSecretProtected is not null) secret = protector.Unprotect(user.MfaSecretProtected);
        else
        {
            secret = totp.GenerateSecret();
            user.MfaSecretProtected = protector.Protect(secret);
            await db.SaveChangesAsync(ct);
        }
        var account = user.Email ?? user.LoginId ?? user.MobileE164 ?? user.Id.ToString();
        return new MfaSetupResponse(secret, totp.BuildOtpAuthUri(secret, account));
    }

    public async Task<SessionResponse> EnableMfaAsync(string code, Guid sessionFamilyId, CancellationToken ct = default)
    {
        var user = await db.Users.FirstAsync(u => u.Id == current.RequireUserId(), ct);
        if (user.MfaEnabled) throw AppException.Conflict("mfa.already_enabled", "Authenticator is already set up.");
        if (user.MfaSecretProtected is null) throw AppException.Validation("mfa.not_started", "Start authenticator setup first.");
        if (!totp.Verify(protector.Unprotect(user.MfaSecretProtected), code, clock.UtcNow))
            throw AppException.Validation("mfa.invalid", "That code is not valid. Check the time on your phone and try again.");
        user.MfaEnabled = true;
        user.SecurityStamp++;
        audit.Record("auth.mfa_enabled", "user", user.Id);
        var mine = await db.RefreshTokens.Where(t => t.FamilyId == sessionFamilyId && t.RevokedAt == null).ToListAsync(ct);
        foreach (var t in mine) { t.RevokedAt = clock.UtcNow; t.RevokedReason = "rotated"; }
        return await IssueSessionAsync(user, mfaVerified: true, sessionFamilyId, null, ct);
    }

    /// <summary>Checks an authenticator code for a sensitive action such as changing roles.</summary>
    public async Task RequireFreshMfaAsync(string? code, CancellationToken ct = default)
    {
        var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == current.RequireUserId(), ct);
        if (!user.MfaEnabled || user.MfaSecretProtected is null)
            throw AppException.Forbidden("mfa.required", "Set up an authenticator before doing this.");
        if (string.IsNullOrWhiteSpace(code) || !totp.Verify(protector.Unprotect(user.MfaSecretProtected), code, clock.UtcNow))
            throw AppException.Forbidden("mfa.reverify_failed", "Enter a current authenticator code to confirm this change.");
    }

    private async Task<SessionResponse> IssueSessionAsync(User user, bool mfaVerified, Guid? familyId, string? deviceName, CancellationToken ct, RefreshToken? replaced = null)
    {
        var now = clock.UtcNow;
        var family = familyId ?? Guid.CreateVersion7();
        var refreshDays = await settings.GetIntAsync("auth.refresh_token_days", ct);
        var refresh = tokens.GenerateRefreshToken();
        var row = new RefreshToken
        {
            UserId = user.Id,
            FamilyId = family,
            TokenHash = tokens.HashRefreshToken(refresh),
            DeviceName = deviceName is { Length: > 100 } ? deviceName[..100] : deviceName,
            CreatedAt = now,
            ExpiresAt = now.AddDays(refreshDays),
            MfaVerified = mfaVerified,
        };
        db.RefreshTokens.Add(row);
        if (replaced is not null) replaced.ReplacedById = row.Id;
        await db.SaveChangesAsync(ct);

        var access = tokens.CreateAccessToken(user, mfaVerified, family, out var accessExp);
        var next = await onboarding.GetNextStepAsync(user, ct);
        return new SessionResponse("ok", access, accessExp, refresh, row.ExpiresAt, null, ToWire(next));
    }

    public static string ToWire(OnboardingStep step) => step switch
    {
        OnboardingStep.ChangePassword => "change_password",
        OnboardingStep.MfaSetup => "mfa_setup",
        OnboardingStep.Consent => "consent",
        OnboardingStep.Profile => "profile",
        _ => "complete",
    };

    private async Task RegisterFailureAsync(User user, DateTimeOffset now, CancellationToken ct)
    {
        var threshold = await settings.GetIntAsync("auth.lockout_threshold", ct);
        var window = await settings.GetIntAsync("auth.lockout_window_minutes", ct);
        var lockMinutes = await settings.GetIntAsync("auth.lockout_minutes", ct);
        if (user.FirstFailedLoginAt is null || now - user.FirstFailedLoginAt > TimeSpan.FromMinutes(window))
        {
            user.FirstFailedLoginAt = now;
            user.FailedLoginCount = 0;
        }
        user.FailedLoginCount++;
        if (user.FailedLoginCount >= threshold)
        {
            user.LockedUntil = now.AddMinutes(lockMinutes);
            user.FailedLoginCount = 0;
            user.FirstFailedLoginAt = null;
            audit.Record("auth.locked", "user", user.Id, $"{threshold} failed attempts in {window} minutes", actorOverride: user.Id);
        }
    }

    private async Task RevokeFamilyAsync(Guid familyId, string reason, CancellationToken ct)
    {
        var rows = await db.RefreshTokens.Where(t => t.FamilyId == familyId && t.RevokedAt == null).ToListAsync(ct);
        foreach (var r in rows) { r.RevokedAt = clock.UtcNow; r.RevokedReason = reason; }
    }

    /// <summary>
    /// Tells the user when their account signs in from a device it has not used before (not on the very first sign-in),
    /// with the time and network address, so an unexpected sign-in can be reported and the session ended from Devices.
    /// </summary>
    private async Task AlertNewDeviceAsync(User user, string? deviceName, CancellationToken ct)
    {
        var name = string.IsNullOrWhiteSpace(deviceName) ? "Unknown device" : deviceName.Length > 100 ? deviceName[..100] : deviceName;
        if (!await db.RefreshTokens.AnyAsync(t => t.UserId == user.Id, ct)) return;
        if (await db.RefreshTokens.AnyAsync(t => t.UserId == user.Id && (t.DeviceName ?? "Unknown device") == name, ct)) return;
        var at = clock.UtcNow;
        db.Notifications.Add(new Sureshot.Domain.Daily.Notification
        {
            UserId = user.Id, Kind = "security", Title = "New sign-in to your account",
            Body = $"Signed in on {name} at {at:yyyy-MM-dd HH:mm} UTC{(current.IpAddress is { } ip ? $" from {ip}" : "")}. If this wasn't you, sign that device out in Devices and change your password.",
            Link = "/more/devices", CreatedAt = at,
        });
        audit.Record("auth.new_device", "user", user.Id, after: new { device = name }, actorOverride: user.Id);
        await db.SaveChangesAsync(ct);
    }

    private async Task LogAsync(Guid? userId, string identifier, bool ok, string reason, CancellationToken ct)
    {
        db.LoginEvents.Add(new LoginEvent
        {
            UserId = userId,
            IdentifierTried = identifier.Length > 120 ? identifier[..120] : identifier,
            Succeeded = ok,
            Reason = reason,
            IpAddress = current.IpAddress,
            At = clock.UtcNow,
        });
        await db.SaveChangesAsync(ct);
    }

    private static AppException InvalidCredentials() =>
        AppException.Unauthorized("auth.invalid_credentials", "Mobile number, email or login ID, or password, is not correct.");
}
