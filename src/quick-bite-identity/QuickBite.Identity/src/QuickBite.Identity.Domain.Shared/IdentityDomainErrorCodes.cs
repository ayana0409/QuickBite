namespace QuickBite.Identity;

public static class IdentityDomainErrorCodes
{
    /* You can add your business exception error codes here, as constants */

    // Wallet business and security error codes
    public const string WalletUserNotFound = "Identity:Wallet:0001";
    public const string WalletUserInactive = "Identity:Wallet:0002";
    public const string WalletFrozen = "Identity:Wallet:0003";
    public const string InsufficientCredit = "Identity:Wallet:0004";
    public const string InsufficientPoints = "Identity:Wallet:0005";
    public const string InvalidAmount = "Identity:Wallet:0006";
    public const string AmountExceedsLimit = "Identity:Wallet:0007";
    public const string MissingIdempotencyKey = "Identity:Wallet:0008";
    public const string IdempotencyPayloadMismatch = "Identity:Wallet:0009";
    public const string OriginalTransactionNotFound = "Identity:Wallet:0010";
    public const string InvalidRefundTarget = "Identity:Wallet:0011";
    public const string RefundExceedsOriginalAmount = "Identity:Wallet:0012";
    public const string ConversionDirectionDisabled = "Identity:Wallet:0013";
    public const string BelowMinimumConversionUnit = "Identity:Wallet:0014";
    public const string InvalidConversionRate = "Identity:Wallet:0015";
    public const string MissingWalletScope = "Identity:Wallet:0016";
    public const string ConfidentialWalletClientRequired = "Identity:Wallet:0017";
}
