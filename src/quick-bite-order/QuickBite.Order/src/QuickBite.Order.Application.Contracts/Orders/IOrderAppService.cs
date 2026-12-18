using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace QuickBite.Order.Orders;

public interface IOrderAppService : IApplicationService
{
    Task<OrderDto> CreateAsync(CreateOrderDto input);

    Task<OrderDto> GetAsync(Guid id);
    
    Task<OrderDto> UpdateAsync(Guid id, UpdateOrderDto input);

    Task<OrderDto> UpdateAddressAsync(Guid id, UpdateDeliveryAddressDto input);

    Task<List<OrderDto>> GetMyOrdersAsync(Guid? customerId = null);

    Task<PagedResultDto<OrderDto>> GetListByRestaurantAsync(GetOrdersByRestaurantInput input);

    Task<PagedResultDto<OrderDto>> GetAdminListAsync(GetAdminOrdersInput input);

    Task SubmitAsync(Guid id);

    Task<OrderDto> UpdateStatusAsync(Guid id, UpdateOrderStatusDto input);

    Task CancelAsync(Guid id);

    Task ForceCancelAsync(Guid id, ForceCancelOrderDto input);

    Task RefundAsync(Guid id, RefundOrderDto? input = null);

    Task<OrderDto> ConfirmReceiptAsync(Guid id);

    Task<RestaurantOrderStatisticsDto> GetStatisticsAsync(GetOrderStatisticsInput input);

    Task<AdminOrderStatisticsDto> GetAdminStatisticsAsync();
}