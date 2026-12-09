import {
  CanActivate,
  ExecutionContext,
  ForbiddenException,
  Injectable,
  Optional,
} from '@nestjs/common';
import { Reflector } from '@nestjs/core';
import { PERMISSIONS_KEY } from '../decorators/permissions.decorator';
import { RedisCacheService } from '../../cache/redis-cache.service';

interface CachedPermissionsEntry {
  perms: string[];
  expiresAt: number;
}

const PERMISSION_CACHE_TTL_SECONDS = 300;
const PERMISSION_CACHE_TTL_MS = PERMISSION_CACHE_TTL_SECONDS * 1000;

/**
 * Guard that verifies user permissions against required endpoint permissions,
 * supporting both inline JWT claims and Identity overage resolution.
 */
@Injectable()
export class PermissionGuard implements CanActivate {
  private readonly memoryCache = new Map<string, CachedPermissionsEntry>();
  private readonly inFlightFetches = new Map<string, Promise<string[]>>();

  constructor(
    private readonly reflector: Reflector,
    @Optional() private readonly redisCacheService?: RedisCacheService,
  ) {}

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
      throw new ForbiddenException(
        `Permission denied. Required: ${requiredPermissions.join(', ')}`,
      );
    }

    return true;
  }

  private async resolveUserPermissions(
    user: any,
    authHeader?: string,
  ): Promise<string[]> {
    const isOverage = user?.perm_overage === true || user?.perm_overage === 'true';
    if (!isOverage) {
      // Do not mix raw role claims into fine-grained permissions
      return this.parsePermissionsClaim(
        user.permissions ?? user.permission ?? [],
      );
    }

    const cacheKey = `auth:perms:${user.sub ?? 'anon'}:${user.pver ?? 'v0'}`;
    const cached = await this.getCachedPermissions(cacheKey);
    if (cached) {
      return cached;
    }

    if (!authHeader) {
      throw new ForbiddenException(
        'Missing authorization header for overage permission resolution',
      );
    }

    // Coalesce concurrent cache misses for the same user and permission version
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

  private async getCachedPermissions(cacheKey: string): Promise<string[] | null> {
    if (this.redisCacheService) {
      try {
        const redisCached = await this.redisCacheService.get<string[]>(cacheKey);
        if (Array.isArray(redisCached)) {
          return redisCached;
        }
      } catch {
        // Fallback to in-memory cache if Redis is unavailable
      }
    }

    const memEntry = this.memoryCache.get(cacheKey);
    if (memEntry && memEntry.expiresAt > Date.now()) {
      return memEntry.perms;
    }
    if (memEntry) {
      this.memoryCache.delete(cacheKey);
    }

    return null;
  }

  private async fetchAndCachePermissions(
    cacheKey: string,
    authHeader: string,
  ): Promise<string[]> {
    // Fail-closed: never fall back to untrusted token iss claim
    const rawIdentityUrl = process.env.IDENTITY_URL;
    if (!rawIdentityUrl) {
      throw new ForbiddenException(
        'IDENTITY_URL is not configured for overage permission resolution',
      );
    }

    const identityUrl = rawIdentityUrl.replace(/\/$/, '');

    const response = await fetch(`${identityUrl}/api/auth/my-permissions`, {
      headers: { Authorization: authHeader },
    });

    if (!response.ok) {
      throw new ForbiddenException(
        `Failed to resolve overage permissions (status ${response.status})`,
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

    if (this.redisCacheService) {
      try {
        await this.redisCacheService.set(
          cacheKey,
          permissions,
          PERMISSION_CACHE_TTL_SECONDS,
        );
      } catch {
        // Ignore Redis write failures; in-memory cache remains active
      }
    }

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
