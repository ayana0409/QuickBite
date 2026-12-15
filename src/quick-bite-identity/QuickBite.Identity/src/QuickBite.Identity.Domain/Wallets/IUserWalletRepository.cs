using System;
using System.Collections.Generic;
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
    /// Performs a batch read-only lookup of wallets keyed by UserId for list views.
    /// </summary>
    Task<Dictionary<Guid, UserWallet>> FindByUserIdsAsync(
        IEnumerable<Guid> userIds,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns a paginated list of users left-joined with their wallet summaries, filtered by keyword and wallet status.
    /// </summary>
    Task<(long TotalCount, List<UserWalletListItem> Items)> GetPagedUserWalletsAsync(
        string? filter = null,
        WalletStatus? status = null,
        int skipCount = 0,
        int maxResultCount = 20,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns a single user left-joined with their wallet summary, or null if the user does not exist.
    /// </summary>
    Task<UserWalletListItem?> FindUserWalletDetailAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically creates the wallet if absent and acquires a pessimistic row lock (FOR UPDATE on PostgreSQL)
    /// for the duration of the active Unit of Work.
    /// </summary>
    Task<UserWallet> EnsureExistsAndLockAsync(Guid userId, CancellationToken cancellationToken = default);
}
