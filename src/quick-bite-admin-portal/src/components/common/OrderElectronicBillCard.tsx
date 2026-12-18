import React, { useEffect, useState } from 'react';
import { Check, Clock, Copy, Download, FileText, Loader2 } from 'lucide-react';
import type { Order, OrderBillDto } from '../../types';
import { orderService } from '../../services/orderService';
import { toast } from '../../stores/toastStore';

interface OrderElectronicBillCardProps {
  order: Order;
  variant?: 'dark' | 'adaptive';
  onBillIssued?: (bill: OrderBillDto) => void;
}

/**
 * Displays electronic bill status, issuance trigger, and PDF download action for completed orders.
 */
export const OrderElectronicBillCard: React.FC<OrderElectronicBillCardProps> = ({
  order,
  variant = 'adaptive',
  onBillIssued,
}) => {
  const [issuing, setIssuing] = useState(false);
  const [downloading, setDownloading] = useState(false);
  const [copied, setCopied] = useState(false);
  const [issuedBill, setIssuedBill] = useState<OrderBillDto | null>(null);

  useEffect(() => {
    setIssuedBill(null);
    setCopied(false);
  }, [order.id]);

  const statusLower = (order.status || '').toLowerCase().trim();
  const isCompleted = statusLower === 'completed' || statusLower === 'delivered';
  if (!isCompleted) return null;

  const documentCode = issuedBill?.documentCode ?? order.quickSignDocumentCode ?? null;
  const billIssuedAt = issuedBill?.issuedAt ?? order.billIssuedAt ?? null;
  const billDownloadExpiresAt =
    issuedBill?.downloadExpiresAt ?? order.billDownloadExpiresAt ?? null;
  const isBillDownloadable =
    issuedBill?.isDownloadable ?? order.isBillDownloadable ?? true;
  const isBillEligible = Boolean(order.isBillEligible);

  const isDark = variant === 'dark';

  const formatDateTimeVi = (value?: string | null) => {
    if (!value) return '';
    try {
      return new Date(value).toLocaleString('vi-VN');
    } catch {
      return value;
    }
  };

  const handleIssueBill = async () => {
    setIssuing(true);
    try {
      const bill = await orderService.issueOrderBill(order.id);
      setIssuedBill(bill);
      toast.success('Xuất hóa đơn điện tử thành công');
      onBillIssued?.(bill);
    } catch {
      // Error toast is already handled by axiosClient interceptor
    } finally {
      setIssuing(false);
    }
  };

  const handleDownloadBill = async () => {
    setDownloading(true);
    try {
      await orderService.downloadOrderBill(order.id, order.orderCode);
    } catch {
      // Error toast is already handled by axiosClient interceptor
    } finally {
      setDownloading(false);
    }
  };

  const handleCopyCode = async (code: string) => {
    try {
      await navigator.clipboard.writeText(code);
      setCopied(true);
      toast.success('Đã sao chép mã hóa đơn');
      setTimeout(() => setCopied(false), 2000);
    } catch {
      toast.error('Không thể sao chép mã hóa đơn');
    }
  };

  const cardClass = isDark
    ? 'bg-slate-950/70 border border-slate-800 rounded-2xl p-4'
    : 'bg-slate-50 dark:bg-slate-800/40 border border-slate-200/80 dark:border-slate-800 rounded-2xl p-4';

  const headingClass = isDark
    ? 'text-xs font-bold text-slate-300 uppercase tracking-wider flex items-center gap-1.5'
    : 'text-xs font-bold text-slate-400 uppercase tracking-wider flex items-center gap-1.5';

  const titleClass = isDark
    ? 'text-xs font-bold text-slate-100'
    : 'text-xs font-bold text-slate-900 dark:text-slate-100';

  const mutedClass = isDark
    ? 'text-[11px] text-slate-400'
    : 'text-[11px] text-slate-500 dark:text-slate-400';

  const codeClass = isDark
    ? 'text-xs font-mono font-bold text-amber-300 bg-slate-900 px-2.5 py-1 rounded-lg border border-slate-700'
    : 'text-xs font-mono font-bold text-slate-900 dark:text-slate-100 bg-white dark:bg-slate-900 px-2.5 py-1 rounded-lg border border-slate-200 dark:border-slate-700';

  return (
    <div className="space-y-3">
      <h3 className={headingClass}>
        <FileText className="w-4 h-4 text-amber-400" />
        <span>Hóa đơn điện tử</span>
      </h3>

      <div className={cardClass}>
        {!documentCode ? (
          isBillEligible ? (
            <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-3">
              <div className="space-y-1">
                <p className={titleClass}>Xuất hóa đơn cho đơn hàng này</p>
                <p className={mutedClass}>
                  Lưu dưới dạng file PDF, có thể tải lại trong vòng 2 tháng.
                </p>
              </div>
              <button
                type="button"
                onClick={handleIssueBill}
                disabled={issuing}
                className="inline-flex items-center justify-center gap-1.5 px-4 py-2 rounded-xl bg-amber-500 hover:bg-amber-600 text-slate-950 text-xs font-bold transition-colors shrink-0 cursor-pointer disabled:opacity-60"
              >
                {issuing ? (
                  <>
                    <Loader2 className="w-3.5 h-3.5 animate-spin" />
                    <span>Đang xuất...</span>
                  </>
                ) : (
                  <>
                    <FileText className="w-3.5 h-3.5" />
                    <span>Xuất hóa đơn</span>
                  </>
                )}
              </button>
            </div>
          ) : (
            <div className="flex items-start gap-2.5">
              <Clock className="w-4 h-4 text-amber-400 shrink-0 mt-0.5" />
              <div className="space-y-0.5">
                <p className={titleClass}>Hóa đơn chưa sẵn sàng</p>
                <p className={mutedClass}>
                  {order.billEligibleAt
                    ? `Có thể xuất hóa đơn sau ${formatDateTimeVi(order.billEligibleAt)}.`
                    : 'Hóa đơn sẽ khả dụng sau 24 giờ kể từ khi giao hàng thành công.'}
                </p>
              </div>
            </div>
          )
        ) : (
          <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-3">
            <div className="space-y-1.5">
              <div className="flex items-center gap-2 flex-wrap">
                <span className={mutedClass}>Mã hóa đơn:</span>
                <code className={codeClass}>{documentCode}</code>
                <button
                  type="button"
                  onClick={() => handleCopyCode(documentCode)}
                  className="inline-flex items-center gap-1 text-[11px] font-semibold text-amber-500 hover:text-amber-400 px-2 py-1 rounded-lg bg-amber-500/10 transition-colors cursor-pointer"
                >
                  {copied ? (
                    <>
                      <Check className="w-3 h-3 text-emerald-400" />
                      <span className="text-emerald-400">Đã chép</span>
                    </>
                  ) : (
                    <>
                      <Copy className="w-3 h-3" />
                      <span>Sao chép</span>
                    </>
                  )}
                </button>
              </div>

              {(billIssuedAt || billDownloadExpiresAt) && (
                <p className={mutedClass}>
                  {billIssuedAt && <>Ngày xuất: {formatDateTimeVi(billIssuedAt)}</>}
                  {billIssuedAt && billDownloadExpiresAt && ' · '}
                  {billDownloadExpiresAt && (
                    <>Tải lại đến {formatDateTimeVi(billDownloadExpiresAt)}</>
                  )}
                </p>
              )}

              {isBillDownloadable === false && (
                <p className={mutedClass}>
                  Đã quá thời hạn 2 tháng tải lại file PDF.
                </p>
              )}
            </div>

            {isBillDownloadable !== false && (
              <button
                type="button"
                onClick={handleDownloadBill}
                disabled={downloading}
                className="inline-flex items-center justify-center gap-1.5 px-4 py-2 rounded-xl bg-emerald-600 hover:bg-emerald-500 text-white text-xs font-bold transition-colors shrink-0 cursor-pointer disabled:opacity-60"
              >
                {downloading ? (
                  <>
                    <Loader2 className="w-3.5 h-3.5 animate-spin" />
                    <span>Đang tải...</span>
                  </>
                ) : (
                  <>
                    <Download className="w-3.5 h-3.5" />
                    <span>Tải hóa đơn (PDF)</span>
                  </>
                )}
              </button>
            )}
          </div>
        )}
      </div>
    </div>
  );
};
