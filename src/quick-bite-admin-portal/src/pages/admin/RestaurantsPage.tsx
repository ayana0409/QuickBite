import { useState, useEffect, useMemo } from 'react';
import { Store, CheckCircle, PauseCircle, Edit3, Power, AlertTriangle } from 'lucide-react';
import { DataTable } from '../../components/common/DataTable';
import type { Column } from '../../components/common/DataTable';
import { StatusBadge } from '../../components/common/StatusBadge';
import { RestaurantModal } from '../../components/admin/RestaurantModal';
import type { RestaurantSubmitPayload } from '../../components/admin/RestaurantModal';
import { restaurantService } from '../../services/restaurantService';
import { userService } from '../../services/userService';
import { toast } from '../../stores/toastStore';
import type { Restaurant, User } from '../../types';

export const RestaurantsPage = () => {
  const [rawRestaurants, setRawRestaurants] = useState<Restaurant[]>([]);
  const [users, setUsers] = useState<User[]>([]);
  const [isLoading, setIsLoading] = useState<boolean>(true);
  const [isLoadingUsers, setIsLoadingUsers] = useState<boolean>(true);
  const [isModalOpen, setIsModalOpen] = useState<boolean>(false);
  const [editingRestaurant, setEditingRestaurant] = useState<Restaurant | null>(null);

  const fetchRestaurants = async () => {
    setIsLoading(true);
    try {
      const data = await restaurantService.getRestaurants();
      setRawRestaurants(data);
    } finally {
      setIsLoading(false);
    }
  };

  // Load all users from Admin BFF to resolve restaurant owners and filter eligible merchants
  const fetchAllUsers = async () => {
    setIsLoadingUsers(true);
    try {
      const pageSize = 100;
      const firstPage = await userService.getUsers({ skipCount: 0, maxResultCount: pageSize });
      let allUsers = [...firstPage];

      // Continue fetching if the first page is full (up to 5 pages safeguard)
      let skipCount = pageSize;
      let page = 1;
      while (firstPage.length === pageSize && page < 5) {
        const nextPage = await userService.getUsers({ skipCount, maxResultCount: pageSize });
        allUsers = allUsers.concat(nextPage);
        if (nextPage.length < pageSize) break;
        skipCount += pageSize;
        page += 1;
      }

      setUsers(allUsers);
    } finally {
      setIsLoadingUsers(false);
    }
  };

  useEffect(() => {
    fetchRestaurants();
    fetchAllUsers();
  }, []);

  const usersById = useMemo(() => {
    const map = new Map<string, User>();
    users.forEach((u) => map.set(u.id, u));
    return map;
  }, [users]);

  const ownedOwnerIds = useMemo(() => {
    const set = new Set<string>();
    rawRestaurants.forEach((r) => {
      if (r.ownerId) set.add(r.ownerId);
    });
    return set;
  }, [rawRestaurants]);

  // Enrich restaurants with resolved owner display info for table rendering and search
  const restaurants = useMemo<Restaurant[]>(() => {
    return rawRestaurants.map((r) => {
      const owner = usersById.get(r.ownerId);
      const isDeleted = !isLoadingUsers && Boolean(r.ownerId) && !owner;
      return {
        ...r,
        ownerName: owner ? owner.fullName || owner.username : undefined,
        ownerEmail: owner?.email,
        isOwnerDeleted: isDeleted,
      };
    });
  }, [rawRestaurants, usersById, isLoadingUsers]);

  const handleCreateOrUpdate = async (values: RestaurantSubmitPayload) => {
    if (editingRestaurant) {
      await restaurantService.updateAdminRestaurant(editingRestaurant.id, values);
      toast.success('Cập nhật thông tin nhà hàng thành công');
    } else {
      await restaurantService.createAdminRestaurant(values);
      toast.success('Tạo nhà hàng mới thành công');
    }
    await fetchRestaurants();
  };

  const handleToggleStatus = async (restaurant: Restaurant) => {
    try {
      await restaurantService.toggleStatus(restaurant.id, !restaurant.isActive);
      toast.success(
        restaurant.isActive ? 'Đã tạm ngưng hoạt động nhà hàng' : 'Đã kích hoạt lại nhà hàng',
      );
      await fetchRestaurants();
    } catch (err: any) {
      const msg = err?.response?.data?.message || 'Không thể thay đổi trạng thái nhà hàng';
      toast.error(String(msg));
    }
  };

  const activeCount = restaurants.filter((r) => r.isActive).length;
  const inactiveCount = restaurants.length - activeCount;

  const columns: Column<Restaurant>[] = [
    {
      header: 'Nhà Hàng',
      cell: (row) => (
        <div className="flex items-center gap-3">
          <div className="w-9 h-9 rounded-xl bg-gradient-to-br from-amber-500/20 to-orange-500/20 border border-amber-500/30 flex items-center justify-center shrink-0">
            <Store className="w-4 h-4 text-amber-400" />
          </div>
          <div className="min-w-0">
            <p className="font-bold text-slate-100 leading-tight">{row.name}</p>
            {row.isOwnerDeleted ? (
              <span className="inline-flex items-center gap-1 mt-0.5 px-1.5 py-0.5 rounded bg-amber-500/10 border border-amber-500/30 text-[10px] font-semibold text-amber-400">
                <AlertTriangle className="w-3 h-3 shrink-0" />
                Chủ tài khoản đã bị xóa
              </span>
            ) : row.ownerName ? (
              <p className="text-[11px] text-slate-400 truncate">
                Chủ quán: <span className="text-slate-200 font-medium">{row.ownerName}</span>
                {row.ownerEmail ? ` (${row.ownerEmail})` : ''}
              </p>
            ) : (
              <p className="text-[10px] text-slate-500 font-mono">Owner: {row.ownerId}</p>
            )}
          </div>
        </div>
      ),
    },
    {
      header: 'Địa Chỉ',
      accessorKey: 'address',
      cell: (row) => <span className="text-slate-300 max-w-xs block truncate">{row.address}</span>,
    },
    {
      header: 'Trạng Thái',
      cell: (row) => <StatusBadge status={row.isActive ? 'Active' : 'Inactive'} type="boolean" />,
    },
    {
      header: 'Ngày Tạo',
      cell: (row) => (
        <span className="text-slate-400 font-mono text-[11px]">
          {new Date(row.createdAt).toLocaleDateString('vi-VN')}
        </span>
      ),
    },
    {
      header: 'Thao Tác',
      cell: (row) => (
        <div className="flex items-center gap-2">
          <button
            onClick={() => {
              setEditingRestaurant(row);
              setIsModalOpen(true);
            }}
            title="Chỉnh sửa"
            className="p-1.5 bg-slate-800 hover:bg-slate-700 text-cyan-300 rounded-lg border border-slate-700 transition-all cursor-pointer"
          >
            <Edit3 className="w-3.5 h-3.5" />
          </button>

          <button
            onClick={() => handleToggleStatus(row)}
            title={row.isActive ? 'Tạm ngưng hoạt động' : 'Kích hoạt ngay'}
            className={`p-1.5 rounded-lg border transition-all cursor-pointer ${
              row.isActive
                ? 'bg-red-500/10 text-red-400 border-red-500/30 hover:bg-red-500/20'
                : 'bg-emerald-500/10 text-emerald-400 border-emerald-500/30 hover:bg-emerald-500/20'
            }`}
          >
            <Power className="w-3.5 h-3.5" />
          </button>
        </div>
      ),
    },
  ];

  return (
    <div className="space-y-6">
      {/* Header Banner */}
      <div className="flex flex-col sm:flex-row items-start sm:items-center justify-between gap-4 bg-slate-900/80 border border-slate-800 p-5 rounded-2xl shadow-xl">
        <div>
          <h1 className="text-lg sm:text-xl font-black text-transparent bg-clip-text bg-gradient-to-r from-amber-400 via-orange-400 to-pink-400 flex items-center gap-2">
            <Store className="w-6 h-6 text-amber-400" />
            Quản Lý Danh Sách Nhà Hàng
          </h1>
          <p className="text-xs text-slate-400 mt-1">
            Quản lý thông tin nhà hàng, đối tác merchant và trạng thái kinh doanh toàn hệ thống.
          </p>
        </div>

        {/* Quick Stats Badges */}
        <div className="flex items-center gap-3">
          <div className="bg-slate-950/80 border border-slate-800 px-3.5 py-2 rounded-xl flex items-center gap-2 shadow-inner">
            <CheckCircle className="w-4 h-4 text-emerald-400" />
            <div>
              <span className="text-[10px] text-slate-400 font-medium block leading-none">Hoạt Động</span>
              <strong className="text-sm font-extrabold text-emerald-400 font-mono">{activeCount}</strong>
            </div>
          </div>

          <div className="bg-slate-950/80 border border-slate-800 px-3.5 py-2 rounded-xl flex items-center gap-2 shadow-inner">
            <PauseCircle className="w-4 h-4 text-red-400" />
            <div>
              <span className="text-[10px] text-slate-400 font-medium block leading-none">Tạm Ngưng</span>
              <strong className="text-sm font-extrabold text-red-400 font-mono">{inactiveCount}</strong>
            </div>
          </div>
        </div>
      </div>

      {/* Main DataTable */}
      <DataTable
        data={restaurants}
        columns={columns}
        searchPlaceholder="Tìm kiếm nhà hàng theo tên, địa chỉ hoặc chủ sở hữu..."
        filterOptions={[
          { label: 'Hoạt Động (Active)', value: 'open' },
          { label: 'Tạm Ngưng (Inactive)', value: 'closed' },
        ]}
        onAddNew={() => {
          setEditingRestaurant(null);
          setIsModalOpen(true);
        }}
        addNewLabel="Thêm Nhà Hàng"
        isLoading={isLoading}
      />

      {/* Restaurant Modal Form */}
      <RestaurantModal
        isOpen={isModalOpen}
        onClose={() => setIsModalOpen(false)}
        onSubmit={handleCreateOrUpdate}
        initialData={editingRestaurant}
        users={users}
        ownedOwnerIds={ownedOwnerIds}
        isLoadingUsers={isLoadingUsers}
      />
    </div>
  );
};
