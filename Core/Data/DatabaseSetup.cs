using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Models;

namespace Core.Data;

/// <summary>
/// Registra o <see cref="AppDbContext"/> no PostgreSQL, com a connection string <c>ConnectionStrings:DbConnection</c>:
/// <code>
/// "ConnectionStrings": {
///   "DbConnection": "Host=localhost;Port=5432;Database=pei;Username=...;Password=..."
/// }
/// </code>
/// </summary>
public static class DatabaseSetup
{
    /// <summary>Assembly com as migrations.</summary>
    public const string MigrationsAssembly = "Backend";

    public static void AddLabpointDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        var connection = configuration.GetConnectionString("DbConnection");
        if (string.IsNullOrWhiteSpace(connection))
            throw new InvalidOperationException("Configure ConnectionStrings:DbConnection para o PostgreSQL.");

        services.AddDbContext<AppDbContext>(options => ConfigurePostgreSql(options, connection));
    }

    public static DbContextOptionsBuilder ConfigurePostgreSql(DbContextOptionsBuilder options, string connection) =>
        options
            .UseNpgsql(connection, npgsql =>
            {
                npgsql.MapEnum<EShift>("shift_enum");
                npgsql.MapEnum<EReserveStatus>("reserve_status_enum");
                npgsql.MigrationsAssembly(MigrationsAssembly);
            })
            .UseLazyLoadingProxies();

    /// <summary>Violação de índice único (ex.: duas instâncias criando a mesma linha).</summary>
    public static bool IsUniqueViolation(this DbUpdateException exception) =>
        exception.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation };
}
