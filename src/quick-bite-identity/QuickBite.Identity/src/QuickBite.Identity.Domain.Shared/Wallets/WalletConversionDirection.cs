namespace QuickBite.Identity.Wallets;

/// <summary>
/// Specifies the direction of an internal wallet conversion between credit and points.
/// </summary>
public enum WalletConversionDirection : short
{
    /// <summary>Converts monetary credit into whole loyalty points.</summary>
    CreditToPoint = 1,

    /// <summary>Converts loyalty points into monetary credit when enabled by settings.</summary>
    PointToCredit = 2
}
