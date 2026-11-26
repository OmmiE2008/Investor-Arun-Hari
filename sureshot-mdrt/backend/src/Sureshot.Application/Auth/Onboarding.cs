using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Common;
using Sureshot.Domain.Identity;

namespace Sureshot.Application.Auth;

/// <summary>Steps a signed-in user must finish, in order, before reaching programme data.</summary>
public enum OnboardingStep
{
    ChangePassword = 0,
    MfaSetup = 1,
    Consent = 2,
    Profile = 3,
    Complete = 4,
}

public class OnboardingService(IAppDbContext db, AccessService access)
{
    public async Task<OnboardingStep> GetNextStepAsync(User user, CancellationToken ct = default)
    {
        if (user.MustChangePassword) return OnboardingStep.ChangePassword;
        if (!user.MfaEnabled && await access.RequiresMfaAsync(user.Id, ct)) return OnboardingStep.MfaSetup;
        if (await HasPendingConsentAsync(user, ct)) return OnboardingStep.Consent;
        if (user.Kind == UserKind.Agent)
        {
            var profileDone = await db.AgentProfiles.AnyAsync(p => p.UserId == user.Id && p.CompletedAt != null, ct);
            if (!profileDone) return OnboardingStep.Profile;
        }
        return OnboardingStep.Complete;
    }

    private async Task<bool> HasPendingConsentAsync(User user, CancellationToken ct)
    {
        var required = await ConsentService.CurrentRequiredKeysAsync(db, ct);
        if (required.Count == 0) return false;
        var accepted = await db.ConsentAcceptances
            .Where(a => a.UserId == user.Id && a.Accepted)
            .Select(a => new { a.DocumentKey, a.Version })
            .ToListAsync(ct);
        return required.Any(r => !accepted.Any(a => a.DocumentKey == r.Key && a.Version == r.Version));
    }
}
