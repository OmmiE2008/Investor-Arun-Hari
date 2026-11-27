using Sureshot.Api.Infrastructure;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Application.Platform;
using Sureshot.Application.Programme;
using Sureshot.Application.Users;
using Sureshot.Domain.Identity;

namespace Sureshot.Api.Endpoints;

public record FlagRequest(bool Enabled, string? Reason);
public record SettingRequest(string Value, string? Reason);
public record EnabledRequest(bool Enabled);
public record RevokeRoleRequest(string? MfaCode, string? Reason);
public record NoteRequest(string? Note);

public static class AdminEndpoints
{
    public static void MapAdmin(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/v1/admin").WithTags("Admin").RequireStep(OnboardingStep.Complete);

        // Agents
        admin.MapGet("/agents", (string? search, UserStatus? status, Guid? cohortId, int? page, int? pageSize, UserAdminService svc, CancellationToken ct) =>
            svc.ListAgentsAsync(search, status, cohortId, page ?? 1, pageSize ?? 50, ct));
        admin.MapGet("/agents/{id:guid}", (Guid id, UserAdminService svc, CancellationToken ct) => svc.GetAgentAsync(id, ct));
        admin.MapPost("/agents", (CreateAgentRequest req, UserAdminService svc, CancellationToken ct) => svc.CreateAgentAsync(req, ct));
        admin.MapPost("/users/import", async (IFormFile file, bool? dryRun, ImportService svc, CancellationToken ct) =>
        {
            await using var stream = file.OpenReadStream();
            return await svc.ImportAgentsAsync(stream, file.FileName, dryRun ?? true, ct);
        }).DisableAntiforgery();
        admin.MapGet("/users/import/template", () =>
            Results.File(System.Text.Encoding.UTF8.GetBytes(string.Join(",", ImportService.TemplateColumns) + "\nAsha Verma,9876543210,asha@example.com,,DEMO,Pune,LIC12345,hi\n"),
                "text/csv", "sureshot-agent-import-template.csv"));

        // Any user (agent or staff)
        admin.MapGet("/staff", (RoleService svc, CancellationToken ct) => svc.ListStaffAsync(ct));
        admin.MapPost("/staff", (CreateStaffRequest req, UserAdminService svc, CancellationToken ct) => svc.CreateStaffAsync(req, ct));
        admin.MapPatch("/users/{id:guid}/status", async (Guid id, ChangeStatusRequest req, UserAdminService svc, CancellationToken ct) =>
        {
            await svc.ChangeStatusAsync(id, req, ct);
            return Results.NoContent();
        });
        admin.MapPost("/users/{id:guid}/reset-password", (Guid id, ReasonRequest req, UserAdminService svc, CancellationToken ct) => svc.ResetPasswordAsync(id, req.Reason, ct));
        admin.MapPost("/users/{id:guid}/unlock", async (Guid id, ReasonRequest req, UserAdminService svc, CancellationToken ct) =>
        {
            await svc.UnlockAsync(id, req.Reason, ct);
            return Results.NoContent();
        });
        admin.MapPost("/users/{id:guid}/reset-mfa", async (Guid id, ReasonRequest req, UserAdminService svc, CancellationToken ct) =>
        {
            await svc.ResetMfaAsync(id, req.Reason, ct);
            return Results.NoContent();
        });

        // Roles
        admin.MapGet("/roles", (RoleService svc, CancellationToken ct) => svc.ListAsync(ct));
        admin.MapGet("/permissions", () => Permissions.All);
        admin.MapPost("/roles", (SaveRoleRequest req, RoleService svc, CancellationToken ct) => svc.SaveAsync(null, req, ct));
        admin.MapPut("/roles/{id:guid}", (Guid id, SaveRoleRequest req, RoleService svc, CancellationToken ct) => svc.SaveAsync(id, req, ct));
        admin.MapGet("/users/{id:guid}/roles", (Guid id, RoleService svc, CancellationToken ct) => svc.GetUserRolesAsync(id, ct));
        admin.MapPost("/users/{id:guid}/roles", (Guid id, AssignRoleRequest req, RoleService svc, CancellationToken ct) => svc.AssignAsync(id, req, ct));
        admin.MapPost("/users/{id:guid}/roles/{userRoleId:guid}/revoke", async (Guid id, Guid userRoleId, RevokeRoleRequest req, RoleService svc, CancellationToken ct) =>
        {
            await svc.RevokeAsync(id, userRoleId, req.MfaCode, req.Reason, ct);
            return Results.NoContent();
        });
        admin.MapPost("/staff/{id:guid}/agents", async (Guid id, AssignAgentRequest req, RoleService svc, CancellationToken ct) =>
        {
            await svc.AssignAgentAsync(id, req, ct);
            return Results.NoContent();
        });

        // Access requests
        admin.MapGet("/access-requests", (AccessRequestStatus? status, AccessRequestService svc, CancellationToken ct) => svc.ListAsync(status, ct));
        admin.MapPost("/access-requests/{id:guid}/approve", (Guid id, NoteRequest req, AccessRequestService svc, CancellationToken ct) => svc.ApproveAsync(id, req.Note, ct));
        admin.MapPost("/access-requests/{id:guid}/reject", async (Guid id, ReasonRequest req, AccessRequestService svc, CancellationToken ct) =>
        {
            await svc.RejectAsync(id, req.Reason, ct);
            return Results.NoContent();
        });

        // Cohorts
        admin.MapGet("/cohorts", (CohortService svc, CancellationToken ct) => svc.ListAsync(ct));
        admin.MapPost("/cohorts", (SaveCohortRequest req, CohortService svc, CancellationToken ct) => svc.CreateAsync(req, ct));
        admin.MapPut("/cohorts/{id:guid}", (Guid id, SaveCohortRequest req, CohortService svc, CancellationToken ct) => svc.UpdateAsync(id, req, ct));
        admin.MapPost("/cohorts/{id:guid}/invite-code", async (Guid id, CohortService svc, CancellationToken ct) => new { inviteCode = await svc.RotateInviteCodeAsync(id, ct) });

        // Platform
        admin.MapGet("/feature-flags", (PlatformService svc, CancellationToken ct) => svc.ListFlagsAsync(ct));
        admin.MapPut("/feature-flags/{key}", async (string key, FlagRequest req, PlatformService svc, CancellationToken ct) =>
        {
            await svc.SetFlagAsync(key, req.Enabled, req.Reason, ct);
            return Results.NoContent();
        });
        admin.MapGet("/settings", (PlatformService svc, CancellationToken ct) => svc.ListSettingsAsync(ct));
        admin.MapPut("/settings/{key}", async (string key, SettingRequest req, PlatformService svc, CancellationToken ct) =>
        {
            await svc.SaveSettingAsync(key, req.Value, req.Reason, ct);
            return Results.NoContent();
        });
        admin.MapGet("/languages", (PlatformService svc, CancellationToken ct) => svc.AllLanguagesAsync(ct));
        admin.MapPut("/languages/{code}", async (string code, EnabledRequest req, PlatformService svc, CancellationToken ct) =>
        {
            await svc.SetLanguageEnabledAsync(code, req.Enabled, ct);
            return Results.NoContent();
        });
        admin.MapGet("/translations", (string? locale, string? search, PlatformService svc, CancellationToken ct) => svc.ListTranslationsAsync(locale, search, ct));
        admin.MapPost("/translations", (SaveTranslationRequest req, PlatformService svc, CancellationToken ct) => svc.SaveTranslationAsync(req, ct));
        admin.MapPost("/consent-documents", async (PublishConsentRequest req, ConsentService svc, AccessService access, ICurrentUser cu, CancellationToken ct) =>
        {
            await access.RequirePermissionAsync(cu.RequireUserId(), Permissions.ConsentManage, ct);
            return new { version = await svc.PublishAsync(req, ct) };
        });
        admin.MapGet("/audit", (string? action, string? entityType, string? entityId, int? page, int? pageSize, PlatformService svc, CancellationToken ct) =>
            svc.QueryAuditAsync(action, entityType, entityId, page ?? 1, pageSize ?? 50, ct));
    }
}
