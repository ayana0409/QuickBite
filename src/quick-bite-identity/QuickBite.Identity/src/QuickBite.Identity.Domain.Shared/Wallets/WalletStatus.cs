namespace QuickBite.Identity.Wallets;

/// <summary>
/// Represents the operational state of a user's unified wallet.
/// </summary>
public enum WalletStatus : short
{
    /// <summary>Wallet is active and allows all authorized operations.</summary>
    Active = 1,

    /// <summary>Wallet is frozen; deductions and conversions are blocked while refunds remain controlled.</summary>
    Frozen = 2
}
