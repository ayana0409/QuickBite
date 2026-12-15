import {
  PaymentDto,
  PaymentTransactionDto,
  TransactionHistoryQuery,
  TransactionHistoryResponse,
} from '@/src/types/order.type';
import { apiClient } from './apiClient';

const GATEWAY_URL =
  process.env.NEXT_PUBLIC_API_GATEWAY_URL?.replace(/\/$/, '') ||
  'https://quick-bite-gw.onrender.com';

/**
 * Fetch payment session information by Order ID
 * Calls API Gateway GET /payments/order/[orderId]
 */
export async function getPaymentByOrderId(orderId: string): Promise<PaymentDto | null> {
  if (!orderId) return null;

  try {
    const res = await fetch(`/api/payment/order/${encodeURIComponent(orderId)}`, {
      cache: 'no-store',
    });

    if (res.status === 404) {
      // Orders rejected before payment creation do not have a payment record yet
      return null;
    }

    if (!res.ok) {
      console.warn(`[getPaymentByOrderId] Unexpected status ${res.status} for order ${orderId}`);
      return null;
    }

    const json = await res.json();
    return (json?.data ?? json?.result ?? json) as PaymentDto;
  } catch (error) {
    console.warn(`[getPaymentByOrderId] Failed to fetch payment for order ${orderId}:`, error);
    return null;
  }
}

/**
 * Simulate processing a mock payment (Success or Failure)
 * Calls Next.js proxy API POST /api/payment/[paymentId]/mock-process
 */
export async function processMockPayment(
  paymentId: string,
  success: boolean,
  failureReason?: string
): Promise<{ success: boolean; data?: PaymentDto; message?: string }> {
  if (!paymentId) {
    return { success: false, message: 'Thiếu mã thanh toán (paymentId)' };
  }

  try {
    const url = `/api/payment/${paymentId}/mock-process`;
    const paymentData = await apiClient.post<PaymentDto>(url, {
      success,
      failureReason: failureReason || (success ? null : 'Khách hàng hủy thanh toán trong Sandbox'),
    });

    return {
      success: true,
      data: paymentData,
    };
  } catch (error: any) {
    console.error(`[processMockPayment] Failed to process payment ${paymentId}:`, error);
    return {
      success: false,
      message: error?.message || 'Lỗi kết nối cổng thanh toán giả lập',
    };
  }
}

/**
 * Fetch paginated payment transaction history for the current authenticated user.
 */
export async function getMyPaymentTransactions(
  query: TransactionHistoryQuery = {}
): Promise<TransactionHistoryResponse> {
  const params = new URLSearchParams();
  if (query.page) params.set('page', String(query.page));
  if (query.limit) params.set('limit', String(query.limit));
  if (query.type) params.set('type', query.type);
  if (query.method) params.set('method', query.method);
  if (query.status) params.set('status', query.status);
  if (query.search && query.search.trim()) params.set('search', query.search.trim());

  const queryString = params.toString();
  const url = queryString
    ? `/api/payment/my-transactions?${queryString}`
    : '/api/payment/my-transactions';

  return await apiClient.get<TransactionHistoryResponse>(url);
}

/**
 * Fetch a single payment transaction detail owned by the current authenticated user.
 */
export async function getMyPaymentTransactionDetail(
  transactionId: string
): Promise<PaymentTransactionDto> {
  if (!transactionId) {
    throw new Error('Transaction ID is required');
  }

  return await apiClient.get<PaymentTransactionDto>(
    `/api/payment/my-transactions/${encodeURIComponent(transactionId)}`
  );
}
