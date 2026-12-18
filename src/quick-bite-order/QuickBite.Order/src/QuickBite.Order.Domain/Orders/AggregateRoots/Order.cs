using QuickBite.Order.Domain.Enums;
using QuickBite.Order.Domain.Orders.Entities;
using QuickBite.Order.Domain.Orders.ValueObjects;
using QuickBite.Order.Domain.Shared.Event;
using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;

namespace QuickBite.Order.Domain.Orders.AggregateRoots;

public class Order : FullAuditedAggregateRoot<Guid>
{
    public string OrderCode { get; private set; }

    public Guid CustomerId { get; private set; }

    public Guid RestaurantId { get; private set; }

    public OrderStatus Status { get; private set; }

    public int Version { get; private set; }

    public ICollection<OrderItem> OrderItems { get; private set; }

    public ICollection<OrderStatusHistory> StatusHistories { get; private set; }

    public decimal TotalAmount { get; private set; }

    public string Currency { get; private set; }

    public DeliveryAddress DeliveryAddress { get; private set; }

    public Guid CorrelationId { get; private set; }

    public PaymentMethod PaymentMethod { get; private set; }

    public string? PaymentTransactionId { get; private set; }

    public string? PaymentRefundStatus { get; private set; }

    public string? RefundFailureReason { get; private set; }

    public DateTime? CompletedAt { get; private set; }

    public DateTime? CustomerConfirmedAt { get; private set; }

    public string? QuickSignDocumentId { get; private set; }

    public string? QuickSignDocumentCode { get; private set; }

    public DateTime? BillIssuedAt { get; private set; }

    public DateTime? BillDownloadExpiresAt { get; private set; }

    private Order()
    {
        OrderCode = string.Empty;
        Currency = "VND";
        DeliveryAddress = null!;
        OrderItems = new List<OrderItem>();
        StatusHistories = new List<OrderStatusHistory>();
    }

    /// <summary>
    /// Factory constructor – receives required initial creation parameters.
    /// Default Status = Pending, TotalAmount = 0, will be computed when items are added.
    /// </summary>
    public Order(
        Guid id,
        Guid customerId,
        Guid restaurantId,
        DeliveryAddress deliveryAddress,
        Guid? correlationId = null,
        PaymentMethod paymentMethod = PaymentMethod.MockPayment)
        : base(id)
    {
        OrderCode = string.Empty;
        CustomerId = customerId;
        RestaurantId = restaurantId;
        DeliveryAddress = Check.NotNull(deliveryAddress, nameof(deliveryAddress));
        CorrelationId = correlationId ?? Guid.NewGuid();
        PaymentMethod = paymentMethod;

        Status = OrderStatus.Draft;
        Version = 0;
        TotalAmount = 0;
        Currency = "VND";

        OrderItems = new List<OrderItem>();
        StatusHistories = new List<OrderStatusHistory>();

        AddStatusHistory(null, OrderStatus.Draft, "Order created in draft status");
    }

    #region Domain behaviors

    public void SetOrderCode(string orderCode)
    {
        if (string.IsNullOrWhiteSpace(orderCode))
            throw new BusinessException("OrderCodeCannotBeEmpty");

        // Can only be set once
        if (!string.IsNullOrEmpty(OrderCode))
            throw new BusinessException("OrderCodeAlreadySet");

        OrderCode = orderCode;
    }

    public void Submit()
    {
        if (Status != OrderStatus.Draft)
        {
            throw new BusinessException(
                code: OrderDomainErrorCodes.CannotSubmitNonDraftOrder,
                message: "Không thể gửi đơn hàng không ở trạng thái Nháp (Draft)."
            ).WithData("CurrentStatus", Status);
        }

        if (!OrderItems.Any())
        {
            throw new BusinessException(
                code: OrderDomainErrorCodes.CannotSubmitEmptyOrder,
                message: "Không thể gửi đơn hàng chưa có sản phẩm nào."
            );
        }

        ChangeStatus(OrderStatus.Pending, "Order submitted by customer");
    }

    public void AddItem(OrderItem item)
    {
        Check.NotNull(item, nameof(item));

        EnsureIsDraft();

        item.SetOrderId(Id);
        OrderItems.Add(item);

        RecalculateTotalAmount();
    }

    public void ClearItems()
    {
        EnsureIsDraft();

        OrderItems.Clear();
        RecalculateTotalAmount();
    }

    public void SetDeliveryAddress(DeliveryAddress deliveryAddress)
    {
        EnsureCanUpdateAddress();

        DeliveryAddress = Check.NotNull(deliveryAddress, nameof(deliveryAddress));
    }

    /// <summary>
    /// Atomically updates delivery address and order items for a draft order.
    /// </summary>
    public void UpdateDetails(DeliveryAddress deliveryAddress, IEnumerable<OrderItem> newItems)
    {
        EnsureIsDraft();

        DeliveryAddress = Check.NotNull(deliveryAddress, nameof(deliveryAddress));
        OrderItems.Clear();
        foreach (var item in Check.NotNull(newItems, nameof(newItems)))
        {
            item.SetOrderId(Id);
            OrderItems.Add(item);
        }

        RecalculateTotalAmount();
    }

    public void Confirm()
    {
        EnsureCanConfirm();

        ChangeStatus(OrderStatus.Confirmed, "Order confirmed");
    }

    public void Cancel(string? reason = null)
    {
        EnsureCanCancel();

        ChangeStatus(OrderStatus.Cancelled, reason ?? "Order cancelled");
    }

    public void ForceCancel(string? reason = null)
    {
        if (Status == OrderStatus.Completed || Status == OrderStatus.Cancelled || Status == OrderStatus.Refunded || Status == OrderStatus.Refunding)
        {
            throw new BusinessException(
                code: OrderDomainErrorCodes.InvalidOrderStatus,
                message: $"Không thể hủy đơn hàng ở trạng thái '{Status}'."
            );
        }

        ChangeStatus(OrderStatus.Cancelled, string.IsNullOrWhiteSpace(reason) ? "Admin Force Cancelled" : $"[Admin Hủy] {reason}");
    }

    public void SetPaymentTransactionId(string? transactionId)
    {
        if (!string.IsNullOrWhiteSpace(transactionId))
        {
            PaymentTransactionId = transactionId.Trim();
        }
    }

    /// <summary>
    /// Marks that a paid cancelled order is awaiting asynchronous refund confirmation from Payment Service.
    /// </summary>
    public void MarkRefundPending()
    {
        PaymentRefundStatus = "PENDING";
        RefundFailureReason = null;
    }

    /// <summary>
    /// Transitions a completed order into Refunding state while waiting for Payment Service confirmation.
    /// </summary>
    public void RequestRefund(string? reason = null, DateTime? utcNow = null, TimeSpan? refundWindow = null)
    {
        EnsureCanRefund(utcNow, refundWindow);

        PaymentRefundStatus = "PENDING";
        RefundFailureReason = null;
        ChangeStatus(OrderStatus.Refunding, string.IsNullOrWhiteSpace(reason) ? "Refund requested" : reason);
    }

    /// <summary>
    /// Finalizes refund confirmation received from Payment Service.
    /// Transitions Refunding -> Refunded, or marks PaymentRefundStatus = REFUNDED for a paid Cancelled order.
    /// </summary>
    public void CompleteRefund(string? refundReference = null, string? reason = null)
    {
        if (Status == OrderStatus.Refunding)
        {
            PaymentRefundStatus = "REFUNDED";
            RefundFailureReason = null;
            var note = string.IsNullOrWhiteSpace(refundReference)
                ? (string.IsNullOrWhiteSpace(reason) ? "Order refunded" : reason)
                : $"Order refunded (Ref: {refundReference})";
            ChangeStatus(OrderStatus.Refunded, note);
            return;
        }

        if (Status == OrderStatus.Cancelled)
        {
            PaymentRefundStatus = "REFUNDED";
            RefundFailureReason = null;
            var note = string.IsNullOrWhiteSpace(refundReference)
                ? "Payment refund confirmed for cancelled order"
                : $"Payment refund confirmed for cancelled order (Ref: {refundReference})";
            AddStatusHistory(Status, Status, note);
            return;
        }

        if (Status == OrderStatus.Refunded)
        {
            PaymentRefundStatus = "REFUNDED";
            RefundFailureReason = null;
            return;
        }

        throw new BusinessException(
            code: OrderDomainErrorCodes.InvalidOrderStatus,
            message: $"Cannot complete refund for order in status '{Status}'."
        );
    }

    /// <summary>
    /// Records a permanent refund failure reported by Payment Service for manual reconciliation.
    /// </summary>
    public void MarkRefundFailed(string? reason = null)
    {
        var normalizedReason = string.IsNullOrWhiteSpace(reason)
            ? "Refund failed at payment provider."
            : reason.Trim();

        if (normalizedReason.Length > 500)
        {
            normalizedReason = normalizedReason[..500];
        }

        PaymentRefundStatus = "FAILED";
        RefundFailureReason = normalizedReason;
        AddStatusHistory(Status, Status, $"Payment refund failed: {normalizedReason}");
    }

    public void Refund(string? reason = null, DateTime? utcNow = null, TimeSpan? refundWindow = null)
    {
        EnsureCanRefund(utcNow, refundWindow);

        PaymentRefundStatus = "REFUNDED";
        RefundFailureReason = null;
        ChangeStatus(OrderStatus.Refunded, reason ?? "Order refunded");
    }

    /// <summary>
    /// Resolves the effective UTC completion timestamp, falling back to status history or audit timestamps for legacy orders.
    /// </summary>
    public DateTime? GetEffectiveCompletedAt()
    {
        if (Status != OrderStatus.Completed)
            return null;

        if (CompletedAt.HasValue)
            return CompletedAt.Value;

        var historyTime = StatusHistories?
            .Where(h => h.ToStatus == OrderStatus.Completed)
            .OrderByDescending(h => h.ChangedAt)
            .Select(h => (DateTime?)h.ChangedAt)
            .FirstOrDefault();

        if (historyTime.HasValue)
            return historyTime.Value;

        if (LastModificationTime.HasValue)
            return LastModificationTime.Value;

        return CreationTime != default ? CreationTime : null;
    }

    /// <summary>
    /// Returns the UTC deadline until which a completed order may be refunded.
    /// </summary>
    public DateTime? GetRefundDeadline(TimeSpan refundWindow)
    {
        var completedAt = GetEffectiveCompletedAt();
        return completedAt?.Add(refundWindow);
    }

    /// <summary>
    /// Records customer receipt confirmation on a completed order, locking refunds and unlocking bill issuance immediately.
    /// </summary>
    public void ConfirmReceipt(DateTime? utcNow = null)
    {
        if (Status != OrderStatus.Completed)
        {
            throw new BusinessException(
                code: OrderDomainErrorCodes.InvalidOrderStatus,
                message: $"Cannot confirm receipt for order in status '{Status}'."
            );
        }

        if (CustomerConfirmedAt.HasValue)
            return;

        CustomerConfirmedAt = utcNow ?? DateTime.UtcNow;
        AddStatusHistory(Status, Status, "Customer confirmed order receipt", ChangedBy.Customer);
    }

    /// <summary>
    /// Returns true if the order is completed and within the allowed refund window.
    /// </summary>
    public bool CanRefund(DateTime utcNow, TimeSpan refundWindow)
    {
        if (Status != OrderStatus.Completed || CustomerConfirmedAt.HasValue)
            return false;

        var deadline = GetRefundDeadline(refundWindow);
        return deadline.HasValue && utcNow <= deadline.Value;
    }

    /// <summary>
    /// Returns true if the customer can still confirm receipt of this completed order.
    /// </summary>
    public bool CanConfirmReceipt(DateTime utcNow, TimeSpan refundWindow)
    {
        return Status == OrderStatus.Completed
            && !CustomerConfirmedAt.HasValue
            && CanRefund(utcNow, refundWindow);
    }

    /// <summary>
    /// Returns the UTC timestamp when the order becomes eligible for electronic bill issuance.
    /// </summary>
    public DateTime? GetBillEligibleAt(TimeSpan refundWindow)
    {
        if (CustomerConfirmedAt.HasValue)
            return CustomerConfirmedAt.Value;

        var completedAt = GetEffectiveCompletedAt();
        return completedAt?.Add(refundWindow);
    }

    /// <summary>
    /// Returns true if the order has been confirmed by the customer or completed for at least the refund cutoff window.
    /// </summary>
    public bool CanIssueBill(DateTime utcNow, TimeSpan refundWindow)
    {
        if (Status != OrderStatus.Completed)
            return false;

        if (CustomerConfirmedAt.HasValue)
            return true;

        var eligibleAt = GetBillEligibleAt(refundWindow);
        return eligibleAt.HasValue && utcNow >= eligibleAt.Value;
    }

    /// <summary>
    /// Records QuickSign electronic bill metadata on the order in an idempotent manner.
    /// </summary>
    public void MarkBillIssued(string? documentId, string documentCode, DateTime issuedAt, DateTime downloadExpiresAt)
    {
        Check.NotNullOrWhiteSpace(documentCode, nameof(documentCode));

        // Preserve original issuance metadata if already recorded
        if (!string.IsNullOrWhiteSpace(QuickSignDocumentCode))
            return;

        QuickSignDocumentId = string.IsNullOrWhiteSpace(documentId) ? null : documentId.Trim();
        QuickSignDocumentCode = documentCode.Trim();
        BillIssuedAt = issuedAt;
        BillDownloadExpiresAt = downloadExpiresAt;
    }

    /// <summary>
    /// Returns true if an electronic bill has been issued and is still within the download retention window.
    /// </summary>
    public bool CanDownloadBill(DateTime utcNow)
    {
        return (!string.IsNullOrWhiteSpace(QuickSignDocumentId) || !string.IsNullOrWhiteSpace(QuickSignDocumentCode))
            && BillDownloadExpiresAt.HasValue
            && utcNow <= BillDownloadExpiresAt.Value;
    }

    /// <summary>
    /// Reverts an order from processing state (e.g. Pending/WaitingStock) back to Draft status (e.g. when stock is rejected).
    /// </summary>
    public void RevertToDraft(string? reason = null)
    {
        if (Status == OrderStatus.Draft)
            return;

        ChangeStatus(OrderStatus.Draft, string.IsNullOrWhiteSpace(reason) ? "Order reverted to draft" : reason);
    }

    /// <summary>
    /// Controlled status transition. Only used for intermediate states
    /// (WaitingPayment, WaitingStock, Preparing, Delivering...).
    /// Do not use for Confirm / Cancel (use dedicated methods).
    /// </summary>
    public void UpdateStatus(OrderStatus newStatus)
    {
        if (Status == newStatus)
            return;

        if (newStatus == OrderStatus.Confirmed || newStatus == OrderStatus.Cancelled || newStatus == OrderStatus.Refunded || newStatus == OrderStatus.Refunding)
            throw new BusinessException("UseConfirmOrCancelMethodInstead", "Vui lòng sử dụng phương thức Confirm, Cancel hoặc Refund chuyên dụng.");

        EnsureValidTransition(newStatus);

        ChangeStatus(newStatus, $"Status changed to {newStatus}");
    }

    #endregion

    #region Private helpers

    private void EnsureIsDraft()
    {
        if (Status != OrderStatus.Draft)
        {
            throw new BusinessException(
                code: OrderDomainErrorCodes.CannotUpdateNonDraftOrder,
                message: "Không thể chỉnh sửa thông tin đơn hàng khi đơn đã vào quy trình xử lý. Chỉ được chỉnh sửa khi đơn ở trạng thái Nháp (Draft)."
            ).WithData("CurrentStatus", Status);
        }
    }

    private void EnsureCanUpdateAddress()
    {
        var addressModifiableStatuses = new[]
        {
            OrderStatus.Draft,
            OrderStatus.Pending,
            OrderStatus.WaitingInventory,
            OrderStatus.WaitingStock,
            OrderStatus.WaitingPayment,
            OrderStatus.Confirmed
        };

        if (!addressModifiableStatuses.Contains(Status))
        {
            throw new BusinessException(
                code: OrderDomainErrorCodes.InvalidOrderStatus,
                message: $"Không thể cập nhật địa chỉ giao hàng khi đơn hàng ở trạng thái '{Status}'."
            );
        }
    }

    private void RecalculateTotalAmount()
    {
        TotalAmount = OrderItems.Sum(x => x.Quantity * x.UnitPrice);
    }

    private void ChangeStatus(OrderStatus newStatus, string note)
    {
        if (Status == newStatus)
            return;

        var oldStatus = Status;
        Status = newStatus;
        Version++;

        if (newStatus == OrderStatus.Completed && CompletedAt == null)
        {
            CompletedAt = DateTime.UtcNow;
        }

        AddStatusHistory(oldStatus, newStatus, note);

        // Automatically emit distributed ETO when status transitions (ABP Transactional Outbox)
        EmitStatusChangedEvent(newStatus);
    }

    private void EmitStatusChangedEvent(OrderStatus newStatus)
    {
        switch (newStatus)
        {
            case OrderStatus.Preparing:
                AddDistributedEvent(new OrderPreparingEto
                {
                    EventId = Guid.NewGuid(),
                    OrderId = Id,
                    CorrelationId = CorrelationId,
                    OccurredAt = DateTime.UtcNow,
                    Items = MapToItemEtos()
                });
                break;

            case OrderStatus.Delivering:
                AddDistributedEvent(new OrderDeliveringEto
                {
                    EventId = Guid.NewGuid(),
                    OrderId = Id,
                    CorrelationId = CorrelationId,
                    OccurredAt = DateTime.UtcNow,
                    Items = MapToItemEtos()
                });
                break;

            case OrderStatus.Completed:
                AddDistributedEvent(new OrderCompletedEto
                {
                    EventId = Guid.NewGuid(),
                    OrderId = Id,
                    CorrelationId = CorrelationId,
                    OccurredAt = DateTime.UtcNow,
                    Items = MapToItemEtos()
                });
                break;
        }
    }

    private List<OrderItemEto> MapToItemEtos()
    {
        return OrderItems.Select(x => new OrderItemEto
        {
            FoodItemId = x.Sku,
            ItemName = x.ItemName,
            Quantity = x.Quantity,
            UnitPrice = x.UnitPrice,
            SelectedVariantName = x.SelectedVariantName ?? string.Empty,
            SelectedToppings = x.SelectedToppings
        }).ToList();
    }

    private void AddStatusHistory(
        OrderStatus? fromStatus,
        OrderStatus toStatus,
        string note,
        ChangedBy changedBy = ChangedBy.System)
    {
        StatusHistories.Add(new OrderStatusHistory(
            Guid.NewGuid(),
            Id,
            fromStatus,
            toStatus,
            note,
            changedBy));
    }

    private void EnsureCanConfirm()
    {
        if (Status != OrderStatus.WaitingPayment &&
            Status != OrderStatus.WaitingStock)
        {
            throw new BusinessException(
                code: OrderDomainErrorCodes.InvalidOrderStatus,
                message: "Trạng thái đơn hàng hiện tại không hợp lệ để xác nhận."
            );
        }
    }

    private void EnsureCanCancel()
    {
        var cancellableStatuses = new[]
        {
            OrderStatus.Draft,
            OrderStatus.Pending,
            OrderStatus.WaitingInventory,
            OrderStatus.WaitingPayment,
            OrderStatus.WaitingStock,
            OrderStatus.Confirmed,
            OrderStatus.Preparing
        };

        if (!cancellableStatuses.Contains(Status))
        {
            throw new BusinessException(
                code: OrderDomainErrorCodes.InvalidOrderStatus,
                message: $"Không thể hủy đơn hàng ở trạng thái '{Status}'."
            );
        }
    }

    private void EnsureCanRefund(DateTime? utcNow = null, TimeSpan? refundWindow = null)
    {
        var refundableStatuses = new[]
        {
            OrderStatus.Completed
        };

        if (!refundableStatuses.Contains(Status))
        {
            throw new BusinessException(
                code: OrderDomainErrorCodes.InvalidOrderStatus,
                message: $"Cannot refund order in status '{Status}'."
            );
        }

        if (CustomerConfirmedAt.HasValue)
        {
            throw new BusinessException(
                code: OrderDomainErrorCodes.OrderAlreadyConfirmedByCustomer,
                message: "Order receipt has already been confirmed by the customer and cannot be refunded."
            )
            .WithData("CustomerConfirmedAt", CustomerConfirmedAt.Value);
        }

        var effectiveCompletedAt = GetEffectiveCompletedAt();
        if (effectiveCompletedAt.HasValue)
        {
            var effectiveWindow = refundWindow ?? TimeSpan.FromHours(24);
            var deadline = effectiveCompletedAt.Value.Add(effectiveWindow);
            if ((utcNow ?? DateTime.UtcNow) > deadline)
            {
                throw new BusinessException(
                    code: OrderDomainErrorCodes.RefundWindowExpired,
                    message: "Refund window has expired for this completed order."
                )
                .WithData("CompletedAt", effectiveCompletedAt.Value)
                .WithData("RefundDeadline", deadline);
            }
        }
    }

    private void EnsureValidTransition(OrderStatus newStatus)
    {
        // Simple state machine validation
        var allowed = Status switch
        {
            OrderStatus.Draft => new[]
            {
                OrderStatus.Pending,
                OrderStatus.Cancelled
            },
            OrderStatus.Pending => new[]
            {
                OrderStatus.Draft,
                OrderStatus.WaitingInventory,
                OrderStatus.WaitingPayment,
                OrderStatus.WaitingStock,
                OrderStatus.Cancelled
            },
            OrderStatus.WaitingInventory => new[]
            {
                OrderStatus.Draft,
                OrderStatus.WaitingPayment,
                OrderStatus.WaitingStock,
                OrderStatus.Cancelled
            },
            OrderStatus.WaitingPayment => new[]
            {
                OrderStatus.Draft,
                OrderStatus.WaitingStock,
                OrderStatus.Confirmed,
                OrderStatus.Cancelled
            },
            OrderStatus.WaitingStock => new[]
            {
                OrderStatus.Draft,
                OrderStatus.Confirmed,
                OrderStatus.Cancelled
            },
            OrderStatus.Confirmed => new[]
            {
                OrderStatus.Preparing,
                OrderStatus.Cancelled
            },
            OrderStatus.Preparing => new[]
            {
                OrderStatus.Delivering,
                OrderStatus.Cancelled
            },
            OrderStatus.Delivering => new[]
            {
                OrderStatus.Completed,
                OrderStatus.Cancelled
            },
            OrderStatus.Completed => new[]
            {
                OrderStatus.Refunding
            },
            OrderStatus.Refunding => new[]
            {
                OrderStatus.Refunded
            },
            _ => Array.Empty<OrderStatus>()
        };

        if (!allowed.Contains(newStatus))
        {
            throw new BusinessException(
                code: OrderDomainErrorCodes.InvalidOrderStatus,
                message: $"Không thể chuyển trạng thái đơn hàng từ '{Status}' sang '{newStatus}'."
            )
            .WithData("Current", Status)
            .WithData("Target", newStatus);
        }
    }

    #endregion
}