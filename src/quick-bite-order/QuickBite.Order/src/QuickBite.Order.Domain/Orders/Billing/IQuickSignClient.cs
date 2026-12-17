using System.Threading;
using System.Threading.Tasks;

namespace QuickBite.Order.Domain.Orders.Billing;

/// <summary>
/// Client abstraction for signing and downloading electronic bill documents via QuickSign.
/// </summary>
public interface IQuickSignClient
{
    Task<QuickSignPdfResult> SignPdfAsync(
        QuickSignPdfRequest request,
        CancellationToken cancellationToken = default);

    Task<QuickSignDownloadedFile> DownloadDocumentByIdAsync(
        string documentId,
        CancellationToken cancellationToken = default);

    Task<QuickSignDownloadedFile> DownloadDocumentByCodeAsync(
        string documentCode,
        CancellationToken cancellationToken = default);
}
