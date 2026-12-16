using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using QuickBite.Identity.MyProfile;
using QuickBite.Identity.Wallets.Dtos;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Volo.Abp.Security.Claims;
using Volo.Abp.Settings;
using Xunit;

namespace QuickBite.Identity.Wallets;

public abstract class WalletAppServiceTests<TStartupModule> : IdentityApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IWalletAppService _walletAppService;
    private readonly IMyProfileAppService _myProfileAppService;
    private readonly IdentityUserManager _userManager;
    private readonly ICurrentPrincipalAccessor _principalAccessor;

    protected WalletAppServiceTests()
    {
        _walletAppService = GetRequiredService<IWalletAppService>();
        _myProfileAppService = GetRequiredService<IMyProfileAppService>();
        _userManager = GetRequiredService<IdentityUserManager>();
        _principalAccessor = GetRequiredService<ICurrentPrincipalAccessor>();
    }

    private async Task<IdentityUser> CreateActiveUserAsync(string prefix = "walletuser")
    {
        var userId = Guid.NewGuid();
        var userName = $"{prefix}_{userId:N}"[..24];
        var user = new IdentityUser(userId, userName, $"{userName}@quickbite.test");
        user.SetIsActive(true);

        await WithUnitOfWorkAsync(async () =>
        {
            var identityResult = await _userManager.CreateAsync(user, "WalletTest@12345!");
            identityResult.Succeeded.ShouldBeTrue(
                string.Join("; ", identityResult.Errors.Select(e => e.Description)));
        });

        return user;
    }

    private IDisposable UseUserPrincipal(IdentityUser user)
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new List<Claim>
        {
            new(AbpClaimTypes.UserId, user.Id.ToString("D")),
            new(AbpClaimTypes.UserName, user.UserName),
            new(AbpClaimTypes.Email, user.Email)
        }, "TestAuth"));

        return _principalAccessor.Change(principal);
    }

    private IDisposable UseWalletClientPrincipal(string clientId = "quickbite_wallet_service")
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new List<Claim>
        {
            new("client_id", clientId),
            new("sub", clientId),
            new("oi_scp", WalletConsts.ScopeName)
        }, "TestAuth"));

        return _principalAccessor.Change(principal);
    }

    [Fact]
    public async Task CreditToPoint_Conversion_Should_Always_Be_Rejected_As_Disabled()
    {
        var user = await CreateActiveUserAsync("conv");

        using (UseWalletClientPrincipal())
        {
            var topUp = await _walletAppService.TopUpCreditAsync(
                user.Id,
                new TopUpCreditInputDto
                {
                    Amount = 250_000m,
                    ReferenceType = "PAYMENT",
                    ReferenceId = "PAY-001",
                    Reason = "Initial top-up"
                },
                $"idem-topup-{Guid.NewGuid():N}");

            topUp.CreditBalanceAfter.ShouldBe(250_000m);
        }

        using (UseUserPrincipal(user))
        {
            var ex = await Should.ThrowAsync<BusinessException>(() =>
                _walletAppService.ConvertMyWalletAsync(
                    new ConvertWalletAssetInputDto
                    {
                        Direction = WalletConversionDirection.CreditToPoint,
                        CreditAmount = 250_000m
                    },
                    $"idem-conv-{Guid.NewGuid():N}"));

            ex.Code.ShouldBe(IdentityDomainErrorCodes.ConversionDirectionDisabled);

            var wallet = await _walletAppService.GetMyWalletAsync();
            wallet.CreditBalance.ShouldBe(250_000m);
            wallet.PointBalance.ShouldBe(0L);
            wallet.ConversionPolicy.EnableCreditToPoint.ShouldBeFalse();
        }
    }

    [Fact]
    public async Task RewardPoints_FromSpend_Should_Award_Floored_Points_And_Skip_Zero_Ledger_Row()
    {
        var user = await CreateActiveUserAsync("reward");

        using (UseWalletClientPrincipal())
        {
            var reward1 = await _walletAppService.RewardPointsAsync(
                user.Id,
                new RewardPointsInputDto
                {
                    Mode = RewardPointsMode.FromSpend,
                    SpendAmount = 385_000m,
                    ReferenceType = "ORDER",
                    ReferenceId = "ORD-385"
                },
                $"idem-rwd1-{Guid.NewGuid():N}");

            reward1.Amount.ShouldBe(3m);
            reward1.PointBalanceAfter.ShouldBe(3L);
            reward1.TransactionId.ShouldNotBeNull();

            var reward2 = await _walletAppService.RewardPointsAsync(
                user.Id,
                new RewardPointsInputDto
                {
                    Mode = RewardPointsMode.FromSpend,
                    SpendAmount = 99_000m,
                    ReferenceType = "ORDER",
                    ReferenceId = "ORD-099"
                },
                $"idem-rwd2-{Guid.NewGuid():N}");

            reward2.Amount.ShouldBe(0m);
            reward2.PointBalanceAfter.ShouldBe(3L);
            reward2.TransactionId.ShouldBeNull();

            var history = await _walletAppService.GetUserTransactionsAsync(
                user.Id,
                new GetWalletTransactionsInput { MaxResultCount = 20 });

            history.TotalCount.ShouldBe(1);
            history.Items[0].Amount.ShouldBe(3m);
        }
    }

    [Fact]
    public async Task PointToCredit_Should_Use_Default_Rate_And_Respect_Admin_Toggle()
    {
        var user = await CreateActiveUserAsync("p2c");

        using (UseWalletClientPrincipal())
        {
            await _walletAppService.RewardPointsAsync(
                user.Id,
                new RewardPointsInputDto
                {
                    Mode = RewardPointsMode.Direct,
                    Points = 10,
                    ReferenceType = "PROMO",
                    ReferenceId = "PROMO-10"
                },
                $"idem-p2c-rwd-{Guid.NewGuid():N}");
        }

        // Enabled by default with 1 pt = 100,000 VND
        using (UseUserPrincipal(user))
        {
            var defaultResult = await _walletAppService.ConvertMyWalletAsync(
                new ConvertWalletAssetInputDto
                {
                    Direction = WalletConversionDirection.PointToCredit,
                    PointsToConvert = 2
                },
                $"idem-p2c-def-{Guid.NewGuid():N}");

            defaultResult.PointsDeducted.ShouldBe(2L);
            defaultResult.CreditAdded.ShouldBe(200_000m);
            defaultResult.PointBalanceAfter.ShouldBe(8L);
            defaultResult.CreditBalanceAfter.ShouldBe(200_000m);
        }

        // Admin disables PointToCredit
        await _walletAppService.UpdateConversionRateSettingsAsync(new UpdateConversionRateSettingsDto
        {
            EnableCreditToPoint = false,
            CreditToPointRate = 100_000m,
            EnablePointToCredit = false,
            PointToCreditRate = 100_000m,
            MaxSingleCreditTopUp = 50_000_000m,
            MaxSingleCreditDeduct = 20_000_000m,
            MaxSingleConversionCredit = 10_000_000m,
            MaxSinglePointOperation = 100_000L
        });

        using (UseUserPrincipal(user))
        {
            var disabledEx = await Should.ThrowAsync<BusinessException>(() =>
                _walletAppService.ConvertMyWalletAsync(
                    new ConvertWalletAssetInputDto
                    {
                        Direction = WalletConversionDirection.PointToCredit,
                        PointsToConvert = 3
                    },
                    $"idem-p2c-fail-{Guid.NewGuid():N}"));

            disabledEx.Code.ShouldBe(IdentityDomainErrorCodes.ConversionDirectionDisabled);
        }

        // Admin re-enables PointToCredit with custom rate
        await _walletAppService.UpdateConversionRateSettingsAsync(new UpdateConversionRateSettingsDto
        {
            EnableCreditToPoint = false,
            CreditToPointRate = 100_000m,
            EnablePointToCredit = true,
            PointToCreditRate = 1_000m,
            MaxSingleCreditTopUp = 50_000_000m,
            MaxSingleCreditDeduct = 20_000_000m,
            MaxSingleConversionCredit = 10_000_000m,
            MaxSinglePointOperation = 100_000L
        });

        using (UseUserPrincipal(user))
        {
            var result = await _walletAppService.ConvertMyWalletAsync(
                new ConvertWalletAssetInputDto
                {
                    Direction = WalletConversionDirection.PointToCredit,
                    PointsToConvert = 5
                },
                $"idem-p2c-ok-{Guid.NewGuid():N}");

            result.PointsDeducted.ShouldBe(5L);
            result.CreditAdded.ShouldBe(5_000m);
            result.PointBalanceAfter.ShouldBe(3L);
            result.CreditBalanceAfter.ShouldBe(205_000m);
        }
    }

    [Fact]
    public async Task DeductCombined_Should_Rollback_Atomically_When_One_Asset_Is_Insufficient()
    {
        var user = await CreateActiveUserAsync("atomic");

        using (UseWalletClientPrincipal())
        {
            await _walletAppService.TopUpCreditAsync(
                user.Id,
                new TopUpCreditInputDto
                {
                    Amount = 100_000m,
                    ReferenceType = "PAYMENT",
                    ReferenceId = "PAY-ATOMIC"
                },
                $"idem-atom-top-{Guid.NewGuid():N}");

            await _walletAppService.RewardPointsAsync(
                user.Id,
                new RewardPointsInputDto
                {
                    Mode = RewardPointsMode.Direct,
                    Points = 1,
                    ReferenceType = "PROMO",
                    ReferenceId = "PROMO-1"
                },
                $"idem-atom-pt-{Guid.NewGuid():N}");

            // Credit is sufficient (50,000 <= 100,000), but points are insufficient (5 > 1).
            var ex = await Should.ThrowAsync<BusinessException>(() =>
                _walletAppService.DeductCombinedAsync(
                    user.Id,
                    new DeductCombinedInputDto
                    {
                        CreditAmount = 50_000m,
                        Points = 5,
                        ReferenceType = "ORDER",
                        ReferenceId = "ORD-FAIL"
                    },
                    $"idem-atom-fail-{Guid.NewGuid():N}"));

            ex.Code.ShouldBe(IdentityDomainErrorCodes.InsufficientPoints);

            var wallet = await _walletAppService.GetUserWalletAsync(user.Id);
            wallet.CreditBalance.ShouldBe(100_000m);
            wallet.PointBalance.ShouldBe(1L);
        }
    }

    [Fact]
    public async Task Strict_Linked_Refund_Should_Enforce_Cumulative_Cap_And_User_Ownership()
    {
        var userA = await CreateActiveUserAsync("refA");
        var userB = await CreateActiveUserAsync("refB");
        Guid deductTxId;

        using (UseWalletClientPrincipal())
        {
            await _walletAppService.TopUpCreditAsync(
                userA.Id,
                new TopUpCreditInputDto
                {
                    Amount = 150_000m,
                    ReferenceType = "PAYMENT",
                    ReferenceId = "PAY-REF"
                },
                $"idem-ref-top-{Guid.NewGuid():N}");

            var deduct = await _walletAppService.DeductCreditAsync(
                userA.Id,
                new DeductCreditInputDto
                {
                    Amount = 50_000m,
                    ReferenceType = "ORDER",
                    ReferenceId = "ORD-REF"
                },
                $"idem-ref-ded-{Guid.NewGuid():N}");

            deductTxId = deduct.TransactionId!.Value;

            var refund1 = await _walletAppService.RefundCreditAsync(
                userA.Id,
                new RefundCreditInputDto
                {
                    OriginalTransactionId = deductTxId,
                    Amount = 20_000m,
                    ReferenceType = "ORDER_REFUND",
                    ReferenceId = "ORD-REF-1",
                    Reason = "Partial item unavailable"
                },
                $"idem-ref-1-{Guid.NewGuid():N}");
            refund1.CreditBalanceAfter.ShouldBe(120_000m);

            var refund2 = await _walletAppService.RefundCreditAsync(
                userA.Id,
                new RefundCreditInputDto
                {
                    OriginalTransactionId = deductTxId,
                    Amount = 30_000m,
                    ReferenceType = "ORDER_REFUND",
                    ReferenceId = "ORD-REF-2",
                    Reason = "Remaining order cancelled"
                },
                $"idem-ref-2-{Guid.NewGuid():N}");
            refund2.CreditBalanceAfter.ShouldBe(150_000m);

            var overRefundEx = await Should.ThrowAsync<BusinessException>(() =>
                _walletAppService.RefundCreditAsync(
                    userA.Id,
                    new RefundCreditInputDto
                    {
                        OriginalTransactionId = deductTxId,
                        Amount = 1m,
                        ReferenceType = "ORDER_REFUND",
                        ReferenceId = "ORD-REF-3",
                        Reason = "Over refund attempt"
                    },
                    $"idem-ref-3-{Guid.NewGuid():N}"));
            overRefundEx.Code.ShouldBe(IdentityDomainErrorCodes.RefundExceedsOriginalAmount);

            // Cross-user refund attempt using User A's transaction ID for User B must be rejected.
            var crossUserEx = await Should.ThrowAsync<BusinessException>(() =>
                _walletAppService.RefundCreditAsync(
                    userB.Id,
                    new RefundCreditInputDto
                    {
                        OriginalTransactionId = deductTxId,
                        Amount = 10_000m,
                        ReferenceType = "ORDER_REFUND",
                        ReferenceId = "ORD-CROSS",
                        Reason = "Cross-user refund attempt"
                    },
                    $"idem-ref-cross-{Guid.NewGuid():N}"));
            crossUserEx.Code.ShouldBe(IdentityDomainErrorCodes.InvalidRefundTarget);
        }
    }

    [Fact]
    public async Task Idempotency_Should_Replay_Identical_Requests_And_Reject_Tampered_Payloads()
    {
        var user = await CreateActiveUserAsync("idem");
        var idemKey = $"idem-replay-{Guid.NewGuid():N}";

        using (UseWalletClientPrincipal())
        {
            var first = await _walletAppService.TopUpCreditAsync(
                user.Id,
                new TopUpCreditInputDto
                {
                    Amount = 200_000m,
                    ReferenceType = "PAYMENT",
                    ReferenceId = "PAY-IDEM"
                },
                idemKey);

            first.IsIdempotentReplay.ShouldBeFalse();
            first.CreditBalanceAfter.ShouldBe(200_000m);

            var replay = await _walletAppService.TopUpCreditAsync(
                user.Id,
                new TopUpCreditInputDto
                {
                    Amount = 200_000m,
                    ReferenceType = "PAYMENT",
                    ReferenceId = "PAY-IDEM"
                },
                idemKey);

            replay.IsIdempotentReplay.ShouldBeTrue();
            replay.TransactionId.ShouldBe(first.TransactionId);
            replay.CreditBalanceAfter.ShouldBe(200_000m);

            var tamperEx = await Should.ThrowAsync<BusinessException>(() =>
                _walletAppService.TopUpCreditAsync(
                    user.Id,
                    new TopUpCreditInputDto
                    {
                        Amount = 250_000m,
                        ReferenceType = "PAYMENT",
                        ReferenceId = "PAY-IDEM"
                    },
                    idemKey));

            tamperEx.Code.ShouldBe(IdentityDomainErrorCodes.IdempotencyPayloadMismatch);

            var wallet = await _walletAppService.GetUserWalletAsync(user.Id);
            wallet.CreditBalance.ShouldBe(200_000m);
        }
    }

    [Fact]
    public async Task Frozen_Wallet_Should_Block_Deduct_And_Convert_While_Allowing_Refund_And_AdminAdjust()
    {
        var user = await CreateActiveUserAsync("frozen");
        Guid deductTxId;

        using (UseWalletClientPrincipal())
        {
            await _walletAppService.TopUpCreditAsync(
                user.Id,
                new TopUpCreditInputDto
                {
                    Amount = 300_000m,
                    ReferenceType = "PAYMENT",
                    ReferenceId = "PAY-FRZ"
                },
                $"idem-frz-top-{Guid.NewGuid():N}");

            var deduct = await _walletAppService.DeductCreditAsync(
                user.Id,
                new DeductCreditInputDto
                {
                    Amount = 100_000m,
                    ReferenceType = "ORDER",
                    ReferenceId = "ORD-FRZ"
                },
                $"idem-frz-ded-{Guid.NewGuid():N}");
            deductTxId = deduct.TransactionId!.Value;
        }

        var frozenWallet = await _walletAppService.UpdateWalletStatusAsync(
            user.Id,
            new UpdateWalletStatusInputDto
            {
                Status = WalletStatus.Frozen,
                Reason = "Chargeback investigation"
            });
        frozenWallet.Status.ShouldBe(WalletStatus.Frozen);

        using (UseWalletClientPrincipal())
        {
            var deductEx = await Should.ThrowAsync<BusinessException>(() =>
                _walletAppService.DeductCreditAsync(
                    user.Id,
                    new DeductCreditInputDto
                    {
                        Amount = 10_000m,
                        ReferenceType = "ORDER",
                        ReferenceId = "ORD-FRZ-BLOCK"
                    },
                    $"idem-frz-blk-{Guid.NewGuid():N}"));
            deductEx.Code.ShouldBe(IdentityDomainErrorCodes.WalletFrozen);

            // Refund must still succeed even while wallet is frozen.
            var refund = await _walletAppService.RefundCreditAsync(
                user.Id,
                new RefundCreditInputDto
                {
                    OriginalTransactionId = deductTxId,
                    Amount = 50_000m,
                    ReferenceType = "ORDER_REFUND",
                    ReferenceId = "ORD-FRZ-REF",
                    Reason = "Refund allowed while frozen"
                },
                $"idem-frz-ref-{Guid.NewGuid():N}");
            refund.CreditBalanceAfter.ShouldBe(250_000m);
        }

        using (UseUserPrincipal(user))
        {
            var convertEx = await Should.ThrowAsync<BusinessException>(() =>
                _walletAppService.ConvertMyWalletAsync(
                    new ConvertWalletAssetInputDto
                    {
                        Direction = WalletConversionDirection.PointToCredit,
                        PointsToConvert = 1L
                    },
                    $"idem-frz-conv-{Guid.NewGuid():N}"));
            convertEx.Code.ShouldBe(IdentityDomainErrorCodes.WalletFrozen);
        }

        // AdminAdjust must still succeed on a frozen wallet.
        var adjusted = await _walletAppService.AdminAdjustAsync(
            user.Id,
            new AdminAdjustWalletInputDto
            {
                AssetType = WalletAssetType.Credit,
                Direction = WalletTransactionDirection.Out,
                Amount = 50_000m,
                Reason = "Manual chargeback recovery adjustment"
            },
            $"idem-frz-adm-{Guid.NewGuid():N}");
        adjusted.CreditBalanceAfter.ShouldBe(200_000m);
    }

    [Fact]
    public async Task MyProfileAppService_GetAsync_Should_Return_Wallet_Balances_And_Status()
    {
        var user = await CreateActiveUserAsync("profile");

        using (UseWalletClientPrincipal())
        {
            await _walletAppService.TopUpCreditAsync(
                user.Id,
                new TopUpCreditInputDto
                {
                    Amount = 120_000m,
                    ReferenceType = "PAYMENT",
                    ReferenceId = "PAY-PROF"
                },
                $"idem-prof-top-{Guid.NewGuid():N}");

            await _walletAppService.RewardPointsAsync(
                user.Id,
                new RewardPointsInputDto
                {
                    Mode = RewardPointsMode.Direct,
                    Points = 7,
                    ReferenceType = "ORDER",
                    ReferenceId = "ORD-PROF"
                },
                $"idem-prof-pt-{Guid.NewGuid():N}");
        }

        using (UseUserPrincipal(user))
        {
            var profile = await _myProfileAppService.GetAsync();
            profile.Id.ShouldBe(user.Id);
            profile.CreditBalance.ShouldBe(120_000m);
            profile.PointBalance.ShouldBe(7L);
            profile.WalletStatus.ShouldBe(WalletStatus.Active);
        }
    }

    [Fact]
    public async Task GetWalletListAsync_Should_Filter_By_Keyword_And_Status()
    {
        var activeWithWallet = await CreateActiveUserAsync("wlist_act");
        var activeNoWallet = await CreateActiveUserAsync("wlist_new");
        var frozenUser = await CreateActiveUserAsync("wlist_frz");

        using (UseWalletClientPrincipal())
        {
            await _walletAppService.TopUpCreditAsync(
                activeWithWallet.Id,
                new TopUpCreditInputDto
                {
                    Amount = 150_000m,
                    ReferenceType = "PAYMENT",
                    ReferenceId = "PAY-LIST-1"
                },
                $"idem-list-1-{Guid.NewGuid():N}");

            await _walletAppService.TopUpCreditAsync(
                frozenUser.Id,
                new TopUpCreditInputDto
                {
                    Amount = 90_000m,
                    ReferenceType = "PAYMENT",
                    ReferenceId = "PAY-LIST-2"
                },
                $"idem-list-2-{Guid.NewGuid():N}");
        }

        await _walletAppService.UpdateWalletStatusAsync(
            frozenUser.Id,
            new UpdateWalletStatusInputDto
            {
                Status = WalletStatus.Frozen,
                Reason = "Risk review hold"
            });

        var allFiltered = await _walletAppService.GetWalletListAsync(new GetWalletListInput
        {
            Filter = "wlist_",
            MaxResultCount = 20
        });
        allFiltered.TotalCount.ShouldBe(3);

        var frozenOnly = await _walletAppService.GetWalletListAsync(new GetWalletListInput
        {
            Filter = "wlist_",
            Status = WalletStatus.Frozen,
            MaxResultCount = 20
        });
        frozenOnly.TotalCount.ShouldBe(1);
        frozenOnly.Items[0].UserId.ShouldBe(frozenUser.Id);
        frozenOnly.Items[0].Status.ShouldBe(WalletStatus.Frozen);
        frozenOnly.Items[0].FreezeReason.ShouldBe("Risk review hold");

        var activeOnly = await _walletAppService.GetWalletListAsync(new GetWalletListInput
        {
            Filter = "wlist_",
            Status = WalletStatus.Active,
            MaxResultCount = 20
        });
        activeOnly.TotalCount.ShouldBe(2);
        activeOnly.Items.ShouldContain(x => x.UserId == activeWithWallet.Id && x.HasWalletRecord && x.CreditBalance == 150_000m);
        activeOnly.Items.ShouldContain(x => x.UserId == activeNoWallet.Id && !x.HasWalletRecord && x.CreditBalance == 0m);
    }

    [Fact]
    public async Task GetUserWalletSummariesAsync_And_Detail_Should_Return_Batch_And_User_Info()
    {
        var userWithWallet = await CreateActiveUserAsync("batch1");
        var userWithoutWallet = await CreateActiveUserAsync("batch2");

        using (UseWalletClientPrincipal())
        {
            await _walletAppService.TopUpCreditAsync(
                userWithWallet.Id,
                new TopUpCreditInputDto
                {
                    Amount = 75_000m,
                    ReferenceType = "PAYMENT",
                    ReferenceId = "PAY-BATCH"
                },
                $"idem-batch-{Guid.NewGuid():N}");
        }

        var frozenResult = await _walletAppService.UpdateWalletStatusAsync(
            userWithWallet.Id,
            new UpdateWalletStatusInputDto
            {
                Status = WalletStatus.Frozen,
                Reason = "Batch freeze check"
            });
        frozenResult.FrozenAt.ShouldNotBeNull();

        var summaries = await _walletAppService.GetUserWalletSummariesAsync(
            new List<Guid> { userWithWallet.Id, userWithoutWallet.Id });

        summaries.Count.ShouldBe(2);
        summaries[userWithWallet.Id].CreditBalance.ShouldBe(75_000m);
        summaries[userWithWallet.Id].Status.ShouldBe(WalletStatus.Frozen);
        summaries[userWithWallet.Id].FrozenAt.ShouldNotBeNull();

        summaries[userWithoutWallet.Id].CreditBalance.ShouldBe(0m);
        summaries[userWithoutWallet.Id].Status.ShouldBe(WalletStatus.Active);

        var detail = await _walletAppService.GetUserWalletDetailAsync(userWithWallet.Id);
        detail.UserName.ShouldBe(userWithWallet.UserName);
        detail.Email.ShouldBe(userWithWallet.Email);
        detail.HasWalletRecord.ShouldBeTrue();
        detail.Wallet.CreditBalance.ShouldBe(75_000m);
        detail.Wallet.FrozenAt.ShouldNotBeNull();

        var missingEx = await Should.ThrowAsync<BusinessException>(() =>
            _walletAppService.GetUserWalletDetailAsync(Guid.NewGuid()));
        missingEx.Code.ShouldBe(IdentityDomainErrorCodes.WalletUserNotFound);
    }

    [Fact]
    public async Task GetMyTransactions_Should_Hide_Internal_Audit_Keys_While_Admin_View_Exposes_Them()
    {
        var user = await CreateActiveUserAsync("auditkey");
        var idemKey = $"idem-audit-{Guid.NewGuid():N}";

        using (UseWalletClientPrincipal())
        {
            await _walletAppService.TopUpCreditAsync(
                user.Id,
                new TopUpCreditInputDto
                {
                    Amount = 100_000m,
                    ReferenceType = "PAYMENT",
                    ReferenceId = "PAY-AUDIT"
                },
                idemKey);
        }

        using (UseUserPrincipal(user))
        {
            var myTx = await _walletAppService.GetMyTransactionsAsync(new GetWalletTransactionsInput
            {
                MaxResultCount = 10
            });
            myTx.TotalCount.ShouldBe(1);
            myTx.Items[0].IdempotencyKey.ShouldBeNull();
            myTx.Items[0].ActorScopeKey.ShouldBeNull();
        }

        var adminTx = await _walletAppService.GetUserTransactionsAsync(
            user.Id,
            new GetWalletTransactionsInput { MaxResultCount = 10 });
        adminTx.TotalCount.ShouldBe(1);
        adminTx.Items[0].IdempotencyKey.ShouldBe(idemKey);
        adminTx.Items[0].ActorScopeKey.ShouldBe("client:quickbite_wallet_service");
    }

    [Fact]
    public async Task WelcomeBonus_When_Unconfigured_Should_Not_Provision_Wallet_Or_Grant_Assets()
    {
        var user = await CreateActiveUserAsync("nobonus");
        var walletRepo = GetRequiredService<IUserWalletRepository>();

        var persistedWallet = await walletRepo.FindByUserIdAsync(user.Id);
        persistedWallet.ShouldBeNull();

        using (UseUserPrincipal(user))
        {
            var wallet = await _walletAppService.GetMyWalletAsync();
            wallet.CreditBalance.ShouldBe(0m);
            wallet.PointBalance.ShouldBe(0L);
            wallet.ConversionPolicy.EnableWelcomeBonus.ShouldBeFalse();
            wallet.ConversionPolicy.WelcomeBonusCredit.ShouldBe(0m);
            wallet.ConversionPolicy.WelcomeBonusPoints.ShouldBe(0L);
        }
    }

    [Fact]
    public async Task WelcomeBonus_Enabled_Via_Settings_Should_Grant_Credit_And_Points_Idempotently()
    {
        // 1. Grant credit + points on new user creation
        await _walletAppService.UpdateConversionRateSettingsAsync(new UpdateConversionRateSettingsDto
        {
            EnableCreditToPoint = true,
            CreditToPointRate = 100_000m,
            EnablePointToCredit = false,
            PointToCreditRate = 1_000m,
            MaxSingleCreditTopUp = 50_000_000m,
            MaxSingleCreditDeduct = 20_000_000m,
            MaxSingleConversionCredit = 10_000_000m,
            MaxSinglePointOperation = 100_000L,
            EnableWelcomeBonus = true,
            WelcomeBonusCredit = 50_000m,
            WelcomeBonusPoints = 10L
        });

        var userBoth = await CreateActiveUserAsync("wb_both");
        using (UseUserPrincipal(userBoth))
        {
            var wallet = await _walletAppService.GetMyWalletAsync();
            wallet.CreditBalance.ShouldBe(50_000m);
            wallet.PointBalance.ShouldBe(10L);

            var txs = await _walletAppService.GetMyTransactionsAsync(new GetWalletTransactionsInput
            {
                TransactionType = WalletTransactionType.WelcomeBonus,
                MaxResultCount = 10
            });
            txs.TotalCount.ShouldBe(2);
            txs.Items.Select(x => x.CorrelationBatchId).Distinct().Count().ShouldBe(1);
            txs.Items.Select(x => x.EntrySequence).OrderBy(x => x).ShouldBe(new short[] { 1, 2 });
            txs.Items.ShouldContain(x => x.AssetType == WalletAssetType.Credit && x.Amount == 50_000m);
            txs.Items.ShouldContain(x => x.AssetType == WalletAssetType.Point && x.Amount == 10m);
        }

        // Verify idempotency: second invocation must replay without adding balance
        var walletManager = GetRequiredService<WalletManager>();
        await WithUnitOfWorkAsync(async () =>
        {
            var replay = await walletManager.GrantWelcomeBonusAsync(userBoth.Id);
            replay.ShouldNotBeNull();
            replay.IsIdempotentReplay.ShouldBeTrue();
            replay.Wallet.CreditBalance.ShouldBe(50_000m);
            replay.Wallet.PointBalance.ShouldBe(10L);
        });

        // 2. Grant credit only
        await _walletAppService.UpdateConversionRateSettingsAsync(new UpdateConversionRateSettingsDto
        {
            EnableWelcomeBonus = true,
            WelcomeBonusCredit = 25_000m,
            WelcomeBonusPoints = 0L
        });

        var userCreditOnly = await CreateActiveUserAsync("wb_cred");
        using (UseUserPrincipal(userCreditOnly))
        {
            var wallet = await _walletAppService.GetMyWalletAsync();
            wallet.CreditBalance.ShouldBe(25_000m);
            wallet.PointBalance.ShouldBe(0L);
            var txs = await _walletAppService.GetMyTransactionsAsync(new GetWalletTransactionsInput());
            txs.TotalCount.ShouldBe(1);
            txs.Items[0].TransactionType.ShouldBe(WalletTransactionType.WelcomeBonus);
            txs.Items[0].AssetType.ShouldBe(WalletAssetType.Credit);
        }

        // 3. Grant points only
        await _walletAppService.UpdateConversionRateSettingsAsync(new UpdateConversionRateSettingsDto
        {
            EnableWelcomeBonus = true,
            WelcomeBonusCredit = 0m,
            WelcomeBonusPoints = 15L
        });

        var userPointsOnly = await CreateActiveUserAsync("wb_pts");
        using (UseUserPrincipal(userPointsOnly))
        {
            var wallet = await _walletAppService.GetMyWalletAsync();
            wallet.CreditBalance.ShouldBe(0m);
            wallet.PointBalance.ShouldBe(15L);
            var txs = await _walletAppService.GetMyTransactionsAsync(new GetWalletTransactionsInput());
            txs.TotalCount.ShouldBe(1);
            txs.Items[0].TransactionType.ShouldBe(WalletTransactionType.WelcomeBonus);
            txs.Items[0].AssetType.ShouldBe(WalletAssetType.Point);
        }

        // 4. Reject enabling welcome bonus with zero amounts
        await Should.ThrowAsync<Volo.Abp.Validation.AbpValidationException>(() =>
            _walletAppService.UpdateConversionRateSettingsAsync(new UpdateConversionRateSettingsDto
            {
                EnableWelcomeBonus = true,
                WelcomeBonusCredit = 0m,
                WelcomeBonusPoints = 0L
            }));
    }

    [Fact]
    public async Task WelcomeBonus_Should_Fallback_To_Environment_Configuration_And_Allow_DB_Override()
    {
        var walletRepo = GetRequiredService<IUserWalletRepository>();
        var txRepo = GetRequiredService<IWalletTransactionRepository>();
        var userRepo = GetRequiredService<IIdentityUserRepository>();
        var settingProvider = GetRequiredService<ISettingProvider>();

        WalletManager CreateManagerWithEnv(Dictionary<string, string?> envValues)
        {
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(envValues)
                .Build();
            var mgr = new WalletManager(walletRepo, txRepo, userRepo, settingProvider, config)
            {
                LazyServiceProvider = GetRequiredService<Volo.Abp.DependencyInjection.IAbpLazyServiceProvider>()
            };
            return mgr;
        }

        // 1. Auto-enabled when Credit/Points > 0 and Enabled is omitted
        var envAutoMgr = CreateManagerWithEnv(new Dictionary<string, string?>
        {
            [WalletConsts.WelcomeBonusCreditConfigPath] = "30000",
            [WalletConsts.WelcomeBonusPointsConfigPath] = "5"
        });
        var userEnv = await CreateActiveUserAsync("wb_env1");
        await WithUnitOfWorkAsync(async () =>
        {
            var res = await envAutoMgr.GrantWelcomeBonusAsync(userEnv.Id);
            res.ShouldNotBeNull();
            res.CreditGranted.ShouldBe(30_000m);
            res.PointsGranted.ShouldBe(5L);
            res.Wallet.CreditBalance.ShouldBe(30_000m);
            res.Wallet.PointBalance.ShouldBe(5L);
        });

        // 2. Explicitly disabled via Enabled=false even when Credit > 0
        var envDisabledMgr = CreateManagerWithEnv(new Dictionary<string, string?>
        {
            [WalletConsts.WelcomeBonusEnabledConfigPath] = "false",
            [WalletConsts.WelcomeBonusCreditConfigPath] = "30000"
        });
        var userEnvDisabled = await CreateActiveUserAsync("wb_env2");
        await WithUnitOfWorkAsync(async () =>
        {
            var res = await envDisabledMgr.GrantWelcomeBonusAsync(userEnvDisabled.Id);
            res.ShouldBeNull();
        });

        // 3. Invalid/negative environment values safely fall back to 0 without throwing
        var envInvalidMgr = CreateManagerWithEnv(new Dictionary<string, string?>
        {
            [WalletConsts.WelcomeBonusCreditConfigPath] = "-100",
            [WalletConsts.WelcomeBonusPointsConfigPath] = "not-a-number"
        });
        var userEnvInvalid = await CreateActiveUserAsync("wb_env3");
        await WithUnitOfWorkAsync(async () =>
        {
            var res = await envInvalidMgr.GrantWelcomeBonusAsync(userEnvInvalid.Id);
            res.ShouldBeNull();
        });

        // 4. DB settings override environment configuration
        await _walletAppService.UpdateConversionRateSettingsAsync(new UpdateConversionRateSettingsDto
        {
            EnableWelcomeBonus = true,
            WelcomeBonusCredit = 80_000m,
            WelcomeBonusPoints = 20L
        });
        var dbSnapshot = await envAutoMgr.GetSettingsAsync();
        dbSnapshot.EnableWelcomeBonus.ShouldBeTrue();
        dbSnapshot.WelcomeBonusCredit.ShouldBe(80_000m);
        dbSnapshot.WelcomeBonusPoints.ShouldBe(20L);
    }
}
