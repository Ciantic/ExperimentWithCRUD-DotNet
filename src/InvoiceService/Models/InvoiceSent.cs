using Common.Attributes;
using Common.Serialization;
using InvoiceService.Errors;
using InvoiceService.Primitives;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;
using UserService.Models;

namespace InvoiceService.Models;

/// <summary>Immutable snapshot of a sent invoice. Maps to the <c>InvoiceSents</c> table.</summary>
[Index(nameof(TenantId), nameof(Id), IsUnique = true)]
[Index(nameof(Number), IsUnique = true)]
[DbQueryable]
[QueryableEndpoint(typeof(IInvoiceDbContext), "api/invoices-sent")]
public sealed record InvoiceSent : IValidatableObject
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    [DbQueryOps(Op.Eq, Op.Any)]
    public required InvoiceSentId Id { get; init; }

    [DbTenant]
    [DbQueryOps(Op.Eq)]
    public required TenantId TenantId { get; init; }

    [DbQueryOps(Op.Eq, Op.Any)]
    public required InvoiceId InvoiceId { get; init; }

    [DbQueryOps(Op.Gt, Op.Gte, Op.Lt, Op.Lte)]
    public required DateTimeOffset SentAt { get; init; }

    [Required(ErrorMessage = "Invoice number is required.")]
    [DbQueryOps(Op.Eq, Op.Any, Op.StartsWith, Op.ILike)]
    public required string Number { get; init; }

    [DbQueryOps(Op.Eq, Op.Neq, Op.Any, Op.IsNull)]
    public CustomerId? CustomerId { get; init; }

    [Required(ErrorMessage = "Customer name is required.")]
    public required string CustomerName { get; init; }

    public required EmailAddress CustomerEmail { get; init; }

    [Required(ErrorMessage = "Customer address is required.")]
    public required string CustomerAddress { get; init; }

    [Required(ErrorMessage = "Customer business ID is required.")]
    public required string CustomerBusinessId { get; init; }

    public string? CustomerEInvoiceAddress { get; init; }

    public string? CustomerEInvoiceOperator { get; init; }

    [DbQueryOps(Op.Eq, Op.Any, Op.IsNull)]
    public SellerId? SellerId { get; init; }

    [Required(ErrorMessage = "Seller name is required.")]
    public required string SellerName { get; init; }

    [Required(ErrorMessage = "Seller business ID is required.")]
    public required string SellerBusinessId { get; init; }

    public string? SellerEInvoiceAddress { get; init; }

    public string? SellerEInvoiceOperator { get; init; }

    public required LanguageCode Language { get; init; }

    [DbQueryOps(Op.Eq, Op.Gt, Op.Gte, Op.Lt, Op.Lte)]
    public required DateTimeOffset IssueDate { get; init; }

    [DbQueryOps(Op.Eq, Op.Gt, Op.Gte, Op.Lt, Op.Lte)]
    public required DateTimeOffset DueDate { get; init; }

    public required string Notes { get; init; }

    public required Money NetAmount { get; init; }

    public required Money TaxAmount { get; init; }

    [DbQueryOps(Op.Eq, Op.Gt, Op.Gte, Op.Lt, Op.Lte)]
    public required Money TotalAmount { get; init; }

    public Tenant? Tenant { get; init; }

    public Invoice? Invoice { get; init; }

    [DbInclude]
    [MinLength(1, ErrorMessage = "Invoice must have at least one row.")]
    public List<InvoiceRowSent> Rows { get; init; } = [];

    /// <summary>Creates a sent invoice snapshot from a draft <see cref="Invoice"/>.</summary>
    public static InvoiceSent From(Invoice invoice)
    {
        ArgumentNullException.ThrowIfNull(invoice);

        var customer = invoice.Customer ?? throw new InvoiceIncompleteException("Invoice customer is required.");
        var seller = invoice.Seller ?? throw new InvoiceIncompleteException("Invoice seller is required.");
        var issueDate = invoice.IssueDate ?? throw new InvoiceIncompleteException("Invoice issue date is required.");
        var dueDate = invoice.DueDate ?? throw new InvoiceIncompleteException("Invoice due date is required.");

        var sentId = InvoiceSentId.New();
        return new InvoiceSent
        {
            Id = sentId,
            TenantId = invoice.TenantId,
            InvoiceId = invoice.Id,
            SentAt = DateTimeOffset.UtcNow,
            Number = invoice.Number ?? throw new InvoiceIncompleteException("Invoice number is required."),
            CustomerId = invoice.CustomerId,
            CustomerName = customer.Name,
            CustomerEmail = customer.Email,
            CustomerAddress = customer.Address,
            CustomerBusinessId = customer.BusinessId,
            CustomerEInvoiceAddress = customer.EInvoiceAddress,
            CustomerEInvoiceOperator = customer.EInvoiceOperator,
            SellerId = invoice.SellerId,
            SellerName = seller.Name,
            SellerBusinessId = seller.BusinessId,
            SellerEInvoiceAddress = seller.EInvoiceAddress,
            SellerEInvoiceOperator = seller.EInvoiceOperator,
            Language = invoice.Language ?? throw new InvoiceIncompleteException("Invoice language is required."),
            IssueDate = new DateTimeOffset(issueDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
            DueDate = new DateTimeOffset(dueDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
            Notes = invoice.Notes ?? string.Empty,
            NetAmount = invoice.NetAmount,
            TaxAmount = invoice.TaxAmount,
            TotalAmount = invoice.TotalAmount,
            Rows = [.. invoice.Rows.Select(row => InvoiceRowSent.From(row, sentId))],
        };
    }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (string.IsNullOrWhiteSpace(Language.Value))
        {
            yield return new ValidationResult("Invoice language is required.", [nameof(Language)]);
        }

        if (IssueDate == default)
        {
            yield return new ValidationResult("Invoice issue date is required.", [nameof(IssueDate)]);
        }

        if (DueDate == default)
        {
            yield return new ValidationResult("Invoice due date is required.", [nameof(DueDate)]);
        }

        foreach (var result in CustomerEmail.Validate(new ValidationContext(CustomerEmail)))
        {
            yield return result;
        }

        foreach (var row in Rows)
        {
            var rowResults = new List<ValidationResult>();
            if (!Validator.TryValidateObject(row, new ValidationContext(row), rowResults, validateAllProperties: true))
            {
                foreach (var result in rowResults)
                {
                    yield return result;
                }
            }
        }
    }
}

/// <summary>Strongly typed sent invoice identifier.</summary>
[JsonConverter(typeof(GuidIdJsonConverter<InvoiceSentId>))]
public readonly record struct InvoiceSentId(Guid Value) : IGuidId<InvoiceSentId>
{
    public static InvoiceSentId New() => new(Guid.CreateVersion7());

    public static InvoiceSentId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}

internal sealed class InvoiceSentIdConverter : ValueConverter<InvoiceSentId, Guid>
{
    public InvoiceSentIdConverter() : base(value => value.Value, value => new InvoiceSentId(value))
    {
    }
}

internal sealed class InvoiceSentConfiguration : IEntityTypeConfiguration<InvoiceSent>
{
    public void Configure(EntityTypeBuilder<InvoiceSent> builder)
    {
        builder.ToTable("InvoiceSents");

        builder.Property(x => x.Id).HasDefaultValueSql("uuidv7()");

        builder.HasOne(x => x.Tenant)
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne(x => x.Invoice)
            .WithMany()
            .HasForeignKey(x => new { x.TenantId, x.InvoiceId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasMany(x => x.Rows)
            .WithOne()
            .HasForeignKey(x => new { x.TenantId, x.InvoiceSentId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}
