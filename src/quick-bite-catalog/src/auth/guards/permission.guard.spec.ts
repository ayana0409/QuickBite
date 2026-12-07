import { ExecutionContext, ForbiddenException } from '@nestjs/common';
import { Reflector } from '@nestjs/core';
import { PermissionGuard } from './permission.guard';

describe('Catalog PermissionGuard', () => {
  let guard: PermissionGuard;
  let reflector: Reflector;
  const originalFetch = global.fetch;

  beforeEach(() => {
    reflector = new Reflector();
    guard = new PermissionGuard(reflector);
    delete process.env.BYPASS_AUTH;
    delete process.env.IDENTITY_SERVICE_URL;
    delete process.env.IDENTITY_URL;
  });

  afterEach(() => {
    global.fetch = originalFetch;
    jest.restoreAllMocks();
  });

  const createMockContext = (
    user: any,
    headers: Record<string, string> = {},
  ): ExecutionContext =>
    ({
      getHandler: jest.fn(),
      getClass: jest.fn(),
      switchToHttp: () => ({
        getRequest: () => ({ user, headers }),
      }),
    }) as any;

  it('should parse serialized JSON string permissions from JWT', async () => {
    jest
      .spyOn(reflector, 'getAllAndOverride')
      .mockReturnValue(['Catalog.Restaurants.Create']);

    const context = createMockContext({
      permissions: JSON.stringify(['Catalog.Restaurants.Create']),
    });

    await expect(guard.canActivate(context)).resolves.toBe(true);
  });

  it('should fetch Catalog permissions when perm_overage is true and cache the result', async () => {
    process.env.IDENTITY_SERVICE_URL = 'https://identity.local';
    jest
      .spyOn(reflector, 'getAllAndOverride')
      .mockReturnValue(['Catalog.FoodItems.Update']);

    const fetchMock = jest.fn().mockResolvedValue({
      ok: true,
      json: async () => ({
        permissions: ['Catalog.FoodItems.View', 'Catalog.FoodItems.Update'],
      }),
    });
    global.fetch = fetchMock as any;

    const context = createMockContext(
      { sub: 'user-cat-1', perm_overage: true, pver: 'abc12345' },
      { authorization: 'Bearer catalog-jwt' },
    );

    await expect(guard.canActivate(context)).resolves.toBe(true);
    await expect(guard.canActivate(context)).resolves.toBe(true);
    expect(fetchMock).toHaveBeenCalledTimes(1);
    expect(fetchMock).toHaveBeenCalledWith(
      'https://identity.local/api/auth/my-permissions?group=Catalog',
      { headers: { Authorization: 'Bearer catalog-jwt' } },
    );
  });

  it('should throw ForbiddenException when overage permissions do not match', async () => {
    process.env.IDENTITY_SERVICE_URL = 'https://identity.local';
    jest
      .spyOn(reflector, 'getAllAndOverride')
      .mockReturnValue(['Catalog.Restaurants.Delete']);

    global.fetch = jest.fn().mockResolvedValue({
      ok: true,
      json: async () => ({ permissions: ['Catalog.Restaurants.View'] }),
    }) as any;

    const context = createMockContext(
      { sub: 'user-cat-2', perm_overage: true, pver: 'abc12345' },
      { authorization: 'Bearer catalog-jwt' },
    );

    await expect(guard.canActivate(context)).rejects.toThrow(ForbiddenException);
  });

  it('should fail-closed with ForbiddenException when Identity URL env is missing even if token has iss', async () => {
    delete process.env.IDENTITY_SERVICE_URL;
    delete process.env.IDENTITY_URL;
    jest
      .spyOn(reflector, 'getAllAndOverride')
      .mockReturnValue(['Catalog.Restaurants.View']);

    const fetchMock = jest.fn();
    global.fetch = fetchMock as any;

    const context = createMockContext(
      { sub: 'user-ssrf', perm_overage: true, pver: 'v1', iss: 'https://evil.example' },
      { authorization: 'Bearer catalog-jwt' },
    );

    await expect(guard.canActivate(context)).rejects.toThrow(ForbiddenException);
    expect(fetchMock).not.toHaveBeenCalled();
  });
});
