using System;
using System.Collections.Generic;

namespace QuickBite.Order.Orders;

public class OrderDto
{
    public Guid Id { get; set; }

    public string OrderCode { get; set; } = string.Empty;

    public Guid CustomerId { get; set; }

    public Guid RestaurantId { get; set; }

    public string Status { get; set; } = string.Empty;

    public decimal TotalAmount { get; set; }

    public string PaymentMethod { get; set; } = "MOCK_PAYMENT";

    public string? PaymentTransactionId { get; set; }

    public string? PaymentRefundStatus { get; set; }

    public string? RefundFailureReason { get; set; }

    public DeliveryAddressDto DeliveryAddress { get; set; } = default!;

    public List<OrderItemDto> Items { get; set; } = [];

    public List<OrderStatusHistoryDto> StatusHistories { get; set; } = [];

    public DateTime CreationTime { get; set; }

    public DateTime? CompletedAt { get; set; }

    public DateTime? CustomerConfirmedAt { get; set; }

    public string? QuickSignDocumentCode { get; set; }

    public DateTime? BillIssuedAt { get; set; }

    public DateTime? BillDownloadExpiresAt { get; set; }

    public bool IsRefundable { get; set; }

    public DateTime? RefundDeadline { get; set; }

    public bool IsBillEligible { get; set; }

    public DateTime? BillEligibleAt { get; set; }

    public bool IsBillDownloadable { get; set; }

    public bool CanConfirmReceipt { get; set; }
}