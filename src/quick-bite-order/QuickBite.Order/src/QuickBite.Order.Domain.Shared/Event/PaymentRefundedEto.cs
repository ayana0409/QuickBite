using System;
using Volo.Abp.EventBus;

namespace QuickBite.Order.Domain.Shared.Event;

/// <summary>
/// Event emitted by Payment Service onto "fulfillment-events" only after the provider confirms a refund succeeded.
/// </summary>
[EventName("payment.refunded")]
public class PaymentRefundedEto
{
    public Guid EventId { get; set; }

    public Guid OrderId { get; set; }

    public Guid? PaymentId { get; set; }

    public string? RefundTransactionId { get; set; }

    public string? ProviderRefundTransactionId { get; set; }

    public string? PaymentMethod { get; set; }

    public decimal? RefundedAmount { get; set; }

    public string? Currency { get; set; }

    public string? Reason { get; set; }

    public Guid CorrelationId { get; set; }

    public DateTime OccurredAt { get; set; }
}
