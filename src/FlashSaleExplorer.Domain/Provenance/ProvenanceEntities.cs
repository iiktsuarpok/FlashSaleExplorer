using FlashSaleExplorer.Domain.FlashSales;

namespace FlashSaleExplorer.Domain.Provenance;

public enum IngestionSourceType
{
    ManualEntry = 0,
    FileImport = 1,
    UrlSubmission = 2,
    Email = 3,
    WebMonitoring = 4,
    FtpSftp = 5,
    RssAtom = 6,
    RetailerApi = 7
}

public enum IngestionProcessingStatus
{
    Recorded = 0,
    Pending = 1,
    Processed = 2,
    Failed = 3
}

/// <summary>
/// Minimal provenance record introduced in Phase 1A for ManualEntry.
/// Full filesystem raw storage, retention cleanup, and connector orchestration arrive in Phase 1B.
/// </summary>
public sealed class IngestionRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public IngestionSourceType SourceType { get; set; }
    public string? OriginalReference { get; set; }
    public DateTime CollectedAtUtc { get; set; }
    public string? ContentType { get; set; }
    public string? RawStorageKey { get; set; }
    public string? ContentHash { get; set; }
    public IngestionProcessingStatus ProcessingStatus { get; set; } = IngestionProcessingStatus.Recorded;
    public string? ErrorMessage { get; set; }
    public DateTime? RetainUntilUtc { get; set; }
    public string CorrelationId { get; set; } = string.Empty;

    public ICollection<FlashSaleSource> FlashSaleSources { get; set; } = [];
    public ICollection<ExtractionResult> ExtractionResults { get; set; } = [];
    public ICollection<ProcessingJob> ProcessingJobs { get; set; } = [];
}

public sealed class FlashSaleSource
{
    public Guid FlashSaleId { get; set; }
    public FlashSale? FlashSale { get; set; }
    public Guid IngestionRecordId { get; set; }
    public IngestionRecord? IngestionRecord { get; set; }
    public DateTime LinkedAtUtc { get; set; }
    public string? LinkedBy { get; set; }
}
