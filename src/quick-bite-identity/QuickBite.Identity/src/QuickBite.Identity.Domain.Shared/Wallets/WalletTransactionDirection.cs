namespace QuickBite.Identity.Wallets;

/// <summary>
/// Indicates whether a ledger entry increases or decreases the target asset balance.
/// </summary>
public enum WalletTransactionDirection : short
{
    /// <summary>Increases the balance (+Amount).</summary>
    In = 1,

    /// <summary>Decreases the balance (-Amount).</summary>
    Out = 2
}
