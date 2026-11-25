using InvoiceService.Primitives;
using Microsoft.EntityFrameworkCore;
using UserService.Models;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace InvoiceService.Models;

/// <summary>Seller (issuer) master data. Maps to the <c>seller</c> table.</summary>
[Index(nameof(TenantId), nameof(Id), IsUnique = true)]
public sealed record Seller
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public required SellerId Id { get; init; }

    public required TenantId TenantId { get; init; }

    [Required]
    public required string Name { get; init; }

    [Required]
    public required string BusinessId { get; init; }

    public string? EInvoiceAddress { get; init; }

    public string? EInvoiceOperator { get; init; }

    public LanguageCode? Language { get; init; }

    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public required DateTimeOffset CreatedAt { get; init; }

    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public required DateTimeOffset UpdatedAt { get; init; }

    public long Version { get; init; }
}

/// <summary>Strongly typed seller identifier.</summary>
public readonly record struct SellerId(Guid Value)
{
    public static SellerId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}
