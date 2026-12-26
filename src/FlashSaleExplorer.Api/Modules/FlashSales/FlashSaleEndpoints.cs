using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FlashSaleExplorer.Api.Modules.Auth;
using FlashSaleExplorer.Domain.Administration;
using FlashSaleExplorer.Domain.Common;
using FlashSaleExplorer.Domain.FlashSales;
using FlashSaleExplorer.Domain.Provenance;
using FlashSaleExplorer.Infrastructure.Identity;
using FlashSaleExplorer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlashSaleExplorer.Api.Modules.FlashSales;

public sealed record GeographicScopeDto(
    GeographicScopeType ScopeType = GeographicScopeType.Unknown,
    string? CountryCode = null,
    string? ProvinceCode = null,
    List<string>? CityNames = null,
    string? RawText = null);

public sealed record FlashSaleUpsertRequest(
    Guid? RetailerId,
    string Title,
    string? Description,
    SourceLanguage SourceLanguage,
    DateTime? StartDateTimeUtc,
    DateTime? EndDateTimeUtc,
    DateTime? StartLocalDateTime,
    DateTime? EndLocalDateTime,
    string? TimeZone,
    string? DiscountDescription,
    string? Currency,
    string Category,
    SaleChannel SaleChannel,
    GeographicScopeDto? GeographicScope,
    bool? AppliesToAllLocations,
    string? SourceUrl,
    bool AcknowledgeUnknownChannel = false);

public sealed record PublishSaleRequest(bool AcknowledgeUnknownChannel = false);

public sealed record ManualVerificationRequest(
    VerificationOutcome Outcome,
    string? Notes,
    int? SourceHttpStatus = null);

public sealed record ProvenanceSummaryDto(
    Guid IngestionRecordId,
    IngestionSourceType SourceType,
    DateTime CollectedAtUtc,
    string? ContentHash,
    string CorrelationId,
    DateTime LinkedAtUtc,
    string? LinkedBy);

public sealed record VerificationHistoryDto(
    Guid Id,
    DateTime CheckedAtUtc,
    VerificationOutcome Outcome,
    string Method,
    string? Notes,
    int? SourceHttpStatus,
    string? RecordedBy);

public sealed record AdminFlashSaleResponse(
    Guid Id,
    Guid? RetailerId,
    string? RetailerName,
    string Title,
    string? Description,
    SourceLanguage SourceLanguage,
    DateTime? StartDateTimeUtc,
    DateTime? EndDateTimeUtc,
    string? TimeZone,
    string? DiscountDescription,
    string? Currency,
    string Category,
    SaleChannel SaleChannel,
    GeographicScopeDto GeographicScope,
    bool? AppliesToAllLocations,
    string? SourceUrl,
    LifecycleStatus LifecycleStatus,
    PublicationStatus PublicationStatus,
    VerificationOutcome VerificationOutcome,
    DateTime? LastVerifiedAtUtc,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    bool IsDeleted,
    DateTime? DeletedAtUtc,
    string? DeletedBy,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<ProvenanceSummaryDto> Sources,
    IReadOnlyList<VerificationHistoryDto> VerificationHistory);

public sealed record PublicFlashSaleCardDto(
    Guid Id,
    Guid RetailerId,
    string RetailerName,
    string RetailerSlug,
    string? RetailerLogoUrl,
    string Title,
    string? DiscountDescription,
    SourceLanguage SourceLanguage,
    DateTime? StartDateTimeUtc,
    DateTime? EndDateTimeUtc,
    string? TimeZone,
    string Category,
    SaleChannel SaleChannel,
    LifecycleStatus LifecycleStatus,
    VerificationOutcome VerificationOutcome);

public sealed record PublicFlashSaleDetailDto(
    Guid Id,
    Guid RetailerId,
    string RetailerName,
    string RetailerSlug,
    string RetailerWebsite,
    string? RetailerLogoUrl,
    string Title,
    string? Description,
    SourceLanguage SourceLanguage,
    DateTime? StartDateTimeUtc,
    DateTime? EndDateTimeUtc,
    string? TimeZone,
    string? DiscountDescription,
    string? Currency,
    string Category,
    SaleChannel SaleChannel,
    GeographicScopeDto GeographicScope,
    bool? AppliesToAllLocations,
    string? SourceUrl,
    LifecycleStatus LifecycleStatus,
    VerificationOutcome VerificationOutcome,
    DateTime? LastVerifiedAtUtc,
    DateTime UpdatedAtUtc);

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages,
    string Sort);

public static class FlashSaleEndpoints
{
    public static void MapFlashSaleEndpoints(this IEndpointRouteBuilder endpoints)
    {
        MapAdminEndpoints(endpoints);
        MapPublicEndpoints(endpoints);
    }

    private static void MapAdminEndpoints(IEndpointRouteBuilder endpoints)
    {
        var admin = endpoints.MapGroup("/api/admin/sales")
            .WithTags("Admin - FlashSales")
            .RequireAuthorization(AdminAuthConstants.AdminPolicy);

        admin.MapGet("/", async (
            bool? includeDeleted,
            PublicationStatus? publicationStatus,
            LifecycleStatus? lifecycleStatus,
            Guid? retailerId,
            string? category,
            string? search,
            int? page,
            int? pageSize,
            AppDbContext db,
            IClock clock) =>
        {
            var p = Math.Max(1, page ?? 1);
            var ps = Math.Clamp(pageSize ?? 20, 1, 100);
            var now = clock.UtcNow;

            var query = (includeDeleted == true
                    ? db.FlashSales.IgnoreQueryFilters()
                    : db.FlashSales)
                .Include(s => s.Retailer)
                .Include(s => s.Sources).ThenInclude(src => src.IngestionRecord)
                .Include(s => s.VerificationHistory)
                .AsQueryable();

            if (publicationStatus.HasValue)
            {
                query = query.Where(s => s.PublicationStatus == publicationStatus.Value);
            }

            if (retailerId.HasValue)
            {
                query = query.Where(s => s.RetailerId == retailerId.Value);
            }

            if (!string.IsNullOrWhiteSpace(category))
            {
                query = query.Where(s => s.Category == category.Trim());
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLowerInvariant();
                query = query.Where(s =>
                    s.Title.ToLower().Contains(term)
                    || (s.Description != null && s.Description.ToLower().Contains(term))
                    || (s.Retailer != null && s.Retailer.NormalizedName.Contains(term)));
            }

            var all = await query
                .OrderBy(s => s.IsDeleted)
                .ThenByDescending(s => s.UpdatedAtUtc)
                .ToListAsync();

            var mapped = all.Select(s => ToAdminResponse(s, now)).ToList();

            if (lifecycleStatus.HasValue)
            {
                mapped = mapped.Where(s => s.LifecycleStatus == lifecycleStatus.Value).ToList();
            }

            var totalCount = mapped.Count;
            var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)ps);
            var items = mapped.Skip((p - 1) * ps).Take(ps).ToList();

            return Results.Ok(new PagedResult<AdminFlashSaleResponse>(items, p, ps, totalCount, totalPages, "updated_desc"));
        })
        .Produces<PagedResult<AdminFlashSaleResponse>>(StatusCodes.Status200OK);

        admin.MapGet("/{id:guid}", async (Guid id, AppDbContext db, IClock clock) =>
        {
            var sale = await db.FlashSales.IgnoreQueryFilters()
                .Include(s => s.Retailer)
                .Include(s => s.Sources).ThenInclude(src => src.IngestionRecord)
                .Include(s => s.VerificationHistory)
                .FirstOrDefaultAsync(s => s.Id == id);

            return sale is null
                ? Results.Problem(title: "Flash sale not found.", statusCode: StatusCodes.Status404NotFound)
                : Results.Ok(ToAdminResponse(sale, clock.UtcNow));
        })
        .Produces<AdminFlashSaleResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status404NotFound);

        admin.MapPost("/", async (
            FlashSaleUpsertRequest request,
            HttpContext httpContext,
            AppDbContext db,
            IClock clock) =>
        {
            var (resolvedStartUtc, resolvedEndUtc, resolvedTz, dateError) = ResolveDates(request);
            if (dateError is not null)
            {
                return dateError;
            }

            var basicError = await ValidateBasicAsync(request, db);
            if (basicError is not null)
            {
                return basicError;
            }

            var now = clock.UtcNow;
            var correlationId = httpContext.Items[CorrelationIdMiddleware.HeaderName] as string ?? Guid.NewGuid().ToString("N");
            var actorEmail = httpContext.User.FindFirstValue(ClaimTypes.Email);

            var sale = new FlashSale
            {
                RetailerId = request.RetailerId,
                Title = request.Title.Trim(),
                Description = NullIfWhiteSpace(request.Description),
                SourceLanguage = request.SourceLanguage,
                StartDateTimeUtc = resolvedStartUtc,
                EndDateTimeUtc = resolvedEndUtc,
                TimeZone = resolvedTz,
                DiscountDescription = NullIfWhiteSpace(request.DiscountDescription),
                Currency = string.IsNullOrWhiteSpace(request.Currency) ? null : request.Currency.Trim().ToUpperInvariant(),
                Category = request.Category.Trim(),
                SaleChannel = request.SaleChannel,
                GeographicScope = ToDomainScope(request.GeographicScope),
                AppliesToAllLocations = request.AppliesToAllLocations,
                SourceUrl = NullIfWhiteSpace(request.SourceUrl),
                PublicationStatus = PublicationStatus.Draft,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };

            var calc = LifecycleCalculator.Calculate(sale.StartDateTimeUtc, sale.EndDateTimeUtc, now);
            sale.LifecycleStatus = calc.LifecycleStatus;
            if (calc.SuggestedVerificationOutcome.HasValue)
            {
                sale.VerificationOutcome = calc.SuggestedVerificationOutcome.Value;
            }

            // Minimal Phase 1A manual-entry provenance (no filesystem blob storage until Phase 1B).
            var payloadJson = JsonSerializer.Serialize(request);
            var payloadHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payloadJson))).ToLowerInvariant();
            var ingestionRecord = new IngestionRecord
            {
                SourceType = IngestionSourceType.ManualEntry,
                OriginalReference = sale.SourceUrl ?? "manual-entry",
                CollectedAtUtc = now,
                ContentType = "application/json",
                RawStorageKey = null,
                ContentHash = payloadHash,
                ProcessingStatus = IngestionProcessingStatus.Recorded,
                CorrelationId = correlationId
            };

            var saleSource = new FlashSaleSource
            {
                FlashSale = sale,
                IngestionRecord = ingestionRecord,
                LinkedAtUtc = now,
                LinkedBy = actorEmail
            };

            db.FlashSales.Add(sale);
            db.IngestionRecords.Add(ingestionRecord);
            db.FlashSaleSources.Add(saleSource);
            AddAudit(db, httpContext, "CreateFlashSale", sale.Id, new { sale.Title, ingestionRecordId = ingestionRecord.Id }, now);

            await db.SaveChangesAsync();

            var reloaded = await LoadAdminSaleAsync(db, sale.Id);
            return Results.Created($"/api/admin/sales/{sale.Id}", ToAdminResponse(reloaded!, now));
        })
        .AddEndpointFilter<AntiforgeryEndpointFilter>()
        .Produces<AdminFlashSaleResponse>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest);

        admin.MapPut("/{id:guid}", async (
            Guid id,
            FlashSaleUpsertRequest request,
            HttpContext httpContext,
            AppDbContext db,
            IClock clock) =>
        {
            var sale = await db.FlashSales.FirstOrDefaultAsync(s => s.Id == id);
            if (sale is null)
            {
                return Results.Problem(title: "Flash sale not found.", statusCode: StatusCodes.Status404NotFound);
            }

            var (resolvedStartUtc, resolvedEndUtc, resolvedTz, dateError) = ResolveDates(request);
            if (dateError is not null)
            {
                return dateError;
            }

            var basicError = await ValidateBasicAsync(request, db);
            if (basicError is not null)
            {
                return basicError;
            }

            var now = clock.UtcNow;
            sale.RetailerId = request.RetailerId;
            sale.Title = request.Title.Trim();
            sale.Description = NullIfWhiteSpace(request.Description);
            sale.SourceLanguage = request.SourceLanguage;
            sale.StartDateTimeUtc = resolvedStartUtc;
            sale.EndDateTimeUtc = resolvedEndUtc;
            sale.TimeZone = resolvedTz;
            sale.DiscountDescription = NullIfWhiteSpace(request.DiscountDescription);
            sale.Currency = string.IsNullOrWhiteSpace(request.Currency) ? null : request.Currency.Trim().ToUpperInvariant();
            sale.Category = request.Category.Trim();
            sale.SaleChannel = request.SaleChannel;
            sale.GeographicScope = ToDomainScope(request.GeographicScope);
            sale.AppliesToAllLocations = request.AppliesToAllLocations;
            sale.SourceUrl = NullIfWhiteSpace(request.SourceUrl);
            sale.UpdatedAtUtc = now;

            var calc = LifecycleCalculator.Calculate(sale.StartDateTimeUtc, sale.EndDateTimeUtc, now, currentOutcome: sale.VerificationOutcome);
            sale.LifecycleStatus = calc.LifecycleStatus;
            if (calc.SuggestedVerificationOutcome == VerificationOutcome.NeedsReview ||
                (calc.SuggestedVerificationOutcome == VerificationOutcome.DateBasedExpired && sale.VerificationOutcome != VerificationOutcome.ConfirmedExpired))
            {
                sale.VerificationOutcome = calc.SuggestedVerificationOutcome.Value;
            }

            var usedUnknownChannelOverride = false;
            if (sale.PublicationStatus == PublicationStatus.Published)
            {
                var publishCheck = PublicationValidator.ValidateForPublish(sale, request.AcknowledgeUnknownChannel);
                if (!publishCheck.CanPublish)
                {
                    return PublishValidationProblem(publishCheck);
                }

                usedUnknownChannelOverride = publishCheck.UsedUnknownChannelOverride;
            }

            AddAudit(db, httpContext, "UpdateFlashSale", sale.Id, new { sale.Title, sale.PublicationStatus, usedUnknownChannelOverride }, now);
            await db.SaveChangesAsync();

            var reloaded = await LoadAdminSaleAsync(db, sale.Id);
            return Results.Ok(ToAdminResponse(reloaded!, now));
        })
        .AddEndpointFilter<AntiforgeryEndpointFilter>()
        .Produces<AdminFlashSaleResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status404NotFound);

        admin.MapPost("/{id:guid}/publish", async (
            Guid id,
            PublishSaleRequest? request,
            HttpContext httpContext,
            AppDbContext db,
            IClock clock) =>
        {
            var sale = await db.FlashSales.FirstOrDefaultAsync(s => s.Id == id);
            if (sale is null)
            {
                return Results.Problem(title: "Flash sale not found.", statusCode: StatusCodes.Status404NotFound);
            }

            var ackUnknown = request?.AcknowledgeUnknownChannel ?? false;
            var check = PublicationValidator.ValidateForPublish(sale, ackUnknown);
            if (!check.CanPublish)
            {
                return PublishValidationProblem(check);
            }

            var now = clock.UtcNow;
            sale.PublicationStatus = PublicationStatus.Published;
            var calc = LifecycleCalculator.Calculate(sale.StartDateTimeUtc, sale.EndDateTimeUtc, now, currentOutcome: sale.VerificationOutcome);
            sale.LifecycleStatus = calc.LifecycleStatus;
            sale.UpdatedAtUtc = now;

            AddAudit(db, httpContext, "PublishFlashSale", sale.Id, new
            {
                sale.Title,
                sale.SaleChannel,
                acknowledgeUnknownChannel = check.UsedUnknownChannelOverride,
                warnings = check.Warnings
            }, now);

            await db.SaveChangesAsync();

            var reloaded = await LoadAdminSaleAsync(db, sale.Id);
            return Results.Ok(ToAdminResponse(reloaded!, now));
        })
        .AddEndpointFilter<AntiforgeryEndpointFilter>()
        .Produces<AdminFlashSaleResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status404NotFound);

        admin.MapPost("/{id:guid}/verify", async (
            Guid id,
            ManualVerificationRequest request,
            HttpContext httpContext,
            AppDbContext db,
            IClock clock,
            CancellationToken cancellationToken) =>
        {
            if (request.Outcome == VerificationOutcome.NotVerified)
            {
                return Results.Problem(
                    title: "A verification outcome is required.",
                    statusCode: StatusCodes.Status400BadRequest);
            }
            if (request.SourceHttpStatus is < 100 or > 599)
            {
                return Results.Problem(
                    title: "SourceHttpStatus must be between 100 and 599.",
                    statusCode: StatusCodes.Status400BadRequest);
            }

            var sale = await db.FlashSales.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
            if (sale is null)
            {
                return Results.Problem(title: "Flash sale not found.", statusCode: StatusCodes.Status404NotFound);
            }

            var now = clock.UtcNow;
            sale.VerificationOutcome = request.Outcome;
            sale.LastVerifiedAtUtc = now;
            sale.LifecycleStatus = LifecycleCalculator.Calculate(
                sale.StartDateTimeUtc,
                sale.EndDateTimeUtc,
                now,
                currentOutcome: request.Outcome).LifecycleStatus;
            sale.UpdatedAtUtc = now;
            db.VerificationHistory.Add(new VerificationHistory
            {
                FlashSaleId = sale.Id,
                CheckedAtUtc = now,
                Outcome = request.Outcome,
                Method = "ManualAdmin",
                Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
                SourceHttpStatus = request.SourceHttpStatus,
                RecordedBy = httpContext.User.FindFirstValue(ClaimTypes.Email)
            });
            AddAudit(db, httpContext, "ManualVerification", sale.Id, new
            {
                outcome = request.Outcome,
                request.SourceHttpStatus
            }, now);
            await db.SaveChangesAsync(cancellationToken);

            var reloaded = await LoadAdminSaleAsync(db, sale.Id);
            return Results.Ok(ToAdminResponse(reloaded!, now));
        })
        .AddEndpointFilter<AntiforgeryEndpointFilter>()
        .Produces<AdminFlashSaleResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status404NotFound);

        admin.MapPost("/{id:guid}/unpublish", async (Guid id, HttpContext httpContext, AppDbContext db, IClock clock) =>
            await TransitionStatusAsync(id, PublicationStatus.Unpublished, "UnpublishFlashSale", httpContext, db, clock))
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .Produces<AdminFlashSaleResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        admin.MapPost("/{id:guid}/reject", async (Guid id, HttpContext httpContext, AppDbContext db, IClock clock) =>
            await TransitionStatusAsync(id, PublicationStatus.Rejected, "RejectFlashSale", httpContext, db, clock))
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .Produces<AdminFlashSaleResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        admin.MapDelete("/{id:guid}", async (Guid id, HttpContext httpContext, AppDbContext db, IClock clock) =>
        {
            var sale = await db.FlashSales.FirstOrDefaultAsync(s => s.Id == id);
            if (sale is null)
            {
                return Results.Problem(title: "Flash sale not found.", statusCode: StatusCodes.Status404NotFound);
            }

            var now = clock.UtcNow;
            sale.IsDeleted = true;
            sale.DeletedAtUtc = now;
            sale.DeletedBy = httpContext.User.FindFirstValue(ClaimTypes.Email);
            sale.UpdatedAtUtc = now;

            AddAudit(db, httpContext, "SoftDeleteFlashSale", sale.Id, new { sale.Title }, now);
            await db.SaveChangesAsync();

            return Results.NoContent();
        })
        .AddEndpointFilter<AntiforgeryEndpointFilter>()
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status404NotFound);

        admin.MapPost("/{id:guid}/restore", async (Guid id, HttpContext httpContext, AppDbContext db, IClock clock) =>
        {
            var sale = await db.FlashSales.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.Id == id);
            if (sale is null)
            {
                return Results.Problem(title: "Flash sale not found.", statusCode: StatusCodes.Status404NotFound);
            }

            var now = clock.UtcNow;
            sale.IsDeleted = false;
            sale.DeletedAtUtc = null;
            sale.DeletedBy = null;
            sale.UpdatedAtUtc = now;

            AddAudit(db, httpContext, "RestoreFlashSale", sale.Id, new { sale.Title }, now);
            await db.SaveChangesAsync();

            var reloaded = await LoadAdminSaleAsync(db, sale.Id);
            return Results.Ok(ToAdminResponse(reloaded!, now));
        })
        .AddEndpointFilter<AntiforgeryEndpointFilter>()
        .Produces<AdminFlashSaleResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static void MapPublicEndpoints(IEndpointRouteBuilder endpoints)
    {
        var pub = endpoints.MapGroup("/api/public/sales")
            .WithTags("Public - FlashSales")
            .AllowAnonymous();

        pub.MapGet("/", async (
            string? search,
            Guid? retailerId,
            string? category,
            SaleChannel? channel,
            LifecycleStatus? status,
            int? page,
            int? pageSize,
            AppDbContext db,
            IClock clock) =>
        {
            var p = Math.Max(1, page ?? 1);
            var ps = Math.Clamp(pageSize ?? 12, 1, 60);
            var now = clock.UtcNow;

            var query = db.FlashSales
                .Include(s => s.Retailer)
                .Where(s => s.PublicationStatus == PublicationStatus.Published && s.RetailerId != null && s.Retailer != null);

            if (retailerId.HasValue)
            {
                query = query.Where(s => s.RetailerId == retailerId.Value);
            }

            if (!string.IsNullOrWhiteSpace(category))
            {
                query = query.Where(s => s.Category == category.Trim());
            }

            if (channel.HasValue && channel.Value != SaleChannel.Unknown)
            {
                query = query.Where(s => s.SaleChannel == channel.Value);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLowerInvariant();
                query = query.Where(s =>
                    s.Title.ToLower().Contains(term)
                    || (s.Description != null && s.Description.ToLower().Contains(term))
                    || (s.DiscountDescription != null && s.DiscountDescription.ToLower().Contains(term))
                    || s.Retailer!.NormalizedName.Contains(term));
            }

            var rawSales = await query.ToListAsync();

            var withStatus = rawSales.Select(s =>
            {
                var calc = LifecycleCalculator.Calculate(s.StartDateTimeUtc, s.EndDateTimeUtc, now, currentOutcome: s.VerificationOutcome);
                return (Sale: s, EffectiveStatus: calc.LifecycleStatus);
            });

            IEnumerable<(FlashSale Sale, LifecycleStatus EffectiveStatus)> filtered;
            string sortLabel;

            if (status.HasValue)
            {
                filtered = withStatus.Where(x => x.EffectiveStatus == status.Value);
                sortLabel = status.Value switch
                {
                    LifecycleStatus.Active => "ending_soonest",
                    LifecycleStatus.Upcoming => "starting_soonest",
                    LifecycleStatus.Expired => "recently_ended",
                    _ => "updated_desc"
                };
            }
            else
            {
                // Default public view excludes Expired and Unknown sales.
                filtered = withStatus.Where(x => x.EffectiveStatus is LifecycleStatus.Active or LifecycleStatus.Upcoming);
                sortLabel = "active_then_upcoming";
            }

            var ordered = (status switch
            {
                LifecycleStatus.Active => filtered
                    .OrderBy(x => x.Sale.EndDateTimeUtc ?? DateTime.MaxValue)
                    .ThenBy(x => x.Sale.Title),
                LifecycleStatus.Upcoming => filtered
                    .OrderBy(x => x.Sale.StartDateTimeUtc ?? DateTime.MaxValue)
                    .ThenBy(x => x.Sale.Title),
                LifecycleStatus.Expired => filtered
                    .OrderByDescending(x => x.Sale.EndDateTimeUtc ?? DateTime.MinValue)
                    .ThenBy(x => x.Sale.Title),
                _ => filtered
                    .OrderBy(x => x.EffectiveStatus == LifecycleStatus.Active ? 0 : 1)
                    .ThenBy(x => x.EffectiveStatus == LifecycleStatus.Active
                        ? x.Sale.EndDateTimeUtc ?? DateTime.MaxValue
                        : x.Sale.StartDateTimeUtc ?? DateTime.MaxValue)
                    .ThenBy(x => x.Sale.Title)
            }).ToList();

            var totalCount = ordered.Count;
            var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)ps);
            var items = ordered
                .Skip((p - 1) * ps)
                .Take(ps)
                .Select(x => new PublicFlashSaleCardDto(
                    x.Sale.Id,
                    x.Sale.Retailer!.Id,
                    x.Sale.Retailer.Name,
                    x.Sale.Retailer.Slug,
                    x.Sale.Retailer.LogoUrl,
                    x.Sale.Title,
                    x.Sale.DiscountDescription,
                    x.Sale.SourceLanguage,
                    x.Sale.StartDateTimeUtc,
                    x.Sale.EndDateTimeUtc,
                    x.Sale.TimeZone,
                    x.Sale.Category,
                    x.Sale.SaleChannel,
                    x.EffectiveStatus,
                    x.Sale.VerificationOutcome))
                .ToList();

            return Results.Ok(new PagedResult<PublicFlashSaleCardDto>(items, p, ps, totalCount, totalPages, sortLabel));
        })
        .Produces<PagedResult<PublicFlashSaleCardDto>>(StatusCodes.Status200OK);

        pub.MapGet("/{id:guid}", async (Guid id, AppDbContext db, IClock clock) =>
        {
            var sale = await db.FlashSales
                .Include(s => s.Retailer)
                .FirstOrDefaultAsync(s => s.Id == id && s.PublicationStatus == PublicationStatus.Published && s.Retailer != null);

            if (sale is null)
            {
                return Results.Problem(title: "Flash sale not found.", statusCode: StatusCodes.Status404NotFound);
            }

            var calc = LifecycleCalculator.Calculate(sale.StartDateTimeUtc, sale.EndDateTimeUtc, clock.UtcNow, currentOutcome: sale.VerificationOutcome);

            return Results.Ok(new PublicFlashSaleDetailDto(
                sale.Id,
                sale.Retailer!.Id,
                sale.Retailer.Name,
                sale.Retailer.Slug,
                sale.Retailer.Website,
                sale.Retailer.LogoUrl,
                sale.Title,
                sale.Description,
                sale.SourceLanguage,
                sale.StartDateTimeUtc,
                sale.EndDateTimeUtc,
                sale.TimeZone,
                sale.DiscountDescription,
                sale.Currency,
                sale.Category,
                sale.SaleChannel,
                ToScopeDto(sale.GeographicScope),
                sale.AppliesToAllLocations,
                sale.SourceUrl,
                calc.LifecycleStatus,
                sale.VerificationOutcome,
                sale.LastVerifiedAtUtc,
                sale.UpdatedAtUtc));
        })
        .Produces<PublicFlashSaleDetailDto>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> TransitionStatusAsync(
        Guid id,
        PublicationStatus target,
        string action,
        HttpContext httpContext,
        AppDbContext db,
        IClock clock)
    {
        var sale = await db.FlashSales.FirstOrDefaultAsync(s => s.Id == id);
        if (sale is null)
        {
            return Results.Problem(title: "Flash sale not found.", statusCode: StatusCodes.Status404NotFound);
        }

        var now = clock.UtcNow;
        sale.PublicationStatus = target;
        sale.UpdatedAtUtc = now;

        AddAudit(db, httpContext, action, sale.Id, new { sale.Title, target }, now);
        await db.SaveChangesAsync();

        var reloaded = await LoadAdminSaleAsync(db, sale.Id);
        return Results.Ok(ToAdminResponse(reloaded!, now));
    }

    private static async Task<FlashSale?> LoadAdminSaleAsync(AppDbContext db, Guid id) =>
        await db.FlashSales.IgnoreQueryFilters()
            .Include(s => s.Retailer)
            .Include(s => s.Sources).ThenInclude(src => src.IngestionRecord)
            .Include(s => s.VerificationHistory)
            .FirstOrDefaultAsync(s => s.Id == id);

    private static (DateTime? StartUtc, DateTime? EndUtc, string? TimeZone, IResult? Error) ResolveDates(FlashSaleUpsertRequest request)
    {
        var tz = NullIfWhiteSpace(request.TimeZone);
        if (tz is not null && !IanaTimeZoneHelper.IsValidTimeZone(tz))
        {
            return (null, null, null, Results.Problem(
                title: "Invalid time zone.",
                detail: $"Unknown IANA time zone identifier '{tz}'.",
                statusCode: StatusCodes.Status400BadRequest));
        }

        DateTime? startUtc = request.StartDateTimeUtc.HasValue
            ? IanaTimeZoneHelper.EnsureUtc(request.StartDateTimeUtc.Value)
            : null;
        DateTime? endUtc = request.EndDateTimeUtc.HasValue
            ? IanaTimeZoneHelper.EnsureUtc(request.EndDateTimeUtc.Value)
            : null;

        if (request.StartLocalDateTime.HasValue)
        {
            var effectiveTz = tz ?? IanaTimeZoneHelper.DefaultQuebecTimeZone;
            var conv = IanaTimeZoneHelper.ConvertLocalToUtc(request.StartLocalDateTime.Value, effectiveTz);
            if (!conv.Succeeded)
            {
                return (null, null, null, Results.Problem(
                    title: "Invalid local start date/time.",
                    detail: conv.Error,
                    statusCode: StatusCodes.Status400BadRequest));
            }

            startUtc = conv.UtcDateTime;
            tz = effectiveTz;
        }

        if (request.EndLocalDateTime.HasValue)
        {
            var effectiveTz = tz ?? IanaTimeZoneHelper.DefaultQuebecTimeZone;
            var conv = IanaTimeZoneHelper.ConvertLocalToUtc(request.EndLocalDateTime.Value, effectiveTz);
            if (!conv.Succeeded)
            {
                return (null, null, null, Results.Problem(
                    title: "Invalid local end date/time.",
                    detail: conv.Error,
                    statusCode: StatusCodes.Status400BadRequest));
            }

            endUtc = conv.UtcDateTime;
            tz = effectiveTz;
        }

        return (startUtc, endUtc, tz, null);
    }

    private static async Task<IResult?> ValidateBasicAsync(FlashSaleUpsertRequest request, AppDbContext db)
    {
        if (string.IsNullOrWhiteSpace(request.Title))
        {
            return Results.Problem(title: "Validation failed.", detail: "Title is required.", statusCode: StatusCodes.Status400BadRequest);
        }

        if (!string.IsNullOrWhiteSpace(request.Category) && !RetailCategory.IsValid(request.Category.Trim()))
        {
            return Results.Problem(
                title: "Validation failed.",
                detail: $"Category must be one of: {string.Join(", ", RetailCategory.All)}.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (!string.IsNullOrWhiteSpace(request.SourceUrl) && !UrlRules.IsValidHttpOrHttpsUrl(request.SourceUrl))
        {
            return Results.Problem(
                title: "Validation failed.",
                detail: "SourceUrl must be a valid HTTP or HTTPS URL.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (request.RetailerId.HasValue && request.RetailerId != Guid.Empty)
        {
            var exists = await db.Retailers.AnyAsync(r => r.Id == request.RetailerId.Value);
            if (!exists)
            {
                return Results.Problem(
                    title: "Validation failed.",
                    detail: "Referenced retailer was not found or is soft-deleted.",
                    statusCode: StatusCodes.Status400BadRequest);
            }
        }

        return null;
    }

    private static IResult PublishValidationProblem(PublicationValidationResult check) =>
        Results.Problem(
            title: "Flash sale cannot be published.",
            detail: string.Join(" ", check.Errors),
            statusCode: StatusCodes.Status400BadRequest,
            extensions: new Dictionary<string, object?>
            {
                ["errors"] = check.Errors,
                ["warnings"] = check.Warnings,
                ["warningCodes"] = check.Warnings.Any(w => w.Contains("Unknown", StringComparison.OrdinalIgnoreCase))
                    ? new[] { PublicationValidator.UnknownChannelWarningCode }
                    : Array.Empty<string>()
            });

    private static AdminFlashSaleResponse ToAdminResponse(FlashSale s, DateTime now)
    {
        var calc = LifecycleCalculator.Calculate(s.StartDateTimeUtc, s.EndDateTimeUtc, now, currentOutcome: s.VerificationOutcome);
        var warnings = new List<string>();
        if (!string.IsNullOrWhiteSpace(calc.Warning))
        {
            warnings.Add(calc.Warning);
        }

        if (s.SaleChannel == SaleChannel.Unknown)
        {
            warnings.Add("SaleChannel is Unknown. Publishing requires explicit administrator acknowledgement.");
        }

        return new AdminFlashSaleResponse(
            s.Id,
            s.RetailerId,
            s.Retailer?.Name,
            s.Title,
            s.Description,
            s.SourceLanguage,
            s.StartDateTimeUtc,
            s.EndDateTimeUtc,
            s.TimeZone,
            s.DiscountDescription,
            s.Currency,
            s.Category,
            s.SaleChannel,
            ToScopeDto(s.GeographicScope),
            s.AppliesToAllLocations,
            s.SourceUrl,
            calc.LifecycleStatus,
            s.PublicationStatus,
            s.VerificationOutcome,
            s.LastVerifiedAtUtc,
            s.CreatedAtUtc,
            s.UpdatedAtUtc,
            s.IsDeleted,
            s.DeletedAtUtc,
            s.DeletedBy,
            warnings,
            s.Sources
                .Where(src => src.IngestionRecord != null)
                .OrderByDescending(src => src.LinkedAtUtc)
                .Select(src => new ProvenanceSummaryDto(
                    src.IngestionRecordId,
                    src.IngestionRecord!.SourceType,
                    src.IngestionRecord.CollectedAtUtc,
                    src.IngestionRecord.ContentHash,
                    src.IngestionRecord.CorrelationId,
                    src.LinkedAtUtc,
                    src.LinkedBy))
                .ToList(),
            s.VerificationHistory
                .OrderByDescending(v => v.CheckedAtUtc)
                .Select(v => new VerificationHistoryDto(
                    v.Id, v.CheckedAtUtc, v.Outcome, v.Method, v.Notes, v.SourceHttpStatus, v.RecordedBy))
                .ToList());
    }

    private static GeographicScope ToDomainScope(GeographicScopeDto? dto) =>
        dto is null
            ? new GeographicScope()
            : new GeographicScope
            {
                ScopeType = dto.ScopeType,
                CountryCode = string.IsNullOrWhiteSpace(dto.CountryCode) ? null : dto.CountryCode.Trim().ToUpperInvariant(),
                ProvinceCode = string.IsNullOrWhiteSpace(dto.ProvinceCode) ? null : dto.ProvinceCode.Trim().ToUpperInvariant(),
                CityNames = dto.CityNames?.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).ToList() ?? [],
                RawText = NullIfWhiteSpace(dto.RawText)
            };

    private static GeographicScopeDto ToScopeDto(GeographicScope scope) =>
        new(scope.ScopeType, scope.CountryCode, scope.ProvinceCode, scope.CityNames, scope.RawText);

    private static string? NullIfWhiteSpace(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static void AddAudit(AppDbContext db, HttpContext ctx, string action, Guid entityId, object details, DateTime now)
    {
        db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = ctx.User.FindFirstValue(ClaimTypes.NameIdentifier),
            ActorEmail = ctx.User.FindFirstValue(ClaimTypes.Email),
            Action = action,
            EntityType = "FlashSale",
            EntityId = entityId.ToString(),
            DetailsJson = JsonSerializer.Serialize(details),
            CorrelationId = ctx.Items[CorrelationIdMiddleware.HeaderName] as string,
            OccurredAtUtc = now
        });
    }
}
