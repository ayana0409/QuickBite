using System;

namespace QuickBite.Identity.Wallets;

/// <summary>
/// Snapshot of dynamic wallet conversion rates and single-operation limits loaded from IdentitySettings.
/// </summary>
public sealed record WalletSettingsSnapshot(
    bool EnableCreditToPoint,
    decimal CreditToPointRate,
    bool EnablePointToCredit,
    decimal PointToCreditRate,
    decimal MaxSingleCreditTopUp,
    decimal MaxSingleCreditDeduct,
    decimal MaxSingleConversionCredit,
    long MaxSinglePointOperation,
    bool EnableWelcomeBonus = false,
    decimal WelcomeBonusCredit = 0m,
    long WelcomeBonusPoints = 0L);

/// <summary>
/// Domain result for one-time welcome bonus provisioning on newly created accounts.
/// </summary>
public sealed record WalletWelcomeBonusResult(
    UserWallet Wallet,
    WalletTransaction? CreditTransaction,
    WalletTransaction? PointTransaction,
    Guid CorrelationBatchId,
    bool IsIdempotentReplay,
    decimal CreditGranted,
    long PointsGranted);

/// <summary>
/// Domain result for single-asset wallet operations (TopUp, Deduct, Reward, Refund, AdminAdjust).
/// </summary>
public sealed record WalletSingleOperationResult(
    UserWallet Wallet,
    WalletTransaction? Transaction,
    bool IsIdempotentReplay,
    decimal AppliedAmount,
    decimal? AppliedConversionRate = null);

/// <summary>
/// Domain result for atomic combined checkout deduction of both credit and points.
/// </summary>
public sealed record WalletCombinedDeductResult(
    UserWallet Wallet,
    WalletTransaction? CreditTransaction,
    WalletTransaction? PointTransaction,
    Guid CorrelationBatchId,
    bool IsIdempotentReplay,
    decimal CreditDeducted,
    long PointsDeducted);

/// <summary>
/// Domain result for an internal two-leg wallet conversion between credit and points.
/// </summary>
public sealed record WalletConversionResult(
    UserWallet Wallet,
    WalletTransaction DebitTransaction,
    WalletTransaction CreditTransaction,
    Guid CorrelationBatchId,
    bool IsIdempotentReplay,
    WalletConversionDirection Direction,
    decimal AppliedRate,
    decimal CreditDeducted,
    decimal CreditAdded,
    long PointsDeducted,
    long PointsAdded);

/// <summary>
/// Read-only preview calculation for wallet conversion without mutating wallet state.
/// </summary>
public sealed record WalletConversionQuoteResult(
    WalletSettingsSnapshot Settings,
    WalletConversionDirection? Direction,
    decimal? RequestedInput,
    decimal? EffectiveCreditDeducted,
    decimal? UntouchedCreditRemainder,
    long? ResultingPoints,
    decimal? ResultingCredit);

/// <summary>
/// Read-only projection joining user identity info with wallet balance and status for admin views.
/// </summary>
public sealed record UserWalletListItem(
    Guid UserId,
    string UserName,
    string Email,
    string? Name,
    string? Surname,
    string? PhoneNumber,
    bool IsUserActive,
    bool HasWalletRecord,
    decimal CreditBalance,
    long PointBalance,
    string Currency,
    WalletStatus Status,
    string? FreezeReason,
    DateTime? FrozenAt,
    Guid? FrozenByUserId,
    DateTime? LastModificationTime);
