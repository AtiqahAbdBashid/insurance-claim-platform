using ClaimsPlatform.Modules.Identity.Application;
using ClaimsPlatform.Modules.Identity.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace ClaimsPlatform.Modules.Identity.Endpoints;

public sealed record LoginRequest(string? Email, string? Password);
public sealed record CurrentUserResponse(Guid Id, string Email, string FullName, string Role, string MarketCode, IReadOnlyList<string> AuthorisedMarkets);
public sealed record LoginResponse(string AccessToken, DateTimeOffset ExpiresAt, CurrentUserResponse User);

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder api)
    {
        var auth = api.MapGroup("/auth").WithTags("Auth");

        auth.MapPost("/login", LoginAsync)
            .AllowAnonymous()
            .RequireRateLimiting(IdentityModule.LoginRateLimitPolicy)
            .WithSummary("Sign in with email and password and receive a JWT bearer token.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        auth.MapGet("/me", MeAsync)
            .RequireAuthorization()
            .WithSummary("The signed-in user, with authorised markets re-checked against the database.")
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        return api;
    }

    private static async Task<Results<Ok<LoginResponse>, ValidationProblem, ProblemHttpResult>> LoginAsync(
        LoginRequest request, DbContext db, IPasswordHasher<User> hasher, DummyPasswordHash dummy, JwtTokenService tokens, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(request.Email)) errors["email"] = ["Email is required."];
        if (string.IsNullOrEmpty(request.Password)) errors["password"] = ["Password is required."];
        if (errors.Count > 0) return TypedResults.ValidationProblem(errors);

        var email = User.NormaliseEmail(request.Email!);
        var user = await db.Set<User>().Include(u => u.MarketAccess).SingleOrDefaultAsync(u => u.Email == email, ct);

        // Always run exactly one PBKDF2 verification, against a dummy hash when the email is unknown, so response time
        // does not reveal whether an account exists. Unknown email, wrong password and inactive account all get the
        // same 401 response.
        var result = user is null
            ? dummy.Verify(hasher, request.Password!)
            : hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password!);
        if (user is null || !user.IsActive || result == PasswordVerificationResult.Failed)
            return InvalidCredentials();

        if (result == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.SetPasswordHash(hasher.HashPassword(user, request.Password!));
            await db.SaveChangesAsync(ct);
        }

        var (token, expiresAt) = tokens.Issue(user);
        return TypedResults.Ok(new LoginResponse(token, expiresAt, ToResponse(user)));
    }

    private static async Task<Results<Ok<CurrentUserResponse>, ProblemHttpResult>> MeAsync(
        HttpContext http, CurrentUserScope currentUser, CancellationToken ct)
    {
        var resolved = await currentUser.ResolveAsync(http.User, ct);
        return resolved is null
            ? TypedResults.Problem(title: "The account is not active.", statusCode: StatusCodes.Status401Unauthorized)
            : TypedResults.Ok(ToResponse(resolved.Value.User) with { AuthorisedMarkets = resolved.Value.Scope.AuthorisedMarkets });
    }

    internal const string InvalidCredentialsTitle = "Invalid email or password.";

    private static ProblemHttpResult InvalidCredentials() =>
        TypedResults.Problem(title: InvalidCredentialsTitle, statusCode: StatusCodes.Status401Unauthorized);

    private static CurrentUserResponse ToResponse(User u) =>
        new(u.Id, u.Email, u.FullName, u.Role.ToString(), u.MarketCode, u.AuthorisedMarkets());
}
