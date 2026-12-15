using System;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace QuickBite.Identity.Wallets;

public class RequestHashHelperTests
{
    [Fact]
    public void ValidateAndNormalizeIdempotencyKey_Should_Trim_Valid_Keys()
    {
        var normalized = RequestHashHelper.ValidateAndNormalizeIdempotencyKey("  order-2026_12.14:01  ");
        normalized.ShouldBe("order-2026_12.14:01");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("short")]
    [InlineData("invalid key with spaces")]
    [InlineData("invalid@char#key")]
    public void ValidateAndNormalizeIdempotencyKey_Should_Reject_Invalid_Keys(string? rawKey)
    {
        var ex = Should.Throw<BusinessException>(() => RequestHashHelper.ValidateAndNormalizeIdempotencyKey(rawKey));
        ex.Code.ShouldBe(IdentityDomainErrorCodes.MissingIdempotencyKey);
    }

    [Fact]
    public void ComputeHash_Should_Normalize_ReferenceType_And_ReferenceId_And_Detect_Changes()
    {
        var userId = Guid.NewGuid();

        var hash1 = RequestHashHelper.ComputeHash(
            operationName: "top-up",
            userId: userId,
            assetType: "credit",
            amount: 200_000m,
            points: null,
            referenceType: "order",
            referenceId: "  ORD-1001 ");

        var hash2 = RequestHashHelper.ComputeHash(
            operationName: " TOP-UP ",
            userId: userId,
            assetType: "CREDIT",
            amount: 200_000.00m,
            points: null,
            referenceType: " ORDER ",
            referenceId: "ORD-1001");

        hash1.ShouldBe(hash2);
        hash1.Length.ShouldBe(64);

        var differentAmountHash = RequestHashHelper.ComputeHash(
            operationName: "TOP-UP",
            userId: userId,
            assetType: "CREDIT",
            amount: 200_001m,
            points: null,
            referenceType: "ORDER",
            referenceId: "ORD-1001");

        differentAmountHash.ShouldNotBe(hash1);

        var differentUserHash = RequestHashHelper.ComputeHash(
            operationName: "TOP-UP",
            userId: Guid.NewGuid(),
            assetType: "CREDIT",
            amount: 200_000m,
            points: null,
            referenceType: "ORDER",
            referenceId: "ORD-1001");

        differentUserHash.ShouldNotBe(hash1);
    }
}
