using FlashSaleExplorer.Domain.Common;
using FlashSaleExplorer.Domain.FlashSales;

namespace FlashSaleExplorer.Domain.Tests;

public sealed class PublicationValidatorTests
{
    private static FlashSale CreateValidSale() => new()
    {
        RetailerId = Guid.NewGuid(),
        Title = "Weekend Flash Sale",
        Category = RetailCategory.Electronics,
        SaleChannel = SaleChannel.Online,
        SourceUrl = "https://example.ca/flash-sale"
    };

    [Fact]
    public void ValidSale_CanPublishWithoutWarnings()
    {
        var result = PublicationValidator.ValidateForPublish(CreateValidSale());

        Assert.True(result.CanPublish);
        Assert.Empty(result.Errors);
        Assert.Empty(result.Warnings);
        Assert.False(result.UsedUnknownChannelOverride);
    }

    [Fact]
    public void MissingMandatoryFields_BlocksPublish()
    {
        var sale = new FlashSale
        {
            RetailerId = null,
            Title = "   ",
            Category = "invalid_cat",
            SaleChannel = SaleChannel.Online
        };

        var result = PublicationValidator.ValidateForPublish(sale);

        Assert.False(result.CanPublish);
        Assert.Contains(result.Errors, e => e.Contains("RetailerId"));
        Assert.Contains(result.Errors, e => e.Contains("Title"));
        Assert.Contains(result.Errors, e => e.Contains("Category"));
    }

    [Fact]
    public void UnknownChannel_WithoutAcknowledgement_BlocksPublishWithWarning()
    {
        var sale = CreateValidSale();
        sale.SaleChannel = SaleChannel.Unknown;

        var result = PublicationValidator.ValidateForPublish(sale, acknowledgeUnknownChannel: false);

        Assert.False(result.CanPublish);
        Assert.Single(result.Warnings);
        Assert.False(result.UsedUnknownChannelOverride);
    }

    [Fact]
    public void UnknownChannel_WithAcknowledgement_AllowsPublishWithWarningAndOverrideFlag()
    {
        var sale = CreateValidSale();
        sale.SaleChannel = SaleChannel.Unknown;

        var result = PublicationValidator.ValidateForPublish(sale, acknowledgeUnknownChannel: true);

        Assert.True(result.CanPublish);
        Assert.Empty(result.Errors);
        Assert.Single(result.Warnings);
        Assert.True(result.UsedUnknownChannelOverride);
    }

    [Fact]
    public void InvalidSourceUrlScheme_BlocksPublish()
    {
        var sale = CreateValidSale();
        sale.SourceUrl = "javascript:alert(1)";

        var result = PublicationValidator.ValidateForPublish(sale);

        Assert.False(result.CanPublish);
        Assert.Contains(result.Errors, e => e.Contains("SourceUrl"));
    }

    [Fact]
    public void MissingDates_DoesNotBlockPublish()
    {
        var sale = CreateValidSale();
        sale.StartDateTimeUtc = null;
        sale.EndDateTimeUtc = null;

        var result = PublicationValidator.ValidateForPublish(sale);

        Assert.True(result.CanPublish);
    }
}
