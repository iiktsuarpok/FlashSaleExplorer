using FlashSaleExplorer.Api.Modules.FlashSales;
using FlashSaleExplorer.Domain.Common;
using FlashSaleExplorer.Domain.FlashSales;
using FlashSaleExplorer.Infrastructure.Identity;
using FlashSaleExplorer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlashSaleExplorer.Api.Modules.Admin;

public sealed record AuditLogDto(
    Guid Id,
    string? ActorEmail,
    string Action,
    string EntityType,
    string? EntityId,
    string? DetailsJson,
    string? CorrelationId,
    DateTime OccurredAtUtc);

public sealed record DashboardSummaryDto(
    int TotalIngestionRecords,
    int PendingReview,
    int PublishedSales,
    int ActiveSales,
    int UpcomingSales,
    int ExpiredSales,
    int UnknownSales,
    int TotalRetailers,
    IReadOnlyList<AuditLogDto> RecentAuditLogs);

public static class AdminEndpoints
{
    public static void MapAdminEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var admin = endpoints.MapGroup("/api/admin")
            .WithTags("Admin - Dashboard & Audit")
            .RequireAuthorization(AdminAuthConstants.AdminPolicy);

        admin.MapGet("/dashboard", async (AppDbContext db, IClock clock) =>
        {
            var now = clock.UtcNow;
            var totalIngestion = await db.IngestionRecords.CountAsync();
            var totalRetailers = await db.Retailers.CountAsync();
            var sales = await db.FlashSales.ToListAsync();

            var active = 0;
            var upcoming = 0;
            var expired = 0;
            var unknown = 0;

            foreach (var s in sales)
            {
                var status = LifecycleCalculator.Calculate(s.StartDateTimeUtc, s.EndDateTimeUtc, now, currentOutcome: s.VerificationOutcome).LifecycleStatus;
                switch (status)
                {
                    case LifecycleStatus.Active: active++; break;
                    case LifecycleStatus.Upcoming: upcoming++; break;
                    case LifecycleStatus.Expired: expired++; break;
                    default: unknown++; break;
                }
            }

            var recentLogs = await db.AuditLogs
                .OrderByDescending(a => a.OccurredAtUtc)
                .Take(10)
                .Select(a => new AuditLogDto(a.Id, a.ActorEmail, a.Action, a.EntityType, a.EntityId, a.DetailsJson, a.CorrelationId, a.OccurredAtUtc))
                .ToListAsync();

            return Results.Ok(new DashboardSummaryDto(
                totalIngestion,
                sales.Count(s => s.PublicationStatus == PublicationStatus.PendingReview),
                sales.Count(s => s.PublicationStatus == PublicationStatus.Published),
                active,
                upcoming,
                expired,
                unknown,
                totalRetailers,
                recentLogs));
        })
        .Produces<DashboardSummaryDto>(StatusCodes.Status200OK);

        admin.MapGet("/audit-logs", async (int? page, int? pageSize, AppDbContext db) =>
        {
            var p = Math.Max(1, page ?? 1);
            var ps = Math.Clamp(pageSize ?? 25, 1, 100);

            var totalCount = await db.AuditLogs.CountAsync();
            var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)ps);

            var items = await db.AuditLogs
                .OrderByDescending(a => a.OccurredAtUtc)
                .Skip((p - 1) * ps)
                .Take(ps)
                .Select(a => new AuditLogDto(a.Id, a.ActorEmail, a.Action, a.EntityType, a.EntityId, a.DetailsJson, a.CorrelationId, a.OccurredAtUtc))
                .ToListAsync();

            return Results.Ok(new PagedResult<AuditLogDto>(items, p, ps, totalCount, totalPages, "occurred_desc"));
        })
        .Produces<PagedResult<AuditLogDto>>(StatusCodes.Status200OK);
    }
}
