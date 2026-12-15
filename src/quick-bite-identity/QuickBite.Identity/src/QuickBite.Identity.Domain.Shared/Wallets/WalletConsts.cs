namespace QuickBite.Identity.Wallets;

/// <summary>
/// Shared constants and validation constraints for wallet entities, headers, and OAuth2 scope enforcement.
/// </summary>
public static class WalletConsts
{
    /// <summary>OAuth2 scope required on confidential client tokens invoking wallet mutation endpoints.</summary>
    public const string ScopeName = "Wallet";

    /// <summary>Default ISO currency code for monetary wallet credits.</summary>
    public const string DefaultCurrency = "VND";

    /// <summary>HTTP request header carrying the mandatory idempotency key for mutating wallet operations.</summary>
    public const string IdempotencyKeyHeaderName = "Idempotency-Key";

    /// <summary>Allowed pattern for idempotency keys (8 to 128 URL-safe characters).</summary>
    public const string IdempotencyKeyPattern = "^[A-Za-z0-9._:-]{8,128}$";

    public const int MaxCurrencyLength = 8;
    public const int MaxFreezeReasonLength = 256;
    public const int MaxIdempotencyKeyLength = 128;
    public const int MaxActorScopeKeyLength = 128;
    public const int MaxRequestHashLength = 64;
    public const int MaxClientIdLength = 64;
    public const int MaxReferenceTypeLength = 64;
    public const int MaxReferenceIdLength = 128;
    public const int MaxReasonLength = 512;
    public const int MinAdminReasonLength = 10;
}
