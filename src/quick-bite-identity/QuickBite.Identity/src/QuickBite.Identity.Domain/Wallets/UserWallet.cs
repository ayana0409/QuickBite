using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;

namespace QuickBite.Identity.Wallets;

/// <summary>
/// Unified wallet aggregate root storing monetary credit and loyalty point balances for a single user.
/// </summary>
public class UserWallet : AuditedAggregateRoot<Guid>
{
    public Guid UserId { get; private set; }
    public decimal CreditBalance { get; private set; }
    public long PointBalance { get; private set; }
    public string Currency { get; private set; } = WalletConsts.DefaultCurrency;
    public WalletStatus Status { get; private set; } = WalletStatus.Active;
    public string? FreezeReason { get; private set; }
    public DateTime? FrozenAt { get; private set; }
    public Guid? FrozenByUserId { get; private set; }

    protected UserWallet()
    {
    }

    public UserWallet(Guid id, Guid userId, string currency = WalletConsts.DefaultCurrency)
        : base(id)
    {
        if (userId == Guid.Empty)
        {
            throw new BusinessException(IdentityDomainErrorCodes.WalletUserNotFound);
        }

        UserId = userId;
        CreditBalance = 0m;
        PointBalance = 0L;
        Currency = string.IsNullOrWhiteSpace(currency)
            ? WalletConsts.DefaultCurrency
            : currency.Trim().ToUpperInvariant();
        Status = WalletStatus.Active;
    }

    /// <summary>
    /// Ensures a monetary credit amount is strictly positive and has at most 2 decimal places.
    /// </summary>
    public static void ValidateCreditAmount(decimal amount)
    {
        if (amount <= 0m || decimal.Round(amount, 2) != amount)
        {
            throw new BusinessException(IdentityDomainErrorCodes.InvalidAmount);
        }
    }

    /// <summary>
    /// Increases the monetary credit balance and returns the before/after balance snapshot.
    /// </summary>
    public (decimal BalanceBefore, decimal BalanceAfter) AddCredit(decimal amount)
    {
        ValidateCreditAmount(amount);

        var before = CreditBalance;
        CreditBalance += amount;
        return (before, CreditBalance);
    }

    /// <summary>
    /// Decreases the monetary credit balance after verifying wallet status and sufficient funds.
    /// </summary>
    public (decimal BalanceBefore, decimal BalanceAfter) DeductCredit(decimal amount, bool bypassFreezeCheck = false)
    {
        ValidateCreditAmount(amount);

        if (!bypassFreezeCheck && Status == WalletStatus.Frozen)
        {
            throw new BusinessException(IdentityDomainErrorCodes.WalletFrozen);
        }

        if (CreditBalance < amount)
        {
            throw new BusinessException(IdentityDomainErrorCodes.InsufficientCredit);
        }

        var before = CreditBalance;
        CreditBalance -= amount;
        return (before, CreditBalance);
    }

    /// <summary>
    /// Increases the loyalty point balance and returns the before/after balance snapshot.
    /// </summary>
    public (long BalanceBefore, long BalanceAfter) AddPoints(long points)
    {
        if (points <= 0)
        {
            throw new BusinessException(IdentityDomainErrorCodes.InvalidAmount);
        }

        var before = PointBalance;
        checked
        {
            PointBalance += points;
        }
        return (before, PointBalance);
    }

    /// <summary>
    /// Decreases the loyalty point balance after verifying wallet status and sufficient points.
    /// </summary>
    public (long BalanceBefore, long BalanceAfter) DeductPoints(long points, bool bypassFreezeCheck = false)
    {
        if (points <= 0)
        {
            throw new BusinessException(IdentityDomainErrorCodes.InvalidAmount);
        }

        if (!bypassFreezeCheck && Status == WalletStatus.Frozen)
        {
            throw new BusinessException(IdentityDomainErrorCodes.WalletFrozen);
        }

        if (PointBalance < points)
        {
            throw new BusinessException(IdentityDomainErrorCodes.InsufficientPoints);
        }

        var before = PointBalance;
        PointBalance -= points;
        return (before, PointBalance);
    }

    /// <summary>
    /// Freezes the wallet to block deductions and internal conversions.
    /// </summary>
    public void Freeze(string reason, Guid? adminUserId, DateTime utcNow)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new BusinessException(IdentityDomainErrorCodes.InvalidAmount);
        }

        var trimmed = reason.Trim();
        if (trimmed.Length > WalletConsts.MaxFreezeReasonLength)
        {
            trimmed = trimmed[..WalletConsts.MaxFreezeReasonLength];
        }

        Status = WalletStatus.Frozen;
        FreezeReason = trimmed;
        FrozenAt = utcNow;
        FrozenByUserId = adminUserId;
    }

    /// <summary>
    /// Restores the wallet back to active status and clears freeze metadata.
    /// </summary>
    public void Unfreeze()
    {
        Status = WalletStatus.Active;
        FreezeReason = null;
        FrozenAt = null;
        FrozenByUserId = null;
    }
}
