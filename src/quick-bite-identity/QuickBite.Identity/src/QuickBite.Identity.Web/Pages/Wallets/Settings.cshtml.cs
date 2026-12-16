using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QuickBite.Identity.Permissions;
using QuickBite.Identity.Wallets;
using QuickBite.Identity.Wallets.Dtos;
using Volo.Abp.AspNetCore.Mvc.UI.RazorPages;

namespace QuickBite.Identity.Web.Pages.Wallets;

[Authorize(WalletPermissions.ManageSettings)]
public class SettingsModel : AbpPageModel
{
    private readonly IWalletAppService _walletAppService;

    public SettingsModel(IWalletAppService walletAppService)
    {
        _walletAppService = walletAppService;
    }

    [BindProperty]
    public UpdateConversionRateSettingsDto Input { get; set; } = new();

    public bool CanViewWallets { get; private set; }

    public async Task OnGetAsync()
    {
        CanViewWallets = await AuthorizationService.IsGrantedAsync(WalletPermissions.View);
        var quote = await _walletAppService.GetMyWalletAsync();
        var policy = quote.ConversionPolicy;

        Input = new UpdateConversionRateSettingsDto
        {
            EnableCreditToPoint = policy.EnableCreditToPoint,
            CreditToPointRate = policy.CreditToPointRate,
            EnablePointToCredit = policy.EnablePointToCredit,
            PointToCreditRate = policy.PointToCreditRate,
            MaxSingleCreditTopUp = policy.MaxSingleCreditTopUp,
            MaxSingleCreditDeduct = policy.MaxSingleCreditDeduct,
            MaxSingleConversionCredit = policy.MaxSingleConversionCredit,
            MaxSinglePointOperation = policy.MaxSinglePointOperation,
            EnableWelcomeBonus = policy.EnableWelcomeBonus,
            WelcomeBonusCredit = policy.WelcomeBonusCredit,
            WelcomeBonusPoints = policy.WelcomeBonusPoints
        };
    }

    public async Task<IActionResult> OnPostAsync()
    {
        CanViewWallets = await AuthorizationService.IsGrantedAsync(WalletPermissions.View);

        if (!ModelState.IsValid)
        {
            return Page();
        }

        try
        {
            await _walletAppService.UpdateConversionRateSettingsAsync(Input);
            Alerts.Success("Wallet conversion rates and safety limits updated.");
            return RedirectToPage();
        }
        catch (Exception ex)
        {
            Alerts.Danger(ex.Message ?? "Failed to update wallet settings.");
            return Page();
        }
    }
}
