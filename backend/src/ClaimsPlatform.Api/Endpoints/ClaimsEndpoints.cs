using ClaimsPlatform.Modules.Claims.Application;
using ClaimsPlatform.Modules.Identity.Application;
using ClaimsPlatform.SharedKernel.Security;

namespace ClaimsPlatform.Api.Endpoints;

/// <summary>
/// HTTP surface for the Claims module (ARCHITECTURE.md §8.2). Handlers only resolve the caller's database-backed
/// access scope and delegate to <see cref="ClaimsService"/>; no business rules live here. Role policies are the first
/// gate, and the service and the Claim aggregate re-check role, scope, ownership and assignment.
/// </summary>
public static class ClaimsEndpoints
{
    public static IEndpointRouteBuilder MapClaimsEndpoints(this IEndpointRouteBuilder api)
    {
        var claims = api.MapGroup("/claims").WithTags("Claims").RequireAuthorization()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        claims.MapPost("", async (SubmitClaimRequest body, HttpContext http, CurrentUserScope current, ClaimsService svc, CancellationToken ct) =>
            {
                var claim = await svc.SubmitAsync(await ScopeAsync(http, current, ct), body, ct);
                return TypedResults.Created($"/api/claims/{claim.Id}", claim);
            })
            .RequireAuthorization(AuthPolicies.Claimant)
            .WithSummary("Submit a claim. Market and currency come from the claimant's account; claimedAmount is a decimal string.")
            .ProducesValidationProblem();

        claims.MapGet("", async ([AsParameters] ClaimListQuery query, HttpContext http, CurrentUserScope current, ClaimsService svc, CancellationToken ct) =>
                TypedResults.Ok(await svc.ListAsync(await ScopeAsync(http, current, ct), query, ct)))
            .WithSummary("List claims in the caller's scope. Claimants: own claims. Staff: authorised markets. Filters: market, status, claimType, assignedTo (me | unassigned | officer id, staff only), search (reference; claimant name for staff), page, pageSize.")
            .ProducesValidationProblem();

        claims.MapGet("/{id:guid}", async (Guid id, HttpContext http, CurrentUserScope current, ClaimsService svc, CancellationToken ct) =>
                TypedResults.Ok(await svc.GetAsync(await ScopeAsync(http, current, ct), id, ct)))
            .WithSummary("Claim details. Returns 404 for claims outside the caller's scope.")
            .ProducesProblem(StatusCodes.Status404NotFound);

        claims.MapGet("/{id:guid}/activities", async (Guid id, HttpContext http, CurrentUserScope current, ClaimsService svc, CancellationToken ct) =>
                TypedResults.Ok(await svc.GetActivitiesAsync(await ScopeAsync(http, current, ct), id, ct)))
            .WithSummary("Audit trail. Claimants receive Public entries only, with staff identities redacted (§8.2).")
            .ProducesProblem(StatusCodes.Status404NotFound);

        Command<AssignClaimRequest>(claims, "/assign", AuthPolicies.Staff,
            "Assign (Submitted) or reassign (manager; UnderReview/PendingInformation). Officers may only self-assign Submitted claims.",
            (s, scope, id, b, ct) => s.AssignAsync(scope, id, b, ct));
        Command<MessageRequest>(claims, "/request-information", AuthPolicies.ClaimsOfficer,
            "Assigned officer asks the claimant for information (UnderReview → PendingInformation).",
            (s, scope, id, b, ct) => s.RequestInformationAsync(scope, id, b, ct));
        Command<MessageRequest>(claims, "/respond", AuthPolicies.Claimant,
            "Owning claimant answers an information request with text (PendingInformation → UnderReview).",
            (s, scope, id, b, ct) => s.RespondAsync(scope, id, b, ct));
        Command<ApproveClaimRequest>(claims, "/approve", AuthPolicies.ClaimsOfficer,
            "Assigned officer approves. approvedAmount is a decimal string ≤ claimed; decisionExplanation is shown to the claimant, internalNotes never are.",
            (s, scope, id, b, ct) => s.ApproveAsync(scope, id, b, ct));
        Command<RejectClaimRequest>(claims, "/reject", AuthPolicies.ClaimsOfficer,
            "Assigned officer rejects. decisionExplanation (required) is shown to the claimant; internalNotes never are.",
            (s, scope, id, b, ct) => s.RejectAsync(scope, id, b, ct));
        Command<VersionRequest>(claims, "/settle", AuthPolicies.Staff,
            "Mark an approved claim as settled (assigned officer, or a manager for the claim's market).",
            (s, scope, id, b, ct) => s.SettleAsync(scope, id, b, ct));
        Command<VersionRequest>(claims, "/withdraw", AuthPolicies.Claimant,
            "Owning claimant withdraws a claim before any decision.",
            (s, scope, id, b, ct) => s.WithdrawAsync(scope, id, b, ct));

        api.MapGet("/users/officers", async (string? market, HttpContext http, CurrentUserScope current, ClaimsService svc, CancellationToken ct) =>
                TypedResults.Ok(await svc.ListOfficersAsync(await ScopeAsync(http, current, ct), market, ct)))
            .RequireAuthorization(AuthPolicies.Manager)
            .WithTags("Users")
            .WithSummary("Active claims officers in the manager's authorised markets (optionally one market), for assignment.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        return api;
    }

    private static void Command<TBody>(RouteGroupBuilder group, string action, string policy, string summary,
        Func<ClaimsService, MarketAccessScope, Guid, TBody, CancellationToken, Task<ClaimResponse>> run) =>
        group.MapPost("/{id:guid}" + action, async (Guid id, TBody body, HttpContext http, CurrentUserScope current, ClaimsService svc, CancellationToken ct) =>
                TypedResults.Ok(await run(svc, await ScopeAsync(http, current, ct), id, body, ct)))
            .RequireAuthorization(policy)
            .WithSummary(summary)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

    /// <summary>Scope is rebuilt from the database each request; deactivated users are treated as unauthenticated.</summary>
    private static async Task<MarketAccessScope> ScopeAsync(HttpContext http, CurrentUserScope current, CancellationToken ct) =>
        (await current.ResolveAsync(http.User, ct))?.Scope ?? throw new UnauthorizedAccessException("The account is not active.");
}
