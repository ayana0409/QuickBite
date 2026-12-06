import React, { useEffect, useMemo, useRef, useState } from 'react';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { Modal } from '../common/Modal';
import type { Restaurant, User } from '../../types';
import {
  Store,
  MapPin,
  UserCheck,
  Loader2,
  Search,
  ChevronDown,
  AlertTriangle,
  Check,
  X,
} from 'lucide-react';

const restaurantSchema = z.object({
  name: z.string().min(2, 'Tên nhà hàng phải từ 2 ký tự trở lên'),
  ownerId: z.string(),
  line1: z.string().min(2, 'Vui lòng nhập số nhà, tên đường'),
  ward: z.string().min(1, 'Vui lòng nhập phường/xã'),
  district: z.string().optional(),
  city: z.string().min(2, 'Vui lòng nhập tỉnh/thành phố'),
  isActive: z.boolean(),
});

type RestaurantFormValues = z.infer<typeof restaurantSchema>;

export interface RestaurantSubmitPayload {
  name: string;
  slug?: string;
  ownerId?: string;
  address: {
    line1: string;
    ward: string;
    district?: string;
    city: string;
    geo: {
      type: 'Point';
      coordinates: [number, number];
    };
  };
  status: 'open' | 'closed';
}

interface RestaurantModalProps {
  isOpen: boolean;
  onClose: () => void;
  onSubmit: (values: RestaurantSubmitPayload) => Promise<void>;
  initialData?: Restaurant | null;
  users: User[];
  ownedOwnerIds: Set<string>;
  isLoadingUsers?: boolean;
  isLoading?: boolean;
}

// Check if a user holds the Merchant role (supports multi-role users such as Admin + Merchant)
const hasMerchantRole = (user: User): boolean => {
  const roles = user.roles && user.roles.length > 0 ? user.roles : user.role ? [user.role] : [];
  return roles.some((r) => {
    const normalized = String(r).toLowerCase().trim();
    return normalized === 'merchant' || normalized === 'seller';
  });
};

// Generate a URL-safe slug from restaurant name for new restaurant creation
const generateSlug = (name: string): string => {
  const base = name
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .replace(/đ/g, 'd')
    .replace(/Đ/g, 'D')
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-+|-+$/g, '');
  const suffix = Date.now().toString(36).slice(-4);
  return `${base || 'restaurant'}-${suffix}`;
};

export const RestaurantModal: React.FC<RestaurantModalProps> = ({
  isOpen,
  onClose,
  onSubmit,
  initialData,
  users,
  ownedOwnerIds,
  isLoadingUsers = false,
  isLoading = false,
}) => {
  const [isDropdownOpen, setIsDropdownOpen] = useState(false);
  const [ownerSearch, setOwnerSearch] = useState('');
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [submitError, setSubmitError] = useState<string | null>(null);
  const dropdownRef = useRef<HTMLDivElement>(null);

  const {
    register,
    handleSubmit,
    reset,
    watch,
    setValue,
    setError,
    clearErrors,
    formState: { errors },
  } = useForm<RestaurantFormValues>({
    resolver: zodResolver(restaurantSchema),
    defaultValues: {
      name: '',
      ownerId: '',
      line1: '',
      ward: '',
      district: '',
      city: '',
      isActive: true,
    },
  });

  const selectedOwnerId = watch('ownerId');

  // Resolve current owner from loaded users list
  const currentOwner = useMemo(() => {
    if (!initialData?.ownerId) return undefined;
    return users.find((u) => u.id === initialData.ownerId);
  }, [initialData, users]);

  // Detect orphaned restaurant whose owner account was deleted
  const isOwnerDeleted = Boolean(
    initialData && !isLoadingUsers && initialData.ownerId && !currentOwner,
  );

  // Build eligible merchant candidates: active + Merchant role + no existing restaurant
  // Also preserve current owner (if still existing) at the top so admin can keep it unchanged
  const ownerOptions = useMemo(() => {
    const eligible = users.filter((u) => {
      if (initialData && u.id === initialData.ownerId) {
        return true;
      }
      return u.isActive && hasMerchantRole(u) && !ownedOwnerIds.has(u.id);
    });

    // Sort current owner first, then alphabetically by fullName
    return eligible.sort((a, b) => {
      if (initialData?.ownerId === a.id) return -1;
      if (initialData?.ownerId === b.id) return 1;
      return (a.fullName || a.username || '').localeCompare(b.fullName || b.username || '');
    });
  }, [users, ownedOwnerIds, initialData]);

  // Filter owner options by search keyword (name, email, username)
  const filteredOwnerOptions = useMemo(() => {
    const q = ownerSearch.trim().toLowerCase();
    if (!q) return ownerOptions;
    return ownerOptions.filter((u) => {
      const name = (u.fullName || '').toLowerCase();
      const email = (u.email || '').toLowerCase();
      const username = (u.username || '').toLowerCase();
      return name.includes(q) || email.includes(q) || username.includes(q);
    });
  }, [ownerOptions, ownerSearch]);

  const selectedOwner = useMemo(
    () => users.find((u) => u.id === selectedOwnerId),
    [users, selectedOwnerId],
  );

  // Sync form values when modal opens or initialData changes
  useEffect(() => {
    if (!isOpen) return;

    setSubmitError(null);
    setOwnerSearch('');
    setIsDropdownOpen(false);

    if (initialData) {
      const ownerExists = users.some((u) => u.id === initialData.ownerId);
      reset({
        name: initialData.name || '',
        ownerId: ownerExists ? initialData.ownerId : '',
        line1: initialData.rawAddress?.line1 || initialData.address || '',
        ward: initialData.rawAddress?.ward || '',
        district: initialData.rawAddress?.district || '',
        city: initialData.rawAddress?.city || '',
        isActive: initialData.isActive,
      });
    } else {
      reset({
        name: '',
        ownerId: '',
        line1: '',
        ward: '',
        district: '',
        city: '',
        isActive: true,
      });
    }
  }, [initialData, reset, isOpen, users]);

  // Close owner dropdown when clicking outside
  useEffect(() => {
    const handleClickOutside = (event: MouseEvent) => {
      if (dropdownRef.current && !dropdownRef.current.contains(event.target as Node)) {
        setIsDropdownOpen(false);
      }
    };
    if (isDropdownOpen) {
      document.addEventListener('mousedown', handleClickOutside);
    }
    return () => document.removeEventListener('mousedown', handleClickOutside);
  }, [isDropdownOpen]);

  const handleSelectOwner = (userId: string) => {
    setValue('ownerId', userId, { shouldDirty: true, shouldValidate: true });
    clearErrors('ownerId');
    setIsDropdownOpen(false);
    setOwnerSearch('');
  };

  const handleFormSubmit = async (data: RestaurantFormValues) => {
    setSubmitError(null);

    const trimmedOwnerId = data.ownerId.trim();

    // Validate owner selection rules
    if (!initialData) {
      // Creating a new restaurant requires an eligible Merchant owner
      if (!trimmedOwnerId) {
        setError('ownerId', { message: 'Vui lòng chọn chủ sở hữu (Merchant chưa có quán)' });
        return;
      }
      const chosenUser = users.find((u) => u.id === trimmedOwnerId);
      if (!chosenUser || !chosenUser.isActive || !hasMerchantRole(chosenUser) || ownedOwnerIds.has(chosenUser.id)) {
        setError('ownerId', {
          message: 'Chủ sở hữu phải là tài khoản Merchant đang hoạt động và chưa sở hữu quán nào',
        });
        return;
      }
    } else if (trimmedOwnerId && trimmedOwnerId !== initialData.ownerId) {
      // Transferring ownership during edit requires the new owner to be eligible
      const chosenUser = users.find((u) => u.id === trimmedOwnerId);
      if (!chosenUser || !chosenUser.isActive || !hasMerchantRole(chosenUser) || ownedOwnerIds.has(chosenUser.id)) {
        setError('ownerId', {
          message: 'Chủ mới phải là tài khoản Merchant đang hoạt động và chưa sở hữu quán nào',
        });
        return;
      }
    }

    const defaultGeo: { type: 'Point'; coordinates: [number, number] } =
      initialData?.rawAddress?.geo ?? {
        type: 'Point',
        coordinates: [106.660172, 10.762622],
      };

    const payload: RestaurantSubmitPayload = {
      name: data.name.trim(),
      address: {
        line1: data.line1.trim(),
        ward: data.ward.trim(),
        district: data.district?.trim() || undefined,
        city: data.city.trim(),
        geo: defaultGeo,
      },
      status: data.isActive ? 'open' : 'closed',
    };

    if (!initialData) {
      payload.slug = generateSlug(data.name.trim());
      payload.ownerId = trimmedOwnerId;
    } else if (trimmedOwnerId) {
      // Omit ownerId when left blank (deleted previous owner) so other fields can still be saved
      payload.ownerId = trimmedOwnerId;
    }

    setIsSubmitting(true);
    try {
      await onSubmit(payload);
      onClose();
    } catch (err: any) {
      const apiMsg =
        err?.response?.data?.message ||
        err?.message ||
        'Không thể lưu thông tin nhà hàng. Vui lòng thử lại.';
      setSubmitError(Array.isArray(apiMsg) ? apiMsg.join(', ') : String(apiMsg));
    } finally {
      setIsSubmitting(false);
    }
  };

  const busy = isLoading || isSubmitting;

  return (
    <Modal
      isOpen={isOpen}
      onClose={onClose}
      title={initialData ? 'Chỉnh Sửa Nhà Hàng' : 'Thêm Nhà Hàng Mới'}
      maxWidth="lg"
    >
      <form onSubmit={handleSubmit(handleFormSubmit)} className="space-y-4 text-xs">
        {submitError && (
          <div className="flex items-start gap-2 p-3 rounded-xl bg-red-500/10 border border-red-500/30 text-red-300">
            <AlertTriangle className="w-4 h-4 shrink-0 mt-0.5 text-red-400" />
            <span className="leading-relaxed">{submitError}</span>
          </div>
        )}

        {/* Restaurant Name */}
        <div className="space-y-1.5">
          <label className="font-bold text-slate-300 uppercase tracking-wider block">
            Tên Nhà Hàng <span className="text-red-400">*</span>
          </label>
          <div className="relative">
            <Store className="w-4 h-4 text-slate-400 absolute left-3.5 top-1/2 -translate-y-1/2" />
            <input
              type="text"
              placeholder="Cơm Tấm Sườn Bì Chả Sài Gòn"
              {...register('name')}
              className="w-full pl-10 pr-4 py-2.5 bg-slate-950/80 border border-slate-800 rounded-xl text-slate-100 placeholder-slate-500 focus:outline-none focus:border-amber-500/60"
            />
          </div>
          {errors.name && <p className="text-[11px] font-semibold text-red-400">{errors.name.message}</p>}
        </div>

        {/* Searchable Merchant Owner Combobox */}
        <div className="space-y-1.5" ref={dropdownRef}>
          <div className="flex items-center justify-between">
            <label className="font-bold text-slate-300 uppercase tracking-wider block">
              Chủ Sở Hữu (Merchant) {!initialData && <span className="text-red-400">*</span>}
            </label>
            <span className="text-[10px] text-slate-400">
              Chỉ hiển thị Merchant đang hoạt động & chưa có quán
            </span>
          </div>

          <input type="hidden" {...register('ownerId')} />

          <div className="relative">
            <button
              type="button"
              disabled={isLoadingUsers}
              onClick={() => setIsDropdownOpen((prev) => !prev)}
              className="w-full pl-10 pr-10 py-2.5 bg-slate-950/80 border border-slate-800 hover:border-slate-700 rounded-xl text-left text-slate-100 focus:outline-none focus:border-amber-500/60 flex items-center justify-between transition-colors cursor-pointer disabled:opacity-60"
            >
              <UserCheck className="w-4 h-4 text-slate-400 absolute left-3.5 top-1/2 -translate-y-1/2" />
              {isLoadingUsers ? (
                <span className="text-slate-400 flex items-center gap-2">
                  <Loader2 className="w-3.5 h-3.5 animate-spin" />
                  Đang tải danh sách Merchant...
                </span>
              ) : selectedOwner ? (
                <div className="truncate pr-4">
                  <span className="font-semibold text-slate-100">{selectedOwner.fullName}</span>
                  <span className="text-slate-400 ml-1.5">({selectedOwner.email})</span>
                </div>
              ) : (
                <span className="text-slate-500 truncate pr-4">
                  {isOwnerDeleted
                    ? 'Chủ tài khoản đã bị xóa — Chọn Merchant mới hoặc để trống'
                    : 'Tìm và chọn Merchant chủ sở hữu...'}
                </span>
              )}
              <ChevronDown
                className={`w-4 h-4 text-slate-400 absolute right-3.5 top-1/2 -translate-y-1/2 transition-transform ${
                  isDropdownOpen ? 'rotate-180' : ''
                }`}
              />
            </button>

            {isOwnerDeleted && selectedOwnerId && (
              <button
                type="button"
                title="Xóa lựa chọn để giữ trống"
                onClick={(e) => {
                  e.stopPropagation();
                  handleSelectOwner('');
                }}
                className="absolute right-9 top-1/2 -translate-y-1/2 p-1 text-slate-400 hover:text-slate-200 cursor-pointer"
              >
                <X className="w-3.5 h-3.5" />
              </button>
            )}

            {isDropdownOpen && (
              <div className="absolute z-50 mt-1.5 w-full bg-slate-900 border border-slate-700 rounded-xl shadow-2xl overflow-hidden">
                {/* Search input */}
                <div className="p-2 border-b border-slate-800 bg-slate-950/60">
                  <div className="relative">
                    <Search className="w-3.5 h-3.5 text-slate-400 absolute left-3 top-1/2 -translate-y-1/2" />
                    <input
                      type="text"
                      value={ownerSearch}
                      onChange={(e) => setOwnerSearch(e.target.value)}
                      placeholder="Tìm theo tên, email hoặc username..."
                      autoFocus
                      className="w-full pl-8 pr-3 py-1.5 bg-slate-900 border border-slate-800 rounded-lg text-xs text-slate-100 placeholder-slate-500 focus:outline-none focus:border-amber-500/60"
                    />
                  </div>
                </div>

                {/* Merchant candidates list */}
                <div className="max-h-52 overflow-y-auto divide-y divide-slate-800/60">
                  {filteredOwnerOptions.length === 0 ? (
                    <div className="p-4 text-center text-slate-400">
                      Không tìm thấy Merchant khả dụng phù hợp
                    </div>
                  ) : (
                    filteredOwnerOptions.map((u) => {
                      const isCurrent = initialData?.ownerId === u.id;
                      const isSelected = selectedOwnerId === u.id;
                      return (
                        <button
                          key={u.id}
                          type="button"
                          onClick={() => handleSelectOwner(u.id)}
                          className={`w-full px-3.5 py-2.5 text-left flex items-center justify-between gap-2 hover:bg-slate-800/80 transition-colors cursor-pointer ${
                            isSelected ? 'bg-amber-500/10' : ''
                          }`}
                        >
                          <div className="min-w-0">
                            <div className="flex items-center gap-2">
                              <span className="font-semibold text-slate-100 truncate">
                                {u.fullName || u.username}
                              </span>
                              {isCurrent ? (
                                <span className="px-1.5 py-0.5 text-[10px] font-bold rounded bg-cyan-500/15 text-cyan-300 border border-cyan-500/30 shrink-0">
                                  Chủ hiện tại
                                </span>
                              ) : (
                                <span className="px-1.5 py-0.5 text-[10px] font-bold rounded bg-emerald-500/15 text-emerald-300 border border-emerald-500/30 shrink-0">
                                  Chưa có quán
                                </span>
                              )}
                            </div>
                            <p className="text-[11px] text-slate-400 truncate">
                              {u.email} • @{u.username}
                            </p>
                          </div>
                          {isSelected && <Check className="w-4 h-4 text-amber-400 shrink-0" />}
                        </button>
                      );
                    })
                  )}
                </div>
              </div>
            )}
          </div>

          {isOwnerDeleted && !selectedOwnerId && (
            <p className="text-[11px] text-amber-400 flex items-center gap-1.5">
              <AlertTriangle className="w-3.5 h-3.5 shrink-0" />
              <span>
                Tài khoản chủ cũ đã bị xóa. Bạn có thể để trống nếu chỉ sửa thông tin khác, hoặc chọn một Merchant mới để chuyển chủ.
              </span>
            </p>
          )}
          {errors.ownerId && (
            <p className="text-[11px] font-semibold text-red-400">{errors.ownerId.message}</p>
          )}
        </div>

        {/* Structured Address Fields matching Backend AddressDto */}
        <div className="space-y-2">
          <label className="font-bold text-slate-300 uppercase tracking-wider flex items-center gap-1.5">
            <MapPin className="w-3.5 h-3.5 text-amber-400" />
            Địa Chỉ Kinh Doanh <span className="text-red-400">*</span>
          </label>
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
            <div className="space-y-1 sm:col-span-2">
              <input
                type="text"
                placeholder="Số nhà, tên đường (vd: 123 Nguyễn Trãi)"
                {...register('line1')}
                className="w-full px-3.5 py-2.5 bg-slate-950/80 border border-slate-800 rounded-xl text-slate-100 placeholder-slate-500 focus:outline-none focus:border-amber-500/60"
              />
              {errors.line1 && (
                <p className="text-[11px] font-semibold text-red-400">{errors.line1.message}</p>
              )}
            </div>

            <div className="space-y-1">
              <input
                type="text"
                placeholder="Phường / Xã *"
                {...register('ward')}
                className="w-full px-3.5 py-2.5 bg-slate-950/80 border border-slate-800 rounded-xl text-slate-100 placeholder-slate-500 focus:outline-none focus:border-amber-500/60"
              />
              {errors.ward && (
                <p className="text-[11px] font-semibold text-red-400">{errors.ward.message}</p>
              )}
            </div>

            <div className="space-y-1">
              <input
                type="text"
                placeholder="Quận / Huyện"
                {...register('district')}
                className="w-full px-3.5 py-2.5 bg-slate-950/80 border border-slate-800 rounded-xl text-slate-100 placeholder-slate-500 focus:outline-none focus:border-amber-500/60"
              />
            </div>

            <div className="space-y-1 sm:col-span-2">
              <input
                type="text"
                placeholder="Tỉnh / Thành phố (vd: TP. Hồ Chí Minh) *"
                {...register('city')}
                className="w-full px-3.5 py-2.5 bg-slate-950/80 border border-slate-800 rounded-xl text-slate-100 placeholder-slate-500 focus:outline-none focus:border-amber-500/60"
              />
              {errors.city && (
                <p className="text-[11px] font-semibold text-red-400">{errors.city.message}</p>
              )}
            </div>
          </div>
        </div>

        {/* Operating Status */}
        <div className="flex items-center gap-2 pt-2">
          <input
            type="checkbox"
            id="restaurantActive"
            {...register('isActive')}
            className="w-4 h-4 rounded border-slate-800 bg-slate-950 text-amber-500 focus:ring-amber-500 cursor-pointer"
          />
          <label htmlFor="restaurantActive" className="text-xs font-semibold text-slate-200 cursor-pointer">
            Kích hoạt kinh doanh ngay sau khi lưu (Active)
          </label>
        </div>

        {/* Actions */}
        <div className="flex items-center justify-end gap-3 pt-4 border-t border-slate-800">
          <button
            type="button"
            onClick={onClose}
            disabled={busy}
            className="px-4 py-2 bg-slate-800 hover:bg-slate-700 text-slate-300 font-bold rounded-xl transition-all cursor-pointer disabled:opacity-50"
          >
            Hủy Bỏ
          </button>

          <button
            type="submit"
            disabled={busy}
            className="px-5 py-2 bg-gradient-to-r from-amber-400 via-orange-500 to-pink-500 text-slate-950 font-black rounded-xl shadow-lg shadow-amber-500/20 hover:from-amber-300 hover:to-pink-400 transition-all flex items-center gap-2 cursor-pointer disabled:opacity-50"
          >
            {busy ? <Loader2 className="w-4 h-4 animate-spin" /> : null}
            <span>{initialData ? 'Cập Nhật' : 'Tạo Nhà Hàng'}</span>
          </button>
        </div>
      </form>
    </Modal>
  );
};
