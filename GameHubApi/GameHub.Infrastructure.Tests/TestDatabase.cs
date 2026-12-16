using GameHub.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace GameHub.Infrastructure.Tests;

/// <summary>
/// Real-database test harness: one throwaway database per test, created by
/// running this provider's migrations (exactly what startup does). Point the
/// environment variables at any SQL Server / Postgres instance:
///
///   GAMEHUB_TEST_SQLSERVER = "Server=(localdb)\MSSQLLocalDB;Database=master;Trusted_Connection=True;"
///   GAMEHUB_TEST_POSTGRES  = "Host=localhost;Port=5432;Database=postgres;Username=postgres;Password=postgres"
///
/// The database name in that string is ignored; a unique one is generated.
/// When a variable is missing the affected tests report as skipped, not failed.
/// </summary>
public sealed class TestDatabase : IAsyncDisposable
{
    private const string SqlServerVariable = "GAMEHUB_TEST_SQLSERVER";
    private const string PostgresVariable = "GAMEHUB_TEST_POSTGRES";

    public DatabaseProvider Provider { get; }
    public AppDbContext Context { get; }

    private TestDatabase(DatabaseProvider provider, AppDbContext context)
    {
        Provider = provider;
        Context = context;
    }

    public static async Task<TestDatabase> CreateAsync(DatabaseProvider provider)
    {
        var variable = provider == DatabaseProvider.Postgres ? PostgresVariable : SqlServerVariable;
        var baseConnectionString = Environment.GetEnvironmentVariable(variable);

        Skip.If(string.IsNullOrWhiteSpace(baseConnectionString),
            $"Set {variable} to run the {provider} integration tests.");

        // lowercase keeps Postgres happy; guid suffix keeps parallel runs apart
        var databaseName = ("gamehub_test_" + Guid.NewGuid().ToString("N"))[..24];
        var connectionString = provider == DatabaseProvider.Postgres
            ? new NpgsqlConnectionStringBuilder(baseConnectionString) { Database = databaseName }.ConnectionString
            : new SqlConnectionStringBuilder(baseConnectionString) { InitialCatalog = databaseName }.ConnectionString;

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseGameHubProvider(provider, connectionString)
            .Options;

        var context = new AppDbContext(options);
        try
        {
            // creates the database if needed, then applies only this provider's
            // migration history (MigrationsAssembly is provider-specific)
            await context.Database.MigrateAsync();
        }
        catch
        {
            await context.DisposeAsync();
            throw;
        }

        return new TestDatabase(provider, context);
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await Context.Database.EnsureDeletedAsync();
        }
        finally
        {
            await Context.DisposeAsync();
        }
    }
}
