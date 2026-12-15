import { NextRequest, NextResponse } from 'next/server';
import { serverFetch, proxyResponse } from '@/src/lib/api/serverClient';

const GATEWAY_URL =
  process.env.NEXT_PUBLIC_API_GATEWAY_URL?.replace(/\/$/, '') ||
  'https://quick-bite-gw.onrender.com';

/**
 * Proxy GET /api/payment/my-transactions/[transactionId] -> API Gateway /payments/my-transactions/[transactionId]
 */
export async function GET(
  req: NextRequest,
  { params }: { params: Promise<{ transactionId: string }> }
) {
  try {
    const { transactionId } = await params;

    const response = await serverFetch.get(
      `${GATEWAY_URL}/payments/my-transactions/${encodeURIComponent(transactionId)}`,
      { requireAuth: true },
      req
    );

    return await proxyResponse(response);
  } catch (error) {
    console.error('[API /api/payment/my-transactions/[transactionId]] Error:', error);
    return NextResponse.json(
      { message: 'Failed to load payment transaction detail' },
      { status: 500 }
    );
  }
}
