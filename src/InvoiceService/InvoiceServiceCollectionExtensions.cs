using Common.Serialization;
using InvoiceService;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the invoicing <see cref="InvoiceDbContext"/> and the generated API
/// controllers that ship with this assembly.
/// </summary>
public static class InvoiceServiceCollectionExtensions
{
    /// <summary>Adds invoicing services configured through <paramref name="configureDbContext"/>.</summary>
    public static IServiceCollection AddInvoiceService(
        this IServiceCollection services,
        Action<DbContextOptionsBuilder> configureDbContext)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configureDbContext);

        services.AddDbContext<InvoiceDbContext>(configureDbContext);

        services
            .AddControllers()
            .AddApplicationPart(typeof(InvoiceDbContext).Assembly)
            .AddJsonOptions(options =>
                options.JsonSerializerOptions.TypeInfoResolver = CommonJsonOptions.Default.TypeInfoResolver);

        return services;
    }

    /// <summary>Adds invoicing services backed by an existing PostgreSQL data source.</summary>
    public static IServiceCollection AddInvoiceService(
        this IServiceCollection services,
        NpgsqlDataSource dataSource)
    {
        ArgumentNullException.ThrowIfNull(dataSource);

        return services.AddInvoiceService(options =>
            options.UseNpgsql(dataSource, npgsql => npgsql.SetPostgresVersion(18, 0)));
    }

    /// <summary>Adds invoicing services backed by a PostgreSQL connection string.</summary>
    public static IServiceCollection AddInvoiceService(
        this IServiceCollection services,
        string connectionString)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionString);

        return services.AddInvoiceService(options =>
            options.UseNpgsql(connectionString, npgsql => npgsql.SetPostgresVersion(18, 0)));
    }
}
