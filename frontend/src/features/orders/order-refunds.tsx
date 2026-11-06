"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import Link from "next/link";
import { useState } from "react";
import { StatusBadge, type StatusMap } from "@/components/common/data-display";
import { Button } from "@/components/ui/button";
import { Alert } from "@/components/ui/feedback";
import { Input, Label } from "@/components/ui/input";
import { api } from "@/lib/api/client";
import { errorMessage } from "@/lib/api/errors";
import { formatDateTime, formatMoney } from "@/lib/format";

// Khoản hoàn tiền của đơn (GET /api/Order/me/{id}/refunds). Khách chỉ cần biết: đang xử lý hay đã hoàn.
// Khoản phải chuyển khoản (đơn thanh toán khi nhận hàng…) mà chưa có tài khoản nhận → khách nhập ngay tại đây.
export type CustomerRefund = {
  refundId: number;
  afterSaleId: number | null;
  amount: number;
  currency: string;
  reason: number;
  status: number;
  createdAt: string;
  completedAt: string | null;
  needsBankAccount?: boolean;
  recipientMasked?: string | null;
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

export type RecipientInput = { bankName: string; accountNumber: string; accountName: string };

// Cùng luật với backend (RefundRecipientRules.Normalize); null = gửi được
export function recipientBlocker(input: RecipientInput): string | null {
  const number = input.accountNumber.replace(/\s/g, "");
  if (!input.bankName.trim() || !number || !input.accountName.trim())
    return "Nhập ngân hàng, số tài khoản và tên chủ tài khoản.";
  if (!/^\d{6,30}$/.test(number)) return "Số tài khoản chỉ gồm 6–30 chữ số.";
  if (input.bankName.trim().length > 100 || input.accountName.trim().length > 100)
    return "Tên ngân hàng / chủ tài khoản tối đa 100 ký tự.";
  return null;
}

const refundsKey = (orderId: number) => ["orders", orderId, "refunds"] as const;

export function useOrderRefunds(orderId: number) {
  return useQuery({
    queryKey: refundsKey(orderId),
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
          <li key={refund.refundId} className="space-y-3 p-4 text-sm">
            <div className="flex flex-wrap items-center justify-between gap-3">
              <span className="space-y-0.5">
                <span className="block font-semibold">
                  {refundReasonLabel(refund.reason)}
                  {refund.afterSaleId && refund.afterSaleId !== afterSaleId ? (
                    <>
                      {" · "}
                      <Link href={`/account/returns/${refund.afterSaleId}`} className="underline-offset-4 hover:underline">
                        Yêu cầu #{refund.afterSaleId}
                      </Link>
                    </>
                  ) : null}
                </span>
                <span className="block text-muted-foreground">
                  {refund.completedAt
                    ? `Đã hoàn lúc ${formatDateTime(refund.completedAt)}`
                    : `Ghi nhận ${formatDateTime(refund.createdAt)}`}
                  {refund.recipientMasked ? ` · chuyển về ${refund.recipientMasked}` : ""}
                </span>
              </span>
              <span className="flex items-center gap-2">
                <span className="font-bold tabular-nums">{formatMoney(refund.amount, refund.currency)}</span>
                <StatusBadge value={refund.status} map={REFUND_STATUS} />
              </span>
            </div>
            {refund.needsBankAccount ? <RecipientForm orderId={orderId} refundId={refund.refundId} /> : null}
          </li>
        ))}
      </ul>
      <p className="text-xs text-muted-foreground">
        Tiền hoàn về phương thức bạn đã thanh toán; đơn trả khi nhận hàng được hoàn bằng chuyển khoản. Thời gian về tài khoản tùy ngân hàng.
      </p>
    </section>
  );
}

function RecipientForm({ orderId, refundId }: { orderId: number; refundId: number }) {
  const queryClient = useQueryClient();
  const [input, setInput] = useState<RecipientInput>({ bankName: "", accountNumber: "", accountName: "" });
  const [error, setError] = useState<string | null>(null);
  const save = useMutation({
    mutationFn: async () => {
      const { error } = await api.PUT("/api/Order/me/{orderId}/refunds/{refundId}/recipient", {
        params: { path: { orderId, refundId } },
        body: input,
      });
      if (error) throw error;
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: refundsKey(orderId) }),
    onError: (e) => setError(errorMessage(e)),
  });
  const id = `recipient-${refundId}`;

  return (
    <form
      className="space-y-2 rounded-xl bg-muted/50 p-3"
      onSubmit={(e) => {
        e.preventDefault();
        const blocker = recipientBlocker(input);
        setError(blocker);
        if (!blocker) save.mutate();
      }}
    >
      <Alert tone="warning" title="Nhập tài khoản để nhận tiền hoàn (đơn trả khi nhận hàng được hoàn bằng chuyển khoản)." />
      {error ? <Alert tone="danger" title={error} /> : null}
      <div className="grid gap-2 sm:grid-cols-3">
        <div className="space-y-1">
          <Label htmlFor={`${id}-bank`}>Ngân hàng</Label>
          <Input id={`${id}-bank`} maxLength={100} value={input.bankName} onChange={(e) => setInput({ ...input, bankName: e.target.value })} />
        </div>
        <div className="space-y-1">
          <Label htmlFor={`${id}-number`}>Số tài khoản</Label>
          <Input id={`${id}-number`} inputMode="numeric" maxLength={34} value={input.accountNumber} onChange={(e) => setInput({ ...input, accountNumber: e.target.value })} />
        </div>
        <div className="space-y-1">
          <Label htmlFor={`${id}-name`}>Tên chủ tài khoản</Label>
          <Input id={`${id}-name`} maxLength={100} value={input.accountName} onChange={(e) => setInput({ ...input, accountName: e.target.value })} />
        </div>
      </div>
      <Button type="submit" size="sm" loading={save.isPending}>
        Lưu tài khoản nhận
      </Button>
    </form>
  );
}
