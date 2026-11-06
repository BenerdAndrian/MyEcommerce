"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "@/lib/api/client";

// Thu hộ (COD) — Admin: kiện đã giao chờ hãng chuyển tiền / lệch tiền cần kiểm tra / đã nhận; xác nhận tay; mở lại COD cho khách.
// Hệ thống tự hỏi hãng (chỉ đọc) theo lịch; chỉ xác nhận tay khi hãng báo lệch hoặc không trả trạng thái (design/cod.md).

export const COD_STATES = [
  { value: 0, label: "Chờ tiền về" },
  { value: 1, label: "Cần kiểm tra" },
  { value: 2, label: "Đã nhận" },
] as const;
export type CodState = (typeof COD_STATES)[number]["value"];

export type CodParcel = {
  parcelId: number;
  orderId: number;
  trackingNumber: string | null;
  providerCode: string | null;
  codAmount: number;
  collectedAt: string | null;
  transferredAt: string | null;
  transferredAmount: number | null;
  reviewReason: string | null;
};

export type CodConfirmInput = { amount: string; reference: string; reason: string };

// Cùng giới hạn với backend (CodReconcileService.ConfirmManuallyAsync); null = gửi được
export function codConfirmBlocker(input: CodConfirmInput): string | null {
  const amount = Number(input.amount);
  if (!Number.isFinite(amount) || amount <= 0) return "Nhập số tiền thực nhận lớn hơn 0.";
  const reference = input.reference.trim();
  if (reference.length < 3 || reference.length > 100) return "Nhập mã phiên chuyển tiền / chứng từ của hãng (3–100 ký tự).";
  const reason = input.reason.trim();
  if (reason.length < 10 || reason.length > 500) return "Nhập lý do xác nhận tay (10–500 ký tự).";
  return null;
}

export type CodCustomerStatus = { userId: number; refusals: number; refusalLimit: number; blocked: boolean };

const KEY = ["admin-cod"] as const;

export function useCodParcels(state: CodState) {
  return useQuery({
    queryKey: [...KEY, "parcels", state],
    queryFn: async () =>
      ((await api.GET("/api/admin/cod/parcels", { params: { query: { state } } })).data ?? []) as unknown as CodParcel[],
  });
}

export function useConfirmCod() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async ({ parcelId, input }: { parcelId: number; input: CodConfirmInput }) => {
      const { error } = await api.POST("/api/admin/cod/parcels/{parcelId}/confirm", {
        params: { path: { parcelId } },
        body: { amount: Number(input.amount), reference: input.reference.trim(), reason: input.reason.trim() },
      });
      if (error) throw error;
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: KEY }),
  });
}

export function useCodCustomer(userId: number | null) {
  return useQuery({
    queryKey: [...KEY, "customer", userId],
    enabled: userId !== null,
    queryFn: async () =>
      (await api.GET("/api/admin/cod/customers/{userId}", { params: { path: { userId: userId! } } }))
        .data as unknown as CodCustomerStatus,
  });
}

export function useReopenCod() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async ({ userId, reason }: { userId: number; reason: string }) => {
      const { error } = await api.POST("/api/admin/cod/customers/{userId}/reset", {
        params: { path: { userId } },
        body: { reason: reason.trim() },
      });
      if (error) throw error;
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: KEY }),
  });
}
