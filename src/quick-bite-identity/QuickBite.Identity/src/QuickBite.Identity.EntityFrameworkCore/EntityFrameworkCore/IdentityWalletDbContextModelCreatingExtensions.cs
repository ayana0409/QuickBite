using Microsoft.EntityFrameworkCore;
using QuickBite.Identity.Wallets;
using Volo.Abp;
using Volo.Abp.EntityFrameworkCore.Modeling;
using Volo.Abp.Identity;

namespace QuickBite.Identity.EntityFrameworkCore;

/// <summary>
/// Configures EF Core table mappings, indexes, foreign keys, and physical CHECK constraints
/// for the user wallet and immutable transaction ledger tables.
/// </summary>
public static class IdentityWalletDbContextModelCreatingExtensions
{
    public static void ConfigureWalletEntities(this ModelBuilder builder)
    {
        Check.NotNull(builder, nameof(builder));

        builder.Entity<UserWallet>(b =>
        {
            b.ToTable(
                IdentityConsts.DbTablePrefix + "UserWallets",
                IdentityConsts.DbSchema,
                t => t.HasCheckConstraint(
                    "CK_AppUserWallets_Balances_NonNegative",
                    "\"CreditBalance\" >= 0 AND \"PointBalance\" >= 0"));

            b.ConfigureByConvention();

            b.Property(x => x.UserId).IsRequired();
            b.Property(x => x.CreditBalance).HasColumnType("numeric(18,2)").IsRequired();
            b.Property(x => x.PointBalance).HasColumnType("bigint").IsRequired();
            b.Property(x => x.Currency).HasMaxLength(WalletConsts.MaxCurrencyLength).IsRequired();
            b.Property(x => x.Status).IsRequired();
            b.Property(x => x.FreezeReason).HasMaxLength(WalletConsts.MaxFreezeReasonLength);

            b.HasIndex(x => x.UserId)
                .IsUnique()
                .HasDatabaseName("UX_AppUserWallets_UserId");

            b.HasOne<IdentityUser>()
                .WithOne()
                .HasForeignKey<UserWallet>(x => x.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<WalletTransaction>(b =>
        {
            b.ToTable(
                IdentityConsts.DbTablePrefix + "WalletTransactions",
                IdentityConsts.DbSchema,
                t =>
                {
                    t.HasCheckConstraint(
                        "CK_AppWalletTransactions_Amount_Positive",
                        "\"Amount\" > 0");

                    t.HasCheckConstraint(
                        "CK_AppWalletTransactions_RefundedAmount_Bounds",
                        "\"RefundedAmount\" >= 0 AND \"RefundedAmount\" <= \"Amount\"");

                    // Use ANSI SQL ROUND so the constraint works identically on PostgreSQL and SQLite test DBs.
                    t.HasCheckConstraint(
                        "CK_AppWalletTransactions_PointWholeNumber",
                        "\"AssetType\" <> 2 OR ROUND(\"Amount\", 0) = \"Amount\"");

                    t.HasCheckConstraint(
                        "CK_AppWalletTransactions_BalanceEquation",
                        "(\"Direction\" = 1 AND \"BalanceAfter\" = \"BalanceBefore\" + \"Amount\") OR (\"Direction\" = 2 AND \"BalanceAfter\" = \"BalanceBefore\" - \"Amount\")");

                    t.HasCheckConstraint(
                        "CK_AppWalletTransactions_RefundLink",
                        "\"TransactionType\" <> 3 OR \"OriginalTransactionId\" IS NOT NULL");
                });

            b.ConfigureByConvention();

            b.Property(x => x.WalletId).IsRequired();
            b.Property(x => x.UserId).IsRequired();
            b.Property(x => x.CorrelationBatchId).IsRequired();
            b.Property(x => x.EntrySequence).IsRequired();
            b.Property(x => x.AssetType).IsRequired();
            b.Property(x => x.TransactionType).IsRequired();
            b.Property(x => x.Direction).IsRequired();

            b.Property(x => x.Amount).HasColumnType("numeric(18,2)").IsRequired();
            b.Property(x => x.BalanceBefore).HasColumnType("numeric(18,2)").IsRequired();
            b.Property(x => x.BalanceAfter).HasColumnType("numeric(18,2)").IsRequired();
            b.Property(x => x.RefundedAmount).HasColumnType("numeric(18,2)").IsRequired();
            b.Property(x => x.SourceSpendAmount).HasColumnType("numeric(18,2)");
            b.Property(x => x.ConversionRateSnapshot).HasColumnType("numeric(18,2)");

            b.Property(x => x.IdempotencyKey).HasMaxLength(WalletConsts.MaxIdempotencyKeyLength).IsRequired();
            b.Property(x => x.ActorScopeKey).HasMaxLength(WalletConsts.MaxActorScopeKeyLength).IsRequired();
            b.Property(x => x.RequestHash).HasMaxLength(WalletConsts.MaxRequestHashLength).IsRequired();
            b.Property(x => x.ClientId).HasMaxLength(WalletConsts.MaxClientIdLength);
            b.Property(x => x.ReferenceType).HasMaxLength(WalletConsts.MaxReferenceTypeLength);
            b.Property(x => x.ReferenceId).HasMaxLength(WalletConsts.MaxReferenceIdLength);
            b.Property(x => x.Reason).HasMaxLength(WalletConsts.MaxReasonLength);

            b.HasIndex(x => new { x.ActorScopeKey, x.IdempotencyKey, x.EntrySequence })
                .IsUnique()
                .HasDatabaseName("UX_AppWalletTransactions_Idempotency");

            b.HasIndex(x => new { x.UserId, x.CreationTime })
                .HasDatabaseName("IX_AppWalletTransactions_UserId_CreationTime");

            b.HasIndex(x => new { x.ReferenceType, x.ReferenceId })
                .HasDatabaseName("IX_AppWalletTransactions_Reference");

            b.HasIndex(x => x.OriginalTransactionId)
                .HasFilter("\"OriginalTransactionId\" IS NOT NULL")
                .HasDatabaseName("IX_AppWalletTransactions_OriginalTxId");

            b.HasOne<UserWallet>()
                .WithMany()
                .HasForeignKey(x => x.WalletId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasOne<WalletTransaction>()
                .WithMany()
                .HasForeignKey(x => x.OriginalTransactionId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
