namespace FlashSaleExplorer.Domain.FlashSales;

public enum SourceLanguage
{
    Unknown = 0,
    En = 1,
    Fr = 2
}

public enum SaleChannel
{
    Unknown = 0,
    Online = 1,
    Physical = 2,
    Both = 3
}

public enum LifecycleStatus
{
    Unknown = 0,
    Upcoming = 1,
    Active = 2,
    Expired = 3
}

public enum PublicationStatus
{
    Draft = 0,
    PendingReview = 1,
    Published = 2,
    Rejected = 3,
    Unpublished = 4
}

public enum VerificationOutcome
{
    NotVerified = 0,
    VerifiedActive = 1,
    VerifiedUpcoming = 2,
    ConfirmedExpired = 3,
    DateBasedExpired = 4,
    VerificationFailed = 5,
    NeedsReview = 6,
    StatusUnknown = 7
}

public enum GeographicScopeType
{
    Unknown = 0,
    OnlineOnly = 1,
    Country = 2,
    Province = 3,
    City = 4,
    MultiRegion = 5,
    StoreSpecific = 6
}
