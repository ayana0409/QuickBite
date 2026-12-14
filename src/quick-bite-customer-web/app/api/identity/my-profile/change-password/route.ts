import { NextRequest, NextResponse } from 'next/server';
import { serverFetch, proxyResponse } from '@/src/lib/api/serverClient';

// Match NextAuth's token issuer (OIDC_ISSUER) first so Bearer tokens are always validated by the same Identity instance.
function getIdentityUrl(): string {
  const url = (process.env.OIDC_ISSUER || process.env.NEXT_PUBLIC_IDENTITY_URL || '').replace(/\/$/, '');
  if (!url) {
    throw new Error('Identity Service URL is not configured (OIDC_ISSUER or NEXT_PUBLIC_IDENTITY_URL).');
  }
  return url;
}

/**
 * POST /api/identity/my-profile/change-password
 * Proxies password change to Identity Service.
 */
export async function POST(req: NextRequest) {
  try {
    const body = await req.json();
    const response = await serverFetch.post(
      `${getIdentityUrl()}/api/app/my-profile/change-password`,
      body,
      { requireAuth: true },
      req
    );
    return proxyResponse(response);
  } catch (error: any) {
    console.error('❌ [POST /api/identity/my-profile/change-password] Error:', error);
    return NextResponse.json(
      { message: error?.message || 'Lỗi hệ thống khi kết nối đến Identity Service' },
      { status: 500 }
    );
  }
}
