'use client';

import React, { useCallback, useEffect, useState } from 'react';
import Link from 'next/link';
import { useSession } from 'next-auth/react';
import {
  Receipt,
  ChevronLeft,
  ChevronRight,
  Search,
  RefreshCw,
  ArrowDownLeft,
  ArrowUpRight,
  Wallet,
  CreditCard,
  CheckCircle2,
  Clock,
  XCircle,
  Loader2,
  AlertCircle,
  X,
  ExternalLink,
  Copy,
  Check,
} from 'lucide-react';
import {
  getMyPaymentTransactions,
  getMyPaymentTransactionDetail,
} from '@/src/lib/api/payment';
import {
  PaymentTransactionDto,
  TransactionHistoryMeta,
  TransactionHistorySummary,
} from '@/src/types/order.type';
import { useToast } from '@/src/components/shared/ToastProvider';
import AuthModal from '@/src/components/shared/AuthModal';

const PAGE_LIMIT = 10;

export default function TransactionsPage() {
  const { data: session, status: authStatus } = useSession();
  const { error: toastError, success: toastSuccess } = useToast();

  const [items, setItems] = useState<PaymentTransactionDto[]>([]);
  const [meta, setMeta] = useState<TransactionHistoryMeta>({
    page: 1,
    limit: PAGE_LIMIT,
    total: 0,
    totalPages: 1,
  });
  const [summary, setSummary] = useState<TransactionHistorySummary>({
    totalPaidAmount: 0,
    totalRefundedAmount: 0,
    successfulCount: 0,
  });

  const [loading, setLoading] = useState(true);
  const [refreshing, setRefreshing] = useState(false);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);
  const [authModalOpen, setAuthModalOpen] = useState(false);

  // Filter states
  const [page, setPage] = useState(1);
  const [typeFilter, setTypeFilter] = useState<string>('');
  const [methodFilter, setMethodFilter] = useState<string>('');
  const [statusFilter, setStatusFilter] = useState<string>('');
  const [searchInput, setSearchInput] = useState('');
  const [searchQuery, setSearchQuery] = useState('');

  // Receipt detail modal state
  const [selectedTx, setSelectedTx] = useState<PaymentTransactionDto | null>(null);
  const [loadingDetail, setLoadingDetail] = useState(false);
  const [copiedId, setCopiedId] = useState<string | null>(null);

  const fetchTransactions = useCallback(
    async (isManualRefresh = false) => {
      if (authStatus !== 'authenticated') return;

      if (isManualRefresh) setRefreshing(true);
      else setLoading(true);
      setErrorMsg(null);

      try {
        const res = await getMyPaymentTransactions({
          page,
          limit: PAGE_LIMIT,
          type: typeFilter || undefined,
          method: methodFilter || undefined,
          status: statusFilter || undefined,
          search: searchQuery || undefined,
        });

        setItems(res?.items || []);
        setMeta(
          res?.meta || {
            page,
            limit: PAGE_LIMIT,
            total: 0,
            totalPages: 1,
          }
        );
        setSummary(
          res?.summary || {
            totalPaidAmount: 0,
            totalRefundedAmount: 0,
            successfulCount: 0,
          }
        );

        if (isManualRefresh) {
          toastSuccess('Đã cập nhật lịch sử thanh toán');
        }
      } catch (err: any) {
        console.error('[TransactionsPage] Failed to load transactions:', err);
        const msg = err?.message || 'Không thể tải lịch sử thanh toán';
        setErrorMsg(msg);
        toastError(msg);
      } finally {
        setLoading(false);
        setRefreshing(false);
      }
    },
    [authStatus, page, typeFilter, methodFilter, statusFilter, searchQuery, toastError, toastSuccess]
  );

  useEffect(() => {
    if (authStatus === 'authenticated' && session?.accessToken) {
      fetchTransactions();
    } else if (authStatus === 'unauthenticated') {
      setLoading(false);
    }
  }, [authStatus, session?.accessToken, fetchTransactions]);

  const handleSearchSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    setPage(1);
    setSearchQuery(searchInput.trim());
  };

  const handleOpenDetail = async (tx: PaymentTransactionDto) => {
    setSelectedTx(tx);
    setLoadingDetail(true);
    try {
      const detail = await getMyPaymentTransactionDetail(tx.id);
      if (detail) {
        setSelectedTx(detail);
      }
    } catch {
      // Keep summary row data if detail refresh fails
    } finally {
      setLoadingDetail(false);
    }
  };

  const handleCopy = (value: string) => {
    if (typeof navigator !== 'undefined' && navigator.clipboard) {
      navigator.clipboard.writeText(value);
      setCopiedId(value);
      setTimeout(() => setCopiedId(null), 1500);
    }
  };

  const formatDateTime = (iso?: string) => {
    if (!iso) return '—';
    try {
      return new Date(iso).toLocaleString('vi-VN', {
        hour: '2-digit',
        minute: '2-digit',
        day: '2-digit',
        month: '2-digit',
        year: 'numeric',
      });
    } catch {
      return iso;
    }
  };

  const renderStatusBadge = (status?: string) => {
    const s = (status || '').toUpperCase();
    if (s === 'SUCCESS') {
      return (
        <span className="inline-flex items-center gap-1 px-2.5 py-0.5 rounded-full text-[11px] font-bold bg-emerald-50 text-emerald-700 border border-emerald-200">
          <CheckCircle2 className="w-3 h-3" />
          Thành công
        </span>
      );
    }
    if (s === 'FAILED') {
      return (
        <span className="inline-flex items-center gap-1 px-2.5 py-0.5 rounded-full text-[11px] font-bold bg-red-50 text-red-700 border border-red-200">
          <XCircle className="w-3 h-3" />
          Thất bại
        </span>
      );
    }
    return (
      <span className="inline-flex items-center gap-1 px-2.5 py-0.5 rounded-full text-[11px] font-bold bg-amber-50 text-amber-800 border border-amber-200">
        <Clock className="w-3 h-3" />
        Đang xử lý
      </span>
    );
  };

  const renderMethodLabel = (method?: string) => {
    const m = (method || '').toUpperCase();
    if (m === 'WALLET') {
      return (
        <span className="inline-flex items-center gap-1.5 text-xs font-bold text-slate-700">
          <Wallet className="w-3.5 h-3.5 text-orange-500" />
          <span>Tiền trong tài khoản</span>
        </span>
      );
    }
    return (
      <span className="inline-flex items-center gap-1.5 text-xs font-bold text-slate-700">
        <CreditCard className="w-3.5 h-3.5 text-slate-500" />
        <span>Thẻ Mock</span>
      </span>
    );
  };

  // Unauthenticated view
  if (authStatus === 'unauthenticated') {
    return (
      <div className="min-h-[75vh] bg-[#fdfbf7] flex items-center justify-center px-4 py-12">
        <div className="max-w-md w-full bg-white rounded-3xl p-8 border border-slate-200/70 shadow-sm text-center">
          <div className="w-16 h-16 rounded-3xl bg-orange-50 text-orange-500 flex items-center justify-center mx-auto mb-4">
            <Receipt className="w-8 h-8" />
          </div>
          <h1 className="text-xl font-black text-slate-900 mb-2">
            Lịch sử thanh toán
          </h1>
          <p className="text-sm text-slate-500 mb-6">
            Vui lòng đăng nhập để xem lịch sử thanh toán và hoàn tiền các đơn hàng của bạn.
          </p>
          <button
            type="button"
            onClick={() => setAuthModalOpen(true)}
            className="w-full py-3 px-6 rounded-2xl bg-gradient-to-r from-orange-500 to-red-500 hover:from-orange-600 hover:to-red-600 text-white font-black text-sm shadow-lg shadow-orange-500/25 cursor-pointer"
          >
            Đăng nhập ngay
          </button>
        </div>
        <AuthModal isOpen={authModalOpen} onClose={() => setAuthModalOpen(false)} />
      </div>
    );
  }

  return (
    <div className="min-h-screen bg-[#fdfbf7] py-8 sm:py-10 text-slate-900">
      <div className="max-w-5xl mx-auto px-4 sm:px-6 lg:px-8 space-y-6">
        {/* Top Navigation & Header */}
        <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-4">
          <div>
            <div className="flex items-center gap-2 text-xs font-bold text-slate-500 mb-2">
              <Link href="/" className="hover:text-orange-600 inline-flex items-center gap-1">
                <ChevronLeft className="w-3.5 h-3.5" />
                <span>Trang chủ</span>
              </Link>
              <span>/</span>
              <Link href="/orders" className="hover:text-orange-600">
                Đơn hàng
              </Link>
              <span>/</span>
              <span className="text-slate-800">Lịch sử thanh toán</span>
            </div>
            <h1 className="text-2xl sm:text-3xl font-black text-slate-900 tracking-tight flex items-center gap-2.5">
              <Receipt className="w-7 h-7 text-orange-500" />
              <span>Lịch sử thanh toán</span>
            </h1>
            <p className="text-xs sm:text-sm text-slate-500 mt-1">
              Theo dõi chi tiết các giao dịch thanh toán và hoàn tiền đơn hàng QuickBite.
            </p>
          </div>

          <button
            type="button"
            onClick={() => fetchTransactions(true)}
            disabled={refreshing || loading}
            className="inline-flex items-center justify-center gap-2 px-4 py-2.5 rounded-2xl bg-white border border-slate-200 hover:border-orange-300 text-xs font-bold text-slate-700 hover:text-orange-600 shadow-2xs transition-colors disabled:opacity-50 cursor-pointer self-start sm:self-auto"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${refreshing ? 'animate-spin text-orange-500' : ''}`} />
            <span>Làm mới</span>
          </button>
        </div>

        {/* Summary Cards */}
        <div className="grid grid-cols-1 sm:grid-cols-3 gap-4">
          <div className="bg-white rounded-3xl p-5 border border-slate-200/70 shadow-2xs">
            <p className="text-xs font-bold text-slate-400 uppercase tracking-wider">
              Tổng đã thanh toán
            </p>
            <p className="text-xl sm:text-2xl font-black text-slate-900 mt-1.5">
              {Number(summary.totalPaidAmount || 0).toLocaleString('vi-VN')}đ
            </p>
            <p className="text-[11px] text-slate-500 mt-1">
              Tính trên các giao dịch thanh toán thành công
            </p>
          </div>

          <div className="bg-white rounded-3xl p-5 border border-slate-200/70 shadow-2xs">
            <p className="text-xs font-bold text-slate-400 uppercase tracking-wider">
              Tổng đã hoàn tiền
            </p>
            <p className="text-xl sm:text-2xl font-black text-emerald-600 mt-1.5">
              +{Number(summary.totalRefundedAmount || 0).toLocaleString('vi-VN')}đ
            </p>
            <p className="text-[11px] text-slate-500 mt-1">
              Tiền đã hoàn về tài khoản hoặc thẻ
            </p>
          </div>

          <div className="bg-white rounded-3xl p-5 border border-slate-200/70 shadow-2xs">
            <p className="text-xs font-bold text-slate-400 uppercase tracking-wider">
              Giao dịch thành công
            </p>
            <p className="text-xl sm:text-2xl font-black text-orange-600 mt-1.5">
              {summary.successfulCount || 0}
            </p>
            <p className="text-[11px] text-slate-500 mt-1">
              Tổng số lần thanh toán & hoàn tiền hoàn tất
            </p>
          </div>
        </div>

        {/* Filters & Search */}
        <div className="bg-white rounded-3xl p-4 sm:p-5 border border-slate-200/70 shadow-2xs space-y-3">
          <div className="flex flex-col lg:flex-row lg:items-center gap-3">
            <form onSubmit={handleSearchSubmit} className="flex-1 flex gap-2">
              <div className="relative flex-1">
                <Search className="w-4 h-4 text-slate-400 absolute left-3.5 top-1/2 -translate-y-1/2" />
                <input
                  type="text"
                  value={searchInput}
                  onChange={(e) => setSearchInput(e.target.value)}
                  placeholder="Tìm theo mã đơn hàng hoặc mã giao dịch..."
                  className="w-full pl-10 pr-4 py-2.5 rounded-2xl border border-slate-200 text-xs sm:text-sm focus:outline-none focus:border-orange-400"
                />
              </div>
              <button
                type="submit"
                className="px-4 py-2.5 rounded-2xl bg-slate-900 hover:bg-slate-800 text-white text-xs font-bold cursor-pointer shrink-0"
              >
                Tìm
              </button>
            </form>

            <div className="grid grid-cols-3 gap-2 sm:flex sm:items-center">
              <select
                value={typeFilter}
                onChange={(e) => {
                  setPage(1);
                  setTypeFilter(e.target.value);
                }}
                aria-label="Lọc loại giao dịch"
                className="px-3 py-2.5 rounded-2xl border border-slate-200 text-xs font-bold text-slate-700 bg-white focus:outline-none focus:border-orange-400"
              >
                <option value="">Tất cả loại</option>
                <option value="CHARGE">Thanh toán</option>
                <option value="REFUND">Hoàn tiền</option>
              </select>

              <select
                value={methodFilter}
                onChange={(e) => {
                  setPage(1);
                  setMethodFilter(e.target.value);
                }}
                aria-label="Lọc phương thức"
                className="px-3 py-2.5 rounded-2xl border border-slate-200 text-xs font-bold text-slate-700 bg-white focus:outline-none focus:border-orange-400"
              >
                <option value="">Mọi phương thức</option>
                <option value="WALLET">Tiền tài khoản</option>
                <option value="MOCK_PAYMENT">Thẻ Mock</option>
              </select>

              <select
                value={statusFilter}
                onChange={(e) => {
                  setPage(1);
                  setStatusFilter(e.target.value);
                }}
                aria-label="Lọc trạng thái"
                className="px-3 py-2.5 rounded-2xl border border-slate-200 text-xs font-bold text-slate-700 bg-white focus:outline-none focus:border-orange-400"
              >
                <option value="">Mọi trạng thái</option>
                <option value="SUCCESS">Thành công</option>
                <option value="PENDING">Đang xử lý</option>
                <option value="FAILED">Thất bại</option>
              </select>
            </div>
          </div>
        </div>

        {/* Transaction List */}
        <div className="bg-white rounded-3xl border border-slate-200/70 shadow-2xs overflow-hidden">
          {loading ? (
            <div className="p-8 space-y-4">
              {[1, 2, 3, 4].map((n) => (
                <div key={n} className="h-16 rounded-2xl bg-slate-100 animate-pulse" />
              ))}
            </div>
          ) : errorMsg ? (
            <div className="p-10 text-center">
              <AlertCircle className="w-10 h-10 text-red-500 mx-auto mb-3" />
              <p className="text-sm font-bold text-slate-800">{errorMsg}</p>
              <button
                type="button"
                onClick={() => fetchTransactions(true)}
                className="mt-4 px-5 py-2 rounded-full bg-orange-500 text-white text-xs font-bold cursor-pointer"
              >
                Thử lại
              </button>
            </div>
          ) : items.length === 0 ? (
            <div className="p-12 text-center">
              <div className="w-14 h-14 rounded-3xl bg-slate-100 text-slate-400 flex items-center justify-center mx-auto mb-3">
                <Receipt className="w-7 h-7" />
              </div>
              <h3 className="text-base font-black text-slate-900">
                Chưa có giao dịch nào
              </h3>
              <p className="text-xs text-slate-500 mt-1">
                Các giao dịch thanh toán hoặc hoàn tiền sẽ hiển thị tại đây.
              </p>
            </div>
          ) : (
            <div className="divide-y divide-slate-100">
              {items.map((tx) => {
                const isRefund = (tx.type || '').toUpperCase() === 'REFUND';
                return (
                  <div
                    key={tx.id}
                    onClick={() => handleOpenDetail(tx)}
                    className="p-4 sm:px-6 sm:py-4 hover:bg-orange-50/30 transition-colors cursor-pointer flex flex-col sm:flex-row sm:items-center justify-between gap-3"
                  >
                    <div className="flex items-start sm:items-center gap-3.5 min-w-0">
                      <div
                        className={`w-10 h-10 rounded-2xl flex items-center justify-center shrink-0 ${
                          isRefund
                            ? 'bg-emerald-50 text-emerald-600'
                            : 'bg-orange-50 text-orange-600'
                        }`}
                      >
                        {isRefund ? (
                          <ArrowDownLeft className="w-5 h-5" />
                        ) : (
                          <ArrowUpRight className="w-5 h-5" />
                        )}
                      </div>

                      <div className="min-w-0 space-y-1">
                        <div className="flex items-center gap-2 flex-wrap">
                          <span className="text-sm font-black text-slate-900">
                            {isRefund ? 'Hoàn tiền đơn hàng' : 'Thanh toán đơn hàng'}
                          </span>
                          {renderStatusBadge(tx.status)}
                        </div>

                        <div className="flex items-center gap-3 flex-wrap text-xs text-slate-500">
                          {renderMethodLabel(tx.method)}
                          <span>•</span>
                          <span>{formatDateTime(tx.createdAt)}</span>
                          <span>•</span>
                          <Link
                            href={`/order/${tx.orderId}`}
                            onClick={(e) => e.stopPropagation()}
                            className="font-bold text-orange-600 hover:underline inline-flex items-center gap-1"
                          >
                            <span>Đơn {tx.orderId.slice(0, 8)}...</span>
                            <ExternalLink className="w-3 h-3" />
                          </Link>
                        </div>
                      </div>
                    </div>

                    <div className="flex sm:flex-col items-center sm:items-end justify-between gap-1 shrink-0 pl-13 sm:pl-0">
                      <span
                        className={`text-base font-black ${
                          isRefund ? 'text-emerald-600' : 'text-slate-900'
                        }`}
                      >
                        {isRefund ? '+' : '-'}
                        {Number(tx.amount || 0).toLocaleString('vi-VN')}đ
                      </span>
                      <span className="text-[11px] font-medium text-slate-400">
                        Xem biên lai
                      </span>
                    </div>
                  </div>
                );
              })}
            </div>
          )}

          {/* Pagination */}
          {meta.totalPages > 1 && (
            <div className="px-4 sm:px-6 py-4 border-t border-slate-100 flex items-center justify-between gap-3 bg-slate-50/50">
              <span className="text-xs font-medium text-slate-500">
                Trang {meta.page} / {meta.totalPages} ({meta.total} giao dịch)
              </span>
              <div className="flex items-center gap-2">
                <button
                  type="button"
                  disabled={page <= 1}
                  onClick={() => setPage((p) => Math.max(1, p - 1))}
                  className="p-2 rounded-xl border border-slate-200 bg-white text-slate-700 disabled:opacity-40 cursor-pointer"
                  aria-label="Trang trước"
                >
                  <ChevronLeft className="w-4 h-4" />
                </button>
                <button
                  type="button"
                  disabled={page >= meta.totalPages}
                  onClick={() => setPage((p) => Math.min(meta.totalPages, p + 1))}
                  className="p-2 rounded-xl border border-slate-200 bg-white text-slate-700 disabled:opacity-40 cursor-pointer"
                  aria-label="Trang sau"
                >
                  <ChevronRight className="w-4 h-4" />
                </button>
              </div>
            </div>
          )}
        </div>
      </div>

      {/* Transaction Receipt Modal */}
      {selectedTx && (
        <div className="fixed inset-0 z-50 bg-slate-900/50 backdrop-blur-xs flex items-center justify-center p-4">
          <div className="bg-white rounded-3xl max-w-md w-full p-6 shadow-2xl border border-slate-200 space-y-5 relative animate-in fade-in zoom-in-95">
            <button
              type="button"
              onClick={() => setSelectedTx(null)}
              className="p-2 rounded-full hover:bg-slate-100 text-slate-400 hover:text-slate-700 absolute right-4 top-4 cursor-pointer"
              aria-label="Đóng"
            >
              <X className="w-5 h-5" />
            </button>

            <div className="text-center pt-2">
              <div
                className={`w-12 h-12 rounded-2xl flex items-center justify-center mx-auto mb-3 ${
                  (selectedTx.type || '').toUpperCase() === 'REFUND'
                    ? 'bg-emerald-50 text-emerald-600'
                    : 'bg-orange-50 text-orange-600'
                }`}
              >
                {(selectedTx.type || '').toUpperCase() === 'REFUND' ? (
                  <ArrowDownLeft className="w-6 h-6" />
                ) : (
                  <ArrowUpRight className="w-6 h-6" />
                )}
              </div>
              <h3 className="text-base font-black text-slate-900">
                {(selectedTx.type || '').toUpperCase() === 'REFUND'
                  ? 'Biên lai hoàn tiền'
                  : 'Biên lai thanh toán'}
              </h3>
              <p
                className={`text-2xl font-black mt-1 ${
                  (selectedTx.type || '').toUpperCase() === 'REFUND'
                    ? 'text-emerald-600'
                    : 'text-slate-900'
                }`}
              >
                {(selectedTx.type || '').toUpperCase() === 'REFUND' ? '+' : '-'}
                {Number(selectedTx.amount || 0).toLocaleString('vi-VN')}đ
              </p>
              <div className="mt-2">{renderStatusBadge(selectedTx.status)}</div>
            </div>

            {loadingDetail && (
              <div className="flex items-center justify-center gap-2 text-xs text-slate-400">
                <Loader2 className="w-3.5 h-3.5 animate-spin" />
                <span>Đang đồng bộ chi tiết...</span>
              </div>
            )}

            <div className="bg-slate-50 rounded-2xl p-4 border border-slate-100 space-y-2.5 text-xs">
              <div className="flex items-center justify-between gap-2">
                <span className="text-slate-500">Phương thức</span>
                {renderMethodLabel(selectedTx.method)}
              </div>
              <div className="flex items-center justify-between gap-2">
                <span className="text-slate-500">Thời gian</span>
                <span className="font-bold text-slate-800">
                  {formatDateTime(selectedTx.createdAt)}
                </span>
              </div>
              <div className="flex items-center justify-between gap-2">
                <span className="text-slate-500">Mã đơn hàng</span>
                <Link
                  href={`/order/${selectedTx.orderId}`}
                  onClick={() => setSelectedTx(null)}
                  className="font-bold text-orange-600 hover:underline inline-flex items-center gap-1"
                >
                  <span>{selectedTx.orderId.slice(0, 12)}...</span>
                  <ExternalLink className="w-3 h-3" />
                </Link>
              </div>
              <div className="flex items-center justify-between gap-2">
                <span className="text-slate-500">Mã giao dịch</span>
                <button
                  type="button"
                  onClick={() => handleCopy(selectedTx.id)}
                  className="font-mono font-bold text-slate-700 hover:text-orange-600 inline-flex items-center gap-1 cursor-pointer"
                >
                  <span>{selectedTx.id.slice(0, 12)}...</span>
                  {copiedId === selectedTx.id ? (
                    <Check className="w-3 h-3 text-emerald-600" />
                  ) : (
                    <Copy className="w-3 h-3" />
                  )}
                </button>
              </div>
              {selectedTx.externalTransactionId && (
                <div className="flex items-center justify-between gap-2">
                  <span className="text-slate-500">Mã tham chiếu ngoài</span>
                  <span className="font-mono font-bold text-slate-700 truncate max-w-[180px]">
                    {selectedTx.externalTransactionId}
                  </span>
                </div>
              )}
              {selectedTx.failureReason && (
                <div className="pt-2 border-t border-slate-200/70 text-red-600 font-medium">
                  Lý do: {selectedTx.failureReason}
                </div>
              )}
            </div>

            <div className="flex gap-2">
              <Link
                href={`/order/${selectedTx.orderId}`}
                onClick={() => setSelectedTx(null)}
                className="flex-1 py-2.5 rounded-2xl bg-gradient-to-r from-orange-500 to-red-500 text-white text-xs font-black text-center"
              >
                Xem đơn hàng
              </Link>
              <button
                type="button"
                onClick={() => setSelectedTx(null)}
                className="px-5 py-2.5 rounded-2xl border border-slate-200 text-xs font-bold text-slate-700 hover:bg-slate-50 cursor-pointer"
              >
                Đóng
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
