using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using QuickBite.Order.Domain.Enums;
using QuickBite.Order.Domain.Inbox;
using QuickBite.Order.Domain.Orders.Repositories;
using QuickBite.Order.Domain.Shared.Event;
using QuickBite.Order.Domain.Shared.Event.External;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.EventBus.Distributed;
using Volo.Abp.EventBus.Local;
using Volo.Abp.Uow;

namespace QuickBite.Order.Domain.Orders.Managers;

[UnitOfWork]
public class OrderFulfillmentManager : DomainService
{
    private readonly IOrderRepository _orderRepository;
    private readonly IDistributedEventBus _distributedEventBus;
    private readonly ILocalEventBus _localEventBus;
    private readonly IRepository<InboxMessage, Guid> _inboxRepository;
    private readonly ILogger<OrderFulfillmentManager> _logger;

    public OrderFulfillmentManager(
        IOrderRepository orderRepository,
        IDistributedEventBus distributedEventBus,
        ILocalEventBus localEventBus,
        IRepository<InboxMessage, Guid> inboxRepository,
        ILogger<OrderFulfillmentManager> logger)
    {
        _orderRepository = orderRepository;
        _distributedEventBus = distributedEventBus;
        _localEventBus = localEventBus;
        _inboxRepository = inboxRepository;
        _logger = logger;
    }

    public async Task ProcessStockReservedAsync(StockReservedEto eventData)
    {
        if (eventData.EventId != Guid.Empty && await _inboxRepository.AnyAsync(x => x.EventId == eventData.EventId))
        {
            _logger.LogInformation("[ProcessStockReserved] Skipping duplicate eventId: {EventId}", eventData.EventId);
            return;
        }

        var order = await _orderRepository.FindAsync(eventData.OrderId);
        if (order != null)
        {
            // Two-layer Idempotency Guard: prevent Poison Pill exceptions when replaying Kafka messages
            if (order.Status == OrderStatus.WaitingPayment)
            {
                _logger.LogInformation("[ProcessStockReserved] Order {OrderId} is already in WaitingPayment. Skipping duplicate transition.", order.Id);
                return;
            }

            var validInitialStatuses = new[] { OrderStatus.Pending, OrderStatus.WaitingInventory, OrderStatus.WaitingStock };
            if (!validInitialStatuses.Contains(order.Status))
            {
                _logger.LogWarning(
                    "[ProcessStockReserved] Skipping transition for OrderId: {OrderId}. Current status '{Status}' cannot transition to WaitingPayment.",
                    order.Id, order.Status);
                return;
            }

            order.UpdateStatus(OrderStatus.WaitingPayment);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            var orderWaitingPaymentEto = new OrderWaitingPaymentEto
            {
                EventId = Guid.NewGuid(),
                OrderId = order.Id,
                OrderCode = order.OrderCode,
                CustomerId = order.CustomerId,
                TotalAmount = order.TotalAmount,
                Currency = order.Currency,
                PaymentMethod = order.PaymentMethod.ToCode(),
                CorrelationId = order.CorrelationId,
                OccurredAt = DateTime.UtcNow
            };
            await _distributedEventBus.PublishAsync(orderWaitingPaymentEto);

            if (eventData.EventId != Guid.Empty)
            {
                await _inboxRepository.InsertAsync(new InboxMessage(
                    Guid.NewGuid(),
                    eventData.EventId,
                    "stock.reserved",
                    "OrderFulfillmentManager",
                    System.Text.Json.JsonSerializer.Serialize(eventData)
                ), autoSave: true);
            }
        }
    }

    public async Task ProcessStockRejectedAsync(StockRejectedEto eventData)
    {
        if (eventData.EventId != Guid.Empty && await _inboxRepository.AnyAsync(x => x.EventId == eventData.EventId))
        {
            _logger.LogInformation("[ProcessStockRejected] Skipping duplicate eventId: {EventId}", eventData.EventId);
            return;
        }

        var order = await _orderRepository.FindAsync(eventData.OrderId);
        if (order != null)
        {
            var revertibleStatuses = new[]
            {
                OrderStatus.Pending,
                OrderStatus.WaitingInventory,
                OrderStatus.WaitingStock,
            };

            if (!Array.Exists(revertibleStatuses, s => s == order.Status))
            {
                _logger.LogWarning(
                    "[StockRejected] Skipping revert for OrderId: {OrderId}. Current status '{Status}' is not revertible.",
                    order.Id, order.Status);
                return;
            }

            string reason = !string.IsNullOrWhiteSpace(eventData.Reason)
                ? eventData.Reason
                : "Sản phẩm trong kho không đủ đáp ứng (Stock rejected).";

            order.RevertToDraft(reason);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            var orderRevertedEto = new OrderRevertedToDraftEto
            {
                EventId = Guid.NewGuid(),
                OrderId = order.Id,
                OrderCode = order.OrderCode,
                CustomerId = order.CustomerId,
                RestaurantId = order.RestaurantId,
                Reason = reason,
                Code = "OUT_OF_STOCK",
                CorrelationId = order.CorrelationId,
                OccurredAt = DateTime.UtcNow
            };

            await _distributedEventBus.PublishAsync(orderRevertedEto);

            if (eventData.EventId != Guid.Empty)
            {
                await _inboxRepository.InsertAsync(new InboxMessage(
                    Guid.NewGuid(),
                    eventData.EventId,
                    "stock.rejected",
                    "OrderFulfillmentManager",
                    System.Text.Json.JsonSerializer.Serialize(eventData)
                ), autoSave: true);
            }
        }
    }

    public async Task ProcessPaymentAuthorizedAsync(PaymentAuthorizedEto eventData)
    {
        if (eventData.EventId != Guid.Empty && await _inboxRepository.AnyAsync(x => x.EventId == eventData.EventId))
        {
            _logger.LogInformation("[ProcessPaymentAuthorized] Skipping duplicate eventId: {EventId}", eventData.EventId);
            return;
        }

        var order = await _orderRepository.FindAsync(eventData.OrderId);
        if (order != null)
        {
            if (order.Status == OrderStatus.WaitingPayment || order.Status == OrderStatus.WaitingStock)
            {
                order.SetPaymentTransactionId(
                    eventData.ProviderTransactionId
                    ?? eventData.TransactionId
                    ?? (eventData.PaymentId != Guid.Empty ? eventData.PaymentId.ToString() : null));
                order.Confirm();
                await _orderRepository.UpdateAsync(order, autoSave: true);
                _logger.LogInformation("[ProcessPaymentAuthorized] Order {OrderId} status updated to CONFIRMED.", order.Id);

                // Publish OrderConfirmedEto event on status change to Confirmed
                var orderConfirmedEto = new OrderConfirmedEto
                {
                    EventId = Guid.NewGuid(),
                    OrderId = order.Id,
                    CorrelationId = order.CorrelationId,
                    OccurredAt = DateTime.UtcNow,
                    Items = order.OrderItems.Select(x => new OrderItemEto
                    {
                        FoodItemId = x.Sku,
                        ItemName = x.ItemName,
                        Quantity = x.Quantity,
                        UnitPrice = x.UnitPrice,
                        SelectedVariantName = x.SelectedVariantName ?? string.Empty,
                        SelectedToppings = x.SelectedToppings
                    }).ToList()
                };
                await _distributedEventBus.PublishAsync(orderConfirmedEto);
                await _localEventBus.PublishAsync(orderConfirmedEto);
                _logger.LogInformation("[ProcessPaymentAuthorized] Published OrderConfirmedEto for OrderId: {OrderId}", order.Id);

                if (eventData.EventId != Guid.Empty)
                {
                    await _inboxRepository.InsertAsync(new InboxMessage(
                        Guid.NewGuid(),
                        eventData.EventId,
                        "payment.authorized",
                        "OrderFulfillmentManager",
                        System.Text.Json.JsonSerializer.Serialize(eventData)
                    ), autoSave: true);
                }
            }
            else
            {
                _logger.LogWarning(
                    "[ProcessPaymentAuthorized] Skipping confirm for OrderId: {OrderId}. Current status '{Status}' is not valid for confirm.",
                    order.Id, order.Status);
            }
        }
    }

    public async Task ProcessPaymentFailedAsync(PaymentFailedEto eventData)
    {
        if (eventData.EventId != Guid.Empty && await _inboxRepository.AnyAsync(x => x.EventId == eventData.EventId))
        {
            _logger.LogInformation("[ProcessPaymentFailed] Skipping duplicate eventId: {EventId}", eventData.EventId);
            return;
        }

        var order = await _orderRepository.FindAsync(eventData.OrderId);
        if (order != null)
        {
            if (order.Status == OrderStatus.Cancelled)
            {
                _logger.LogInformation("[ProcessPaymentFailed] Order {OrderId} is already Cancelled. Skipping.", order.Id);
                return;
            }

            if (order.Status == OrderStatus.Completed || order.Status == OrderStatus.Delivering)
            {
                _logger.LogWarning(
                    "[ProcessPaymentFailed] Skipping cancellation for OrderId: {OrderId}. Current status '{Status}' cannot be cancelled.",
                    order.Id, order.Status);
                return;
            }

            string reason = !string.IsNullOrWhiteSpace(eventData.Reason) ? eventData.Reason : "Thanh toán thất bại.";
            order.Cancel(reason);
            await _orderRepository.UpdateAsync(order, autoSave: true);
            _logger.LogInformation("[ProcessPaymentFailed] Order {OrderId} cancelled due to failed payment. Reason: {Reason}", order.Id, reason);

            var orderCancelledEto = new OrderCancelledEto
            {
                EventId = Guid.NewGuid(),
                OrderId = order.Id,
                Reason = reason,
                CorrelationId = order.CorrelationId,
                OccurredAt = DateTime.UtcNow,
                Items = order.OrderItems.Select(x => new OrderItemEto
                {
                    FoodItemId = x.Sku,
                    ItemName = x.ItemName,
                    Quantity = x.Quantity,
                    UnitPrice = x.UnitPrice,
                    SelectedVariantName = x.SelectedVariantName ?? string.Empty,
                    SelectedToppings = x.SelectedToppings
                }).ToList()
            };
            await _distributedEventBus.PublishAsync(orderCancelledEto);

            if (eventData.EventId != Guid.Empty)
            {
                await _inboxRepository.InsertAsync(new InboxMessage(
                    Guid.NewGuid(),
                    eventData.EventId,
                    "payment.failed",
                    "OrderFulfillmentManager",
                    System.Text.Json.JsonSerializer.Serialize(eventData)
                ), autoSave: true);
            }
        }
    }

    public async Task ProcessPaymentRefundedAsync(PaymentRefundedEto eventData)
    {
        if (eventData.EventId != Guid.Empty && await _inboxRepository.AnyAsync(x => x.EventId == eventData.EventId))
        {
            _logger.LogInformation("[ProcessPaymentRefunded] Skipping duplicate eventId: {EventId}", eventData.EventId);
            return;
        }

        var order = await _orderRepository.FindAsync(eventData.OrderId, includeDetails: true);
        if (order == null)
        {
            _logger.LogWarning("[ProcessPaymentRefunded] Order {OrderId} not found.", eventData.OrderId);
            return;
        }

        if (string.Equals(order.PaymentRefundStatus, "REFUNDED", StringComparison.OrdinalIgnoreCase)
            && order.Status is OrderStatus.Refunded or OrderStatus.Cancelled)
        {
            _logger.LogInformation("[ProcessPaymentRefunded] Order {OrderId} already marked as REFUNDED. Skipping.", order.Id);
            return;
        }

        var wasRefunding = order.Status == OrderStatus.Refunding;
        var refundRef = eventData.ProviderRefundTransactionId ?? eventData.RefundTransactionId;
        order.CompleteRefund(refundRef, eventData.Reason);
        await _orderRepository.UpdateAsync(order, autoSave: true);

        if (wasRefunding && order.Status == OrderStatus.Refunded)
        {
            var orderRefundedEto = new OrderRefundedEto
            {
                EventId = Guid.NewGuid(),
                OrderId = order.Id,
                Reason = string.IsNullOrWhiteSpace(eventData.Reason) ? "Payment refunded" : eventData.Reason,
                CorrelationId = order.CorrelationId,
                OccurredAt = DateTime.UtcNow,
                Items = order.OrderItems.Select(x => new OrderItemEto
                {
                    FoodItemId = x.Sku,
                    ItemName = x.ItemName,
                    Quantity = x.Quantity,
                    UnitPrice = x.UnitPrice,
                    SelectedVariantName = x.SelectedVariantName ?? string.Empty,
                    SelectedToppings = x.SelectedToppings
                }).ToList()
            };
            await _distributedEventBus.PublishAsync(orderRefundedEto);
        }

        if (eventData.EventId != Guid.Empty)
        {
            await _inboxRepository.InsertAsync(new InboxMessage(
                Guid.NewGuid(),
                eventData.EventId,
                "payment.refunded",
                "OrderFulfillmentManager",
                System.Text.Json.JsonSerializer.Serialize(eventData)
            ), autoSave: true);
        }
    }

    public async Task ProcessPaymentRefundFailedAsync(PaymentRefundFailedEto eventData)
    {
        if (eventData.EventId != Guid.Empty && await _inboxRepository.AnyAsync(x => x.EventId == eventData.EventId))
        {
            _logger.LogInformation("[ProcessPaymentRefundFailed] Skipping duplicate eventId: {EventId}", eventData.EventId);
            return;
        }

        var order = await _orderRepository.FindAsync(eventData.OrderId);
        if (order == null)
        {
            _logger.LogWarning("[ProcessPaymentRefundFailed] Order {OrderId} not found.", eventData.OrderId);
            return;
        }

        order.MarkRefundFailed(eventData.Reason);
        await _orderRepository.UpdateAsync(order, autoSave: true);

        if (eventData.EventId != Guid.Empty)
        {
            await _inboxRepository.InsertAsync(new InboxMessage(
                Guid.NewGuid(),
                eventData.EventId,
                "payment.refund-failed",
                "OrderFulfillmentManager",
                System.Text.Json.JsonSerializer.Serialize(eventData)
            ), autoSave: true);
        }
    }
}
