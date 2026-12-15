namespace QuickBite.Identity.Settings;

public static class IdentitySettings
{
    private const string Prefix = "Identity";
    public const string WalletPrefix = Prefix + ".Wallet";

    // Wallet conversion rates and direction toggles
    public const string EnableCreditToPoint = WalletPrefix + ".EnableCreditToPoint";
    public const string CreditToPointRate = WalletPrefix + ".CreditToPointRate";
    public const string EnablePointToCredit = WalletPrefix + ".EnablePointToCredit";
    public const string PointToCreditRate = WalletPrefix + ".PointToCreditRate";

    // Wallet single-operation safety limits
    public const string MaxSingleCreditTopUp = WalletPrefix + ".MaxSingleCreditTopUp";
    public const string MaxSingleCreditDeduct = WalletPrefix + ".MaxSingleCreditDeduct";
    public const string MaxSingleConversionCredit = WalletPrefix + ".MaxSingleConversionCredit";
    public const string MaxSinglePointOperation = WalletPrefix + ".MaxSinglePointOperation";
}
