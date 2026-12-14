using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using QuickBite.Identity.Localization;
using QuickBite.Identity.MultiTenancy;
using QuickBite.Identity.Permissions;
using Volo.Abp.Identity.Web.Navigation;
using Volo.Abp.SettingManagement.Web.Navigation;
using Volo.Abp.UI.Navigation;
using Volo.Abp.Users;
using AbpIdentityPermissions = Volo.Abp.Identity.IdentityPermissions;

namespace QuickBite.Identity.Web.Menus;

public class IdentityMenuContributor : IMenuContributor
{
    public async Task ConfigureMenuAsync(MenuConfigurationContext context)
    {
        if (context.Menu.Name == StandardMenus.Main)
        {
            await ConfigureMainMenuAsync(context);
        }
    }

    private async Task ConfigureMainMenuAsync(MenuConfigurationContext context)
    {
        var administration = context.Menu.GetAdministration();
        var l = context.GetLocalizer<IdentityResource>();
        var currentUser = context.ServiceProvider.GetRequiredService<ICurrentUser>();
        var configuration = context.ServiceProvider.GetRequiredService<IConfiguration>();

        // Read dynamic ecosystem URLs from configuration / environment variables
        var quickBiteUrl = configuration["Ecosystem:QuickBiteUrl"] 
                           ?? Environment.GetEnvironmentVariable("ECOSYSTEM_QUICKBITE_URL") 
                           ?? "https://quickbite-wnkc.onrender.com";

        var shorterLinkUrl = configuration["Ecosystem:ShorterLinkUrl"] 
                             ?? Environment.GetEnvironmentVariable("ECOSYSTEM_SHORTERLINK_URL") 
                             ?? "https://shink.onrender.com";

        var quickTestUrl = configuration["Ecosystem:QuickTestUrl"] 
                           ?? Environment.GetEnvironmentVariable("ECOSYSTEM_QUICKTEST_URL") 
                           ?? "https://quicktest-kappa.vercel.app/";

        // Top-level menu: Ecosystem Home
        context.Menu.Items.Insert(
            0,
            new ApplicationMenuItem(
                IdentityMenus.Home,
                l["Menu:Home"] ?? "Ecosystem Portal",
                "~/",
                icon: "fas fa-atom",
                order: 0
            )
        );

        // Ecosystem Link 1: QuickBite
        context.Menu.AddItem(
            new ApplicationMenuItem(
                "QuickUniverse.QuickBite",
                "QuickBite",
                url: quickBiteUrl,
                icon: "fas fa-utensils",
                target: "_blank",
                order: 1
            )
        );

        // Ecosystem Link 2: ShorterLink
        context.Menu.AddItem(
            new ApplicationMenuItem(
                "QuickUniverse.ShorterLink",
                "ShorterLink",
                url: shorterLinkUrl,
                icon: "fas fa-link",
                target: "_blank",
                order: 2
            )
        );

        // Ecosystem Link 3: Quick Test
        context.Menu.AddItem(
            new ApplicationMenuItem(
                "QuickUniverse.QuickTest",
                "Quick Test",
                url: quickTestUrl,
                icon: "fas fa-graduation-cap",
                target: "_blank",
                order: 3
            )
        );

        // Top-level menu: My Wallet (for any authenticated user)
        if (currentUser.IsAuthenticated)
        {
            context.Menu.AddItem(
                new ApplicationMenuItem(
                    IdentityMenus.MyWallet,
                    l["Menu:MyWallet"] ?? "My Wallet",
                    "~/my-wallet",
                    icon: "fas fa-wallet",
                    order: 4
                )
            );
        }

        // Permission-based Administration menu items
        if (await context.IsGrantedAsync(AbpIdentityPermissions.Users.Default))
        {
            administration.AddItem(
                new ApplicationMenuItem(
                    IdentityMenus.Accounts,
                    l["Menu:Accounts"] ?? l["Account"],
                    "~/accounts",
                    icon: "fas fa-users",
                    order: 1
                )
            );
        }

        if (await context.IsGrantedAsync(AbpIdentityPermissions.Roles.Default))
        {
            administration.AddItem(
                new ApplicationMenuItem(
                    IdentityMenus.Roles,
                    l["Menu:Roles"] ?? l["Roles"],
                    "~/roles",
                    icon: "fas fa-user-shield",
                    order: 2
                )
            );
        }

        if (await context.IsGrantedAsync(WalletPermissions.View))
        {
            administration.AddItem(
                new ApplicationMenuItem(
                    IdentityMenus.Wallets,
                    l["Menu:Wallets"] ?? "Wallets",
                    "~/wallets",
                    icon: "fas fa-coins",
                    order: 3
                )
            );
        }

        if (await context.IsGrantedAsync(WalletPermissions.ManageSettings))
        {
            administration.AddItem(
                new ApplicationMenuItem(
                    IdentityMenus.WalletSettings,
                    l["Menu:WalletSettings"] ?? "Wallet Settings",
                    "~/wallets/settings",
                    icon: "fas fa-sliders-h",
                    order: 4
                )
            );
        }

        // Remove redundant default ABP menu items: "Identity Management" and "Setting"
        administration.Items.RemoveAll(x =>
            x.Name == IdentityMenuNames.GroupName ||
            x.Name == SettingManagementMenuNames.GroupName ||
            x.Name.Equals("SettingManagement", StringComparison.OrdinalIgnoreCase) ||
            x.Name.Equals("Setting", StringComparison.OrdinalIgnoreCase) ||
            x.Name.Equals("Settings", StringComparison.OrdinalIgnoreCase) ||
            x.Name.Equals("AbpIdentity", StringComparison.OrdinalIgnoreCase)
        );

        context.Menu.Items.RemoveAll(x =>
            x.Name == IdentityMenuNames.GroupName ||
            x.Name == SettingManagementMenuNames.GroupName ||
            x.Name.Equals("SettingManagement", StringComparison.OrdinalIgnoreCase) ||
            x.Name.Equals("Setting", StringComparison.OrdinalIgnoreCase) ||
            x.Name.Equals("Settings", StringComparison.OrdinalIgnoreCase) ||
            x.Name.Equals("AbpIdentity", StringComparison.OrdinalIgnoreCase)
        );
    }
}
