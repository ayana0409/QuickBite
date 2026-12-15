using System;
using Volo.Abp;

namespace QuickBite.Order.Domain.Enums;

/// <summary>
/// Supported payment methods for an order.
/// </summary>
public enum PaymentMethod
{
    MockPayment = 0,
    Wallet = 1
}

/// <summary>
/// Mapping helpers between <see cref="PaymentMethod"/> and canonical wire codes shared across services.
/// </summary>
public static class PaymentMethodExtensions
{
    public const string MockPaymentCode = "MOCK_PAYMENT";
    public const string WalletCode = "WALLET";

    /// <summary>
    /// Converts a <see cref="PaymentMethod"/> enum value to its canonical Kafka/API string code.
    /// </summary>
    public static string ToCode(this PaymentMethod paymentMethod)
    {
        return paymentMethod switch
        {
            PaymentMethod.Wallet => WalletCode,
            _ => MockPaymentCode
        };
    }

    /// <summary>
    /// Parses a wire or DTO payment method string into <see cref="PaymentMethod"/>.
    /// Defaults to <see cref="PaymentMethod.MockPayment"/> when null or whitespace.
    /// </summary>
    public static PaymentMethod ParsePaymentMethod(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return PaymentMethod.MockPayment;
        }

        return value.Trim().ToUpperInvariant() switch
        {
            "MOCK_PAYMENT" or "MOCKPAYMENT" => PaymentMethod.MockPayment,
            "WALLET" => PaymentMethod.Wallet,
            _ => throw new BusinessException(
                code: "Order:InvalidPaymentMethod",
                message: $"Unsupported payment method '{value}'.")
        };
    }
}
