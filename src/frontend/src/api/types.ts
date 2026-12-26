export const RETAIL_CATEGORIES = [
  'electronics',
  'apparel',
  'home_garden',
  'groceries',
  'beauty',
  'sports_outdoors',
  'toys_games',
  'automotive',
  'general_retail',
  'other',
] as const

export type RetailCategory = (typeof RETAIL_CATEGORIES)[number]
export type SourceLanguage = 'Unknown' | 'En' | 'Fr'
export type SaleChannel = 'Unknown' | 'Online' | 'Physical' | 'Both'
export type LifecycleStatus = 'Unknown' | 'Upcoming' | 'Active' | 'Expired'
export type PublicationStatus = 'Draft' | 'PendingReview' | 'Published' | 'Rejected' | 'Unpublished'
export type VerificationOutcome =
  | 'NotVerified'
  | 'VerifiedActive'
  | 'VerifiedUpcoming'
  | 'ConfirmedExpired'
  | 'DateBasedExpired'
  | 'VerificationFailed'
  | 'NeedsReview'
  | 'StatusUnknown'

export interface ManualVerificationRequest {
  outcome: VerificationOutcome
  notes?: string | null
  sourceHttpStatus?: number | null
}

export type GeographicScopeType =
  | 'Unknown'
  | 'OnlineOnly'
  | 'Country'
  | 'Province'
  | 'City'
  | 'MultiRegion'
  | 'StoreSpecific'

export interface GeographicScope {
  scopeType: GeographicScopeType
  countryCode?: string | null
  provinceCode?: string | null
  cityNames?: string[] | null
  rawText?: string | null
}

export interface ProblemDetails {
  title?: string
  detail?: string
  status?: number
  traceId?: string
  correlationId?: string
  errors?: string[]
  warnings?: string[]
  warningCodes?: string[]
}

export interface PagedResult<T> {
  items: T[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
  sort: string
}

export interface CurrentUser {
  userId: string
  email: string
  roles: string[]
}

export interface PublicRetailer {
  id: string
  name: string
  slug: string
  website: string
  logoUrl?: string | null
  businessCategory: string
  country: string
}

export interface Retailer {
  id: string
  name: string
  normalizedName: string
  slug: string
  website: string
  logoUrl?: string | null
  description?: string | null
  businessCategory: string
  country: string
  isActive: boolean
  createdAtUtc: string
  updatedAtUtc: string
  isDeleted: boolean
  deletedAtUtc?: string | null
  deletedBy?: string | null
}

export interface RetailerUpsertRequest {
  name: string
  slug?: string | null
  website: string
  logoUrl?: string | null
  description?: string | null
  businessCategory: string
  country?: string | null
  isActive: boolean
}

export interface ProvenanceSummary {
  ingestionRecordId: string
  sourceType: string
  collectedAtUtc: string
  contentHash?: string | null
  correlationId: string
  linkedAtUtc: string
  linkedBy?: string | null
}

export type ClassificationCategory =
  | 'FlashSale'
  | 'GeneralPromotion'
  | 'ProductDiscount'
  | 'NotRelevant'
  | 'Uncertain'
export type ExtractionReviewStatus =
  | 'Pending'
  | 'Approved'
  | 'Rejected'
  | 'Reprocessing'
  | 'DuplicateLinked'
  | 'DistinctCreated'

export interface IngestionRecord {
  id: string
  sourceType: string
  originalReference?: string | null
  collectedAtUtc: string
  contentType?: string | null
  rawStorageKey?: string | null
  contentHash?: string | null
  processingStatus: string
  errorMessage?: string | null
  retainUntilUtc?: string | null
  correlationId: string
  extractionResultIds: string[]
}

export interface IngestionCandidate {
  id: string
  ingestionRecordId: string
  classificationCategory: ClassificationCategory
  retailerRawText?: string | null
  matchedRetailerId?: string | null
  matchedRetailerName?: string | null
  title: string
  description?: string | null
  sourceLanguage: SourceLanguage
  startDateTimeUtc?: string | null
  endDateTimeUtc?: string | null
  timeZone?: string | null
  discountDescription?: string | null
  currency?: string | null
  category: string
  saleChannel: SaleChannel
  geographicScope: GeographicScope
  sourceUrl?: string | null
  confidence: number
  evidence: string[]
  validationWarnings: string[]
  duplicateMatches: Array<{
    flashSaleId: string
    title: string
    publicationStatus: string
  }>
  reviewStatus: ExtractionReviewStatus
  flashSaleId?: string | null
  createdAtUtc: string
  updatedAtUtc: string
}

export interface CandidateEditRequest {
  retailerId?: string | null
  title: string
  description?: string | null
  sourceLanguage: SourceLanguage
  startDateTimeUtc?: string | null
  endDateTimeUtc?: string | null
  timeZone?: string | null
  discountDescription?: string | null
  currency?: string | null
  category: string
  saleChannel: SaleChannel
  sourceUrl?: string | null
  publish: boolean
  acknowledgeUnknownChannel?: boolean
}

export interface VerificationHistoryEntry {
  id: string
  checkedAtUtc: string
  outcome: VerificationOutcome
  method: string
  notes?: string | null
  sourceHttpStatus?: number | null
  recordedBy?: string | null
}

export interface AdminFlashSale {
  id: string
  retailerId?: string | null
  retailerName?: string | null
  title: string
  description?: string | null
  sourceLanguage: SourceLanguage
  startDateTimeUtc?: string | null
  endDateTimeUtc?: string | null
  timeZone?: string | null
  discountDescription?: string | null
  currency?: string | null
  category: string
  saleChannel: SaleChannel
  geographicScope: GeographicScope
  appliesToAllLocations?: boolean | null
  sourceUrl?: string | null
  lifecycleStatus: LifecycleStatus
  publicationStatus: PublicationStatus
  verificationOutcome: VerificationOutcome
  lastVerifiedAtUtc?: string | null
  createdAtUtc: string
  updatedAtUtc: string
  isDeleted: boolean
  deletedAtUtc?: string | null
  deletedBy?: string | null
  warnings: string[]
  sources: ProvenanceSummary[]
  verificationHistory: VerificationHistoryEntry[]
}

export interface FlashSaleUpsertRequest {
  retailerId?: string | null
  title: string
  description?: string | null
  sourceLanguage: SourceLanguage
  startDateTimeUtc?: string | null
  endDateTimeUtc?: string | null
  startLocalDateTime?: string | null
  endLocalDateTime?: string | null
  timeZone?: string | null
  discountDescription?: string | null
  currency?: string | null
  category: string
  saleChannel: SaleChannel
  geographicScope?: GeographicScope | null
  appliesToAllLocations?: boolean | null
  sourceUrl?: string | null
  acknowledgeUnknownChannel?: boolean
}

export interface PublicFlashSaleCard {
  id: string
  retailerId: string
  retailerName: string
  retailerSlug: string
  retailerLogoUrl?: string | null
  title: string
  discountDescription?: string | null
  sourceLanguage: SourceLanguage
  startDateTimeUtc?: string | null
  endDateTimeUtc?: string | null
  timeZone?: string | null
  category: string
  saleChannel: SaleChannel
  lifecycleStatus: LifecycleStatus
  verificationOutcome: VerificationOutcome
}

export interface PublicFlashSaleDetail {
  id: string
  retailerId: string
  retailerName: string
  retailerSlug: string
  retailerWebsite: string
  retailerLogoUrl?: string | null
  title: string
  description?: string | null
  sourceLanguage: SourceLanguage
  startDateTimeUtc?: string | null
  endDateTimeUtc?: string | null
  timeZone?: string | null
  discountDescription?: string | null
  currency?: string | null
  category: string
  saleChannel: SaleChannel
  geographicScope: GeographicScope
  appliesToAllLocations?: boolean | null
  sourceUrl?: string | null
  lifecycleStatus: LifecycleStatus
  verificationOutcome: VerificationOutcome
  lastVerifiedAtUtc?: string | null
  updatedAtUtc: string
}

export interface AuditLogEntry {
  id: string
  actorEmail?: string | null
  action: string
  entityType: string
  entityId?: string | null
  detailsJson?: string | null
  correlationId?: string | null
  occurredAtUtc: string
}

export interface DashboardSummary {
  totalIngestionRecords: number
  pendingReview: number
  publishedSales: number
  activeSales: number
  upcomingSales: number
  expiredSales: number
  unknownSales: number
  totalRetailers: number
  recentAuditLogs: AuditLogEntry[]
}
