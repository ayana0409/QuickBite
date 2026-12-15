import { Injectable, UnauthorizedException } from '@nestjs/common';
import { PassportStrategy } from '@nestjs/passport';
import { ExtractJwt, Strategy } from 'passport-jwt';
import { passportJwtSecret } from 'jwks-rsa';

const DEFAULT_ALLOWED_CLIENT_IDS = 'QuickBite_Portal,quickbite_web,quickbite_swagger';

/**
 * Passport strategy to extract and validate JWT tokens via JWKS endpoint,
 * enforcing RS256, valid issuer, and QuickBite client allowlist.
 */
@Injectable()
export class JwtStrategy extends PassportStrategy(Strategy, 'jwt') {
  private readonly allowedClientIds: Set<string>;

  constructor() {
    const identityUrl = (
      process.env.IDENTITY_URL || 'http://localhost:44391'
    ).replace(/\/$/, '');
    const jwksUri = process.env.JWKS_URI || `${identityUrl}/.well-known/jwks`;
    const jwtIssuerRaw = process.env.JWT_ISSUER;
    const baseIssuers = jwtIssuerRaw
      ? jwtIssuerRaw
          .split(',')
          .map((u) => u.trim().replace(/\/$/, ''))
          .filter(Boolean)
      : [
          identityUrl,
          identityUrl.startsWith('http://')
            ? identityUrl.replace(/^http:\/\//, 'https://')
            : identityUrl.replace(/^https:\/\//, 'http://'),
        ];
    const validIssuers = Array.from(
      new Set(baseIssuers.flatMap((u) => [u, `${u}/`])),
    );

    super({
      jwtFromRequest: ExtractJwt.fromAuthHeaderAsBearerToken(),
      ignoreExpiration: false,
      algorithms: ['RS256'],
      issuer: validIssuers,
      secretOrKeyProvider: passportJwtSecret({
        cache: true,
        rateLimit: true,
        jwksRequestsPerMinute: 5,
        jwksUri,
      }),
    });

    this.allowedClientIds = new Set(
      (process.env.ALLOWED_CLIENT_IDS || DEFAULT_ALLOWED_CLIENT_IDS)
        .split(',')
        .map((id) => id.trim().toLowerCase())
        .filter(Boolean),
    );
  }

  /**
   * Validate decoded JWT payload, enforce allowed client_id/azp, and attach to request
   */
  validate(payload: any) {
    const clientId = String(payload?.azp ?? payload?.client_id ?? '')
      .trim()
      .toLowerCase();

    if (!clientId || !this.allowedClientIds.has(clientId)) {
      throw new UnauthorizedException('Token client_id is not allowed');
    }

    return payload;
  }
}
