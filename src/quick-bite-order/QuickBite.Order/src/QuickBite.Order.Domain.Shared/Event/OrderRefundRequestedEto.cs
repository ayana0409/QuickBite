using System;
using System.Collections.Generic;
using Volo.Abp.EventBus;

namespace QuickBite.Order.Domain.Shared.Event;

/// <summary>
/// Event emitted onto Kafka topic "order-events" when a completed order enters Refunding state
/// and requests Payment Service to execute an actual provider refund.
/// </summary>
[EventName("order.refund-requested")]
public class OrderRefundRequestedEto
{
    public Guid EventId { get; set; } = Guid.NewGuid();

    public Guid OrderId { get; set; }

    public string OrderCode { get; set; } = string.Empty;

    public Guid CustomerId { get; set; }

    public decimal RefundAmount { get; set; }

    public string Currency { get; set; } = "VND";

    public string PaymentMethod { get; set; } = "MOCK_PAYMENT";

    public string Reason { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;

    public List<OrderItemEto> Items { get; set; } = new();
}
