using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Folio.Infrastructure.Persistence;

/// <summary>
/// The design-time context the EF tooling uses to scaffold migrations.
///
/// <para>Each provider names its own migrations assembly. A migration is provider-specific SQL,
/// not a description of the model: the set scaffolded against SQLite declares every column as
/// <c>TEXT</c>, which SQL Server accepts as a deprecated LOB type and then refuses to use as an
/// index key. One shared set therefore applied cleanly on SQLite and failed outright on SQL
/// Server, which is the provider that actually deploys.</para>
///
/// <para>Set <c>FOLIO_PROVIDER=SqlServer</c> before <c>dotnet ef migrations add</c> to scaffold
/// into the SQL Server set. Both sets have to be added for one model change - the guardrail
/// suite fails when they disagree.</para>
/// </summary>
public sealed class FolioDbContextFactory : IDesignTimeDbContextFactory<FolioDbContext>
{
    public const string SqliteMigrations = "Folio.Migrations.Sqlite";
    public const string SqlServerMigrations = "Folio.Migrations.SqlServer";

    public FolioDbContext CreateDbContext(string[] args)
    {
        var provider = Environment.GetEnvironmentVariable("FOLIO_PROVIDER") ?? "Sqlite";
        var connection = Environment.GetEnvironmentVariable("FOLIO_CONNECTION");

        var options = new DbContextOptionsBuilder<FolioDbContext>();

        if (provider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
            options.UseSqlServer(
                connection ?? @"Server=(localdb)\MSSQLLocalDB;Database=folio-design;Integrated Security=true;TrustServerCertificate=true",
                o => o.MigrationsAssembly(SqlServerMigrations));
        else
            options.UseSqlite(
                connection ?? "Data Source=folio-design.db",
                o => o.MigrationsAssembly(SqliteMigrations));

        return new FolioDbContext(options.Options);
    }
}
