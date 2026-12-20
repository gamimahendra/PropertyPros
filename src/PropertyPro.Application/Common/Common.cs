using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PropertyPro.Application.Common;

public class PagedResult<T>
{
    public IReadOnlyList<T> Items { get; init; } = Array.Empty<T>();
    public int TotalCount { get; init; }
    public int Page { get; init; }
    public int PageSize { get; init; }
    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);

    public static PagedResult<T> Create(IReadOnlyList<T> items, int total, int page, int pageSize) =>
        new() { Items = items, TotalCount = total, Page = page, PageSize = pageSize };
}

public abstract class PagedQuery
{
    private int _page = 1;
    private int _pageSize = 12;

    public int Page { get => _page; set => _page = value < 1 ? 1 : value; }
    /// <summary>Rows per page: 1–200. Values below 1 fall back to 12; values above 200 are capped at 200.</summary>
    public int PageSize { get => _pageSize; set => _pageSize = value < 1 ? 12 : Math.Min(value, 200); }
    public string? Q { get; set; }
    public string? Sort { get; set; }
    public int Skip => (Page - 1) * PageSize;
}

public class AppException : Exception
{
    public AppException(string message) : base(message) { }
}

public sealed class NotFoundException : AppException
{
    public NotFoundException(string entity, object key) : base($"{entity} '{key}' was not found.") { }
    /// <summary>Not-found with a ready-made, user-facing message.</summary>
    public NotFoundException(string message) : base(message) { }
}

public sealed class ForbiddenException : AppException
{
    public ForbiddenException(string message = "You do not have permission to perform this action.") : base(message) { }
}

public sealed class ConflictException : AppException
{
    public ConflictException(string message) : base(message) { }
}

public sealed class ValidationException : AppException
{
    public IDictionary<string, string[]> Errors { get; }

    public ValidationException(string field, string message) : base(message)
    {
        Errors = new Dictionary<string, string[]> { [field] = [message] };
    }

    public ValidationException(IDictionary<string, string[]> errors) : base("One or more validation errors occurred.")
    {
        Errors = errors;
    }
}

public static class Guard
{
    public static void Against(bool condition, string field, string message)
    {
        if (condition) throw new ValidationException(field, message);
    }
}

public static class SlugHelper
{
    private static readonly Regex NonAlnum = new("[^a-z0-9]+", RegexOptions.Compiled);

    public static string Slugify(string value)
    {
        var normalized = value.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        }
        var slug = NonAlnum.Replace(sb.ToString().ToLowerInvariant(), "-").Trim('-');
        return slug.Length > 120 ? slug[..120].Trim('-') : slug;
    }
}

public static class GeoHelper
{
    /// <summary>Great-circle distance in kilometres.</summary>
    public static double DistanceKm(double lat1, double lng1, double lat2, double lng2)
    {
        const double r = 6371;
        var dLat = ToRad(lat2 - lat1);
        var dLng = ToRad(lng2 - lng1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(ToRad(lat1)) * Math.Cos(ToRad(lat2)) * Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        return r * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    private static double ToRad(double deg) => deg * Math.PI / 180;
}

public static class PriceFormatter
{
    public static string Format(decimal amount)
    {
        if (amount >= 10_000_000) return $"₹ {Trim(amount / 10_000_000m)} Cr";
        if (amount >= 100_000) return $"₹ {Trim(amount / 100_000m)} Lakh";
        return "₹ " + amount.ToString("#,##,##0", CultureInfo.GetCultureInfo("en-IN"));
    }

    private static string Trim(decimal v) => Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture);
}

/// <summary>
/// Business-day boundaries. All timestamps are stored in UTC; "today" is computed in the agency's
/// time zone (India Standard Time by default, override via BusinessTime.TimeZone at startup).
/// </summary>
public static class BusinessTime
{
    public static TimeZoneInfo TimeZone { get; set; } = Resolve("Asia/Kolkata");

    public static DateTime TodayStartUtc()
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZone).Date;
        return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), TimeZone);
    }

    public static DateTime ToLocal(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), TimeZone);

    public static TimeZoneInfo Resolve(string id)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (Exception) { return TimeZoneInfo.CreateCustomTimeZone("IST", TimeSpan.FromHours(5.5), "India Standard Time", "IST"); }
    }
}

public static class DateRange
{
    /// <summary>
    /// Upper bound for "to" filters: a plain date (00:00) is treated as the whole day (inclusive);
    /// a timestamp sent by the client (e.g. local midnight expressed in UTC) is used as an exclusive bound.
    /// </summary>
    public static DateTime EndExclusive(DateTime to) => to.TimeOfDay == TimeSpan.Zero ? to.Date.AddDays(1) : to;
}


/// <summary>Human-readable labels for enum values in reports/exports ("IndependentHouse" → "Independent House").</summary>
public static class EnumLabels
{
    private static readonly System.Text.RegularExpressions.Regex Split = new("(?<=[a-z])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", System.Text.RegularExpressions.RegexOptions.Compiled);
    public static string Label(this Enum value)
    {
        var raw = value.ToString();
        return raw switch { "WhatsApp" => "WhatsApp", "Sale" => "Sale", _ => Split.Replace(raw, " ") };
    }
}
