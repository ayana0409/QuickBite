using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using QuickBite.Identity.Wallets.Dtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace QuickBite.Identity.Wallets;

/// <summary>
/// Application service contract for user self-service wallet queries/conversions,
/// confidential client balance mutations, and administrative wallet controls.
/// </summary>
public interface IWalletAppService : IApplicationService
{
    Task<WalletDto> GetMyWalletAsync();

    Task<PagedResultDto<WalletTransactionDto>> GetMyTransactionsAsync(GetWalletTransactionsInput input);

    Task<WalletConversionResultDto> ConvertMyWalletAsync(ConvertWalletAssetInputDto input, string idempotencyKey);

    Task<ConversionQuoteDto> GetConversionQuoteAsync(WalletConversionDirection? direction = null, decimal? amount = null);

    Task<WalletDto> GetUserWalletAsync(Guid userId);

    Task<PagedResultDto<UserWalletSummaryDto>> GetWalletListAsync(GetWalletListInput input);

    Task<Dictionary<Guid, WalletDto>> GetUserWalletSummariesAsync(List<Guid> userIds);

    Task<UserWalletDetailDto> GetUserWalletDetailAsync(Guid userId);

    Task<PagedResultDto<WalletTransactionDto>> GetUserTransactionsAsync(Guid userId, GetWalletTransactionsInput input);

    Task<WalletSingleOperationResultDto> TopUpCreditAsync(Guid userId, TopUpCreditInputDto input, string idempotencyKey);

    Task<WalletSingleOperationResultDto> RewardPointsAsync(Guid userId, RewardPointsInputDto input, string idempotencyKey);

    Task<WalletSingleOperationResultDto> DeductCreditAsync(Guid userId, DeductCreditInputDto input, string idempotencyKey);

    Task<WalletSingleOperationResultDto> DeductPointsAsync(Guid userId, DeductPointsInputDto input, string idempotencyKey);

    Task<WalletCombinedDeductResultDto> DeductCombinedAsync(Guid userId, DeductCombinedInputDto input, string idempotencyKey);

    Task<WalletSingleOperationResultDto> RefundCreditAsync(Guid userId, RefundCreditInputDto input, string idempotencyKey);

    Task<WalletSingleOperationResultDto> RefundPointsAsync(Guid userId, RefundPointsInputDto input, string idempotencyKey);

    Task<WalletSingleOperationResultDto> AdminAdjustAsync(Guid userId, AdminAdjustWalletInputDto input, string idempotencyKey);

    Task<WalletDto> UpdateWalletStatusAsync(Guid userId, UpdateWalletStatusInputDto input);

    Task<ConversionPolicyDto> UpdateConversionRateSettingsAsync(UpdateConversionRateSettingsDto input);
}
