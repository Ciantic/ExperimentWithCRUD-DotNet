using Common;
using InvoiceService.Models;
using UserService.Models;

namespace InvoiceService.Tests;

public sealed class DbContractGenerationTests
{
    [Fact]
    public void InvoicePatchContainsTargetAndPresentFields()
    {
        Assert.Equal(typeof(InvoiceId), typeof(InvoicePatch).GetProperty(nameof(InvoicePatch.Id))!.PropertyType);
        Assert.Equal(typeof(TenantId), typeof(InvoicePatch).GetProperty(nameof(InvoicePatch.TenantId))!.PropertyType);
        Assert.Equal(typeof(long), typeof(InvoicePatch).GetProperty(nameof(InvoicePatch.Version))!.PropertyType);
        Assert.Equal(typeof(Present<string?>), typeof(InvoicePatch).GetProperty(nameof(InvoicePatch.Notes))!.PropertyType);
        Assert.Null(typeof(InvoicePatch).GetProperty(nameof(Invoice.CreatedAt)));
        Assert.Null(typeof(InvoicePatch).GetProperty(nameof(Invoice.UpdatedAt)));
        Assert.Null(typeof(InvoicePatch).GetProperty(nameof(Invoice.NetAmount)));
    }

    [Fact]
    public void InvoiceInsertOmitsManagedFieldsAndMakesGeneratedKeyOptional()
    {
        Assert.Equal(typeof(InvoiceId?), typeof(InvoiceInsert).GetProperty(nameof(InvoiceInsert.Id))!.PropertyType);
        Assert.Equal(
            typeof(DateTimeOffset?),
            typeof(InvoiceInsert).GetProperty(nameof(InvoiceInsert.CreatedAt))!.PropertyType);
        Assert.Null(typeof(InvoiceInsert).GetProperty(nameof(Invoice.Version)));
        Assert.Null(typeof(InvoiceInsert).GetProperty(nameof(Invoice.NetAmount)));
    }

    [Fact]
    public void InvoiceRowPatchKeepsTenantAndVersionInTheTarget()
    {
        Assert.Equal(
            typeof(Present<InvoiceId>),
            typeof(InvoiceRowPatch).GetProperty(nameof(InvoiceRowPatch.InvoiceId))!.PropertyType);
        Assert.Equal(typeof(TenantId), typeof(InvoiceRowPatch).GetProperty(nameof(InvoiceRowPatch.TenantId))!.PropertyType);
        Assert.Equal(typeof(long), typeof(InvoiceRowPatch).GetProperty(nameof(InvoiceRowPatch.Version))!.PropertyType);
    }
}
