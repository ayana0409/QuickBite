using System;
using Volo.Abp.EventBus;

namespace QuickBite.Order.Domain.Shared.Event;

/// <summary>
/// Event emitted by Payment Service onto "fulfillment-events" when a refund permanently fails after retries or business rejection.
/// </summary>
[EventName("payment.refund-failed")]
public class PaymentRefundFailedEto
{
    public Guid EventId { get; set; }

    public Guid OrderId { get; set; }

    public Guid? PaymentId { get; set; }

    public string? RefundTransactionId { get; set; }

    public string? PaymentMethod { get; set; }

    public string? ErrorCode { get; set; }

    public string? Reason { get; set; }

    public Guid CorrelationId { get; set; }

    public DateTime OccurredAt { get; set; }
}
