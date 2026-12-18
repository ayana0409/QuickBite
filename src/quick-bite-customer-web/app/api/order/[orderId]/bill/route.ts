import { NextRequest, NextResponse } from 'next/server';
import { serverFetch, proxyResponse } from '@/src/lib/api/serverClient';

const GATEWAY_URL =
  process.env.NEXT_PUBLIC_API_GATEWAY_URL?.replace(/\/$/, '') ||
  'https://quick-bite-gw.onrender.com';

interface RouteParams {
  params: Promise<{ orderId: string }>;
}

/**
 * Issues (or retrieves idempotently) a QuickSign-signed electronic bill for a completed order.
 */
export async function POST(req: NextRequest, { params }: RouteParams) {
  try {
    const { orderId } = await params;
    const response = await serverFetch.post(
      `${GATEWAY_URL}/order/order/${orderId}/bill`,
      {},
      {
        requireAuth: true,
        headers: {
          'Accept-Language': 'vi',
        },
        signal: AbortSignal.timeout(60000),
      },
      req
    );
    return proxyResponse(response);
  } catch (error: any) {
    console.error('❌ [POST /api/order/[orderId]/bill] Error:', error);
    return NextResponse.json(
      { message: error?.message || 'Lỗi hệ thống khi xuất hóa đơn điện tử' },
      { status: 500 }
    );
  }
}
