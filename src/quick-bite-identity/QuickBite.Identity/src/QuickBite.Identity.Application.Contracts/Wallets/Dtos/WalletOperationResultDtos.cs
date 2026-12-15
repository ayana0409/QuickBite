using System;

namespace QuickBite.Identity.Wallets.Dtos;

public class WalletSingleOperationResultDto
{
    public Guid? TransactionId { get; set; }
    public bool IsIdempotentReplay { get; set; }
    public Guid UserId { get; set; }
    public WalletAssetType AssetType { get; set; }
    public WalletTransactionType TransactionType { get; set; }
    public WalletTransactionDirection Direction { get; set; }
    public decimal Amount { get; set; }
    public decimal? AppliedConversionRate { get; set; }
    public decimal CreditBalanceAfter { get; set; }
    public long PointBalanceAfter { get; set; }
    public string? ClientId { get; set; }
    public string? ReferenceType { get; set; }
    public string? ReferenceId { get; set; }
    public DateTime CreationTime { get; set; }
}

public class WalletCombinedDeductResultDto
{
    public Guid CorrelationBatchId { get; set; }
    public bool IsIdempotentReplay { get; set; }
    public Guid UserId { get; set; }
    public decimal CreditDeducted { get; set; }
    public long PointsDeducted { get; set; }
    public Guid? CreditTransactionId { get; set; }
    public Guid? PointTransactionId { get; set; }
    public decimal CreditBalanceAfter { get; set; }
    public long PointBalanceAfter { get; set; }
    public string? ClientId { get; set; }
    public DateTime CreationTime { get; set; }
}

public class WalletConversionResultDto
{
    public Guid CorrelationBatchId { get; set; }
    public bool IsIdempotentReplay { get; set; }
    public WalletConversionDirection Direction { get; set; }
    public decimal AppliedRate { get; set; }
    public decimal CreditDeducted { get; set; }
    public decimal CreditAdded { get; set; }
    public long PointsDeducted { get; set; }
    public long PointsAdded { get; set; }
    public decimal CreditBalanceAfter { get; set; }
    public long PointBalanceAfter { get; set; }
    public Guid DebitTransactionId { get; set; }
    public Guid CreditTransactionId { get; set; }
    public DateTime CreationTime { get; set; }
}
