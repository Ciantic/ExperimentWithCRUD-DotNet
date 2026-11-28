using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace Common.Persistence;

/// <summary>
/// A transaction scope backed by either a new root <see cref="IDbContextTransaction"/>
/// or a savepoint on an already-active transaction.
/// Disposing without calling <see cref="CommitAsync"/> rolls back the transaction or savepoint.
/// </summary>
public sealed class DatabaseTransactionScope : IAsyncDisposable
{
    private readonly IDbContextTransaction _transaction;
    private readonly string? _savepointName;
    private bool _completed;

    internal DatabaseTransactionScope(IDbContextTransaction transaction, string? savepointName)
    {
        _transaction = transaction;
        _savepointName = savepointName;
    }

    /// <summary>Gets whether this scope is backed by a savepoint on an outer transaction.</summary>
    public bool IsSavepoint => _savepointName is not null;

    /// <summary>Commits the root transaction or releases the savepoint.</summary>
    public async Task CommitAsync(CancellationToken cancellationToken = default)
    {
        if (_completed)
        {
            return;
        }

        _completed = true;
        if (_savepointName is not null)
        {
            await _transaction.ReleaseSavepointAsync(_savepointName, cancellationToken);
        }
        else
        {
            await _transaction.CommitAsync(cancellationToken);
        }
    }

    /// <summary>Rolls back the root transaction or rolls back to the savepoint.</summary>
    public async Task RollbackAsync(CancellationToken cancellationToken = default)
    {
        if (_completed)
        {
            return;
        }

        _completed = true;
        if (_savepointName is not null)
        {
            await _transaction.RollbackToSavepointAsync(_savepointName, cancellationToken);
        }
        else
        {
            await _transaction.RollbackAsync(cancellationToken);
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (!_completed)
        {
            _completed = true;
            if (_savepointName is not null)
            {
                await _transaction.RollbackToSavepointAsync(_savepointName);
            }
            else
            {
                await _transaction.RollbackAsync();
            }
        }

        if (_savepointName is null)
        {
            await _transaction.DisposeAsync();
        }
    }
}

/// <summary>
/// Helpers for composable database transactions using EF Core savepoints.
/// </summary>
public static class DatabaseFacadeExtensions
{
    /// <summary>
    /// Starts a new database transaction when none is active, or creates a savepoint on
    /// <see cref="DatabaseFacade.CurrentTransaction"/> when already inside a transaction.
    /// </summary>
    public static async Task<DatabaseTransactionScope> BeginOrSavepointAsync(
        this DatabaseFacade database,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(database);

        var current = database.CurrentTransaction;
        if (current is not null)
        {
            var savepointName = $"sp_{Guid.NewGuid():N}";
            await current.CreateSavepointAsync(savepointName, cancellationToken);
            return new DatabaseTransactionScope(current, savepointName);
        }

        var transaction = await database.BeginTransactionAsync(cancellationToken);
        return new DatabaseTransactionScope(transaction, savepointName: null);
    }
}
