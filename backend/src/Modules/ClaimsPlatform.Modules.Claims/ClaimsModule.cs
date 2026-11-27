using ClaimsPlatform.Modules.Claims.Application;
using Microsoft.Extensions.DependencyInjection;

namespace ClaimsPlatform.Modules.Claims;

public static class ClaimsModule
{
    public static IServiceCollection AddClaimsModule(this IServiceCollection services) => services.AddScoped<ClaimsService>();
}
