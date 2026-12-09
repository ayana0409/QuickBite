import { ExecutionContext, ForbiddenException } from '@nestjs/common';
import { Reflector } from '@nestjs/core';
import { PermissionGuard } from './permission.guard';

describe('PermissionGuard', () => {
  let guard: PermissionGuard;
  let reflector: Reflector;
  const originalFetch = global.fetch;

  beforeEach(() => {
    reflector = new Reflector();
    guard = new PermissionGuard(reflector);
    delete process.env.BYPASS_AUTH;
    delete process.env.IDENTITY_URL;
  });

  afterEach(() => {
    global.fetch = originalFetch;
    jest.restoreAllMocks();
  });

  const createMockContext = (
    userPermissions?: string[],
    user?: any,
    headers: Record<string, string> = {},
  ): ExecutionContext => {
    const mockRequest = {
      user: user !== undefined ? user : { permissions: userPermissions },
      headers,
    };
    return {
      getHandler: jest.fn(),
      getClass: jest.fn(),
      switchToHttp: () => ({
        getRequest: () => mockRequest,
      }),
    } as any;
  };

  it('should allow access if BYPASS_AUTH is true', async () => {
    process.env.BYPASS_AUTH = 'true';
    const context = createMockContext();
    await expect(guard.canActivate(context)).resolves.toBe(true);
  });

  it('should allow access if endpoint requires no permissions', async () => {
    jest.spyOn(reflector, 'getAllAndOverride').mockReturnValue(undefined);
    const context = createMockContext(['Gateway.Config.View']);
    await expect(guard.canActivate(context)).resolves.toBe(true);
  });

  it('should throw ForbiddenException if user is missing', async () => {
    jest.spyOn(reflector, 'getAllAndOverride').mockReturnValue(['Gateway.Config.View']);
    const context = createMockContext(undefined, null);
    await expect(guard.canActivate(context)).rejects.toThrow(ForbiddenException);
  });

  it('should throw ForbiddenException if user does not have required permissions', async () => {
    jest.spyOn(reflector, 'getAllAndOverride').mockReturnValue(['Gateway.Config.Update']);
    const context = createMockContext(['Gateway.Config.View']);
    await expect(guard.canActivate(context)).rejects.toThrow(ForbiddenException);
  });

  it('should allow access if user has all required permissions', async () => {
    jest.spyOn(reflector, 'getAllAndOverride').mockReturnValue(['Gateway.Config.View']);
    const context = createMockContext(['Gateway.Config.View', 'Gateway.Config.Update']);
    await expect(guard.canActivate(context)).resolves.toBe(true);
  });

  it('should fetch permissions from Identity when perm_overage is true and allow access', async () => {
    process.env.IDENTITY_URL = 'https://identity.local';
    jest.spyOn(reflector, 'getAllAndOverride').mockReturnValue(['Gateway.Config.Update']);

    const fetchMock = jest.fn().mockResolvedValue({
      ok: true,
      json: async () => ({ permissions: ['Gateway.Config.View', 'Gateway.Config.Update'] }),
    });
    global.fetch = fetchMock as any;

    const context = createMockContext(
      undefined,
      { sub: 'user-1', perm_overage: true, pver: 'abcd1234' },
      { authorization: 'Bearer test-jwt' },
    );

    await expect(guard.canActivate(context)).resolves.toBe(true);
    expect(fetchMock).toHaveBeenCalledTimes(1);
    expect(fetchMock).toHaveBeenCalledWith('https://identity.local/api/auth/my-permissions', {
      headers: { Authorization: 'Bearer test-jwt' },
    });
  });

  it('should reuse cached overage permissions for the same sub and pver', async () => {
    process.env.IDENTITY_URL = 'https://identity.local';
    jest.spyOn(reflector, 'getAllAndOverride').mockReturnValue(['Gateway.Config.View']);

    const fetchMock = jest.fn().mockResolvedValue({
      ok: true,
      json: async () => ({ permissions: ['Gateway.Config.View'] }),
    });
    global.fetch = fetchMock as any;

    const context = createMockContext(
      undefined,
      { sub: 'user-cache', perm_overage: true, pver: 'v1' },
      { authorization: 'Bearer test-jwt' },
    );

    await expect(guard.canActivate(context)).resolves.toBe(true);
    await expect(guard.canActivate(context)).resolves.toBe(true);
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it('should throw ForbiddenException when overage permissions do not include required permission', async () => {
    process.env.IDENTITY_URL = 'https://identity.local';
    jest.spyOn(reflector, 'getAllAndOverride').mockReturnValue(['Gateway.Config.Update']);

    global.fetch = jest.fn().mockResolvedValue({
      ok: true,
      json: async () => ({ permissions: ['Gateway.Config.View'] }),
    }) as any;

    const context = createMockContext(
      undefined,
      { sub: 'user-denied', perm_overage: true, pver: 'v1' },
      { authorization: 'Bearer test-jwt' },
    );

    await expect(guard.canActivate(context)).rejects.toThrow(ForbiddenException);
  });

  it('should fail-closed with ForbiddenException when IDENTITY_URL is missing even if token has iss', async () => {
    delete process.env.IDENTITY_URL;
    jest.spyOn(reflector, 'getAllAndOverride').mockReturnValue(['Gateway.Config.View']);

    const fetchMock = jest.fn();
    global.fetch = fetchMock as any;

    const context = createMockContext(
      undefined,
      { sub: 'user-ssrf', perm_overage: true, pver: 'v1', iss: 'https://evil.example' },
      { authorization: 'Bearer test-jwt' },
    );

    await expect(guard.canActivate(context)).rejects.toThrow(ForbiddenException);
    expect(fetchMock).not.toHaveBeenCalled();
  });
});
