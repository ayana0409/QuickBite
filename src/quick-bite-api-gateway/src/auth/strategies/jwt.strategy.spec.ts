import { UnauthorizedException } from '@nestjs/common';

jest.mock('jwks-rsa', () => ({
  passportJwtSecret: jest.fn(() => jest.fn()),
}));

import { JwtStrategy } from './jwt.strategy';

describe('ApiGateway JwtStrategy', () => {
  const originalEnv = process.env;

  beforeEach(() => {
    process.env = { ...originalEnv };
    delete process.env.ALLOWED_CLIENT_IDS;
    process.env.IDENTITY_URL = 'https://identity.local';
  });

  afterAll(() => {
    process.env = originalEnv;
  });

  it('should allow tokens issued for QuickBite_Portal', () => {
    const strategy = new JwtStrategy();
    const payload = { sub: 'user-1', client_id: 'QuickBite_Portal', role: 'admin' };
    expect(strategy.validate(payload)).toEqual(payload);
  });

  it('should allow tokens issued for quickbite_web via azp claim', () => {
    const strategy = new JwtStrategy();
    const payload = { sub: 'user-2', azp: 'quickbite_web', role: 'customer' };
    expect(strategy.validate(payload)).toEqual(payload);
  });

  it('should reject tokens issued for foreign clients like QuickTest or MiAcLocal', () => {
    const strategy = new JwtStrategy();
    expect(() =>
      strategy.validate({ sub: 'user-3', client_id: 'QuickTest', role: 'admin' }),
    ).toThrow(UnauthorizedException);
    expect(() =>
      strategy.validate({ sub: 'user-4', client_id: 'MiAcLocal', role: 'admin' }),
    ).toThrow(UnauthorizedException);
  });

  it('should reject tokens missing both client_id and azp', () => {
    const strategy = new JwtStrategy();
    expect(() => strategy.validate({ sub: 'user-5', role: 'admin' })).toThrow(
      UnauthorizedException,
    );
  });

  it('should respect custom ALLOWED_CLIENT_IDS env var', () => {
    process.env.ALLOWED_CLIENT_IDS = 'Custom_App';
    const strategy = new JwtStrategy();
    expect(strategy.validate({ sub: 'user-6', client_id: 'Custom_App' })).toBeTruthy();
    expect(() =>
      strategy.validate({ sub: 'user-7', client_id: 'QuickBite_Portal' }),
    ).toThrow(UnauthorizedException);
  });
});
