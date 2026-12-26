using FlashSaleExplorer.Domain.FlashSales;

namespace FlashSaleExplorer.Domain.Provenance;

public enum ClassificationCategory
{
    FlashSale = 0,
    GeneralPromotion = 1,
    ProductDiscount = 2,
    NotRelevant = 3,
    Uncertain = 4
}

public enum ExtractionReviewStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
    Reprocessing = 3,
    DuplicateLinked = 4,
    DistinctCreated = 5
}

public enum ProcessingJobStatus
{
    Pending = 0,
    Running = 1,
    Completed = 2,
    Failed = 3
}

public sealed class ExtractionResult
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid IngestionRecordId { get; set; }
    public IngestionRecord? IngestionRecord { get; set; }
    public ClassificationCategory ClassificationCategory { get; set; } = ClassificationCategory.Uncertain;
    public string? RetailerRawText { get; set; }
    public Guid? MatchedRetailerId { get; set; }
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
    public string GeographicScopeJson { get; set; } = "{}";
    public string? SourceUrl { get; set; }
    public double Confidence { get; set; }
    public string EvidenceJson { get; set; } = "[]";
    public string ExtractedFieldsJson { get; set; } = "[]";
    public string ValidationWarningsJson { get; set; } = "[]";
    public string DuplicateMatchesJson { get; set; } = "[]";
    public ExtractionReviewStatus ReviewStatus { get; set; } = ExtractionReviewStatus.Pending;
    public Guid? FlashSaleId { get; set; }
    public FlashSale? FlashSale { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}

public sealed class ProcessingJob
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? IngestionRecordId { get; set; }
    public IngestionRecord? IngestionRecord { get; set; }
    public ProcessingJobStatus Status { get; set; } = ProcessingJobStatus.Pending;
    public DateTime StartedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public string? ErrorSummary { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
}
