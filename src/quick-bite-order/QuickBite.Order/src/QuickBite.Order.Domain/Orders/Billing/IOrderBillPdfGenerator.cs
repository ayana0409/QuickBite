namespace QuickBite.Order.Domain.Orders.Billing;

/// <summary>
/// Generates an unsigned electronic receipt PDF document for a completed order.
/// </summary>
public interface IOrderBillPdfGenerator
{
    byte[] GeneratePdf(AggregateRoots.Order order);
}
