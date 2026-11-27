using Common.Serialization;
using InvoiceService;
using InvoiceService.Persistence;

using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.EntityFrameworkCore;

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
    public static IServiceCollection AddInvoiceService<T>(this IServiceCollection services) where T : DbContext, IInvoiceDbContext 
    {
        ArgumentNullException.ThrowIfNull(services);

        // Runs through SchemaCreationService after EnsureCreated creates the tables.
        services.AddSchemaCreation().AddScript(InvoiceTriggers.CreateSql);
        services.AddScoped<IInvoiceDbContext>(sp => sp.GetRequiredService<T>());

        // The generated Insert/Patch contracts rely on the shared serializer policy.
        services.AddCommonJson();

        // The host owns AddControllers(); the module only contributes its assembly so the
        // generated controllers are discovered when the host maps controllers.
        services
            .AddMvcCore()
            .ConfigureApplicationPartManager(parts =>
                parts.ApplicationParts.Add(new AssemblyPart(typeof(IInvoiceDbContext).Assembly)));

        return services;
    }
}
