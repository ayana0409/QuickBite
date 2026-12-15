using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

namespace QuickBite.Identity.Wallets;

/// <summary>
/// Validates that an incoming wallet mutation request is authenticated as a confidential
/// OpenIddict client carrying the required "Wallet" OAuth2 scope.
/// </summary>
public interface IWalletClientValidator
{
    Task ValidateConfidentialWalletClientAsync(
        ClaimsPrincipal principal,
        CancellationToken cancellationToken = default);
}
