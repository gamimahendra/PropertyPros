using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using PropertyPro.Application.Common;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Common;
using PropertyPro.Domain.Entities;
using PropertyPro.Infrastructure.Services;

namespace PropertyPro.Api.Middleware;

/// <summary>
/// Per-request organization scope. Staff are restricted to the organization in their token (validated by SessionGuard);
/// anonymous visitors, website customers and background work are unrestricted, but only reach public endpoints, and
/// public listings are limited to organizations whose listings are visible.
/// </summary>
public sealed class TenantContext(IHttpContextAccessor accessor) : ITenantContext
{
    private readonly Stack<(int Org, bool Internal)> _scopes = new();

    private ClaimsPrincipal? User => accessor.HttpContext?.User;
    private bool IsStaff => User?.Identity?.IsAuthenticated == true && User.FindFirstValue(ClaimTypes.Role) is { } r && r != RoleNames.Customer;

    public int? OrganizationId =>
        _scopes.Count > 0 ? _scopes.Peek().Org
        : !IsStaff ? null
        // A staff token always carries its organization; a missing claim matches nothing rather than everything.
        : int.TryParse(User!.FindFirstValue(AppClaims.OrganizationId), out var id) ? id : -1;

    public bool Unrestricted => OrganizationId is null;

    public bool IsInternalOrganization =>
        _scopes.Count > 0 ? _scopes.Peek().Internal : IsStaff && User!.FindFirstValue(AppClaims.InternalOrganization) == "1";

    public IDisposable Use(int organizationId, bool isInternal = false)
    {
        _scopes.Push((organizationId, isInternal));
        return new Pop(_scopes);
    }

    private sealed class Pop(Stack<(int, bool)> stack) : IDisposable
    {
        private bool _done;
        public void Dispose() { if (!_done) { stack.Pop(); _done = true; } }
    }
}

/// <summary>
/// Enforces the subscription on the server for every signed-in staff request:
/// - a temporary password must be changed first (428);
/// - suspended, rejected or pending organizations are refused (403);
/// - after expiry the account is read-only: viewing and exporting history work, creating, editing and deleting do not (402);
/// - modules switched off for the plan are refused (403, code feature-disabled).
/// The browser hides the same things, but this is the check that counts.
/// </summary>
public sealed class SubscriptionGate(RequestDelegate next)
{
    // Reachable while a temporary password is pending.
    private static readonly string[] PasswordChangeAllowed = ["/api/auth/me", "/api/auth/logout", "/api/auth/change-password", "/api/my-subscription/status"];
    // Reachable when the organization cannot work (expired, suspended, pending).
    private static readonly string[] AlwaysAllowed = ["/api/auth/me", "/api/auth/logout", "/api/auth/change-password", "/api/my-subscription", "/api/master"];

    private static readonly (string Prefix, string Feature)[] FeatureRoutes =
    [
        ("/api/visitors", PlanFeatures.QrVisitors),
        ("/api/inventory", PlanFeatures.Projects),
        ("/api/bookings", PlanFeatures.Bookings),
        ("/api/payments", PlanFeatures.Payments),
        ("/api/customers", PlanFeatures.Customers),
        ("/api/leads", PlanFeatures.Leads),
        ("/api/follow-ups", PlanFeatures.Leads),
        ("/api/agents", PlanFeatures.Agents),
        ("/api/reports", PlanFeatures.Reports),
        ("/api/site-visits", PlanFeatures.SiteVisits),
        ("/api/properties", PlanFeatures.Properties),
    ];

    public async Task InvokeAsync(HttpContext ctx, ISubscriptionAccess access)
    {
        var user = ctx.User;
        var path = ctx.Request.Path.Value?.TrimEnd('/').ToLowerInvariant() ?? "";
        if (user.Identity?.IsAuthenticated != true || !path.StartsWith("/api/") || path.StartsWith("/api/public"))
        {
            await next(ctx);
            return;
        }

        if (user.FindFirstValue(AppClaims.MustChangePassword) == "1" && !Starts(path, PasswordChangeAllowed))
        {
            await RefuseAsync(ctx, StatusCodes.Status428PreconditionRequired, "password-change-required", "Change your temporary password to continue.");
            return;
        }

        var role = user.FindFirstValue(ClaimTypes.Role);
        if (role is null or RoleNames.Customer || user.FindFirstValue(AppClaims.InternalOrganization) == "1")
        {
            await next(ctx);
            return;
        }

        if (!int.TryParse(user.FindFirstValue(AppClaims.OrganizationId), out var orgId) || await access.GetAsync(orgId, ctx.RequestAborted) is not { } org)
        {
            await RefuseAsync(ctx, StatusCodes.Status403Forbidden, "no-organization", "Your account is not linked to an active organization.");
            return;
        }

        // Super Admin areas never open for a customer organization, whatever its plan.
        if (path.StartsWith("/api/platform"))
        {
            await RefuseAsync(ctx, StatusCodes.Status403Forbidden, "forbidden", "Only the PropertyPro Super Admin can do this.");
            return;
        }

        if (Starts(path, AlwaysAllowed)) { await next(ctx); return; }

        switch (org.State)
        {
            case AccessStates.Suspended:
                await RefuseAsync(ctx, StatusCodes.Status403Forbidden, "organization-suspended", "Your organization's account is suspended. Please contact PropertyPro.");
                return;
            case AccessStates.PendingApproval:
                await RefuseAsync(ctx, StatusCodes.Status403Forbidden, "organization-pending", "Your registration is waiting for approval.");
                return;
            case AccessStates.Rejected:
                await RefuseAsync(ctx, StatusCodes.Status403Forbidden, "organization-rejected", "Your registration was not approved. Please contact PropertyPro.");
                return;
            case AccessStates.Expired or AccessStates.NoPlan when !IsRead(ctx.Request.Method, path):
                await RefuseAsync(ctx, StatusCodes.Status402PaymentRequired, "subscription-expired",
                    org.State == AccessStates.NoPlan
                        ? "No subscription is active for your organization yet. Please contact PropertyPro to activate a plan."
                        : $"Your PropertyPro subscription expired on {org.EndDate:dd MMM yyyy}. You can view and export your records, but changes need a renewal.");
                return;
        }

        var feature = path.Contains("/visitor-qr") ? PlanFeatures.QrVisitors : FeatureRoutes.FirstOrDefault(r => path.StartsWith(r.Prefix)).Feature;
        if (feature is not null && !org.HasFeature(feature))
        {
            await RefuseAsync(ctx, StatusCodes.Status403Forbidden, "feature-disabled",
                $"{PlanFeatures.Labels[feature]} is not included in your {org.PlanName ?? "current"} plan. Please upgrade to use it.");
            return;
        }
        if (IsDownload(path) && !org.HasFeature(PlanFeatures.Downloads))
        {
            await RefuseAsync(ctx, StatusCodes.Status403Forbidden, "feature-disabled", $"PDF and Excel downloads are not included in your {org.PlanName ?? "current"} plan.");
            return;
        }

        await next(ctx);
    }

    private static bool Starts(string path, string[] prefixes) => prefixes.Any(p => path == p || path.StartsWith(p + "/"));

    /// <summary>Reads, plus the "report exported" audit note (a POST that changes no business data).</summary>
    private static bool IsRead(string method, string path) =>
        HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method)
        || (HttpMethods.IsPost(method) && path.StartsWith("/api/reports/") && path.EndsWith("/exported"));

    private static bool IsDownload(string path) => path.EndsWith("/export") || path.EndsWith("/exported") || path.EndsWith("/csv");

    private static Task RefuseAsync(HttpContext ctx, int status, string code, string message)
    {
        ctx.Response.StatusCode = status;
        var problem = new ProblemDetails { Status = status, Title = message, Detail = message, Instance = ctx.Request.Path };
        problem.Extensions["code"] = code;
        return ctx.Response.WriteAsJsonAsync(problem, (System.Text.Json.JsonSerializerOptions?)null, "application/problem+json");
    }
}

/// <summary>Refreshes public listing visibility every few minutes, so listings disappear on the day a subscription expires.</summary>
public sealed class ListingVisibilityWorker(IServiceScopeFactory scopes, IConfiguration config, ILogger<ListingVisibilityWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(BackgroundInterval.From(config));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<ISubscriptionAccess>().RefreshListingVisibilityAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) { logger.LogWarning(ex, "Listing visibility refresh failed."); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
