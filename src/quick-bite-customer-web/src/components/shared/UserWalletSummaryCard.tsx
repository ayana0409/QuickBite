"use client";

import React from "react";
import { Wallet, Coins, RefreshCw, Snowflake, AlertCircle } from "lucide-react";
import { useWalletStore } from "@/src/store/wallet.store";
import { isWalletFrozen } from "@/src/lib/api/identity";

const vndFormatter = new Intl.NumberFormat("vi-VN", {
  maximumFractionDigits: 2,
});

const pointFormatter = new Intl.NumberFormat("vi-VN");

/**
 * Read-only wallet summary block rendered inside the customer header dropdown.
 * Displays monetary credit (VND), loyalty points, freeze indicator, and refresh controls.
 */
export default function UserWalletSummaryCard() {
  const creditBalance = useWalletStore((state) => state.creditBalance);
  const pointBalance = useWalletStore((state) => state.pointBalance);
  const walletStatus = useWalletStore((state) => state.walletStatus);
  const isLoading = useWalletStore((state) => state.isLoading);
  const error = useWalletStore((state) => state.error);
  const refreshWallet = useWalletStore((state) => state.refreshWallet);

  const hasLoadedOnce = creditBalance !== null && pointBalance !== null;
  const frozen = isWalletFrozen(walletStatus);

  return (
    <div className="px-3 py-2.5 border-b border-slate-100">
      <div className="rounded-xl bg-orange-50/50 border border-orange-100/90 p-2.5">
        {/* Card Header: Label, Frozen Badge, and Refresh Action */}
        <div className="flex items-center justify-between gap-2 mb-2">
          <div className="flex items-center gap-1.5 min-w-0">
            <Wallet className="w-3.5 h-3.5 text-orange-600 shrink-0" aria-hidden="true" />
            <span className="text-xs font-semibold text-slate-700 truncate">
              Ví của tôi
            </span>
            {hasLoadedOnce && frozen && (
              <span
                className="inline-flex items-center gap-1 px-1.5 py-0.5 rounded-md text-[10px] font-semibold bg-red-50 text-red-600 border border-red-200 shrink-0"
                title="Ví hiện đang tạm khóa chi tiêu và quy đổi"
              >
                <Snowflake className="w-2.5 h-2.5" aria-hidden="true" />
                Tạm khóa
              </span>
            )}
          </div>

          <button
            type="button"
            onClick={() => refreshWallet()}
            disabled={isLoading}
            className="p-1 rounded-md text-slate-400 hover:text-orange-600 hover:bg-white/80 disabled:opacity-50 transition-colors cursor-pointer"
            title="Làm mới số dư ví"
            aria-label="Làm mới số dư ví"
          >
            <RefreshCw
              className={`w-3.5 h-3.5 ${isLoading ? "animate-spin text-orange-500" : ""}`}
              aria-hidden="true"
            />
          </button>
        </div>

        {/* Initial Loading Skeleton */}
        {isLoading && !hasLoadedOnce ? (
          <div className="grid grid-cols-2 gap-2" aria-busy="true" aria-label="Đang tải số dư ví">
            <div className="rounded-lg bg-white/90 border border-orange-100/70 p-2 space-y-1.5">
              <div className="h-3 w-14 bg-slate-200/80 rounded animate-pulse" />
              <div className="h-4 w-20 bg-slate-200 rounded animate-pulse" />
            </div>
            <div className="rounded-lg bg-white/90 border border-orange-100/70 p-2 space-y-1.5">
              <div className="h-3 w-14 bg-slate-200/80 rounded animate-pulse" />
              <div className="h-4 w-16 bg-slate-200 rounded animate-pulse" />
            </div>
          </div>
        ) : error && !hasLoadedOnce ? (
          /* Isolated Error State with Retry */
          <div className="flex items-center justify-between gap-2 rounded-lg bg-white/90 border border-red-100 px-2.5 py-2">
            <div className="flex items-center gap-1.5 min-w-0">
              <AlertCircle className="w-3.5 h-3.5 text-red-500 shrink-0" aria-hidden="true" />
              <span className="text-xs text-slate-600 truncate">
                Không thể tải số dư
              </span>
            </div>
            <button
              type="button"
              onClick={() => refreshWallet()}
              className="text-xs font-semibold text-orange-600 hover:text-orange-700 shrink-0 cursor-pointer"
            >
              Thử lại
            </button>
          </div>
        ) : (
          /* Two-Column Balance Display */
          <div className="grid grid-cols-2 gap-2">
            <div className="rounded-lg bg-white border border-orange-100/80 px-2.5 py-2 min-w-0">
              <p className="text-[11px] font-medium text-slate-500 leading-tight">
                Số dư tiền
              </p>
              <p
                className="text-sm font-bold text-slate-900 tabular-nums truncate mt-0.5"
                title={`${vndFormatter.format(creditBalance ?? 0)} ₫`}
              >
                {vndFormatter.format(creditBalance ?? 0)} ₫
              </p>
            </div>

            <div className="rounded-lg bg-white border border-orange-100/80 px-2.5 py-2 min-w-0">
              <p className="text-[11px] font-medium text-slate-500 leading-tight flex items-center gap-1">
                <Coins className="w-3 h-3 text-amber-500 shrink-0" aria-hidden="true" />
                <span>Điểm thưởng</span>
              </p>
              <p
                className="text-sm font-bold text-orange-600 tabular-nums truncate mt-0.5"
                title={`${pointFormatter.format(pointBalance ?? 0)} điểm`}
              >
                {pointFormatter.format(pointBalance ?? 0)} điểm
              </p>
            </div>
          </div>
        )}
      </div>
    </div>
  );
}
