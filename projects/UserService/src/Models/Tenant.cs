namespace UserService.Models;

/// <summary>Tenant that owns users and, in turn, invoicing data.</summary>
public sealed class Tenant
{
    public Guid Id { get; set; }

    public required string Name { get; set; }

    public ICollection<User> Users { get; set; } = [];
}
