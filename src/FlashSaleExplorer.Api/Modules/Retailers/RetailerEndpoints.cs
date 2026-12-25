using System.Security.Claims;
using System.Text.Json;
using FlashSaleExplorer.Api.Modules.Auth;
using FlashSaleExplorer.Domain.Administration;
using FlashSaleExplorer.Domain.Common;
using FlashSaleExplorer.Domain.Retailers;
using FlashSaleExplorer.Infrastructure.Identity;
using FlashSaleExplorer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlashSaleExplorer.Api.Modules.Retailers;

public sealed record RetailerUpsertRequest(
    string Name,
    string? Slug,
    string Website,
    string? LogoUrl,
    string? Description,
    string BusinessCategory,
    string? Country,
    bool IsActive = true);

public sealed record RetailerResponse(
    Guid Id,
    string Name,
    string NormalizedName,
    string Slug,
    string Website,
    string? LogoUrl,
    string? Description,
    string BusinessCategory,
    string Country,
    bool IsActive,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    bool IsDeleted,
    DateTime? DeletedAtUtc,
    string? DeletedBy);

public sealed record PublicRetailerResponse(
    Guid Id,
    string Name,
    string Slug,
    string Website,
    string? LogoUrl,
    string BusinessCategory,
    string Country);

public static class RetailerEndpoints
{
    public static void MapRetailerEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var admin = endpoints.MapGroup("/api/admin/retailers")
            .WithTags("Admin - Retailers")
            .RequireAuthorization(AdminAuthConstants.AdminPolicy);

        admin.MapGet("/", async (
            bool? includeDeleted,
            string? search,
            AppDbContext db) =>
        {
            var query = includeDeleted == true
                ? db.Retailers.IgnoreQueryFilters()
                : db.Retailers;

            if (!string.IsNullOrWhiteSpace(search))
            {
                var norm = RetailerNameNormalizer.NormalizeName(search);
                query = query.Where(r => r.NormalizedName.Contains(norm) || r.Slug.Contains(norm));
            }

            var items = await query
                .OrderBy(r => r.IsDeleted)
                .ThenBy(r => r.Name)
                .Select(r => ToResponse(r))
                .ToListAsync();

            return Results.Ok(items);
        })
        .Produces<IReadOnlyList<RetailerResponse>>(StatusCodes.Status200OK);

        admin.MapGet("/{id:guid}", async (Guid id, AppDbContext db) =>
        {
            var retailer = await db.Retailers.IgnoreQueryFilters()
                .FirstOrDefaultAsync(r => r.Id == id);
            return retailer is null
                ? Results.Problem(title: "Retailer not found.", statusCode: StatusCodes.Status404NotFound)
                : Results.Ok(ToResponse(retailer));
        })
        .Produces<RetailerResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status404NotFound);

        admin.MapPost("/", async (
            RetailerUpsertRequest request,
            HttpContext httpContext,
            AppDbContext db,
            IClock clock) =>
        {
            var validationError = ValidateRequest(request, out var slug, out var country);
            if (validationError is not null)
            {
                return validationError;
            }

            if (await db.Retailers.AnyAsync(r => r.Slug == slug))
            {
                return Results.Problem(
                    title: "Duplicate retailer slug.",
                    detail: $"An active retailer with slug '{slug}' already exists.",
                    statusCode: StatusCodes.Status409Conflict);
            }

            var now = clock.UtcNow;
            var retailer = new Retailer
            {
                Name = request.Name.Trim(),
                NormalizedName = RetailerNameNormalizer.NormalizeName(request.Name),
                Slug = slug,
                Website = request.Website.Trim(),
                LogoUrl = string.IsNullOrWhiteSpace(request.LogoUrl) ? null : request.LogoUrl.Trim(),
                Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
                BusinessCategory = request.BusinessCategory.Trim(),
                Country = country,
                IsActive = request.IsActive,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };

            db.Retailers.Add(retailer);
            AddAudit(db, httpContext, "CreateRetailer", retailer.Id, new { retailer.Name, retailer.Slug }, now);
            await db.SaveChangesAsync();

            return Results.Created($"/api/admin/retailers/{retailer.Id}", ToResponse(retailer));
        })
        .AddEndpointFilter<AntiforgeryEndpointFilter>()
        .Produces<RetailerResponse>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status409Conflict);

        admin.MapPut("/{id:guid}", async (
            Guid id,
            RetailerUpsertRequest request,
            HttpContext httpContext,
            AppDbContext db,
            IClock clock) =>
        {
            var retailer = await db.Retailers.FirstOrDefaultAsync(r => r.Id == id);
            if (retailer is null)
            {
                return Results.Problem(title: "Retailer not found.", statusCode: StatusCodes.Status404NotFound);
            }

            var validationError = ValidateRequest(request, out var slug, out var country);
            if (validationError is not null)
            {
                return validationError;
            }

            if (await db.Retailers.AnyAsync(r => r.Slug == slug && r.Id != id))
            {
                return Results.Problem(
                    title: "Duplicate retailer slug.",
                    detail: $"Another active retailer with slug '{slug}' already exists.",
                    statusCode: StatusCodes.Status409Conflict);
            }

            var now = clock.UtcNow;
            retailer.Name = request.Name.Trim();
            retailer.NormalizedName = RetailerNameNormalizer.NormalizeName(request.Name);
            retailer.Slug = slug;
            retailer.Website = request.Website.Trim();
            retailer.LogoUrl = string.IsNullOrWhiteSpace(request.LogoUrl) ? null : request.LogoUrl.Trim();
            retailer.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
            retailer.BusinessCategory = request.BusinessCategory.Trim();
            retailer.Country = country;
            retailer.IsActive = request.IsActive;
            retailer.UpdatedAtUtc = now;

            AddAudit(db, httpContext, "UpdateRetailer", retailer.Id, new { retailer.Name, retailer.Slug, retailer.IsActive }, now);
            await db.SaveChangesAsync();

            return Results.Ok(ToResponse(retailer));
        })
        .AddEndpointFilter<AntiforgeryEndpointFilter>()
        .Produces<RetailerResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        admin.MapDelete("/{id:guid}", async (
            Guid id,
            HttpContext httpContext,
            AppDbContext db,
            IClock clock) =>
        {
            var retailer = await db.Retailers.FirstOrDefaultAsync(r => r.Id == id);
            if (retailer is null)
            {
                return Results.Problem(title: "Retailer not found.", statusCode: StatusCodes.Status404NotFound);
            }

            var now = clock.UtcNow;
            retailer.IsDeleted = true;
            retailer.DeletedAtUtc = now;
            retailer.DeletedBy = httpContext.User.FindFirstValue(ClaimTypes.Email);
            retailer.UpdatedAtUtc = now;

            AddAudit(db, httpContext, "SoftDeleteRetailer", retailer.Id, new { retailer.Name, retailer.Slug }, now);
            await db.SaveChangesAsync();

            return Results.NoContent();
        })
        .AddEndpointFilter<AntiforgeryEndpointFilter>()
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status404NotFound);

        admin.MapPost("/{id:guid}/restore", async (
            Guid id,
            HttpContext httpContext,
            AppDbContext db,
            IClock clock) =>
        {
            var retailer = await db.Retailers.IgnoreQueryFilters()
                .FirstOrDefaultAsync(r => r.Id == id);
            if (retailer is null)
            {
                return Results.Problem(title: "Retailer not found.", statusCode: StatusCodes.Status404NotFound);
            }

            if (!retailer.IsDeleted)
            {
                return Results.Ok(ToResponse(retailer));
            }

            if (await db.Retailers.AnyAsync(r => r.Slug == retailer.Slug && r.Id != id))
            {
                return Results.Problem(
                    title: "Cannot restore retailer due to slug conflict.",
                    detail: $"An active retailer already uses slug '{retailer.Slug}'.",
                    statusCode: StatusCodes.Status409Conflict);
            }

            var now = clock.UtcNow;
            retailer.IsDeleted = false;
            retailer.DeletedAtUtc = null;
            retailer.DeletedBy = null;
            retailer.UpdatedAtUtc = now;

            AddAudit(db, httpContext, "RestoreRetailer", retailer.Id, new { retailer.Name, retailer.Slug }, now);
            await db.SaveChangesAsync();

            return Results.Ok(ToResponse(retailer));
        })
        .AddEndpointFilter<AntiforgeryEndpointFilter>()
        .Produces<RetailerResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        endpoints.MapGet("/api/public/retailers", async (AppDbContext db) =>
        {
            var items = await db.Retailers
                .Where(r => r.IsActive)
                .OrderBy(r => r.Name)
                .Select(r => new PublicRetailerResponse(
                    r.Id, r.Name, r.Slug, r.Website, r.LogoUrl, r.BusinessCategory, r.Country))
                .ToListAsync();

            return Results.Ok(items);
        })
        .WithTags("Public - Retailers")
        .AllowAnonymous()
        .Produces<IReadOnlyList<PublicRetailerResponse>>(StatusCodes.Status200OK);
    }

    private static IResult? ValidateRequest(RetailerUpsertRequest request, out string slug, out string country)
    {
        slug = string.Empty;
        country = string.IsNullOrWhiteSpace(request.Country) ? "CA" : request.Country.Trim().ToUpperInvariant();

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return ValidationProblem("Name is required.");
        }

        slug = string.IsNullOrWhiteSpace(request.Slug)
            ? RetailerNameNormalizer.GenerateSlug(request.Name)
            : RetailerNameNormalizer.GenerateSlug(request.Slug);

        if (string.IsNullOrWhiteSpace(slug))
        {
            return ValidationProblem("A valid slug could not be generated from the supplied name or slug.");
        }

        if (!UrlRules.IsValidHttpOrHttpsUrl(request.Website))
        {
            return ValidationProblem("Website must be a valid HTTP or HTTPS URL.");
        }

        if (!string.IsNullOrWhiteSpace(request.LogoUrl) && !UrlRules.IsValidHttpsUrl(request.LogoUrl))
        {
            return ValidationProblem("LogoUrl must be a valid external HTTPS URL.");
        }

        if (!RetailCategory.IsValid(request.BusinessCategory))
        {
            return ValidationProblem($"BusinessCategory must be one of: {string.Join(", ", RetailCategory.All)}.");
        }

        if (country.Length != 2)
        {
            return ValidationProblem("Country must be a 2-letter ISO code (e.g., CA).");
        }

        return null;
    }

    private static IResult ValidationProblem(string detail) =>
        Results.Problem(
            title: "Validation failed.",
            detail: detail,
            statusCode: StatusCodes.Status400BadRequest);

    private static RetailerResponse ToResponse(Retailer r) => new(
        r.Id, r.Name, r.NormalizedName, r.Slug, r.Website, r.LogoUrl, r.Description,
        r.BusinessCategory, r.Country, r.IsActive, r.CreatedAtUtc, r.UpdatedAtUtc,
        r.IsDeleted, r.DeletedAtUtc, r.DeletedBy);

    private static void AddAudit(AppDbContext db, HttpContext ctx, string action, Guid entityId, object details, DateTime now)
    {
        db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = ctx.User.FindFirstValue(ClaimTypes.NameIdentifier),
            ActorEmail = ctx.User.FindFirstValue(ClaimTypes.Email),
            Action = action,
            EntityType = "Retailer",
            EntityId = entityId.ToString(),
            DetailsJson = JsonSerializer.Serialize(details),
            CorrelationId = ctx.Items[CorrelationIdMiddleware.HeaderName] as string,
            OccurredAtUtc = now
        });
    }
}
