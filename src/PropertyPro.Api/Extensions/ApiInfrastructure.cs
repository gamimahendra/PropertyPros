using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using PropertyPro.Application.Common;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Common;
using PropertyPro.Infrastructure.Services;

namespace PropertyPro.Api.Extensions;

/// <summary>Resolves the caller from the JWT principal.</summary>
public class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;
    public int? UserId => int.TryParse(Principal?.FindFirstValue(ClaimTypes.NameIdentifier) ?? Principal?.FindFirstValue("sub"), out var id) ? id : null;
    public string? UserName => Principal?.FindFirstValue("name") ?? Principal?.FindFirstValue(ClaimTypes.Name);
    public string? Role => Principal?.FindFirstValue(ClaimTypes.Role) ?? Principal?.FindFirstValue("role");
    public int? AgentId => int.TryParse(Principal?.FindFirstValue("agent_id"), out var id) ? id : null;
    public string? IpAddress => accessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
    public bool IsAdmin => Role == RoleNames.Admin;
    public bool IsAgent => Role == RoleNames.Agent;
    public bool IsSales => Role == RoleNames.Sales;
    public int? OrganizationId => int.TryParse(Principal?.FindFirstValue(AppClaims.OrganizationId), out var id) ? id : null;
    /// <summary>Administrator of the PropertyPro internal office (validated against the database on every request by SessionGuard).</summary>
    public bool IsSuperAdmin => IsAdmin && Principal?.FindFirstValue(AppClaims.InternalOrganization) == "1";
}

/// <summary>Maps application exceptions to RFC 7807 problem details. Unexpected errors are logged and hidden.</summary>
public class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger, IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        // Database constraint violations that slipped past service validation (e.g. two users saving at the same moment).
        // PostgreSQL SQLSTATE: 23505 unique_violation, 23503 foreign_key_violation, 23514 check_violation.
        var sqlState = (exception as Microsoft.EntityFrameworkCore.DbUpdateException)?.InnerException is Npgsql.PostgresException pg ? pg.SqlState : null;
        if (sqlState is "23505" or "23503" or "23514")
        {
            logger.LogWarning(exception, "Database constraint {SqlState} for {Method} {Path}", sqlState, context.Request.Method, context.Request.Path);
            context.Response.StatusCode = StatusCodes.Status409Conflict;
            return await problemDetails.TryWriteAsync(new ProblemDetailsContext
            {
                HttpContext = context, Exception = exception,
                ProblemDetails = new ProblemDetails
                {
                    Status = StatusCodes.Status409Conflict, Title = "Conflict", Instance = context.Request.Path,
                    Detail = sqlState != "23505"
                        ? "The change conflicts with related records or an allowed-values rule. Refresh and try again."
                        : "A record with the same unique value already exists.",
                    Extensions = { ["traceId"] = context.TraceIdentifier }
                }
            });
        }

        var (status, title) = exception switch
        {
            SubscriptionRestrictedException sr => (sr.Status, sr.Code switch
            {
                "subscription-expired" => "Subscription expired",
                "plan-limit" => "Plan limit reached",
                "feature-disabled" => "Module not included in your plan",
                _ => "Not allowed"
            }),
            ValidationException => (StatusCodes.Status400BadRequest, "Validation failed"),
            NotFoundException => (StatusCodes.Status404NotFound, "Not found"),
            ForbiddenException => (StatusCodes.Status403Forbidden, "Forbidden"),
            ConflictException => (StatusCodes.Status409Conflict, "Conflict"),
            UnauthorizedAccessException => (StatusCodes.Status403Forbidden, "Forbidden"),
            OperationCanceledException when context.RequestAborted.IsCancellationRequested =>
                (StatusCodes.Status499ClientClosedRequest, "Request cancelled"),
            _ => (StatusCodes.Status500InternalServerError, "An unexpected error occurred")
        };

        if (status == StatusCodes.Status500InternalServerError)
            logger.LogError(exception, "Unhandled exception for {Method} {Path}", context.Request.Method, context.Request.Path);
        else
            logger.LogInformation("{Status} {Type}: {Message}", status, exception.GetType().Name, exception.Message);

        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = status == 500 ? "Something went wrong on our side. Please try again." : exception.Message,
            Instance = context.Request.Path
        };
        if (exception is ValidationException ve)
            problem.Extensions["errors"] = ve.Errors;
        if (exception is SubscriptionRestrictedException restricted)
            problem.Extensions["code"] = restricted.Code;
        problem.Extensions["traceId"] = context.TraceIdentifier;

        context.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext { HttpContext = context, ProblemDetails = problem, Exception = exception });
    }
}

/// <summary>
/// The database returns DateTime with Kind=Unspecified. All timestamps are stored as UTC, so serialise them with a 'Z'
/// suffix and normalise incoming values to UTC.
/// </summary>
public class UtcDateTimeConverter : JsonConverter<DateTime>
{
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var value = reader.GetDateTime();
        return value.Kind switch
        {
            DateTimeKind.Local => value.ToUniversalTime(),
            DateTimeKind.Unspecified => DateTime.SpecifyKind(value, DateTimeKind.Utc),
            _ => value
        };
    }

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
    {
        var utc = value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : DateTime.SpecifyKind(value, DateTimeKind.Utc);
        writer.WriteStringValue(utc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"));
    }
}

public static class Policies
{
    public const string AdminOnly = nameof(AdminOnly);
    public const string Staff = nameof(Staff);
    public const string PropertyEditors = nameof(PropertyEditors);
    /// <summary>Admin and Sales — reports.</summary>
    public const string Managers = nameof(Managers);
    /// <summary>Administrator of the PropertyPro internal office: organizations, plans, subscriptions, platform settings.</summary>
    public const string SuperAdmin = nameof(SuperAdmin);
}

public static class ControllerExtensions
{
    public static IActionResult FileResult(this ControllerBase controller, Stream content, string contentType, string fileName, bool inline)
    {
        if (inline)
        {
            controller.Response.Headers.ContentDisposition = $"inline; filename=\"{fileName}\"";
            return controller.File(content, contentType);
        }
        return controller.File(content, contentType, fileName);
    }
}
