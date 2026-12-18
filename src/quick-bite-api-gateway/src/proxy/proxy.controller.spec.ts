import { of } from 'rxjs';
import { ProxyController } from './proxy.controller';

describe('ProxyController (Electronic Bill Binary Proxy)', () => {
  let controller: ProxyController;
  let httpService: { request: jest.Mock };
  let configService: { getAsync: jest.Mock };
  let redisCacheService: { get: jest.Mock; set: jest.Mock; del: jest.Mock; delByPattern: jest.Mock };

  beforeEach(() => {
    httpService = {
      request: jest.fn(),
    };
    configService = {
      getAsync: jest.fn().mockResolvedValue('http://localhost:44386'),
    };
    redisCacheService = {
      get: jest.fn(),
      set: jest.fn(),
      del: jest.fn(),
      delByPattern: jest.fn(),
    };

    controller = new ProxyController(
      httpService as any,
      configService as any,
      redisCacheService as any,
    );
  });

  const createMockResponse = () => {
    const res: any = {
      statusCode: 200,
      headers: {},
      body: undefined,
      status: jest.fn().mockImplementation((code: number) => {
        res.statusCode = code;
        return res;
      }),
      set: jest.fn().mockImplementation((hdrs: Record<string, any>) => {
        res.headers = hdrs;
        return res;
      }),
      send: jest.fn().mockImplementation((payload: any) => {
        res.body = payload;
        return res;
      }),
      json: jest.fn().mockImplementation((payload: any) => {
        res.body = payload;
        return res;
      }),
    };
    return res;
  };

  it('should proxy /bill/download with arraybuffer responseType, 60s timeout, and preserve binary PDF bytes', async () => {
    const binaryPdfBytes = Buffer.from([0x25, 0x50, 0x44, 0x46, 0xff, 0x00, 0x80, 0xfe]);
    httpService.request.mockReturnValue(
      of({
        status: 200,
        headers: {
          'content-type': 'application/pdf',
          'content-disposition': 'attachment; filename="QuickBite_Bill_QB-001.pdf"',
          'x-document-code': 'DOC-2026-AB12CD34',
          'x-document-id': '3fa85f64-5717-4562-b3fc-2c963f66afa6',
          'transfer-encoding': 'chunked',
        },
        data: binaryPdfBytes.buffer.slice(
          binaryPdfBytes.byteOffset,
          binaryPdfBytes.byteOffset + binaryPdfBytes.byteLength,
        ),
      }),
    );

    const req: any = {
      method: 'GET',
      originalUrl: '/order/api/app/order/11111111-1111-1111-1111-111111111111/bill/download',
      headers: {
        authorization: 'Bearer test-token',
      },
      body: undefined,
    };
    const res = createMockResponse();

    await controller.proxyOrder(req, res);

    expect(httpService.request).toHaveBeenCalledTimes(1);
    expect(httpService.request).toHaveBeenCalledWith(
      expect.objectContaining({
        method: 'GET',
        url: 'http://localhost:44386/api/app/order/11111111-1111-1111-1111-111111111111/bill/download',
        responseType: 'arraybuffer',
        timeout: 60000,
      }),
    );

    expect(res.status).toHaveBeenCalledWith(200);
    expect(res.set).toHaveBeenCalledWith(
      expect.objectContaining({
        'content-type': 'application/pdf',
        'content-disposition': 'attachment; filename="QuickBite_Bill_QB-001.pdf"',
        'x-document-code': 'DOC-2026-AB12CD34',
        'x-document-id': '3fa85f64-5717-4562-b3fc-2c963f66afa6',
      }),
    );
    expect(res.headers['transfer-encoding']).toBeUndefined();
    expect(Buffer.isBuffer(res.body)).toBe(true);
    expect(Buffer.compare(res.body, binaryPdfBytes)).toBe(0);
  });

  it('should proxy POST /bill with 60s timeout and JSON response without arraybuffer', async () => {
    const jsonPayload = {
      success: true,
      data: {
        documentCode: 'DOC-2026-AB12CD34',
      },
    };
    httpService.request.mockReturnValue(
      of({
        status: 200,
        headers: {
          'content-type': 'application/json',
        },
        data: jsonPayload,
      }),
    );

    const req: any = {
      method: 'POST',
      originalUrl: '/order/api/app/order/11111111-1111-1111-1111-111111111111/bill',
      headers: {
        authorization: 'Bearer test-token',
      },
      body: {},
    };
    const res = createMockResponse();

    await controller.proxyOrder(req, res);

    const requestArg = httpService.request.mock.calls[0][0];
    expect(requestArg.timeout).toBe(60000);
    expect(requestArg.responseType).toBeUndefined();
    expect(res.status).toHaveBeenCalledWith(200);
    expect(res.body).toEqual(jsonPayload);
  });

  it('should forward downstream 400 JSON errors intact on /bill/download', async () => {
    const errorBuffer = Buffer.from(
      JSON.stringify({ success: false, statusCode: 400, message: 'Bill download expired' }),
      'utf8',
    );
    httpService.request.mockReturnValue(
      of({
        status: 400,
        headers: {
          'content-type': 'application/json',
        },
        data: errorBuffer,
      }),
    );

    const req: any = {
      method: 'GET',
      originalUrl: '/order/api/app/order/11111111-1111-1111-1111-111111111111/bill/download',
      headers: {},
      body: undefined,
    };
    const res = createMockResponse();

    await controller.proxyOrder(req, res);

    expect(res.status).toHaveBeenCalledWith(400);
    expect(Buffer.isBuffer(res.body)).toBe(true);
    expect(res.body.toString('utf8')).toContain('Bill download expired');
  });
});
