using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace GameHub.Infrastructure.Data;

public enum DatabaseProvider
{
    SqlServer,
    Postgres
}

/// <summary>
/// One place that answers "which database are we talking to". Both providers are
/// compiled in; the choice is configuration only (Database:Provider, connection
/// strings), so switching SqlServer -> Postgres needs no code change or rebuild.
/// </summary>
public static class DatabaseProviderConfiguration
{
    public const string PostgresMigrationsAssembly = "GameHub.Infrastructure.Migrations.Postgres";

    private const string ProviderKey = "Database:Provider";
    private const string SqlServerConnectionKey = "ConnectionStrings:DefaultConnection";
    private const string PostgresConnectionKey = "ConnectionStrings:PostgresConnection";

    public static DatabaseProvider Resolve(IConfiguration configuration)
    {
        var configured = configuration[ProviderKey] ?? configuration["DATABASE_PROVIDER"];
        if (string.IsNullOrWhiteSpace(configured))
            return DatabaseProvider.SqlServer; // existing deployments stay on SQL Server

        return configured.Trim().ToLowerInvariant() switch
        {
            "sqlserver" or "sql-server" or "mssql" or "sql_server" => DatabaseProvider.SqlServer,
            "postgres" or "postgresql" or "npgsql" or "pgsql" => DatabaseProvider.Postgres,
            _ => throw new InvalidOperationException(
                $"Unknown database provider '{configured}'. Use 'SqlServer' or 'Postgres' (Database:Provider).")
        };
    }

    public static string ResolveConnectionString(IConfiguration configuration, DatabaseProvider provider)
    {
        var connectionString = provider == DatabaseProvider.Postgres
            ? configuration[PostgresConnectionKey] ?? configuration[SqlServerConnectionKey]
            : configuration[SqlServerConnectionKey];

        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException(provider == DatabaseProvider.Postgres
                ? "Connection string 'PostgresConnection' is not configured."
                : "Connection string 'DefaultConnection' is not configured.");

        return connectionString;
    }

    public static DbContextOptionsBuilder<TContext> UseGameHubProvider<TContext>(
        this DbContextOptionsBuilder<TContext> options,
        DatabaseProvider provider,
        string connectionString)
        where TContext : DbContext
    {
        Configure(options, provider, connectionString);
        return options;
    }

    public static DbContextOptionsBuilder UseGameHubProvider(
        this DbContextOptionsBuilder options,
        DatabaseProvider provider,
        string connectionString)
    {
        Configure(options, provider, connectionString);
        return options;
    }

    private static void Configure(
        DbContextOptionsBuilder options,
        DatabaseProvider provider,
        string connectionString)
    {
        switch (provider)
        {
            case DatabaseProvider.Postgres:
                // DateTime columns stay "timestamp without time zone" (wall-clock UTC),
                // which is exactly what SQL Server datetime2 does. Without this the
                // provider maps DateTime to timestamptz and rejects Kind=Unspecified
                // parameters (e.g. admin date filters parsed from the query string).
                AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
                options.UseNpgsql(connectionString, npgsql =>
                {
                    npgsql.EnableRetryOnFailure(
                        maxRetryCount: 5,
                        maxRetryDelay: TimeSpan.FromSeconds(10),
                        errorCodesToAdd: null);
                    // Postgres history lives in its own assembly; SQL Server history
                    // stays in GameHub.Infrastructure (existing databases keep theirs).
                    npgsql.MigrationsAssembly(PostgresMigrationsAssembly);
                });
                break;

            case DatabaseProvider.SqlServer:
            default:
                options.UseSqlServer(connectionString, sql =>
                    sql.EnableRetryOnFailure(
                        maxRetryCount: 5,
                        maxRetryDelay: TimeSpan.FromSeconds(10),
                        errorNumbersToAdd: null));
                break;
        }
    }
}
