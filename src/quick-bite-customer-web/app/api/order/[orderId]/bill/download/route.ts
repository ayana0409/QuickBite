import { NextRequest, NextResponse } from 'next/server';
import { serverFetch, proxyResponse } from '@/src/lib/api/serverClient';

const GATEWAY_URL =
  process.env.NEXT_PUBLIC_API_GATEWAY_URL?.replace(/\/$/, '') ||
  'https://quick-bite-gw.onrender.com';

interface RouteParams {
  params: Promise<{ orderId: string }>;
}

/**
 * Streams the signed PDF electronic bill from QuickBite API Gateway without altering binary bytes.
 */
export async function GET(req: NextRequest, { params }: RouteParams) {
  try {
    const { orderId } = await params;
    const response = await serverFetch.get(
      `${GATEWAY_URL}/order/order/${orderId}/bill/download`,
      {
        requireAuth: true,
        headers: {
          Accept: 'application/pdf',
          'Accept-Language': 'vi',
        },
        signal: AbortSignal.timeout(60000),
      },
      req
    );

    if (!response.ok) {
      return proxyResponse(response);
    }

    const pdfBuffer = await response.arrayBuffer();
    const headers = new Headers();
    headers.set('Content-Type', response.headers.get('content-type') || 'application/pdf');

    const disposition = response.headers.get('content-disposition');
    headers.set(
      'Content-Disposition',
      disposition || `attachment; filename="QuickBite_Bill_${orderId}.pdf"`
    );

    const docCode = response.headers.get('x-document-code');
    if (docCode) headers.set('X-Document-Code', docCode);

    const docId = response.headers.get('x-document-id');
    if (docId) headers.set('X-Document-Id', docId);

    headers.set('Cache-Control', 'private, no-store');
    headers.set('X-Content-Type-Options', 'nosniff');

    return new NextResponse(pdfBuffer, {
      status: 200,
      headers,
    });
  } catch (error: any) {
    console.error('❌ [GET /api/order/[orderId]/bill/download] Error:', error);
    return NextResponse.json(
      { message: error?.message || 'Lỗi hệ thống khi tải hóa đơn điện tử' },
      { status: 500 }
    );
  }
}
