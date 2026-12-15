import { NextRequest, NextResponse } from 'next/server';
import { serverFetch, proxyResponse } from '@/src/lib/api/serverClient';

const GATEWAY_URL =
  process.env.NEXT_PUBLIC_API_GATEWAY_URL?.replace(/\/$/, '') ||
  'https://quick-bite-gw.onrender.com';

/**
 * Proxy GET /api/payment/my-transactions -> API Gateway /payments/my-transactions
 */
export async function GET(req: NextRequest) {
  try {
    const queryString = req.nextUrl.searchParams.toString();
    const targetUrl = queryString
      ? `${GATEWAY_URL}/payments/my-transactions?${queryString}`
      : `${GATEWAY_URL}/payments/my-transactions`;

    const response = await serverFetch.get(
      targetUrl,
      { requireAuth: true },
      req
    );

    return await proxyResponse(response);
  } catch (error) {
    console.error('[API /api/payment/my-transactions] Error:', error);
    return NextResponse.json(
      { message: 'Failed to load payment transaction history' },
      { status: 500 }
    );
  }
}
