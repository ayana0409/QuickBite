using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using QuickBite.Order.Domain.Enums;
using QuickBite.Order.Domain.Shared.Event;
using Volo.Abp.BackgroundWorkers;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EventBus.Distributed;
using Volo.Abp.Threading;
using Volo.Abp.Timing;
using Volo.Abp.Uow;
using OrderEntity = QuickBite.Order.Domain.Orders.AggregateRoots.Order;

namespace QuickBite.Order.Infrastructure.BackgroundWorkers;

/// <summary>
/// Daily background worker that reconciles orders stuck in Refunding or PaymentRefundStatus=PENDING
/// once per day at a fixed UTC+7 time (RunDailyAt).
/// </summary>
public class RefundReconciliationWorker : AsyncPeriodicBackgroundWorkerBase
{
    private const int BatchSize = 50;
    private readonly TimeSpan _dailyRunTime;
    private DateTime? _lastRunDate;

    public RefundReconciliationWorker(
        AbpAsyncTimer timer,
        IServiceScopeFactory serviceScopeFactory,
        IOptions<RefundReconciliationOptions> optionsAccessor)
        : base(timer, serviceScopeFactory)
    {
        var runDailyAt = optionsAccessor.Value?.RunDailyAt;
        if (!TimeSpan.TryParseExact(runDailyAt, @"hh\:mm", CultureInfo.InvariantCulture, out _dailyRunTime))
        {
            _dailyRunTime = TimeSpan.FromHours(2);
        }

        // Lightweight in-memory check once per minute; queries DB only once daily at RunDailyAt (UTC+7)
        Timer.Period = 60_000;
        Timer.RunOnStart = false;
    }

    protected override async Task DoWorkAsync(PeriodicBackgroundWorkerContext workerContext)
    {
        var vnNow = DateTime.UtcNow.AddHours(7);
        if (_lastRunDate == vnNow.Date || vnNow.TimeOfDay < _dailyRunTime)
        {
            return;
        }
        _lastRunDate = vnNow.Date;

        var uowManager = workerContext.ServiceProvider.GetRequiredService<IUnitOfWorkManager>();
        var orderRepository = workerContext.ServiceProvider.GetRequiredService<IRepository<OrderEntity, Guid>>();
        var distributedEventBus = workerContext.ServiceProvider.GetRequiredService<IDistributedEventBus>();
        var clock = workerContext.ServiceProvider.GetRequiredService<IClock>();

        using var uow = uowManager.Begin(requiresNew: true);

        var now = clock.Now;
        var staleThreshold = now.AddMinutes(-5);
        var maxWindow = now.AddHours(-72);

        var queryable = await orderRepository.GetQueryableAsync();
        var stuckOrders = queryable
            .Where(x => (x.Status == OrderStatus.Refunding || x.PaymentRefundStatus == "PENDING")
                        && (x.LastModificationTime ?? x.CreationTime) <= staleThreshold
                        && (x.LastModificationTime ?? x.CreationTime) >= maxWindow)
            .OrderBy(x => x.LastModificationTime ?? x.CreationTime)
            .Take(BatchSize)
            .ToList();

        if (stuckOrders.Count == 0)
        {
            await uow.CompleteAsync();
            return;
        }

        Logger.LogInformation(
            "[RefundReconciliationWorker] Re-emitting refund request for {Count} stuck order(s).",
            stuckOrders.Count);

        foreach (var order in stuckOrders)
        {
            var refundEto = new OrderRefundRequestedEto
            {
                EventId = Guid.NewGuid(),
                OrderId = order.Id,
                OrderCode = order.OrderCode,
                CustomerId = order.CustomerId,
                RefundAmount = order.TotalAmount,
                Currency = order.Currency,
                PaymentMethod = order.PaymentMethod.ToCode(),
                Reason = "Automated refund reconciliation retry",
                CorrelationId = order.CorrelationId,
                OccurredAt = DateTime.UtcNow
            };

            await distributedEventBus.PublishAsync(refundEto);
        }

        await uow.CompleteAsync();
    }
}
