using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PropertyPro.Application.Common;
using PropertyPro.Application.Dtos;
using PropertyPro.Application.Interfaces;
using PropertyPro.Application.Services;
using PropertyPro.Infrastructure.Persistence;

namespace PropertyPro.Api;

public sealed class PropertyCreation(AppDbContext db, PropertyService properties, ICurrentUser actor, IConfiguration config, MailWakeup wakeup)
{
    public Task<PropertyDetailDto> SaveAsync(PropertyUpsertDto input, Guid requestId, CancellationToken ct)
    {
        var creatorId = actor.UserId ?? throw new ForbiddenException();
        var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)));
        return db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            var existing = await db.Set<PropertyEmail>().SingleOrDefaultAsync(
                item => item.CreatorId == creatorId && item.RequestId == requestId, ct);
            if (existing != null)
            {
                if (existing.RequestHash != hash)
                    throw new ConflictException($"Submission already created property {existing.PropertyId}. Open that property to edit it.");
                return await properties.GetAsync(existing.PropertyId, ct);
            }

            var property = await properties.CreateAsync(input, ct);
            var body = $"""
                Property #{property.Id} ({property.PropertyCode})
                {property.Title}
                Type: {property.PropertyType}
                Location: {property.Address}, {property.Locality}, {property.City}
                Price: INR {property.Price:N2}
                Created: {property.CreatedDate:u}
                Status at creation: {property.Status}
                """;
            if (Uri.TryCreate(config["PropertyNotifications:PublicUrl"], UriKind.Absolute, out var origin)
                && origin.Scheme == Uri.UriSchemeHttps && origin.UserInfo.Length == 0)
                body += Environment.NewLine + new Uri(origin, $"/admin/properties/{property.Id}");

            db.Add(new PropertyEmail
            {
                PropertyId = property.Id,
                CreatorId = creatorId,
                RequestId = requestId,
                RequestHash = hash,
                Recipient = config["PropertyNotifications:Recipient"]?.Trim() ?? "",
                Body = body,
                AvailableAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            wakeup.Signal();
            return property;
        });
    }
}
