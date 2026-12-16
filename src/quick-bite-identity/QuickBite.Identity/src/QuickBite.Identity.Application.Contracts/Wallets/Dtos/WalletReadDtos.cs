using System;
using Volo.Abp.Application.Dtos;

namespace QuickBite.Identity.Wallets.Dtos;

/// <summary>
/// Represents a user's unified wallet balances, status, and active conversion policy.
/// </summary>
public class WalletDto
{
    public Guid UserId { get; set; }
    public decimal CreditBalance { get; set; }
    public long PointBalance { get; set; }
    public string Currency { get; set; } = WalletConsts.DefaultCurrency;
    public WalletStatus Status { get; set; } = WalletStatus.Active;
    public string? FreezeReason { get; set; }
    public DateTime? FrozenAt { get; set; }
    public Guid? FrozenByUserId { get; set; }
    public ConversionPolicyDto ConversionPolicy { get; set; } = new();
    public DateTime? LastModificationTime { get; set; }
}

/// <summary>
/// Active conversion rates and per-operation safety limits.
/// </summary>
public class ConversionPolicyDto
{
    public bool EnableCreditToPoint { get; set; }
    public decimal CreditToPointRate { get; set; }
    public bool EnablePointToCredit { get; set; }
    public decimal PointToCreditRate { get; set; }
    public decimal MaxSingleCreditTopUp { get; set; }
    public decimal MaxSingleCreditDeduct { get; set; }
    public decimal MaxSingleConversionCredit { get; set; }
    public long MaxSinglePointOperation { get; set; }
    public bool EnableWelcomeBonus { get; set; }
    public decimal WelcomeBonusCredit { get; set; }
    public long WelcomeBonusPoints { get; set; }
}

/// <summary>
/// Read-only conversion quote response including optional preview calculation.
/// </summary>
public class ConversionQuoteDto
{
    public bool EnableCreditToPoint { get; set; }
    public decimal CreditToPointRate { get; set; }
    public bool EnablePointToCredit { get; set; }
    public decimal PointToCreditRate { get; set; }
    public ConversionPreviewDto? Preview { get; set; }
}

/// <summary>
/// Preview calculation showing exact deducted amount, untouched remainder, and resulting asset.
/// </summary>
public class ConversionPreviewDto
{
    public WalletConversionDirection Direction { get; set; }
    public decimal RequestedInput { get; set; }
    public decimal? EffectiveCreditDeducted { get; set; }
    public decimal? UntouchedCreditRemainder { get; set; }
    public long? ResultingPoints { get; set; }
    public decimal? ResultingCredit { get; set; }
}

/// <summary>
/// Immutable wallet ledger transaction record DTO.
/// </summary>
public class WalletTransactionDto
{
    public Guid Id { get; set; }
    public Guid CorrelationBatchId { get; set; }
    public short EntrySequence { get; set; }
    public WalletAssetType AssetType { get; set; }
    public WalletTransactionType TransactionType { get; set; }
    public WalletTransactionDirection Direction { get; set; }
    public decimal Amount { get; set; }
    public decimal BalanceBefore { get; set; }
    public decimal BalanceAfter { get; set; }
    public decimal RefundedAmount { get; set; }
    public Guid? OriginalTransactionId { get; set; }
    public decimal? SourceSpendAmount { get; set; }
    public decimal? ConversionRateSnapshot { get; set; }
    public string? ClientId { get; set; }
    public string? IdempotencyKey { get; set; }
    public string? ActorScopeKey { get; set; }
    public string? ReferenceType { get; set; }
    public string? ReferenceId { get; set; }
    public string? Reason { get; set; }
    public DateTime CreationTime { get; set; }
    public Guid? CreatorId { get; set; }
}

/// <summary>
/// Paged query filter for wallet transaction history.
/// </summary>
public class GetWalletTransactionsInput : PagedResultRequestDto
{
    public WalletAssetType? AssetType { get; set; }
    public WalletTransactionType? TransactionType { get; set; }
    public string? ReferenceType { get; set; }
    public string? ReferenceId { get; set; }
    public DateTime? FromUtc { get; set; }
    public DateTime? ToUtc { get; set; }
}

/// <summary>
/// Paged query filter for the admin wallet management list.
/// </summary>
public class GetWalletListInput : PagedResultRequestDto
{
    public string? Filter { get; set; }
    public WalletStatus? Status { get; set; }
}

/// <summary>
/// Summary row combining user identity metadata and wallet status for list screens.
/// </summary>
public class UserWalletSummaryDto
{
    public Guid UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? Name { get; set; }
    public string? Surname { get; set; }
    public string? PhoneNumber { get; set; }
    public bool IsUserActive { get; set; }
    public bool HasWalletRecord { get; set; }
    public decimal CreditBalance { get; set; }
    public long PointBalance { get; set; }
    public string Currency { get; set; } = WalletConsts.DefaultCurrency;
    public WalletStatus Status { get; set; } = WalletStatus.Active;
    public string? FreezeReason { get; set; }
    public DateTime? FrozenAt { get; set; }
    public DateTime? LastModificationTime { get; set; }
}

/// <summary>
/// Combined user identity summary and full wallet detail DTO for admin inspection pages.
/// </summary>
public class UserWalletDetailDto
{
    public Guid UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? Name { get; set; }
    public string? Surname { get; set; }
    public string? PhoneNumber { get; set; }
    public bool IsUserActive { get; set; }
    public bool HasWalletRecord { get; set; }
    public WalletDto Wallet { get; set; } = new();
}
