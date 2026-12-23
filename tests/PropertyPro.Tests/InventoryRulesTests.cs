using PropertyPro.Application.Services;
using PropertyPro.Domain.Entities;
using PropertyPro.Domain.Enums;

namespace PropertyPro.Tests;

/// <summary>The single status rule behind the inventory colours, flat numbering and receipt wording.</summary>
public class InventoryRulesTests
{
    [Theory]
    [InlineData(PropertyStatus.Available, false, null, UnitStatuses.Available)]
    [InlineData(PropertyStatus.Draft, false, null, UnitStatuses.Available)]
    [InlineData(PropertyStatus.UnderOffer, false, BookingStatuses.Reserved, UnitStatuses.Reserved)]
    [InlineData(PropertyStatus.UnderOffer, false, BookingStatuses.Booked, UnitStatuses.BookingInProgress)]
    [InlineData(PropertyStatus.Sold, false, BookingStatuses.Completed, UnitStatuses.Sold)]
    [InlineData(PropertyStatus.Sold, false, null, UnitStatuses.Sold)]
    [InlineData(PropertyStatus.Available, true, null, UnitStatuses.Blocked)]
    [InlineData(PropertyStatus.Inactive, false, null, UnitStatuses.Blocked)]
    public void UnitStatus_is_derived_from_listing_and_active_booking(PropertyStatus status, bool blocked, string? booking, string expected) =>
        Assert.Equal(expected, InventoryRules.UnitStatus(status, blocked, booking));

    [Theory]
    [InlineData("{F}{U}", null, 5, 1, "501")]
    [InlineData("{F}{U}", null, 0, 3, "G03")]
    [InlineData("{W}-{F}{U}", "B", 1, 1, "B-101")]
    [InlineData("{W}-{F}{U}", null, 2, 4, "204")]
    [InlineData(null, "A", 12, 10, "1210")]
    public void UnitNumber_follows_the_format(string? format, string? wing, int floor, int position, string expected) =>
        Assert.Equal(expected, InventoryRules.UnitNumber(format, wing, floor, position));

    [Fact]
    public void ListFinalPrice_never_goes_below_zero()
    {
        Assert.Equal(5_050_000m, InventoryRules.ListFinalPrice(5_000_000m, 100_000m, 50_000m));
        Assert.Equal(0m, InventoryRules.ListFinalPrice(100m, null, 500m));
    }

    [Theory]
    [InlineData(100000, "Rupees One Lakh Only")]
    [InlineData(250000, "Rupees Two Lakh Fifty Thousand Only")]
    [InlineData(12500000, "Rupees One Crore Twenty Five Lakh Only")]
    [InlineData(1001.5, "Rupees One Thousand One and Fifty Paise Only")]
    public void AmountInWords_uses_the_Indian_system(decimal amount, string expected) =>
        Assert.Equal(expected, AmountInWords.Rupees(amount));
}
