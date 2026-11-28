using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Common.Batching;

/// <summary>
/// Minimal EF Core surface required by transactional batch execution.
/// Any <see cref="Microsoft.EntityFrameworkCore.DbContext"/> already exposes these members.
/// </summary>
public interface IBatchDbContext
{
    /// <summary>Provides access to database transactions and connection state.</summary>
    DatabaseFacade Database { get; }

    /// <summary>Provides access to the change tracker so tracked state can be cleared between operations.</summary>
    ChangeTracker ChangeTracker { get; }
}
