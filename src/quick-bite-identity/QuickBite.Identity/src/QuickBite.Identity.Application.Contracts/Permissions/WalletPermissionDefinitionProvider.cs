using QuickBite.Identity.Localization;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Localization;

namespace QuickBite.Identity.Permissions;

/// <summary>
/// Registers the "Wallet" permission group with strict provider separation
/// between confidential OAuth2 clients ("C") and human administrators ("R", "U").
/// </summary>
public class WalletPermissionDefinitionProvider : PermissionDefinitionProvider
{
    public override void Define(IPermissionDefinitionContext context)
    {
        var group = context.AddGroup(WalletPermissions.GroupName, L("Permission:Wallet"));

        var root = group.AddPermission(WalletPermissions.Default, L("Permission:Wallet"));

        root.AddChild(WalletPermissions.View, L("Permission:Wallet.View"));

        // Confidential client-only permissions (OAuth2 client_credentials + "Wallet" scope)
        root.AddChild(WalletPermissions.TopUp, L("Permission:Wallet.TopUp"))
            .WithProviders(ClientPermissionValueProvider.ProviderName);

        root.AddChild(WalletPermissions.RewardPoints, L("Permission:Wallet.RewardPoints"))
            .WithProviders(ClientPermissionValueProvider.ProviderName);

        root.AddChild(WalletPermissions.Deduct, L("Permission:Wallet.Deduct"))
            .WithProviders(ClientPermissionValueProvider.ProviderName);

        root.AddChild(WalletPermissions.Refund, L("Permission:Wallet.Refund"))
            .WithProviders(ClientPermissionValueProvider.ProviderName);

        // Portal Admin-only permissions (never grantable to external OAuth2 clients)
        root.AddChild(WalletPermissions.AdminAdjust, L("Permission:Wallet.AdminAdjust"))
            .WithProviders(RolePermissionValueProvider.ProviderName, UserPermissionValueProvider.ProviderName);

        root.AddChild(WalletPermissions.ManageStatus, L("Permission:Wallet.ManageStatus"))
            .WithProviders(RolePermissionValueProvider.ProviderName, UserPermissionValueProvider.ProviderName);

        root.AddChild(WalletPermissions.ManageSettings, L("Permission:Wallet.ManageSettings"))
            .WithProviders(RolePermissionValueProvider.ProviderName, UserPermissionValueProvider.ProviderName);
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<IdentityResource>(name);
    }
}
