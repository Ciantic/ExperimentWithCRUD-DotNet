using Common.Errors;
using Common.Persistence;
using Common.Serialization;
using Common.TypeScript;
using InvoiceService;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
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
        // configured database. The schema is created from the app model, then
        // mock data is inserted.
        var useTestDatabase = args.Contains("--test-db", StringComparer.OrdinalIgnoreCase);
        var showSchema = args.Contains("--show-schema", StringComparer.OrdinalIgnoreCase);
        var emitTsIndex = Array.FindIndex(args, a => string.Equals(a, "--emit-ts", StringComparison.OrdinalIgnoreCase));
        var emitTs = emitTsIndex >= 0;

        NpgsqlDataSource? testDatabase = null;
        if (useTestDatabase && !showSchema && !emitTs)
        {
            var server = await PgtestServer.StartAsync();
            testDatabase = await server.DatabaseAsync();
        }

        var connectionString = builder.Configuration.GetConnectionString("Postgres")
            ?? "Host=localhost;Port=5432;Database=exampleinvoicing;Username=postgres;Password=postgres";

        // Collects the SQL that EF Core cannot model; AddInvoiceService and other
        // services contribute their scripts to it.
        builder.Services.AddSchemaCreation();

        builder.Services.AddDbContext<AppDbContext>(options =>
            Configure(options, testDatabase, connectionString));

        builder.Services.AddInvoiceService<AppDbContext>();
        builder.Services.AddBatchTransactions<AppDbContext>();

        // AppDbContext covers both models; expose it under the contracts consumers ask for.
        builder.Services.AddScoped<UserDbContext>(sp => sp.GetRequiredService<AppDbContext>());

        // Identity services make the seeded users and their permission claims
        // available to the development authentication handler. The host still
        // chooses which permission claims a user receives.
        builder.Services.AddUserService<AppDbContext>();
        builder.Services.AddDevelopmentUserAuthentication();

        // Generated endpoints declare {entity}:patch and {entity}:insert policies.
        builder.Services.AddPermissionAuthorization();

        // Installed explicitly at the host boundary as well: the service modules register the
        // same policy, but the host should not depend on a module being enabled for it.
        builder.Services.AddCommonJson();

        // Controller registration belongs to the host; service modules only contribute their
        // application parts.
        builder.Services.AddControllers();

        // Enables built-in Minimal API validation (DataAnnotations + IValidatableObject).
        builder.Services.AddValidation();
        builder.Services.AddApiExceptions();

        var app = builder.Build();

        if (showSchema)
        {
            using var scope = app.Services.CreateScope();
            var appDb = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var schema = scope.ServiceProvider.GetRequiredService<SchemaCreationService>();

            await Console.Out.WriteLineAsync(schema.GenerateCreateScript(appDb.Database));
            return;
        }

        if (emitTs)
        {
            var apiDescriptions = app.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>();
            var jsonOptions = app.Services.GetService<IOptions<JsonOptions>>()?.Value.JsonSerializerOptions
                ?? CommonJsonOptions.Default;

            var emitter = new TypeScriptEmitter(jsonOptions);
            var typesOutput = emitter.Emit(apiDescriptions);
            var operationsOutput = emitter.EmitOperations(apiDescriptions);

            var targetArg = emitTsIndex + 1 < args.Length && !args[emitTsIndex + 1].StartsWith('-')
                ? args[emitTsIndex + 1]
                : null;

            if (targetArg is not null)
            {
                var fullTarget = Path.GetFullPath(targetArg);
                var directory = fullTarget.EndsWith(".ts", StringComparison.OrdinalIgnoreCase)
                    ? Path.GetDirectoryName(fullTarget)!
                    : fullTarget;

                Directory.CreateDirectory(directory);

                var typesPath = fullTarget.EndsWith(".ts", StringComparison.OrdinalIgnoreCase)
                    ? fullTarget
                    : Path.Combine(directory, "types.ts");
                var operationsPath = Path.Combine(directory, "operations.ts");

                await File.WriteAllTextAsync(typesPath, typesOutput);
                await File.WriteAllTextAsync(operationsPath, operationsOutput);
            }
            else
            {
                await Console.Out.WriteAsync(typesOutput);
                await Console.Out.WriteLineAsync();
                await Console.Out.WriteAsync(operationsOutput);
            }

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

        app.UseAuthentication();
        app.UseBatching();
        app.UseExceptionHandler();
        app.UseRouting();
        app.UseAuthorization();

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
        var appDb = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var schema = scope.ServiceProvider.GetRequiredService<SchemaCreationService>();

        // AppDbContext maps every table, so EnsureCreated covers the whole database.
        // SchemaCreationService then installs the trigger SQL the model cannot express.
        await schema.EnsureCreatedAsync(appDb.Database);
    }

    private static async Task SeedMockDataAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        await MockDataSeeder.SeedAsync(
            scope.ServiceProvider.GetRequiredService<UserDbContext>(),
            scope.ServiceProvider.GetRequiredService<IInvoiceDbContext>());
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

}

internal static partial class Log
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Using {Database}")]
    public static partial void UsingDatabase(ILogger logger, string database);

    [LoggerMessage(Level = LogLevel.Information, Message = "Seeded mock data")]
    public static partial void MockDataSeeded(ILogger logger);
}
