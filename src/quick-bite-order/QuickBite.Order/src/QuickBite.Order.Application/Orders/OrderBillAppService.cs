using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using QuickBite.Order.Domain.Orders.Billing;
using QuickBite.Order.Domain.Orders.Options;
using QuickBite.Order.Domain.Orders.Repositories;
using QuickBite.Order.Permissions;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Authorization;
using Volo.Abp.Data;
using Volo.Abp.Users;
using OrderEntity = QuickBite.Order.Domain.Orders.AggregateRoots.Order;

namespace QuickBite.Order.Orders;

/// <summary>
/// Handles on-demand, idempotent QuickSign electronic bill issuance and retention-bounded PDF download.
/// </summary>
[RemoteService(false)]
[Authorize]
public class OrderBillAppService : ApplicationService, IOrderBillAppService
{
    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> OrderIssueLocks = new();

    private static readonly HashSet<string> AdminRoleNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "admin",
        "administrator",
        "superadmin",
        "system_admin",
        "quickbite-admin",
        "sub-admin",
        "subadmin",
        "sub_admin",
        "quickbite-sub-admin",
        "manager",
        "quickbite-manager"
    };

    private static readonly HashSet<string> MerchantRoleNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "merchant",
        "seller",
        "restaurant",
        "quickbite-merchant"
    };

    private readonly IOrderRepository _orderRepository;
    private readonly IOrderBillPdfGenerator _pdfGenerator;
    private readonly IQuickSignClient _quickSignClient;
    private readonly OrderBillingOptions _billingOptions;
    private readonly ICurrentUser _currentUser;
    private readonly IAuthorizationService _authorizationService;

    public OrderBillAppService(
        IOrderRepository orderRepository,
        IOrderBillPdfGenerator pdfGenerator,
        IQuickSignClient quickSignClient,
        IOptions<OrderBillingOptions> billingOptions,
        ICurrentUser currentUser,
        IAuthorizationService authorizationService)
    {
        _orderRepository = orderRepository;
        _pdfGenerator = pdfGenerator;
        _quickSignClient = quickSignClient;
        _billingOptions = billingOptions?.Value ?? new OrderBillingOptions();
        _currentUser = currentUser;
        _authorizationService = authorizationService;
    }

    public async Task<OrderBillDto> IssueBillAsync(Guid orderId, CancellationToken cancellationToken = default)
    {
        var orderLock = OrderIssueLocks.GetOrAdd(orderId, _ => new SemaphoreSlim(1, 1));
        await orderLock.WaitAsync(cancellationToken);

        try
        {
            var order = await _orderRepository.GetAsync(orderId, includeDetails: true, cancellationToken: cancellationToken);
            await EnsureCanAccessOrderBillAsync(order);

            var utcNow = DateTime.UtcNow;

            // Idempotent return if the electronic bill has already been issued
            if (!string.IsNullOrWhiteSpace(order.QuickSignDocumentCode))
            {
                return MapToOrderBillDto(order, utcNow);
            }

            if (!order.CanIssueBill(utcNow, _billingOptions.RefundWindow))
            {
                var ex = new BusinessException(
                    code: OrderDomainErrorCodes.BillNotEligibleYet,
                    message: "Electronic bill can only be issued after the order has been completed beyond the refund window.")
                    .WithData("OrderId", order.Id);

                if (order.GetBillEligibleAt(_billingOptions.RefundWindow) is DateTime eligibleAt)
                {
                    ex.WithData("BillEligibleAt", eligibleAt);
                }

                throw ex;
            }

            var unsignedPdf = _pdfGenerator.GeneratePdf(order);
            var fileName = $"QuickBite_Bill_{ResolveOrderCode(order)}.pdf";

            var signResult = await _quickSignClient.SignPdfAsync(
                new QuickSignPdfRequest(unsignedPdf, fileName),
                cancellationToken);

            var issuedAt = DateTime.UtcNow;
            var retentionMonths = Math.Max(1, _billingOptions.BillDownloadRetentionMonths);
            var expiresAt = issuedAt.AddMonths(retentionMonths);

            order.MarkBillIssued(signResult.DocumentId, signResult.DocumentCode, issuedAt, expiresAt);

            try
            {
                await _orderRepository.UpdateAsync(order, autoSave: true, cancellationToken: cancellationToken);
            }
            catch (AbpDbConcurrencyException)
            {
                // Reload in case another instance persisted the bill concurrently
                var reloadedOrder = await _orderRepository.GetAsync(orderId, includeDetails: true, cancellationToken: cancellationToken);
                if (!string.IsNullOrWhiteSpace(reloadedOrder.QuickSignDocumentCode))
                {
                    return MapToOrderBillDto(reloadedOrder, DateTime.UtcNow);
                }

                throw;
            }

            return MapToOrderBillDto(order, DateTime.UtcNow);
        }
        finally
        {
            orderLock.Release();
        }
    }

    public async Task<OrderBillDownloadResult> DownloadBillAsync(Guid orderId, CancellationToken cancellationToken = default)
    {
        var order = await _orderRepository.GetAsync(orderId, includeDetails: true, cancellationToken: cancellationToken);
        await EnsureCanAccessOrderBillAsync(order);

        if (string.IsNullOrWhiteSpace(order.QuickSignDocumentId) &&
            string.IsNullOrWhiteSpace(order.QuickSignDocumentCode))
        {
            throw new BusinessException(
                code: OrderDomainErrorCodes.BillNotIssued,
                message: "Electronic bill has not been issued for this order.");
        }

        var utcNow = DateTime.UtcNow;
        if (!order.CanDownloadBill(utcNow))
        {
            var ex = new BusinessException(
                code: OrderDomainErrorCodes.BillDownloadExpired,
                message: "The download window for this electronic bill has expired.");

            if (order.BillDownloadExpiresAt.HasValue)
            {
                ex.WithData("BillDownloadExpiresAt", order.BillDownloadExpiresAt.Value);
            }

            if (!string.IsNullOrWhiteSpace(order.QuickSignDocumentCode))
            {
                ex.WithData("QuickSignDocumentCode", order.QuickSignDocumentCode);
            }

            throw ex;
        }

        var downloaded = !string.IsNullOrWhiteSpace(order.QuickSignDocumentId)
            ? await _quickSignClient.DownloadDocumentByIdAsync(order.QuickSignDocumentId, cancellationToken)
            : await _quickSignClient.DownloadDocumentByCodeAsync(order.QuickSignDocumentCode!, cancellationToken);

        var fileName = $"QuickBite_Bill_{ResolveOrderCode(order)}.pdf";
        var resolvedCode = string.IsNullOrWhiteSpace(downloaded.DocumentCode)
            ? (order.QuickSignDocumentCode ?? string.Empty)
            : downloaded.DocumentCode;
        var resolvedId = string.IsNullOrWhiteSpace(downloaded.DocumentId)
            ? (order.QuickSignDocumentId ?? string.Empty)
            : downloaded.DocumentId;

        return new OrderBillDownloadResult(
            downloaded.ContentBytes,
            string.IsNullOrWhiteSpace(downloaded.ContentType) ? "application/pdf" : downloaded.ContentType,
            fileName,
            resolvedId,
            resolvedCode);
    }

    private async Task EnsureCanAccessOrderBillAsync(OrderEntity order)
    {
        if (_currentUser.Id.HasValue && _currentUser.Id.Value == order.CustomerId)
        {
            return;
        }

        if (await _authorizationService.IsGrantedAsync(OrderPermissions.Orders.AdminView) ||
            await _authorizationService.IsGrantedAsync(OrderPermissions.Orders.Update))
        {
            return;
        }

        var roles = _currentUser.Roles;
        if (roles != null && roles.Any(r => AdminRoleNames.Contains(r) || MerchantRoleNames.Contains(r)))
        {
            return;
        }

        throw new AbpAuthorizationException("You do not have permission to access this order's electronic bill.");
    }

    private static OrderBillDto MapToOrderBillDto(OrderEntity order, DateTime utcNow)
    {
        return new OrderBillDto
        {
            OrderId = order.Id,
            OrderCode = ResolveOrderCode(order),
            DocumentId = order.QuickSignDocumentId ?? string.Empty,
            DocumentCode = order.QuickSignDocumentCode ?? string.Empty,
            IssuedAt = order.BillIssuedAt ?? utcNow,
            DownloadExpiresAt = order.BillDownloadExpiresAt ?? utcNow,
            IsDownloadable = order.CanDownloadBill(utcNow)
        };
    }

    private static string ResolveOrderCode(OrderEntity order)
    {
        return string.IsNullOrWhiteSpace(order.OrderCode)
            ? order.Id.ToString("N")[..8].ToUpperInvariant()
            : order.OrderCode;
    }
}
