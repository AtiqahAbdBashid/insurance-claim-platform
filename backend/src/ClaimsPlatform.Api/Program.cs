using System.Text.Json.Serialization;
using ClaimsPlatform.Api.Endpoints;
using ClaimsPlatform.Api.Infrastructure;
using ClaimsPlatform.Infrastructure;
using ClaimsPlatform.Modules.Claims;
using ClaimsPlatform.Modules.Reporting;
using ClaimsPlatform.Modules.Identity;
using ClaimsPlatform.Modules.Identity.Endpoints;
using ClaimsPlatform.SharedKernel;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSharedKernel(builder.Configuration);
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddIdentityModule(builder.Configuration); // validates Jwt options: fails fast without a signing key
builder.Services.AddClaimsModule();
builder.Services.AddReportingModule();

builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = ctx =>
    ctx.ProblemDetails.Extensions["traceId"] = ctx.HttpContext.TraceIdentifier);
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddOpenApi(o => o.AddDocumentTransformer<BearerSecuritySchemeTransformer>());

const string FrontendCors = "Frontend";
builder.Services.AddCors(o => o.AddPolicy(FrontendCors, p => p
    .WithOrigins(builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
    .AllowAnyHeader()
    .AllowAnyMethod()));

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages(); // empty 401/403/404 responses become ProblemDetails

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi(); // /openapi/v1.json
    app.UseSwaggerUI(o =>
    {
        o.SwaggerEndpoint("/openapi/v1.json", "Claims Platform API v1");
        o.RoutePrefix = "swagger";
    });
}

app.UseCors(FrontendCors);
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

await app.InitialiseDatabaseAsync();

app.MapHealthChecks("/health").AllowAnonymous();
var api = app.MapGroup("/api");
api.MapIdentityEndpoints();
api.MapReferenceEndpoints();
api.MapClaimsEndpoints();
api.MapReportingEndpoints();

app.Run();

public partial class Program;
