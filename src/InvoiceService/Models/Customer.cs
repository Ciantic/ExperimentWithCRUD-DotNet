using Common.Attributes;
using Common.Serialization;
using InvoiceService.Primitives;
using Microsoft.EntityFrameworkCore;
using UserService.Models;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace InvoiceService.Models;

/// <summary>Customer master data. Maps to the <c>customer</c> table.</summary>
[Index(nameof(TenantId), nameof(Id), IsUnique = true)]
[DbPatchable]
[DbInsertable]
public sealed record Customer
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public required CustomerId Id { get; init; }

    [DbTenant]
    public required TenantId TenantId { get; init; }

    [Required]
    public required string Name { get; init; }

    [Required]
    public required EmailAddress Email { get; init; }

    [Required]
    public required string Address { get; init; }

    [Required]
    public required string BusinessId { get; init; }

    public string? EInvoiceAddress { get; init; }

    public string? EInvoiceOperator { get; init; }

    public LanguageCode? Language { get; init; }

    [DbCreatedAt]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public required DateTimeOffset CreatedAt { get; init; }

    [DbUpdatedAt]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public required DateTimeOffset UpdatedAt { get; init; }

    [DbVersion]
    public long Version { get; init; }
}

/// <summary>Strongly typed customer identifier.</summary>
[JsonConverter(typeof(GuidIdJsonConverter<CustomerId>))]
public readonly record struct CustomerId(Guid Value) : IGuidId<CustomerId>
{
    public static CustomerId New() => new(Guid.CreateVersion7());

    public static CustomerId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}
