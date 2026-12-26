using System.Security.Claims;
using System.Text.Json;
using FlashSaleExplorer.Api.Modules.Auth;
using FlashSaleExplorer.Domain.Administration;
using FlashSaleExplorer.Domain.Common;
using FlashSaleExplorer.Domain.FlashSales;
using FlashSaleExplorer.Domain.Provenance;
using FlashSaleExplorer.Infrastructure.Ingestion;
using FlashSaleExplorer.Infrastructure.Identity;
using FlashSaleExplorer.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace FlashSaleExplorer.Api.Modules.Ingestion;

public sealed record IngestionRecordResponse(
    Guid Id,
    IngestionSourceType SourceType,
    string? OriginalReference,
    DateTime CollectedAtUtc,
    string? ContentType,
    string? RawStorageKey,
    string? ContentHash,
    IngestionProcessingStatus ProcessingStatus,
    string? ErrorMessage,
    DateTime? RetainUntilUtc,
    string CorrelationId,
    IReadOnlyList<Guid> ExtractionResultIds);

public sealed record CandidateResponse(
    Guid Id,
    Guid IngestionRecordId,
    ClassificationCategory ClassificationCategory,
    string? RetailerRawText,
    Guid? MatchedRetailerId,
    string? MatchedRetailerName,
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
    JsonElement GeographicScope,
    string? SourceUrl,
    double Confidence,
    IReadOnlyList<string> Evidence,
    IReadOnlyList<string> ValidationWarnings,
    JsonElement DuplicateMatches,
    ExtractionReviewStatus ReviewStatus,
    Guid? FlashSaleId,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public sealed record CandidateEditRequest(
    Guid? RetailerId,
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
    string? SourceUrl,
    bool Publish,
    bool AcknowledgeUnknownChannel = false);

public sealed record DuplicateResolutionRequest(
    string Action,
    Guid? ExistingFlashSaleId,
    bool Publish = false);

public sealed record UrlSubmissionRequest(string Url);

public sealed record CandidatePage(
    IReadOnlyList<CandidateResponse> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);

public sealed record CandidateApprovalResponse(
    Guid ExtractionResultId,
    Guid FlashSaleId,
    PublicationStatus PublicationStatus);

public static class IngestionEndpoints
{
    public static void MapIngestionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var admin = endpoints.MapGroup("/api/admin/ingestion")
            .WithTags("Admin - Ingestion")
            .RequireAuthorization(AdminAuthConstants.AdminPolicy);

        admin.MapPost("/import", async (
            [FromForm] IFormFile file,
            HttpContext httpContext,
            FileIngestionProcessor processor,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (file is null || file.Length == 0)
            {
                return Results.Problem(title: "A non-empty file is required.", statusCode: 400);
            }
            var correlationId = httpContext.Items[CorrelationIdMiddleware.HeaderName] as string
                ?? Guid.NewGuid().ToString("N");
            var (record, error) = await processor.ProcessAsync(
                file.FileName,
                file.ContentType,
                file.OpenReadStream(),
                correlationId,
                cancellationToken);
            if (record is null)
            {
                return Results.Problem(title: error ?? "File import failed.", statusCode: 400);
            }
            if (error is not null)
            {
                return Results.Problem(title: "File ingestion processing failed.", detail: error, statusCode: 422);
            }
            await db.Entry(record).Collection(r => r.ExtractionResults).LoadAsync(cancellationToken);
            return Results.Created($"/api/admin/ingestion/records/{record.Id}", ToRecord(record));
        })
        .AddEndpointFilter<AntiforgeryEndpointFilter>()
        .DisableAntiforgery()
        .Accepts<IFormFile>("multipart/form-data")
        .Produces<IngestionRecordResponse>(201);

        admin.MapPost("/urls", async (
            UrlSubmissionRequest request,
            HttpContext httpContext,
            IUrlFetcher fetcher,
            FileIngestionProcessor processor,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!Uri.TryCreate(request.Url, UriKind.Absolute, out var uri))
            {
                return Results.Problem(title: "A valid absolute HTTP or HTTPS URL is required.", statusCode: 400);
            }
            try
            {
                SafeUrlFetcher.ValidateUri(uri);
            }
            catch (UrlSubmissionException exception)
            {
                return Results.Problem(title: "URL submission rejected.", detail: exception.Message, statusCode: 400);
            }

            UrlFetchResult fetched;
            try
            {
                fetched = await fetcher.FetchAsync(uri, cancellationToken);
            }
            catch (UrlSubmissionException exception)
            {
                return Results.Problem(title: "URL content could not be retrieved.", detail: exception.Message, statusCode: 422);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return Results.Problem(title: "URL retrieval timed out.", statusCode: 422);
            }
            catch (HttpRequestException)
            {
                return Results.Problem(title: "The submitted URL could not be retrieved.", statusCode: 422);
            }

            var correlationId = httpContext.Items[CorrelationIdMiddleware.HeaderName] as string
                ?? Guid.NewGuid().ToString("N");
            await using var content = new MemoryStream(fetched.Content);
            var (record, error) = await processor.ProcessAsync(
                "url-submission.html",
                fetched.ContentType,
                content,
                correlationId,
                cancellationToken,
                IngestionSourceType.UrlSubmission,
                uri.AbsoluteUri);
            if (record is null)
            {
                return Results.Problem(title: error ?? "URL ingestion failed.", statusCode: 422);
            }
            if (error is not null)
            {
                return Results.Problem(title: "URL ingestion processing failed.", detail: error, statusCode: 422);
            }

            var candidates = await db.ExtractionResults
                .Where(candidate => candidate.IngestionRecordId == record.Id)
                .ToListAsync(cancellationToken);
            foreach (var candidate in candidates.Where(candidate => candidate.SourceUrl is null))
            {
                candidate.SourceUrl = fetched.FinalUri.AbsoluteUri;
                var warnings = JsonSerializer.Deserialize<List<string>>(candidate.ValidationWarningsJson) ?? [];
                warnings.Remove("Source URL is missing.");
                candidate.ValidationWarningsJson = JsonSerializer.Serialize(warnings);
            }
            await db.SaveChangesAsync(cancellationToken);
            await db.Entry(record).Collection(r => r.ExtractionResults).LoadAsync(cancellationToken);
            return Results.Created($"/api/admin/ingestion/records/{record.Id}", ToRecord(record));
        })
        .AddEndpointFilter<AntiforgeryEndpointFilter>()
        .Produces<IngestionRecordResponse>(201)
        .ProducesProblem(400)
        .ProducesProblem(422);

        admin.MapGet("/records", async (
            int? page,
            int? pageSize,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var p = Math.Max(1, page ?? 1);
            var ps = Math.Clamp(pageSize ?? 20, 1, 100);
            var query = db.IngestionRecords
                .Include(r => r.ExtractionResults)
                .OrderByDescending(r => r.CollectedAtUtc);
            var total = await query.CountAsync(cancellationToken);
            var records = await query.Skip((p - 1) * ps).Take(ps).ToListAsync(cancellationToken);
            var totalPages = total == 0 ? 0 : (int)Math.Ceiling(total / (double)ps);
            return Results.Ok(new
            {
                items = records.Select(ToRecord).ToList(),
                page = p,
                pageSize = ps,
                totalCount = total,
                totalPages
            });
        });

        admin.MapGet("/records/{id:guid}", async (
            Guid id,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var record = await db.IngestionRecords
                .Include(ingestion => ingestion.ExtractionResults)
                .FirstOrDefaultAsync(ingestion => ingestion.Id == id, cancellationToken);
            return record is null
                ? Results.Problem(title: "Ingestion record not found.", statusCode: 404)
                : Results.Ok(ToRecord(record));
        })
        .Produces<IngestionRecordResponse>(200)
        .ProducesProblem(404);

        admin.MapGet("/candidates", async (
            ExtractionReviewStatus? status,
            ClassificationCategory? classification,
            int? page,
            int? pageSize,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var p = Math.Max(1, page ?? 1);
            var ps = Math.Clamp(pageSize ?? 20, 1, 100);
            var query = db.ExtractionResults
                .Include(e => e.IngestionRecord)
                .AsQueryable();
            if (status.HasValue) query = query.Where(e => e.ReviewStatus == status.Value);
            if (classification.HasValue) query = query.Where(e => e.ClassificationCategory == classification.Value);
            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderByDescending(e => e.CreatedAtUtc)
                .ThenByDescending(e => e.Confidence)
                .Skip((p - 1) * ps)
                .Take(ps)
                .ToListAsync(cancellationToken);
            var totalPages = total == 0 ? 0 : (int)Math.Ceiling(total / (double)ps);
            var retailerIds = items.Where(i => i.MatchedRetailerId.HasValue)
                .Select(i => i.MatchedRetailerId!.Value).Distinct().ToList();
            var retailerNames = await db.Retailers
                .Where(r => retailerIds.Contains(r.Id))
                .ToDictionaryAsync(r => r.Id, r => r.Name, cancellationToken);
            var responses = items.Select(i => ToCandidate(i, retailerNames)).ToList();
            return Results.Ok(new CandidatePage(responses, p, ps, total, totalPages));
        });

        admin.MapGet("/candidates/{id:guid}", async (
            Guid id,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var candidate = await db.ExtractionResults
                .Include(e => e.IngestionRecord)
                .FirstOrDefaultAsync(e => e.Id == id, cancellationToken);
            if (candidate is null) return Results.Problem(title: "Extraction candidate not found.", statusCode: 404);
            var names = candidate.MatchedRetailerId.HasValue
                ? await db.Retailers.Where(r => r.Id == candidate.MatchedRetailerId.Value)
                    .ToDictionaryAsync(r => r.Id, r => r.Name, cancellationToken)
                : new Dictionary<Guid, string>();
            return Results.Ok(ToCandidate(candidate, names));
        });

        admin.MapGet("/candidates/{id:guid}/raw", async (
            Guid id,
            AppDbContext db,
            IConfiguration configuration,
            CancellationToken cancellationToken) =>
        {
            var candidate = await db.ExtractionResults
                .Include(e => e.IngestionRecord)
                .FirstOrDefaultAsync(e => e.Id == id, cancellationToken);
            var key = candidate?.IngestionRecord?.RawStorageKey;
            if (string.IsNullOrWhiteSpace(key))
                return Results.Problem(title: "Raw source content is unavailable.", statusCode: 404);

            var configured = configuration["Storage:RawIngestionPath"] ?? "./data/raw-ingestion";
            var root = Path.IsPathFullyQualified(configured)
                ? Path.GetFullPath(configured)
                : Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), configured));
            var fullPath = Path.GetFullPath(Path.Combine(root, key));
            var rootWithSeparator = root.EndsWith(Path.DirectorySeparatorChar)
                ? root
                : root + Path.DirectorySeparatorChar;
            if (!fullPath.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase)
                || !File.Exists(fullPath))
            {
                return Results.Problem(title: "Raw source content is unavailable.", statusCode: 404);
            }
            var content = await File.ReadAllTextAsync(fullPath, cancellationToken);
            return Results.Text(content, candidate!.IngestionRecord!.ContentType ?? "text/plain");
        });

        admin.MapPut("/candidates/{id:guid}", async (
            Guid id,
            CandidateEditRequest request,
            AppDbContext db,
            IClock clock,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var candidate = await db.ExtractionResults.FindAsync([id], cancellationToken);
            if (candidate is null) return Results.Problem(title: "Extraction candidate not found.", statusCode: 404);
            if (string.IsNullOrWhiteSpace(request.Title)) return Results.Problem(title: "Title is required.", statusCode: 400);
            if (!RetailCategory.IsValid(request.Category)) return Results.Problem(title: "Category is invalid.", statusCode: 400);

            candidate.MatchedRetailerId = request.RetailerId;
            candidate.Title = request.Title.Trim();
            candidate.Description = request.Description?.Trim();
            candidate.SourceLanguage = request.SourceLanguage;
            candidate.StartDateTimeUtc = request.StartDateTimeUtc;
            candidate.EndDateTimeUtc = request.EndDateTimeUtc;
            candidate.TimeZone = request.TimeZone?.Trim();
            candidate.DiscountDescription = request.DiscountDescription?.Trim();
            candidate.Currency = request.Currency?.Trim();
            candidate.Category = request.Category;
            candidate.SaleChannel = request.SaleChannel;
            candidate.SourceUrl = request.SourceUrl?.Trim();
            candidate.UpdatedAtUtc = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            return await CandidateWithRetailerNames(candidate, db, cancellationToken);
        })
        .AddEndpointFilter<AntiforgeryEndpointFilter>()
        .Produces<CandidateResponse>(200)
        .ProducesProblem(400)
        .ProducesProblem(404);

        admin.MapPost("/candidates/{id:guid}/approve", async (
            Guid id,
            CandidateEditRequest request,
            AppDbContext db,
            IClock clock,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var candidate = await db.ExtractionResults.FindAsync([id], cancellationToken);
            if (candidate is null) return Results.Problem(title: "Extraction candidate not found.", statusCode: 404);
            if (candidate.ReviewStatus is ExtractionReviewStatus.Rejected
                or ExtractionReviewStatus.DuplicateLinked) return Results.Problem(title: "Candidate cannot be approved in its current state.", statusCode: 409);

            if (string.IsNullOrWhiteSpace(request.Title))
                return Results.Problem(title: "Title is required.", statusCode: 400);
            if (!RetailCategory.IsValid(request.Category))
                return Results.Problem(title: "Category is invalid.", statusCode: 400);
            if (!string.IsNullOrWhiteSpace(request.SourceUrl)
                && !UrlRules.IsValidHttpOrHttpsUrl(request.SourceUrl))
                return Results.Problem(title: "Source URL must use HTTP or HTTPS.", statusCode: 400);
            if (request.RetailerId.HasValue
                && !await db.Retailers.AnyAsync(retailer => retailer.Id == request.RetailerId.Value, cancellationToken))
                return Results.Problem(title: "Referenced retailer was not found or is deleted.", statusCode: 400);
            if (request.Publish && !request.RetailerId.HasValue)
                return Results.Problem(title: "A retailer is required before publication.", statusCode: 400);
            if (request.Publish && request.SaleChannel == SaleChannel.Unknown && !request.AcknowledgeUnknownChannel)
                return Results.Problem(title: "Unknown sale channel requires acknowledgement.", statusCode: 400,
                    extensions: new Dictionary<string, object?> { ["warningCodes"] = new[] { "unknown_sale_channel" } });

            var now = clock.UtcNow;
            var sale = new FlashSale
            {
                RetailerId = request.RetailerId,
                Title = request.Title.Trim(),
                Description = request.Description?.Trim(),
                SourceLanguage = request.SourceLanguage,
                StartDateTimeUtc = request.StartDateTimeUtc,
                EndDateTimeUtc = request.EndDateTimeUtc,
                TimeZone = request.TimeZone?.Trim(),
                DiscountDescription = request.DiscountDescription?.Trim(),
                Currency = request.Currency?.Trim(),
                Category = request.Category,
                SaleChannel = request.SaleChannel,
                GeographicScope = new GeographicScope
                {
                    ScopeType = GeographicScopeType.Unknown,
                    CountryCode = "CA",
                    ProvinceCode = "QC"
                },
                SourceUrl = request.SourceUrl?.Trim(),
                LifecycleStatus = LifecycleCalculator.Calculate(
                    request.StartDateTimeUtc,
                    request.EndDateTimeUtc,
                    now).LifecycleStatus,
                PublicationStatus = request.Publish ? PublicationStatus.Published : PublicationStatus.Unpublished,
                VerificationOutcome = VerificationOutcome.StatusUnknown,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };
            db.FlashSales.Add(sale);
            db.FlashSaleSources.Add(new FlashSaleSource
            {
                FlashSaleId = sale.Id,
                IngestionRecordId = candidate.IngestionRecordId,
                LinkedAtUtc = now,
                LinkedBy = httpContext.User.FindFirstValue(ClaimTypes.Email)
            });
            candidate.FlashSaleId = sale.Id;
            candidate.ReviewStatus = ExtractionReviewStatus.DistinctCreated;
            candidate.MatchedRetailerId = request.RetailerId;
            candidate.UpdatedAtUtc = now;

            db.AuditLogs.Add(new AuditLog
            {
                ActorEmail = httpContext.User.FindFirstValue(ClaimTypes.Email),
                Action = request.Publish ? "approve_publish" : "approve_unpublished",
                EntityType = "ExtractionResult",
                EntityId = candidate.Id.ToString(),
                DetailsJson = JsonSerializer.Serialize(new { flashSaleId = sale.Id, ingestionRecordId = candidate.IngestionRecordId }),
                CorrelationId = httpContext.Items[CorrelationIdMiddleware.HeaderName] as string,
                OccurredAtUtc = now
            });
            await db.SaveChangesAsync(cancellationToken);
            return Results.Created(
                $"/api/admin/sales/{sale.Id}",
                new CandidateApprovalResponse(candidate.Id, sale.Id, sale.PublicationStatus));
        })
        .AddEndpointFilter<AntiforgeryEndpointFilter>()
        .Produces<CandidateApprovalResponse>(StatusCodes.Status201Created)
        .ProducesProblem(400)
        .ProducesProblem(404)
        .ProducesProblem(409);

        admin.MapPost("/candidates/{id:guid}/reject", async (
            Guid id,
            AppDbContext db,
            IClock clock,
            CancellationToken cancellationToken) =>
        {
            var candidate = await db.ExtractionResults.FindAsync([id], cancellationToken);
            if (candidate is null) return Results.Problem(title: "Extraction candidate not found.", statusCode: 404);
            candidate.ReviewStatus = ExtractionReviewStatus.Rejected;
            candidate.UpdatedAtUtc = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            return Results.NoContent();
        })
        .AddEndpointFilter<AntiforgeryEndpointFilter>()
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(404);

        admin.MapPost("/candidates/{id:guid}/reprocess", async (
            Guid id,
            AppDbContext db,
            IClock clock,
            CancellationToken cancellationToken) =>
        {
            var candidate = await db.ExtractionResults.FindAsync([id], cancellationToken);
            if (candidate is null) return Results.Problem(title: "Extraction candidate not found.", statusCode: 404);
            candidate.ReviewStatus = ExtractionReviewStatus.Reprocessing;
            candidate.ValidationWarningsJson = JsonSerializer.Serialize(new[] { "Reprocessing requested by administrator." });
            candidate.UpdatedAtUtc = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            return Results.NoContent();
        })
        .AddEndpointFilter<AntiforgeryEndpointFilter>()
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(404);

        admin.MapPost("/candidates/{id:guid}/duplicate", async (
            Guid id,
            DuplicateResolutionRequest request,
            AppDbContext db,
            IClock clock,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var candidate = await db.ExtractionResults.FindAsync([id], cancellationToken);
            if (candidate is null) return Results.Problem(title: "Extraction candidate not found.", statusCode: 404);
            var action = request.Action.Trim().ToLowerInvariant();
            var now = clock.UtcNow;

            if (action is "link_existing")
            {
                if (!request.ExistingFlashSaleId.HasValue)
                    return Results.Problem(title: "ExistingFlashSaleId is required.", statusCode: 400);
                var exists = await db.FlashSales.AnyAsync(s => s.Id == request.ExistingFlashSaleId.Value, cancellationToken);
                if (!exists) return Results.Problem(title: "Existing flash sale not found.", statusCode: 404);
                db.FlashSaleSources.Add(new FlashSaleSource
                {
                    FlashSaleId = request.ExistingFlashSaleId.Value,
                    IngestionRecordId = candidate.IngestionRecordId,
                    LinkedAtUtc = now,
                    LinkedBy = httpContext.User.FindFirstValue(ClaimTypes.Email)
                });
                candidate.FlashSaleId = request.ExistingFlashSaleId.Value;
                candidate.ReviewStatus = ExtractionReviewStatus.DuplicateLinked;
            }
            else if (action is "reject_duplicate")
            {
                candidate.ReviewStatus = ExtractionReviewStatus.Rejected;
            }
            else if (action is "keep_separate")
            {
                candidate.ReviewStatus = ExtractionReviewStatus.DistinctCreated;
            }
            else
            {
                return Results.Problem(title: "Invalid duplicate resolution action.", statusCode: 400);
            }

            candidate.UpdatedAtUtc = now;
            db.AuditLogs.Add(new AuditLog
            {
                ActorEmail = httpContext.User.FindFirstValue(ClaimTypes.Email),
                Action = "resolve_duplicate",
                EntityType = "ExtractionResult",
                EntityId = candidate.Id.ToString(),
                DetailsJson = JsonSerializer.Serialize(new { action, request.ExistingFlashSaleId }),
                CorrelationId = httpContext.Items[CorrelationIdMiddleware.HeaderName] as string,
                OccurredAtUtc = now
            });
            await db.SaveChangesAsync(cancellationToken);
            return Results.NoContent();
        })
        .AddEndpointFilter<AntiforgeryEndpointFilter>()
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(400)
        .ProducesProblem(404);
    }

    private static IngestionRecordResponse ToRecord(IngestionRecord record) => new(
        record.Id,
        record.SourceType,
        record.OriginalReference,
        record.CollectedAtUtc,
        record.ContentType,
        record.RawStorageKey,
        record.ContentHash,
        record.ProcessingStatus,
        record.ErrorMessage,
        record.RetainUntilUtc,
        record.CorrelationId,
        record.ExtractionResults.Select(r => r.Id).ToList());

    private static CandidateResponse ToCandidate(
        ExtractionResult candidate,
        IReadOnlyDictionary<Guid, string> retailerNames)
    {
        static JsonElement ParseJson(string value)
        {
            try { using var doc = JsonDocument.Parse(value); return doc.RootElement.Clone(); }
            catch { return JsonDocument.Parse("[]").RootElement.Clone(); }
        }

        static IReadOnlyList<string> ParseStringList(string value)
        {
            try
            {
                return JsonSerializer.Deserialize<List<string>>(value) ?? [];
            }
            catch { return []; }
        }

        JsonElement scope;
        try { using var doc = JsonDocument.Parse(candidate.GeographicScopeJson); scope = doc.RootElement.Clone(); }
        catch { using var doc = JsonDocument.Parse("{}"); scope = doc.RootElement.Clone(); }

        retailerNames.TryGetValue(candidate.MatchedRetailerId ?? Guid.Empty, out var retailerName);
        return new CandidateResponse(
            candidate.Id,
            candidate.IngestionRecordId,
            candidate.ClassificationCategory,
            candidate.RetailerRawText,
            candidate.MatchedRetailerId,
            retailerName,
            candidate.Title,
            candidate.Description,
            candidate.SourceLanguage,
            candidate.StartDateTimeUtc,
            candidate.EndDateTimeUtc,
            candidate.TimeZone,
            candidate.DiscountDescription,
            candidate.Currency,
            candidate.Category,
            candidate.SaleChannel,
            scope,
            candidate.SourceUrl,
            candidate.Confidence,
            ParseStringList(candidate.EvidenceJson),
            ParseStringList(candidate.ValidationWarningsJson),
            ParseJson(candidate.DuplicateMatchesJson),
            candidate.ReviewStatus,
            candidate.FlashSaleId,
            candidate.CreatedAtUtc,
            candidate.UpdatedAtUtc);
    }

    private static async Task<IResult> CandidateWithRetailerNames(
        ExtractionResult candidate,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var names = candidate.MatchedRetailerId.HasValue
            ? await db.Retailers.Where(r => r.Id == candidate.MatchedRetailerId.Value)
                .ToDictionaryAsync(r => r.Id, r => r.Name, cancellationToken)
            : new Dictionary<Guid, string>();
        return Results.Ok(ToCandidate(candidate, names));
    }
}
