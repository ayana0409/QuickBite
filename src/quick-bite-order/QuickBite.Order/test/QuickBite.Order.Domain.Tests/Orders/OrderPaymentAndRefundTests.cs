using System;
using System.Threading.Tasks;
using NSubstitute;
using QuickBite.Order.Domain.Enums;
using QuickBite.Order.Domain.Orders.Entities;
using QuickBite.Order.Domain.Orders.Managers;
using QuickBite.Order.Domain.Orders.Repositories;
using QuickBite.Order.Domain.Orders.ValueObjects;
using QuickBite.Order.Domain.Shared.Event;
using Shouldly;
using Volo.Abp;
using Volo.Abp.EventBus.Distributed;
using Xunit;
using AggregateRoots = QuickBite.Order.Domain.Orders.AggregateRoots.Order;

namespace QuickBite.Order.Domain.Tests.Orders;

public class OrderPaymentAndRefundTests : OrderDomainTestBase<OrderDomainTestModule>
{
    private static DeliveryAddress CreateTestAddress() =>
        new("Test User", "0901234567", "123 Le Loi", "Ben Nghe", "District 1", "Ho Chi Minh", "Leave at lobby");

    private static AggregateRoots CreateOrderWithStatus(OrderStatus targetStatus, PaymentMethod paymentMethod = PaymentMethod.Wallet)
    {
        var order = new AggregateRoots(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            CreateTestAddress(),
            Guid.NewGuid(),
            paymentMethod);

        order.SetOrderCode("QB-TEST-001");
        order.AddItem(new OrderItem(Guid.NewGuid(), Guid.NewGuid(), "Pho Bo", 1, 75000m));
        typeof(AggregateRoots).GetProperty(nameof(AggregateRoots.Status))!.SetValue(order, targetStatus);
        return order;
    }

    [Theory]
    [InlineData(null, PaymentMethod.MockPayment)]
    [InlineData("", PaymentMethod.MockPayment)]
    [InlineData("MOCK_PAYMENT", PaymentMethod.MockPayment)]
    [InlineData("MockPayment", PaymentMethod.MockPayment)]
    [InlineData("WALLET", PaymentMethod.Wallet)]
    [InlineData("wallet", PaymentMethod.Wallet)]
    public void ParsePaymentMethod_Should_Map_Supported_Values(string? raw, PaymentMethod expected)
    {
        var parsed = PaymentMethodExtensions.ParsePaymentMethod(raw);
        parsed.ShouldBe(expected);
    }

    [Fact]
    public void ParsePaymentMethod_Should_Throw_For_Unknown_Value()
    {
        var ex = Should.Throw<BusinessException>(() => PaymentMethodExtensions.ParsePaymentMethod("CRYPTO_COIN"));
        ex.Code.ShouldBe("Order:InvalidPaymentMethod");
    }

    [Fact]
    public void RequestRefund_Then_CompleteRefund_Should_Transition_Completed_To_Refunding_To_Refunded()
    {
        var order = CreateOrderWithStatus(OrderStatus.Completed, PaymentMethod.Wallet);

        order.RequestRefund("Food spilled during delivery");
        order.Status.ShouldBe(OrderStatus.Refunding);
        order.PaymentRefundStatus.ShouldBe("PENDING");

        order.CompleteRefund("REFUND-TX-999", "Refund confirmed");
        order.Status.ShouldBe(OrderStatus.Refunded);
        order.PaymentRefundStatus.ShouldBe("REFUNDED");
        order.RefundFailureReason.ShouldBeNull();
    }

    [Fact]
    public void CompleteRefund_For_Paid_Cancelled_Order_Should_Keep_Cancelled_And_Mark_Refunded()
    {
        var order = CreateOrderWithStatus(OrderStatus.Confirmed, PaymentMethod.Wallet);
        order.Cancel("Customer cancelled before preparation");
        order.MarkRefundPending();

        order.Status.ShouldBe(OrderStatus.Cancelled);
        order.PaymentRefundStatus.ShouldBe("PENDING");

        order.CompleteRefund("REFUND-TX-777");
        order.Status.ShouldBe(OrderStatus.Cancelled);
        order.PaymentRefundStatus.ShouldBe("REFUNDED");
    }

    [Fact]
    public void MarkRefundFailed_Should_Preserve_Refunding_Status_And_Record_Reason()
    {
        var order = CreateOrderWithStatus(OrderStatus.Completed, PaymentMethod.Wallet);
        order.RequestRefund("Customer requested refund");

        order.MarkRefundFailed("Identity wallet service timeout");

        order.Status.ShouldBe(OrderStatus.Refunding);
        order.PaymentRefundStatus.ShouldBe("FAILED");
        order.RefundFailureReason.ShouldBe("Identity wallet service timeout");
    }

    [Fact]
    public void RequestRefund_Should_Throw_When_Order_Is_Not_Completed()
    {
        var order = CreateOrderWithStatus(OrderStatus.Preparing, PaymentMethod.MockPayment);

        Should.Throw<BusinessException>(() => order.RequestRefund("Not delivered yet"));
    }

    [Fact]
    public async Task ProcessPaymentRefundedAsync_Should_Finalize_Refunding_Order_And_Publish_OrderRefundedEto()
    {
        var orderRepository = GetRequiredService<IOrderRepository>();
        var distributedEventBus = GetRequiredService<IDistributedEventBus>();
        var manager = GetRequiredService<OrderFulfillmentManager>();

        var order = CreateOrderWithStatus(OrderStatus.Refunding, PaymentMethod.Wallet);
        order.MarkRefundPending();

        orderRepository.FindAsync(order.Id, includeDetails: true).Returns(Task.FromResult<AggregateRoots?>(order));

        var eventData = new PaymentRefundedEto
        {
            EventId = Guid.NewGuid(),
            OrderId = order.Id,
            PaymentId = Guid.NewGuid(),
            RefundTransactionId = Guid.NewGuid().ToString(),
            ProviderRefundTransactionId = Guid.NewGuid().ToString(),
            PaymentMethod = "WALLET",
            RefundedAmount = 75000m,
            Currency = "VND",
            Reason = "Refund settled",
            CorrelationId = order.CorrelationId,
            OccurredAt = DateTime.UtcNow
        };

        await manager.ProcessPaymentRefundedAsync(eventData);

        order.Status.ShouldBe(OrderStatus.Refunded);
        order.PaymentRefundStatus.ShouldBe("REFUNDED");
        await orderRepository.Received(1).UpdateAsync(order, autoSave: true);
        await distributedEventBus.Received(1).PublishAsync(
            Arg.Is<OrderRefundedEto>(e => e.OrderId == order.Id && e.CorrelationId == order.CorrelationId));
    }
}
