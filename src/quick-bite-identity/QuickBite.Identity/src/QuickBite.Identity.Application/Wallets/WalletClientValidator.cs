using System;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Memory;
using OpenIddict.Abstractions;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.OpenIddict.Applications;
using Volo.Abp.Security.Claims;

namespace QuickBite.Identity.Wallets;

/// <summary>
/// Enforces that balance-mutating service endpoints are only called by confidential
/// OpenIddict clients carrying the "Wallet" scope via client_credentials.
/// </summary>
public class WalletClientValidator : IWalletClientValidator, ITransientDependency
{
    private readonly IOpenIddictApplicationRepository _applicationRepository;
    private readonly IMemoryCache _memoryCache;

    public WalletClientValidator(
        IOpenIddictApplicationRepository applicationRepository,
        IMemoryCache memoryCache)
    {
        _applicationRepository = applicationRepository;
        _memoryCache = memoryCache;
    }

    public async Task ValidateConfidentialWalletClientAsync(
        ClaimsPrincipal principal,
        CancellationToken cancellationToken = default)
    {
        if (principal?.Identity?.IsAuthenticated != true)
        {
            throw new BusinessException(IdentityDomainErrorCodes.ConfidentialWalletClientRequired);
        }

        // 1. Require the dedicated "Wallet" OAuth2 scope.
        var scopes = principal.FindAll("oi_scp")
            .Select(c => c.Value)
            .Concat(principal.FindAll("scope")
                .SelectMany(c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)));

        if (!scopes.Contains(WalletConsts.ScopeName, StringComparer.OrdinalIgnoreCase))
        {
            throw new BusinessException(IdentityDomainErrorCodes.MissingWalletScope);
        }

        // 2. Reject end-user browser tokens (must be machine-to-machine client_credentials).
        var clientId = principal.FindFirst("client_id")?.Value
            ?? principal.FindFirst("azp")?.Value;

        if (string.IsNullOrWhiteSpace(clientId))
        {
            throw new BusinessException(IdentityDomainErrorCodes.ConfidentialWalletClientRequired);
        }

        var userIdClaim = principal.FindFirst(AbpClaimTypes.UserId)?.Value;
        var subClaim = principal.FindFirst("sub")?.Value ?? principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        if (!string.IsNullOrWhiteSpace(userIdClaim) ||
            (!string.IsNullOrWhiteSpace(subClaim) && !string.Equals(subClaim, clientId, StringComparison.OrdinalIgnoreCase)))
        {
            throw new BusinessException(IdentityDomainErrorCodes.ConfidentialWalletClientRequired);
        }

        // 3. Verify in OpenIddict DB (with 60s cache) that the client exists, is confidential, and has a secret.
        var cacheKey = $"wallet:confidential-client:{clientId.ToLowerInvariant()}";
        var isConfidentialWithSecret = await _memoryCache.GetOrCreateAsync(cacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(60);

            var app = await _applicationRepository.FindByClientIdAsync(clientId, cancellationToken);
            if (app == null)
            {
                return false;
            }

            return string.Equals(app.ClientType, OpenIddictConstants.ClientTypes.Confidential, StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(app.ClientSecret);
        });

        if (!isConfidentialWithSecret)
        {
            throw new BusinessException(IdentityDomainErrorCodes.ConfidentialWalletClientRequired);
        }
    }
}
