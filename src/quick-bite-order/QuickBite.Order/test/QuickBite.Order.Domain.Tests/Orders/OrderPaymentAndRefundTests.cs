using System;
using System.Linq;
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

    [Fact]
    public void UpdateStatus_To_Completed_Should_Set_CompletedAt()
    {
        var order = CreateOrderWithStatus(OrderStatus.Delivering, PaymentMethod.Wallet);
        order.CompletedAt.ShouldBeNull();

        var before = DateTime.UtcNow.AddSeconds(-1);
        order.UpdateStatus(OrderStatus.Completed);
        var after = DateTime.UtcNow.AddSeconds(1);

        order.Status.ShouldBe(OrderStatus.Completed);
        order.CompletedAt.ShouldNotBeNull();
        order.CompletedAt.Value.ShouldBeGreaterThanOrEqualTo(before);
        order.CompletedAt.Value.ShouldBeLessThanOrEqualTo(after);
    }

    [Fact]
    public void GetEffectiveCompletedAt_Should_Fallback_To_StatusHistory_When_CompletedAt_Is_Null()
    {
        var order = CreateOrderWithStatus(OrderStatus.Delivering, PaymentMethod.Wallet);
        order.UpdateStatus(OrderStatus.Completed);
        var recordedHistoryTime = DateTime.UtcNow.AddHours(-10);

        // Simulate a legacy completed order where CompletedAt was not persisted
        typeof(AggregateRoots).GetProperty(nameof(AggregateRoots.CompletedAt))!.SetValue(order, null);
        var completedHistory = order.StatusHistories.Last(h => h.ToStatus == OrderStatus.Completed);
        typeof(OrderStatusHistory).GetProperty(nameof(OrderStatusHistory.ChangedAt))!.SetValue(completedHistory, recordedHistoryTime);

        order.GetEffectiveCompletedAt().ShouldBe(recordedHistoryTime);
    }

    [Fact]
    public void RequestRefund_Within_24_Hours_Should_Succeed()
    {
        var order = CreateOrderWithStatus(OrderStatus.Completed, PaymentMethod.Wallet);
        var completedAt = new DateTime(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc);
        typeof(AggregateRoots).GetProperty(nameof(AggregateRoots.CompletedAt))!.SetValue(order, completedAt);

        var nowWithinWindow = completedAt.AddHours(23).AddMinutes(59);
        order.CanRefund(nowWithinWindow, TimeSpan.FromHours(24)).ShouldBeTrue();

        order.RequestRefund("Within 24h window", nowWithinWindow, TimeSpan.FromHours(24));
        order.Status.ShouldBe(OrderStatus.Refunding);
    }

    [Fact]
    public void RequestRefund_After_24_Hours_Should_Throw_RefundWindowExpired()
    {
        var order = CreateOrderWithStatus(OrderStatus.Completed, PaymentMethod.Wallet);
        var completedAt = new DateTime(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);
        typeof(AggregateRoots).GetProperty(nameof(AggregateRoots.CompletedAt))!.SetValue(order, completedAt);

        var nowAfterWindow = completedAt.AddHours(24).AddSeconds(1);
        order.CanRefund(nowAfterWindow, TimeSpan.FromHours(24)).ShouldBeFalse();

        var ex = Should.Throw<BusinessException>(() =>
            order.RequestRefund("Late refund request", nowAfterWindow, TimeSpan.FromHours(24)));
        ex.Code.ShouldBe(OrderDomainErrorCodes.RefundWindowExpired);
        order.Status.ShouldBe(OrderStatus.Completed);
    }

    [Fact]
    public void CanIssueBill_Should_Be_False_Before_24_Hours_And_True_After_24_Hours()
    {
        var order = CreateOrderWithStatus(OrderStatus.Completed, PaymentMethod.Wallet);
        var completedAt = new DateTime(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);
        typeof(AggregateRoots).GetProperty(nameof(AggregateRoots.CompletedAt))!.SetValue(order, completedAt);

        var refundWindow = TimeSpan.FromHours(24);
        order.CanIssueBill(completedAt.AddHours(23), refundWindow).ShouldBeFalse();
        order.CanIssueBill(completedAt.AddHours(24), refundWindow).ShouldBeTrue();
    }

    [Fact]
    public void CanDownloadBill_Should_Be_True_Within_2_Months_And_False_After_Expiry()
    {
        var order = CreateOrderWithStatus(OrderStatus.Completed, PaymentMethod.Wallet);
        var issuedAt = new DateTime(2026, 12, 17, 8, 0, 0, DateTimeKind.Utc);
        var expiresAt = issuedAt.AddMonths(2);

        order.MarkBillIssued("11111111-2222-3333-4444-555555555555", "DOC-2026-ABCD1234", issuedAt, expiresAt);

        order.QuickSignDocumentId.ShouldBe("11111111-2222-3333-4444-555555555555");
        order.QuickSignDocumentCode.ShouldBe("DOC-2026-ABCD1234");
        order.CanDownloadBill(issuedAt.AddMonths(1)).ShouldBeTrue();
        order.CanDownloadBill(expiresAt).ShouldBeTrue();
        order.CanDownloadBill(expiresAt.AddSeconds(1)).ShouldBeFalse();
    }

    [Fact]
    public void ConfirmReceipt_Should_Set_CustomerConfirmedAt_Lock_Refund_And_Unlock_Bill_Immediately()
    {
        var order = CreateOrderWithStatus(OrderStatus.Completed, PaymentMethod.Wallet);
        var completedAt = new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc);
        typeof(AggregateRoots).GetProperty(nameof(AggregateRoots.CompletedAt))!.SetValue(order, completedAt);

        var confirmedAt = completedAt.AddMinutes(15);
        var refundWindow = TimeSpan.FromHours(24);

        order.CanConfirmReceipt(confirmedAt, refundWindow).ShouldBeTrue();
        order.ConfirmReceipt(confirmedAt);

        order.CustomerConfirmedAt.ShouldBe(confirmedAt);
        order.CanConfirmReceipt(confirmedAt, refundWindow).ShouldBeFalse();
        order.CanRefund(confirmedAt, refundWindow).ShouldBeFalse();
        order.CanIssueBill(confirmedAt, refundWindow).ShouldBeTrue();

        order.StatusHistories.ShouldContain(h =>
            h.FromStatus == OrderStatus.Completed &&
            h.ToStatus == OrderStatus.Completed &&
            h.ChangedBy == ChangedBy.Customer);

        var ex = Should.Throw<BusinessException>(() =>
            order.RequestRefund("Changed mind", confirmedAt, refundWindow));
        ex.Code.ShouldBe(OrderDomainErrorCodes.OrderAlreadyConfirmedByCustomer);
    }

    [Fact]
    public void ConfirmReceipt_Should_Be_Idempotent()
    {
        var order = CreateOrderWithStatus(OrderStatus.Completed, PaymentMethod.Wallet);
        var firstConfirmedAt = new DateTime(2026, 12, 18, 10, 15, 0, DateTimeKind.Utc);

        order.ConfirmReceipt(firstConfirmedAt);
        var historyCountAfterFirst = order.StatusHistories.Count;

        order.ConfirmReceipt(firstConfirmedAt.AddMinutes(5));

        order.CustomerConfirmedAt.ShouldBe(firstConfirmedAt);
        order.StatusHistories.Count.ShouldBe(historyCountAfterFirst);
    }

    [Fact]
    public void ConfirmReceipt_Should_Throw_When_Order_Is_Not_Completed()
    {
        var order = CreateOrderWithStatus(OrderStatus.Delivering, PaymentMethod.Wallet);

        var ex = Should.Throw<BusinessException>(() => order.ConfirmReceipt(DateTime.UtcNow));
        ex.Code.ShouldBe(OrderDomainErrorCodes.InvalidOrderStatus);
    }
}
