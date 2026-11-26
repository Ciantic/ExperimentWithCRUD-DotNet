using Common.Serialization;
using InvoiceService;
using InvoiceService.Controllers;
using InvoiceService.Persistence;
using Microsoft.EntityFrameworkCore;
using MockData;
using Npgsql;
using PgTestServer;
using System.Text.Json;
using UserService;

namespace TestBackend;

public static class Program
{
    public static async Task Main(string[] args)
    {
        if (args.Contains("--mock-json", StringComparer.OrdinalIgnoreCase))
        {
            await Console.Out.WriteLineAsync(SerializeMockData());
            return;
        }

        var builder = WebApplication.CreateBuilder(args);

        // --test-db runs against a disposable PostgreSQL container instead of the
        // configured database. The schema is created from both contexts, then
        // mock data is inserted.
        var useTestDatabase = args.Contains("--test-db", StringComparer.OrdinalIgnoreCase);
        var showSchema = args.Contains("--show-schema", StringComparer.OrdinalIgnoreCase);

        NpgsqlDataSource? testDatabase = null;
        if (useTestDatabase && !showSchema)
        {
            var server = await PgtestServer.StartAsync();
            testDatabase = await server.DatabaseAsync();
        }

        var connectionString = builder.Configuration.GetConnectionString("Postgres")
            ?? "Host=localhost;Port=5432;Database=exampleinvoicing;Username=postgres;Password=postgres";

        builder.Services.AddDbContext<InvoiceDbContext>(options =>
            Configure(options, testDatabase, connectionString));

        builder.Services.AddDbContext<UserDbContext>(options =>
            Configure(options, testDatabase, connectionString));

        // Enables built-in Minimal API validation (DataAnnotations + IValidatableObject).
        builder.Services.AddValidation();

        builder.Services
            .AddControllers()
            .AddApplicationPart(typeof(InvoicePatchController).Assembly)
            .AddJsonOptions(options =>
            {
                options.JsonSerializerOptions.TypeInfoResolver = CommonJsonOptions.Default.TypeInfoResolver;
            });

        var app = builder.Build();

        if (showSchema)
        {
            await Console.Out.WriteLineAsync(
                string.Join(
                    Environment.NewLine,
                    GenerateSchemaScripts(app.Services).Append(InvoiceTriggers.CreateSql)));
            return;
        }

        if (useTestDatabase)
        {
            await EnsureSchemaAsync(app.Services);
            await SeedMockDataAsync(app.Services);
            Log.MockDataSeeded(app.Logger);
        }

        Log.UsingDatabase(
            app.Logger,
            useTestDatabase ? "a disposable PgTestServer database" : "the configured PostgreSQL database");

        app.MapGet("/", () => "Hello World!");
        app.MapControllers();

        await app.RunAsync();

        if (testDatabase is not null)
        {
            await testDatabase.DisposeAsync();
        }
    }

    private static void Configure(
        DbContextOptionsBuilder options,
        NpgsqlDataSource? dataSource,
        string connectionString)
    {
        if (dataSource is not null)
        {
            options.UseNpgsql(dataSource, npgsql => npgsql.SetPostgresVersion(18, 0));
            return;
        }

        options.UseNpgsql(connectionString, npgsql => npgsql.SetPostgresVersion(18, 0));
    }

    private static async Task EnsureSchemaAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var invoiceDb = scope.ServiceProvider.GetRequiredService<InvoiceDbContext>();

        foreach (var script in GenerateSchemaScripts(scope.ServiceProvider))
        {
            await invoiceDb.Database.ExecuteSqlRawAsync(script);
        }

        // EF does not model triggers, so install the amount/total triggers after
        // the tables exist.
        await invoiceDb.Database.ExecuteSqlRawAsync(InvoiceTriggers.CreateSql);
    }

    private static async Task SeedMockDataAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        await MockDataSeeder.SeedAsync(
            scope.ServiceProvider.GetRequiredService<UserDbContext>(),
            scope.ServiceProvider.GetRequiredService<InvoiceDbContext>());
    }

    private static string SerializeMockData()
    {
        var data = MockDataFactory.Create();
        var jsonData = new
        {
            data.Tenants,
            Users = data.Users.Select(user => new
            {
                user.Id,
                user.UserName,
                user.Email,
                user.EmailConfirmed,
                user.DisplayName,
            }),
            data.Memberships,
            data.Sellers,
            data.Customers,
            data.Invoices,
        };
        return JsonSerializer.Serialize(jsonData, CommonJsonOptions.Default);
    }

    private static string[] GenerateSchemaScripts(IServiceProvider services)
    {
        // EnsureCreated is database-wide: once the first context creates its tables,
        // the second sees tables and creates nothing. Generate the same DDL from both
        // models instead and apply it idempotently; both map the shared tenant table.
        var contexts = new DbContext[]
        {
            services.GetRequiredService<UserDbContext>(),
            services.GetRequiredService<InvoiceDbContext>(),
        };

        return contexts
            .Select(context => MakeIdempotent(context.Database.GenerateCreateScript()))
            .ToArray();
    }

    private static string MakeIdempotent(string script) =>
        script
            .Replace("CREATE TABLE ", "CREATE TABLE IF NOT EXISTS ", StringComparison.Ordinal)
            .Replace("CREATE UNIQUE INDEX ", "CREATE UNIQUE INDEX IF NOT EXISTS ", StringComparison.Ordinal)
            .Replace("CREATE INDEX ", "CREATE INDEX IF NOT EXISTS ", StringComparison.Ordinal);
}

internal static partial class Log
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Using {Database}")]
    public static partial void UsingDatabase(ILogger logger, string database);

    [LoggerMessage(Level = LogLevel.Information, Message = "Seeded mock data")]
    public static partial void MockDataSeeded(ILogger logger);
}
