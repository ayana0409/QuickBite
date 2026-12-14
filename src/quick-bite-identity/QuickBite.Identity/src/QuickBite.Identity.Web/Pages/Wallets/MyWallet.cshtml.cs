using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QuickBite.Identity.Wallets;
using QuickBite.Identity.Wallets.Dtos;
using Volo.Abp.AspNetCore.Mvc.UI.RazorPages;

namespace QuickBite.Identity.Web.Pages.Wallets;

[Authorize]
public class MyWalletModel : AbpPageModel
{
    private readonly IWalletAppService _walletAppService;

    public MyWalletModel(IWalletAppService walletAppService)
    {
        _walletAppService = walletAppService;
    }

    [BindProperty(SupportsGet = true)]
    public WalletAssetType? AssetType { get; set; }

    [BindProperty(SupportsGet = true)]
    public WalletTransactionType? TransactionType { get; set; }

    [BindProperty(SupportsGet = true)]
    public int CurrentPage { get; set; } = 1;

    public const int PageSize = 15;

    public WalletDto Wallet { get; private set; } = new();
    public IReadOnlyList<WalletTransactionDto> Transactions { get; private set; } = [];
    public long TotalCount { get; private set; }
    public int TotalPages => TotalCount == 0 ? 1 : (int)Math.Ceiling((double)TotalCount / PageSize);

    [BindProperty]
    public WalletConversionDirection ConvertDirection { get; set; } = WalletConversionDirection.CreditToPoint;

    [BindProperty]
    public decimal ConvertAmount { get; set; }

    [BindProperty]
    public string? ConvertIdempotencyKey { get; set; }

    public async Task OnGetAsync()
    {
        if (CurrentPage < 1)
        {
            CurrentPage = 1;
        }

        Wallet = await _walletAppService.GetMyWalletAsync();

        var txResult = await _walletAppService.GetMyTransactionsAsync(new GetWalletTransactionsInput
        {
            AssetType = AssetType,
            TransactionType = TransactionType,
            SkipCount = (CurrentPage - 1) * PageSize,
            MaxResultCount = PageSize
        });

        TotalCount = txResult.TotalCount;
        Transactions = txResult.Items;

        if (!Wallet.ConversionPolicy.EnableCreditToPoint && Wallet.ConversionPolicy.EnablePointToCredit)
        {
            ConvertDirection = WalletConversionDirection.PointToCredit;
        }
    }

    public async Task<IActionResult> OnPostConvertAsync()
    {
        if (ConvertAmount <= 0m)
        {
            Alerts.Danger("Conversion amount must be greater than zero.");
            return RedirectToPage();
        }

        var input = new ConvertWalletAssetInputDto
        {
            Direction = ConvertDirection
        };

        if (ConvertDirection == WalletConversionDirection.CreditToPoint)
        {
            input.CreditAmount = ConvertAmount;
        }
        else
        {
            if (decimal.Truncate(ConvertAmount) != ConvertAmount)
            {
                Alerts.Danger("Points to convert must be a whole number.");
                return RedirectToPage();
            }

            input.PointsToConvert = (long)ConvertAmount;
        }

        var idempotencyKey = string.IsNullOrWhiteSpace(ConvertIdempotencyKey)
            ? $"user-ui-{Guid.NewGuid():N}"
            : ConvertIdempotencyKey.Trim();

        try
        {
            var result = await _walletAppService.ConvertMyWalletAsync(input, idempotencyKey);
            if (result.Direction == WalletConversionDirection.CreditToPoint)
            {
                Alerts.Success($"Converted {result.CreditDeducted:#,##0.##} VND into {result.PointsAdded:#,##0} loyalty points.");
            }
            else
            {
                Alerts.Success($"Converted {result.PointsDeducted:#,##0} points into {result.CreditAdded:#,##0.##} VND.");
            }
        }
        catch (Exception ex)
        {
            Alerts.Danger(ex.Message ?? "Failed to convert wallet balance.");
        }

        return RedirectToPage();
    }
}
