import { UnauthorizedException } from '@nestjs/common';

jest.mock('jwks-rsa', () => ({
  passportJwtSecret: jest.fn(() => jest.fn()),
}));

import { JwtStrategy } from './jwt.strategy';

describe('Catalog JwtStrategy', () => {
  const originalEnv = process.env;

  beforeEach(() => {
    process.env = { ...originalEnv };
    delete process.env.ALLOWED_CLIENT_IDS;
    process.env.IDENTITY_SERVICE_URL = 'https://identity.local';
  });

  afterAll(() => {
    process.env = originalEnv;
  });

  it('should allow tokens issued for QuickBite_Portal or quickbite_web', () => {
    const strategy = new JwtStrategy();
    expect(
      strategy.validate({ sub: 'u1', client_id: 'QuickBite_Portal' }),
    ).toBeTruthy();
    expect(
      strategy.validate({ sub: 'u2', azp: 'quickbite_web' }),
    ).toBeTruthy();
  });

  it('should reject tokens issued for foreign clients or missing client_id', () => {
    const strategy = new JwtStrategy();
    expect(() =>
      strategy.validate({ sub: 'u3', client_id: 'QuickTest' }),
    ).toThrow(UnauthorizedException);
    expect(() => strategy.validate({ sub: 'u4' })).toThrow(UnauthorizedException);
  });
});
