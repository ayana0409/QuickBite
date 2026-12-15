namespace QuickBite.Identity.Wallets;

/// <summary>
/// Determines how loyalty points are computed when rewarding a user.
/// </summary>
public enum RewardPointsMode : short
{
    /// <summary>Grants an explicit whole number of points directly.</summary>
    Direct = 1,

    /// <summary>Calculates points from a monetary spend amount using floor(spendAmount / CreditToPointRate).</summary>
    FromSpend = 2
}
