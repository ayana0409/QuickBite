namespace QuickBite.Identity.Wallets;

/// <summary>
/// Identifies the balance asset affected by a wallet ledger entry.
/// </summary>
public enum WalletAssetType : short
{
    /// <summary>Monetary balance in VND (decimal with 2 fractional digits).</summary>
    Credit = 1,

    /// <summary>Loyalty point balance (non-negative whole number).</summary>
    Point = 2
}
