using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Common;
using PropertyPro.Domain.Entities;

namespace PropertyPro.Infrastructure.Persistence.Seed;

/// <summary>
/// Start-up checks for the SQL Server database created by the scripts in /Database.
/// - Verifies the database is reachable and the PropertyPro tables exist (clear message if the scripts were not run).
/// - Makes sure the four roles exist.
/// - Creates the FIRST administrator only when none exists, from configuration (User Secrets / environment):
///   Bootstrap:AdminEmail, Bootstrap:AdminPassword, Bootstrap:AdminName. There is no built-in default password.
/// Demo data comes from Database/PropertyPro_SeedData.sql, never from code.
/// </summary>
public class DbSeeder(AppDbContext db, IPasswordService passwords, IConfiguration configuration, ILogger<DbSeeder> logger)
{
    public async Task SeedAsync(CancellationToken ct = default)
    {
        try
        {
            if (!await db.Database.CanConnectAsync(ct))
            {
                logger.LogError("Cannot connect to SQL Server with ConnectionStrings:DefaultConnection. Check the server name and that PropertyProDB exists (run Database/PropertyPro_CompleteSetup.sql).");
                return;
            }
            await db.Roles.AnyAsync(ct);
        }
        catch (SqlException ex) when (ex.Number == 208) // invalid object name → tables missing
        {
            logger.LogError("PropertyProDB has no PropertyPro tables yet. Run Database/PropertyPro_CompleteSetup.sql in SSMS, then restart the API.");
            return;
        }

        foreach (var (name, description) in new[]
                 {
                     (RoleNames.Admin, "Owner / administrator — full access"),
                     (RoleNames.Sales, "Sales executive — leads, customers, visits, follow-ups and reports"),
                     (RoleNames.Agent, "Field agent — own listings, leads, visits and follow-ups"),
                     (RoleNames.Customer, "Website visitor — favourites and enquiries, no admin access")
                 })
        {
            if (!await db.Roles.AnyAsync(r => r.Name == name, ct)) db.Roles.Add(new Role { Name = name, Description = description });
        }
        await db.SaveChangesAsync(ct);

        var adminRole = await db.Roles.FirstAsync(r => r.Name == RoleNames.Admin, ct);
        if (await db.Users.AnyAsync(u => u.RoleId == adminRole.Id && u.IsActive, ct)) return;

        var email = configuration["Bootstrap:AdminEmail"]?.Trim();
        var password = configuration["Bootstrap:AdminPassword"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("No administrator account exists yet. Set Bootstrap:AdminEmail and Bootstrap:AdminPassword with 'dotnet user-secrets' (see README) and restart the API to create it.");
            return;
        }
        if (password.Length < 10 || !password.Any(char.IsUpper) || !password.Any(char.IsLower) || !password.Any(char.IsDigit))
        {
            logger.LogError("Bootstrap:AdminPassword must be at least 10 characters with upper-case, lower-case letters and a digit. The administrator was not created.");
            return;
        }
        var normalized = email.ToUpperInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.NormalizedEmail == normalized, ct);
        if (user is null)
        {
            user = new User { FullName = configuration["Bootstrap:AdminName"]?.Trim() is { Length: > 1 } n ? n : "Administrator", Email = email, NormalizedEmail = normalized };
            db.Users.Add(user);
        }
        user.RoleId = adminRole.Id;
        user.IsActive = true;
        user.PasswordHash = passwords.Hash(user, password);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Created the first administrator {Email}. Remove Bootstrap:AdminPassword from your secrets now.", email);
    }
}
