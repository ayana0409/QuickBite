using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;

namespace QuickBite.Identity.Wallets;

/// <summary>
/// Repository contract for querying and locking immutable <see cref="WalletTransaction"/> ledger entries.
/// </summary>
public interface IWalletTransactionRepository : IRepository<WalletTransaction, Guid>
{
    /// <summary>
    /// Finds all ledger entries recorded under an idempotency key within a caller scope, ordered by EntrySequence.
    /// </summary>
    Task<List<WalletTransaction>> FindByIdempotencyKeyAsync(
        string actorScopeKey,
        string idempotencyKey,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a transaction by ID and acquires a pessimistic row lock (FOR UPDATE on PostgreSQL)
    /// to prevent concurrent double-refund race conditions.
    /// </summary>
    Task<WalletTransaction?> GetForUpdateAsync(
        Guid transactionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns a filtered, paginated list of wallet transactions ordered newest-first.
    /// </summary>
    Task<(long TotalCount, List<WalletTransaction> Items)> GetPagedListAsync(
        Guid userId,
        WalletAssetType? assetType = null,
        WalletTransactionType? transactionType = null,
        string? referenceType = null,
        string? referenceId = null,
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        int skipCount = 0,
        int maxResultCount = 20,
        CancellationToken cancellationToken = default);
}
