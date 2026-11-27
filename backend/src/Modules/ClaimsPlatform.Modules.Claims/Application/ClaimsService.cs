using ClaimsPlatform.Modules.Claims.Domain;
using ClaimsPlatform.Modules.Claims.Persistence;
using ClaimsPlatform.SharedKernel.Errors;
using ClaimsPlatform.SharedKernel.Markets;
using ClaimsPlatform.SharedKernel.Money;
using ClaimsPlatform.SharedKernel.Security;
using ClaimsPlatform.SharedKernel.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ClaimsPlatform.Modules.Claims.Application;

/// <summary>
/// Claims use cases (ARCHITECTURE.md §8.2). Responsibilities here are request validation, access scope (404 for
/// anything outside it), version checks and response mapping. Business rules live in <see cref="Claim"/>. Each command
/// is one SaveChanges: the claim, its activities and its outbox rows commit or roll back together.
/// </summary>
public sealed class ClaimsService(DbContext db, IUserDirectory users, IMarketCatalog markets, IClaimNumberConflictDetector conflicts,
    TimeProvider clock, ILogger<ClaimsService> logger)
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private IQueryable<Claim> Claims => db.Set<Claim>();

    // ---------- Queries ----------

    public async Task<PagedResponse<ClaimResponse>> ListAsync(MarketAccessScope scope, ClaimListQuery query, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        var filter = scope.ResolveMarketFilter(query.Market, markets);
        if (filter.Outcome == MarketFilterOutcome.Unsupported)
            errors["market"] = [$"Unsupported market. Valid codes: {string.Join(", ", markets.All.Select(m => m.Code))}."];
        if (filter.Outcome == MarketFilterOutcome.Forbidden)
            throw new DomainForbiddenException("You are not authorised for that market.");

        ClaimStatus? status = null;
        if (!string.IsNullOrWhiteSpace(query.Status))
            if (Enum.TryParse<ClaimStatus>(query.Status, false, out var s) && Enum.IsDefined(s)) status = s;
            else errors["status"] = [$"Valid values: {string.Join(", ", Enum.GetNames<ClaimStatus>())}."];

        ClaimType? type = null;
        if (!string.IsNullOrWhiteSpace(query.ClaimType))
            if (Enum.TryParse<ClaimType>(query.ClaimType, false, out var t) && Enum.IsDefined(t)) type = t;
            else errors["claimType"] = [$"Valid values: {string.Join(", ", Enum.GetNames<ClaimType>())}."];

        (bool Apply, Guid? Officer) assigned = (false, null);
        if (!string.IsNullOrWhiteSpace(query.AssignedTo))
        {
            if (scope.IsClaimant) errors["assignedTo"] = ["Not available to claimants."];
            else if (query.AssignedTo == "me") assigned = (true, scope.UserId);
            else if (query.AssignedTo == "unassigned") assigned = (true, null);
            else if (Guid.TryParse(query.AssignedTo, out var officerId)) assigned = (true, officerId);
            else errors["assignedTo"] = ["Use 'me', 'unassigned' or an officer id."];
        }

        var page = query.Page ?? 1;
        var pageSize = query.PageSize ?? DefaultPageSize;
        if (page < 1) errors["page"] = ["Must be 1 or greater."];
        if (pageSize is < 1 or > MaxPageSize) errors["pageSize"] = [$"Must be between 1 and {MaxPageSize}."];
        if (errors.Count > 0) throw new RequestValidationException(errors);

        var marketCodes = filter.Markets.ToList();
        var q = Claims.AsNoTracking().ApplyScope(scope).Where(c => marketCodes.Contains(c.MarketCode));
        if (status is not null) q = q.Where(c => c.Status == status);
        if (type is not null) q = q.Where(c => c.ClaimType == type);
        if (assigned.Apply) q = q.Where(c => c.AssignedOfficerId == assigned.Officer);

        var term = query.Search?.Trim();
        if (!string.IsNullOrEmpty(term))
        {
            var reference = term.ToUpperInvariant();
            if (scope.IsStaff)
            {
                var claimantIds = await users.FindUserIdsByNameAsync(term, ct);
                q = q.Where(c => c.ClaimNumber.Contains(reference) || claimantIds.Contains(c.ClaimantId));
            }
            else q = q.Where(c => c.ClaimNumber.Contains(reference));
        }

        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(c => c.SubmittedAt).ThenBy(c => c.ClaimNumber)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new PagedResponse<ClaimResponse>(await ToResponsesAsync(items, scope, ct), page, pageSize, total);
    }

    public async Task<ClaimResponse> GetAsync(MarketAccessScope scope, Guid id, CancellationToken ct) =>
        (await ToResponsesAsync([await FindInScopeAsync(scope, id, tracked: false, ct)], scope, ct))[0];

    public async Task<IReadOnlyList<ClaimActivityResponse>> GetActivitiesAsync(MarketAccessScope scope, Guid id, CancellationToken ct)
    {
        if (!await Claims.ApplyScope(scope).AnyAsync(c => c.Id == id, ct)) throw new ResourceNotFoundException("Claim");

        var q = db.Set<ClaimActivity>().AsNoTracking().Where(a => a.ClaimId == id);
        if (scope.IsClaimant) q = q.Where(a => a.Visibility == ActivityVisibility.Public); // D21: filtered in the query
        var activities = (await q.ToListAsync(ct)).OrderBy(a => a.OccurredAt).ToList();

        if (scope.IsClaimant)
            return activities.Select(a => new ClaimActivityResponse(a.Id, a.Action, a.FromStatus, a.ToStatus, a.Notes, null,
                new ActivityActor(a.ActorRole.ToString(), a.ActorUserId == scope.UserId ? "You" : "Claims team", null, null), a.OccurredAt)).ToList();

        var names = await users.FindManyAsync(activities.Select(a => a.ActorUserId).Distinct(), ct);
        return activities.Select(a =>
        {
            var name = names.TryGetValue(a.ActorUserId, out var u) ? u.FullName : "Unknown user";
            return new ClaimActivityResponse(a.Id, a.Action, a.FromStatus, a.ToStatus, a.Notes, a.Visibility,
                new ActivityActor(a.ActorRole.ToString(), name, a.ActorUserId, name), a.OccurredAt);
        }).ToList();
    }

    public async Task<IReadOnlyList<OfficerResponse>> ListOfficersAsync(MarketAccessScope scope, string? market, CancellationToken ct)
    {
        var filter = scope.ResolveMarketFilter(market, markets);
        if (filter.Outcome == MarketFilterOutcome.Unsupported) throw RequestValidationException.For("market", "Unsupported market.");
        if (filter.Outcome == MarketFilterOutcome.Forbidden) throw new DomainForbiddenException("You are not authorised for that market.");
        var officers = await users.ListActiveOfficersAsync(filter.Markets.ToList(), ct);
        return officers.Select(o => new OfficerResponse(o.Id, o.FullName, o.MarketCode)).ToList();
    }

    // ---------- Commands ----------

    public async Task<ClaimResponse> SubmitAsync(MarketAccessScope scope, SubmitClaimRequest r, CancellationToken ct)
    {
        RequireRole(scope, UserRole.Claimant);
        // Identity, market and currency come from the claimant's database record, never from the request.
        var claimant = await users.FindAsync(scope.UserId, ct) ?? throw new ResourceNotFoundException("User");
        var market = markets.Get(claimant.MarketCode);

        var errors = new Dictionary<string, string[]>();
        if (r.ClaimType is null) errors["claimType"] = ["Required: Motor or Property."];
        if (string.IsNullOrWhiteSpace(r.PolicyNumber)) errors["policyNumber"] = ["Required."];
        if (r.IncidentDate is null) errors["incidentDate"] = ["Required (yyyy-MM-dd)."];
        if (string.IsNullOrWhiteSpace(r.Description)) errors["description"] = ["Required."];
        if (!MoneyRules.TryParse(r.ClaimedAmount, market.CurrencyDecimals, out var amount, out var amountError)) errors["claimedAmount"] = [amountError!];
        if (errors.Count > 0) throw new RequestValidationException(errors);

        var now = Now;
        var claim = await ClaimReferenceWriter.AddWithUniqueReferenceAsync(db, conflicts,
            () => ClaimReferenceGenerator.Generate(market, now),
            reference => Claim.Submit(reference, claimant.Id, market, r.ClaimType!.Value, r.PolicyNumber!, r.IncidentDate!.Value, r.Description!, amount, now),
            logger, ct);
        return (await ToResponsesAsync([claim], scope, ct))[0];
    }

    public async Task<ClaimResponse> AssignAsync(MarketAccessScope scope, Guid id, AssignClaimRequest r, CancellationToken ct)
    {
        if (!scope.IsStaff) throw new DomainForbiddenException("Only staff can assign claims.");
        if (r.OfficerId is null) throw RequestValidationException.For("officerId", "Required.");
        if (scope.Role == UserRole.ClaimsOfficer && r.OfficerId != scope.UserId)
            throw new DomainForbiddenException("Claims officers can only assign claims to themselves.");

        var officer = await users.FindAsync(r.OfficerId.Value, ct);
        if (officer is not { Role: UserRole.ClaimsOfficer, IsActive: true })
            throw RequestValidationException.For("officerId", "Not an active claims officer.");

        return await ExecuteAsync(scope, id, r.Version, c => c.AssignTo(officer.Id, officer.FullName, officer.MarketCode, scope.UserId, scope.Role, Now), ct);
    }

    public Task<ClaimResponse> RequestInformationAsync(MarketAccessScope scope, Guid id, MessageRequest r, CancellationToken ct)
    {
        RequireRole(scope, UserRole.ClaimsOfficer);
        return ExecuteAsync(scope, id, r.Version, c => c.RequestInformation(scope.UserId, r.Message ?? string.Empty, Now), ct);
    }

    public Task<ClaimResponse> RespondAsync(MarketAccessScope scope, Guid id, MessageRequest r, CancellationToken ct)
    {
        RequireRole(scope, UserRole.Claimant);
        return ExecuteAsync(scope, id, r.Version, c => c.ProvideInformation(scope.UserId, r.Message ?? string.Empty, Now), ct);
    }

    public Task<ClaimResponse> ApproveAsync(MarketAccessScope scope, Guid id, ApproveClaimRequest r, CancellationToken ct)
    {
        RequireRole(scope, UserRole.ClaimsOfficer);
        return ExecuteAsync(scope, id, r.Version, c =>
        {
            var market = markets.Get(c.MarketCode);
            if (!MoneyRules.TryParse(r.ApprovedAmount, market.CurrencyDecimals, out var amount, out var error))
                throw RequestValidationException.For("approvedAmount", error!);
            c.Approve(scope.UserId, amount, r.DecisionExplanation, r.InternalNotes, market, Now);
        }, ct);
    }

    public Task<ClaimResponse> RejectAsync(MarketAccessScope scope, Guid id, RejectClaimRequest r, CancellationToken ct)
    {
        RequireRole(scope, UserRole.ClaimsOfficer);
        return ExecuteAsync(scope, id, r.Version, c => c.Reject(scope.UserId, r.DecisionExplanation ?? string.Empty, r.InternalNotes, Now), ct);
    }

    public Task<ClaimResponse> SettleAsync(MarketAccessScope scope, Guid id, VersionRequest r, CancellationToken ct)
    {
        if (!scope.IsStaff) throw new DomainForbiddenException("Only staff can settle claims.");
        return ExecuteAsync(scope, id, r.Version, c => c.Settle(scope.UserId, scope.Role, Now), ct);
    }

    public Task<ClaimResponse> WithdrawAsync(MarketAccessScope scope, Guid id, VersionRequest r, CancellationToken ct)
    {
        RequireRole(scope, UserRole.Claimant);
        return ExecuteAsync(scope, id, r.Version, c => c.Withdraw(scope.UserId, Now), ct);
    }

    // ---------- Helpers ----------

    /// <summary>Load in scope (404 otherwise), check the client's version, apply one domain action, save atomically.</summary>
    private async Task<ClaimResponse> ExecuteAsync(MarketAccessScope scope, Guid id, int? version, Action<Claim> action, CancellationToken ct)
    {
        if (version is null) throw RequestValidationException.For("version", "Required. Send the version from the latest claim response.");
        var claim = await FindInScopeAsync(scope, id, tracked: true, ct);
        if (claim.Version != version) throw new StaleVersionException(version.Value, claim.Version);

        action(claim);                 // throws before any change if the action is not allowed
        await db.SaveChangesAsync(ct); // DbUpdateConcurrencyException if someone else saved first (Version token)
        return (await ToResponsesAsync([claim], scope, ct))[0];
    }

    private async Task<Claim> FindInScopeAsync(MarketAccessScope scope, Guid id, bool tracked, CancellationToken ct)
    {
        var q = Claims.ApplyScope(scope);
        if (!tracked) q = q.AsNoTracking();
        return await q.SingleOrDefaultAsync(c => c.Id == id, ct) ?? throw new ResourceNotFoundException("Claim");
    }

    private static void RequireRole(MarketAccessScope scope, UserRole role)
    {
        if (scope.Role != role) throw new DomainForbiddenException($"This action requires the {role} role.");
    }

    private async Task<IReadOnlyList<ClaimResponse>> ToResponsesAsync(IReadOnlyList<Claim> claims, MarketAccessScope scope, CancellationToken ct)
    {
        var people = scope.IsStaff
            ? await users.FindManyAsync(claims.SelectMany(c => new[] { c.ClaimantId, c.AssignedOfficerId ?? Guid.Empty }).Where(g => g != Guid.Empty).Distinct(), ct)
            : new Dictionary<Guid, UserSummary>();

        PersonRef? Person(Guid? id) => id is { } g && people.TryGetValue(g, out var u) ? new PersonRef(u.Id, u.FullName) : null;

        return claims.Select(c =>
        {
            var market = markets.Get(c.MarketCode);
            return new ClaimResponse(c.Id, c.ClaimNumber, c.ClaimType, new MarketRef(market.Code, market.Name), c.CurrencyCode,
                MoneyRules.Format(c.ClaimedAmount, market.CurrencyDecimals),
                c.ApprovedAmount is { } a ? MoneyRules.Format(a, market.CurrencyDecimals) : null,
                c.Status, c.PolicyNumber, c.IncidentDate, c.Description, c.DecisionExplanation,
                scope.IsStaff ? Person(c.ClaimantId) : null,
                scope.IsStaff ? Person(c.AssignedOfficerId) : null,
                c.SubmittedAt, c.UpdatedAt, c.DecidedAt, c.SettledAt, c.Version);
        }).ToList();
    }
}
