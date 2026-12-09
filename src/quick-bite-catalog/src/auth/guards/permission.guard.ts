import {
  CanActivate,
  ExecutionContext,
  ForbiddenException,
  Injectable,
} from '@nestjs/common';
import { Reflector } from '@nestjs/core';
import { PERMISSIONS_KEY } from '../decorators/permissions.decorator';

interface CachedPermissionsEntry {
  perms: string[];
  expiresAt: number;
}

const PERMISSION_CACHE_TTL_MS = 5 * 60 * 1000;

/**
 * Guard that verifies Catalog permissions against inline JWT claims
 * or resolves them via Identity overage endpoint with local caching.
 */
@Injectable()
export class PermissionGuard implements CanActivate {
  private readonly memoryCache = new Map<string, CachedPermissionsEntry>();
  private readonly inFlightFetches = new Map<string, Promise<string[]>>();

  constructor(private readonly reflector: Reflector) {}

  async canActivate(context: ExecutionContext): Promise<boolean> {
    if (process.env.BYPASS_AUTH === 'true') {
      return true;
    }

    const requiredPermissions = this.reflector.getAllAndOverride<string[]>(
      PERMISSIONS_KEY,
      [context.getHandler(), context.getClass()],
    );

    // Endpoint does not require permission
    if (!requiredPermissions || requiredPermissions.length === 0) {
      return true;
    }

    const request = context.switchToHttp().getRequest();
    const user = request.user;

    if (!user) {
      throw new ForbiddenException('Access Denied');
    }

    const authHeader: string | undefined =
      request.headers?.authorization ?? request.headers?.Authorization;

    const userPermissions = await this.resolveUserPermissions(user, authHeader);

    const hasPermission = requiredPermissions.every((required) =>
      userPermissions.some(
        (userPerm) =>
          userPerm === required ||
          userPerm.toLowerCase() === required.toLowerCase(),
      ),
    );

    if (!hasPermission) {
      throw new ForbiddenException('Permission denied');
    }

    return true;
  }

  private async resolveUserPermissions(
    user: any,
    authHeader?: string,
  ): Promise<string[]> {
    const isOverage = user?.perm_overage === true || user?.perm_overage === 'true';
    if (!isOverage) {
      return this.parsePermissionsClaim(user.permissions ?? []);
    }

    const cacheKey = `catalog:perms:${user.sub ?? 'anon'}:${user.pver ?? 'v0'}`;
    const cached = this.memoryCache.get(cacheKey);
    if (cached && cached.expiresAt > Date.now()) {
      return cached.perms;
    }
    if (cached) {
      this.memoryCache.delete(cacheKey);
    }

    if (!authHeader) {
      throw new ForbiddenException(
        'Missing authorization header for overage permission resolution',
      );
    }

    const existingFlight = this.inFlightFetches.get(cacheKey);
    if (existingFlight) {
      return existingFlight;
    }

    const fetchPromise = this.fetchAndCachePermissions(
      cacheKey,
      authHeader,
    ).finally(() => this.inFlightFetches.delete(cacheKey));

    this.inFlightFetches.set(cacheKey, fetchPromise);
    return fetchPromise;
  }

  private async fetchAndCachePermissions(
    cacheKey: string,
    authHeader: string,
  ): Promise<string[]> {
    // Fail-closed: never fall back to untrusted token iss claim
    const rawIdentityUrl =
      process.env.IDENTITY_SERVICE_URL || process.env.IDENTITY_URL;
    if (!rawIdentityUrl) {
      throw new ForbiddenException(
        'Identity service URL is not configured for overage permission resolution',
      );
    }

    const identityUrl = rawIdentityUrl.replace(/\/$/, '');

    const response = await fetch(
      `${identityUrl}/api/auth/my-permissions?group=Catalog`,
      {
        headers: { Authorization: authHeader },
      },
    );

    if (!response.ok) {
      throw new ForbiddenException(
        `Failed to resolve Catalog overage permissions (status ${response.status})`,
      );
    }

    const payload = (await response.json()) as { permissions?: string[] };
    const permissions = Array.isArray(payload?.permissions)
      ? payload.permissions
      : [];

    this.memoryCache.set(cacheKey, {
      perms: permissions,
      expiresAt: Date.now() + PERMISSION_CACHE_TTL_MS,
    });

    return permissions;
  }

  private parsePermissionsClaim(rawPermissions: unknown): string[] {
    if (Array.isArray(rawPermissions)) {
      return rawPermissions.map(String);
    }

    if (typeof rawPermissions === 'string') {
      try {
        const parsed = JSON.parse(rawPermissions);
        if (Array.isArray(parsed)) {
          return parsed.map(String);
        }
        return [rawPermissions];
      } catch {
        return rawPermissions.split(/[,\s]+/).filter(Boolean);
      }
    }

    return [];
  }
}
