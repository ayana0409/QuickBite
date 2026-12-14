using System;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace QuickBite.Identity.Wallets;

public class UserWalletTests
{
    [Fact]
    public void AddCredit_And_DeductCredit_Should_Update_Balance_Correctly()
    {
        var wallet = new UserWallet(Guid.NewGuid(), Guid.NewGuid());

        var (addBefore, addAfter) = wallet.AddCredit(250_000.50m);
        addBefore.ShouldBe(0m);
        addAfter.ShouldBe(250_000.50m);
        wallet.CreditBalance.ShouldBe(250_000.50m);

        var (deductBefore, deductAfter) = wallet.DeductCredit(100_000.25m);
        deductBefore.ShouldBe(250_000.50m);
        deductAfter.ShouldBe(150_000.25m);
        wallet.CreditBalance.ShouldBe(150_000.25m);
    }

    [Fact]
    public void AddPoints_And_DeductPoints_Should_Update_Balance_Correctly()
    {
        var wallet = new UserWallet(Guid.NewGuid(), Guid.NewGuid());

        var (addBefore, addAfter) = wallet.AddPoints(10);
        addBefore.ShouldBe(0L);
        addAfter.ShouldBe(10L);
        wallet.PointBalance.ShouldBe(10L);

        var (deductBefore, deductAfter) = wallet.DeductPoints(4);
        deductBefore.ShouldBe(10L);
        deductAfter.ShouldBe(6L);
        wallet.PointBalance.ShouldBe(6L);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    [InlineData(10.123)]
    public void AddCredit_Should_Reject_NonPositive_Or_Excess_Decimal_Amounts(decimal invalidAmount)
    {
        var wallet = new UserWallet(Guid.NewGuid(), Guid.NewGuid());

        var ex = Should.Throw<BusinessException>(() => wallet.AddCredit(invalidAmount));
        ex.Code.ShouldBe(IdentityDomainErrorCodes.InvalidAmount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void AddPoints_And_DeductPoints_Should_Reject_NonPositive_Amounts(long invalidPoints)
    {
        var wallet = new UserWallet(Guid.NewGuid(), Guid.NewGuid());
        wallet.AddPoints(5);

        var addEx = Should.Throw<BusinessException>(() => wallet.AddPoints(invalidPoints));
        addEx.Code.ShouldBe(IdentityDomainErrorCodes.InvalidAmount);

        var deductEx = Should.Throw<BusinessException>(() => wallet.DeductPoints(invalidPoints));
        deductEx.Code.ShouldBe(IdentityDomainErrorCodes.InvalidAmount);
    }

    [Fact]
    public void DeductCredit_Should_Throw_When_Insufficient_Balance()
    {
        var wallet = new UserWallet(Guid.NewGuid(), Guid.NewGuid());
        wallet.AddCredit(50_000m);

        var ex = Should.Throw<BusinessException>(() => wallet.DeductCredit(50_000.01m));
        ex.Code.ShouldBe(IdentityDomainErrorCodes.InsufficientCredit);
    }

    [Fact]
    public void DeductPoints_Should_Throw_When_Insufficient_Balance()
    {
        var wallet = new UserWallet(Guid.NewGuid(), Guid.NewGuid());
        wallet.AddPoints(3);

        var ex = Should.Throw<BusinessException>(() => wallet.DeductPoints(4));
        ex.Code.ShouldBe(IdentityDomainErrorCodes.InsufficientPoints);
    }

    [Fact]
    public void Frozen_Wallet_Should_Block_Normal_Deductions_But_Allow_BypassFreezeCheck()
    {
        var wallet = new UserWallet(Guid.NewGuid(), Guid.NewGuid());
        wallet.AddCredit(100_000m);
        wallet.AddPoints(10);
        wallet.Freeze("Suspicious activity", Guid.NewGuid(), DateTime.UtcNow);

        wallet.Status.ShouldBe(WalletStatus.Frozen);

        var creditEx = Should.Throw<BusinessException>(() => wallet.DeductCredit(10_000m));
        creditEx.Code.ShouldBe(IdentityDomainErrorCodes.WalletFrozen);

        var pointEx = Should.Throw<BusinessException>(() => wallet.DeductPoints(2));
        pointEx.Code.ShouldBe(IdentityDomainErrorCodes.WalletFrozen);

        // Admin adjustments pass bypassFreezeCheck: true to allow corrections on frozen wallets.
        var (_, creditAfter) = wallet.DeductCredit(10_000m, bypassFreezeCheck: true);
        creditAfter.ShouldBe(90_000m);

        var (_, pointsAfter) = wallet.DeductPoints(2, bypassFreezeCheck: true);
        pointsAfter.ShouldBe(8L);
    }

    [Fact]
    public void WalletTransaction_RecordRefund_Should_Enforce_Original_Amount_Cap()
    {
        var tx = new WalletTransaction(
            id: Guid.NewGuid(),
            walletId: Guid.NewGuid(),
            userId: Guid.NewGuid(),
            correlationBatchId: Guid.NewGuid(),
            entrySequence: 1,
            assetType: WalletAssetType.Credit,
            transactionType: WalletTransactionType.Deduct,
            direction: WalletTransactionDirection.Out,
            amount: 100_000m,
            balanceBefore: 200_000m,
            balanceAfter: 100_000m,
            idempotencyKey: "idem-deduct-001",
            actorScopeKey: "CLIENT:test",
            requestHash: "a".PadLeft(64, '0'));

        tx.RecordRefund(40_000m);
        tx.RefundedAmount.ShouldBe(40_000m);

        tx.RecordRefund(60_000m);
        tx.RefundedAmount.ShouldBe(100_000m);

        var ex = Should.Throw<BusinessException>(() => tx.RecordRefund(1m));
        ex.Code.ShouldBe(IdentityDomainErrorCodes.RefundExceedsOriginalAmount);
    }

    [Fact]
    public void WalletTransaction_RecordRefund_Should_Reject_Non_Deduct_Transactions()
    {
        var topUpTx = new WalletTransaction(
            id: Guid.NewGuid(),
            walletId: Guid.NewGuid(),
            userId: Guid.NewGuid(),
            correlationBatchId: Guid.NewGuid(),
            entrySequence: 1,
            assetType: WalletAssetType.Credit,
            transactionType: WalletTransactionType.TopUp,
            direction: WalletTransactionDirection.In,
            amount: 100_000m,
            balanceBefore: 0m,
            balanceAfter: 100_000m,
            idempotencyKey: "idem-topup-001",
            actorScopeKey: "CLIENT:test",
            requestHash: "b".PadLeft(64, '0'));

        var ex = Should.Throw<BusinessException>(() => topUpTx.RecordRefund(10_000m));
        ex.Code.ShouldBe(IdentityDomainErrorCodes.InvalidRefundTarget);
    }
}
