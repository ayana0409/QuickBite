using System;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;

namespace QuickBite.Identity.Wallets;

/// <summary>
/// Repository contract for managing <see cref="UserWallet"/> persistence and row-level locking.
/// </summary>
public interface IUserWalletRepository : IRepository<UserWallet, Guid>
{
    /// <summary>
    /// Performs a lightweight read-only lookup of a user's wallet without creating one.
    /// </summary>
    Task<UserWallet?> FindByUserIdAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically creates the wallet if absent and acquires a pessimistic row lock (FOR UPDATE on PostgreSQL)
    /// for the duration of the active Unit of Work.
    /// </summary>
    Task<UserWallet> EnsureExistsAndLockAsync(Guid userId, CancellationToken cancellationToken = default);
}
