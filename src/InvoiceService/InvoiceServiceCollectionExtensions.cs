using Common.Serialization;
using InvoiceService;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the generated API controllers that ship with the invoicing
/// service. The host application owns the <c>DbContext</c> and maps the
/// invoicing model through <see cref="InvoiceModelExtensions"/>.
/// </summary>
public static class InvoiceServiceCollectionExtensions
{
    /// <summary>Adds the invoicing services and generated controllers.</summary>
    public static IServiceCollection AddInvoiceService(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services
            .AddControllers()
            .AddApplicationPart(typeof(InvoiceModelExtensions).Assembly)
            .AddJsonOptions(options =>
                options.JsonSerializerOptions.TypeInfoResolver = CommonJsonOptions.Default.TypeInfoResolver);

        return services;
    }
}
