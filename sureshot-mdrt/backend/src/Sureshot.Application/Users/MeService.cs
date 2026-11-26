using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Domain.Identity;

namespace Sureshot.Application.Users;

public record MeResponse(
    Guid Id, string FullName, string Kind, string Status, string Locale,
    string? Mobile, string? Email, string? LoginId,
    bool MfaEnabled, string NextStep, IReadOnlyList<string> Permissions, IReadOnlyList<string> Roles,
    ProfileDto? Profile, CohortSummary? Cohort, IReadOnlyList<string> EnabledFeatures);
public record ProfileDto(string? City, string? State, string? AgencyCode, string? Branch, string? Division, DateOnly? DateOfBirth, int? YearsAsAgent, bool Completed);
public record UpdateProfileRequest(string? FullName, string? City, string? State, string? AgencyCode, string? Branch, string? Division, DateOnly? DateOfBirth, int? YearsAsAgent);
public record CohortSummary(Guid Id, string Name, DateOnly? Day1Date, TimeOnly Day1Time, DateOnly? EndDate, string TimeZone, int? ProgrammeDay);

public class MeService(IAppDbContext db, ICurrentUser current, IClock clock, OnboardingService onboarding, AccessService access, AuditService audit)
{
    public async Task<MeResponse> GetAsync(CancellationToken ct = default)
    {
        var id = current.RequireUserId();
        var user = await db.Users.AsNoTracking().Include(u => u.Roles).ThenInclude(r => r.Role).FirstAsync(u => u.Id == id, ct);
        var profile = await db.AgentProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == id, ct);
        var enrolment = await db.Enrolments.AsNoTracking().Include(e => e.Cohort)
            .Where(e => e.UserId == id).OrderByDescending(e => e.EnrolledAt).FirstOrDefaultAsync(ct);
        var grants = await access.GetGrantsAsync(id, ct);
        var next = await onboarding.GetNextStepAsync(user, ct);
        var features = await db.FeatureFlags.AsNoTracking().Where(f => f.IsEnabled).Select(f => f.Key).ToListAsync(ct);

        CohortSummary? cohort = null;
        if (enrolment?.Cohort is { } c)
        {
            int? day = null;
            if (c.Day1Date is { } d1)
            {
                var tz = TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone);
                var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.UtcNow, tz).DateTime);
                var n = today.DayNumber - d1.DayNumber + 1;
                day = n >= 1 && n <= c.ProgrammeLengthDays ? n : null;
            }
            cohort = new CohortSummary(c.Id, c.Name, c.Day1Date, c.Day1Time, c.EndDate, c.TimeZone, day);
        }

        return new MeResponse(user.Id, user.FullName, user.Kind.ToString(), user.Status.ToString(), user.Locale,
            user.MobileE164, user.Email, user.LoginId, user.MfaEnabled, AuthService.ToWire(next),
            grants.Select(g => g.Permission).Distinct().Order().ToList(),
            user.Roles.Select(r => r.Role!.Code).Distinct().ToList(),
            profile is null ? null : ToDto(profile), cohort, features);
    }

    public async Task SetLanguageAsync(string locale, CancellationToken ct = default)
    {
        if (!await db.Languages.AnyAsync(l => l.Code == locale && l.IsEnabled, ct))
            throw AppException.Validation("language.unavailable", "That language is not available yet.");
        var user = await db.Users.FirstAsync(u => u.Id == current.RequireUserId(), ct);
        user.Locale = locale;
        await db.SaveChangesAsync(ct);
    }

    public async Task<ProfileDto> UpdateProfileAsync(UpdateProfileRequest req, CancellationToken ct = default)
    {
        var id = current.RequireUserId();
        var user = await db.Users.FirstAsync(u => u.Id == id, ct);
        if (user.Kind != UserKind.Agent) throw AppException.Forbidden("profile.agents_only", "Only agents have a programme profile.");

        var errors = new Dictionary<string, string>();
        var name = req.FullName?.Trim();
        if (name is not null && (name.Length < 2 || name.Length > 120)) errors["fullName"] = "Enter your full name (2 to 120 characters).";
        if (string.IsNullOrWhiteSpace(req.City)) errors["city"] = "City is required.";
        if (string.IsNullOrWhiteSpace(req.AgencyCode)) errors["agencyCode"] = "LIC agency code is required.";
        if (req.AgencyCode is { Length: > 30 }) errors["agencyCode"] = "Agency code is too long.";
        if (req.YearsAsAgent is < 0 or > 70) errors["yearsAsAgent"] = "Enter years between 0 and 70.";
        if (req.DateOfBirth is { } dob && (dob > DateOnly.FromDateTime(clock.UtcNow.Date).AddYears(-18) || dob.Year < 1930))
            errors["dateOfBirth"] = "Enter a valid date of birth (18 or older).";
        if (errors.Count > 0) throw AppException.Validation("profile.invalid", "Please correct the highlighted fields.", errors);

        var profile = await db.AgentProfiles.FirstOrDefaultAsync(p => p.UserId == id, ct);
        if (profile is null)
        {
            profile = new AgentProfile { UserId = id };
            db.AgentProfiles.Add(profile);
        }
        if (name is not null) user.FullName = name;
        profile.City = Clean(req.City);
        profile.State = Clean(req.State);
        profile.AgencyCode = Clean(req.AgencyCode);
        profile.Branch = Clean(req.Branch);
        profile.Division = Clean(req.Division);
        profile.DateOfBirth = req.DateOfBirth;
        profile.YearsAsAgent = req.YearsAsAgent;
        profile.UpdatedAt = clock.UtcNow;
        profile.CompletedAt ??= clock.UtcNow;
        audit.Record("profile.updated", "agent_profile", id);
        await db.SaveChangesAsync(ct);
        return ToDto(profile);
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(s.Trim().Length, 120)];

    internal static ProfileDto ToDto(AgentProfile p) =>
        new(p.City, p.State, p.AgencyCode, p.Branch, p.Division, p.DateOfBirth, p.YearsAsAgent, p.CompletedAt != null);
}
