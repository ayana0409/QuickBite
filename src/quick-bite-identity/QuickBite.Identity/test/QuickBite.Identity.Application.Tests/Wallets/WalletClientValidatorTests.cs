using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Memory;
using NSubstitute;
using OpenIddict.Abstractions;
using Shouldly;
using Volo.Abp;
using Volo.Abp.OpenIddict.Applications;
using Volo.Abp.Security.Claims;
using Xunit;

namespace QuickBite.Identity.Wallets;

public class WalletClientValidatorTests
{
    private static WalletClientValidator CreateValidator(
        IOpenIddictApplicationRepository repository,
        IMemoryCache? memoryCache = null)
    {
        return new WalletClientValidator(
            repository,
            memoryCache ?? new MemoryCache(new MemoryCacheOptions()));
    }

    private static ClaimsPrincipal CreateClientCredentialsPrincipal(
        string clientId,
        params string[] scopes)
    {
        var claims = new System.Collections.Generic.List<Claim>
        {
            new("client_id", clientId),
            new("sub", clientId)
        };

        foreach (var scope in scopes)
        {
            claims.Add(new Claim("oi_scp", scope));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer"));
    }

    [Fact]
    public async Task ValidateConfidentialWalletClientAsync_Should_Pass_For_Confidential_Client_With_Secret_And_Wallet_Scope()
    {
        var repo = Substitute.For<IOpenIddictApplicationRepository>();
        var app = new OpenIddictApplication(Guid.NewGuid())
        {
            ClientId = "quickbite_wallet_service",
            ClientType = OpenIddictConstants.ClientTypes.Confidential,
            ClientSecret = "hashed-secret-value"
        };

        repo.FindByClientIdAsync("quickbite_wallet_service", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<OpenIddictApplication?>(app));

        var validator = CreateValidator(repo);
        var principal = CreateClientCredentialsPrincipal("quickbite_wallet_service", WalletConsts.ScopeName);

        await Should.NotThrowAsync(() => validator.ValidateConfidentialWalletClientAsync(principal));
    }

    [Theory]
    [InlineData("Identity")]
    [InlineData("MiAcLocal")]
    public async Task ValidateConfidentialWalletClientAsync_Should_Reject_When_Wallet_Scope_Is_Missing(string otherScope)
    {
        var repo = Substitute.For<IOpenIddictApplicationRepository>();
        var validator = CreateValidator(repo);
        var principal = CreateClientCredentialsPrincipal("quickbite_wallet_service", otherScope);

        var ex = await Should.ThrowAsync<BusinessException>(() =>
            validator.ValidateConfidentialWalletClientAsync(principal));

        ex.Code.ShouldBe(IdentityDomainErrorCodes.MissingWalletScope);
    }

    [Theory]
    [InlineData(OpenIddictConstants.ClientTypes.Public, "some-secret")]
    [InlineData(OpenIddictConstants.ClientTypes.Confidential, null)]
    [InlineData(OpenIddictConstants.ClientTypes.Confidential, "")]
    public async Task ValidateConfidentialWalletClientAsync_Should_Reject_Public_Or_Secretless_Client(
        string clientType,
        string? clientSecret)
    {
        var repo = Substitute.For<IOpenIddictApplicationRepository>();
        var app = new OpenIddictApplication(Guid.NewGuid())
        {
            ClientId = "public_client",
            ClientType = clientType,
            ClientSecret = clientSecret
        };

        repo.FindByClientIdAsync("public_client", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<OpenIddictApplication?>(app));

        var validator = CreateValidator(repo);
        var principal = CreateClientCredentialsPrincipal("public_client", WalletConsts.ScopeName);

        var ex = await Should.ThrowAsync<BusinessException>(() =>
            validator.ValidateConfidentialWalletClientAsync(principal));

        ex.Code.ShouldBe(IdentityDomainErrorCodes.ConfidentialWalletClientRequired);
    }

    [Fact]
    public async Task ValidateConfidentialWalletClientAsync_Should_Reject_EndUser_Browser_Token()
    {
        var repo = Substitute.For<IOpenIddictApplicationRepository>();
        var validator = CreateValidator(repo);

        var userPrincipal = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim("client_id", "quickbite_wallet_service"),
            new Claim(AbpClaimTypes.UserId, Guid.NewGuid().ToString("D")),
            new Claim("sub", Guid.NewGuid().ToString("D")),
            new Claim("oi_scp", WalletConsts.ScopeName)
        }, "Bearer"));

        var ex = await Should.ThrowAsync<BusinessException>(() =>
            validator.ValidateConfidentialWalletClientAsync(userPrincipal));

        ex.Code.ShouldBe(IdentityDomainErrorCodes.ConfidentialWalletClientRequired);
    }

    [Fact]
    public async Task ValidateConfidentialWalletClientAsync_Should_Reject_Unregistered_Client()
    {
        var repo = Substitute.For<IOpenIddictApplicationRepository>();
        repo.FindByClientIdAsync("ghost_client", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<OpenIddictApplication?>(null));

        var validator = CreateValidator(repo);
        var principal = CreateClientCredentialsPrincipal("ghost_client", WalletConsts.ScopeName);

        var ex = await Should.ThrowAsync<BusinessException>(() =>
            validator.ValidateConfidentialWalletClientAsync(principal));

        ex.Code.ShouldBe(IdentityDomainErrorCodes.ConfidentialWalletClientRequired);
    }
}
