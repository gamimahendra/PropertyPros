using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Entities;

namespace PropertyPro.Application.Common;

/// <summary>
/// Date rules for subscriptions. All dates are India calendar dates; <c>EndDate</c> is the last day with full access.
/// - Day plans (Free Demo): exactly N days, so a 30-day demo starting 1 Jan ends on 30 Jan.
/// - Month plans: calendar months. The period ends the day before the same date N months later
///   (1 Jan + 1 month → 31 Jan). When that date does not exist, .NET clamps it to the month's last day
///   (31 Jan + 1 month → 28/29 Feb, so the period ends 27/28 Feb).
/// </summary>
public static class SubscriptionRules
{
    public const int ReminderDays = 15;

    public static DateOnly EndDate(DateOnly start, string unit, int value)
    {
        if (value < 1) throw new ValidationException("durationValue", "Duration must be at least 1.");
        return unit switch
        {
            DurationUnits.Days => start.AddDays(value - 1),
            DurationUnits.Months => start.AddMonths(value).AddDays(-1),
            _ => throw new ValidationException("durationUnit", "Duration unit must be Days or Months.")
        };
    }

    /// <summary>
    /// Default start of a renewal: the day after the current end while the subscription is still running (no paid days
    /// are lost), otherwise today.
    /// </summary>
    public static DateOnly RenewalStart(DateOnly? currentEnd, DateOnly today) =>
        currentEnd is { } end && end >= today ? end.AddDays(1) : today;

    /// <summary>Days left after today: 0 on the last day, negative once expired.</summary>
    public static int RemainingDays(DateOnly end, DateOnly today) => end.DayNumber - today.DayNumber;

    public static string State(string status, bool isInternal, DateOnly? end, DateOnly today)
    {
        if (isInternal) return AccessStates.Active;
        return status switch
        {
            OrganizationStatuses.PendingApproval => AccessStates.PendingApproval,
            OrganizationStatuses.Rejected => AccessStates.Rejected,
            OrganizationStatuses.Suspended => AccessStates.Suspended,
            _ when end is null => AccessStates.NoPlan,
            _ when end.Value < today => AccessStates.Expired,
            _ => AccessStates.Active
        };
    }

    /// <summary>Reminder colour: none above 15 days; yellow 15–8; orange 7–2; red on the last day or when 1 day is left; expired after.</summary>
    public static string ReminderLevel(int? remaining) => remaining switch
    {
        null => "none",
        < 0 => "expired",
        <= 1 => "red",
        <= 7 => "orange",
        <= ReminderDays => "yellow",
        _ => "none"
    };

    public static decimal FinalAmount(decimal amount, decimal discount)
    {
        if (amount < 0) throw new ValidationException("amount", "Amount cannot be negative.");
        if (discount < 0) throw new ValidationException("discountAmount", "Discount cannot be negative.");
        if (discount > amount) throw new ValidationException("discountAmount", "Discount cannot be more than the amount.");
        return decimal.Round(amount - discount, 2);
    }

    /// <summary>"9876543210" from "+91 98765-43210".</summary>
    public static string NormalizeMobile(string? mobile)
    {
        var digits = new string((mobile ?? "").Where(char.IsDigit).ToArray());
        return digits.Length > 10 ? digits[^10..] : digits;
    }

    public static string NormalizeName(string? name) =>
        new string((name ?? "").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
}

/// <summary>An organization's subscription does not allow this request. The API answers with the given status and code.</summary>
public sealed class SubscriptionRestrictedException(string code, string message, int status = 403) : AppException(message)
{
    public string Code { get; } = code;
    public int Status { get; } = status;
}
