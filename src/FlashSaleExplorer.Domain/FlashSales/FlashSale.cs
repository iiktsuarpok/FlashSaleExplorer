using FlashSaleExplorer.Domain.Provenance;
using FlashSaleExplorer.Domain.Retailers;

namespace FlashSaleExplorer.Domain.FlashSales;

public sealed class GeographicScope
{
    public GeographicScopeType ScopeType { get; set; } = GeographicScopeType.Unknown;
    public string? CountryCode { get; set; }
    public string? ProvinceCode { get; set; }
    public List<string> CityNames { get; set; } = [];
    public string? RawText { get; set; }
}

public sealed class FlashSale
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? RetailerId { get; set; }
    public Retailer? Retailer { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public SourceLanguage SourceLanguage { get; set; } = SourceLanguage.Unknown;
    public DateTime? StartDateTimeUtc { get; set; }
    public DateTime? EndDateTimeUtc { get; set; }
    public string? TimeZone { get; set; }
    public string? DiscountDescription { get; set; }
    public string? Currency { get; set; }
    public string Category { get; set; } = string.Empty;
    public SaleChannel SaleChannel { get; set; } = SaleChannel.Unknown;
    public GeographicScope GeographicScope { get; set; } = new();
    public bool? AppliesToAllLocations { get; set; }
    public string? SourceUrl { get; set; }
    public LifecycleStatus LifecycleStatus { get; set; } = LifecycleStatus.Unknown;
    public PublicationStatus PublicationStatus { get; set; } = PublicationStatus.Draft;
    public VerificationOutcome VerificationOutcome { get; set; } = VerificationOutcome.NotVerified;
    public DateTime? LastVerifiedAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAtUtc { get; set; }
    public string? DeletedBy { get; set; }

    public ICollection<FlashSaleLocation> Locations { get; set; } = [];
    public ICollection<FlashSaleSource> Sources { get; set; } = [];
    public ICollection<VerificationHistory> VerificationHistory { get; set; } = [];
}

public sealed class FlashSaleLocation
{
    public Guid FlashSaleId { get; set; }
    public FlashSale? FlashSale { get; set; }
    public Guid RetailerLocationId { get; set; }
    public RetailerLocation? RetailerLocation { get; set; }
}

public sealed class VerificationHistory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FlashSaleId { get; set; }
    public FlashSale? FlashSale { get; set; }
    public DateTime CheckedAtUtc { get; set; }
    public VerificationOutcome Outcome { get; set; }
    public string Method { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public int? SourceHttpStatus { get; set; }
    public string? ChangedFieldsJson { get; set; }
    public string? RecordedBy { get; set; }
}
