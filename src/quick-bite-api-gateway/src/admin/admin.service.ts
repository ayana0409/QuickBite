import {
  Injectable,
  ForbiddenException,
  BadRequestException,
  ConflictException,
  HttpException,
  Logger,
} from '@nestjs/common';
import { HttpService } from '@nestjs/axios';
import { firstValueFrom } from 'rxjs';
import { DynamicConfigService } from '../config/dynamic-config.service';
import { RedisCacheService } from '../cache/redis-cache.service';
import {
  ADMIN_PORTAL_ROLES,
  USER_MANAGEMENT_ROLES,
  ADMIN_ROLES,
} from '../common/constants/roles';

export interface AdminOverviewStatsDto {
  totalActiveRestaurants: number;
  todayOrders: number;
  totalSystemRevenue: number;
  cachedAt?: string;
}

export interface AdminChartsDto {
  revenueChart: Array<{
    date: string;
    dayName: string;
    revenue: number;
    ordersCount: number;
  }>;
  orderStatusChart: Array<{
    status: string;
    name: string;
    count: number;
    percentage: number;
    color: string;
  }>;
  cachedAt?: string;
}

@Injectable()
export class AdminService {
  private readonly logger = new Logger(AdminService.name);

  // Redis Cache Keys & Default Long TTL (24 hours - only refreshed when requested)
  private readonly CACHE_KEY_OVERVIEW = 'admin:stats:overview';
  private readonly CACHE_KEY_CHARTS = 'admin:stats:charts';
  private readonly CACHE_TTL_SECONDS = 86400; // 24 hours

  constructor(
    private readonly httpService: HttpService,
    private readonly configService: DynamicConfigService,
    private readonly redisCacheService: RedisCacheService,
  ) {}

  /**
   * Helper to extract normalized lower-case roles and permissions from JWT user
   */
  private extractUserRoles(user: any): string[] {
    const rawRoles =
      user?.role ||
      user?.roles ||
      user?.['http://schemas.microsoft.com/ws/2008/06/identity/claims/role'] ||
      user?.['role'] ||
      user?.permissions ||
      user?.permission ||
      [];

    let rolesList: string[] = [];
    if (Array.isArray(rawRoles)) {
      rolesList = rawRoles.map((r) => String(r).toLowerCase().trim());
    } else if (typeof rawRoles === 'string') {
      try {
        const parsed = JSON.parse(rawRoles);
        rolesList = Array.isArray(parsed)
          ? parsed.map((r) => String(r).toLowerCase().trim())
          : [rawRoles.toLowerCase().trim()];
      } catch {
        rolesList = rawRoles.split(/[,\s]+/).map((r) => r.toLowerCase().trim());
      }
    }
    return rolesList;
  }

  /**
   * Validates if the authenticated user has access to Admin Portal (admin, sub-admin, manager)
   */
  validateAdminPortalAccess(user: any): void {
    if (process.env.BYPASS_AUTH === 'true') {
      return;
    }

    if (!user) {
      throw new ForbiddenException('Access denied: Authentication payload is missing.');
    }

    const rolesList = this.extractUserRoles(user);
    const hasAccess = rolesList.some((r) => (ADMIN_PORTAL_ROLES as readonly string[]).includes(r));

    if (!hasAccess) {
      this.logger.warn(`⚠️ [ADMIN PORTAL GUARD] Access denied for user: ${JSON.stringify(user?.sub || user?.id)}. Roles: ${rolesList.join(', ')}`);
      throw new ForbiddenException('Access denied: Admin Portal role (admin, sub-admin, manager) is required.');
    }
  }

  /**
   * Validates if the user has access to User Management (admin, sub-admin ONLY; blocks manager)
   */
  validateUserManagementAccess(user: any): void {
    if (process.env.BYPASS_AUTH === 'true') {
      return;
    }

    if (!user) {
      throw new ForbiddenException('Access denied: Authentication payload is missing.');
    }

    const rolesList = this.extractUserRoles(user);
    const hasAccess = rolesList.some((r) => (USER_MANAGEMENT_ROLES as readonly string[]).includes(r));

    if (!hasAccess) {
      this.logger.warn(`⚠️ [USER MANAGEMENT GUARD] Access denied for manager user: ${JSON.stringify(user?.sub || user?.id)}. Roles: ${rolesList.join(', ')}`);
      throw new ForbiddenException('Access denied: User management is restricted to Admin and Sub-Admin roles.');
    }
  }

  /**
   * Validates if the authenticated user has the Admin/Administrator role (Admin ONLY)
   */
  validateAdminRole(user: any): void {
    if (process.env.BYPASS_AUTH === 'true') {
      return;
    }

    if (!user) {
      throw new ForbiddenException('Access denied: Authentication payload is missing.');
    }

    const rolesList = this.extractUserRoles(user);
    const isAdmin = rolesList.some((r) => (ADMIN_ROLES as readonly string[]).includes(r));

    if (!isAdmin) {
      this.logger.warn(`⚠️ [ADMIN GUARD] Access denied for user: ${JSON.stringify(user?.sub || user?.id)}. Roles: ${rolesList.join(', ')}`);
      throw new ForbiddenException('Access denied: Full Administrator role is required.');
    }
  }

  /**
   * Aggregates overview statistics from Catalog Service & Order Service with Redis Cache.
   * Only calls downstream microservices if cache is empty or forceRefresh is true.
   */
  async getOverviewStats(authHeader?: string, forceRefresh = false): Promise<{
    success: boolean;
    data: AdminOverviewStatsDto;
    message: string;
    statusCode: number;
    cached: boolean;
  }> {
    // 1. Check Redis Cache
    if (!forceRefresh) {
      const cached = await this.redisCacheService.get<AdminOverviewStatsDto>(this.CACHE_KEY_OVERVIEW);
      if (cached) {
        this.logger.log('⚡ [CACHE HIT] Serving Admin Overview stats from Redis Cache');
        return {
          success: true,
          statusCode: 200,
          message: 'Admin overview statistics retrieved from cache',
          data: cached,
          cached: true,
        };
      }
    }

    this.logger.log('🔄 [CACHE MISS / REFRESH] Fetching fresh overview stats from Catalog and Order services...');

    const [catalogStats, orderStats] = await Promise.allSettled([
      this.fetchActiveRestaurantsCount(authHeader),
      this.fetchOrderStatistics(authHeader),
    ]);

    let totalActiveRestaurants = 0;
    if (catalogStats.status === 'fulfilled') {
      totalActiveRestaurants = catalogStats.value;
    }

    let todayOrders = 0;
    let totalSystemRevenue = 0;

    if (orderStats.status === 'fulfilled' && orderStats.value) {
      todayOrders = orderStats.value.todayOrders ?? orderStats.value.totalOrders ?? 0;
      totalSystemRevenue = orderStats.value.totalRevenue ?? orderStats.value.revenueToday ?? 0;
      if (totalActiveRestaurants === 0 && orderStats.value.activeRestaurantsCount > 0) {
        totalActiveRestaurants = orderStats.value.activeRestaurantsCount;
      }
    }

    const overviewData: AdminOverviewStatsDto = {
      totalActiveRestaurants,
      todayOrders,
      totalSystemRevenue,
      cachedAt: new Date().toISOString(),
    };

    // Store in Redis Cache
    await this.redisCacheService.set(
      this.CACHE_KEY_OVERVIEW,
      overviewData,
      this.CACHE_TTL_SECONDS,
    );
    this.logger.log(`💾 [CACHE STORED] Saved Admin Overview stats to Redis (TTL: ${this.CACHE_TTL_SECONDS}s)`);

    return {
      success: true,
      statusCode: 200,
      message: 'Admin overview statistics computed and cached successfully',
      data: overviewData,
      cached: false,
    };
  }

  /**
   * Aggregates 30-day revenue chart and order status breakdown with Redis Cache.
   * Only calls downstream microservices if cache is empty or forceRefresh is true.
   */
  async getChartsData(authHeader?: string, forceRefresh = false): Promise<{
    success: boolean;
    data: AdminChartsDto;
    message: string;
    statusCode: number;
    cached: boolean;
  }> {
    // 1. Check Redis Cache
    if (!forceRefresh) {
      const cached = await this.redisCacheService.get<AdminChartsDto>(this.CACHE_KEY_CHARTS);
      if (cached) {
        this.logger.log('⚡ [CACHE HIT] Serving Admin Charts data from Redis Cache');
        return {
          success: true,
          statusCode: 200,
          message: 'Admin charts statistics retrieved from cache',
          data: cached,
          cached: true,
        };
      }
    }

    this.logger.log('🔄 [CACHE MISS / REFRESH] Fetching fresh charts data from Order service...');

    let orderStats: any = null;
    try {
      orderStats = await this.fetchOrderStatistics(authHeader);
    } catch (error: any) {
      this.logger.error(`❌ [ADMIN CHARTS] Failed to fetch order statistics: ${error.message}`);
    }

    const revenueChart = orderStats?.revenue30Days?.length > 0
      ? orderStats.revenue30Days
      : [];

    const orderStatusChart = orderStats?.orderStatusBreakdown?.length > 0
      ? orderStats.orderStatusBreakdown
      : [];

    const chartsData: AdminChartsDto = {
      revenueChart,
      orderStatusChart,
      cachedAt: new Date().toISOString(),
    };

    // Store in Redis Cache
    await this.redisCacheService.set(
      this.CACHE_KEY_CHARTS,
      chartsData,
      this.CACHE_TTL_SECONDS,
    );
    this.logger.log(`💾 [CACHE STORED] Saved Admin Charts data to Redis (TTL: ${this.CACHE_TTL_SECONDS}s)`);

    return {
      success: true,
      statusCode: 200,
      message: 'Admin charts statistics computed and cached successfully',
      data: chartsData,
      cached: false,
    };
  }

  /**
   * Resets and immediately refreshes both Overview and Charts cache in Gateway Redis.
   */
  async resetAndRefreshStatsCache(authHeader?: string): Promise<{
    success: boolean;
    statusCode: number;
    message: string;
    data: {
      overview: AdminOverviewStatsDto;
      charts: AdminChartsDto;
    };
  }> {
    this.logger.log('🗑️ [CACHE RESET] Explicit reset requested for Admin Analytics cache');

    // Invalidate both cache keys in Redis
    await Promise.all([
      this.redisCacheService.del(this.CACHE_KEY_OVERVIEW),
      this.redisCacheService.del(this.CACHE_KEY_CHARTS),
    ]);

    // Force compute fresh data and re-populate cache
    const [overviewRes, chartsRes] = await Promise.all([
      this.getOverviewStats(authHeader, true),
      this.getChartsData(authHeader, true),
    ]);

    return {
      success: true,
      statusCode: 200,
      message: 'Admin analytics cache has been invalidated and refreshed with fresh data',
      data: {
        overview: overviewRes.data,
        charts: chartsRes.data,
      },
    };
  }

  /**
   * Helper to fetch active restaurant count from Catalog Service
   */
  private async fetchActiveRestaurantsCount(authHeader?: string): Promise<number> {
    try {
      const catalogBaseUrl = await this.configService.getAsync('CATALOG_URL', 'http://localhost:3000');
      const cleanUrl = catalogBaseUrl.replace(/\/$/, '');
      const endpoint = `${cleanUrl}/restaurants?limit=1`;

      const res = await firstValueFrom(
        this.httpService.get(endpoint, {
          headers: authHeader ? { Authorization: authHeader } : undefined,
          validateStatus: () => true,
          timeout: 8000,
        }),
      );

      if (res.status >= 200 && res.status < 300) {
        const body = res.data;
        const total = body?.data?.meta?.total ?? body?.meta?.total ?? body?.total ?? (Array.isArray(body?.data) ? body.data.length : 0);
        return typeof total === 'number' ? total : 0;
      }
    } catch (err: any) {
      this.logger.warn(`⚠️ [ADMIN STATS] Could not fetch catalog restaurant count: ${err.message}`);
    }
    return 0;
  }

  /**
   * Helper to fetch admin statistics from Order Service (.NET ABP)
   */
  private async fetchOrderStatistics(authHeader?: string): Promise<any> {
    const orderBaseUrl = await this.configService.getAsync('ORDER_URL', 'https://localhost:44386');
    const cleanOrderUrl = orderBaseUrl.replace(/\/$/, '');

    // Automatically ensure /api prefix when calling downstream Order Service root
    const baseApi = cleanOrderUrl.endsWith('/api/app') || cleanOrderUrl.endsWith('/api')
      ? cleanOrderUrl
      : `${cleanOrderUrl}/api`;
    const endpointPath = baseApi.endsWith('/order')
      ? '/admin-statistics'
      : '/order/admin-statistics';
    const orderTargetUrl = `${baseApi}${endpointPath}`;

    this.logger.log(`🔀 [ADMIN STATS] Calling Order Service at ${orderTargetUrl}`);

    const res = await firstValueFrom(
      this.httpService.get(orderTargetUrl, {
        headers: authHeader ? { Authorization: authHeader } : undefined,
        validateStatus: () => true,
        timeout: 12000,
      }),
    );

    if (res.status >= 200 && res.status < 300) {
      const data = res.data?.data ?? res.data;
      return data;
    }

    // Fallback: If admin-statistics is not available, try standard statistics endpoint
    this.logger.warn(`⚠️ [ADMIN STATS] Order admin-statistics returned HTTP ${res.status}, attempting fallback...`);
    const fallbackPath = cleanOrderUrl.endsWith('/order') ? '/statistics' : '/order/statistics';
    const fallbackUrl = `${cleanOrderUrl}${fallbackPath}`;

    const fallbackRes = await firstValueFrom(
      this.httpService.get(fallbackUrl, {
        headers: authHeader ? { Authorization: authHeader } : undefined,
        validateStatus: () => true,
        timeout: 8000,
      }),
    );

    if (fallbackRes.status >= 200 && fallbackRes.status < 300) {
      const fbData = fallbackRes.data?.data ?? fallbackRes.data;
      return {
        totalOrders: fbData?.kpiSummary?.ordersToday ?? 0,
        todayOrders: fbData?.kpiSummary?.ordersToday ?? 0,
        totalRevenue: fbData?.kpiSummary?.revenueToday ?? 0,
        revenueToday: fbData?.kpiSummary?.revenueToday ?? 0,
        activeRestaurantsCount: 1,
        revenue30Days: fbData?.revenueData ?? [],
        orderStatusBreakdown: fbData?.cancelReasonData ?? [],
      };
    }

    return null;
  }

  /**
   * Generates dynamic report charts data
   */
  async getReportsCharts(
    params: {
      startDate?: string;
      endDate?: string;
      status?: string;
      merchantId?: string;
      restaurantId?: string;
    },
    authHeader?: string,
  ): Promise<{
    success: boolean;
    statusCode: number;
    message: string;
    data: {
      charts: Array<{
        date: string;
        dayName: string;
        revenue: number;
        ordersCount: number;
        ordersCompleted: number;
        ordersCancelled: number;
      }>;
      summary: {
        totalRevenue: number;
        totalOrders: number;
        completedOrders: number;
        cancelledOrders: number;
      };
    };
  }> {
    let rawOrderStats: any = null;
    try {
      rawOrderStats = await this.fetchOrderStatistics(authHeader);
    } catch (error: any) {
      this.logger.error(`❌ [ADMIN REPORTS CHARTS] Failed to fetch order stats: ${error.message}`);
    }

    const rawRevenueList: any[] = rawOrderStats?.revenue30Days || rawOrderStats?.revenueData || [];

    // Helper to parse dates in format dd/MM, dd/MM/yyyy or YYYY-MM-DD
    const parseItemDate = (dateStr: string): Date | null => {
      if (!dateStr) return null;
      if (/^\d{1,2}\/\d{1,2}$/.test(dateStr)) {
        const [d, m] = dateStr.split('/').map(Number);
        const year = new Date().getFullYear();
        return new Date(year, m - 1, d);
      }
      if (/^\d{1,2}\/\d{1,2}\/\d{4}$/.test(dateStr)) {
        const [d, m, y] = dateStr.split('/').map(Number);
        return new Date(y, m - 1, d);
      }
      const parsed = new Date(dateStr);
      return isNaN(parsed.getTime()) ? null : parsed;
    };

    const startDateObj = params.startDate ? new Date(params.startDate) : null;
    const endDateObj = params.endDate ? new Date(params.endDate) : null;
    if (startDateObj) startDateObj.setHours(0, 0, 0, 0);
    if (endDateObj) endDateObj.setHours(23, 59, 59, 999);

    let filtered = rawRevenueList.filter((item: any) => {
      const itemDateObj = parseItemDate(item.date);
      if (!itemDateObj) return true;
      if (startDateObj && itemDateObj < startDateObj) return false;
      if (endDateObj && itemDateObj > endDateObj) return false;
      return true;
    });

    // If filtered list is empty, fallback to raw list or generate date buckets
    if (filtered.length === 0 && rawRevenueList.length > 0) {
      filtered = rawRevenueList;
    } else if (filtered.length === 0 && startDateObj && endDateObj) {
      const start = startDateObj;
      const end = endDateObj;
      const daysDiff = Math.min(60, Math.max(1, Math.round((end.getTime() - start.getTime()) / (1000 * 3600 * 24))));

      for (let i = 0; i <= daysDiff; i++) {
        const curDate = new Date(start.getTime() + i * 24 * 3600 * 1000);
        if (curDate > end) break;
        const dayStr = String(curDate.getDate()).padStart(2, '0');
        const monthStr = String(curDate.getMonth() + 1).padStart(2, '0');
        const dateStr = `${dayStr}/${monthStr}`;
        const dayNames = ['CN', 'T2', 'T3', 'T4', 'T5', 'T6', 'T7'];
        filtered.push({
          date: dateStr,
          dayName: dayNames[curDate.getDay()],
          revenue: 0,
          ordersCount: 0,
          ordersCompleted: 0,
          ordersCancelled: 0,
        });
      }
    }

    // Map each data point with completed and cancelled counts
    const charts = filtered.map((item: any) => {
      const ordersCount = Number(item.ordersCount) || 0;
      let revenue = Number(item.revenue) || 0;
      let completed = 0;
      let cancelled = 0;

      if (params.status) {
        const normStatus = params.status.toLowerCase();
        if (normStatus === 'completed') {
          completed = ordersCount;
          cancelled = 0;
        } else if (normStatus === 'cancelled' || normStatus === 'refunded') {
          completed = 0;
          cancelled = ordersCount;
          revenue = 0;
        } else {
          completed = ordersCount;
          cancelled = 0;
        }
      } else {
        if (typeof item.ordersCompleted === 'number' && typeof item.ordersCancelled === 'number') {
          completed = item.ordersCompleted;
          cancelled = item.ordersCancelled;
        } else {
          // Estimated ratio from statistics: 85% completed, 15% cancelled
          completed = Math.round(ordersCount * 0.85);
          cancelled = Math.max(0, ordersCount - completed);
        }
      }

      return {
        date: item.date || '',
        dayName: item.dayName || '',
        revenue,
        ordersCount,
        ordersCompleted: completed,
        ordersCancelled: cancelled,
      };
    });

    const summary = charts.reduce(
      (acc, cur) => {
        acc.totalRevenue += cur.revenue;
        acc.totalOrders += cur.ordersCount;
        acc.completedOrders += cur.ordersCompleted;
        acc.cancelledOrders += cur.ordersCancelled;
        return acc;
      },
      { totalRevenue: 0, totalOrders: 0, completedOrders: 0, cancelledOrders: 0 },
    );

    return {
      success: true,
      statusCode: 200,
      message: 'Advanced report charts data computed successfully',
      data: {
        charts,
        summary,
      },
    };
  }

  /**
   * Fetches paginated detailed records for advanced reports
   */
  async getReportsDetails(
    params: {
      startDate?: string;
      endDate?: string;
      status?: string;
      merchantId?: string;
      restaurantId?: string;
      page?: number;
      limit?: number;
    },
    authHeader?: string,
  ): Promise<{
    success: boolean;
    statusCode: number;
    message: string;
    data: any[];
    totalCount: number;
    totalPages: number;
    page: number;
    limit: number;
  }> {
    const page = Math.max(1, Number(params.page) || 1);
    const limit = Math.max(1, Math.min(100, Number(params.limit) || 20));
    const skipCount = (page - 1) * limit;

    const orderBaseUrl = await this.configService.getAsync('ORDER_URL', 'https://localhost:44386');
    const cleanOrderUrl = orderBaseUrl.replace(/\/$/, '');

    // Automatically ensure /api prefix when calling downstream Order Service root
    const baseApi = cleanOrderUrl.endsWith('/api/app') || cleanOrderUrl.endsWith('/api')
      ? cleanOrderUrl
      : `${cleanOrderUrl}/api`;
    const endpointPath = baseApi.endsWith('/order') ? '/admin-list' : '/order/admin-list';
    const targetUrl = `${baseApi}${endpointPath}`;

    const queryParams: any = {
      skipCount,
      maxResultCount: limit,
    };
    if (params.startDate) queryParams.startDate = params.startDate;
    if (params.endDate) queryParams.endDate = params.endDate;
    if (params.status) queryParams.status = params.status;
    if (params.restaurantId || params.merchantId) {
      queryParams.restaurantId = params.restaurantId || params.merchantId;
    }

    try {
      const res = await firstValueFrom(
        this.httpService.get(targetUrl, {
          headers: authHeader ? { Authorization: authHeader } : undefined,
          params: queryParams,
          validateStatus: () => true,
          timeout: 12000,
        }),
      );

      if (res.status >= 200 && res.status < 300) {
        const body = res.data;
        const payload = body?.data ?? body;
        const items = Array.isArray(payload?.items) ? payload.items : (Array.isArray(payload) ? payload : []);
        const totalCount = typeof payload?.totalCount === 'number' ? payload.totalCount : items.length;
        const totalPages = Math.ceil(totalCount / limit) || (totalCount > 0 ? 1 : 0);

        return {
          success: true,
          statusCode: 200,
          message: 'Advanced reports details retrieved successfully',
          data: items,
          totalCount,
          totalPages,
          page,
          limit,
        };
      }
    } catch (err: any) {
      this.logger.error(`❌ [ADMIN REPORTS DETAILS] Error fetching details: ${err.message}`);
    }

    return {
      success: true,
      statusCode: 200,
      message: 'No report records found',
      data: [],
      totalCount: 0,
      totalPages: 0,
      page,
      limit,
    };
  }

  /**
   * Fetches paginated users list with aggregated roles from Identity Service (BFF Aggregator)
   */
  async getAdminUsers(
    params: {
      skipCount?: number;
      maxResultCount?: number;
      filter?: string;
    },
    authHeader?: string,
  ): Promise<{
    success: boolean;
    statusCode: number;
    message: string;
    totalCount: number;
    items: Array<{
      id: string;
      username: string;
      email: string;
      fullName: string;
      role: string;
      roles: string[];
      isActive: boolean;
      permissions: string[];
    }>;
  }> {
    const identityBaseUrl = await this.configService.getAsync(
      'IDENTITY_URL',
      'http://localhost:44391',
    );
    const cleanIdentityUrl = identityBaseUrl.replace(/\/$/, '');
    const targetUrl = `${cleanIdentityUrl}/api/identity/users`;

    const skipCount = Number(params.skipCount) || 0;
    const maxResultCount = Math.min(100, Math.max(1, Number(params.maxResultCount) || 10));
    const filter = params.filter?.trim() || undefined;

    try {
      const res = await firstValueFrom(
        this.httpService.get(targetUrl, {
          headers: authHeader ? { Authorization: authHeader } : undefined,
          params: {
            SkipCount: skipCount,
            MaxResultCount: maxResultCount,
            Filter: filter,
          },
          validateStatus: () => true,
          timeout: 10000,
        }),
      );

      if (res.status >= 200 && res.status < 300) {
        const body = res.data;
        const rawItems = Array.isArray(body?.items)
          ? body.items
          : Array.isArray(body)
          ? body
          : [];
        const totalCount =
          typeof body?.totalCount === 'number' ? body.totalCount : rawItems.length;

        // Fetch roles in parallel for the current page users
        const usersWithRoles = await Promise.all(
          rawItems.map(async (u: any) => {
            let rolesList: string[] = [];
            try {
              const rolesRes = await firstValueFrom(
                this.httpService.get(`${cleanIdentityUrl}/api/identity/users/${u.id}/roles`, {
                  headers: authHeader ? { Authorization: authHeader } : undefined,
                  validateStatus: () => true,
                  timeout: 5000,
                }),
              );
              if (rolesRes.status >= 200 && rolesRes.status < 300) {
                const roleItems =
                  rolesRes.data?.items ||
                  (Array.isArray(rolesRes.data) ? rolesRes.data : []);
                const fetchedRoleNames: string[] = roleItems
                  .map((r: any) => (typeof r === 'string' ? r : r.name))
                  .filter(Boolean);

                rolesList = fetchedRoleNames.map((rn) => {
                  const low = rn.toLowerCase();
                  if (low === 'admin' || low === 'administrator') return 'Admin';
                  if (low === 'merchant' || low === 'seller') return 'Merchant';
                  return rn;
                });
              }
            } catch (roleErr: any) {
              this.logger.warn(`Failed to fetch roles for user ${u.id}: ${roleErr.message}`);
            }

            if (rolesList.length === 0) {
              const rawRoles = u.roles || u.roleNames || u.role;
              if (Array.isArray(rawRoles)) {
                rawRoles.forEach((r: string) => {
                  const low = String(r).toLowerCase();
                  if (low === 'admin' || low === 'administrator') rolesList.push('Admin');
                  else if (low === 'merchant' || low === 'seller') rolesList.push('Merchant');
                  else if (r) rolesList.push(r);
                });
              }
            }

            const primaryRole: string = rolesList[0] || '';

            return {
              id: u.id,
              username: u.userName || u.username,
              email: u.email,
              fullName: u.name
                ? `${u.surname || ''} ${u.name}`.trim()
                : u.userName || u.username,
              role: primaryRole,
              roles: rolesList,
              isActive: u.isActive ?? !u.isLockedOut,
              permissions: u.permissions || [],
            };
          }),
        );

        return {
          success: true,
          statusCode: 200,
          message: 'Users retrieved successfully',
          totalCount,
          items: usersWithRoles,
        };
      }
    } catch (err: any) {
      this.logger.error(`❌ [ADMIN USERS] Error fetching users from Identity: ${err.message}`);
    }

    return {
      success: true,
      statusCode: 200,
      message: 'Failed to retrieve users',
      totalCount: 0,
      items: [],
    };
  }

  /**
   * Validates that a target ownerId belongs to an existing, active user with the Merchant role
   * and does not already own another restaurant.
   */
  private async validateMerchantOwnerEligibility(
    ownerId: string,
    authHeader?: string,
    excludeRestaurantId?: string,
  ): Promise<void> {
    const uuidRegex =
      /^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$/;
    if (!ownerId || !uuidRegex.test(ownerId)) {
      throw new BadRequestException('Owner ID must be a valid UUID.');
    }

    const identityBaseUrl = await this.configService.getAsync(
      'IDENTITY_URL',
      'http://localhost:44391',
    );
    const cleanIdentityUrl = identityBaseUrl.replace(/\/$/, '');

    // 1. Verify user exists and is active in Identity Service
    let userData: any = null;
    try {
      const userRes = await firstValueFrom(
        this.httpService.get(`${cleanIdentityUrl}/api/identity/users/${ownerId}`, {
          headers: authHeader ? { Authorization: authHeader } : undefined,
          validateStatus: () => true,
          timeout: 8000,
        }),
      );

      if (userRes.status === 404) {
        throw new BadRequestException('Selected owner user does not exist.');
      }
      if (userRes.status < 200 || userRes.status >= 300) {
        throw new BadRequestException(
          `Failed to verify owner account in Identity Service (HTTP ${userRes.status}).`,
        );
      }
      userData = userRes.data;
    } catch (err: any) {
      if (err instanceof HttpException) throw err;
      this.logger.error(`Failed to verify user ${ownerId} in Identity: ${err.message}`);
      throw new BadRequestException('Unable to verify owner account with Identity Service.');
    }

    const isActive = userData?.isActive !== false && userData?.isLockedOut !== true;
    if (!isActive) {
      throw new BadRequestException('Selected merchant account is inactive or locked.');
    }

    // 2. Verify user has the Merchant role
    let hasMerchantRole = false;
    try {
      const rolesRes = await firstValueFrom(
        this.httpService.get(`${cleanIdentityUrl}/api/identity/users/${ownerId}/roles`, {
          headers: authHeader ? { Authorization: authHeader } : undefined,
          validateStatus: () => true,
          timeout: 8000,
        }),
      );

      if (rolesRes.status >= 200 && rolesRes.status < 300) {
        const roleItems =
          rolesRes.data?.items || (Array.isArray(rolesRes.data) ? rolesRes.data : []);
        const roleNames: string[] = roleItems
          .map((r: any) => (typeof r === 'string' ? r : r.name))
          .filter(Boolean)
          .map((r: string) => r.toLowerCase().trim());

        hasMerchantRole = roleNames.includes('merchant') || roleNames.includes('seller');
      }
    } catch (err: any) {
      this.logger.error(`Failed to verify roles for user ${ownerId}: ${err.message}`);
      throw new BadRequestException('Unable to verify owner roles with Identity Service.');
    }

    if (!hasMerchantRole) {
      throw new BadRequestException('Selected user does not have the Merchant role.');
    }

    // 3. Verify merchant does not already own another restaurant in Catalog Service
    const catalogBaseUrl = await this.configService.getAsync(
      'CATALOG_URL',
      'http://localhost:3000',
    );
    const cleanCatalogUrl = catalogBaseUrl.replace(/\/$/, '');

    try {
      const ownerRestRes = await firstValueFrom(
        this.httpService.get(`${cleanCatalogUrl}/restaurants/owner/${ownerId}`, {
          headers: authHeader ? { Authorization: authHeader } : undefined,
          validateStatus: () => true,
          timeout: 8000,
        }),
      );

      if (ownerRestRes.status >= 200 && ownerRestRes.status < 300) {
        const existingRestaurant = ownerRestRes.data?.data ?? ownerRestRes.data;
        if (
          existingRestaurant &&
          existingRestaurant.id &&
          existingRestaurant.id !== excludeRestaurantId
        ) {
          throw new ConflictException('Selected merchant already owns another restaurant.');
        }
      }
    } catch (err: any) {
      if (err instanceof HttpException) throw err;
      this.logger.warn(`Could not pre-check existing restaurant for owner ${ownerId}: ${err.message}`);
    }
  }

  /**
   * Creates a restaurant via Catalog Service after validating merchant owner eligibility.
   */
  async createAdminRestaurant(body: any, authHeader?: string): Promise<any> {
    if (!body?.ownerId) {
      throw new BadRequestException('Owner ID is required to create a restaurant.');
    }

    await this.validateMerchantOwnerEligibility(body.ownerId, authHeader);

    const catalogBaseUrl = await this.configService.getAsync(
      'CATALOG_URL',
      'http://localhost:3000',
    );
    const cleanCatalogUrl = catalogBaseUrl.replace(/\/$/, '');

    const res = await firstValueFrom(
      this.httpService.post(`${cleanCatalogUrl}/restaurants`, body, {
        headers: authHeader ? { Authorization: authHeader } : undefined,
        validateStatus: () => true,
        timeout: 10000,
      }),
    );

    if (res.status < 200 || res.status >= 300) {
      const errorMessage =
        res.data?.message || res.data?.error?.message || 'Failed to create restaurant.';
      throw new HttpException(errorMessage, res.status);
    }

    return res.data;
  }

  /**
   * Updates a restaurant via Catalog Service.
   * Only validates new owner eligibility when ownerId is provided and actually changed.
   */
  async updateAdminRestaurant(id: string, body: any, authHeader?: string): Promise<any> {
    const catalogBaseUrl = await this.configService.getAsync(
      'CATALOG_URL',
      'http://localhost:3000',
    );
    const cleanCatalogUrl = catalogBaseUrl.replace(/\/$/, '');

    const payload: any = { ...body };

    // Remove blank ownerId so admins can edit other fields when the previous owner was deleted
    if (typeof payload.ownerId === 'string' && !payload.ownerId.trim()) {
      delete payload.ownerId;
    }

    if (payload.ownerId) {
      // Check current restaurant owner to avoid blocking edits that keep the same ownerId
      let currentOwnerId: string | undefined;
      try {
        const currentRes = await firstValueFrom(
          this.httpService.get(`${cleanCatalogUrl}/restaurants/${id}`, {
            headers: authHeader ? { Authorization: authHeader } : undefined,
            validateStatus: () => true,
            timeout: 8000,
          }),
        );
        if (currentRes.status >= 200 && currentRes.status < 300) {
          const currentRestaurant = currentRes.data?.data ?? currentRes.data;
          currentOwnerId = currentRestaurant?.ownerId;
        }
      } catch (err: any) {
        this.logger.warn(`Failed to fetch current restaurant ${id} before update: ${err.message}`);
      }

      if (payload.ownerId !== currentOwnerId) {
        await this.validateMerchantOwnerEligibility(payload.ownerId, authHeader, id);
      }
    }

    const res = await firstValueFrom(
      this.httpService.patch(`${cleanCatalogUrl}/restaurants/${id}`, payload, {
        headers: authHeader ? { Authorization: authHeader } : undefined,
        validateStatus: () => true,
        timeout: 10000,
      }),
    );

    if (res.status < 200 || res.status >= 300) {
      const errorMessage =
        res.data?.message || res.data?.error?.message || 'Failed to update restaurant.';
      throw new HttpException(errorMessage, res.status);
    }

    return res.data;
  }
}
