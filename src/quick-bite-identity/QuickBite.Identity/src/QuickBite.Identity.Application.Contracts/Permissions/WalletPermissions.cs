namespace QuickBite.Identity.Permissions;

/// <summary>
/// Defines permission constants under the isolated "Wallet" permission group,
/// protected by the OAuth2 "Wallet" scope for confidential service clients.
/// </summary>
public static class WalletPermissions
{
    public const string GroupName = "Wallet";

    public const string Default = GroupName;
    public const string View = GroupName + ".View";
    public const string TopUp = GroupName + ".TopUp";
    public const string RewardPoints = GroupName + ".RewardPoints";
    public const string Deduct = GroupName + ".Deduct";
    public const string Refund = GroupName + ".Refund";
    public const string AdminAdjust = GroupName + ".AdminAdjust";
    public const string ManageStatus = GroupName + ".ManageStatus";
    public const string ManageSettings = GroupName + ".ManageSettings";
}
