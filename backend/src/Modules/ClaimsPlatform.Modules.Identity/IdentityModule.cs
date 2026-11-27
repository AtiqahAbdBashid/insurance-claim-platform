using ClaimsPlatform.Modules.Identity.Application;
using ClaimsPlatform.Modules.Identity.Domain;
using ClaimsPlatform.SharedKernel.Security;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ClaimsPlatform.Modules.Identity;

public static class IdentityModule
{
    public static IServiceCollection AddIdentityModule(this IServiceCollection services, IConfiguration configuration)
    {
        var jwt = configuration.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
        jwt.Validate(); // D22: refuse to start without a strong signing key

        services.AddSingleton(jwt);
        services.AddSingleton<JwtTokenService>();
        services.AddScoped<CurrentUserScope>();
        services.AddScoped<ClaimsPlatform.SharedKernel.Users.IUserDirectory, UserDirectory>();
        services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
        services.AddSingleton<DummyPasswordHash>();
        services.AddLoginRateLimiting(configuration);

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(o =>
            {
                o.MapInboundClaims = false; // keep "sub" / "role" as issued
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = jwt.CreateSigningKey(),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromMinutes(1),
                    NameClaimType = AppClaimTypes.Subject,
                    RoleClaimType = AppClaimTypes.Role,
                };
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(AuthPolicies.Claimant, p => p.RequireRole(AppRoles.Claimant))
            .AddPolicy(AuthPolicies.ClaimsOfficer, p => p.RequireRole(AppRoles.ClaimsOfficer))
            .AddPolicy(AuthPolicies.Manager, p => p.RequireRole(AppRoles.Manager))
            .AddPolicy(AuthPolicies.Staff, p => p.RequireRole(AppRoles.ClaimsOfficer, AppRoles.Manager));

        return services;
    }

    public const string LoginRateLimitPolicy = "login";

    /// <summary>
    /// Built-in ASP.NET Core rate limiting for POST /api/auth/login: fixed window per client IP, no queueing.
    /// Limits come from configuration "RateLimiting:Login" (defaults: 10 attempts per 60 seconds).
    /// </summary>
    private static void AddLoginRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var permitLimit = configuration.GetValue("RateLimiting:Login:PermitLimit", 10);
        var window = TimeSpan.FromSeconds(configuration.GetValue("RateLimiting:Login:WindowSeconds", 60));

        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy(LoginRateLimitPolicy, http => RateLimitPartition.GetFixedWindowLimiter(
                http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = window, QueueLimit = 0 }));
            o.OnRejected = async (ctx, ct) =>
            {
                ctx.HttpContext.Response.Headers.RetryAfter = ((int)window.TotalSeconds).ToString();
                await Results.Problem(title: "Too many sign-in attempts. Try again later.", statusCode: StatusCodes.Status429TooManyRequests)
                    .ExecuteAsync(ctx.HttpContext);
            };
        });
    }
}
