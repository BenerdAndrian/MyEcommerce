"use client";

import { useQuery } from "@tanstack/react-query";
import Link from "next/link";
import { StatusBadge, type StatusMap } from "@/components/common/data-display";
import { api } from "@/lib/api/client";
import { formatDateTime, formatMoney } from "@/lib/format";

// Khoản hoàn tiền của đơn (GET /api/Order/me/{id}/refunds, chỉ đọc). Khách chỉ cần biết: đang xử lý hay đã hoàn.
export type CustomerRefund = {
  refundId: number;
  afterSaleId: number | null;
  amount: number;
  currency: string;
  reason: number;
  status: number;
  createdAt: string;
  completedAt: string | null;
};

// PaymentRefundStatus: 0 Pending, 1 Completed, 2 Approved, 3 SubmittedToProvider, 4 ProviderAccepted, 5 Failed (6 Cancelled không trả về)
export const REFUND_STATUS: StatusMap<number> = {
  0: { label: "Đang xử lý", tone: "info" },
  1: { label: "Đã hoàn", tone: "success" },
  2: { label: "Đang xử lý", tone: "info" },
  3: { label: "Đang chuyển tiền", tone: "info" },
  4: { label: "Đang chuyển tiền", tone: "info" },
  5: { label: "Đang xử lý lại", tone: "warning" },
};

// PaymentRefundReason (phần liên quan tới đơn online)
const REFUND_REASON: Record<number, string> = {
  0: "Hủy đơn đã thanh toán",
  1: "Tiền về sau khi đơn đã hủy",
  2: "Thanh toán trùng",
  3: "Số tiền thanh toán cũ",
  4: "Trả hàng",
  5: "Chênh lệch đổi hàng",
  6: "Phí dịch vụ kèm theo",
  11: "Giao hàng không thành công",
  12: "Hoàn phí gửi trả đã trả trước",
  13: "Phí gửi hàng đổi trả dư",
};

export function refundReasonLabel(reason: number): string {
  return REFUND_REASON[reason] ?? "Hoàn tiền";
}

export function useOrderRefunds(orderId: number) {
  return useQuery({
    queryKey: ["orders", orderId, "refunds"],
    queryFn: async () =>
      ((await api.GET("/api/Order/me/{orderId}/refunds", { params: { path: { orderId } } })).data ??
        []) as unknown as CustomerRefund[],
  });
}

// Khoản hoàn của một yêu cầu đổi / trả (trang chi tiết yêu cầu) hoặc cả đơn (afterSaleId bỏ trống)
export function refundsFor(refunds: readonly CustomerRefund[], afterSaleId?: number): CustomerRefund[] {
  return afterSaleId === undefined ? [...refunds] : refunds.filter((refund) => refund.afterSaleId === afterSaleId);
}

// Dùng ở chi tiết đơn (mọi khoản) và chi tiết yêu cầu đổi / trả (chỉ khoản của yêu cầu đó, không lặp link về chính nó)
export function OrderRefunds({ orderId, afterSaleId }: { orderId: number; afterSaleId?: number }) {
  const refunds = useOrderRefunds(orderId);
  const list = refundsFor(refunds.data ?? [], afterSaleId);
  if (list.length === 0) return null;

  return (
    <section className="space-y-3">
      <h2 className="text-lg font-semibold">Hoàn tiền</h2>
      <ul className="divide-y divide-border rounded-2xl border border-border bg-card">
        {list.map((refund) => (
          <li key={refund.refundId} className="flex flex-wrap items-center justify-between gap-3 p-4 text-sm">
            <span className="space-y-0.5">
              <span className="block font-semibold">
                {refundReasonLabel(refund.reason)}
                {refund.afterSaleId && refund.afterSaleId !== afterSaleId ? (
                  <>
                    {" · "}
                    <Link
                      href={`/account/returns/${refund.afterSaleId}`}
                      className="underline-offset-4 hover:underline"
                    >
                      Yêu cầu #{refund.afterSaleId}
                    </Link>
                  </>
                ) : null}
              </span>
              <span className="block text-muted-foreground">
                {refund.completedAt
                  ? `Đã hoàn lúc ${formatDateTime(refund.completedAt)}`
                  : `Ghi nhận ${formatDateTime(refund.createdAt)}`}
              </span>
            </span>
            <span className="flex items-center gap-2">
              <span className="font-bold tabular-nums">{formatMoney(refund.amount, refund.currency)}</span>
              <StatusBadge value={refund.status} map={REFUND_STATUS} />
            </span>
          </li>
        ))}
      </ul>
      <p className="text-xs text-muted-foreground">
        Tiền hoàn về phương thức bạn đã thanh toán; thời gian về tài khoản tùy ngân hàng.
      </p>
    </section>
  );
}
