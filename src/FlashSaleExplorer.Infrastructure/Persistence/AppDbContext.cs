using System.Text.Json;
using FlashSaleExplorer.Domain.Administration;
using FlashSaleExplorer.Domain.FlashSales;
using FlashSaleExplorer.Domain.Provenance;
using FlashSaleExplorer.Domain.Retailers;
using FlashSaleExplorer.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace FlashSaleExplorer.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Retailer> Retailers => Set<Retailer>();
    public DbSet<RetailerLocation> RetailerLocations => Set<RetailerLocation>();
    public DbSet<FlashSale> FlashSales => Set<FlashSale>();
    public DbSet<FlashSaleLocation> FlashSaleLocations => Set<FlashSaleLocation>();
    public DbSet<VerificationHistory> VerificationHistory => Set<VerificationHistory>();
    public DbSet<IngestionRecord> IngestionRecords => Set<IngestionRecord>();
    public DbSet<FlashSaleSource> FlashSaleSources => Set<FlashSaleSource>();
    public DbSet<ExtractionResult> ExtractionResults => Set<ExtractionResult>();
    public DbSet<ProcessingJob> ProcessingJobs => Set<ProcessingJob>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveConversion<IsoUtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<NullableIsoUtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        ConfigureRetailers(builder);
        ConfigureFlashSales(builder);
        ConfigureProvenance(builder);
        ConfigureAuditLog(builder);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EnforceImmutableEntities();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        EnforceImmutableEntities();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void EnforceImmutableEntities()
    {
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.Entity is AuditLog or Domain.FlashSales.VerificationHistory
                && entry.State is EntityState.Modified or EntityState.Deleted)
            {
                throw new InvalidOperationException(
                    $"{entry.Entity.GetType().Name} entries are immutable and cannot be modified or deleted.");
            }
        }
    }

    private static void ConfigureRetailers(ModelBuilder builder)
    {
        builder.Entity<Retailer>(entity =>
        {
            entity.HasKey(r => r.Id);
            entity.Property(r => r.Name).HasMaxLength(200).IsRequired();
            entity.Property(r => r.NormalizedName).HasMaxLength(200).IsRequired();
            entity.Property(r => r.Slug).HasMaxLength(200).IsRequired();
            entity.Property(r => r.Website).HasMaxLength(500).IsRequired();
            entity.Property(r => r.LogoUrl).HasMaxLength(500);
            entity.Property(r => r.Description).HasMaxLength(2000);
            entity.Property(r => r.BusinessCategory).HasMaxLength(50).IsRequired();
            entity.Property(r => r.Country).HasMaxLength(2).IsRequired();
            entity.Property(r => r.DeletedBy).HasMaxLength(256);

            entity.HasIndex(r => r.NormalizedName);
            entity.HasIndex(r => r.Slug)
                .IsUnique()
                .HasFilter("\"IsDeleted\" = 0");
            entity.HasIndex(r => r.IsDeleted);

            entity.HasQueryFilter(r => !r.IsDeleted);
        });

        builder.Entity<RetailerLocation>(entity =>
        {
            entity.HasKey(l => l.Id);
            entity.Property(l => l.Name).HasMaxLength(200).IsRequired();
            entity.Property(l => l.AddressLine1).HasMaxLength(300);
            entity.Property(l => l.City).HasMaxLength(120);
            entity.Property(l => l.ProvinceCode).HasMaxLength(10);
            entity.Property(l => l.PostalCode).HasMaxLength(20);
            entity.Property(l => l.CountryCode).HasMaxLength(2).IsRequired();

            entity.HasOne(l => l.Retailer)
                .WithMany(r => r.Locations)
                .HasForeignKey(l => l.RetailerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(l => l.RetailerId);
            entity.HasIndex(l => l.IsDeleted);
            entity.HasQueryFilter(l => !l.IsDeleted);
        });
    }

    private static void ConfigureFlashSales(ModelBuilder builder)
    {
        var cityListComparer = new ValueComparer<List<string>>(
            (a, b) => (a ?? new()).SequenceEqual(b ?? new(), StringComparer.Ordinal),
            v => v.Aggregate(0, (hash, item) => HashCode.Combine(hash, item.GetHashCode(StringComparison.Ordinal))),
            v => v.ToList());

        builder.Entity<FlashSale>(entity =>
        {
            entity.HasKey(s => s.Id);
            entity.Property(s => s.Title).HasMaxLength(300).IsRequired();
            entity.Property(s => s.Description).HasMaxLength(8000);
            entity.Property(s => s.TimeZone).HasMaxLength(100);
            entity.Property(s => s.DiscountDescription).HasMaxLength(500);
            entity.Property(s => s.Currency).HasMaxLength(3);
            entity.Property(s => s.Category).HasMaxLength(50).IsRequired();
            entity.Property(s => s.SourceUrl).HasMaxLength(1000);
            entity.Property(s => s.DeletedBy).HasMaxLength(256);

            entity.Property(s => s.SourceLanguage).HasConversion<string>().HasMaxLength(16);
            entity.Property(s => s.SaleChannel).HasConversion<string>().HasMaxLength(16);
            entity.Property(s => s.LifecycleStatus).HasConversion<string>().HasMaxLength(16);
            entity.Property(s => s.PublicationStatus).HasConversion<string>().HasMaxLength(20);
            entity.Property(s => s.VerificationOutcome).HasConversion<string>().HasMaxLength(24);

            entity.OwnsOne(s => s.GeographicScope, scope =>
            {
                scope.Property(g => g.ScopeType)
                    .HasColumnName("GeoScopeType")
                    .HasConversion<string>()
                    .HasMaxLength(24);
                scope.Property(g => g.CountryCode)
                    .HasColumnName("GeoCountryCode")
                    .HasMaxLength(2);
                scope.Property(g => g.ProvinceCode)
                    .HasColumnName("GeoProvinceCode")
                    .HasMaxLength(10);
                scope.Property(g => g.RawText)
                    .HasColumnName("GeoRawText")
                    .HasMaxLength(500);
                scope.Property(g => g.CityNames)
                    .HasColumnName("GeoCityNamesJson")
                    .HasConversion(
                        v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                        v => string.IsNullOrWhiteSpace(v)
                            ? new List<string>()
                            : JsonSerializer.Deserialize<List<string>>(v, (JsonSerializerOptions?)null) ?? new List<string>())
                    .Metadata.SetValueComparer(cityListComparer);
            });

            entity.HasOne(s => s.Retailer)
                .WithMany()
                .HasForeignKey(s => s.RetailerId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(s => s.RetailerId);
            entity.HasIndex(s => s.PublicationStatus);
            entity.HasIndex(s => s.LifecycleStatus);
            entity.HasIndex(s => s.Category);
            entity.HasIndex(s => s.SaleChannel);
            entity.HasIndex(s => s.StartDateTimeUtc);
            entity.HasIndex(s => s.EndDateTimeUtc);
            entity.HasIndex(s => s.IsDeleted);

            entity.HasQueryFilter(s => !s.IsDeleted);
        });

        builder.Entity<FlashSaleLocation>(entity =>
        {
            entity.HasKey(x => new { x.FlashSaleId, x.RetailerLocationId });
            entity.HasOne(x => x.FlashSale)
                .WithMany(s => s.Locations)
                .HasForeignKey(x => x.FlashSaleId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.RetailerLocation)
                .WithMany()
                .HasForeignKey(x => x.RetailerLocationId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<VerificationHistory>(entity =>
        {
            entity.HasKey(v => v.Id);
            entity.Property(v => v.Outcome).HasConversion<string>().HasMaxLength(24);
            entity.Property(v => v.Method).HasMaxLength(100).IsRequired();
            entity.Property(v => v.Notes).HasMaxLength(2000);
            entity.Property(v => v.ChangedFieldsJson).HasMaxLength(4000);
            entity.Property(v => v.RecordedBy).HasMaxLength(256);

            entity.HasOne(v => v.FlashSale)
                .WithMany(s => s.VerificationHistory)
                .HasForeignKey(v => v.FlashSaleId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(v => v.FlashSaleId);
            entity.HasIndex(v => v.CheckedAtUtc);
        });
    }

    private static void ConfigureProvenance(ModelBuilder builder)
    {
        builder.Entity<IngestionRecord>(entity =>
        {
            entity.HasKey(i => i.Id);
            entity.Property(i => i.SourceType).HasConversion<string>().HasMaxLength(24);
            entity.Property(i => i.ProcessingStatus).HasConversion<string>().HasMaxLength(24);
            entity.Property(i => i.OriginalReference).HasMaxLength(1000);
            entity.Property(i => i.ContentType).HasMaxLength(128);
            entity.Property(i => i.RawStorageKey).HasMaxLength(500);
            entity.Property(i => i.ContentHash).HasMaxLength(128);
            entity.Property(i => i.ErrorMessage).HasMaxLength(2000);
            entity.Property(i => i.CorrelationId).HasMaxLength(128).IsRequired();

            entity.HasIndex(i => i.SourceType);
            entity.HasIndex(i => i.ContentHash);
            entity.HasIndex(i => i.CollectedAtUtc);
        });

        builder.Entity<ExtractionResult>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.ClassificationCategory).HasConversion<string>().HasMaxLength(24);
            entity.Property(e => e.ReviewStatus).HasConversion<string>().HasMaxLength(24);
            entity.Property(e => e.SourceLanguage).HasConversion<string>().HasMaxLength(16);
            entity.Property(e => e.SaleChannel).HasConversion<string>().HasMaxLength(16);
            entity.Property(e => e.RetailerRawText).HasMaxLength(300);
            entity.Property(e => e.Title).HasMaxLength(300).IsRequired();
            entity.Property(e => e.Description).HasMaxLength(8000);
            entity.Property(e => e.TimeZone).HasMaxLength(100);
            entity.Property(e => e.DiscountDescription).HasMaxLength(500);
            entity.Property(e => e.Currency).HasMaxLength(3);
            entity.Property(e => e.Category).HasMaxLength(50);
            entity.Property(e => e.GeographicScopeJson).HasMaxLength(2000);
            entity.Property(e => e.SourceUrl).HasMaxLength(1000);
            entity.Property(e => e.EvidenceJson).HasMaxLength(4000);
            entity.Property(e => e.ExtractedFieldsJson).HasMaxLength(4000);
            entity.Property(e => e.ValidationWarningsJson).HasMaxLength(4000);
            entity.Property(e => e.DuplicateMatchesJson).HasMaxLength(4000);

            entity.HasOne(e => e.IngestionRecord)
                .WithMany(i => i.ExtractionResults)
                .HasForeignKey(e => e.IngestionRecordId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.FlashSale)
                .WithMany()
                .HasForeignKey(e => e.FlashSaleId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(e => e.IngestionRecordId);
            entity.HasIndex(e => e.ReviewStatus);
            entity.HasIndex(e => e.ClassificationCategory);
        });

        builder.Entity<ProcessingJob>(entity =>
        {
            entity.HasKey(j => j.Id);
            entity.Property(j => j.Status).HasConversion<string>().HasMaxLength(24);
            entity.Property(j => j.ErrorSummary).HasMaxLength(4000);
            entity.Property(j => j.CorrelationId).HasMaxLength(128).IsRequired();
            entity.HasOne(j => j.IngestionRecord)
                .WithMany(i => i.ProcessingJobs)
                .HasForeignKey(j => j.IngestionRecordId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(j => j.Status);
            entity.HasIndex(j => j.IngestionRecordId);
        });

        builder.Entity<FlashSaleSource>(entity =>
        {
            entity.HasKey(x => new { x.FlashSaleId, x.IngestionRecordId });
            entity.Property(x => x.LinkedBy).HasMaxLength(256);

            entity.HasOne(x => x.FlashSale)
                .WithMany(s => s.Sources)
                .HasForeignKey(x => x.FlashSaleId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.IngestionRecord)
                .WithMany(i => i.FlashSaleSources)
                .HasForeignKey(x => x.IngestionRecordId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureAuditLog(ModelBuilder builder)
    {
        builder.Entity<AuditLog>(entity =>
        {
            entity.HasKey(a => a.Id);
            entity.Property(a => a.ActorUserId).HasMaxLength(128);
            entity.Property(a => a.ActorEmail).HasMaxLength(256);
            entity.Property(a => a.Action).HasMaxLength(100).IsRequired();
            entity.Property(a => a.EntityType).HasMaxLength(100).IsRequired();
            entity.Property(a => a.EntityId).HasMaxLength(128);
            entity.Property(a => a.DetailsJson).HasMaxLength(4000);
            entity.Property(a => a.CorrelationId).HasMaxLength(128);

            entity.HasIndex(a => a.OccurredAtUtc);
            entity.HasIndex(a => new { a.EntityType, a.EntityId });
        });
    }
}
