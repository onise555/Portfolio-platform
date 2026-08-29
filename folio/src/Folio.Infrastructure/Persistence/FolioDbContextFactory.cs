using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Folio.Infrastructure.Persistence;

/// <summary>
/// Lets `dotnet ef migrations add` build the model without starting the API. Only the provider
/// shape matters here, not the connection string — migrations are generated, not executed.
/// </summary>
public sealed class FolioDbContextFactory : IDesignTimeDbContextFactory<FolioDbContext>
{
    public FolioDbContext CreateDbContext(string[] args)
    {
        var provider = Environment.GetEnvironmentVariable("FOLIO_PROVIDER") ?? "Sqlite";
        var connection = Environment.GetEnvironmentVariable("FOLIO_CONNECTION") ?? "Data Source=folio-design.db";

        var options = new DbContextOptionsBuilder<FolioDbContext>();

        if (provider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
            options.UseSqlServer(connection, o => o.MigrationsAssembly(typeof(FolioDbContext).Assembly.FullName));
        else
            options.UseSqlite(connection, o => o.MigrationsAssembly(typeof(FolioDbContext).Assembly.FullName));

        return new FolioDbContext(options.Options);
    }
}
