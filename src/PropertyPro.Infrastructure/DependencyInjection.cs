using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PropertyPro.Application.Interfaces;
using PropertyPro.Application.Services;
using PropertyPro.Infrastructure.Persistence;
using PropertyPro.Infrastructure.Persistence.Seed;
using PropertyPro.Infrastructure.Services;

namespace PropertyPro.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
                               ?? throw new InvalidOperationException("Connection string 'DefaultConnection' is not configured.");

        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(connectionString, sql =>
            {
                sql.EnableRetryOnFailure(3);
                sql.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery);
                sql.CommandTimeout(30);
            })
            // Children of a soft-deleted parent (media, documents, amenities, favourites of a deleted property; activities
            // of a deleted lead; deals of a deleted customer) are meant to disappear with it. EF warns about exactly that
            // interaction for required navigations, so the warning is acknowledged here instead of on every startup.
            .ConfigureWarnings(w => w.Ignore(CoreEventId.PossibleIncorrectRequiredNavigationWithQueryFilterInteractionWarning)));
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());

        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.Section));
        services.Configure<FileStorageOptions>(configuration.GetSection(FileStorageOptions.Section));

        services.AddSingleton<ITokenService, TokenService>();
        services.AddSingleton<IPasswordService, PasswordService>();
        switch (configuration["FileStorage:Provider"]?.Trim().ToLowerInvariant())
        {
            case null or "" or "local": services.AddSingleton<IFileStorage, LocalFileStorage>(); break;
            case "database": services.AddSingleton<IFileStorage, DatabaseFileStorage>(); break;
            case var other: throw new InvalidOperationException($"FileStorage:Provider '{other}' is not supported (use Local or Database).");
        }
        services.AddScoped<IAuditService, AuditService>();
        services.AddMemoryCache();
        services.AddScoped<ISessionGuard, SessionGuard>();
        services.AddScoped<IExclusiveLock, SqlExclusiveLock>();
        services.AddScoped<DbSeeder>();

        // Application services
        services.AddScoped<PropertyService>();
        services.AddScoped<LeadService>();
        services.AddScoped<CustomerService>();
        services.AddScoped<SiteVisitService>();
        services.AddScoped<FollowUpService>();
        services.AddScoped<AgentService>();
        services.AddScoped<DashboardService>();
        services.AddScoped<ReportService>();
        services.AddScoped<AuthService>();
        services.AddScoped<UserService>();
        services.AddScoped<AuditQueryService>();
        services.AddScoped<MasterDataService>();
        services.AddScoped<PublicFormService>();
        services.AddScoped<SettingsService>();
        services.AddScoped<FavoriteService>();
        services.AddScoped<VisitorService>();
        services.AddScoped<BookingService>();
        services.AddScoped<InventoryService>();
        services.AddScoped<CustomerDocumentService>();
        services.AddScoped<Customer360Service>();
        services.AddSingleton<IClock, AppClock>();
        services.AddScoped<ISubscriptionAccess, SubscriptionAccess>();
        services.AddScoped<PlatformService>();
        services.AddScoped<MySubscriptionService>();
        services.AddScoped<SubscriptionLimits>();
        services.AddScoped<BusinessRegistrationService>();
        return services;
    }

    /// <summary>
    /// The schema is created by the SQL scripts in /Database/PostgreSQL (01-install.sql) — the API never creates,
    /// drops or migrates tables. On start-up it only checks the connection, ensures the roles exist and (once) creates the first
    /// administrator from configuration.
    /// </summary>
    public static async Task InitialiseDatabaseAsync(this IServiceProvider services, ILogger logger)
    {
        using var scope = services.CreateScope();
        try
        {
            await scope.ServiceProvider.GetRequiredService<DbSeeder>().SeedAsync();
        }
        catch (Exception ex)
        {
            // Keep the API running so /health and the error messages are visible; requests will fail until the database is fixed.
            logger.LogError(ex, "Database start-up check failed. Is PostgreSQL running and is ConnectionStrings:DefaultConnection correct?");
        }
    }
}
