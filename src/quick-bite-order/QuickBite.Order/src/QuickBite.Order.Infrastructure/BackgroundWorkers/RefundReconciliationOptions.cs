namespace QuickBite.Order.Infrastructure.BackgroundWorkers;

/// <summary>
/// Configuration options for RefundReconciliationWorker.
/// </summary>
public class RefundReconciliationOptions
{
    public const string SectionName = "RefundReconciliation";

    /// <summary>
    /// Daily execution time in Vietnam timezone (UTC+7), 24-hour format HH:mm (e.g. "02:00").
    /// </summary>
    public string RunDailyAt { get; set; } = "02:00";
}
