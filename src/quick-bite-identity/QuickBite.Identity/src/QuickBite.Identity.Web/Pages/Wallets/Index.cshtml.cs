using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QuickBite.Identity.Permissions;
using QuickBite.Identity.Wallets;
using QuickBite.Identity.Wallets.Dtos;
using Volo.Abp.AspNetCore.Mvc.UI.RazorPages;

namespace QuickBite.Identity.Web.Pages.Wallets;

[Authorize(WalletPermissions.View)]
public class IndexModel : AbpPageModel
{
    private readonly IWalletAppService _walletAppService;

    public IndexModel(IWalletAppService walletAppService)
    {
        _walletAppService = walletAppService;
    }

    [BindProperty(SupportsGet = true)]
    public string? Filter { get; set; }

    [BindProperty(SupportsGet = true)]
    public WalletStatus? Status { get; set; }

    [BindProperty(SupportsGet = true)]
    public int CurrentPage { get; set; } = 1;

    public const int PageSize = 10;

    public long TotalCount { get; private set; }
    public int TotalPages => TotalCount == 0 ? 1 : (int)Math.Ceiling((double)TotalCount / PageSize);
    public IReadOnlyList<UserWalletSummaryDto> Items { get; private set; } = [];
    public bool CanManageSettings { get; private set; }

    public async Task OnGetAsync()
    {
        CanManageSettings = await AuthorizationService.IsGrantedAsync(WalletPermissions.ManageSettings);

        if (CurrentPage < 1)
        {
            CurrentPage = 1;
        }

        var result = await _walletAppService.GetWalletListAsync(new GetWalletListInput
        {
            Filter = Filter,
            Status = Status,
            SkipCount = (CurrentPage - 1) * PageSize,
            MaxResultCount = PageSize
        });

        TotalCount = result.TotalCount;
        Items = result.Items;
    }
}
