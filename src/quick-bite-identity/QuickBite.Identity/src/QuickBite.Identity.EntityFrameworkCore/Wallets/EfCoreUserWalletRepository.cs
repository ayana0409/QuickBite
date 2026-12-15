using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QuickBite.Identity.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Guids;
using Volo.Abp.Timing;

namespace QuickBite.Identity.Wallets;

/// <summary>
/// EF Core repository for <see cref="UserWallet"/> with PostgreSQL pessimistic row locking
/// and atomic lazy wallet provisioning.
/// </summary>
public class EfCoreUserWalletRepository
    : EfCoreRepository<IdentityDbContext, UserWallet, Guid>, IUserWalletRepository
{
    private readonly IGuidGenerator _guidGenerator;
    private readonly IClock _clock;

    public EfCoreUserWalletRepository(
        IDbContextProvider<IdentityDbContext> dbContextProvider,
        IGuidGenerator guidGenerator,
        IClock clock)
        : base(dbContextProvider)
    {
        _guidGenerator = guidGenerator;
        _clock = clock;
    }

    public async Task<UserWallet?> FindByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var dbSet = await GetDbSetAsync();
        return await dbSet
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.UserId == userId, cancellationToken);
    }

    public async Task<Dictionary<Guid, UserWallet>> FindByUserIdsAsync(
        IEnumerable<Guid> userIds,
        CancellationToken cancellationToken = default)
    {
        var idList = userIds
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToList();

        if (idList.Count == 0)
        {
            return new Dictionary<Guid, UserWallet>();
        }

        var dbSet = await GetDbSetAsync();
        return await dbSet
            .AsNoTracking()
            .Where(x => idList.Contains(x.UserId))
            .ToDictionaryAsync(x => x.UserId, cancellationToken);
    }

    public async Task<(long TotalCount, List<UserWalletListItem> Items)> GetPagedUserWalletsAsync(
        string? filter = null,
        WalletStatus? status = null,
        int skipCount = 0,
        int maxResultCount = 20,
        CancellationToken cancellationToken = default)
    {
        var dbContext = await GetDbContextAsync();

        // Start from AppUserWallets with an INNER JOIN when filtering for Frozen wallets
        // so PostgreSQL scans only the small subset of frozen wallets rather than all users.
        var query = status == WalletStatus.Frozen
            ? from w in dbContext.UserWallets.AsNoTracking()
              where w.Status == WalletStatus.Frozen
              join u in dbContext.Users.AsNoTracking() on w.UserId equals u.Id
              select new { User = u, Wallet = (UserWallet?)w }
            : from u in dbContext.Users.AsNoTracking()
              join w in dbContext.UserWallets.AsNoTracking() on u.Id equals w.UserId into wg
              from w in wg.DefaultIfEmpty()
              where status != WalletStatus.Active || w == null || w.Status == WalletStatus.Active
              select new { User = u, Wallet = (UserWallet?)w };

        if (!string.IsNullOrWhiteSpace(filter))
        {
            var trimmed = filter.Trim();
            var termUpper = trimmed.ToUpperInvariant();
            query = query.Where(x =>
                (x.User.NormalizedUserName != null && x.User.NormalizedUserName.Contains(termUpper)) ||
                (x.User.NormalizedEmail != null && x.User.NormalizedEmail.Contains(termUpper)) ||
                (x.User.PhoneNumber != null && x.User.PhoneNumber.Contains(trimmed)));
        }

        var totalCount = await query.LongCountAsync(cancellationToken);

        var safeSkip = Math.Max(0, skipCount);
        var safeTake = Math.Clamp(maxResultCount, 1, 100);

        if (totalCount == 0 || safeSkip >= totalCount)
        {
            return (totalCount, new List<UserWalletListItem>());
        }

        var items = await query
            .OrderBy(x => x.User.UserName)
            .Skip(safeSkip)
            .Take(safeTake)
            .Select(x => new UserWalletListItem(
                x.User.Id,
                x.User.UserName,
                x.User.Email,
                x.User.Name,
                x.User.Surname,
                x.User.PhoneNumber,
                x.User.IsActive,
                x.Wallet != null,
                x.Wallet != null ? x.Wallet.CreditBalance : 0m,
                x.Wallet != null ? x.Wallet.PointBalance : 0L,
                x.Wallet != null ? x.Wallet.Currency : WalletConsts.DefaultCurrency,
                x.Wallet != null ? x.Wallet.Status : WalletStatus.Active,
                x.Wallet != null ? x.Wallet.FreezeReason : null,
                x.Wallet != null ? x.Wallet.FrozenAt : null,
                x.Wallet != null ? x.Wallet.FrozenByUserId : null,
                x.Wallet != null ? x.Wallet.LastModificationTime : null))
            .ToListAsync(cancellationToken);

        return (totalCount, items);
    }

    public async Task<UserWalletListItem?> FindUserWalletDetailAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty)
        {
            return null;
        }

        var dbContext = await GetDbContextAsync();

        return await (
            from u in dbContext.Users.AsNoTracking()
            join w in dbContext.UserWallets.AsNoTracking() on u.Id equals w.UserId into wg
            from w in wg.DefaultIfEmpty()
            where u.Id == userId
            select new UserWalletListItem(
                u.Id,
                u.UserName,
                u.Email,
                u.Name,
                u.Surname,
                u.PhoneNumber,
                u.IsActive,
                w != null,
                w != null ? w.CreditBalance : 0m,
                w != null ? w.PointBalance : 0L,
                w != null ? w.Currency : WalletConsts.DefaultCurrency,
                w != null ? w.Status : WalletStatus.Active,
                w != null ? w.FreezeReason : null,
                w != null ? w.FrozenAt : null,
                w != null ? w.FrozenByUserId : null,
                w != null ? w.LastModificationTime : null))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<UserWallet> EnsureExistsAndLockAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var dbContext = await GetDbContextAsync();
        var dbSet = dbContext.Set<UserWallet>();

        if (dbContext.Database.IsNpgsql())
        {
            var newId = _guidGenerator.Create();
            var stamp = Guid.NewGuid().ToString("N");
            var now = _clock.Now;
            var currency = WalletConsts.DefaultCurrency;
            var activeStatus = (short)WalletStatus.Active;

            // Atomically create the wallet if absent so concurrent first-time requests never collide.
            await dbContext.Database.ExecuteSqlInterpolatedAsync($@"
                INSERT INTO ""AppUserWallets"" (""Id"", ""UserId"", ""CreditBalance"", ""PointBalance"", ""Currency"", ""Status"", ""ConcurrencyStamp"", ""ExtraProperties"", ""CreationTime"")
                VALUES ({newId}, {userId}, 0, 0, {currency}, {activeStatus}, {stamp}, '{{}}', {now})
                ON CONFLICT (""UserId"") DO NOTHING;",
                cancellationToken);

            // Acquire row-level FOR UPDATE lock to serialize concurrent mutations on this wallet only.
            return await dbSet
                .FromSqlInterpolated($@"SELECT * FROM ""AppUserWallets"" WHERE ""UserId"" = {userId} FOR UPDATE")
                .SingleAsync(cancellationToken);
        }

        // Fallback for SQLite in-memory unit tests where FOR UPDATE and ON CONFLICT SQL syntax differ.
        var existing = await dbSet.FirstOrDefaultAsync(x => x.UserId == userId, cancellationToken);
        if (existing != null)
        {
            return existing;
        }

        var wallet = new UserWallet(_guidGenerator.Create(), userId);
        await dbSet.AddAsync(wallet, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return wallet;
    }
}
