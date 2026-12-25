using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace FlashSaleExplorer.Domain.Retailers;

public sealed class Retailer
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string NormalizedName { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string Website { get; set; } = string.Empty;
    public string? LogoUrl { get; set; }
    public string? Description { get; set; }
    public string BusinessCategory { get; set; } = string.Empty;
    public string Country { get; set; } = "CA";
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAtUtc { get; set; }
    public string? DeletedBy { get; set; }

    public ICollection<RetailerLocation> Locations { get; set; } = [];
}

public sealed class RetailerLocation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RetailerId { get; set; }
    public Retailer? Retailer { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? AddressLine1 { get; set; }
    public string? City { get; set; }
    public string? ProvinceCode { get; set; }
    public string? PostalCode { get; set; }
    public string CountryCode { get; set; } = "CA";
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public bool IsDeleted { get; set; }
}

public static partial class RetailerNameNormalizer
{
    public static string NormalizeName(string name)
    {
        var folded = RemoveDiacritics(name.Trim()).ToLowerInvariant();
        return WhitespaceRegex().Replace(folded, " ");
    }

    public static string GenerateSlug(string name)
    {
        var folded = RemoveDiacritics(name.Trim()).ToLowerInvariant();
        var replaced = NonAlphanumericRegex().Replace(folded, "-");
        return replaced.Trim('-');
    }

    private static string RemoveDiacritics(string text)
    {
        var normalized = text.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(normalized.Length);

        foreach (var c in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(c);
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex NonAlphanumericRegex();
}
