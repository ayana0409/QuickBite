using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QuickBite.Order.Orders;

namespace QuickBite.Order.Controllers;

/// <summary>
/// HTTP endpoints for issuing and downloading QuickSign-signed electronic bills for completed orders.
/// </summary>
[Authorize]
[ApiController]
[Route("api/app/order")]
public class OrderBillController : OrderController
{
    private readonly IOrderBillAppService _orderBillAppService;

    public OrderBillController(IOrderBillAppService orderBillAppService)
    {
        _orderBillAppService = orderBillAppService;
    }

    [HttpPost("{id:guid}/bill")]
    public async Task<ActionResult<OrderBillDto>> IssueBillAsync(Guid id, CancellationToken cancellationToken)
    {
        var result = await _orderBillAppService.IssueBillAsync(id, cancellationToken);
        return Ok(result);
    }

    [HttpGet("{id:guid}/bill/download")]
    public async Task<IActionResult> DownloadBillAsync(Guid id, CancellationToken cancellationToken)
    {
        var result = await _orderBillAppService.DownloadBillAsync(id, cancellationToken);

        Response.Headers["X-Document-Code"] = result.DocumentCode;
        Response.Headers["X-Document-Id"] = result.DocumentId;
        Response.Headers["Cache-Control"] = "private, no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";

        return File(result.ContentBytes, result.ContentType, result.FileName);
    }
}
