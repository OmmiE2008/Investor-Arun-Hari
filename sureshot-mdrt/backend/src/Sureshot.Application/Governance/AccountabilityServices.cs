using Microsoft.EntityFrameworkCore;
using Sureshot.Application.Auth;
using Sureshot.Application.Common;
using Sureshot.Domain.Governance;
using Sureshot.Domain.Identity;
using Sureshot.Domain.Platform;

namespace Sureshot.Application.Governance;

// ---------- Policies ----------

public record PolicyDto(Guid Id, string Code, int Version, string Name, string Trigger, string EvidenceRequired, ConsequenceType Consequence, List<string> Actions,
    decimal? Amount, string? AmountFormula, decimal? MaxLiability, int NoticePeriodDays, int ResponseWindowDays, int AppealWindowDays, string AppealProcess,
    string FinalAuthority, bool LegallyReviewed, string? LegalReviewNote, DateOnly? EffectiveFrom, bool IsActive, DateTimeOffset? PublishedAt, bool? Accepted = null);
public record SavePolicyRequest(string Code, string Name, string Trigger, string EvidenceRequired, ConsequenceType Consequence, List<string>? Actions,
    decimal? Amount, string? AmountFormula, decimal? MaxLiability, int NoticePeriodDays, int ResponseWindowDays, int AppealWindowDays, string AppealProcess,
    string FinalAuthority, DateOnly? EffectiveFrom);
public record LegalReviewRequest(string Note);

public class PolicyService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit)
{
    public static readonly string[] NonMonetaryActions =
        { "reminder", "coaching", "warning", "mandatory_mentoring", "improvement_plan", "competition_disqualification", "programme_review" };

    public async Task<List<PolicyDto>> ListAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        if (!await access.HasPermissionAsync(me, Permissions.AccountabilityPolicies, ct) && !await access.HasPermissionAsync(me, Permissions.AccountabilityCases, ct)
            && !await access.HasPermissionAsync(me, Permissions.AuditorRead, ct))
            throw AppException.Forbidden();
        return (await db.AccountabilityPolicies.AsNoTracking().OrderBy(p => p.Code).ThenByDescending(p => p.Version).ToListAsync(ct)).Select(ToDto).ToList();
    }

    /// <summary>Published, active policies with whether this agent has accepted each one.</summary>
    public async Task<List<PolicyDto>> ForAgentAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var latest = await LatestPublishedAsync(ct);
        var accepted = await db.ConsentAcceptances.AsNoTracking().Where(a => a.UserId == me && a.Accepted && a.DocumentKey.StartsWith("policy."))
            .Select(a => new { a.DocumentKey, a.Version }).ToListAsync(ct);
        return latest.Select(p => ToDto(p) with { Accepted = accepted.Any(a => a.DocumentKey == p.ConsentKey && a.Version == p.Version) }).ToList();
    }

    private async Task<List<AccountabilityPolicy>> LatestPublishedAsync(CancellationToken ct)
    {
        var rows = await db.AccountabilityPolicies.AsNoTracking().Where(p => p.PublishedAt != null && p.IsActive).ToListAsync(ct);
        return rows.GroupBy(p => p.Code).Select(g => g.OrderByDescending(p => p.Version).First()).OrderBy(p => p.Name).ToList();
    }

    /// <summary>Creates a draft, or edits a draft. Editing a published policy creates the next version as a new draft.</summary>
    public async Task<PolicyDto> SaveAsync(SavePolicyRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.AccountabilityPolicies, ct);
        Validate(req);
        var code = req.Code.Trim().ToLowerInvariant();
        var latest = await db.AccountabilityPolicies.Where(p => p.Code == code).OrderByDescending(p => p.Version).FirstOrDefaultAsync(ct);
        AccountabilityPolicy p;
        if (latest is { PublishedAt: null }) p = latest;
        else
        {
            p = new AccountabilityPolicy { Code = code, Version = (latest?.Version ?? 0) + 1, CreatedAt = clock.UtcNow, CreatedBy = me };
            db.AccountabilityPolicies.Add(p);
        }
        var before = latest is null ? null : ToDto(latest);
        p.Name = req.Name.Trim(); p.Trigger = req.Trigger.Trim(); p.EvidenceRequired = req.EvidenceRequired.Trim(); p.Consequence = req.Consequence;
        p.Actions = (req.Actions ?? new()).Distinct().ToList(); p.Amount = req.Amount; p.AmountFormula = req.AmountFormula?.Trim(); p.MaxLiability = req.MaxLiability;
        p.NoticePeriodDays = req.NoticePeriodDays; p.ResponseWindowDays = req.ResponseWindowDays; p.AppealWindowDays = req.AppealWindowDays;
        p.AppealProcess = req.AppealProcess.Trim(); p.FinalAuthority = req.FinalAuthority.Trim(); p.EffectiveFrom = req.EffectiveFrom;
        // Any change to a monetary policy needs a fresh legal review.
        p.LegallyReviewed = false; p.LegalReviewNote = null; p.LegalReviewRecordedBy = null; p.LegalReviewRecordedAt = null;
        audit.Record("policy.saved", "accountability_policy", p.Id, before: before, after: new { p.Code, p.Version, p.Consequence, p.Amount, p.MaxLiability });
        await db.SaveChangesAsync(ct);
        return ToDto(p);
    }

    private static void Validate(SavePolicyRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Code) || !System.Text.RegularExpressions.Regex.IsMatch(r.Code.Trim(), "^[a-zA-Z0-9_]{2,40}$"))
            throw AppException.Validation("policy.code", "Use a short code of letters, numbers and underscores.");
        foreach (var (v, f) in new[] { (r.Name, "name"), (r.Trigger, "trigger"), (r.EvidenceRequired, "evidence"), (r.AppealProcess, "appeal process"), (r.FinalAuthority, "final authority") })
            if (string.IsNullOrWhiteSpace(v)) throw AppException.Validation("policy.required", $"The policy needs its {f}.");
        if (r.NoticePeriodDays < 0 || r.ResponseWindowDays < 1 || r.AppealWindowDays < 1)
            throw AppException.Validation("policy.windows", "The agent needs at least one day to respond and to appeal.");
        if (r.Actions?.Any(a => !NonMonetaryActions.Contains(a)) == true) throw AppException.Validation("policy.actions", "Unknown action.");
        if (r.Consequence == ConsequenceType.Monetary)
        {
            if (r.Amount is null && string.IsNullOrWhiteSpace(r.AmountFormula)) throw AppException.Validation("policy.amount", "Give the amount or how it is calculated.");
            if (r.MaxLiability is not > 0) throw AppException.Validation("policy.max", "A monetary policy needs a maximum liability.");
            if (r.Amount is { } a && (a <= 0 || a > r.MaxLiability)) throw AppException.Validation("policy.amount", "The amount must be above zero and within the maximum.");
        }
        else if (r.Actions is not { Count: > 0 }) throw AppException.Validation("policy.actions", "Pick at least one action.");
    }

    /// <summary>Records that legal counsel reviewed this version. Required before a monetary policy can be published.</summary>
    public async Task<PolicyDto> RecordLegalReviewAsync(Guid id, LegalReviewRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.AccountabilityPolicies, ct);
        var p = await db.AccountabilityPolicies.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Policy");
        if (p.PublishedAt is not null) throw AppException.Conflict("policy.published", "This version is already published.");
        if (string.IsNullOrWhiteSpace(req.Note) || req.Note.Trim().Length < 10) throw AppException.Validation("policy.legal_note", "Say who reviewed it and when (e.g. counsel's name and opinion date).");
        p.LegallyReviewed = true; p.LegalReviewNote = req.Note.Trim(); p.LegalReviewRecordedBy = me; p.LegalReviewRecordedAt = clock.UtcNow;
        audit.Record("policy.legal_review_recorded", "accountability_policy", p.Id, req.Note);
        await db.SaveChangesAsync(ct);
        return ToDto(p);
    }

    /// <summary>
    /// Publishes a version. Agents see it under Accountability and accept it there; a monetary consequence can only
    /// be applied to an agent who accepted the version their case is opened under.
    /// </summary>
    public async Task<PolicyDto> PublishAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.AccountabilityPolicies, ct);
        var p = await db.AccountabilityPolicies.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Policy");
        if (p.PublishedAt is not null) throw AppException.Conflict("policy.published", "This version is already published.");
        if (p.Consequence == ConsequenceType.Monetary && !p.LegallyReviewed)
            throw AppException.Conflict("policy.legal_review_required", "A monetary policy can only be published after legal review is recorded.");
        p.PublishedAt = clock.UtcNow;
        var body = $"{p.Name} (version {p.Version}).\n\nTrigger: {p.Trigger}\nEvidence required: {p.EvidenceRequired}\n" +
                   (p.Consequence == ConsequenceType.Monetary
                       ? $"Consequence: {(p.Amount is { } a ? $"₹{a:N0}" : p.AmountFormula)}; maximum ₹{p.MaxLiability:N0} over the programme.\n"
                       : $"Consequence: {string.Join(", ", p.Actions.Select(x => x.Replace('_', ' ')))}.\n") +
                   $"Notice period: {p.NoticePeriodDays} days. You have {p.ResponseWindowDays} days to respond and {p.AppealWindowDays} days to appeal.\n" +
                   $"Appeal: {p.AppealProcess}\nFinal decision: {p.FinalAuthority}\n" +
                   "No money is ever deducted automatically. Not reaching a sales target or MDRT on its own never leads to a penalty.";
        db.ConsentDocuments.Add(new ConsentDocument
        {
            DocumentKey = p.ConsentKey, Kind = ConsentKind.ProgrammeTerms, Version = p.Version, Locale = "en", Title = p.Name, Body = body,
            IsRequired = false, PublishedAt = clock.UtcNow, CreatedAt = clock.UtcNow,
        });
        audit.Record("policy.published", "accountability_policy", p.Id, after: new { p.Code, p.Version });
        await db.SaveChangesAsync(ct);
        return ToDto(p);
    }

    public async Task<PolicyDto> SetActiveAsync(Guid id, bool active, string reason, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        await access.RequirePermissionAsync(me, Permissions.AccountabilityPolicies, ct);
        if (string.IsNullOrWhiteSpace(reason)) throw AppException.Validation("reason.required", "Give a reason.");
        var p = await db.AccountabilityPolicies.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Policy");
        p.IsActive = active;
        audit.Record(active ? "policy.activated" : "policy.retired", "accountability_policy", p.Id, reason);
        await db.SaveChangesAsync(ct);
        return ToDto(p);
    }

    public static PolicyDto ToDto(AccountabilityPolicy p) => new(p.Id, p.Code, p.Version, p.Name, p.Trigger, p.EvidenceRequired, p.Consequence, p.Actions,
        p.Amount, p.AmountFormula, p.MaxLiability, p.NoticePeriodDays, p.ResponseWindowDays, p.AppealWindowDays, p.AppealProcess, p.FinalAuthority,
        p.LegallyReviewed, p.LegalReviewNote, p.EffectiveFrom, p.IsActive, p.PublishedAt);
}

// ---------- Cases ----------

public record CaseEventDto(DateTimeOffset At, string Actor, CaseStatus? From, CaseStatus To, string? Note);
public record EvidenceDto(Guid Id, string Party, string Description, Guid? FileId, DateTimeOffset At);
public record CaseDto(Guid Id, string Number, Guid AgentId, string AgentName, PolicyDto Policy, CaseStatus Status, string Summary, string Source,
    DateTimeOffset RaisedAt, string? NoticeText, DateTimeOffset? NoticeIssuedAt, DateTimeOffset? ResponseDueAt, string? AgentResponse,
    string? AppealText, DateTimeOffset? AppealDueAt, string? ProposedAction, decimal? ProposedAmount, string? FinalAction, decimal? FinalAmount,
    string? DecisionReason, DateTimeOffset? DecidedAt, List<CaseStatus> NextSteps, List<EvidenceDto> Evidence, List<CaseEventDto> History);
public record RaiseCaseRequest(Guid AgentId, Guid PolicyId, string Summary, string? Evidence);
public record CaseActionRequest(string? Note);
public record IssueCaseNoticeRequest(string NoticeText, string? ProposedAction, decimal? ProposedAmount);
public record AddEvidenceRequest(string Description, Guid? FileId);
public record AgentCaseReply(string Text);
public record DecideCaseRequest(bool Uphold, string Reason, string? FinalAction, decimal? FinalAmount);
public record LedgerRow(Guid Id, Guid AgentId, string AgentName, Guid? CaseId, LedgerEntryType Type, decimal Amount, string Currency, string Reference,
    string? Note, DateOnly EffectiveFrom, DateTimeOffset PostedAt);

/// <summary>
/// Accountability cases (prompt 18, blueprint 6.9 and 10.3). Rules enforced here:
/// a case only moves along the permitted path; the person who raised or reviewed a case cannot decide it;
/// money is only proposed under a legally reviewed policy the agent accepted, within the policy maximum;
/// nothing is ever posted to the ledger without a human decision; the ledger is append-only.
/// </summary>
public class CaseService(IAppDbContext db, ICurrentUser current, IClock clock, AccessService access, AuditService audit, NotificationService notifications,
    SettingsService settings)
{
    public async Task<CaseDto> RaiseAsync(RaiseCaseRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var agent = await access.RequireAgentAsync(me, Permissions.AccountabilityCases, req.AgentId, ct);
        var policy = await db.AccountabilityPolicies.AsNoTracking().FirstOrDefaultAsync(p => p.Id == req.PolicyId, ct) ?? throw AppException.NotFound("Policy");
        if (policy.PublishedAt is null || !policy.IsActive) throw AppException.Conflict("policy.not_published", "Cases can only be raised under a published, active policy.");
        if (string.IsNullOrWhiteSpace(req.Summary) || req.Summary.Trim().Length < 10) throw AppException.Validation("case.summary", "Describe what happened.");
        var n = await db.AccountabilityCases.CountAsync(ct) + 1;
        var c = new AccountabilityCase
        {
            Number = $"AC-{clock.UtcNow:yyyy}-{n:D4}", AgentId = agent.Id, PolicyId = policy.Id, PolicyVersion = policy.Version, Status = CaseStatus.Flagged,
            Summary = req.Summary.Trim(), RaisedBy = me, RaisedAt = clock.UtcNow, UpdatedAt = clock.UtcNow,
        };
        db.AccountabilityCases.Add(c);
        db.CaseEvents.Add(new CaseEvent { CaseId = c.Id, At = clock.UtcNow, ActorId = me, To = CaseStatus.Flagged, Note = "Raised: a possible issue, not a finding." });
        if (!string.IsNullOrWhiteSpace(req.Evidence))
            db.CaseEvidence.Add(new CaseEvidence { CaseId = c.Id, AddedBy = me, Party = "admin", Description = req.Evidence.Trim(), At = clock.UtcNow });
        audit.Record("case.raised", "accountability_case", c.Id, req.Summary, after: new { c.Number, agent = agent.Id, policy = policy.Code });
        await db.SaveChangesAsync(ct);
        return await GetAsync(c.Id, ct);
    }

    public async Task<List<CaseDto>> ListAsync(CaseStatus? status, Guid? agentId, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var perm = await ReadPermissionAsync(me, ct);
        var agents = await access.VisibleAgentsAsync(me, perm, ct);
        var ids = await db.AccountabilityCases.AsNoTracking()
            .Where(c => status == null || c.Status == status).Where(c => agentId == null || c.AgentId == agentId)
            .Where(c => agents.Any(a => a.Id == c.AgentId)).OrderByDescending(c => c.UpdatedAt).Select(c => c.Id).Take(300).ToListAsync(ct);
        var list = new List<CaseDto>();
        foreach (var id in ids) list.Add(await LoadAsync(id, false, ct));
        return list;
    }

    private async Task<string> ReadPermissionAsync(Guid me, CancellationToken ct)
    {
        if (await access.HasPermissionAsync(me, Permissions.AccountabilityCases, ct)) return Permissions.AccountabilityCases;
        if (await access.HasPermissionAsync(me, Permissions.AccountabilityDecide, ct)) return Permissions.AccountabilityDecide;
        if (await access.HasPermissionAsync(me, Permissions.AuditorRead, ct)) return Permissions.AuditorRead;
        throw AppException.Forbidden();
    }

    public async Task<CaseDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var c = await db.AccountabilityCases.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Case");
        if (c.AgentId != me)
        {
            // Agents (and anyone else without a case permission) learn nothing about other people's cases.
            string perm;
            try { perm = await ReadPermissionAsync(me, ct); } catch (AppException) { throw AppException.NotFound("Case"); }
            await access.RequireAgentAsync(me, perm, c.AgentId, ct);
        }
        return await LoadAsync(id, c.AgentId == me, ct);
    }

    public async Task<List<CaseDto>> MineAsync(CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        // Flagged and under-review cases are not findings; the agent sees a case once a notice is issued.
        var ids = await db.AccountabilityCases.AsNoTracking().Where(c => c.AgentId == me && c.NoticeIssuedAt != null)
            .OrderByDescending(c => c.UpdatedAt).Select(c => c.Id).ToListAsync(ct);
        var list = new List<CaseDto>();
        foreach (var id in ids) list.Add(await LoadAsync(id, true, ct));
        return list;
    }

    private async Task<CaseDto> LoadAsync(Guid id, bool asAgent, CancellationToken ct)
    {
        var c = await db.AccountabilityCases.AsNoTracking().FirstAsync(x => x.Id == id, ct);
        var p = await db.AccountabilityPolicies.AsNoTracking().FirstAsync(x => x.Id == c.PolicyId, ct);
        var name = await db.Users.Where(u => u.Id == c.AgentId).Select(u => u.FullName).FirstAsync(ct);
        var evidence = await db.CaseEvidence.AsNoTracking().Where(e => e.CaseId == id).OrderBy(e => e.At).ToListAsync(ct);
        var events = await db.CaseEvents.AsNoTracking().Where(e => e.CaseId == id).OrderBy(e => e.At)
            .Join(db.Users, e => e.ActorId, u => u.Id, (e, u) => new { e, u.FullName, u.Kind }).ToListAsync(ct);
        return new CaseDto(c.Id, c.Number, c.AgentId, name, PolicyService.ToDto(p), c.Status, c.Summary, c.Source, c.RaisedAt, c.NoticeText, c.NoticeIssuedAt,
            c.ResponseDueAt, c.AgentResponse, c.AppealText, c.AppealDueAt, c.ProposedAction, c.ProposedAmount, c.FinalAction, c.FinalAmount, c.DecisionReason, c.DecidedAt,
            asAgent ? new() : CaseRules.Allowed[c.Status].ToList(),
            evidence.Select(e => new EvidenceDto(e.Id, e.Party, e.Description, e.FileId, e.At)).ToList(),
            events.Select(e => new CaseEventDto(e.e.At, asAgent && e.Kind != UserKind.Agent ? "Programme team" : e.FullName, e.e.From, e.e.To, e.e.Note)).ToList());
    }

    private async Task<AccountabilityCase> ForStaffAsync(Guid id, string permission, CancellationToken ct)
    {
        var me = current.RequireUserId();
        var c = await db.AccountabilityCases.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Case");
        await access.RequireAgentAsync(me, permission, c.AgentId, ct);
        return c;
    }

    private void Move(AccountabilityCase c, CaseStatus to, Guid actor, string? note)
    {
        if (!CaseRules.CanMove(c.Status, to))
            throw AppException.Conflict("case.invalid_step", $"A case that is {c.Status} cannot move to {to}.");
        db.CaseEvents.Add(new CaseEvent { CaseId = c.Id, At = clock.UtcNow, ActorId = actor, From = c.Status, To = to, Note = note });
        audit.Record("case." + to.ToString().ToLowerInvariant(), "accountability_case", c.Id, note, before: new { c.Status }, after: new { Status = to });
        c.Status = to; c.UpdatedAt = clock.UtcNow;
        if (to == CaseStatus.Closed) c.ClosedAt = clock.UtcNow;
    }

    public async Task<CaseDto> StartReviewAsync(Guid id, CaseActionRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var c = await ForStaffAsync(id, Permissions.AccountabilityCases, ct);
        c.ReviewerId = me;
        Move(c, CaseStatus.UnderReview, me, req.Note ?? "Evidence review started.");
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<CaseDto> AddEvidenceAsync(Guid id, AddEvidenceRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var c = await db.AccountabilityCases.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound("Case");
        var party = "agent";
        if (c.AgentId != me) { await access.RequireAgentAsync(me, Permissions.AccountabilityCases, c.AgentId, ct); party = "admin"; }
        else if (c.NoticeIssuedAt is null) throw AppException.NotFound("Case");
        if (c.Status == CaseStatus.Closed) throw AppException.Conflict("case.closed", "This case is closed.");
        if (string.IsNullOrWhiteSpace(req.Description)) throw AppException.Validation("evidence.description", "Describe the evidence.");
        db.CaseEvidence.Add(new CaseEvidence { CaseId = c.Id, AddedBy = me, Party = party, Description = req.Description.Trim(), FileId = req.FileId, At = clock.UtcNow });
        c.UpdatedAt = clock.UtcNow;
        audit.Record("case.evidence_added", "accountability_case", c.Id, after: new { party });
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Formal notice: names the policy, states the proposed consequence and gives the response and appeal deadlines.</summary>
    public async Task<CaseDto> IssueNoticeAsync(Guid id, IssueCaseNoticeRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var c = await ForStaffAsync(id, Permissions.AccountabilityCases, ct);
        var p = await db.AccountabilityPolicies.AsNoTracking().FirstAsync(x => x.Id == c.PolicyId, ct);
        if (string.IsNullOrWhiteSpace(req.NoticeText) || req.NoticeText.Trim().Length < 20) throw AppException.Validation("case.notice", "Write the notice in full: what happened and the policy basis.");
        if (!await db.CaseEvidence.AnyAsync(e => e.CaseId == c.Id, ct)) throw AppException.Conflict("case.no_evidence", "Record the evidence before issuing a notice.");
        if (req.ProposedAmount is { } amount) await CheckMonetaryAsync(c, p, amount, ct);
        else if (!string.IsNullOrWhiteSpace(req.ProposedAction) && !p.Actions.Contains(req.ProposedAction))
            throw AppException.Validation("case.action", "That action is not allowed under this policy.");
        Move(c, CaseStatus.NoticeIssued, me, "Formal notice issued.");
        c.NoticeText = req.NoticeText.Trim(); c.NoticeIssuedAt = clock.UtcNow; c.ProposedAction = req.ProposedAction; c.ProposedAmount = req.ProposedAmount;
        c.ResponseDueAt = clock.UtcNow.AddDays(p.NoticePeriodDays + p.ResponseWindowDays);
        c.AppealDueAt = clock.UtcNow.AddDays(p.NoticePeriodDays + p.AppealWindowDays);
        notifications.Notify(c.AgentId, "accountability", $"Notice {c.Number}: please read and respond",
            $"Under the policy \"{p.Name}\". You can respond or appeal by {c.ResponseDueAt:dd MMM yyyy}.", "/more/notices");
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Money can only be proposed under a reviewed monetary policy the agent accepted, within its maximum.</summary>
    private async Task CheckMonetaryAsync(AccountabilityCase c, AccountabilityPolicy p, decimal amount, CancellationToken ct)
    {
        if (p.Consequence != ConsequenceType.Monetary) throw AppException.Conflict("case.not_monetary", "This policy has no monetary consequence.");
        if (!p.LegallyReviewed) throw AppException.Conflict("policy.legal_review_required", "The policy has not been legally reviewed.");
        var accepted = await db.ConsentAcceptances.AnyAsync(a => a.UserId == c.AgentId && a.DocumentKey == p.ConsentKey && a.Version == p.Version && a.Accepted, ct);
        if (!accepted) throw AppException.Conflict("policy.not_accepted", "The agent has not accepted this policy version, so no monetary consequence can apply.");
        if (amount <= 0) throw AppException.Validation("case.amount", "The amount must be above zero.");
        if (p.Amount is { } fixedAmount && amount > fixedAmount) throw AppException.Validation("case.amount", $"The policy amount is ₹{fixedAmount:N0}.");
        var charged = await db.PenaltyLedger.Where(l => l.AgentId == c.AgentId && db.AccountabilityCases.Any(x => x.Id == l.CaseId && x.PolicyId == p.Id))
            .SumAsync(l => (decimal?)l.Amount, ct) ?? 0;
        if (charged + amount > p.MaxLiability) throw AppException.Validation("case.max_liability", $"This would exceed the policy maximum of ₹{p.MaxLiability:N0} (₹{charged:N0} already recorded).");
    }

    public async Task<CaseDto> RespondAsync(Guid id, AgentCaseReply req, bool appeal, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var c = await db.AccountabilityCases.FirstOrDefaultAsync(x => x.Id == id && x.AgentId == me && x.NoticeIssuedAt != null, ct) ?? throw AppException.NotFound("Case");
        if (string.IsNullOrWhiteSpace(req.Text) || req.Text.Trim().Length < 10) throw AppException.Validation("case.reply", "Explain in a sentence or two.");
        if (appeal)
        {
            if (c.AppealDueAt is { } due && clock.UtcNow > due && c.Status != CaseStatus.Upheld) throw AppException.Conflict("case.appeal_window", "The appeal window has closed.");
            Move(c, CaseStatus.AppealPending, me, "Agent appealed.");
            c.AppealText = req.Text.Trim(); c.AppealedAt = clock.UtcNow;
        }
        else
        {
            Move(c, CaseStatus.ResponseReceived, me, "Agent responded.");
            c.AgentResponse = req.Text.Trim(); c.RespondedAt = clock.UtcNow;
        }
        var reviewer = c.ReviewerId ?? c.RaisedBy;
        notifications.Notify(reviewer, "accountability", appeal ? $"Appeal on {c.Number}" : $"Response on {c.Number}", req.Text.Trim(), "/admin/accountability");
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>
    /// The decision. Needs the decide permission and must come from someone other than the person who raised or reviewed the case.
    /// An upheld monetary decision posts one ledger entry; overturning an upheld decision posts the reversal.
    /// </summary>
    public async Task<CaseDto> DecideAsync(Guid id, DecideCaseRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var c = await ForStaffAsync(id, Permissions.AccountabilityDecide, ct);
        if (c.RaisedBy == me || c.ReviewerId == me)
            throw AppException.Forbidden("case.independence", "The person who raised or reviewed a case cannot decide it.");
        if (c.Status == CaseStatus.NoticeIssued && c.ResponseDueAt is { } due && clock.UtcNow < due)
            throw AppException.Conflict("case.response_window_open", $"The agent has until {due:dd MMM yyyy} to respond.");
        if (string.IsNullOrWhiteSpace(req.Reason) || req.Reason.Trim().Length < 10) throw AppException.Validation("case.reason", "Explain the decision.");
        var p = await db.AccountabilityPolicies.AsNoTracking().FirstAsync(x => x.Id == c.PolicyId, ct);
        if (req.Uphold)
        {
            if (req.FinalAmount is { } amount)
            {
                await CheckMonetaryAsync(c, p, amount, ct);
                if (c.ProposedAmount is { } proposed && amount > proposed) throw AppException.Validation("case.amount", "The final amount cannot be more than the amount in the notice.");
            }
            else if (!string.IsNullOrWhiteSpace(req.FinalAction) && !p.Actions.Contains(req.FinalAction))
                throw AppException.Validation("case.action", "That action is not allowed under this policy.");
            Move(c, CaseStatus.Upheld, me, req.Reason.Trim());
            c.FinalAction = req.FinalAction; c.FinalAmount = req.FinalAmount;
            if (req.FinalAmount is { } final && !await db.PenaltyLedger.AnyAsync(l => l.CaseId == c.Id && l.Type == LedgerEntryType.Charge, ct))
                db.PenaltyLedger.Add(new PenaltyLedgerEntry
                {
                    AgentId = c.AgentId, CaseId = c.Id, Type = LedgerEntryType.Charge, Amount = final, Reference = c.Number, Note = req.Reason.Trim(),
                    EffectiveFrom = p.EffectiveFrom ?? await SettlementDateAsync(ct), PostedBy = me, PostedAt = clock.UtcNow,
                });
        }
        else
        {
            Move(c, CaseStatus.Overturned, me, req.Reason.Trim());
            c.FinalAction = null; c.FinalAmount = null;
            var charge = await db.PenaltyLedger.FirstOrDefaultAsync(l => l.CaseId == c.Id && l.Type == LedgerEntryType.Charge, ct);
            if (charge is not null && !await db.PenaltyLedger.AnyAsync(l => l.ReversesEntryId == charge.Id, ct))
                db.PenaltyLedger.Add(new PenaltyLedgerEntry
                {
                    AgentId = c.AgentId, CaseId = c.Id, Type = LedgerEntryType.Reversal, Amount = -charge.Amount, Reference = c.Number, ReversesEntryId = charge.Id,
                    Note = "Reversed on appeal: " + req.Reason.Trim(), EffectiveFrom = charge.EffectiveFrom, PostedBy = me, PostedAt = clock.UtcNow,
                });
        }
        c.DecidedBy = me; c.DecidedAt = clock.UtcNow; c.DecisionReason = req.Reason.Trim();
        notifications.Notify(c.AgentId, "accountability", req.Uphold ? $"Decision on {c.Number}: upheld" : $"Decision on {c.Number}: withdrawn", req.Reason.Trim(), "/more/notices");
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<CaseDto> CloseAsync(Guid id, CaseActionRequest req, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var c = await ForStaffAsync(id, Permissions.AccountabilityCases, ct);
        if (string.IsNullOrWhiteSpace(req.Note)) throw AppException.Validation("reason.required", "Say why the case is closed.");
        if (c.Status == CaseStatus.Upheld && c.AppealDueAt is { } due && clock.UtcNow < due && c.AppealText is null)
            throw AppException.Conflict("case.appeal_window", $"The agent can still appeal until {due:dd MMM yyyy}.");
        Move(c, CaseStatus.Closed, me, req.Note.Trim());
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    private async Task<DateOnly> SettlementDateAsync(CancellationToken ct) =>
        DateOnly.TryParse(await settings.GetAsync("accountability.settlement_date", ct), out var d) ? d : new DateOnly(2028, 1, 1);

    public async Task<List<LedgerRow>> PenaltyLedgerAsync(Guid? agentId, CancellationToken ct = default)
    {
        var me = current.RequireUserId();
        var isSelf = agentId == me;
        IQueryable<PenaltyLedgerEntry> q = db.PenaltyLedger.AsNoTracking();
        if (!isSelf)
        {
            var agents = await access.VisibleAgentsAsync(me, await ReadPermissionAsync(me, ct), ct);
            q = q.Where(l => agents.Any(a => a.Id == l.AgentId));
        }
        if (agentId is { } aid) q = q.Where(l => l.AgentId == aid);
        var rows = await q.Join(db.Users, l => l.AgentId, u => u.Id, (l, u) => new { l, u.FullName }).OrderByDescending(x => x.l.PostedAt).Take(1000).ToListAsync(ct);
        return rows.Select(x => new LedgerRow(x.l.Id, x.l.AgentId, x.FullName, x.l.CaseId, x.l.Type, x.l.Amount, x.l.Currency, x.l.Reference, x.l.Note, x.l.EffectiveFrom, x.l.PostedAt)).ToList();
    }
}
