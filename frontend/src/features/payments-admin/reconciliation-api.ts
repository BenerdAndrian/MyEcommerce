"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "@/lib/api/client";

// Đối soát thanh toán online (Admin): payment quá hạn / khoản thu đổi trả mà truy vấn cổng chưa kết luận được.
// Không có nút "hủy bất chấp": đơn chỉ bị hủy khi cổng xác nhận chưa thanh toán (cùng luật với worker).

export type ReconcileItem = {
  orderId: number;
  paymentId: number;
  afterSaleId: number | null;
  purpose: number;
  providerCode: string | null;
  amount: number;
  paymentExpiresAt: string | null;
  reconcileAttempts: number;
  lastReconcileResult: string | null;
  nextReconcileAt: string | null;
  reconcileReviewRequiredAt: string | null;
  pendingTransactionIds: number[];
};

const KEY = ["admin-payment-reconciliation"] as const;

export function useReconcileQueue(reviewOnly: boolean) {
  return useQuery({
    queryKey: [...KEY, reviewOnly],
    queryFn: async () =>
      ((await api.GET("/api/admin/payments/reconciliation", { params: { query: { reviewOnly } } })).data ??
        []) as unknown as ReconcileItem[],
  });
}

export type ReconcileOutcome = { text: string; tone: "success" | "warning" };

// Đơn: chạy luật quá hạn (đã trả → ghi nhận, chưa trả → hủy, chưa rõ → giữ). Khoản thu đổi trả: QueryDR khoản đó.
export function useReconcileNow() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (item: ReconcileItem): Promise<ReconcileOutcome> => {
      if (item.afterSaleId !== null) {
        const result = (
          await api.POST("/api/admin/payments/reconciliation/after-sale-payments/{paymentId}", {
            params: { path: { paymentId: item.paymentId } },
          })
        ).data as unknown as { outcome: string; reason: string };
        return outcomeText(result.outcome, result.reason);
      }
      const result = (
        await api.POST("/api/admin/payments/reconciliation/{orderId}", { params: { path: { orderId: item.orderId } } })
      ).data as unknown as { cancelled: boolean; unresolved: ReconcileItem | null };
      if (result.cancelled) return { tone: "success", text: "Cổng xác nhận chưa thanh toán → đơn đã hủy theo luật quá hạn." };
      if (result.unresolved)
        return { tone: "warning", text: `Cổng chưa kết luận: ${result.unresolved.lastReconcileResult ?? "chưa rõ"}. Giữ nguyên, thử lại sau.` };
      return { tone: "success", text: "Đã xử lý xong (đã thanh toán hoặc không còn cần đối soát)." };
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: KEY }),
  });
}

// PaymentReconcileOutcome của backend → câu cho Admin
export function outcomeText(outcome: string, reason: string): ReconcileOutcome {
  switch (outcome) {
    case "Paid":
      return { tone: "success", text: `Cổng xác nhận đã thanh toán — đã ghi nhận. ${reason}` };
    case "NotPaid":
      return { tone: "success", text: `Cổng xác nhận chưa thanh toán — giao dịch đã đóng, khách trả lại được. ${reason}` };
    default:
      return { tone: "warning", text: `Cổng chưa kết luận (${reason}). Giữ nguyên, thử lại sau.` };
  }
}
