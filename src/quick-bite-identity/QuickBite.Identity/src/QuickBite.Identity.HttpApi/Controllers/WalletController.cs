using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QuickBite.Identity.Filters;
using QuickBite.Identity.Permissions;
using QuickBite.Identity.Wallets;
using QuickBite.Identity.Wallets.Dtos;
using Volo.Abp.Application.Dtos;

namespace QuickBite.Identity.Controllers;

/// <summary>
/// Exposes unified wallet endpoints for user self-service, confidential service-to-service
/// balance mutations, and portal administrative controls.
/// </summary>
[ApiController]
[Authorize]
[Route("api/wallet")]
public class WalletController : IdentityController
{
    private readonly IWalletAppService _walletAppService;

    public WalletController(IWalletAppService walletAppService)
    {
        _walletAppService = walletAppService;
    }

    [HttpGet("me")]
    public Task<WalletDto> GetMyWalletAsync()
    {
        return _walletAppService.GetMyWalletAsync();
    }

    [HttpGet("me/transactions")]
    public Task<PagedResultDto<WalletTransactionDto>> GetMyTransactionsAsync([FromQuery] GetWalletTransactionsInput input)
    {
        return _walletAppService.GetMyTransactionsAsync(input);
    }

    [HttpPost("me/convert")]
    public Task<WalletConversionResultDto> ConvertMyWalletAsync(
        [FromBody] ConvertWalletAssetInputDto input,
        [FromHeader(Name = WalletConsts.IdempotencyKeyHeaderName)] string? idempotencyKey)
    {
        return _walletAppService.ConvertMyWalletAsync(input, idempotencyKey ?? string.Empty);
    }

    [HttpGet("conversion-rate")]
    public Task<ConversionQuoteDto> GetConversionQuoteAsync(
        [FromQuery] WalletConversionDirection? direction = null,
        [FromQuery] decimal? amount = null)
    {
        return _walletAppService.GetConversionQuoteAsync(direction, amount);
    }

    [HttpGet("users")]
    [Authorize(WalletPermissions.View)]
    public Task<PagedResultDto<UserWalletSummaryDto>> GetWalletListAsync([FromQuery] GetWalletListInput input)
    {
        return _walletAppService.GetWalletListAsync(input);
    }

    [HttpGet("users/{userId:guid}")]
    [Authorize(WalletPermissions.View)]
    public Task<WalletDto> GetUserWalletAsync(Guid userId)
    {
        return _walletAppService.GetUserWalletAsync(userId);
    }

    [HttpGet("users/{userId:guid}/transactions")]
    [Authorize(WalletPermissions.View)]
    public Task<PagedResultDto<WalletTransactionDto>> GetUserTransactionsAsync(
        Guid userId,
        [FromQuery] GetWalletTransactionsInput input)
    {
        return _walletAppService.GetUserTransactionsAsync(userId, input);
    }

    [HttpPost("users/{userId:guid}/top-up")]
    [RequireWalletConfidentialClient]
    [Authorize(WalletPermissions.TopUp)]
    public Task<WalletSingleOperationResultDto> TopUpCreditAsync(
        Guid userId,
        [FromBody] TopUpCreditInputDto input,
        [FromHeader(Name = WalletConsts.IdempotencyKeyHeaderName)] string? idempotencyKey)
    {
        return _walletAppService.TopUpCreditAsync(userId, input, idempotencyKey ?? string.Empty);
    }

    [HttpPost("users/{userId:guid}/reward-points")]
    [RequireWalletConfidentialClient]
    [Authorize(WalletPermissions.RewardPoints)]
    public Task<WalletSingleOperationResultDto> RewardPointsAsync(
        Guid userId,
        [FromBody] RewardPointsInputDto input,
        [FromHeader(Name = WalletConsts.IdempotencyKeyHeaderName)] string? idempotencyKey)
    {
        return _walletAppService.RewardPointsAsync(userId, input, idempotencyKey ?? string.Empty);
    }

    [HttpPost("users/{userId:guid}/deduct-credit")]
    [RequireWalletConfidentialClient]
    [Authorize(WalletPermissions.Deduct)]
    public Task<WalletSingleOperationResultDto> DeductCreditAsync(
        Guid userId,
        [FromBody] DeductCreditInputDto input,
        [FromHeader(Name = WalletConsts.IdempotencyKeyHeaderName)] string? idempotencyKey)
    {
        return _walletAppService.DeductCreditAsync(userId, input, idempotencyKey ?? string.Empty);
    }

    [HttpPost("users/{userId:guid}/deduct-points")]
    [RequireWalletConfidentialClient]
    [Authorize(WalletPermissions.Deduct)]
    public Task<WalletSingleOperationResultDto> DeductPointsAsync(
        Guid userId,
        [FromBody] DeductPointsInputDto input,
        [FromHeader(Name = WalletConsts.IdempotencyKeyHeaderName)] string? idempotencyKey)
    {
        return _walletAppService.DeductPointsAsync(userId, input, idempotencyKey ?? string.Empty);
    }

    [HttpPost("users/{userId:guid}/deduct-combined")]
    [RequireWalletConfidentialClient]
    [Authorize(WalletPermissions.Deduct)]
    public Task<WalletCombinedDeductResultDto> DeductCombinedAsync(
        Guid userId,
        [FromBody] DeductCombinedInputDto input,
        [FromHeader(Name = WalletConsts.IdempotencyKeyHeaderName)] string? idempotencyKey)
    {
        return _walletAppService.DeductCombinedAsync(userId, input, idempotencyKey ?? string.Empty);
    }

    [HttpPost("users/{userId:guid}/refund-credit")]
    [RequireWalletConfidentialClient]
    [Authorize(WalletPermissions.Refund)]
    public Task<WalletSingleOperationResultDto> RefundCreditAsync(
        Guid userId,
        [FromBody] RefundCreditInputDto input,
        [FromHeader(Name = WalletConsts.IdempotencyKeyHeaderName)] string? idempotencyKey)
    {
        return _walletAppService.RefundCreditAsync(userId, input, idempotencyKey ?? string.Empty);
    }

    [HttpPost("users/{userId:guid}/refund-points")]
    [RequireWalletConfidentialClient]
    [Authorize(WalletPermissions.Refund)]
    public Task<WalletSingleOperationResultDto> RefundPointsAsync(
        Guid userId,
        [FromBody] RefundPointsInputDto input,
        [FromHeader(Name = WalletConsts.IdempotencyKeyHeaderName)] string? idempotencyKey)
    {
        return _walletAppService.RefundPointsAsync(userId, input, idempotencyKey ?? string.Empty);
    }

    [HttpPost("users/{userId:guid}/admin-adjust")]
    [Authorize(WalletPermissions.AdminAdjust)]
    public Task<WalletSingleOperationResultDto> AdminAdjustAsync(
        Guid userId,
        [FromBody] AdminAdjustWalletInputDto input,
        [FromHeader(Name = WalletConsts.IdempotencyKeyHeaderName)] string? idempotencyKey)
    {
        return _walletAppService.AdminAdjustAsync(userId, input, idempotencyKey ?? string.Empty);
    }

    [HttpPut("users/{userId:guid}/status")]
    [Authorize(WalletPermissions.ManageStatus)]
    public Task<WalletDto> UpdateWalletStatusAsync(
        Guid userId,
        [FromBody] UpdateWalletStatusInputDto input)
    {
        return _walletAppService.UpdateWalletStatusAsync(userId, input);
    }

    [HttpPut("conversion-rate")]
    [Authorize(WalletPermissions.ManageSettings)]
    public Task<ConversionPolicyDto> UpdateConversionRateSettingsAsync(
        [FromBody] UpdateConversionRateSettingsDto input)
    {
        return _walletAppService.UpdateConversionRateSettingsAsync(input);
    }
}
