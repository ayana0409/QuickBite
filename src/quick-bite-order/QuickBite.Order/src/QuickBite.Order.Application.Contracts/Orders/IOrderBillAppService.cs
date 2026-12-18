using System;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace QuickBite.Order.Orders;

/// <summary>
/// Application service for issuing and downloading QuickSign-signed electronic order bills.
/// </summary>
public interface IOrderBillAppService : IApplicationService
{
    Task<OrderBillDto> IssueBillAsync(Guid orderId, CancellationToken cancellationToken = default);

    Task<OrderBillDownloadResult> DownloadBillAsync(Guid orderId, CancellationToken cancellationToken = default);
}
