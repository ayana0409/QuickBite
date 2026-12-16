using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using QuickBite.Identity.Settings;
using Volo.Abp;
using Volo.Abp.Domain.Services;
using Volo.Abp.Identity;
using Volo.Abp.Settings;

namespace QuickBite.Identity.Wallets;

/// <summary>
/// Domain service orchestrating all wallet balance mutations, conversions, refunds,
/// idempotency verification, and pessimistic locking invariants.
/// </summary>
public class WalletManager : DomainService
{
    private readonly IUserWalletRepository _walletRepository;
    private readonly IWalletTransactionRepository _transactionRepository;
    private readonly IIdentityUserRepository _userRepository;
    private readonly ISettingProvider _settingProvider;
    private readonly IConfiguration _configuration;

    public WalletManager(
        IUserWalletRepository walletRepository,
        IWalletTransactionRepository transactionRepository,
        IIdentityUserRepository userRepository,
        ISettingProvider settingProvider,
        IConfiguration configuration)
    {
        _walletRepository = walletRepository;
        _transactionRepository = transactionRepository;
        _userRepository = userRepository;
        _settingProvider = settingProvider;
        _configuration = configuration;
    }

    /// <summary>
    /// Loads current conversion rates, safety limits, and welcome bonus settings
    /// (DB settings take precedence, falling back to environment configuration, and defaulting to disabled).
    /// </summary>
    public virtual async Task<WalletSettingsSnapshot> GetSettingsAsync(CancellationToken cancellationToken = default)
    {
        var enableCreditToPoint = await _settingProvider.GetAsync<bool>(IdentitySettings.EnableCreditToPoint, true);
        var creditToPointRate = await GetDecimalSettingAsync(IdentitySettings.CreditToPointRate, 100000m);
        var enablePointToCredit = await _settingProvider.GetAsync<bool>(IdentitySettings.EnablePointToCredit, false);
        var pointToCreditRate = await GetDecimalSettingAsync(IdentitySettings.PointToCreditRate, 1000m);

        var maxSingleCreditTopUp = await GetDecimalSettingAsync(IdentitySettings.MaxSingleCreditTopUp, 50000000m);
        var maxSingleCreditDeduct = await GetDecimalSettingAsync(IdentitySettings.MaxSingleCreditDeduct, 20000000m);
        var maxSingleConversionCredit = await GetDecimalSettingAsync(IdentitySettings.MaxSingleConversionCredit, 10000000m);
        var maxSinglePointOperation = await GetLongSettingAsync(IdentitySettings.MaxSinglePointOperation, 100000L);

        var welcomeBonusCredit = await GetWelcomeBonusCreditAsync();
        var welcomeBonusPoints = await GetWelcomeBonusPointsAsync();
        var enableWelcomeBonus = await GetWelcomeBonusEnabledAsync(welcomeBonusCredit, welcomeBonusPoints);

        return new WalletSettingsSnapshot(
            enableCreditToPoint,
            creditToPointRate,
            enablePointToCredit,
            pointToCreditRate,
            maxSingleCreditTopUp,
            maxSingleCreditDeduct,
            maxSingleConversionCredit,
            maxSinglePointOperation,
            enableWelcomeBonus,
            welcomeBonusCredit,
            welcomeBonusPoints);
    }

    /// <summary>
    /// Computes a read-only conversion preview without touching or locking any wallet row.
    /// </summary>
    public virtual async Task<WalletConversionQuoteResult> GetConversionQuoteAsync(
        WalletConversionDirection? direction,
        decimal? amount,
        CancellationToken cancellationToken = default)
    {
        var settings = await GetSettingsAsync(cancellationToken);

        if (!direction.HasValue || !amount.HasValue)
        {
            return new WalletConversionQuoteResult(settings, direction, amount, null, null, null, null);
        }

        if (amount.Value <= 0m)
        {
            throw new BusinessException(IdentityDomainErrorCodes.InvalidAmount);
        }

        if (direction.Value == WalletConversionDirection.CreditToPoint)
        {
            UserWallet.ValidateCreditAmount(amount.Value);
            var points = (long)Math.Floor(amount.Value / settings.CreditToPointRate);
            var effectiveCredit = points * settings.CreditToPointRate;
            var remainder = amount.Value - effectiveCredit;

            return new WalletConversionQuoteResult(
                settings,
                direction,
                amount,
                effectiveCredit,
                remainder,
                points,
                null);
        }

        if (decimal.Truncate(amount.Value) != amount.Value)
        {
            throw new BusinessException(IdentityDomainErrorCodes.InvalidAmount);
        }

        var pts = (long)amount.Value;
        var resultingCredit = pts * settings.PointToCreditRate;

        return new WalletConversionQuoteResult(
            settings,
            direction,
            amount,
            null,
            null,
            null,
            resultingCredit);
    }

    public virtual async Task<WalletSingleOperationResult> TopUpCreditAsync(
        Guid userId,
        decimal amount,
        string idempotencyKey,
        string actorScopeKey,
        string? clientId,
        string referenceType,
        string referenceId,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        UserWallet.ValidateCreditAmount(amount);
        var normalizedKey = RequestHashHelper.ValidateAndNormalizeIdempotencyKey(idempotencyKey);
        var settings = await GetSettingsAsync(cancellationToken);
        if (amount > settings.MaxSingleCreditTopUp)
        {
            throw new BusinessException(IdentityDomainErrorCodes.AmountExceedsLimit);
        }

        var requestHash = RequestHashHelper.ComputeHash(
            "TOPUP_CREDIT", userId, "CREDIT", amount, null, null, referenceType, referenceId);

        var replay = await TryGetIdempotentReplayAsync(actorScopeKey, normalizedKey, requestHash, cancellationToken);
        if (replay.Count > 0)
        {
            var walletSnapshot = await _walletRepository.EnsureExistsAndLockAsync(userId, cancellationToken);
            return new WalletSingleOperationResult(walletSnapshot, replay[0], true, replay[0].Amount);
        }

        await EnsureUserEligibleAsync(userId, requireActiveUser: true, cancellationToken);
        var wallet = await _walletRepository.EnsureExistsAndLockAsync(userId, cancellationToken);

        var (before, after) = wallet.AddCredit(amount);
        var tx = new WalletTransaction(
            GuidGenerator.Create(),
            wallet.Id,
            userId,
            GuidGenerator.Create(),
            1,
            WalletAssetType.Credit,
            WalletTransactionType.TopUp,
            WalletTransactionDirection.In,
            amount,
            before,
            after,
            normalizedKey,
            actorScopeKey,
            requestHash,
            clientId: clientId,
            referenceType: referenceType,
            referenceId: referenceId,
            reason: reason);

        await _walletRepository.UpdateAsync(wallet, autoSave: false, cancellationToken: cancellationToken);
        await _transactionRepository.InsertAsync(tx, autoSave: true, cancellationToken: cancellationToken);

        return new WalletSingleOperationResult(wallet, tx, false, amount);
    }

    public virtual async Task<WalletSingleOperationResult> RewardPointsAsync(
        Guid userId,
        RewardPointsMode mode,
        long? directPoints,
        decimal? spendAmount,
        string idempotencyKey,
        string actorScopeKey,
        string? clientId,
        string? referenceType = null,
        string? referenceId = null,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedKey = RequestHashHelper.ValidateAndNormalizeIdempotencyKey(idempotencyKey);
        var settings = await GetSettingsAsync(cancellationToken);

        long pointsToAdd;
        decimal? rateSnapshot = null;

        if (mode == RewardPointsMode.Direct)
        {
            if (!directPoints.HasValue || directPoints.Value <= 0)
            {
                throw new BusinessException(IdentityDomainErrorCodes.InvalidAmount);
            }

            pointsToAdd = directPoints.Value;
        }
        else
        {
            if (!spendAmount.HasValue)
            {
                throw new BusinessException(IdentityDomainErrorCodes.InvalidAmount);
            }

            UserWallet.ValidateCreditAmount(spendAmount.Value);
            rateSnapshot = settings.CreditToPointRate;
            pointsToAdd = (long)Math.Floor(spendAmount.Value / settings.CreditToPointRate);
        }

        if (pointsToAdd > settings.MaxSinglePointOperation)
        {
            throw new BusinessException(IdentityDomainErrorCodes.AmountExceedsLimit);
        }

        var requestHash = RequestHashHelper.ComputeHash(
            $"REWARD_POINTS_{mode}",
            userId,
            "POINT",
            spendAmount,
            directPoints,
            null,
            referenceType,
            referenceId);

        var replay = await TryGetIdempotentReplayAsync(actorScopeKey, normalizedKey, requestHash, cancellationToken);
        if (replay.Count > 0)
        {
            var walletSnapshot = await _walletRepository.EnsureExistsAndLockAsync(userId, cancellationToken);
            return new WalletSingleOperationResult(walletSnapshot, replay[0], true, replay[0].Amount, replay[0].ConversionRateSnapshot);
        }

        await EnsureUserEligibleAsync(userId, requireActiveUser: true, cancellationToken);
        var wallet = await _walletRepository.EnsureExistsAndLockAsync(userId, cancellationToken);

        // When FromSpend yields 0 points (e.g. spend < 100,000 VND), do not insert a 0-amount ledger row.
        if (pointsToAdd == 0)
        {
            return new WalletSingleOperationResult(wallet, null, false, 0m, rateSnapshot);
        }

        var (before, after) = wallet.AddPoints(pointsToAdd);
        var tx = new WalletTransaction(
            GuidGenerator.Create(),
            wallet.Id,
            userId,
            GuidGenerator.Create(),
            1,
            WalletAssetType.Point,
            WalletTransactionType.Reward,
            WalletTransactionDirection.In,
            pointsToAdd,
            before,
            after,
            normalizedKey,
            actorScopeKey,
            requestHash,
            sourceSpendAmount: spendAmount,
            conversionRateSnapshot: rateSnapshot,
            clientId: clientId,
            referenceType: referenceType,
            referenceId: referenceId,
            reason: reason);

        await _walletRepository.UpdateAsync(wallet, autoSave: false, cancellationToken: cancellationToken);
        await _transactionRepository.InsertAsync(tx, autoSave: true, cancellationToken: cancellationToken);

        return new WalletSingleOperationResult(wallet, tx, false, pointsToAdd, rateSnapshot);
    }

    public virtual async Task<WalletSingleOperationResult> DeductCreditAsync(
        Guid userId,
        decimal amount,
        string idempotencyKey,
        string actorScopeKey,
        string? clientId,
        string? referenceType = null,
        string? referenceId = null,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        UserWallet.ValidateCreditAmount(amount);
        var normalizedKey = RequestHashHelper.ValidateAndNormalizeIdempotencyKey(idempotencyKey);
        var settings = await GetSettingsAsync(cancellationToken);
        if (amount > settings.MaxSingleCreditDeduct)
        {
            throw new BusinessException(IdentityDomainErrorCodes.AmountExceedsLimit);
        }

        var requestHash = RequestHashHelper.ComputeHash(
            "DEDUCT_CREDIT", userId, "CREDIT", amount, null, null, referenceType, referenceId);

        var replay = await TryGetIdempotentReplayAsync(actorScopeKey, normalizedKey, requestHash, cancellationToken);
        if (replay.Count > 0)
        {
            var walletSnapshot = await _walletRepository.EnsureExistsAndLockAsync(userId, cancellationToken);
            return new WalletSingleOperationResult(walletSnapshot, replay[0], true, replay[0].Amount);
        }

        await EnsureUserEligibleAsync(userId, requireActiveUser: true, cancellationToken);
        var wallet = await _walletRepository.EnsureExistsAndLockAsync(userId, cancellationToken);

        var (before, after) = wallet.DeductCredit(amount);
        var tx = new WalletTransaction(
            GuidGenerator.Create(),
            wallet.Id,
            userId,
            GuidGenerator.Create(),
            1,
            WalletAssetType.Credit,
            WalletTransactionType.Deduct,
            WalletTransactionDirection.Out,
            amount,
            before,
            after,
            normalizedKey,
            actorScopeKey,
            requestHash,
            clientId: clientId,
            referenceType: referenceType,
            referenceId: referenceId,
            reason: reason);

        await _walletRepository.UpdateAsync(wallet, autoSave: false, cancellationToken: cancellationToken);
        await _transactionRepository.InsertAsync(tx, autoSave: true, cancellationToken: cancellationToken);

        return new WalletSingleOperationResult(wallet, tx, false, amount);
    }

    public virtual async Task<WalletSingleOperationResult> DeductPointsAsync(
        Guid userId,
        long points,
        string idempotencyKey,
        string actorScopeKey,
        string? clientId,
        string? referenceType = null,
        string? referenceId = null,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        if (points <= 0)
        {
            throw new BusinessException(IdentityDomainErrorCodes.InvalidAmount);
        }

        var normalizedKey = RequestHashHelper.ValidateAndNormalizeIdempotencyKey(idempotencyKey);
        var settings = await GetSettingsAsync(cancellationToken);
        if (points > settings.MaxSinglePointOperation)
        {
            throw new BusinessException(IdentityDomainErrorCodes.AmountExceedsLimit);
        }

        var requestHash = RequestHashHelper.ComputeHash(
            "DEDUCT_POINTS", userId, "POINT", null, points, null, referenceType, referenceId);

        var replay = await TryGetIdempotentReplayAsync(actorScopeKey, normalizedKey, requestHash, cancellationToken);
        if (replay.Count > 0)
        {
            var walletSnapshot = await _walletRepository.EnsureExistsAndLockAsync(userId, cancellationToken);
            return new WalletSingleOperationResult(walletSnapshot, replay[0], true, replay[0].Amount);
        }

        await EnsureUserEligibleAsync(userId, requireActiveUser: true, cancellationToken);
        var wallet = await _walletRepository.EnsureExistsAndLockAsync(userId, cancellationToken);

        var (before, after) = wallet.DeductPoints(points);
        var tx = new WalletTransaction(
            GuidGenerator.Create(),
            wallet.Id,
            userId,
            GuidGenerator.Create(),
            1,
            WalletAssetType.Point,
            WalletTransactionType.Deduct,
            WalletTransactionDirection.Out,
            points,
            before,
            after,
            normalizedKey,
            actorScopeKey,
            requestHash,
            clientId: clientId,
            referenceType: referenceType,
            referenceId: referenceId,
            reason: reason);

        await _walletRepository.UpdateAsync(wallet, autoSave: false, cancellationToken: cancellationToken);
        await _transactionRepository.InsertAsync(tx, autoSave: true, cancellationToken: cancellationToken);

        return new WalletSingleOperationResult(wallet, tx, false, points);
    }

    public virtual async Task<WalletCombinedDeductResult> DeductCombinedAsync(
        Guid userId,
        decimal creditAmount,
        long points,
        string idempotencyKey,
        string actorScopeKey,
        string? clientId,
        string? referenceType = null,
        string? referenceId = null,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        if (creditAmount < 0m || points < 0L || (creditAmount == 0m && points == 0L))
        {
            throw new BusinessException(IdentityDomainErrorCodes.InvalidAmount);
        }

        if (creditAmount > 0m)
        {
            UserWallet.ValidateCreditAmount(creditAmount);
        }

        var normalizedKey = RequestHashHelper.ValidateAndNormalizeIdempotencyKey(idempotencyKey);
        var settings = await GetSettingsAsync(cancellationToken);

        if (creditAmount > settings.MaxSingleCreditDeduct || points > settings.MaxSinglePointOperation)
        {
            throw new BusinessException(IdentityDomainErrorCodes.AmountExceedsLimit);
        }

        var requestHash = RequestHashHelper.ComputeHash(
            "DEDUCT_COMBINED", userId, "BOTH", creditAmount, points, null, referenceType, referenceId);

        var replay = await TryGetIdempotentReplayAsync(actorScopeKey, normalizedKey, requestHash, cancellationToken);
        if (replay.Count > 0)
        {
            var walletSnapshot = await _walletRepository.EnsureExistsAndLockAsync(userId, cancellationToken);
            var replayCreditTx = replay.FirstOrDefault(t => t.AssetType == WalletAssetType.Credit);
            var replayPointTx = replay.FirstOrDefault(t => t.AssetType == WalletAssetType.Point);
            return new WalletCombinedDeductResult(
                walletSnapshot,
                replayCreditTx,
                replayPointTx,
                replay[0].CorrelationBatchId,
                true,
                replayCreditTx?.Amount ?? 0m,
                (long)(replayPointTx?.Amount ?? 0m));
        }

        await EnsureUserEligibleAsync(userId, requireActiveUser: true, cancellationToken);
        var wallet = await _walletRepository.EnsureExistsAndLockAsync(userId, cancellationToken);

        // Pre-check both balances atomically before mutating either asset.
        if (wallet.Status == WalletStatus.Frozen)
        {
            throw new BusinessException(IdentityDomainErrorCodes.WalletFrozen);
        }

        if (creditAmount > 0m && wallet.CreditBalance < creditAmount)
        {
            throw new BusinessException(IdentityDomainErrorCodes.InsufficientCredit);
        }

        if (points > 0L && wallet.PointBalance < points)
        {
            throw new BusinessException(IdentityDomainErrorCodes.InsufficientPoints);
        }

        var batchId = GuidGenerator.Create();
        short seq = 1;
        WalletTransaction? creditTx = null;
        WalletTransaction? pointTx = null;

        if (creditAmount > 0m)
        {
            var (cBefore, cAfter) = wallet.DeductCredit(creditAmount);
            creditTx = new WalletTransaction(
                GuidGenerator.Create(),
                wallet.Id,
                userId,
                batchId,
                seq++,
                WalletAssetType.Credit,
                WalletTransactionType.Deduct,
                WalletTransactionDirection.Out,
                creditAmount,
                cBefore,
                cAfter,
                normalizedKey,
                actorScopeKey,
                requestHash,
                clientId: clientId,
                referenceType: referenceType,
                referenceId: referenceId,
                reason: reason);
            await _transactionRepository.InsertAsync(creditTx, autoSave: false, cancellationToken: cancellationToken);
        }

        if (points > 0L)
        {
            var (pBefore, pAfter) = wallet.DeductPoints(points);
            pointTx = new WalletTransaction(
                GuidGenerator.Create(),
                wallet.Id,
                userId,
                batchId,
                seq,
                WalletAssetType.Point,
                WalletTransactionType.Deduct,
                WalletTransactionDirection.Out,
                points,
                pBefore,
                pAfter,
                normalizedKey,
                actorScopeKey,
                requestHash,
                clientId: clientId,
                referenceType: referenceType,
                referenceId: referenceId,
                reason: reason);
            await _transactionRepository.InsertAsync(pointTx, autoSave: false, cancellationToken: cancellationToken);
        }

        await _walletRepository.UpdateAsync(wallet, autoSave: true, cancellationToken: cancellationToken);

        return new WalletCombinedDeductResult(
            wallet,
            creditTx,
            pointTx,
            batchId,
            false,
            creditAmount,
            points);
    }

    public virtual async Task<WalletSingleOperationResult> RefundCreditAsync(
        Guid userId,
        Guid originalTransactionId,
        decimal amount,
        string idempotencyKey,
        string actorScopeKey,
        string? clientId,
        string reason,
        string? referenceType = null,
        string? referenceId = null,
        CancellationToken cancellationToken = default)
    {
        UserWallet.ValidateCreditAmount(amount);
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new BusinessException(IdentityDomainErrorCodes.InvalidAmount);
        }

        var normalizedKey = RequestHashHelper.ValidateAndNormalizeIdempotencyKey(idempotencyKey);
        var requestHash = RequestHashHelper.ComputeHash(
            "REFUND_CREDIT", userId, "CREDIT", amount, null, originalTransactionId, referenceType, referenceId);

        var replay = await TryGetIdempotentReplayAsync(actorScopeKey, normalizedKey, requestHash, cancellationToken);
        if (replay.Count > 0)
        {
            var walletSnapshot = await _walletRepository.EnsureExistsAndLockAsync(userId, cancellationToken);
            return new WalletSingleOperationResult(walletSnapshot, replay[0], true, replay[0].Amount);
        }

        await EnsureUserEligibleAsync(userId, requireActiveUser: false, cancellationToken);

        // Always lock wallet first, then original transaction row to prevent deadlocks and double-refund races.
        var wallet = await _walletRepository.EnsureExistsAndLockAsync(userId, cancellationToken);
        var originalTx = await _transactionRepository.GetForUpdateAsync(originalTransactionId, cancellationToken);
        if (originalTx == null)
        {
            throw new BusinessException(IdentityDomainErrorCodes.OriginalTransactionNotFound);
        }

        if (originalTx.UserId != userId ||
            originalTx.AssetType != WalletAssetType.Credit ||
            originalTx.TransactionType != WalletTransactionType.Deduct)
        {
            throw new BusinessException(IdentityDomainErrorCodes.InvalidRefundTarget);
        }

        originalTx.RecordRefund(amount);
        var (before, after) = wallet.AddCredit(amount);

        var refundTx = new WalletTransaction(
            GuidGenerator.Create(),
            wallet.Id,
            userId,
            GuidGenerator.Create(),
            1,
            WalletAssetType.Credit,
            WalletTransactionType.Refund,
            WalletTransactionDirection.In,
            amount,
            before,
            after,
            normalizedKey,
            actorScopeKey,
            requestHash,
            originalTransactionId: originalTx.Id,
            clientId: clientId,
            referenceType: referenceType ?? "ORDER_REFUND",
            referenceId: referenceId ?? originalTx.ReferenceId,
            reason: reason);

        await _transactionRepository.UpdateAsync(originalTx, autoSave: false, cancellationToken: cancellationToken);
        await _walletRepository.UpdateAsync(wallet, autoSave: false, cancellationToken: cancellationToken);
        await _transactionRepository.InsertAsync(refundTx, autoSave: true, cancellationToken: cancellationToken);

        return new WalletSingleOperationResult(wallet, refundTx, false, amount);
    }

    public virtual async Task<WalletSingleOperationResult> RefundPointsAsync(
        Guid userId,
        Guid originalTransactionId,
        long points,
        string idempotencyKey,
        string actorScopeKey,
        string? clientId,
        string reason,
        string? referenceType = null,
        string? referenceId = null,
        CancellationToken cancellationToken = default)
    {
        if (points <= 0 || string.IsNullOrWhiteSpace(reason))
        {
            throw new BusinessException(IdentityDomainErrorCodes.InvalidAmount);
        }

        var normalizedKey = RequestHashHelper.ValidateAndNormalizeIdempotencyKey(idempotencyKey);
        var requestHash = RequestHashHelper.ComputeHash(
            "REFUND_POINTS", userId, "POINT", null, points, originalTransactionId, referenceType, referenceId);

        var replay = await TryGetIdempotentReplayAsync(actorScopeKey, normalizedKey, requestHash, cancellationToken);
        if (replay.Count > 0)
        {
            var walletSnapshot = await _walletRepository.EnsureExistsAndLockAsync(userId, cancellationToken);
            return new WalletSingleOperationResult(walletSnapshot, replay[0], true, replay[0].Amount);
        }

        await EnsureUserEligibleAsync(userId, requireActiveUser: false, cancellationToken);

        // Lock wallet before original transaction row in consistent order.
        var wallet = await _walletRepository.EnsureExistsAndLockAsync(userId, cancellationToken);
        var originalTx = await _transactionRepository.GetForUpdateAsync(originalTransactionId, cancellationToken);
        if (originalTx == null)
        {
            throw new BusinessException(IdentityDomainErrorCodes.OriginalTransactionNotFound);
        }

        if (originalTx.UserId != userId ||
            originalTx.AssetType != WalletAssetType.Point ||
            originalTx.TransactionType != WalletTransactionType.Deduct)
        {
            throw new BusinessException(IdentityDomainErrorCodes.InvalidRefundTarget);
        }

        originalTx.RecordRefund(points);
        var (before, after) = wallet.AddPoints(points);

        var refundTx = new WalletTransaction(
            GuidGenerator.Create(),
            wallet.Id,
            userId,
            GuidGenerator.Create(),
            1,
            WalletAssetType.Point,
            WalletTransactionType.Refund,
            WalletTransactionDirection.In,
            points,
            before,
            after,
            normalizedKey,
            actorScopeKey,
            requestHash,
            originalTransactionId: originalTx.Id,
            clientId: clientId,
            referenceType: referenceType ?? "ORDER_REFUND",
            referenceId: referenceId ?? originalTx.ReferenceId,
            reason: reason);

        await _transactionRepository.UpdateAsync(originalTx, autoSave: false, cancellationToken: cancellationToken);
        await _walletRepository.UpdateAsync(wallet, autoSave: false, cancellationToken: cancellationToken);
        await _transactionRepository.InsertAsync(refundTx, autoSave: true, cancellationToken: cancellationToken);

        return new WalletSingleOperationResult(wallet, refundTx, false, points);
    }

    public virtual async Task<WalletConversionResult> ConvertAsync(
        Guid userId,
        WalletConversionDirection direction,
        long? targetPoints,
        decimal? creditAmount,
        long? pointsToConvert,
        string idempotencyKey,
        string actorScopeKey,
        string? clientId,
        CancellationToken cancellationToken = default)
    {
        var normalizedKey = RequestHashHelper.ValidateAndNormalizeIdempotencyKey(idempotencyKey);
        var settings = await GetSettingsAsync(cancellationToken);

        decimal appliedRate;
        decimal creditDelta;
        long pointsDelta;

        if (direction == WalletConversionDirection.CreditToPoint)
        {
            if (!settings.EnableCreditToPoint)
            {
                throw new BusinessException(IdentityDomainErrorCodes.ConversionDirectionDisabled);
            }

            appliedRate = settings.CreditToPointRate;

            if (targetPoints.HasValue)
            {
                if (targetPoints.Value <= 0)
                {
                    throw new BusinessException(IdentityDomainErrorCodes.InvalidAmount);
                }

                pointsDelta = targetPoints.Value;
                creditDelta = pointsDelta * appliedRate;
            }
            else if (creditAmount.HasValue)
            {
                UserWallet.ValidateCreditAmount(creditAmount.Value);
                pointsDelta = (long)Math.Floor(creditAmount.Value / appliedRate);
                if (pointsDelta <= 0)
                {
                    throw new BusinessException(IdentityDomainErrorCodes.BelowMinimumConversionUnit);
                }

                // Only deduct exact multiples of the conversion rate so remainder stays untouched in the wallet.
                creditDelta = pointsDelta * appliedRate;
            }
            else
            {
                throw new BusinessException(IdentityDomainErrorCodes.InvalidAmount);
            }

            if (creditDelta > settings.MaxSingleConversionCredit)
            {
                throw new BusinessException(IdentityDomainErrorCodes.AmountExceedsLimit);
            }
        }
        else
        {
            if (!settings.EnablePointToCredit)
            {
                throw new BusinessException(IdentityDomainErrorCodes.ConversionDirectionDisabled);
            }

            if (!pointsToConvert.HasValue || pointsToConvert.Value <= 0)
            {
                throw new BusinessException(IdentityDomainErrorCodes.InvalidAmount);
            }

            if (pointsToConvert.Value > settings.MaxSinglePointOperation)
            {
                throw new BusinessException(IdentityDomainErrorCodes.AmountExceedsLimit);
            }

            appliedRate = settings.PointToCreditRate;
            pointsDelta = pointsToConvert.Value;
            creditDelta = pointsDelta * appliedRate;
        }

        var requestHash = RequestHashHelper.ComputeHash(
            $"CONVERT_{direction}",
            userId,
            direction.ToString(),
            creditAmount,
            targetPoints ?? pointsToConvert,
            null,
            "CONVERSION",
            null);

        var replay = await TryGetIdempotentReplayAsync(actorScopeKey, normalizedKey, requestHash, cancellationToken);
        if (replay.Count >= 2)
        {
            var walletSnapshot = await _walletRepository.EnsureExistsAndLockAsync(userId, cancellationToken);
            var debit = replay[0];
            var credit = replay[1];
            return new WalletConversionResult(
                walletSnapshot,
                debit,
                credit,
                debit.CorrelationBatchId,
                true,
                direction,
                debit.ConversionRateSnapshot ?? appliedRate,
                direction == WalletConversionDirection.CreditToPoint ? debit.Amount : 0m,
                direction == WalletConversionDirection.PointToCredit ? credit.Amount : 0m,
                direction == WalletConversionDirection.PointToCredit ? (long)debit.Amount : 0L,
                direction == WalletConversionDirection.CreditToPoint ? (long)credit.Amount : 0L);
        }

        await EnsureUserEligibleAsync(userId, requireActiveUser: true, cancellationToken);
        var wallet = await _walletRepository.EnsureExistsAndLockAsync(userId, cancellationToken);
        var batchId = GuidGenerator.Create();

        WalletTransaction debitTx;
        WalletTransaction creditTx;

        if (direction == WalletConversionDirection.CreditToPoint)
        {
            var (cBefore, cAfter) = wallet.DeductCredit(creditDelta);
            var (pBefore, pAfter) = wallet.AddPoints(pointsDelta);

            debitTx = new WalletTransaction(
                GuidGenerator.Create(),
                wallet.Id,
                userId,
                batchId,
                1,
                WalletAssetType.Credit,
                WalletTransactionType.ConvertOut,
                WalletTransactionDirection.Out,
                creditDelta,
                cBefore,
                cAfter,
                normalizedKey,
                actorScopeKey,
                requestHash,
                conversionRateSnapshot: appliedRate,
                clientId: clientId,
                referenceType: "CONVERSION",
                reason: "Convert credit to loyalty points");

            creditTx = new WalletTransaction(
                GuidGenerator.Create(),
                wallet.Id,
                userId,
                batchId,
                2,
                WalletAssetType.Point,
                WalletTransactionType.ConvertIn,
                WalletTransactionDirection.In,
                pointsDelta,
                pBefore,
                pAfter,
                normalizedKey,
                actorScopeKey,
                requestHash,
                conversionRateSnapshot: appliedRate,
                clientId: clientId,
                referenceType: "CONVERSION",
                reason: "Convert credit to loyalty points");
        }
        else
        {
            var (pBefore, pAfter) = wallet.DeductPoints(pointsDelta);
            var (cBefore, cAfter) = wallet.AddCredit(creditDelta);

            debitTx = new WalletTransaction(
                GuidGenerator.Create(),
                wallet.Id,
                userId,
                batchId,
                1,
                WalletAssetType.Point,
                WalletTransactionType.ConvertOut,
                WalletTransactionDirection.Out,
                pointsDelta,
                pBefore,
                pAfter,
                normalizedKey,
                actorScopeKey,
                requestHash,
                conversionRateSnapshot: appliedRate,
                clientId: clientId,
                referenceType: "CONVERSION",
                reason: "Convert loyalty points to credit");

            creditTx = new WalletTransaction(
                GuidGenerator.Create(),
                wallet.Id,
                userId,
                batchId,
                2,
                WalletAssetType.Credit,
                WalletTransactionType.ConvertIn,
                WalletTransactionDirection.In,
                creditDelta,
                cBefore,
                cAfter,
                normalizedKey,
                actorScopeKey,
                requestHash,
                conversionRateSnapshot: appliedRate,
                clientId: clientId,
                referenceType: "CONVERSION",
                reason: "Convert loyalty points to credit");
        }

        await _transactionRepository.InsertAsync(debitTx, autoSave: false, cancellationToken: cancellationToken);
        await _transactionRepository.InsertAsync(creditTx, autoSave: false, cancellationToken: cancellationToken);
        await _walletRepository.UpdateAsync(wallet, autoSave: true, cancellationToken: cancellationToken);

        return new WalletConversionResult(
            wallet,
            debitTx,
            creditTx,
            batchId,
            false,
            direction,
            appliedRate,
            direction == WalletConversionDirection.CreditToPoint ? creditDelta : 0m,
            direction == WalletConversionDirection.PointToCredit ? creditDelta : 0m,
            direction == WalletConversionDirection.PointToCredit ? pointsDelta : 0L,
            direction == WalletConversionDirection.CreditToPoint ? pointsDelta : 0L);
    }

    public virtual async Task<WalletSingleOperationResult> AdminAdjustAsync(
        Guid userId,
        WalletAssetType assetType,
        WalletTransactionDirection direction,
        decimal amount,
        string reason,
        string idempotencyKey,
        string actorScopeKey,
        string? clientId,
        string? referenceId = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < WalletConsts.MinAdminReasonLength)
        {
            throw new BusinessException(IdentityDomainErrorCodes.InvalidAmount);
        }

        if (assetType == WalletAssetType.Credit)
        {
            UserWallet.ValidateCreditAmount(amount);
        }
        else if (amount <= 0m || decimal.Truncate(amount) != amount)
        {
            throw new BusinessException(IdentityDomainErrorCodes.InvalidAmount);
        }

        var normalizedKey = RequestHashHelper.ValidateAndNormalizeIdempotencyKey(idempotencyKey);
        var requestHash = RequestHashHelper.ComputeHash(
            $"ADMIN_ADJUST_{direction}",
            userId,
            assetType.ToString(),
            assetType == WalletAssetType.Credit ? amount : null,
            assetType == WalletAssetType.Point ? (long)amount : null,
            null,
            "ADMIN",
            referenceId);

        var replay = await TryGetIdempotentReplayAsync(actorScopeKey, normalizedKey, requestHash, cancellationToken);
        if (replay.Count > 0)
        {
            var walletSnapshot = await _walletRepository.EnsureExistsAndLockAsync(userId, cancellationToken);
            return new WalletSingleOperationResult(walletSnapshot, replay[0], true, replay[0].Amount);
        }

        await EnsureUserEligibleAsync(userId, requireActiveUser: false, cancellationToken);
        var wallet = await _walletRepository.EnsureExistsAndLockAsync(userId, cancellationToken);

        decimal before;
        decimal after;

        if (assetType == WalletAssetType.Credit)
        {
            (before, after) = direction == WalletTransactionDirection.In
                ? wallet.AddCredit(amount)
                : wallet.DeductCredit(amount, bypassFreezeCheck: true);
        }
        else
        {
            var pts = (long)amount;
            (before, after) = direction == WalletTransactionDirection.In
                ? wallet.AddPoints(pts)
                : wallet.DeductPoints(pts, bypassFreezeCheck: true);
        }

        var tx = new WalletTransaction(
            GuidGenerator.Create(),
            wallet.Id,
            userId,
            GuidGenerator.Create(),
            1,
            assetType,
            WalletTransactionType.AdminAdjust,
            direction,
            amount,
            before,
            after,
            normalizedKey,
            actorScopeKey,
            requestHash,
            clientId: clientId,
            referenceType: "ADMIN",
            referenceId: referenceId,
            reason: reason);

        await _walletRepository.UpdateAsync(wallet, autoSave: false, cancellationToken: cancellationToken);
        await _transactionRepository.InsertAsync(tx, autoSave: true, cancellationToken: cancellationToken);

        return new WalletSingleOperationResult(wallet, tx, false, amount);
    }

    /// <summary>
    /// Grants the configured one-time welcome credit and/or loyalty points to a newly created active user.
    /// Returns null without creating a wallet row when welcome bonus is disabled or configured amounts are zero.
    /// </summary>
    public virtual async Task<WalletWelcomeBonusResult?> GrantWelcomeBonusAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var settings = await GetSettingsAsync(cancellationToken);
        if (!settings.EnableWelcomeBonus ||
            (settings.WelcomeBonusCredit <= 0m && settings.WelcomeBonusPoints <= 0L))
        {
            return null;
        }

        var actorScopeKey = WalletConsts.WelcomeBonusActorScopeKey;
        var idempotencyKey = $"welcome-bonus:{userId:D}";
        var referenceId = userId.ToString("D");

        var existing = await _transactionRepository.FindByIdempotencyKeyAsync(
            actorScopeKey,
            idempotencyKey,
            cancellationToken);

        if (existing.Count > 0)
        {
            var walletSnapshot = await _walletRepository.EnsureExistsAndLockAsync(userId, cancellationToken);
            var existingCreditTx = existing.FirstOrDefault(x => x.AssetType == WalletAssetType.Credit);
            var existingPointTx = existing.FirstOrDefault(x => x.AssetType == WalletAssetType.Point);

            return new WalletWelcomeBonusResult(
                walletSnapshot,
                existingCreditTx,
                existingPointTx,
                existing[0].CorrelationBatchId,
                true,
                existingCreditTx?.Amount ?? 0m,
                existingPointTx != null ? (long)existingPointTx.Amount : 0L);
        }

        await EnsureUserEligibleAsync(userId, requireActiveUser: true, cancellationToken);
        var wallet = await _walletRepository.EnsureExistsAndLockAsync(userId, cancellationToken);

        var batchId = GuidGenerator.Create();
        var requestHash = RequestHashHelper.ComputeHash(
            "WELCOME_BONUS",
            userId,
            "COMBINED",
            settings.WelcomeBonusCredit > 0m ? settings.WelcomeBonusCredit : null,
            settings.WelcomeBonusPoints > 0L ? settings.WelcomeBonusPoints : null,
            null,
            WalletConsts.WelcomeBonusReferenceType,
            referenceId);

        short entrySequence = 1;
        WalletTransaction? creditTx = null;
        WalletTransaction? pointTx = null;

        if (settings.WelcomeBonusCredit > 0m)
        {
            var (creditBefore, creditAfter) = wallet.AddCredit(settings.WelcomeBonusCredit);
            creditTx = new WalletTransaction(
                GuidGenerator.Create(),
                wallet.Id,
                userId,
                batchId,
                entrySequence++,
                WalletAssetType.Credit,
                WalletTransactionType.WelcomeBonus,
                WalletTransactionDirection.In,
                settings.WelcomeBonusCredit,
                creditBefore,
                creditAfter,
                idempotencyKey,
                actorScopeKey,
                requestHash,
                clientId: null,
                referenceType: WalletConsts.WelcomeBonusReferenceType,
                referenceId: referenceId,
                reason: WalletConsts.WelcomeBonusDefaultReason);

            await _transactionRepository.InsertAsync(creditTx, autoSave: false, cancellationToken: cancellationToken);
        }

        if (settings.WelcomeBonusPoints > 0L)
        {
            var (pointsBefore, pointsAfter) = wallet.AddPoints(settings.WelcomeBonusPoints);
            pointTx = new WalletTransaction(
                GuidGenerator.Create(),
                wallet.Id,
                userId,
                batchId,
                entrySequence++,
                WalletAssetType.Point,
                WalletTransactionType.WelcomeBonus,
                WalletTransactionDirection.In,
                settings.WelcomeBonusPoints,
                pointsBefore,
                pointsAfter,
                idempotencyKey,
                actorScopeKey,
                requestHash,
                clientId: null,
                referenceType: WalletConsts.WelcomeBonusReferenceType,
                referenceId: referenceId,
                reason: WalletConsts.WelcomeBonusDefaultReason);

            await _transactionRepository.InsertAsync(pointTx, autoSave: false, cancellationToken: cancellationToken);
        }

        await _walletRepository.UpdateAsync(wallet, autoSave: true, cancellationToken: cancellationToken);

        return new WalletWelcomeBonusResult(
            wallet,
            creditTx,
            pointTx,
            batchId,
            false,
            creditTx?.Amount ?? 0m,
            pointTx != null ? (long)pointTx.Amount : 0L);
    }

    public virtual async Task<UserWallet> SetWalletStatusAsync(
        Guid userId,
        WalletStatus status,
        string? reason,
        Guid? adminUserId,
        CancellationToken cancellationToken = default)
    {
        await EnsureUserEligibleAsync(userId, requireActiveUser: false, cancellationToken);
        var wallet = await _walletRepository.EnsureExistsAndLockAsync(userId, cancellationToken);

        if (status == WalletStatus.Frozen)
        {
            wallet.Freeze(reason ?? string.Empty, adminUserId, Clock.Now);
        }
        else
        {
            wallet.Unfreeze();
        }

        await _walletRepository.UpdateAsync(wallet, autoSave: true, cancellationToken: cancellationToken);
        return wallet;
    }

    private async Task EnsureUserEligibleAsync(
        Guid userId,
        bool requireActiveUser,
        CancellationToken cancellationToken)
    {
        var user = await _userRepository.FindAsync(userId, includeDetails: false, cancellationToken: cancellationToken);
        if (user == null)
        {
            throw new BusinessException(IdentityDomainErrorCodes.WalletUserNotFound);
        }

        if (requireActiveUser && !user.IsActive)
        {
            throw new BusinessException(IdentityDomainErrorCodes.WalletUserInactive);
        }
    }

    private async Task<List<WalletTransaction>> TryGetIdempotentReplayAsync(
        string actorScopeKey,
        string normalizedIdempotencyKey,
        string requestHash,
        CancellationToken cancellationToken)
    {
        var existing = await _transactionRepository.FindByIdempotencyKeyAsync(
            actorScopeKey,
            normalizedIdempotencyKey,
            cancellationToken);

        if (existing.Count == 0)
        {
            return existing;
        }

        if (!string.Equals(existing[0].RequestHash, requestHash, StringComparison.Ordinal))
        {
            throw new BusinessException(IdentityDomainErrorCodes.IdempotencyPayloadMismatch);
        }

        return existing;
    }

    private async Task<decimal> GetDecimalSettingAsync(string name, decimal fallback)
    {
        var raw = await _settingProvider.GetOrNullAsync(name);
        return decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) && parsed > 0m
            ? parsed
            : fallback;
    }

    private async Task<long> GetLongSettingAsync(string name, long fallback)
    {
        var raw = await _settingProvider.GetOrNullAsync(name);
        return long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) && parsed > 0L
            ? parsed
            : fallback;
    }

    private async Task<decimal> GetWelcomeBonusCreditAsync()
    {
        var dbRaw = await _settingProvider.GetOrNullAsync(IdentitySettings.WelcomeBonusCredit);
        if (dbRaw != null)
        {
            return TryParseNonNegativeCredit(dbRaw, "DB setting", IdentitySettings.WelcomeBonusCredit);
        }

        var envRaw = _configuration[WalletConsts.WelcomeBonusCreditConfigPath];
        return TryParseNonNegativeCredit(envRaw, "configuration", WalletConsts.WelcomeBonusCreditConfigPath);
    }

    private async Task<long> GetWelcomeBonusPointsAsync()
    {
        var dbRaw = await _settingProvider.GetOrNullAsync(IdentitySettings.WelcomeBonusPoints);
        if (dbRaw != null)
        {
            return TryParseNonNegativePoints(dbRaw, "DB setting", IdentitySettings.WelcomeBonusPoints);
        }

        var envRaw = _configuration[WalletConsts.WelcomeBonusPointsConfigPath];
        return TryParseNonNegativePoints(envRaw, "configuration", WalletConsts.WelcomeBonusPointsConfigPath);
    }

    private async Task<bool> GetWelcomeBonusEnabledAsync(decimal credit, long points)
    {
        var dbRaw = await _settingProvider.GetOrNullAsync(IdentitySettings.EnableWelcomeBonus);
        if (dbRaw != null)
        {
            if (bool.TryParse(dbRaw, out var dbEnabled))
            {
                return dbEnabled;
            }

            Logger.LogWarning("Invalid boolean value '{Value}' for DB setting '{Setting}'. Disabling welcome bonus.", dbRaw, IdentitySettings.EnableWelcomeBonus);
            return false;
        }

        var envRaw = _configuration[WalletConsts.WelcomeBonusEnabledConfigPath];
        if (!string.IsNullOrWhiteSpace(envRaw))
        {
            if (bool.TryParse(envRaw.Trim(), out var envEnabled))
            {
                return envEnabled;
            }

            Logger.LogWarning("Invalid boolean value '{Value}' for configuration '{Path}'. Disabling welcome bonus.", envRaw, WalletConsts.WelcomeBonusEnabledConfigPath);
            return false;
        }

        // When Enabled is omitted from environment config, automatically enable if positive credit or points are configured.
        return credit > 0m || points > 0L;
    }

    private decimal TryParseNonNegativeCredit(string? raw, string source, string key)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return 0m;
        }

        if (decimal.TryParse(raw.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) &&
            parsed >= 0m &&
            decimal.Round(parsed, 2) == parsed)
        {
            return parsed;
        }

        Logger.LogWarning("Invalid welcome bonus credit value '{Value}' from {Source} '{Key}'. Falling back to 0.", raw, source, key);
        return 0m;
    }

    private long TryParseNonNegativePoints(string? raw, string source, string key)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return 0L;
        }

        if (long.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) &&
            parsed >= 0L)
        {
            return parsed;
        }

        Logger.LogWarning("Invalid welcome bonus points value '{Value}' from {Source} '{Key}'. Falling back to 0.", raw, source, key);
        return 0L;
    }
}
