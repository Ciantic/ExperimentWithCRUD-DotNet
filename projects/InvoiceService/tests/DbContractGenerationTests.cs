using Common;
using InvoiceService.Models;
using InvoiceService.Primitives;
using System.ComponentModel.DataAnnotations;
using System.Reflection;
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

    [Fact]
    public void InvoiceInsertCopiesEntityValidationAttributes()
    {
        var attribute = typeof(InvoiceInsert)
            .GetProperty(nameof(InvoiceInsert.Number))!
            .GetCustomAttribute<RegularExpressionAttribute>();

        Assert.NotNull(attribute);
        Assert.Equal("^[A-Za-z0-9]+$", attribute.Pattern);
        Assert.Equal(
            "Invoice number must be alphanumeric without spaces.",
            attribute.ErrorMessage);
    }

    [Fact]
    public void InvoicePatchValidatesOnlySuppliedValues()
    {
        var invalidResults = Validate(CreateInvoicePatch("ABC 123"));
        Assert.Contains(
            invalidResults,
            result => result.MemberNames.Contains(nameof(InvoicePatch.Number)));

        Assert.Empty(Validate(CreateInvoicePatch("ABC123")));

        var absent = new InvoicePatch
        {
            Id = InvoiceId.New(),
            TenantId = TenantId.New(),
            Version = 1,
        };
        Assert.Empty(Validate(absent));
    }

    [Fact]
    public void CustomerContractsUseTheEmailAddressPrimitive()
    {
        var insertEmail = typeof(CustomerInsert).GetProperty(nameof(CustomerInsert.Email))!;
        Assert.Equal(typeof(EmailAddress), insertEmail.PropertyType);

        var patchEmail = typeof(CustomerPatch).GetProperty(nameof(CustomerPatch.Email))!;
        Assert.Equal(typeof(Present<EmailAddress>), patchEmail.PropertyType);

        Assert.Empty(Validate(CreateCustomerPatch("billing@customer.test")));
        Assert.Contains(
            Validate(CreateCustomerPatch("not-an-email")),
            result => result.MemberNames.Contains(nameof(CustomerPatch.Email)));

        object invalidEmail = EmailAddress.From("not-an-email");
        var emailResults = new List<ValidationResult>();
        Validator.TryValidateObject(
            invalidEmail,
            new ValidationContext(invalidEmail),
            emailResults,
            validateAllProperties: true);
        Assert.NotEmpty(emailResults);
    }

    private static InvoicePatch CreateInvoicePatch(string number) => new()
    {
        Id = InvoiceId.New(),
        TenantId = TenantId.New(),
        Version = 1,
        Number = new Set<string?>(number),
    };

    private static CustomerPatch CreateCustomerPatch(string email) => new()
    {
        Id = CustomerId.New(),
        TenantId = TenantId.New(),
        Version = 1,
        Email = new Set<EmailAddress>(EmailAddress.From(email)),
    };

    private static List<ValidationResult> Validate<T>(T patch)
        where T : IValidatableObject
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(
            patch,
            new ValidationContext(patch),
            results,
            validateAllProperties: true);
        return results;
    }
}
