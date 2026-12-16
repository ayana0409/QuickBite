using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities.Events;
using Volo.Abp.EventBus;
using Volo.Abp.Identity;

namespace QuickBite.Identity.Wallets;

/// <summary>
/// Grants the configured one-time welcome bonus when a new active user account is created.
/// </summary>
public class WelcomeBonusUserCreatedEventHandler
    : ILocalEventHandler<EntityCreatedEventData<IdentityUser>>, ITransientDependency
{
    private readonly WalletManager _walletManager;
    private readonly ILogger<WelcomeBonusUserCreatedEventHandler> _logger;

    public WelcomeBonusUserCreatedEventHandler(
        WalletManager walletManager,
        ILogger<WelcomeBonusUserCreatedEventHandler> logger)
    {
        _walletManager = walletManager;
        _logger = logger;
    }

    public async Task HandleEventAsync(EntityCreatedEventData<IdentityUser> eventData)
    {
        var user = eventData.Entity;
        if (user == null || !user.IsActive)
        {
            return;
        }

        var result = await _walletManager.GrantWelcomeBonusAsync(user.Id);
        if (result != null && !result.IsIdempotentReplay)
        {
            _logger.LogInformation(
                "Granted welcome bonus to new user {UserId}: Credit={CreditGranted}, Points={PointsGranted}.",
                user.Id,
                result.CreditGranted,
                result.PointsGranted);
        }
    }
}
