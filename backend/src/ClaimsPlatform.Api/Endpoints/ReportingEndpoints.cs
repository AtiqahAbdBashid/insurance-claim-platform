using ClaimsPlatform.Modules.Identity.Application;
using ClaimsPlatform.Modules.Reporting;
using ClaimsPlatform.SharedKernel.Security;

namespace ClaimsPlatform.Api.Endpoints;

/// <summary>Reporting endpoints (§8.3). Financial reports are Manager only; workload and performance are Staff (officers limited to their home market, D36). All honour §4.5.</summary>
public static class ReportingEndpoints
{
    public static IEndpointRouteBuilder MapReportingEndpoints(this IEndpointRouteBuilder api)
    {
        var reports = api.MapGroup("/reports").WithTags("Reporting").RequireAuthorization()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        reports.MapGet("/dashboard", async (string? market, HttpContext http, CurrentUserScope current, ReportingService svc, CancellationToken ct) =>
                TypedResults.Ok(await svc.DashboardAsync(await ScopeAsync(http, current, ct), market, ct)))
            .RequireAuthorization(AuthPolicies.Manager)
            .WithSummary("Manager only. Claims summary: total, outstanding and unassigned counts, the full status distribution, and exposure per market/currency.");

        reports.MapGet("/exposure", async (string? market, HttpContext http, CurrentUserScope current, ReportingService svc, CancellationToken ct) =>
                TypedResults.Ok(await svc.ExposureAsync(await ScopeAsync(http, current, ct), market, ct)))
            .RequireAuthorization(AuthPolicies.Manager)
            .WithSummary("Manager only. Indicative liability exposure per market and currency (D24). Not an actuarial reserve or confirmed obligation.");

        reports.MapGet("/workload", async (string? market, HttpContext http, CurrentUserScope current, ReportingService svc, CancellationToken ct) =>
                TypedResults.Ok(await svc.WorkloadAsync(await ScopeAsync(http, current, ct), market, ct)))
            .RequireAuthorization(AuthPolicies.Staff)
            .WithSummary("Managers (authorised markets) and officers (home market only). Current workload snapshot per active officer, plus unassigned claims per market.");

        reports.MapGet("/performance", async (string? market, string? from, string? to, HttpContext http, CurrentUserScope current, ReportingService svc, CancellationToken ct) =>
                TypedResults.Ok(await svc.PerformanceAsync(await ScopeAsync(http, current, ct), market, from, to, ct)))
            .RequireAuthorization(AuthPolicies.Staff)
            .WithSummary("Managers (authorised markets) and officers (home market only). Historical officer actions from the audit trail (actual actor): approvals, rejections, settlements, decisions, mean/median days to decision. Manager settlements listed separately. Window: from inclusive, to exclusive, UTC (ISO 8601).");

        return api;
    }

    private static async Task<MarketAccessScope> ScopeAsync(HttpContext http, CurrentUserScope current, CancellationToken ct) =>
        (await current.ResolveAsync(http.User, ct))?.Scope ?? throw new UnauthorizedAccessException("The account is not active.");
}
