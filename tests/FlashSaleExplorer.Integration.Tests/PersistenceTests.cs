using FlashSaleExplorer.Domain.Administration;
using FlashSaleExplorer.Domain.Common;
using FlashSaleExplorer.Domain.FlashSales;
using FlashSaleExplorer.Domain.Retailers;
using FlashSaleExplorer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlashSaleExplorer.Integration.Tests;

public sealed class PersistenceTests : IDisposable
{
    private readonly string _dbPath;
    private readonly AppDbContext _db;

    public PersistenceTests()
    {
        _dbPath = Path.Combine(Path.GetTempPath(), $"fse-test-{Guid.NewGuid():N}.db");
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={_dbPath};Pooling=False")
            .Options;
        _db = new AppDbContext(options);
        _db.Database.Migrate();
    }

    public void Dispose()
    {
        _db.Dispose();
        if (File.Exists(_dbPath))
        {
            File.Delete(_dbPath);
        }
    }

    [Fact]
    public async Task SoftDeleteFilter_AndFilteredUniqueSlug_WorkInSqlite()
    {
        var now = DateTime.UtcNow;
        var deletedRetailer = new Retailer
        {
            Name = "Shop Nord",
            NormalizedName = RetailerNameNormalizer.NormalizeName("Shop Nord"),
            Slug = "shop-nord",
            Website = "https://shopnord.example.ca",
            BusinessCategory = RetailCategory.Apparel,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            IsDeleted = true,
            DeletedAtUtc = now,
            DeletedBy = "admin"
        };

        var activeRetailer = new Retailer
        {
            Name = "Shop Nord",
            NormalizedName = RetailerNameNormalizer.NormalizeName("Shop Nord"),
            Slug = "shop-nord",
            Website = "https://shopnord.example.ca",
            BusinessCategory = RetailCategory.Apparel,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        _db.Retailers.AddRange(deletedRetailer, activeRetailer);
        await _db.SaveChangesAsync();

        var visible = await _db.Retailers.ToListAsync();
        Assert.Single(visible);
        Assert.Equal(activeRetailer.Id, visible[0].Id);

        var all = await _db.Retailers.IgnoreQueryFilters().ToListAsync();
        Assert.Equal(2, all.Count);

        // Duplicate active slug must violate unique filtered index.
        _db.Retailers.Add(new Retailer
        {
            Name = "Shop Nord Dup",
            NormalizedName = "shop nord dup",
            Slug = "shop-nord",
            Website = "https://dup.example.ca",
            BusinessCategory = RetailCategory.Apparel,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        });

        await Assert.ThrowsAsync<DbUpdateException>(() => _db.SaveChangesAsync());
    }

    [Fact]
    public async Task UtcDateTime_RoundTripsAndSortsChronologicallyInSqlite()
    {
        var t1 = new DateTime(2026, 12, 24, 9, 30, 0, DateTimeKind.Utc);
        var t2 = new DateTime(2026, 12, 25, 1, 15, 0, DateTimeKind.Utc);
        var t3 = new DateTime(2027, 1, 2, 18, 0, 0, DateTimeKind.Utc);

        _db.FlashSales.AddRange(
            new FlashSale { Title = "S3", Category = RetailCategory.Other, EndDateTimeUtc = t3, CreatedAtUtc = t1, UpdatedAtUtc = t1 },
            new FlashSale { Title = "S1", Category = RetailCategory.Other, EndDateTimeUtc = t1, CreatedAtUtc = t1, UpdatedAtUtc = t1 },
            new FlashSale { Title = "S2", Category = RetailCategory.Other, EndDateTimeUtc = t2, CreatedAtUtc = t1, UpdatedAtUtc = t1 });
        await _db.SaveChangesAsync();

        var ordered = await _db.FlashSales
            .OrderBy(s => s.EndDateTimeUtc)
            .Select(s => new { s.Title, s.EndDateTimeUtc })
            .ToListAsync();

        Assert.Equal(["S1", "S2", "S3"], ordered.Select(x => x.Title).ToArray());
        Assert.All(ordered, x => Assert.Equal(DateTimeKind.Utc, x.EndDateTimeUtc!.Value.Kind));
    }

    [Fact]
    public async Task AuditLog_AndVerificationHistory_AreImmutable()
    {
        var now = DateTime.UtcNow;
        var sale = new FlashSale { Title = "Immutable Test", Category = RetailCategory.Electronics, CreatedAtUtc = now, UpdatedAtUtc = now };
        var audit = new AuditLog { Action = "Create", EntityType = "FlashSale", EntityId = sale.Id.ToString(), OccurredAtUtc = now };
        var history = new VerificationHistory { FlashSaleId = sale.Id, CheckedAtUtc = now, Outcome = VerificationOutcome.VerifiedActive, Method = "Manual" };

        _db.FlashSales.Add(sale);
        _db.AuditLogs.Add(audit);
        _db.VerificationHistory.Add(history);
        await _db.SaveChangesAsync();

        audit.Action = "Tampered";
        Assert.Throws<InvalidOperationException>(() => _db.SaveChanges());
        _db.Entry(audit).State = EntityState.Unchanged;

        _db.VerificationHistory.Remove(history);
        Assert.Throws<InvalidOperationException>(() => _db.SaveChanges());
    }

    [Fact]
    public void ResolveDefaultDatabasePath_ResolvesRepoRootDataDirectoryFromSubdirectory()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"fse-root-{Guid.NewGuid():N}");
        var nestedDir = Path.Combine(tempRoot, "src", "FlashSaleExplorer.Api");
        Directory.CreateDirectory(nestedDir);
        File.WriteAllText(Path.Combine(tempRoot, "FlashSaleExplorer.slnx"), "<Solution />");

        try
        {
            var resolved = AppDbContextFactory.ResolveDefaultDatabasePath(nestedDir);
            Assert.Equal(Path.Combine(tempRoot, "data", "flashsaleexplorer.db"), resolved);
            Assert.True(Directory.Exists(Path.Combine(tempRoot, "data")));
        }
        finally
        {
            Directory.Delete(tempRoot, recursive: true);
        }
    }
}
