"use client";

import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import type { Schemas } from "@/lib/api/client";
import { api } from "@/lib/api/client";

// Khoản hoàn tiền (Admin): api/admin/payment-refunds. Endpoint trả IActionResult → kiểu theo PaymentRefundDto của backend.

export type AdminRefund = {
  id: number;
  paymentId: number;
  orderId: number;
  afterSaleId: number | null;
  orderItemId: number | null;
  refundedQuantity: number | null;
  amount: number;
  productAmount: number;
  shippingAmount: number;
  otherAmount: number;
  currency: string;
  reason: number;
  status: number;
  providerReference: string | null;
  note: string | null;
  failureReason: string | null;
  createdAt: string;
  approvedAt: string | null;
  submittedAt: string | null;
  completedAt: string | null;
  providerCode: string | null;
  providerRequestId: string | null;
  recipientBankName: string | null;
  recipientAccountNumber: string | null;
  recipientAccountName: string | null;
  lastProviderResult: string | null;
  reviewRequiredAt: string | null;
};

export type RefundEvent = {
  id: number;
  fromStatus: number | null;
  toStatus: number;
  amount: number;
  currency: string;
  providerReference: string | null;
  note: string | null;
  occurredAt: string;
};

// Màn khác làm phát sinh / đổi khoản hoàn (kiểm hàng đổi / trả, ghi bù) làm mới danh sách theo khóa này
export const ADMIN_REFUNDS_KEY = ["admin-refunds"] as const;
const KEY = ADMIN_REFUNDS_KEY;
const MAX_TAKE = 200; // PaymentRefundService.MaxTake

// enabled: sổ hoàn tiền chỉ Admin đọc được (màn đổi / trả dùng chung với nhân viên kho)
export function useAdminRefunds(query: { status?: number; orderId?: number; afterSaleId?: number }, enabled = true) {
  return useQuery({
    queryKey: [...KEY, "list", query],
    enabled,
    queryFn: async () =>
      ((
        await api.GET("/api/admin/payment-refunds", {
          params: {
            query: {
              status: query.status as Schemas["PaymentRefundStatus"] | undefined,
              orderId: query.orderId,
              afterSaleId: query.afterSaleId,
              take: MAX_TAKE,
            },
          },
        })
      ).data ?? []) as unknown as AdminRefund[],
    placeholderData: keepPreviousData,
  });
}

export function useRefundEvents(refundId: number, enabled: boolean) {
  return useQuery({
    queryKey: [...KEY, "events", refundId],
    enabled,
    queryFn: async () =>
      ((await api.GET("/api/admin/payment-refunds/{refundId}/events", { params: { path: { refundId } } })).data ??
        []) as unknown as RefundEvent[],
  });
}

export type RefundAction =
  | { kind: "approve"; note: string | null }
  | { kind: "submit" }
  | { kind: "reconcile" }
  | { kind: "complete"; providerReference: string; note: string | null }
  | { kind: "fail"; reason: string }
  | { kind: "cancel"; note: string };

// Gửi cổng / đối soát gọi VNPay thật (sandbox ở dev); xác nhận hoàn tất cần mã tham chiếu của giao dịch hoàn
export function useRefundAction(refundId: number) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (action: RefundAction) => {
      const path = { refundId };
      switch (action.kind) {
        case "approve":
          return void (await api.POST("/api/admin/payment-refunds/{refundId}/approve", {
            params: { path },
            body: { note: action.note },
          }));
        case "submit":
          return void (await api.POST("/api/admin/payment-refunds/{refundId}/submit", { params: { path } }));
        case "reconcile":
          return void (await api.POST("/api/admin/payment-refunds/{refundId}/reconcile", { params: { path } }));
        case "complete":
          return void (await api.POST("/api/admin/payment-refunds/{refundId}/complete", {
            params: { path },
            body: { providerReference: action.providerReference, note: action.note },
          }));
        case "fail":
          return void (await api.POST("/api/admin/payment-refunds/{refundId}/fail", {
            params: { path },
            body: { reason: action.reason },
          }));
        case "cancel":
          return void (await api.POST("/api/admin/payment-refunds/{refundId}/cancel", {
            params: { path },
            body: { note: action.note },
          }));
      }
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: KEY }),
  });
}
