using Common.Serialization;
using InvoiceService.Primitives;
using Microsoft.EntityFrameworkCore;
using UserService.Models;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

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
[JsonConverter(typeof(GuidIdJsonConverter<SellerId>))]
public readonly record struct SellerId(Guid Value) : IGuidId<SellerId>
{
    public static SellerId New() => new(Guid.CreateVersion7());

    public static SellerId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}
