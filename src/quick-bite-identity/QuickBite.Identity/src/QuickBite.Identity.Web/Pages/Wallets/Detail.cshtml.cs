using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QuickBite.Identity.Permissions;
using QuickBite.Identity.Wallets;
using QuickBite.Identity.Wallets.Dtos;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc.UI.RazorPages;
using AbpIdentityPermissions = Volo.Abp.Identity.IdentityPermissions;

namespace QuickBite.Identity.Web.Pages.Wallets;

[Authorize(WalletPermissions.View)]
public class DetailModel : AbpPageModel
{
    private readonly IWalletAppService _walletAppService;

    public DetailModel(IWalletAppService walletAppService)
    {
        _walletAppService = walletAppService;
    }

    [BindProperty(SupportsGet = true)]
    public Guid UserId { get; set; }

    [BindProperty(SupportsGet = true)]
    public WalletAssetType? AssetType { get; set; }

    [BindProperty(SupportsGet = true)]
    public WalletTransactionType? TransactionType { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? ReferenceId { get; set; }

    [BindProperty(SupportsGet = true)]
    public DateTime? FromDate { get; set; }

    [BindProperty(SupportsGet = true)]
    public DateTime? ToDate { get; set; }

    [BindProperty(SupportsGet = true)]
    public int CurrentPage { get; set; } = 1;

    public const int PageSize = 20;

    public UserWalletDetailDto Detail { get; private set; } = new();
    public IReadOnlyList<WalletTransactionDto> Transactions { get; private set; } = [];
    public long TotalCount { get; private set; }
    public int TotalPages => TotalCount == 0 ? 1 : (int)Math.Ceiling((double)TotalCount / PageSize);

    public bool CanManageStatus { get; private set; }
    public bool CanAdminAdjust { get; private set; }
    public bool CanEditAccount { get; private set; }

    [BindProperty]
    public UpdateWalletStatusInputDto StatusInput { get; set; } = new();

    [BindProperty]
    public AdminAdjustWalletInputDto AdjustInput { get; set; } = new();

    [BindProperty]
    public string? AdjustIdempotencyKey { get; set; }

    public async Task<IActionResult> OnGetAsync()
    {
        await LoadPermissionsAsync();

        try
        {
            Detail = await _walletAppService.GetUserWalletDetailAsync(UserId);
        }
        catch (BusinessException ex)
        {
            Alerts.Danger(ex.Message ?? "Wallet user was not found.");
            return RedirectToPage("./Index");
        }

        if (CurrentPage < 1)
        {
            CurrentPage = 1;
        }

        DateTime? fromUtc = FromDate.HasValue
            ? DateTime.SpecifyKind(FromDate.Value.Date, DateTimeKind.Utc)
            : null;
        DateTime? toUtc = ToDate.HasValue
            ? DateTime.SpecifyKind(ToDate.Value.Date.AddDays(1).AddTicks(-1), DateTimeKind.Utc)
            : null;

        var txResult = await _walletAppService.GetUserTransactionsAsync(
            UserId,
            new GetWalletTransactionsInput
            {
                AssetType = AssetType,
                TransactionType = TransactionType,
                ReferenceId = ReferenceId,
                FromUtc = fromUtc,
                ToUtc = toUtc,
                SkipCount = (CurrentPage - 1) * PageSize,
                MaxResultCount = PageSize
            });

        TotalCount = txResult.TotalCount;
        Transactions = txResult.Items;

        StatusInput.Status = Detail.Wallet.Status == WalletStatus.Frozen
            ? WalletStatus.Active
            : WalletStatus.Frozen;

        return Page();
    }

    public async Task<IActionResult> OnPostUpdateStatusAsync()
    {
        await AuthorizationService.CheckAsync(WalletPermissions.ManageStatus);

        if (StatusInput.Status == WalletStatus.Frozen && string.IsNullOrWhiteSpace(StatusInput.Reason))
        {
            Alerts.Danger("A freeze reason is required when freezing a wallet.");
            return RedirectToPage(new { userId = UserId });
        }

        try
        {
            await _walletAppService.UpdateWalletStatusAsync(UserId, StatusInput);
            Alerts.Success(StatusInput.Status == WalletStatus.Frozen
                ? "Wallet has been frozen."
                : "Wallet has been unfrozen.");
        }
        catch (Exception ex)
        {
            Alerts.Danger(ex.Message ?? "Failed to update wallet status.");
        }

        return RedirectToPage(new { userId = UserId });
    }

    public async Task<IActionResult> OnPostAdminAdjustAsync()
    {
        await AuthorizationService.CheckAsync(WalletPermissions.AdminAdjust);

        if (string.IsNullOrWhiteSpace(AdjustInput.Reason) || AdjustInput.Reason.Trim().Length < WalletConsts.MinAdminReasonLength)
        {
            Alerts.Danger($"Adjustment reason must be at least {WalletConsts.MinAdminReasonLength} characters.");
            return RedirectToPage(new { userId = UserId });
        }

        if (AdjustInput.Amount <= 0m)
        {
            Alerts.Danger("Adjustment amount must be greater than zero.");
            return RedirectToPage(new { userId = UserId });
        }

        if (AdjustInput.AssetType == WalletAssetType.Point && decimal.Truncate(AdjustInput.Amount) != AdjustInput.Amount)
        {
            Alerts.Danger("Point adjustments must use a whole number.");
            return RedirectToPage(new { userId = UserId });
        }

        var idempotencyKey = string.IsNullOrWhiteSpace(AdjustIdempotencyKey)
            ? $"admin-ui-{Guid.NewGuid():N}"
            : AdjustIdempotencyKey.Trim();

        try
        {
            var result = await _walletAppService.AdminAdjustAsync(UserId, AdjustInput, idempotencyKey);
            Alerts.Success(result.IsIdempotentReplay
                ? "Duplicate adjustment detected; existing result returned."
                : "Wallet balance adjusted successfully.");
        }
        catch (Exception ex)
        {
            Alerts.Danger(ex.Message ?? "Failed to adjust wallet balance.");
        }

        return RedirectToPage(new { userId = UserId });
    }

    private async Task LoadPermissionsAsync()
    {
        CanManageStatus = await AuthorizationService.IsGrantedAsync(WalletPermissions.ManageStatus);
        CanAdminAdjust = await AuthorizationService.IsGrantedAsync(WalletPermissions.AdminAdjust);
        CanEditAccount = await AuthorizationService.IsGrantedAsync(AbpIdentityPermissions.Users.Update);
    }
}
