using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace QuickBite.Identity.Wallets.Dtos;

public class TopUpCreditInputDto
{
    [Range(0.01, double.MaxValue, ErrorMessage = "Amount must be greater than zero.")]
    public decimal Amount { get; set; }

    [MaxLength(WalletConsts.MaxReferenceTypeLength)]
    public string ReferenceType { get; set; } = "PAYMENT";

    [Required]
    [MaxLength(WalletConsts.MaxReferenceIdLength)]
    public string ReferenceId { get; set; } = string.Empty;

    [MaxLength(WalletConsts.MaxReasonLength)]
    public string? Reason { get; set; }
}

public class RewardPointsInputDto : IValidatableObject
{
    public RewardPointsMode Mode { get; set; } = RewardPointsMode.FromSpend;

    [Range(1, long.MaxValue, ErrorMessage = "Points must be at least 1.")]
    public long? Points { get; set; }

    [Range(0.01, double.MaxValue, ErrorMessage = "SpendAmount must be greater than zero.")]
    public decimal? SpendAmount { get; set; }

    [MaxLength(WalletConsts.MaxReferenceTypeLength)]
    public string? ReferenceType { get; set; } = "ORDER";

    [MaxLength(WalletConsts.MaxReferenceIdLength)]
    public string? ReferenceId { get; set; }

    [MaxLength(WalletConsts.MaxReasonLength)]
    public string? Reason { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Mode == RewardPointsMode.Direct)
        {
            if (!Points.HasValue || Points.Value <= 0)
            {
                yield return new ValidationResult("Points must be greater than zero in Direct mode.", new[] { nameof(Points) });
            }

            if (SpendAmount.HasValue)
            {
                yield return new ValidationResult("SpendAmount must be null in Direct mode.", new[] { nameof(SpendAmount) });
            }
        }
        else if (Mode == RewardPointsMode.FromSpend)
        {
            if (!SpendAmount.HasValue || SpendAmount.Value <= 0m)
            {
                yield return new ValidationResult("SpendAmount must be greater than zero in FromSpend mode.", new[] { nameof(SpendAmount) });
            }

            if (Points.HasValue)
            {
                yield return new ValidationResult("Points must be null in FromSpend mode.", new[] { nameof(Points) });
            }
        }
    }
}

public class DeductCreditInputDto
{
    [Range(0.01, double.MaxValue, ErrorMessage = "Amount must be greater than zero.")]
    public decimal Amount { get; set; }

    [MaxLength(WalletConsts.MaxReferenceTypeLength)]
    public string? ReferenceType { get; set; } = "ORDER";

    [MaxLength(WalletConsts.MaxReferenceIdLength)]
    public string? ReferenceId { get; set; }

    [MaxLength(WalletConsts.MaxReasonLength)]
    public string? Reason { get; set; }
}

public class DeductPointsInputDto
{
    [Range(1, long.MaxValue, ErrorMessage = "Points must be at least 1.")]
    public long Points { get; set; }

    [MaxLength(WalletConsts.MaxReferenceTypeLength)]
    public string? ReferenceType { get; set; } = "ORDER";

    [MaxLength(WalletConsts.MaxReferenceIdLength)]
    public string? ReferenceId { get; set; }

    [MaxLength(WalletConsts.MaxReasonLength)]
    public string? Reason { get; set; }
}

public class DeductCombinedInputDto : IValidatableObject
{
    [Range(0, double.MaxValue, ErrorMessage = "CreditAmount cannot be negative.")]
    public decimal CreditAmount { get; set; }

    [Range(0, long.MaxValue, ErrorMessage = "Points cannot be negative.")]
    public long Points { get; set; }

    [MaxLength(WalletConsts.MaxReferenceTypeLength)]
    public string? ReferenceType { get; set; } = "ORDER";

    [MaxLength(WalletConsts.MaxReferenceIdLength)]
    public string? ReferenceId { get; set; }

    [MaxLength(WalletConsts.MaxReasonLength)]
    public string? Reason { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (CreditAmount <= 0m && Points <= 0L)
        {
            yield return new ValidationResult(
                "At least one of CreditAmount or Points must be greater than zero.",
                new[] { nameof(CreditAmount), nameof(Points) });
        }
    }
}

public class RefundCreditInputDto : IValidatableObject
{
    [Required]
    public Guid OriginalTransactionId { get; set; }

    [Range(0.01, double.MaxValue, ErrorMessage = "Amount must be greater than zero.")]
    public decimal Amount { get; set; }

    [MaxLength(WalletConsts.MaxReferenceTypeLength)]
    public string? ReferenceType { get; set; } = "ORDER_REFUND";

    [MaxLength(WalletConsts.MaxReferenceIdLength)]
    public string? ReferenceId { get; set; }

    [Required]
    [MaxLength(WalletConsts.MaxReasonLength)]
    public string Reason { get; set; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (OriginalTransactionId == Guid.Empty)
        {
            yield return new ValidationResult("OriginalTransactionId is required.", new[] { nameof(OriginalTransactionId) });
        }
    }
}

public class RefundPointsInputDto : IValidatableObject
{
    [Required]
    public Guid OriginalTransactionId { get; set; }

    [Range(1, long.MaxValue, ErrorMessage = "Points must be at least 1.")]
    public long Points { get; set; }

    [MaxLength(WalletConsts.MaxReferenceTypeLength)]
    public string? ReferenceType { get; set; } = "ORDER_REFUND";

    [MaxLength(WalletConsts.MaxReferenceIdLength)]
    public string? ReferenceId { get; set; }

    [Required]
    [MaxLength(WalletConsts.MaxReasonLength)]
    public string Reason { get; set; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (OriginalTransactionId == Guid.Empty)
        {
            yield return new ValidationResult("OriginalTransactionId is required.", new[] { nameof(OriginalTransactionId) });
        }
    }
}

public class ConvertWalletAssetInputDto : IValidatableObject
{
    public WalletConversionDirection Direction { get; set; } = WalletConversionDirection.CreditToPoint;

    [Range(1, long.MaxValue, ErrorMessage = "TargetPoints must be at least 1.")]
    public long? TargetPoints { get; set; }

    [Range(0.01, double.MaxValue, ErrorMessage = "CreditAmount must be greater than zero.")]
    public decimal? CreditAmount { get; set; }

    [Range(1, long.MaxValue, ErrorMessage = "PointsToConvert must be at least 1.")]
    public long? PointsToConvert { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Direction == WalletConversionDirection.CreditToPoint)
        {
            if (TargetPoints.HasValue == CreditAmount.HasValue)
            {
                yield return new ValidationResult(
                    "Specify either TargetPoints or CreditAmount (not both) for CreditToPoint conversion.",
                    new[] { nameof(TargetPoints), nameof(CreditAmount) });
            }

            if (PointsToConvert.HasValue)
            {
                yield return new ValidationResult(
                    "PointsToConvert is only valid for PointToCredit conversion.",
                    new[] { nameof(PointsToConvert) });
            }
        }
        else if (Direction == WalletConversionDirection.PointToCredit)
        {
            if (!PointsToConvert.HasValue || PointsToConvert.Value <= 0)
            {
                yield return new ValidationResult(
                    "PointsToConvert must be greater than zero for PointToCredit conversion.",
                    new[] { nameof(PointsToConvert) });
            }

            if (TargetPoints.HasValue || CreditAmount.HasValue)
            {
                yield return new ValidationResult(
                    "TargetPoints and CreditAmount are only valid for CreditToPoint conversion.",
                    new[] { nameof(TargetPoints), nameof(CreditAmount) });
            }
        }
    }
}

public class AdminAdjustWalletInputDto : IValidatableObject
{
    public WalletAssetType AssetType { get; set; }
    public WalletTransactionDirection Direction { get; set; }

    [Range(0.01, double.MaxValue, ErrorMessage = "Amount must be greater than zero.")]
    public decimal Amount { get; set; }

    [Required]
    [MinLength(WalletConsts.MinAdminReasonLength)]
    [MaxLength(WalletConsts.MaxReasonLength)]
    public string Reason { get; set; } = string.Empty;

    [MaxLength(WalletConsts.MaxReferenceIdLength)]
    public string? ReferenceId { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (AssetType == WalletAssetType.Point && decimal.Truncate(Amount) != Amount)
        {
            yield return new ValidationResult("Point adjustments must use a whole number.", new[] { nameof(Amount) });
        }
    }
}

public class UpdateWalletStatusInputDto : IValidatableObject
{
    public WalletStatus Status { get; set; }

    [MaxLength(WalletConsts.MaxFreezeReasonLength)]
    public string? Reason { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Status == WalletStatus.Frozen && string.IsNullOrWhiteSpace(Reason))
        {
            yield return new ValidationResult("A freeze reason is required when freezing a wallet.", new[] { nameof(Reason) });
        }
    }
}

public class UpdateConversionRateSettingsDto : IValidatableObject
{
    public bool EnableCreditToPoint { get; set; } = false;

    [Range(1, double.MaxValue, ErrorMessage = "CreditToPointRate must be greater than zero.")]
    public decimal CreditToPointRate { get; set; } = 100000m;

    public bool EnablePointToCredit { get; set; } = true;

    [Range(1, double.MaxValue, ErrorMessage = "PointToCreditRate must be greater than zero.")]
    public decimal PointToCreditRate { get; set; } = 100000m;

    [Range(1, double.MaxValue)]
    public decimal MaxSingleCreditTopUp { get; set; } = 50000000m;

    [Range(1, double.MaxValue)]
    public decimal MaxSingleCreditDeduct { get; set; } = 20000000m;

    [Range(1, double.MaxValue)]
    public decimal MaxSingleConversionCredit { get; set; } = 10000000m;

    [Range(1, long.MaxValue)]
    public long MaxSinglePointOperation { get; set; } = 100000L;

    public bool EnableWelcomeBonus { get; set; } = false;

    [Range(0, double.MaxValue, ErrorMessage = "WelcomeBonusCredit cannot be negative.")]
    public decimal WelcomeBonusCredit { get; set; } = 0m;

    [Range(0, long.MaxValue, ErrorMessage = "WelcomeBonusPoints cannot be negative.")]
    public long WelcomeBonusPoints { get; set; } = 0L;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (WelcomeBonusCredit < 0m || decimal.Round(WelcomeBonusCredit, 2) != WelcomeBonusCredit)
        {
            yield return new ValidationResult(
                "WelcomeBonusCredit must be non-negative and have at most 2 decimal places.",
                new[] { nameof(WelcomeBonusCredit) });
        }

        if (WelcomeBonusCredit > MaxSingleCreditTopUp)
        {
            yield return new ValidationResult(
                "WelcomeBonusCredit cannot exceed MaxSingleCreditTopUp.",
                new[] { nameof(WelcomeBonusCredit) });
        }

        if (WelcomeBonusPoints > MaxSinglePointOperation)
        {
            yield return new ValidationResult(
                "WelcomeBonusPoints cannot exceed MaxSinglePointOperation.",
                new[] { nameof(WelcomeBonusPoints) });
        }

        if (EnableWelcomeBonus && WelcomeBonusCredit <= 0m && WelcomeBonusPoints <= 0L)
        {
            yield return new ValidationResult(
                "At least one of WelcomeBonusCredit or WelcomeBonusPoints must be greater than zero when welcome bonus is enabled.",
                new[] { nameof(WelcomeBonusCredit), nameof(WelcomeBonusPoints) });
        }
    }
}
