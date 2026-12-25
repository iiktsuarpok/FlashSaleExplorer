using FlashSaleExplorer.Domain.Common;
using FlashSaleExplorer.Domain.Retailers;

namespace FlashSaleExplorer.Domain.Tests;

public sealed class DomainHelpersTests
{
    [Fact]
    public void RetailCategory_HasExactlyTenApprovedKeys()
    {
        Assert.Equal(10, RetailCategory.All.Count);
        Assert.True(RetailCategory.IsValid("electronics"));
        Assert.True(RetailCategory.IsValid("home_garden"));
        Assert.True(RetailCategory.IsValid("other"));
        Assert.False(RetailCategory.IsValid("unknown_category"));
        Assert.False(RetailCategory.IsValid(""));
    }

    [Fact]
    public void RetailerNameNormalizer_FoldsFrenchAccentsAndSpaces()
    {
        Assert.Equal("cafe quebec", RetailerNameNormalizer.NormalizeName("  Café   Québec "));
        Assert.Equal("cafe-quebec-plus", RetailerNameNormalizer.GenerateSlug("Café Québec & Plus!"));
    }

    [Theory]
    [InlineData("https://example.ca/logo.png", true, true)]
    [InlineData("http://example.ca/sale", true, false)]
    [InlineData("ftp://example.ca/file", false, false)]
    [InlineData("file:///c:/windows/win.ini", false, false)]
    [InlineData("javascript:alert(1)", false, false)]
    [InlineData("not-a-url", false, false)]
    [InlineData("", false, false)]
    public void UrlRules_ValidateSchemesStrictly(string input, bool expectedHttpOrHttps, bool expectedHttpsOnly)
    {
        Assert.Equal(expectedHttpOrHttps, UrlRules.IsValidHttpOrHttpsUrl(input));
        Assert.Equal(expectedHttpsOnly, UrlRules.IsValidHttpsUrl(input));
    }

    [Fact]
    public void IanaTimeZoneHelper_ConvertsTorontoWinterAndSummerTimes()
    {
        // EST (UTC-5) in December
        var winter = IanaTimeZoneHelper.ConvertLocalToUtc(
            new DateTime(2026, 12, 24, 18, 0, 0),
            IanaTimeZoneHelper.DefaultQuebecTimeZone);
        Assert.True(winter.Succeeded);
        Assert.Equal(new DateTime(2026, 12, 24, 23, 0, 0, DateTimeKind.Utc), winter.UtcDateTime);

        // EDT (UTC-4) in July
        var summer = IanaTimeZoneHelper.ConvertLocalToUtc(
            new DateTime(2026, 7, 15, 18, 0, 0),
            IanaTimeZoneHelper.DefaultQuebecTimeZone);
        Assert.True(summer.Succeeded);
        Assert.Equal(new DateTime(2026, 7, 15, 22, 0, 0, DateTimeKind.Utc), summer.UtcDateTime);
    }

    [Fact]
    public void IanaTimeZoneHelper_FlagsInvalidSpringForwardAndAmbiguousFallBack()
    {
        // 2026-03-08 02:30 does not exist in America/Toronto (spring forward)
        var springForward = IanaTimeZoneHelper.ConvertLocalToUtc(
            new DateTime(2026, 3, 8, 2, 30, 0),
            IanaTimeZoneHelper.DefaultQuebecTimeZone);
        Assert.False(springForward.Succeeded);
        Assert.True(springForward.IsInvalid);

        // 2026-11-01 01:30 occurs twice in America/Toronto (fall back)
        var fallBack = IanaTimeZoneHelper.ConvertLocalToUtc(
            new DateTime(2026, 11, 1, 1, 30, 0),
            IanaTimeZoneHelper.DefaultQuebecTimeZone);
        Assert.False(fallBack.Succeeded);
        Assert.True(fallBack.IsAmbiguous);
    }
}
