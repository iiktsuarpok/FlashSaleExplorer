using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FlashSaleExplorer.Infrastructure.Persistence;

public sealed class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var dbPath = ResolveDefaultDatabasePath(Directory.GetCurrentDirectory());
        var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>();
        optionsBuilder.UseSqlite($"Data Source={dbPath}");
        return new AppDbContext(optionsBuilder.Options);
    }

    public static string ResolveDefaultDatabasePath(string startDirectory)
    {
        var dir = new DirectoryInfo(startDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "FlashSaleExplorer.slnx")))
            {
                var dataDir = Path.Combine(dir.FullName, "data");
                Directory.CreateDirectory(dataDir);
                return Path.Combine(dataDir, "flashsaleexplorer.db");
            }

            dir = dir.Parent;
        }

        var fallbackDir = Path.Combine(startDirectory, "data");
        Directory.CreateDirectory(fallbackDir);
        return Path.Combine(fallbackDir, "flashsaleexplorer.db");
    }
}
