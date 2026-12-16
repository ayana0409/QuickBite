using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using QuickBite.Identity.Menus;
using QuickBite.Identity.Permissions;
using QuickBite.Identity.Wallets;
using QuickBite.Identity.Wallets.Dtos;
using QuickBite.Identity.Web.Pages.Wallets;
using Shouldly;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AspNetCore.Mvc.UI.Alerts;
using Volo.Abp.Authorization;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Security.Claims;
using Xunit;

namespace QuickBite.Identity.Pages;

public class WalletPages_Tests
{
    private static IAbpLazyServiceProvider CreateLazyServiceProvider(params string[] grantedPermissions)
    {
        var granted = new HashSet<string>(grantedPermissions, StringComparer.OrdinalIgnoreCase);

        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(AbpClaimTypes.UserId, Guid.NewGuid().ToString("D"))
        }, "TestAuth"));

        var principalAccessor = Substitute.For<ICurrentPrincipalAccessor>();
        principalAccessor.Principal.Returns(principal);

        IAbpAuthorizationService authService = new IdentityMenuContributorTests.FakeAbpAuthorizationService(principal, grantedPermissions);

        var alertManager = Substitute.For<IAlertManager>();
        alertManager.Alerts.Returns(new AlertList());

        var lazyProvider = Substitute.For<IAbpLazyServiceProvider>();
        lazyProvider.LazyGetRequiredService<IAuthorizationService>().Returns(authService);
        lazyProvider.LazyGetService<IAuthorizationService>().Returns(authService);
        lazyProvider.LazyGetRequiredService<ICurrentPrincipalAccessor>().Returns(principalAccessor);
        lazyProvider.LazyGetService<ICurrentPrincipalAccessor>().Returns(principalAccessor);
        lazyProvider.LazyGetRequiredService<IAlertManager>().Returns(alertManager);
        lazyProvider.LazyGetService<IAlertManager>().Returns(alertManager);

        return lazyProvider;
    }

    [Fact]
    public async Task Wallets_IndexModel_Should_Load_Wallets_And_Respect_ManageSettings_Permission()
    {
        var walletAppService = Substitute.For<IWalletAppService>();
        walletAppService.GetWalletListAsync(Arg.Any<GetWalletListInput>())
            .Returns(Task.FromResult(new PagedResultDto<UserWalletSummaryDto>(
                1,
                new List<UserWalletSummaryDto>
                {
                    new()
                    {
                        UserId = Guid.NewGuid(),
                        UserName = "testuser",
                        Email = "test@quickbite.vn",
                        CreditBalance = 200_000m,
                        PointBalance = 2,
                        Status = WalletStatus.Active
                    }
                })));

        var modelWithoutSettings = new QuickBite.Identity.Web.Pages.Wallets.IndexModel(walletAppService)
        {
            LazyServiceProvider = CreateLazyServiceProvider(WalletPermissions.View)
        };
        await modelWithoutSettings.OnGetAsync();
        modelWithoutSettings.CanManageSettings.ShouldBeFalse();
        modelWithoutSettings.Items.Count.ShouldBe(1);

        var modelWithSettings = new QuickBite.Identity.Web.Pages.Wallets.IndexModel(walletAppService)
        {
            LazyServiceProvider = CreateLazyServiceProvider(WalletPermissions.View, WalletPermissions.ManageSettings)
        };
        await modelWithSettings.OnGetAsync();
        modelWithSettings.CanManageSettings.ShouldBeTrue();
    }

    [Fact]
    public async Task Wallets_DetailModel_Should_Enforce_ManageStatus_Permission_On_Freeze()
    {
        var userId = Guid.NewGuid();
        var walletAppService = Substitute.For<IWalletAppService>();

        var unauthorizedModel = new DetailModel(walletAppService)
        {
            UserId = userId,
            StatusInput = new UpdateWalletStatusInputDto { Status = WalletStatus.Frozen, Reason = "Risk hold" },
            LazyServiceProvider = CreateLazyServiceProvider(WalletPermissions.View)
        };

        await Should.ThrowAsync<AbpAuthorizationException>(() => unauthorizedModel.OnPostUpdateStatusAsync());
        await walletAppService.DidNotReceive().UpdateWalletStatusAsync(Arg.Any<Guid>(), Arg.Any<UpdateWalletStatusInputDto>());

        var authorizedModel = new DetailModel(walletAppService)
        {
            UserId = userId,
            StatusInput = new UpdateWalletStatusInputDto { Status = WalletStatus.Frozen, Reason = "Risk hold" },
            LazyServiceProvider = CreateLazyServiceProvider(WalletPermissions.View, WalletPermissions.ManageStatus)
        };

        var result = await authorizedModel.OnPostUpdateStatusAsync();
        result.ShouldBeOfType<RedirectToPageResult>();
        await walletAppService.Received(1).UpdateWalletStatusAsync(userId, authorizedModel.StatusInput);
    }

    [Fact]
    public async Task Wallets_DetailModel_Should_Enforce_AdminAdjust_Permission_And_Generate_IdempotencyKey()
    {
        var userId = Guid.NewGuid();
        var walletAppService = Substitute.For<IWalletAppService>();
        walletAppService.AdminAdjustAsync(Arg.Any<Guid>(), Arg.Any<AdminAdjustWalletInputDto>(), Arg.Any<string>())
            .Returns(Task.FromResult(new WalletSingleOperationResultDto { UserId = userId }));

        var unauthorizedModel = new DetailModel(walletAppService)
        {
            UserId = userId,
            AdjustInput = new AdminAdjustWalletInputDto
            {
                AssetType = WalletAssetType.Credit,
                Direction = WalletTransactionDirection.In,
                Amount = 50_000m,
                Reason = "Compensation for order issue"
            },
            LazyServiceProvider = CreateLazyServiceProvider(WalletPermissions.View)
        };

        await Should.ThrowAsync<AbpAuthorizationException>(() => unauthorizedModel.OnPostAdminAdjustAsync());

        var authorizedModel = new DetailModel(walletAppService)
        {
            UserId = userId,
            AdjustInput = new AdminAdjustWalletInputDto
            {
                AssetType = WalletAssetType.Credit,
                Direction = WalletTransactionDirection.In,
                Amount = 50_000m,
                Reason = "Compensation for order issue"
            },
            LazyServiceProvider = CreateLazyServiceProvider(WalletPermissions.View, WalletPermissions.AdminAdjust)
        };

        var result = await authorizedModel.OnPostAdminAdjustAsync();
        result.ShouldBeOfType<RedirectToPageResult>();
        await walletAppService.Received(1).AdminAdjustAsync(
            userId,
            authorizedModel.AdjustInput,
            Arg.Is<string>(k => k.StartsWith("admin-ui-", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Wallets_MyWalletModel_Should_Convert_PointToCredit_Only_With_Auto_IdempotencyKey()
    {
        var walletAppService = Substitute.For<IWalletAppService>();
        walletAppService.ConvertMyWalletAsync(Arg.Any<ConvertWalletAssetInputDto>(), Arg.Any<string>())
            .Returns(Task.FromResult(new WalletConversionResultDto
            {
                Direction = WalletConversionDirection.PointToCredit,
                PointsDeducted = 5L,
                CreditAdded = 500_000m
            }));

        // Even if client submits CreditToPoint, PageModel must enforce PointToCredit only.
        var model = new MyWalletModel(walletAppService)
        {
            ConvertDirection = WalletConversionDirection.CreditToPoint,
            ConvertAmount = 5m,
            LazyServiceProvider = CreateLazyServiceProvider()
        };

        var result = await model.OnPostConvertAsync();
        result.ShouldBeOfType<RedirectToPageResult>();
        await walletAppService.Received(1).ConvertMyWalletAsync(
            Arg.Is<ConvertWalletAssetInputDto>(x =>
                x.Direction == WalletConversionDirection.PointToCredit &&
                x.PointsToConvert == 5L &&
                x.CreditAmount == null),
            Arg.Is<string>(k => k.StartsWith("user-ui-", StringComparison.Ordinal)));

        // Fractional point input must be rejected without calling service.
        var invalidModel = new MyWalletModel(walletAppService)
        {
            ConvertAmount = 1.5m,
            LazyServiceProvider = CreateLazyServiceProvider()
        };

        await invalidModel.OnPostConvertAsync();
        await walletAppService.Received(1).ConvertMyWalletAsync(Arg.Any<ConvertWalletAssetInputDto>(), Arg.Any<string>());
    }

    [Fact]
    public async Task Wallets_SettingsModel_Should_Load_And_Update_Conversion_Policy()
    {
        var walletAppService = Substitute.For<IWalletAppService>();
        walletAppService.GetMyWalletAsync().Returns(Task.FromResult(new WalletDto
        {
            ConversionPolicy = new ConversionPolicyDto
            {
                EnableCreditToPoint = false,
                CreditToPointRate = 100_000m,
                EnablePointToCredit = true,
                PointToCreditRate = 100_000m,
                MaxSingleCreditTopUp = 50_000_000m,
                MaxSingleCreditDeduct = 20_000_000m,
                MaxSingleConversionCredit = 10_000_000m,
                MaxSinglePointOperation = 100_000L,
                EnableWelcomeBonus = true,
                WelcomeBonusCredit = 50_000m,
                WelcomeBonusPoints = 10L
            }
        }));

        var model = new SettingsModel(walletAppService)
        {
            LazyServiceProvider = CreateLazyServiceProvider(WalletPermissions.ManageSettings, WalletPermissions.View)
        };

        await model.OnGetAsync();
        model.CanViewWallets.ShouldBeTrue();
        model.Input.CreditToPointRate.ShouldBe(100_000m);
        model.Input.EnableWelcomeBonus.ShouldBeTrue();
        model.Input.WelcomeBonusCredit.ShouldBe(50_000m);
        model.Input.WelcomeBonusPoints.ShouldBe(10L);

        var postResult = await model.OnPostAsync();
        postResult.ShouldBeOfType<RedirectToPageResult>();
        await walletAppService.Received(1).UpdateConversionRateSettingsAsync(model.Input);
    }
}
