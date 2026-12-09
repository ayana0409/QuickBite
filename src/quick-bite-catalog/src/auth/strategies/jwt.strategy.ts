import { Injectable, Optional, UnauthorizedException } from '@nestjs/common';
import { PassportStrategy } from '@nestjs/passport';
import { ConfigService } from '@nestjs/config';
import { ExtractJwt, Strategy } from 'passport-jwt';
import { passportJwtSecret } from 'jwks-rsa';

const DEFAULT_ALLOWED_CLIENT_IDS = 'QuickBite_Portal,quickbite_web,quickbite_swagger';

/**
 * Passport strategy for Catalog Service enforcing RS256 JWKS signature verification,
 * valid issuer, and QuickBite client allowlist.
 */
@Injectable()
export class JwtStrategy extends PassportStrategy(Strategy, 'jwt') {
  private readonly allowedClientIds: Set<string>;

  constructor(@Optional() private readonly configService?: ConfigService) {
    const identityUrl = (
      configService?.get<string>('IDENTITY_SERVICE_URL') ||
      configService?.get<string>('IDENTITY_URL') ||
      process.env.IDENTITY_SERVICE_URL ||
      process.env.IDENTITY_URL ||
      'http://localhost:44391'
    ).replace(/\/$/, '');

    const jwksUri =
      configService?.get<string>('JWKS_URI') ||
      process.env.JWKS_URI ||
      `${identityUrl}/.well-known/jwks`;

    const jwtIssuerRaw =
      configService?.get<string>('JWT_ISSUER') ||
      process.env.JWT_ISSUER ||
      identityUrl;
    const validIssuers = Array.from(
      new Set(
        jwtIssuerRaw
          .split(',')
          .map((u) => u.trim().replace(/\/$/, ''))
          .filter(Boolean)
          .flatMap((u) => [u, `${u}/`]),
      ),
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

    const allowedRaw =
      configService?.get<string>('ALLOWED_CLIENT_IDS') ||
      process.env.ALLOWED_CLIENT_IDS ||
      DEFAULT_ALLOWED_CLIENT_IDS;

    this.allowedClientIds = new Set(
      allowedRaw
        .split(',')
        .map((id) => id.trim().toLowerCase())
        .filter(Boolean),
    );
  }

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
