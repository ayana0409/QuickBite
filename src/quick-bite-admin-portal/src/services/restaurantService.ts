import axiosClient from './axiosClient';
import { unwrapData, unwrapArray } from '../utils/apiHelper';

export interface RestaurantAddress {
  line1: string;
  ward: string;
  district?: string;
  city: string;
  geo: {
    type: 'Point';
    coordinates: [number, number];
  };
}

export interface CreateRestaurantDto {
  ownerId: string;
  name: string;
  slug: string;
  address: RestaurantAddress;
}

export interface Restaurant {
  id: string;
  ownerId: string;
  slug: string;
  name: string;
  address: RestaurantAddress;
  status: string;
  rating?: {
    avg: number;
    count: number;
  };
  createdAt?: string;
  updatedAt?: string;
}



export const restaurantService = {
  // Fetch all restaurants for Admin (loads up to 100 per page across pages)
  async getRestaurants(): Promise<any[]> {
    try {
      const firstRes: any = await axiosClient.get('/catalog/restaurants', {
        params: { page: 1, limit: 100 },
      });
      const firstList = unwrapArray(firstRes);
      const totalPages: number =
        firstRes?.data?.meta?.totalPages ??
        firstRes?.meta?.totalPages ??
        1;

      let allItems = [...firstList];
      if (totalPages > 1) {
        const remainingPages = Array.from({ length: totalPages - 1 }, (_, i) => i + 2);
        const pageResponses = await Promise.all(
          remainingPages.map((page) =>
            axiosClient.get('/catalog/restaurants', {
              params: { page, limit: 100 },
            }),
          ),
        );
        pageResponses.forEach((res: any) => {
          allItems = allItems.concat(unwrapArray(res));
        });
      }

      return allItems.map((item: any) => ({
        ...item,
        rawAddress: typeof item.address === 'object' && item.address !== null ? item.address : undefined,
        address: typeof item.address === 'object' && item.address !== null
          ? [item.address.line1, item.address.ward, item.address.district, item.address.city]
              .filter(Boolean)
              .join(', ')
          : item.address || '',
        isActive: item.status ? item.status !== 'closed' : true,
        createdAt: item.createdAt || new Date().toISOString(),
      }));
    } catch {
      return [];
    }
  },

  // Lấy nhà hàng theo ownerId (Merchant)
  async getRestaurantByOwner(ownerId: string): Promise<Restaurant | null> {
    if (!ownerId || ownerId === 'undefined') {
      return null;
    }
    try {
      const res: any = await axiosClient.get(`/catalog/restaurants/owner/${ownerId}`);
      const data = unwrapData<Restaurant>(res);
      if (data && data.id) {
        return data;
      }
      return null;
    } catch (err: any) {
      // If 404 or error, try query param fallback /catalog/restaurants?ownerId=...
      try {
        const fallbackRes: any = await axiosClient.get(`/catalog/restaurants?ownerId=${ownerId}`);
        const fallbackList = unwrapArray<Restaurant>(fallbackRes);
        if (fallbackList.length > 0) {
          return fallbackList[0];
        }
        const fallbackData = unwrapData<Restaurant>(fallbackRes);
        if (fallbackData && fallbackData.id) {
          return fallbackData;
        }
      } catch {}
      // 404 means no restaurant exists for this owner yet -> return null
      return null;
    }
  },

  // Tạo nhà hàng mới (Merchant Setup / Admin)
  async createRestaurant(dto: any): Promise<any> {
    console.log('--- POST /catalog/restaurants PAYLOAD ---', JSON.stringify(dto, null, 2));
    try {
      const res: any = await axiosClient.post('/catalog/restaurants', dto);
      const created = res?.data || res;
      return {
        ...created,
        address: typeof created.address === 'object'
          ? [created.address.line1, created.address.ward, created.address.city].filter(Boolean).join(', ')
          : created.address || dto.address || '',
        isActive: true,
        createdAt: created.createdAt || new Date().toISOString(),
      };
    } catch (err: any) {
      console.error('--- POST /catalog/restaurants ERROR ---', err.response?.data);
      throw err;
    }
  },

  // Create a restaurant via Admin BFF (enforces active Merchant role and 1-merchant-1-restaurant rule)
  async createAdminRestaurant(dto: any): Promise<any> {
    const res: any = await axiosClient.post('/admin/restaurants', dto);
    const created = res?.data || res;
    return {
      ...created,
      rawAddress: typeof created.address === 'object' ? created.address : dto.address,
      address: typeof created.address === 'object'
        ? [created.address.line1, created.address.ward, created.address.district, created.address.city]
            .filter(Boolean)
            .join(', ')
        : created.address || '',
      isActive: created.status ? created.status !== 'closed' : true,
      createdAt: created.createdAt || new Date().toISOString(),
    };
  },

  // Update a restaurant via Admin BFF (validates new owner when ownerId is changed)
  async updateAdminRestaurant(id: string, values: any): Promise<any> {
    const res: any = await axiosClient.patch(`/admin/restaurants/${id}`, values);
    return res?.data || res;
  },

  // Cập nhật thông tin nhà hàng (Admin / Merchant)
  async updateRestaurant(id: string, values: any): Promise<any> {
    const res: any = await axiosClient.patch(`/catalog/restaurants/${id}`, values);
    return res?.data || res;
  },

  // Lấy thông tin nhà hàng của Merchant đang đăng nhập (GET /catalog/restaurants/me)
  async getMerchantProfile(): Promise<Restaurant | null> {
    try {
      const res: any = await axiosClient.get('/catalog/restaurants/me');
      const data = unwrapData<Restaurant>(res);
      if (data && data.id) {
        return data;
      }
      return null;
    } catch {
      return null;
    }
  },

  // Cập nhật thông tin nhà hàng của Merchant đang đăng nhập (PUT /catalog/restaurants/me)
  async updateMerchantProfile(dto: Partial<CreateRestaurantDto> & { status?: string }): Promise<Restaurant> {
    const res: any = await axiosClient.put('/catalog/restaurants/me', dto);
    const data = unwrapData<Restaurant>(res) || res;
    return data;
  },

  // Toggle restaurant operating status between open and closed
  async toggleStatus(id: string, nextIsActive?: boolean): Promise<any> {
    const nextStatus = nextIsActive === undefined ? 'closed' : nextIsActive ? 'open' : 'closed';
    const res: any = await axiosClient.patch(`/admin/restaurants/${id}`, { status: nextStatus });
    return res?.data || res;
  },
};
