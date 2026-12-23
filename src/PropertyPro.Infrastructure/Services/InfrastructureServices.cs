using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Entities;
using PropertyPro.Infrastructure.Persistence;

namespace PropertyPro.Infrastructure.Services;

public class JwtOptions
{
    public const string Section = "Jwt";
    public string Issuer { get; set; } = "PropertyPro";
    public string Audience { get; set; } = "PropertyPro.Client";
    /// <summary>HMAC-SHA256 signing key — at least 32 characters. Override via user-secrets / environment in production.</summary>
    public string Key { get; set; } = "";
    public int ExpiryMinutes { get; set; } = 480;

    public SymmetricSecurityKey SigningKey() => new(Encoding.UTF8.GetBytes(Key));
}

public static class AppClaims
{
    public const string AgentId = "agent_id";
    /// <summary>Issue time in Unix milliseconds ("iat" only has seconds); used to honour "sign out everywhere".</summary>
    public const string IssuedAtMs = "iat_ms";
    public const string OrganizationId = "org_id";
    /// <summary>"1" for staff of the internal PropertyPro organization.</summary>
    public const string InternalOrganization = "org_int";
    /// <summary>"1" while a temporary password must be replaced.</summary>
    public const string MustChangePassword = "pwd_change";
}

public class TokenService(IOptions<JwtOptions> options) : ITokenService
{
    private readonly JwtOptions _options = options.Value;

    public (string Token, DateTime ExpiresAt) CreateToken(User user, string roleName, bool internalOrganization = false)
    {
        var issued = DateTime.UtcNow;
        var expires = issued.AddMinutes(_options.ExpiryMinutes);
        var claims = new Dictionary<string, object>
        {
            [JwtRegisteredClaimNames.Sub] = user.Id.ToString(),
            [JwtRegisteredClaimNames.Email] = user.Email,
            [JwtRegisteredClaimNames.Name] = user.FullName,
            [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString("N"),
            [ClaimTypes.Role] = roleName,
            [AppClaims.IssuedAtMs] = new DateTimeOffset(issued).ToUnixTimeMilliseconds().ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
        if (user.AgentId.HasValue) claims[AppClaims.AgentId] = user.AgentId.Value.ToString();
        if (user.OrganizationId.HasValue) claims[AppClaims.OrganizationId] = user.OrganizationId.Value.ToString();
        if (internalOrganization) claims[AppClaims.InternalOrganization] = "1";
        if (user.MustChangePassword) claims[AppClaims.MustChangePassword] = "1";

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            Expires = expires,
            IssuedAt = issued,
            Claims = claims,
            SigningCredentials = new SigningCredentials(_options.SigningKey(), SecurityAlgorithms.HmacSha256)
        };
        return (new JsonWebTokenHandler().CreateToken(descriptor), expires);
    }
}

/// <summary>Uses ASP.NET Core Identity's PBKDF2 password hasher (V3 format).</summary>
public class PasswordService : IPasswordService
{
    private readonly PasswordHasher<User> _hasher = new();

    public string Hash(User user, string password) => _hasher.HashPassword(user, password);

    public bool Verify(User user, string password)
    {
        // An account without a stored hash can never be signed in to; a malformed hash counts as a failed check.
        if (string.IsNullOrEmpty(user.PasswordHash) || string.IsNullOrEmpty(password)) return false;
        try
        {
            return _hasher.VerifyHashedPassword(user, user.PasswordHash, password) != PasswordVerificationResult.Failed;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

public class AuditService(AppDbContext db, ICurrentUser currentUser, ILogger<AuditService> logger) : IAuditService
{
    public async Task LogAsync(string action, string entityType, object? entityId = null, string? details = null, CancellationToken ct = default, int? userId = null, string? userName = null)
    {
        try
        {
            db.AuditLogs.Add(new AuditLog
            {
                Timestamp = DateTime.UtcNow,
                UserId = userId ?? currentUser.UserId,
                UserName = userName ?? currentUser.UserName ?? "Website visitor",
                Action = action,
                EntityType = entityType,
                EntityId = entityId?.ToString(),
                Details = details is { Length: > 1000 } ? details[..1000] : details,
                IpAddress = currentUser.IpAddress
            });
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            // Auditing must never break the business operation that triggered it.
            logger.LogError(ex, "Failed to write audit log {Action} {EntityType} {EntityId}", action, entityType, entityId);
        }
    }
}

public class FileStorageOptions
{
    public const string Section = "FileStorage";
    /// <summary>Root folder for uploads. Kept outside wwwroot so files are only reachable through the API.</summary>
    public string RootPath { get; set; } = "App_Data/uploads";
    /// <summary>Local (disk, default) or Database (PostgreSQL, for hosts without a persistent disk).</summary>
    public string Provider { get; set; } = "Local";
    /// <summary>Database provider only: uploads are refused beyond this total, so files can never fill the database.</summary>
    public int MaxTotalMegabytes { get; set; } = 500;
}

public class LocalFileStorage(IOptions<FileStorageOptions> options) : IFileStorage
{
    private readonly string _root = Path.GetFullPath(options.Value.RootPath);

    public async Task<StoredFile> SaveAsync(Stream content, string originalFileName, string contentType, string folder, CancellationToken ct = default)
    {
        var dir = SafeFolder(folder);
        Directory.CreateDirectory(dir);
        var ext = Path.GetExtension(originalFileName).ToLowerInvariant();
        var stored = $"{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid():N}{ext}";
        var path = Path.Combine(dir, stored);
        await using (var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            await content.CopyToAsync(fs, ct);
        return new StoredFile(stored, Path.GetFileName(originalFileName), contentType, new FileInfo(path).Length);
    }

    public Task<Stream?> OpenReadAsync(string folder, string storedFileName, CancellationToken ct = default)
    {
        var path = SafePath(folder, storedFileName);
        Stream? stream = File.Exists(path) ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true) : null;
        return Task.FromResult(stream);
    }

    public Task DeleteAsync(string folder, string storedFileName, CancellationToken ct = default)
    {
        var path = SafePath(folder, storedFileName);
        if (File.Exists(path)) File.Delete(path);
        return Task.CompletedTask;
    }

    private string SafeFolder(string folder)
    {
        var dir = Path.GetFullPath(Path.Combine(_root, folder));
        if (!dir.StartsWith(_root, StringComparison.Ordinal)) throw new UnauthorizedAccessException("Invalid storage folder.");
        return dir;
    }

    private string SafePath(string folder, string storedFileName)
    {
        var name = Path.GetFileName(storedFileName); // strips any path traversal
        var path = Path.GetFullPath(Path.Combine(SafeFolder(folder), name));
        if (!path.StartsWith(_root, StringComparison.Ordinal)) throw new UnauthorizedAccessException("Invalid file path.");
        return path;
    }
}
