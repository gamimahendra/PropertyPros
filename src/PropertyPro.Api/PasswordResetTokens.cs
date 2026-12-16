using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace PropertyPro.Api;

/// <summary>
/// Stateless, single-use password-reset tokens: "userId.expiry.signature", signed with a key derived from Jwt:Key.
/// The signature covers the user's current password hash, so a token stops working as soon as the password changes.
/// </summary>
public sealed class PasswordResetTokens(IConfiguration config)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);

    private byte[] Key => SHA256.HashData(Encoding.UTF8.GetBytes("password-reset|" + (config["Jwt:Key"] ?? throw new InvalidOperationException("Jwt:Key is not configured."))));

    public string Create(int userId, string passwordHash, DateTime? nowUtc = null)
    {
        var expires = new DateTimeOffset(nowUtc ?? DateTime.UtcNow).Add(Lifetime).ToUnixTimeSeconds();
        var payload = $"{userId}.{expires}";
        return WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes($"{payload}.{Sign(payload, passwordHash)}"));
    }

    /// <summary>Reads the user id without trusting it; call <see cref="IsValid"/> with that user's hash before acting.</summary>
    public static int? ReadUserId(string token)
    {
        var parts = Decode(token);
        return parts != null && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : null;
    }

    public bool IsValid(string token, int userId, string passwordHash, DateTime? nowUtc = null)
    {
        var parts = Decode(token);
        if (parts is null || parts[0] != userId.ToString(CultureInfo.InvariantCulture)) return false;
        if (!long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var exp)) return false;
        if (DateTimeOffset.FromUnixTimeSeconds(exp) < new DateTimeOffset(nowUtc ?? DateTime.UtcNow)) return false;
        var expected = Encoding.ASCII.GetBytes(Sign($"{parts[0]}.{parts[1]}", passwordHash));
        return CryptographicOperations.FixedTimeEquals(expected, Encoding.ASCII.GetBytes(parts[2]));
    }

    private string Sign(string payload, string passwordHash) =>
        Convert.ToHexString(HMACSHA256.HashData(Key, Encoding.UTF8.GetBytes($"{payload}|{passwordHash}")));

    private static string[]? Decode(string token)
    {
        try
        {
            var parts = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token ?? "")).Split('.');
            return parts.Length == 3 ? parts : null;
        }
        catch (FormatException) { return null; }
    }
}
