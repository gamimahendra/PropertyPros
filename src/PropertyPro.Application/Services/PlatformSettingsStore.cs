using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PropertyPro.Application.Dtos;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Entities;

namespace PropertyPro.Application.Services;

/// <summary>
/// Super Admin contact details and the platform policy, stored once as JSON in AppSettings (key "Platform") and read by
/// every screen that shows them (expired page, renewal reminder, My Subscription, invoices).
/// </summary>
public static class PlatformSettingsStore
{
    public const string Key = "Platform";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task<PlatformContactDto> GetAsync(IAppDbContext db, CancellationToken ct)
    {
        var raw = await db.AppSettings.AsNoTracking().Where(s => s.Key == Key).Select(s => s.Value).FirstOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(raw)) return new PlatformContactDto("", "", "", false);
        try { return JsonSerializer.Deserialize<PlatformContactDto>(raw, Json) ?? new PlatformContactDto("", "", "", false); }
        catch (JsonException) { return new PlatformContactDto("", "", "", false); }
    }

    public static async Task SaveAsync(IAppDbContext db, PlatformContactDto dto, int? userId, CancellationToken ct)
    {
        var row = await db.AppSettings.FirstOrDefaultAsync(s => s.Key == Key, ct);
        if (row is null) { row = new AppSetting { Key = Key }; db.AppSettings.Add(row); }
        row.Value = JsonSerializer.Serialize(dto with { Name = dto.Name.Trim(), Mobile = dto.Mobile.Trim(), WhatsApp = dto.WhatsApp.Trim() }, Json);
        row.ModifiedDate = DateTime.UtcNow;
        row.ModifiedByUserId = userId;
        await db.SaveChangesAsync(ct);
    }
}
