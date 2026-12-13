using System;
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
