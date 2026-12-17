using System;

namespace QuickBite.Order.Domain.Orders.Options;

/// <summary>
/// Configuration options governing order refund cutoff windows and electronic bill retention.
/// </summary>
public class OrderBillingOptions
{
    public double RefundWindowHours { get; set; } = 24d;

    public int BillDownloadRetentionMonths { get; set; } = 2;

    public TimeSpan RefundWindow => TimeSpan.FromHours(Math.Max(0, RefundWindowHours));
}
