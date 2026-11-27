using ClaimsPlatform.Modules.Claims.Domain;
using ClaimsPlatform.SharedKernel.Errors;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ClaimsPlatform.Api.Infrastructure;

/// <summary>Maps exceptions to RFC 7807 ProblemDetails (ARCHITECTURE.md §8.0). Unexpected errors never leak details.</summary>
internal sealed class ApiExceptionHandler(IProblemDetailsService problemDetails, ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        var (status, title, detail) = exception switch
        {
            DomainValidationException e => (StatusCodes.Status400BadRequest, "Validation failed.", e.Message),
            BadHttpRequestException => (StatusCodes.Status400BadRequest, "The request body is invalid.", (string?)null),
            DomainForbiddenException e => (StatusCodes.Status403Forbidden, "Forbidden.", e.Message),
            DomainConflictException e => (StatusCodes.Status409Conflict, "Conflict.", e.Message),
            DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, "Conflict.", "The claim was changed by someone else. Reload and try again."),
            _ => (StatusCodes.Status500InternalServerError, "An unexpected error occurred.", null),
        };

        if (status == StatusCodes.Status500InternalServerError)
            logger.LogError(exception, "Unhandled exception for {Method} {Path}", http.Request.Method, http.Request.Path);
        else
            logger.LogInformation("Request failed with {Status}: {Type}", status, exception.GetType().Name);

        http.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            Exception = exception,
            ProblemDetails = new ProblemDetails { Status = status, Title = title, Detail = detail },
        });
    }
}
