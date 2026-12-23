using System.Security.Claims;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.IdentityModel.Tokens;
using PropertyPro.Api.Extensions;
using PropertyPro.Application.Common;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Common;
using PropertyPro.Infrastructure;
using PropertyPro.Infrastructure.Services;
var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

// Development convenience: without a configured signing key, use a random per-process key
// (tokens stop working when the API restarts). Set Jwt:Key with user-secrets to keep sessions across restarts.
// Outside Development a missing key is a startup error.
var generatedDevKey = false;
if (builder.Environment.IsDevelopment() && string.IsNullOrWhiteSpace(config["Jwt:Key"]))
{
    config["Jwt:Key"] = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));
    generatedDevKey = true;
}

// ───────────── Services ─────────────
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddScoped<ITenantContext, PropertyPro.Api.Middleware.TenantContext>();
builder.Services.AddInfrastructure(config);

builder.Services
    .AddControllers(o => o.Filters.Add(new ProducesAttribute("application/json")))
    .AddJsonOptions(o =>
    {
        o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        o.JsonSerializerOptions.Converters.Add(new UtcDateTimeConverter());
        o.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
    })
    .ConfigureApiBehaviorOptions(o =>
    {
        // Return the same problem-details shape for model validation as for service validation.
        o.InvalidModelStateResponseFactory = ctx =>
        {
            var problem = new ValidationProblemDetails(ctx.ModelState)
            {
                Title = "Validation failed",
                Status = StatusCodes.Status400BadRequest,
                Detail = "Please correct the highlighted fields.",
                Instance = ctx.HttpContext.Request.Path
            };
            return new BadRequestObjectResult(problem);
        };
    });

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();
builder.Services.AddResponseCaching();
builder.Services.AddResponseCompression(o =>
{
    o.EnableForHttps = true;
    o.Providers.Add<BrotliCompressionProvider>();
    o.Providers.Add<GzipCompressionProvider>();
});

var jwt = config.GetSection(JwtOptions.Section).Get<JwtOptions>() ?? new JwtOptions();
if (string.IsNullOrWhiteSpace(jwt.Key) || jwt.Key.Length < 32)
    throw new InvalidOperationException("Jwt:Key must be configured with at least 32 characters (use user-secrets or an environment variable).");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = jwt.SigningKey(),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1),
            NameClaimType = "name",
            RoleClaimType = ClaimTypes.Role
        };
        // Every request re-checks the account: deactivated users, changed roles and signed-out tokens are refused at once.
        o.Events = new JwtBearerEvents
        {
            OnTokenValidated = async ctx =>
            {
                var principal = ctx.Principal!;
                var token = ctx.SecurityToken as Microsoft.IdentityModel.JsonWebTokens.JsonWebToken;
                if (!int.TryParse(principal.FindFirstValue("sub"), out var userId) || token is null)
                {
                    ctx.Fail("Invalid session.");
                    return;
                }
                var issued = long.TryParse(principal.FindFirstValue(AppClaims.IssuedAtMs), out var ms)
                    ? DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime
                    : token.IssuedAt;
                int? agentId = int.TryParse(principal.FindFirstValue(AppClaims.AgentId), out var a) ? a : null;
                var guard = ctx.HttpContext.RequestServices.GetRequiredService<ISessionGuard>();
                int? orgId = int.TryParse(principal.FindFirstValue(AppClaims.OrganizationId), out var o) ? o : null;
                var claims = new SessionClaims(userId, principal.FindFirstValue(ClaimTypes.Role), agentId, orgId,
                    principal.FindFirstValue(AppClaims.InternalOrganization) == "1", principal.FindFirstValue(AppClaims.MustChangePassword) == "1", issued);
                if (!await guard.IsValidAsync(claims, ctx.HttpContext.RequestAborted))
                    ctx.Fail("Your session has ended. Please sign in again.");
            }
        };
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.AdminOnly, p => p.RequireRole(RoleNames.Admin))
    .AddPolicy(Policies.SuperAdmin, p => p.RequireRole(RoleNames.Admin).RequireClaim(AppClaims.InternalOrganization, "1"))
    .AddPolicy(Policies.Staff, p => p.RequireRole(RoleNames.All))
    .AddPolicy(Policies.Managers, p => p.RequireRole(RoleNames.Admin, RoleNames.Sales))
    .AddPolicy(Policies.PropertyEditors, p => p.RequireRole(RoleNames.Admin, RoleNames.Agent));

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "anon",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
    o.AddPolicy("public-forms", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "anon",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 8, Window = TimeSpan.FromMinutes(1) }));
    o.AddPolicy("business-registration", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "anon",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 3, Window = TimeSpan.FromMinutes(10) }));
});

var origins = config.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:4200"];
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod()
.WithExposedHeaders("Content-Disposition").SetPreflightMaxAge(TimeSpan.FromHours(2))));

builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    // By default only a proxy on this machine (nginx) is trusted. On a platform where the API is reachable solely through
    // the platform's own proxy (Render), Proxy:TrustPlatformProxy accepts it; Proxy:ClientIpHeader names the header that
    // proxy itself sets, so visitors keep separate rate limits and cannot choose their own address.
    if (!config.GetValue<bool>("Proxy:TrustPlatformProxy")) return;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
    if (config["Proxy:ClientIpHeader"] is { Length: > 0 } header) o.ForwardedForHeaderName = header;
});

if (!string.IsNullOrWhiteSpace(config["Site:TimeZone"]))
    BusinessTime.TimeZone = BusinessTime.Resolve(config["Site:TimeZone"]!);

// ───────────── Pipeline ─────────────
builder.Services.AddScoped<PropertyPro.Api.PropertyCreation>();
builder.Services.AddSingleton<PropertyPro.Api.MailSender>();
builder.Services.AddSingleton<PropertyPro.Api.MailWakeup>();
builder.Services.AddSingleton<PropertyPro.Api.PasswordResetTokens>();
builder.Services.AddHostedService<PropertyPro.Api.PropertyMailWorker>();
builder.Services.AddHostedService<PropertyPro.Api.Middleware.ListingVisibilityWorker>();
var app = builder.Build();

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
if (!app.Environment.IsDevelopment()) app.UseHsts();

app.Use(async (ctx, next) =>
{
    var h = ctx.Response.Headers;
    h.XContentTypeOptions = "nosniff";
    h.XFrameOptions = "DENY";
    h["Referrer-Policy"] = "strict-origin-when-cross-origin";
    h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(self)";
    await next();
});

app.UseResponseCompression();
app.UseCors();
app.UseResponseCaching();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<PropertyPro.Api.Middleware.SubscriptionGate>();

if (app.Environment.IsDevelopment()) app.MapOpenApi();
app.MapHealthChecks("/health");
app.MapControllers();

if (generatedDevKey)
    app.Logger.LogWarning("Jwt:Key is not configured — using a temporary development key. Run: dotnet user-secrets set \"Jwt:Key\" \"<random 48+ chars>\"");

// Legacy bootstrap requires explicit opt-in. Builder Leads deployment is manual.
if (app.Configuration.GetValue<bool>("Bootstrap:EnableStartupSeed"))
    await app.Services.InitialiseDatabaseAsync(app.Logger);

app.Run();

