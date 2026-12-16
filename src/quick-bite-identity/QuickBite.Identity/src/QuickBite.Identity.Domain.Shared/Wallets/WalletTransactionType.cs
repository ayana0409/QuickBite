namespace QuickBite.Identity.Wallets;

/// <summary>
/// Categorizes the business purpose of an immutable wallet ledger entry.
/// </summary>
public enum WalletTransactionType : short
{
    /// <summary>Credit deposit confirmed from a payment provider.</summary>
    TopUp = 1,

    /// <summary>Balance deduction for checkout or service usage.</summary>
    Deduct = 2,

    /// <summary>Partial or full refund strictly linked to an original Deduct transaction.</summary>
    Refund = 3,

    /// <summary>Loyalty point reward granted directly or calculated from order spend.</summary>
    Reward = 4,

    /// <summary>Debit leg of an internal Credit-Point conversion.</summary>
    ConvertOut = 5,

    /// <summary>Credit leg of an internal Credit-Point conversion.</summary>
    ConvertIn = 6,

    /// <summary>Manual positive or negative adjustment performed by a system administrator.</summary>
    AdminAdjust = 7,

    /// <summary>Welcome credit or point bonus granted upon new account creation.</summary>
    WelcomeBonus = 8
}
