using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using QuickBite.Identity.Permissions;
using QuickBite.Identity.Settings;
using QuickBite.Identity.Wallets.Dtos;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Security.Claims;
using Volo.Abp.SettingManagement;
using Volo.Abp.Users;

namespace QuickBite.Identity.Wallets;

/// <summary>
/// Application service implementing self-service wallet queries/conversions,
/// confidential client balance mutations, and administrative wallet controls.
/// Exposed explicitly via <c>WalletController</c> under <c>/api/wallet</c>.
/// </summary>
[RemoteService(IsEnabled = false)]
[Authorize]
public class WalletAppService : IdentityAppService, IWalletAppService
{
    private readonly WalletManager _walletManager;
    private readonly IUserWalletRepository _walletRepository;
    private readonly IWalletTransactionRepository _transactionRepository;
    private readonly ISettingManager _settingManager;
    private readonly ICurrentPrincipalAccessor _principalAccessor;

    public WalletAppService(
        WalletManager walletManager,
        IUserWalletRepository walletRepository,
        IWalletTransactionRepository transactionRepository,
        ISettingManager settingManager,
        ICurrentPrincipalAccessor principalAccessor)
    {
        _walletManager = walletManager;
        _walletRepository = walletRepository;
        _transactionRepository = transactionRepository;
        _settingManager = settingManager;
        _principalAccessor = principalAccessor;
    }

    public async Task<WalletDto> GetMyWalletAsync()
    {
        var userId = CurrentUser.GetId();
        return await BuildWalletDtoAsync(userId);
    }

    public async Task<PagedResultDto<WalletTransactionDto>> GetMyTransactionsAsync(GetWalletTransactionsInput input)
    {
        var userId = CurrentUser.GetId();
        return await GetPagedTransactionsAsync(userId, input, includeAuditMetadata: false);
    }

    public async Task<WalletConversionResultDto> ConvertMyWalletAsync(
        ConvertWalletAssetInputDto input,
        string idempotencyKey)
    {
        var userId = CurrentUser.GetId();
        var clientId = ResolveClientId();
        var actorScopeKey = $"user:{userId:D}";

        var result = await _walletManager.ConvertAsync(
            userId,
            input.Direction,
            input.TargetPoints,
            input.CreditAmount,
            input.PointsToConvert,
            idempotencyKey,
            actorScopeKey,
            clientId);

        return new WalletConversionResultDto
        {
            CorrelationBatchId = result.CorrelationBatchId,
            IsIdempotentReplay = result.IsIdempotentReplay,
            Direction = result.Direction,
            AppliedRate = result.AppliedRate,
            CreditDeducted = result.CreditDeducted,
            CreditAdded = result.CreditAdded,
            PointsDeducted = result.PointsDeducted,
            PointsAdded = result.PointsAdded,
            CreditBalanceAfter = result.Wallet.CreditBalance,
            PointBalanceAfter = result.Wallet.PointBalance,
            DebitTransactionId = result.DebitTransaction.Id,
            CreditTransactionId = result.CreditTransaction.Id,
            CreationTime = result.DebitTransaction.CreationTime
        };
    }

    public async Task<ConversionQuoteDto> GetConversionQuoteAsync(
        WalletConversionDirection? direction = null,
        decimal? amount = null)
    {
        var quote = await _walletManager.GetConversionQuoteAsync(direction, amount);

        return new ConversionQuoteDto
        {
            EnableCreditToPoint = quote.Settings.EnableCreditToPoint,
            CreditToPointRate = quote.Settings.CreditToPointRate,
            EnablePointToCredit = quote.Settings.EnablePointToCredit,
            PointToCreditRate = quote.Settings.PointToCreditRate,
            Preview = quote.Direction.HasValue && quote.RequestedInput.HasValue
                ? new ConversionPreviewDto
                {
                    Direction = quote.Direction.Value,
                    RequestedInput = quote.RequestedInput.Value,
                    EffectiveCreditDeducted = quote.EffectiveCreditDeducted,
                    UntouchedCreditRemainder = quote.UntouchedCreditRemainder,
                    ResultingPoints = quote.ResultingPoints,
                    ResultingCredit = quote.ResultingCredit
                }
                : null
        };
    }

    [Authorize(WalletPermissions.View)]
    public async Task<WalletDto> GetUserWalletAsync(Guid userId)
    {
        return await BuildWalletDtoAsync(userId);
    }

    [Authorize(WalletPermissions.View)]
    public async Task<PagedResultDto<UserWalletSummaryDto>> GetWalletListAsync(GetWalletListInput input)
    {
        var maxResultCount = input.MaxResultCount <= 0
            ? 10
            : Math.Min(input.MaxResultCount, 100);

        var (totalCount, items) = await _walletRepository.GetPagedUserWalletsAsync(
            input.Filter,
            input.Status,
            input.SkipCount,
            maxResultCount);

        var dtos = items.Select(x => new UserWalletSummaryDto
        {
            UserId = x.UserId,
            UserName = x.UserName,
            Email = x.Email,
            Name = x.Name,
            Surname = x.Surname,
            PhoneNumber = x.PhoneNumber,
            IsUserActive = x.IsUserActive,
            HasWalletRecord = x.HasWalletRecord,
            CreditBalance = x.CreditBalance,
            PointBalance = x.PointBalance,
            Currency = x.Currency,
            Status = x.Status,
            FreezeReason = x.FreezeReason,
            FrozenAt = x.FrozenAt,
            LastModificationTime = x.LastModificationTime
        }).ToList();

        return new PagedResultDto<UserWalletSummaryDto>(totalCount, dtos);
    }

    [Authorize(WalletPermissions.View)]
    public async Task<Dictionary<Guid, WalletDto>> GetUserWalletSummariesAsync(List<Guid> userIds)
    {
        if (userIds == null || userIds.Count == 0)
        {
            return new Dictionary<Guid, WalletDto>();
        }

        var wallets = await _walletRepository.FindByUserIdsAsync(userIds);
        var settings = await _walletManager.GetSettingsAsync();
        var policyDto = MapConversionPolicy(settings);

        var result = new Dictionary<Guid, WalletDto>(userIds.Count);
        foreach (var userId in userIds.Where(id => id != Guid.Empty).Distinct())
        {
            if (wallets.TryGetValue(userId, out var wallet))
            {
                result[userId] = MapWalletDto(wallet, settings);
            }
            else
            {
                result[userId] = new WalletDto
                {
                    UserId = userId,
                    CreditBalance = 0m,
                    PointBalance = 0L,
                    Currency = WalletConsts.DefaultCurrency,
                    Status = WalletStatus.Active,
                    ConversionPolicy = policyDto
                };
            }
        }

        return result;
    }

    [Authorize(WalletPermissions.View)]
    public async Task<UserWalletDetailDto> GetUserWalletDetailAsync(Guid userId)
    {
        var detail = await _walletRepository.FindUserWalletDetailAsync(userId);
        if (detail == null)
        {
            throw new BusinessException(IdentityDomainErrorCodes.WalletUserNotFound);
        }

        var settings = await _walletManager.GetSettingsAsync();

        return new UserWalletDetailDto
        {
            UserId = detail.UserId,
            UserName = detail.UserName,
            Email = detail.Email,
            Name = detail.Name,
            Surname = detail.Surname,
            PhoneNumber = detail.PhoneNumber,
            IsUserActive = detail.IsUserActive,
            HasWalletRecord = detail.HasWalletRecord,
            Wallet = new WalletDto
            {
                UserId = detail.UserId,
                CreditBalance = detail.CreditBalance,
                PointBalance = detail.PointBalance,
                Currency = detail.Currency,
                Status = detail.Status,
                FreezeReason = detail.FreezeReason,
                FrozenAt = detail.FrozenAt,
                FrozenByUserId = detail.FrozenByUserId,
                ConversionPolicy = MapConversionPolicy(settings),
                LastModificationTime = detail.LastModificationTime
            }
        };
    }

    [Authorize(WalletPermissions.View)]
    public async Task<PagedResultDto<WalletTransactionDto>> GetUserTransactionsAsync(
        Guid userId,
        GetWalletTransactionsInput input)
    {
        return await GetPagedTransactionsAsync(userId, input, includeAuditMetadata: true);
    }

    [Authorize(WalletPermissions.TopUp)]
    public async Task<WalletSingleOperationResultDto> TopUpCreditAsync(
        Guid userId,
        TopUpCreditInputDto input,
        string idempotencyKey)
    {
        var clientId = ResolveRequiredServiceClientId();
        var result = await _walletManager.TopUpCreditAsync(
            userId,
            input.Amount,
            idempotencyKey,
            $"client:{clientId}",
            clientId,
            input.ReferenceType,
            input.ReferenceId,
            input.Reason);

        return MapSingleOperationResult(result, WalletAssetType.Credit, WalletTransactionType.TopUp, WalletTransactionDirection.In, input.ReferenceType, input.ReferenceId);
    }

    [Authorize(WalletPermissions.RewardPoints)]
    public async Task<WalletSingleOperationResultDto> RewardPointsAsync(
        Guid userId,
        RewardPointsInputDto input,
        string idempotencyKey)
    {
        var clientId = ResolveRequiredServiceClientId();
        var result = await _walletManager.RewardPointsAsync(
            userId,
            input.Mode,
            input.Points,
            input.SpendAmount,
            idempotencyKey,
            $"client:{clientId}",
            clientId,
            input.ReferenceType,
            input.ReferenceId,
            input.Reason);

        return MapSingleOperationResult(result, WalletAssetType.Point, WalletTransactionType.Reward, WalletTransactionDirection.In, input.ReferenceType, input.ReferenceId);
    }

    [Authorize(WalletPermissions.Deduct)]
    public async Task<WalletSingleOperationResultDto> DeductCreditAsync(
        Guid userId,
        DeductCreditInputDto input,
        string idempotencyKey)
    {
        var clientId = ResolveRequiredServiceClientId();
        var result = await _walletManager.DeductCreditAsync(
            userId,
            input.Amount,
            idempotencyKey,
            $"client:{clientId}",
            clientId,
            input.ReferenceType,
            input.ReferenceId,
            input.Reason);

        return MapSingleOperationResult(result, WalletAssetType.Credit, WalletTransactionType.Deduct, WalletTransactionDirection.Out, input.ReferenceType, input.ReferenceId);
    }

    [Authorize(WalletPermissions.Deduct)]
    public async Task<WalletSingleOperationResultDto> DeductPointsAsync(
        Guid userId,
        DeductPointsInputDto input,
        string idempotencyKey)
    {
        var clientId = ResolveRequiredServiceClientId();
        var result = await _walletManager.DeductPointsAsync(
            userId,
            input.Points,
            idempotencyKey,
            $"client:{clientId}",
            clientId,
            input.ReferenceType,
            input.ReferenceId,
            input.Reason);

        return MapSingleOperationResult(result, WalletAssetType.Point, WalletTransactionType.Deduct, WalletTransactionDirection.Out, input.ReferenceType, input.ReferenceId);
    }

    [Authorize(WalletPermissions.Deduct)]
    public async Task<WalletCombinedDeductResultDto> DeductCombinedAsync(
        Guid userId,
        DeductCombinedInputDto input,
        string idempotencyKey)
    {
        var clientId = ResolveRequiredServiceClientId();
        var result = await _walletManager.DeductCombinedAsync(
            userId,
            input.CreditAmount,
            input.Points,
            idempotencyKey,
            $"client:{clientId}",
            clientId,
            input.ReferenceType,
            input.ReferenceId,
            input.Reason);

        return new WalletCombinedDeductResultDto
        {
            CorrelationBatchId = result.CorrelationBatchId,
            IsIdempotentReplay = result.IsIdempotentReplay,
            UserId = userId,
            CreditDeducted = result.CreditDeducted,
            PointsDeducted = result.PointsDeducted,
            CreditTransactionId = result.CreditTransaction?.Id,
            PointTransactionId = result.PointTransaction?.Id,
            CreditBalanceAfter = result.Wallet.CreditBalance,
            PointBalanceAfter = result.Wallet.PointBalance,
            ClientId = result.CreditTransaction?.ClientId ?? result.PointTransaction?.ClientId ?? clientId,
            CreationTime = result.CreditTransaction?.CreationTime ?? result.PointTransaction?.CreationTime ?? Clock.Now
        };
    }

    [Authorize(WalletPermissions.Refund)]
    public async Task<WalletSingleOperationResultDto> RefundCreditAsync(
        Guid userId,
        RefundCreditInputDto input,
        string idempotencyKey)
    {
        var clientId = ResolveRequiredServiceClientId();
        var result = await _walletManager.RefundCreditAsync(
            userId,
            input.OriginalTransactionId,
            input.Amount,
            idempotencyKey,
            $"client:{clientId}",
            clientId,
            input.Reason,
            input.ReferenceType,
            input.ReferenceId);

        return MapSingleOperationResult(result, WalletAssetType.Credit, WalletTransactionType.Refund, WalletTransactionDirection.In, input.ReferenceType, input.ReferenceId);
    }

    [Authorize(WalletPermissions.Refund)]
    public async Task<WalletSingleOperationResultDto> RefundPointsAsync(
        Guid userId,
        RefundPointsInputDto input,
        string idempotencyKey)
    {
        var clientId = ResolveRequiredServiceClientId();
        var result = await _walletManager.RefundPointsAsync(
            userId,
            input.OriginalTransactionId,
            input.Points,
            idempotencyKey,
            $"client:{clientId}",
            clientId,
            input.Reason,
            input.ReferenceType,
            input.ReferenceId);

        return MapSingleOperationResult(result, WalletAssetType.Point, WalletTransactionType.Refund, WalletTransactionDirection.In, input.ReferenceType, input.ReferenceId);
    }

    [Authorize(WalletPermissions.AdminAdjust)]
    public async Task<WalletSingleOperationResultDto> AdminAdjustAsync(
        Guid userId,
        AdminAdjustWalletInputDto input,
        string idempotencyKey)
    {
        var adminUserId = CurrentUser.GetId();
        var clientId = ResolveClientId();
        var result = await _walletManager.AdminAdjustAsync(
            userId,
            input.AssetType,
            input.Direction,
            input.Amount,
            input.Reason,
            idempotencyKey,
            $"admin:{adminUserId:D}",
            clientId,
            input.ReferenceId);

        return MapSingleOperationResult(result, input.AssetType, WalletTransactionType.AdminAdjust, input.Direction, "ADMIN", input.ReferenceId);
    }

    [Authorize(WalletPermissions.ManageStatus)]
    public async Task<WalletDto> UpdateWalletStatusAsync(Guid userId, UpdateWalletStatusInputDto input)
    {
        var wallet = await _walletManager.SetWalletStatusAsync(
            userId,
            input.Status,
            input.Reason,
            CurrentUser.Id);

        var settings = await _walletManager.GetSettingsAsync();
        return MapWalletDto(wallet, settings);
    }

    [Authorize(WalletPermissions.ManageSettings)]
    public async Task<ConversionPolicyDto> UpdateConversionRateSettingsAsync(UpdateConversionRateSettingsDto input)
    {
        if (input.CreditToPointRate <= 0m ||
            input.PointToCreditRate <= 0m ||
            input.MaxSingleCreditTopUp <= 0m ||
            input.MaxSingleCreditDeduct <= 0m ||
            input.MaxSingleConversionCredit <= 0m ||
            input.MaxSinglePointOperation <= 0L)
        {
            throw new BusinessException(IdentityDomainErrorCodes.InvalidConversionRate);
        }

        if (input.WelcomeBonusCredit < 0m ||
            decimal.Round(input.WelcomeBonusCredit, 2) != input.WelcomeBonusCredit ||
            input.WelcomeBonusPoints < 0L ||
            (input.EnableWelcomeBonus && input.WelcomeBonusCredit <= 0m && input.WelcomeBonusPoints <= 0L))
        {
            throw new BusinessException(IdentityDomainErrorCodes.InvalidAmount);
        }

        if (input.WelcomeBonusCredit > input.MaxSingleCreditTopUp ||
            input.WelcomeBonusPoints > input.MaxSinglePointOperation)
        {
            throw new BusinessException(IdentityDomainErrorCodes.AmountExceedsLimit);
        }

        // Self-service Credit-to-Point conversion is permanently disabled.
        await _settingManager.SetGlobalAsync(
            IdentitySettings.EnableCreditToPoint,
            "false");
        await _settingManager.SetGlobalAsync(
            IdentitySettings.CreditToPointRate,
            input.CreditToPointRate.ToString(CultureInfo.InvariantCulture));
        await _settingManager.SetGlobalAsync(
            IdentitySettings.EnablePointToCredit,
            input.EnablePointToCredit ? "true" : "false");
        await _settingManager.SetGlobalAsync(
            IdentitySettings.PointToCreditRate,
            input.PointToCreditRate.ToString(CultureInfo.InvariantCulture));
        await _settingManager.SetGlobalAsync(
            IdentitySettings.MaxSingleCreditTopUp,
            input.MaxSingleCreditTopUp.ToString(CultureInfo.InvariantCulture));
        await _settingManager.SetGlobalAsync(
            IdentitySettings.MaxSingleCreditDeduct,
            input.MaxSingleCreditDeduct.ToString(CultureInfo.InvariantCulture));
        await _settingManager.SetGlobalAsync(
            IdentitySettings.MaxSingleConversionCredit,
            input.MaxSingleConversionCredit.ToString(CultureInfo.InvariantCulture));
        await _settingManager.SetGlobalAsync(
            IdentitySettings.MaxSinglePointOperation,
            input.MaxSinglePointOperation.ToString(CultureInfo.InvariantCulture));
        await _settingManager.SetGlobalAsync(
            IdentitySettings.EnableWelcomeBonus,
            input.EnableWelcomeBonus ? "true" : "false");
        await _settingManager.SetGlobalAsync(
            IdentitySettings.WelcomeBonusCredit,
            input.WelcomeBonusCredit.ToString(CultureInfo.InvariantCulture));
        await _settingManager.SetGlobalAsync(
            IdentitySettings.WelcomeBonusPoints,
            input.WelcomeBonusPoints.ToString(CultureInfo.InvariantCulture));

        var updated = await _walletManager.GetSettingsAsync();
        return MapConversionPolicy(updated);
    }

    private async Task<WalletDto> BuildWalletDtoAsync(Guid userId)
    {
        var wallet = await _walletRepository.FindByUserIdAsync(userId);
        var settings = await _walletManager.GetSettingsAsync();

        if (wallet == null)
        {
            return new WalletDto
            {
                UserId = userId,
                CreditBalance = 0m,
                PointBalance = 0L,
                Currency = WalletConsts.DefaultCurrency,
                Status = WalletStatus.Active,
                ConversionPolicy = MapConversionPolicy(settings)
            };
        }

        return MapWalletDto(wallet, settings);
    }

    private async Task<PagedResultDto<WalletTransactionDto>> GetPagedTransactionsAsync(
        Guid userId,
        GetWalletTransactionsInput input,
        bool includeAuditMetadata)
    {
        var maxResultCount = input.MaxResultCount <= 0
            ? 20
            : Math.Min(input.MaxResultCount, 100);

        var (totalCount, items) = await _transactionRepository.GetPagedListAsync(
            userId,
            input.AssetType,
            input.TransactionType,
            input.ReferenceType,
            input.ReferenceId,
            input.FromUtc,
            input.ToUtc,
            input.SkipCount,
            maxResultCount);

        var dtos = items.Select(tx => new WalletTransactionDto
        {
            Id = tx.Id,
            CorrelationBatchId = tx.CorrelationBatchId,
            EntrySequence = tx.EntrySequence,
            AssetType = tx.AssetType,
            TransactionType = tx.TransactionType,
            Direction = tx.Direction,
            Amount = tx.Amount,
            BalanceBefore = tx.BalanceBefore,
            BalanceAfter = tx.BalanceAfter,
            RefundedAmount = tx.RefundedAmount,
            OriginalTransactionId = tx.OriginalTransactionId,
            SourceSpendAmount = tx.SourceSpendAmount,
            ConversionRateSnapshot = tx.ConversionRateSnapshot,
            ClientId = tx.ClientId,
            IdempotencyKey = includeAuditMetadata ? tx.IdempotencyKey : null,
            ActorScopeKey = includeAuditMetadata ? tx.ActorScopeKey : null,
            ReferenceType = tx.ReferenceType,
            ReferenceId = tx.ReferenceId,
            Reason = tx.Reason,
            CreationTime = tx.CreationTime,
            CreatorId = tx.CreatorId
        }).ToList();

        return new PagedResultDto<WalletTransactionDto>(totalCount, dtos);
    }

    private WalletSingleOperationResultDto MapSingleOperationResult(
        WalletSingleOperationResult result,
        WalletAssetType fallbackAssetType,
        WalletTransactionType fallbackTransactionType,
        WalletTransactionDirection fallbackDirection,
        string? fallbackReferenceType,
        string? fallbackReferenceId)
    {
        var tx = result.Transaction;
        return new WalletSingleOperationResultDto
        {
            TransactionId = tx?.Id,
            IsIdempotentReplay = result.IsIdempotentReplay,
            UserId = result.Wallet.UserId,
            AssetType = tx?.AssetType ?? fallbackAssetType,
            TransactionType = tx?.TransactionType ?? fallbackTransactionType,
            Direction = tx?.Direction ?? fallbackDirection,
            Amount = result.AppliedAmount,
            AppliedConversionRate = result.AppliedConversionRate ?? tx?.ConversionRateSnapshot,
            CreditBalanceAfter = result.Wallet.CreditBalance,
            PointBalanceAfter = result.Wallet.PointBalance,
            ClientId = tx?.ClientId ?? ResolveClientId(),
            ReferenceType = tx?.ReferenceType ?? fallbackReferenceType,
            ReferenceId = tx?.ReferenceId ?? fallbackReferenceId,
            CreationTime = tx?.CreationTime ?? Clock.Now
        };
    }

    private static WalletDto MapWalletDto(UserWallet wallet, WalletSettingsSnapshot settings)
    {
        return new WalletDto
        {
            UserId = wallet.UserId,
            CreditBalance = wallet.CreditBalance,
            PointBalance = wallet.PointBalance,
            Currency = wallet.Currency,
            Status = wallet.Status,
            FreezeReason = wallet.FreezeReason,
            FrozenAt = wallet.FrozenAt,
            FrozenByUserId = wallet.FrozenByUserId,
            ConversionPolicy = MapConversionPolicy(settings),
            LastModificationTime = wallet.LastModificationTime
        };
    }

    private static ConversionPolicyDto MapConversionPolicy(WalletSettingsSnapshot settings)
    {
        return new ConversionPolicyDto
        {
            EnableCreditToPoint = settings.EnableCreditToPoint,
            CreditToPointRate = settings.CreditToPointRate,
            EnablePointToCredit = settings.EnablePointToCredit,
            PointToCreditRate = settings.PointToCreditRate,
            MaxSingleCreditTopUp = settings.MaxSingleCreditTopUp,
            MaxSingleCreditDeduct = settings.MaxSingleCreditDeduct,
            MaxSingleConversionCredit = settings.MaxSingleConversionCredit,
            MaxSinglePointOperation = settings.MaxSinglePointOperation,
            EnableWelcomeBonus = settings.EnableWelcomeBonus,
            WelcomeBonusCredit = settings.WelcomeBonusCredit,
            WelcomeBonusPoints = settings.WelcomeBonusPoints
        };
    }

    private string? ResolveClientId()
    {
        var principal = _principalAccessor.Principal;
        return principal?.FindFirst("client_id")?.Value
            ?? principal?.FindFirst("azp")?.Value;
    }

    private string ResolveRequiredServiceClientId()
    {
        return ResolveClientId() ?? "unknown-client";
    }
}
