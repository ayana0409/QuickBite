using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;

namespace QuickBite.Identity.Wallets;

/// <summary>
/// Immutable append-only ledger entry recording every balance mutation on a user wallet.
/// </summary>
public class WalletTransaction : CreationAuditedEntity<Guid>
{
    public Guid WalletId { get; private set; }
    public Guid UserId { get; private set; }
    public Guid CorrelationBatchId { get; private set; }
    public short EntrySequence { get; private set; }
    public WalletAssetType AssetType { get; private set; }
    public WalletTransactionType TransactionType { get; private set; }
    public WalletTransactionDirection Direction { get; private set; }
    public decimal Amount { get; private set; }
    public decimal BalanceBefore { get; private set; }
    public decimal BalanceAfter { get; private set; }
    public decimal RefundedAmount { get; private set; }
    public Guid? OriginalTransactionId { get; private set; }
    public decimal? SourceSpendAmount { get; private set; }
    public decimal? ConversionRateSnapshot { get; private set; }
    public string IdempotencyKey { get; private set; } = string.Empty;
    public string ActorScopeKey { get; private set; } = string.Empty;
    public string RequestHash { get; private set; } = string.Empty;
    public string? ClientId { get; private set; }
    public string? ReferenceType { get; private set; }
    public string? ReferenceId { get; private set; }
    public string? Reason { get; private set; }

    protected WalletTransaction()
    {
    }

    public WalletTransaction(
        Guid id,
        Guid walletId,
        Guid userId,
        Guid correlationBatchId,
        short entrySequence,
        WalletAssetType assetType,
        WalletTransactionType transactionType,
        WalletTransactionDirection direction,
        decimal amount,
        decimal balanceBefore,
        decimal balanceAfter,
        string idempotencyKey,
        string actorScopeKey,
        string requestHash,
        Guid? originalTransactionId = null,
        decimal? sourceSpendAmount = null,
        decimal? conversionRateSnapshot = null,
        string? clientId = null,
        string? referenceType = null,
        string? referenceId = null,
        string? reason = null)
        : base(id)
    {
        if (walletId == Guid.Empty || userId == Guid.Empty || correlationBatchId == Guid.Empty)
        {
            throw new BusinessException(IdentityDomainErrorCodes.InvalidAmount);
        }

        if (entrySequence <= 0)
        {
            throw new BusinessException(IdentityDomainErrorCodes.InvalidAmount);
        }

        if (amount <= 0m || balanceBefore < 0m || balanceAfter < 0m)
        {
            throw new BusinessException(IdentityDomainErrorCodes.InvalidAmount);
        }

        if (assetType == WalletAssetType.Point && decimal.Truncate(amount) != amount)
        {
            throw new BusinessException(IdentityDomainErrorCodes.InvalidAmount);
        }

        var expectedAfter = direction == WalletTransactionDirection.In
            ? balanceBefore + amount
            : balanceBefore - amount;

        if (balanceAfter != expectedAfter)
        {
            throw new BusinessException(IdentityDomainErrorCodes.InvalidAmount);
        }

        if (transactionType == WalletTransactionType.Refund &&
            (!originalTransactionId.HasValue || originalTransactionId.Value == Guid.Empty))
        {
            throw new BusinessException(IdentityDomainErrorCodes.OriginalTransactionNotFound);
        }

        if (string.IsNullOrWhiteSpace(idempotencyKey) ||
            string.IsNullOrWhiteSpace(actorScopeKey) ||
            string.IsNullOrWhiteSpace(requestHash))
        {
            throw new BusinessException(IdentityDomainErrorCodes.MissingIdempotencyKey);
        }

        WalletId = walletId;
        UserId = userId;
        CorrelationBatchId = correlationBatchId;
        EntrySequence = entrySequence;
        AssetType = assetType;
        TransactionType = transactionType;
        Direction = direction;
        Amount = amount;
        BalanceBefore = balanceBefore;
        BalanceAfter = balanceAfter;
        RefundedAmount = 0m;
        OriginalTransactionId = originalTransactionId;
        SourceSpendAmount = sourceSpendAmount;
        ConversionRateSnapshot = conversionRateSnapshot;
        IdempotencyKey = idempotencyKey.Trim();
        ActorScopeKey = actorScopeKey.Trim();
        RequestHash = requestHash.Trim();
        ClientId = NormalizeOptional(clientId, WalletConsts.MaxClientIdLength);
        ReferenceType = NormalizeOptional(referenceType?.ToUpperInvariant(), WalletConsts.MaxReferenceTypeLength);
        ReferenceId = NormalizeOptional(referenceId, WalletConsts.MaxReferenceIdLength);
        Reason = NormalizeOptional(reason, WalletConsts.MaxReasonLength);
    }

    /// <summary>
    /// Increments the cumulative refunded amount on an original Deduct transaction,
    /// enforcing the upper bound so total refunds never exceed the deducted amount.
    /// </summary>
    public void RecordRefund(decimal refundAmount)
    {
        if (TransactionType != WalletTransactionType.Deduct)
        {
            throw new BusinessException(IdentityDomainErrorCodes.InvalidRefundTarget);
        }

        if (refundAmount <= 0m)
        {
            throw new BusinessException(IdentityDomainErrorCodes.InvalidAmount);
        }

        if (AssetType == WalletAssetType.Point && decimal.Truncate(refundAmount) != refundAmount)
        {
            throw new BusinessException(IdentityDomainErrorCodes.InvalidAmount);
        }

        if (RefundedAmount + refundAmount > Amount)
        {
            throw new BusinessException(IdentityDomainErrorCodes.RefundExceedsOriginalAmount);
        }

        RefundedAmount += refundAmount;
    }

    private static string? NormalizeOptional(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
