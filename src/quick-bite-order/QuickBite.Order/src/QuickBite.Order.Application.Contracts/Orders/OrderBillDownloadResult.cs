namespace QuickBite.Order.Orders;

/// <summary>
/// Binary PDF download payload returned to the HTTP controller.
/// </summary>
public sealed record OrderBillDownloadResult(
    byte[] ContentBytes,
    string ContentType,
    string FileName,
    string DocumentId,
    string DocumentCode);
