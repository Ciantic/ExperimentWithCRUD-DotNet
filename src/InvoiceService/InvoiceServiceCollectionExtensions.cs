using Common.Serialization;
using InvoiceService;
using InvoiceService.Persistence;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the generated API controllers that ship with the invoicing
/// service. The host application owns the <c>DbContext</c> and maps the
/// invoicing model through <see cref="IInvoiceDbContext"/>.
/// </summary>
public static class InvoiceServiceCollectionExtensions
{
    /// <summary>
    /// Adds the invoicing services, generated controllers, and the trigger SQL
    /// that EF Core cannot model.
    /// </summary>
    public static IServiceCollection AddInvoiceService(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Runs through SchemaCreationService after EnsureCreated creates the tables.
        services.AddSchemaCreation().AddScript(InvoiceTriggers.CreateSql);

        services
            .AddControllers()
            .AddApplicationPart(typeof(IInvoiceDbContext).Assembly)
            .AddJsonOptions(options =>
                options.JsonSerializerOptions.TypeInfoResolver = CommonJsonOptions.Default.TypeInfoResolver);

        return services;
    }
}
