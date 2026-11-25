using System.ComponentModel.DataAnnotations;

namespace UserService.Models;

/// <summary>Tenant that owns users and, in turn, invoicing data.</summary>
public sealed record Tenant
{
    [Key]
    public required TenantId Id { get; init; }

    [Required]
    public required string Name { get; init; }
}

/// <summary>Strongly typed tenant identifier. Every aggregate is scoped by a tenant.</summary>
public readonly record struct TenantId(Guid Value)
{
    public static TenantId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}
