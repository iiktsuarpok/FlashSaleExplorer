using FlashSaleExplorer.Domain.Provenance;
using FlashSaleExplorer.Infrastructure.Ingestion;

namespace FlashSaleExplorer.Integration.Tests;

public sealed class IngestionTests
{
    [Theory]
    [InlineData(".txt", "text/plain", true)]
    [InlineData(".html", "text/html", true)]
    [InlineData(".csv", "text/csv", true)]
    [InlineData(".json", "application/json", true)]
    [InlineData(".exe", "application/octet-stream", false)]
    [InlineData(".txt", "application/pdf", false)]
    public void FileIngestionProcessor_ValidatesExtensionAndMime(
        string extension,
        string contentType,
        bool expected)
    {
        Assert.Equal(expected, FileIngestionProcessor.IsSupported(extension, contentType));
    }

    [Theory]
    [InlineData("Weekend flash sale starts Friday", ClassificationCategory.FlashSale)]
    [InlineData("Soldes flash jusqu'au dimanche", ClassificationCategory.FlashSale)]
    [InlineData("Laptop with 40% rabais", ClassificationCategory.ProductDiscount)]
    [InlineData("Privacy policy and newsletter signup", ClassificationCategory.GeneralPromotion)]
    [InlineData("Regular seasonal catalog", ClassificationCategory.Uncertain)]
    public void FileIngestionProcessor_ClassifiesSupportedCategories(
        string text,
        ClassificationCategory expected)
    {
        Assert.Equal(expected, FileIngestionProcessor.Classify(text));
    }
}
