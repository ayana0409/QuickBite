using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QuickBite.Identity.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace QuickBite.Identity.Wallets;

/// <summary>
/// EF Core repository for immutable <see cref="WalletTransaction"/> ledger entries.
/// </summary>
public class EfCoreWalletTransactionRepository
    : EfCoreRepository<IdentityDbContext, WalletTransaction, Guid>, IWalletTransactionRepository
{
    public EfCoreWalletTransactionRepository(IDbContextProvider<IdentityDbContext> dbContextProvider)
        : base(dbContextProvider)
    {
    }

    public async Task<List<WalletTransaction>> FindByIdempotencyKeyAsync(
        string actorScopeKey,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        var dbSet = await GetDbSetAsync();
        return await dbSet
            .AsNoTracking()
            .Where(x => x.ActorScopeKey == actorScopeKey && x.IdempotencyKey == idempotencyKey)
            .OrderBy(x => x.EntrySequence)
            .ToListAsync(cancellationToken);
    }

    public async Task<WalletTransaction?> GetForUpdateAsync(
        Guid transactionId,
        CancellationToken cancellationToken = default)
    {
        var dbContext = await GetDbContextAsync();
        var dbSet = dbContext.Set<WalletTransaction>();

        if (dbContext.Database.IsNpgsql())
        {
            return await dbSet
                .FromSqlInterpolated($@"SELECT * FROM ""AppWalletTransactions"" WHERE ""Id"" = {transactionId} FOR UPDATE")
                .FirstOrDefaultAsync(cancellationToken);
        }

        return await dbSet.FirstOrDefaultAsync(x => x.Id == transactionId, cancellationToken);
    }

    public async Task<(long TotalCount, List<WalletTransaction> Items)> GetPagedListAsync(
        Guid userId,
        WalletAssetType? assetType = null,
        WalletTransactionType? transactionType = null,
        string? referenceType = null,
        string? referenceId = null,
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        int skipCount = 0,
        int maxResultCount = 20,
        CancellationToken cancellationToken = default)
    {
        var dbSet = await GetDbSetAsync();
        var query = dbSet.AsNoTracking().Where(x => x.UserId == userId);

        if (assetType.HasValue)
        {
            query = query.Where(x => x.AssetType == assetType.Value);
        }

        if (transactionType.HasValue)
        {
            query = query.Where(x => x.TransactionType == transactionType.Value);
        }

        if (!string.IsNullOrWhiteSpace(referenceType))
        {
            var normalizedRefType = referenceType.Trim().ToUpperInvariant();
            query = query.Where(x => x.ReferenceType == normalizedRefType);
        }

        if (!string.IsNullOrWhiteSpace(referenceId))
        {
            var normalizedRefId = referenceId.Trim();
            query = query.Where(x => x.ReferenceId == normalizedRefId);
        }

        if (fromUtc.HasValue)
        {
            query = query.Where(x => x.CreationTime >= fromUtc.Value);
        }

        if (toUtc.HasValue)
        {
            query = query.Where(x => x.CreationTime <= toUtc.Value);
        }

        var totalCount = await query.LongCountAsync(cancellationToken);

        var safeSkip = Math.Max(0, skipCount);
        var safeTake = Math.Clamp(maxResultCount, 1, 100);

        if (totalCount == 0 || safeSkip >= totalCount)
        {
            return (totalCount, new List<WalletTransaction>());
        }

        var items = await query
            .OrderByDescending(x => x.CreationTime)
            .ThenByDescending(x => x.EntrySequence)
            .Skip(safeSkip)
            .Take(safeTake)
            .ToListAsync(cancellationToken);

        return (totalCount, items);
    }
}
