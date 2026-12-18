using System;

namespace QuickBite.Order.Orders;

/// <summary>
/// Electronic bill metadata returned after issuing or querying a QuickSign-signed order receipt.
/// </summary>
public class OrderBillDto
{
    public Guid OrderId { get; set; }

    public string OrderCode { get; set; } = string.Empty;

    public string DocumentId { get; set; } = string.Empty;

    public string DocumentCode { get; set; } = string.Empty;

    public DateTime IssuedAt { get; set; }

    public DateTime DownloadExpiresAt { get; set; }

    public bool IsDownloadable { get; set; }
}
