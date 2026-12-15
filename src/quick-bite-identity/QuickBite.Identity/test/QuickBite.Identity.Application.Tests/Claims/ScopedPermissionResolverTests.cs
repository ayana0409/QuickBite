using System;
using System.Collections.Generic;
using System.Reflection;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using NSubstitute;
using QuickBite.Identity.OpenIddict;
using Shouldly;
using Volo.Abp.Authorization.Permissions;
using Xunit;

namespace QuickBite.Identity.Claims;

public class ScopedPermissionResolverTests
{
    private static IConfiguration BuildConfiguration()
    {
        var settings = new Dictionary<string, string?>
        {
            ["OpenIddict:Scopes:0:Name"] = "Identity",
            ["OpenIddict:Scopes:0:AllowedPermissionGroups:0"] = "Identity",
            ["OpenIddict:Scopes:1:Name"] = "QuickTest",
            ["OpenIddict:Scopes:1:AllowedPermissionGroups:0"] = "QuickTest",
            ["OpenIddict:Scopes:2:Name"] = "Wallet",
            ["OpenIddict:Scopes:2:AllowedPermissionGroups:0"] = "Wallet",

            ["OpenIddict:Applications:Clients:0:ClientId"] = "QuickBite_Portal",
            ["OpenIddict:Applications:Clients:0:IncludeAbpBuiltInPermissions"] = "true",
            ["OpenIddict:Applications:Clients:0:AllowedPermissionGroups:0"] = "Catalog",
            ["OpenIddict:Applications:Clients:0:AllowedPermissionGroups:1"] = "Order",
            ["OpenIddict:Applications:Clients:0:AllowedPermissionGroups:2"] = "Identity",

            ["OpenIddict:Applications:Clients:1:ClientId"] = "quickbite_web",
            ["OpenIddict:Applications:Clients:1:IncludeAbpBuiltInPermissions"] = "false",
            ["OpenIddict:Applications:Clients:1:AllowedPermissionGroups:0"] = "Catalog",
            ["OpenIddict:Applications:Clients:1:AllowedPermissionGroups:1"] = "Order",

            ["OpenIddict:Applications:Clients:2:ClientId"] = "QuickTest",
            ["OpenIddict:Applications:Clients:2:IncludeAbpBuiltInPermissions"] = "false",
            ["OpenIddict:Applications:Clients:2:AllowedPermissionGroups:0"] = "QuickTest"
        };

        return new ConfigurationBuilder()
            .AddInMemoryCollection(settings)
            .Build();
    }

    private static PermissionGroupDefinition CreateGroup(string name, params string[] permissionNames)
    {
        // PermissionGroupDefinition constructor is protected internal in ABP
        var ctor = typeof(PermissionGroupDefinition).GetConstructor(
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
            binder: null,
            new[] { typeof(string), typeof(Volo.Abp.Localization.ILocalizableString) },
            modifiers: null)!;

        var group = (PermissionGroupDefinition)ctor.Invoke(new object?[] { name, null });
        foreach (var permName in permissionNames)
        {
            group.AddPermission(permName);
        }

        return group;
    }

    private static IReadOnlyList<PermissionGroupDefinition> BuildSampleGroups()
    {
        return new List<PermissionGroupDefinition>
        {
            CreateGroup("Catalog", "Catalog.Restaurants", "Catalog.Restaurants.View", "Catalog.Restaurants.Create"),
            CreateGroup("Order", "Order.Orders", "Order.Orders.Create"),
            CreateGroup("Identity", "Identity.Users", "Identity.Users.View"),
            CreateGroup("QuickTest", "QuickTest.Exams", "QuickTest.Exams.Run"),
            CreateGroup("Wallet", "Wallet.Credits.TopUp", "Wallet.Credits.Deduct", "Wallet.Points.Reward"),
            CreateGroup("AbpIdentity", "AbpIdentity.Users", "AbpIdentity.Users.Create")
        };
    }

    private static ScopedPermissionResolver CreateResolver(
        IPermissionChecker permissionChecker,
        OpenIddictTokenOptimizationOptions? options = null)
    {
        var definitionManager = Substitute.For<IPermissionDefinitionManager>();
        definitionManager.GetGroupsAsync().Returns(Task.FromResult(BuildSampleGroups()));

        return new ScopedPermissionResolver(
            definitionManager,
            permissionChecker,
            BuildConfiguration(),
            Options.Create(options ?? new OpenIddictTokenOptimizationOptions()));
    }

    private static IPermissionChecker CreateGrantAllChecker()
    {
        var checker = Substitute.For<IPermissionChecker>();
        checker.IsGrantedAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<string[]>())
            .Returns(callInfo =>
            {
                var names = callInfo.ArgAt<string[]>(1);
                var result = new MultiplePermissionGrantResult(names, PermissionGrantResult.Granted);
                return Task.FromResult(result);
            });
        return checker;
    }

    private static ClaimsPrincipal CreatePrincipal(string stamp = "stamp-1")
    {
        return new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim("sub", "user-123"),
            new Claim("AspNet.Identity.SecurityStamp", stamp)
        }, "TestAuth"));
    }

    [Fact]
    public async Task ResolveAsync_Should_Prioritize_Specific_Scope_Over_Identity_Scope()
    {
        var resolver = CreateResolver(CreateGrantAllChecker());

        var result = await resolver.ResolveAsync(
            CreatePrincipal(),
            clientId: "QuickTest",
            scopes: new[] { "openid", "Identity", "QuickTest" });

        result.GrantedPermissions.ShouldBe(new[] { "QuickTest.Exams", "QuickTest.Exams.Run" });
    }

    [Fact]
    public async Task ResolveAsync_Should_Fallback_To_ClientId_When_Only_Identity_Scope_Requested()
    {
        var resolver = CreateResolver(CreateGrantAllChecker());

        var result = await resolver.ResolveAsync(
            CreatePrincipal(),
            clientId: "QuickBite_Portal",
            scopes: new[] { "openid", "profile", "Identity" });

        result.GrantedPermissions.ShouldContain("Catalog.Restaurants.View");
        result.GrantedPermissions.ShouldContain("Order.Orders.Create");
        result.GrantedPermissions.ShouldContain("Identity.Users.View");
        result.GrantedPermissions.ShouldContain("AbpIdentity.Users.Create");
        result.GrantedPermissions.ShouldNotContain("QuickTest.Exams.Run");
    }

    [Fact]
    public async Task ResolveAsync_Should_Exclude_Abp_BuiltIn_Groups_For_Non_Portal_Clients()
    {
        var resolver = CreateResolver(CreateGrantAllChecker());

        var result = await resolver.ResolveAsync(
            CreatePrincipal(),
            clientId: "quickbite_web",
            scopes: new[] { "openid", "Identity" });

        result.GrantedPermissions.ShouldContain("Catalog.Restaurants.View");
        result.GrantedPermissions.ShouldContain("Order.Orders.Create");
        result.GrantedPermissions.ShouldNotContain("AbpIdentity.Users");
        result.GrantedPermissions.ShouldNotContain("AbpIdentity.Users.Create");
    }

    [Fact]
    public async Task ResolveAsync_Should_Set_IsOverage_And_Compute_Deterministic_Pver_When_Exceeding_Threshold()
    {
        var resolver = CreateResolver(
            CreateGrantAllChecker(),
            new OpenIddictTokenOptimizationOptions { DefaultMaxInlinePermissions = 2 });

        var result1 = await resolver.ResolveAsync(
            CreatePrincipal("stamp-A"),
            clientId: "quickbite_web",
            scopes: new[] { "Identity" });

        var result2 = await resolver.ResolveAsync(
            CreatePrincipal("stamp-B"),
            clientId: "quickbite_web",
            scopes: new[] { "Identity" });

        result1.IsOverage.ShouldBeTrue();
        result1.PermissionVersion.Length.ShouldBe(8);
        result1.PermissionVersion.ShouldNotBe(result2.PermissionVersion);
    }

    [Fact]
    public async Task ResolveAsync_Should_Apply_GroupFilter_When_Specified()
    {
        var resolver = CreateResolver(CreateGrantAllChecker());

        var result = await resolver.ResolveAsync(
            CreatePrincipal(),
            clientId: "QuickBite_Portal",
            scopes: new[] { "Identity" },
            groupFilter: "Catalog");

        result.GrantedPermissions.ShouldBe(new[]
        {
            "Catalog.Restaurants",
            "Catalog.Restaurants.Create",
            "Catalog.Restaurants.View"
        });
    }

    [Fact]
    public async Task ResolveAsync_Should_Call_PermissionChecker_In_Single_Batch()
    {
        var checker = CreateGrantAllChecker();
        var resolver = CreateResolver(checker);

        await resolver.ResolveAsync(
            CreatePrincipal(),
            clientId: "QuickBite_Portal",
            scopes: new[] { "Identity" });

        await checker.Received(1).IsGrantedAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<string[]>());
        await checker.DidNotReceive().IsGrantedAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<string>());
    }

    [Fact]
    public async Task ResolveAsync_Should_Isolate_Wallet_Permissions_To_Wallet_Scope()
    {
        var resolver = CreateResolver(CreateGrantAllChecker());

        var identityResult = await resolver.ResolveAsync(
            CreatePrincipal(),
            clientId: "QuickBite_Portal",
            scopes: new[] { "openid", "Identity" });

        identityResult.GrantedPermissions.ShouldNotContain("Wallet.Credits.TopUp");
        identityResult.GrantedPermissions.ShouldNotContain("Wallet.Credits.Deduct");

        var quickTestResult = await resolver.ResolveAsync(
            CreatePrincipal(),
            clientId: "QuickTest",
            scopes: new[] { "QuickTest" });

        quickTestResult.GrantedPermissions.ShouldNotContain("Wallet.Credits.TopUp");

        var walletResult = await resolver.ResolveAsync(
            CreatePrincipal(),
            clientId: "quickbite_wallet_service",
            scopes: new[] { "Wallet" });

        walletResult.GrantedPermissions.ShouldBe(new[]
        {
            "Wallet.Credits.Deduct",
            "Wallet.Credits.TopUp",
            "Wallet.Points.Reward"
        });
    }
}
