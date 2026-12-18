import { OrderDto, OrderBillDto, DeliveryAddress } from '@/src/types/order.type';
import { apiClient } from './apiClient';

/**
 * Fetch all orders for the currently authenticated user
 * Calls Next.js proxy API GET /api/order
 */
export async function getMyOrders(): Promise<OrderDto[]> {
  try {
    const data = await apiClient.get<OrderDto[] | { items?: OrderDto[]; data?: OrderDto[] }>('/api/order');
    if (Array.isArray(data)) return data;
    if (data && typeof data === 'object') {
      if (Array.isArray((data as any).items)) return (data as any).items;
      if (Array.isArray((data as any).data)) return (data as any).data;
    }
    return [];
  } catch (error) {
    console.error('[getMyOrders] Failed to fetch orders:', error);
    return [];
  }
}

/**
 * Fetch a single order by ID
 * Calls Next.js proxy API GET /api/order/${id}
 */
export async function getOrderById(id: string): Promise<OrderDto | null> {
  if (!id) return null;
  try {
    return await apiClient.get<OrderDto>(`/api/order/${id}`);
  } catch (error) {
    console.error(`[getOrderById] Failed to fetch order ${id}:`, error);
    return null;
  }
}

/**
 * Update delivery address for an existing order before delivery
 * Calls Next.js proxy API PUT /api/order/${orderId}/address
 */
export async function updateOrderDeliveryAddress(
  orderId: string,
  deliveryAddress: DeliveryAddress
): Promise<{ success: boolean; data?: OrderDto; message?: string }> {
  if (!orderId) return { success: false, message: 'Thiếu mã đơn hàng' };

  try {
    const data = await apiClient.put<OrderDto>(`/api/order/${orderId}/address`, { deliveryAddress });
    return { success: true, data };
  } catch (error: any) {
    console.error(`[updateOrderDeliveryAddress] Failed for order ${orderId}:`, error);
    return {
      success: false,
      message: error?.message || 'Lỗi khi cập nhật địa chỉ giao hàng',
    };
  }
}

/**
 * Cancel an order before it is dispatched
 * Calls Next.js proxy API POST /api/order/${orderId}/cancel
 */
export async function cancelOrder(
  orderId: string
): Promise<{ success: boolean; message?: string }> {
  if (!orderId) return { success: false, message: 'Thiếu mã đơn hàng' };

  try {
    await apiClient.post(`/api/order/${orderId}/cancel`);
    return {
      success: true,
      message: 'Hủy đơn hàng thành công',
    };
  } catch (error: any) {
    console.error(`[cancelOrder] Failed for order ${orderId}:`, error);
    return {
      success: false,
      message: error?.message || 'Lỗi khi gửi yêu cầu hủy đơn',
    };
  }
}

/**
 * Request a refund for a delivered/completed order with reason
 * Calls Next.js proxy API POST /api/order/${orderId}/refund
 */
export async function refundOrder(
  orderId: string,
  reason: string
): Promise<{ success: boolean; message?: string }> {
  if (!orderId) return { success: false, message: 'Thiếu mã đơn hàng' };

  try {
    await apiClient.post(`/api/order/${orderId}/refund`, { reason });
    return {
      success: true,
      message: 'Gửi yêu cầu hoàn tiền thành công',
    };
  } catch (error: any) {
    console.error(`[refundOrder] Failed for order ${orderId}:`, error);
    return {
      success: false,
      message: error?.message || 'Lỗi khi gửi yêu cầu hoàn tiền',
    };
  }
}

/**
 * Issue (or retrieve idempotently) the QuickSign electronic bill for an order completed > 24h.
 */
export async function issueOrderBill(
  orderId: string
): Promise<{ success: boolean; data?: OrderBillDto; message?: string }> {
  if (!orderId) return { success: false, message: 'Thiếu mã đơn hàng' };

  try {
    const data = await apiClient.post<OrderBillDto>(`/api/order/${orderId}/bill`, {});
    return {
      success: true,
      data,
    };
  } catch (error: any) {
    console.error(`[issueOrderBill] Failed for order ${orderId}:`, error);
    return {
      success: false,
      message: error?.message || 'Không thể xuất hóa đơn điện tử',
    };
  }
}

/**
 * Download the signed PDF electronic bill via the Next.js binary proxy route.
 */
export async function downloadOrderBill(
  orderId: string,
  orderCode?: string
): Promise<{ success: boolean; message?: string }> {
  if (!orderId) return { success: false, message: 'Thiếu mã đơn hàng' };

  try {
    const response = await fetch(`/api/order/${orderId}/bill/download`, {
      method: 'GET',
      credentials: 'include',
    });

    if (!response.ok) {
      const errorData = await response.json().catch(() => null);
      return {
        success: false,
        message: errorData?.message || 'Không thể tải xuống hóa đơn điện tử',
      };
    }

    const blob = await response.blob();
    const disposition = response.headers.get('content-disposition') || '';
    const fileNameMatch = disposition.match(/filename\*?=(?:UTF-8''|")?([^";\n]+)"?/i);
    const fileName = fileNameMatch?.[1]
      ? decodeURIComponent(fileNameMatch[1].trim())
      : `QuickBite_Bill_${orderCode || orderId}.pdf`;

    const objectUrl = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = objectUrl;
    link.download = fileName;
    document.body.appendChild(link);
    link.click();
    link.remove();
    URL.revokeObjectURL(objectUrl);

    return { success: true };
  } catch (error: any) {
    console.error(`[downloadOrderBill] Failed for order ${orderId}:`, error);
    return {
      success: false,
      message: error?.message || 'Lỗi kết nối khi tải hóa đơn điện tử',
    };
  }
}

/**
 * Confirm receipt of a completed order by the customer, unlocking immediate electronic bill issuance.
 */
export async function confirmOrderReceipt(
  orderId: string
): Promise<{ success: boolean; data?: OrderDto; message?: string }> {
  if (!orderId) return { success: false, message: 'Thiếu mã đơn hàng' };

  try {
    const data = await apiClient.post<OrderDto>(`/api/order/${orderId}/confirm-receipt`, {});
    return {
      success: true,
      data,
    };
  } catch (error: any) {
    console.error(`[confirmOrderReceipt] Failed for order ${orderId}:`, error);
    return {
      success: false,
      message: error?.message || 'Không thể xác nhận đã nhận hàng',
    };
  }
}
