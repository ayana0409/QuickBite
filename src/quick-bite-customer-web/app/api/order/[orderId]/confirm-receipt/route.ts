import { NextRequest, NextResponse } from 'next/server';
import { serverFetch, proxyResponse } from '@/src/lib/api/serverClient';

const GATEWAY_URL =
  process.env.NEXT_PUBLIC_API_GATEWAY_URL?.replace(/\/$/, '') ||
  'https://quick-bite-gw.onrender.com';

interface RouteParams {
  params: Promise<{ orderId: string }>;
}

/**
 * Confirms order receipt by the owning customer, locking refunds and unlocking bill issuance.
 */
export async function POST(req: NextRequest, { params }: RouteParams) {
  try {
    const { orderId } = await params;
    const response = await serverFetch.post(
      `${GATEWAY_URL}/order/order/${orderId}/confirm-receipt`,
      {},
      {
        requireAuth: true,
        headers: {
          'Accept-Language': 'vi',
        },
      },
      req
    );
    return proxyResponse(response);
  } catch (error: any) {
    console.error('❌ [POST /api/order/[orderId]/confirm-receipt] Error:', error);
    return NextResponse.json(
      { message: error?.message || 'Lỗi hệ thống khi xác nhận đã nhận hàng' },
      { status: 500 }
    );
  }
}
