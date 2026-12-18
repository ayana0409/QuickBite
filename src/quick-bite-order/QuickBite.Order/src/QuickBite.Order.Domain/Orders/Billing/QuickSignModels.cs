namespace QuickBite.Order.Domain.Orders.Billing;

/// <summary>
/// Request payload for signing an order receipt PDF via QuickSign.
/// </summary>
public sealed record QuickSignPdfRequest(
    byte[] PdfBytes,
    string FileName,
    string? CertificateId = null,
    string? Reason = null,
    string? Location = null,
    string? AppearanceJson = null);

/// <summary>
/// Result returned after QuickSign successfully signs a PDF document.
/// </summary>
public sealed record QuickSignPdfResult(
    string DocumentId,
    string DocumentCode,
    byte[] SignedPdfBytes,
    string FileName);

/// <summary>
/// Downloaded signed document payload returned by QuickSign.
/// </summary>
public sealed record QuickSignDownloadedFile(
    string DocumentId,
    string DocumentCode,
    string FileName,
    string ContentType,
    byte[] ContentBytes);

/// <summary>
/// Unified error response schema returned by QuickSign endpoints.
/// </summary>
public sealed class QuickSignErrorResponse
{
    public string? ErrorCode { get; set; }

    public int HttpStatus { get; set; }

    public string? TraceId { get; set; }
}
