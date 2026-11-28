using Common.Attributes;
using Common.Serialization;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace UserService.Models;

/// <summary>Tenant that owns users and, in turn, invoicing data.</summary>
[DbInsertable]
public sealed record Tenant
{
    [Key]
    [DbQueryOps(Op.Eq, Op.Any)]
    public required TenantId Id { get; init; }

    public required string Name { get; init; }
}

/// <summary>Strongly typed tenant identifier. Every aggregate is scoped by a tenant.</summary>
[JsonConverter(typeof(GuidIdJsonConverter<TenantId>))]
public readonly record struct TenantId(Guid Value) : IGuidId<TenantId>
{
    public static TenantId New() => new(Guid.CreateVersion7());

    public static TenantId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}
