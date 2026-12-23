using PropertyPro.Application.Common;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Entities;

namespace PropertyPro.Tests;

/// <summary>Subscription date, state, reminder and amount rules (India calendar dates; end dates are inclusive).</summary>
public class SubscriptionRulesTests
{
    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    [Fact]
    public void Free_demo_is_exactly_30_days_including_the_start_day()
    {
        var end = SubscriptionRules.EndDate(D(2026, 12, 20), DurationUnits.Days, 30);
        Assert.Equal(D(2027, 1, 18), end);
        Assert.Equal(30, end.DayNumber - D(2026, 12, 20).DayNumber + 1);
    }

    [Theory]
    [InlineData(1, 2027, 1, 19)]
    [InlineData(2, 2027, 2, 19)]
    [InlineData(3, 2027, 3, 19)]
    [InlineData(6, 2027, 6, 19)]
    [InlineData(12, 2027, 12, 19)]
    public void Month_plans_use_calendar_months(int months, int y, int m, int d) =>
        Assert.Equal(D(y, m, d), SubscriptionRules.EndDate(D(2026, 12, 20), DurationUnits.Months, months));

    [Fact]
    public void Month_plan_across_a_leap_february()
    {
        Assert.Equal(D(2028, 2, 28), SubscriptionRules.EndDate(D(2028, 1, 29), DurationUnits.Months, 1));
        Assert.Equal(D(2028, 3, 28), SubscriptionRules.EndDate(D(2028, 2, 29), DurationUnits.Months, 1));
    }

    [Fact]
    public void Invalid_duration_is_rejected()
    {
        Assert.Throws<ValidationException>(() => SubscriptionRules.EndDate(D(2026, 12, 20), DurationUnits.Days, 0));
        Assert.Throws<ValidationException>(() => SubscriptionRules.EndDate(D(2026, 12, 20), "Weeks", 1));
    }

    [Fact]
    public void Active_renewal_continues_after_the_current_end()
    {
        Assert.Equal(D(2027, 1, 19), SubscriptionRules.RenewalStart(D(2027, 1, 18), D(2027, 1, 10)));
        Assert.Equal(D(2027, 1, 19), SubscriptionRules.RenewalStart(D(2027, 1, 18), D(2027, 1, 18))); // last day still active
    }

    [Fact]
    public void Expired_or_missing_subscription_renews_from_today()
    {
        Assert.Equal(D(2027, 1, 20), SubscriptionRules.RenewalStart(D(2027, 1, 18), D(2027, 1, 20)));
        Assert.Equal(D(2027, 1, 20), SubscriptionRules.RenewalStart(null, D(2027, 1, 20)));
    }

    [Theory]
    [InlineData(null, "none")]
    [InlineData(30, "none")]
    [InlineData(16, "none")]
    [InlineData(15, "yellow")]
    [InlineData(8, "yellow")]
    [InlineData(7, "orange")]
    [InlineData(2, "orange")]
    [InlineData(1, "red")]
    [InlineData(0, "red")]
    [InlineData(-1, "expired")]
    public void Reminder_colours_follow_the_remaining_days(int? remaining, string level) =>
        Assert.Equal(level, SubscriptionRules.ReminderLevel(remaining));

    [Fact]
    public void State_expires_the_day_after_the_end_date()
    {
        var end = D(2027, 1, 18);
        Assert.Equal(AccessStates.Active, SubscriptionRules.State(OrganizationStatuses.Active, false, end, end));
        Assert.Equal(AccessStates.Expired, SubscriptionRules.State(OrganizationStatuses.Active, false, end, end.AddDays(1)));
        Assert.Equal(AccessStates.NoPlan, SubscriptionRules.State(OrganizationStatuses.Active, false, null, end));
    }

    [Fact]
    public void Account_status_wins_over_dates_and_internal_office_never_expires()
    {
        var past = D(2020, 1, 1);
        var today = D(2027, 1, 20);
        Assert.Equal(AccessStates.Suspended, SubscriptionRules.State(OrganizationStatuses.Suspended, false, D(2030, 1, 1), today));
        Assert.Equal(AccessStates.PendingApproval, SubscriptionRules.State(OrganizationStatuses.PendingApproval, false, null, today));
        Assert.Equal(AccessStates.Rejected, SubscriptionRules.State(OrganizationStatuses.Rejected, false, null, today));
        Assert.Equal(AccessStates.Active, SubscriptionRules.State(OrganizationStatuses.Active, true, past, today));
    }

    [Fact]
    public void Final_amount_applies_discount_and_rejects_bad_values()
    {
        Assert.Equal(24999m, SubscriptionRules.FinalAmount(27999m, 3000m));
        Assert.Throws<ValidationException>(() => SubscriptionRules.FinalAmount(100m, 101m));
        Assert.Throws<ValidationException>(() => SubscriptionRules.FinalAmount(-1m, 0m));
        Assert.Throws<ValidationException>(() => SubscriptionRules.FinalAmount(100m, -1m));
    }

    [Theory]
    [InlineData("+91 98765-43210", "9876543210")]
    [InlineData("098765 43210", "9876543210")]
    [InlineData("9876543210", "9876543210")]
    public void Mobile_numbers_are_compared_by_last_ten_digits(string input, string expected) =>
        Assert.Equal(expected, SubscriptionRules.NormalizeMobile(input));

    [Fact]
    public void Organization_names_are_compared_ignoring_case_and_punctuation() =>
        Assert.Equal(SubscriptionRules.NormalizeName("Shree Ram Builders"), SubscriptionRules.NormalizeName("shree-ram  builders."));
}
