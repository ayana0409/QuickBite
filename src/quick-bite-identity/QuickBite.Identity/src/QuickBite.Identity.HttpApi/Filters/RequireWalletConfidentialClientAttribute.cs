using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using QuickBite.Identity.Wallets;

namespace QuickBite.Identity.Filters;

/// <summary>
/// Enforces confidential OpenIddict client and "Wallet" scope validation via <see cref="IWalletClientValidator"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequireWalletConfidentialClientAttribute : TypeFilterAttribute
{
    public RequireWalletConfidentialClientAttribute()
        : base(typeof(WalletConfidentialClientAuthorizationFilter))
    {
    }
}

public sealed class WalletConfidentialClientAuthorizationFilter : IAsyncAuthorizationFilter
{
    private readonly IWalletClientValidator _walletClientValidator;

    public WalletConfidentialClientAuthorizationFilter(IWalletClientValidator walletClientValidator)
    {
        _walletClientValidator = walletClientValidator;
    }

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        await _walletClientValidator.ValidateConfidentialWalletClientAsync(
            context.HttpContext.User,
            context.HttpContext.RequestAborted);
    }
}
