using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Localization;
using NSubstitute;
using QuickBite.Identity.Localization;
using QuickBite.Identity.Permissions;
using QuickBite.Identity.Web.Menus;
using Shouldly;
using Volo.Abp.Authorization;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Security.Claims;
using Volo.Abp.UI.Navigation;
using Volo.Abp.Users;
using Xunit;
using AbpIdentityPermissions = Volo.Abp.Identity.IdentityPermissions;

namespace QuickBite.Identity.Menus;

public class IdentityMenuContributorTests
{
    internal sealed class FakeAbpAuthorizationService : IAbpAuthorizationService
    {
        private readonly HashSet<string> _granted;

        public FakeAbpAuthorizationService(ClaimsPrincipal principal, IEnumerable<string> grantedPermissions)
        {
            CurrentPrincipal = principal;
            ServiceProvider = Substitute.For<IServiceProvider>();
            _granted = new HashSet<string>(grantedPermissions, StringComparer.OrdinalIgnoreCase);
        }

        public ClaimsPrincipal CurrentPrincipal { get; }
        public IServiceProvider ServiceProvider { get; }

        public Task<AuthorizationResult> AuthorizeAsync(
            ClaimsPrincipal user,
            object? resource,
            IEnumerable<IAuthorizationRequirement> requirements)
        {
            foreach (var req in requirements)
            {
                if (req is PermissionRequirement perm && _granted.Contains(perm.PermissionName))
                {
                    return Task.FromResult(AuthorizationResult.Success());
                }
            }

            return Task.FromResult(AuthorizationResult.Failed());
        }

        public Task<AuthorizationResult> AuthorizeAsync(
            ClaimsPrincipal user,
            object? resource,
            string policyName)
        {
            return Task.FromResult(_granted.Contains(policyName)
                ? AuthorizationResult.Success()
                : AuthorizationResult.Failed());
        }
    }
    private static MenuConfigurationContext CreateContext(
        bool isAuthenticated,
        params string[] grantedPermissions)
    {
        var grantedSet = new HashSet<string>(grantedPermissions, StringComparer.OrdinalIgnoreCase);

        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.IsAuthenticated.Returns(isAuthenticated);
        currentUser.Id.Returns(isAuthenticated ? Guid.NewGuid() : null);
        currentUser.UserName.Returns(isAuthenticated ? "operator" : null);

        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            isAuthenticated ? new[] { new Claim(AbpClaimTypes.UserId, Guid.NewGuid().ToString("D")) } : Array.Empty<Claim>(),
            isAuthenticated ? "TestAuth" : null));

        var principalAccessor = Substitute.For<ICurrentPrincipalAccessor>();
        principalAccessor.Principal.Returns(principal);

        IAbpAuthorizationService authService = new FakeAbpAuthorizationService(principal, grantedPermissions);

        var localizer = Substitute.For<IStringLocalizer<IdentityResource>>();
        localizer[Arg.Any<string>()].Returns(callInfo => new LocalizedString(callInfo.Arg<string>(), callInfo.Arg<string>()));

        var localizerFactory = Substitute.For<IStringLocalizerFactory>();
        localizerFactory.Create(typeof(IdentityResource)).Returns(localizer);

        var configuration = new ConfigurationBuilder().Build();

        var lazyProvider = Substitute.For<IAbpLazyServiceProvider>();
        lazyProvider.LazyGetRequiredService<IAuthorizationService>().Returns(authService);
        lazyProvider.LazyGetService<IAuthorizationService>().Returns(authService);
        lazyProvider.LazyGetRequiredService<IStringLocalizerFactory>().Returns(localizerFactory);
        lazyProvider.LazyGetService<IStringLocalizerFactory>().Returns(localizerFactory);
        lazyProvider.LazyGetRequiredService<ICurrentUser>().Returns(currentUser);
        lazyProvider.LazyGetRequiredService<IConfiguration>().Returns(configuration);

        var serviceProvider = Substitute.For<IServiceProvider>();
        serviceProvider.GetService(typeof(IAbpLazyServiceProvider)).Returns(lazyProvider);
        serviceProvider.GetService(typeof(ICurrentUser)).Returns(currentUser);
        serviceProvider.GetService(typeof(ICurrentPrincipalAccessor)).Returns(principalAccessor);
        serviceProvider.GetService(typeof(IAuthorizationService)).Returns(authService);
        serviceProvider.GetService(typeof(IStringLocalizerFactory)).Returns(localizerFactory);
        serviceProvider.GetService(typeof(IConfiguration)).Returns(configuration);

        var menu = new ApplicationMenu(StandardMenus.Main);
        menu.AddItem(new ApplicationMenuItem(DefaultMenuNames.Application.Main.Administration, "Administration"));

        return new MenuConfigurationContext(menu, serviceProvider);
    }

    [Fact]
    public async Task Authenticated_EndUser_Should_See_MyWallet_And_No_Admin_Items()
    {
        var contributor = new IdentityMenuContributor();
        var context = CreateContext(isAuthenticated: true);

        await contributor.ConfigureMenuAsync(context);

        context.Menu.Items.ShouldContain(x => x.Name == IdentityMenus.MyWallet);

        var admin = context.Menu.GetAdministration();
        admin.Items.ShouldNotContain(x => x.Name == IdentityMenus.Accounts);
        admin.Items.ShouldNotContain(x => x.Name == IdentityMenus.Roles);
        admin.Items.ShouldNotContain(x => x.Name == IdentityMenus.Wallets);
        admin.Items.ShouldNotContain(x => x.Name == IdentityMenus.WalletSettings);
    }

    [Fact]
    public async Task WalletView_Only_Operator_Should_See_Wallets_Without_Admin_Role()
    {
        var contributor = new IdentityMenuContributor();
        var context = CreateContext(isAuthenticated: true, WalletPermissions.View);

        await contributor.ConfigureMenuAsync(context);

        context.Menu.Items.ShouldContain(x => x.Name == IdentityMenus.MyWallet);

        var admin = context.Menu.GetAdministration();
        admin.Items.ShouldContain(x => x.Name == IdentityMenus.Wallets);
        admin.Items.ShouldNotContain(x => x.Name == IdentityMenus.Accounts);
        admin.Items.ShouldNotContain(x => x.Name == IdentityMenus.Roles);
        admin.Items.ShouldNotContain(x => x.Name == IdentityMenus.WalletSettings);
    }

    [Fact]
    public async Task WalletView_And_ManageSettings_Operator_Should_See_Wallets_And_Settings()
    {
        var contributor = new IdentityMenuContributor();
        var context = CreateContext(
            isAuthenticated: true,
            WalletPermissions.View,
            WalletPermissions.ManageSettings);

        await contributor.ConfigureMenuAsync(context);

        var admin = context.Menu.GetAdministration();
        admin.Items.ShouldContain(x => x.Name == IdentityMenus.Wallets);
        admin.Items.ShouldContain(x => x.Name == IdentityMenus.WalletSettings);
        admin.Items.ShouldNotContain(x => x.Name == IdentityMenus.Accounts);
        admin.Items.ShouldNotContain(x => x.Name == IdentityMenus.Roles);
    }

    [Fact]
    public async Task Full_Admin_Should_See_All_Management_And_Wallet_Menu_Items()
    {
        var contributor = new IdentityMenuContributor();
        var context = CreateContext(
            isAuthenticated: true,
            AbpIdentityPermissions.Users.Default,
            AbpIdentityPermissions.Roles.Default,
            WalletPermissions.View,
            WalletPermissions.ManageSettings);

        await contributor.ConfigureMenuAsync(context);

        context.Menu.Items.ShouldContain(x => x.Name == IdentityMenus.MyWallet);

        var admin = context.Menu.GetAdministration();
        admin.Items.ShouldContain(x => x.Name == IdentityMenus.Accounts);
        admin.Items.ShouldContain(x => x.Name == IdentityMenus.Roles);
        admin.Items.ShouldContain(x => x.Name == IdentityMenus.Wallets);
        admin.Items.ShouldContain(x => x.Name == IdentityMenus.WalletSettings);
    }
}
