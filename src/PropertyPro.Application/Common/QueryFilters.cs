using Microsoft.EntityFrameworkCore;

namespace PropertyPro.Application.Common;

/// <summary>
/// Names of the EF Core global query filters. Always ignore filters by name: a bare IgnoreQueryFilters() would also drop
/// the tenant filter and expose other organizations' records.
/// </summary>
public static class QueryFilters
{
    public const string SoftDelete = "SoftDelete";
    public const string Tenant = "Tenant";

    /// <summary>Includes archived (soft-deleted) rows; still limited to the caller's organization.</summary>
    public static IQueryable<T> IgnoreSoftDelete<T>(this IQueryable<T> query) where T : class => query.IgnoreQueryFilters([SoftDelete]);

    /// <summary>Platform-wide query (Super Admin statistics, duplicate checks). Never use it for data returned to organizations.</summary>
    public static IQueryable<T> IgnoreTenant<T>(this IQueryable<T> query) where T : class => query.IgnoreQueryFilters([Tenant]);
}
