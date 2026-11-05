"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "@/lib/api/client";
import type { StockTransfer } from "./transfer-rules";
import type { TransferShipping } from "./transfer-shipping-rules";

// Điều chuyển kho: danh sách (lọc trạng thái / kho), chi tiết, tạo, duyệt / từ chối / hủy, xuất, nhận, xử lý chênh lệch.
// Vận chuyển qua hãng: useTransferShipping / useTransferShippingAction (panel vận đơn ở chi tiết phiếu).
const KEY = ["stock-transfers"] as const;

export function useTransfers(query: { status?: number; warehouseId?: number }) {
  return useQuery({
    queryKey: [...KEY, "list", query],
    queryFn: async () =>
      (
        await api.GET("/api/inventory/transfers", {
          params: { query: { Status: query.status as 0 | undefined, WarehouseId: query.warehouseId, Take: 100 } },
        })
      ).data as unknown as StockTransfer[],
  });
}

export function useTransfer(id: number) {
  return useQuery({
    queryKey: [...KEY, "detail", id],
    queryFn: async () =>
      (await api.GET("/api/inventory/transfers/{id}", { params: { path: { id } } })).data as unknown as StockTransfer,
  });
}

type Lines = { productVariantId: number; quantity: number }[];

export type TransferAction =
  // replenishmentRequestId: phiếu đáp ứng một yêu cầu bổ sung hàng đã duyệt (kho đến = kho xin)
  | {
      kind: "create";
      fromWarehouseId: number;
      toWarehouseId: number;
      reason?: string;
      lines: Lines;
      replenishmentRequestId?: number;
    }
  | { kind: "approve" | "reject" | "cancel"; id: number; note?: string }
  | { kind: "ship"; id: number; lines?: Lines; shippingNote?: string }
  | { kind: "receive"; id: number; lines: Lines; final: boolean; note?: string }
  | { kind: "resolve"; id: number; lines: { productVariantId: number; lostQuantity: number }[]; reason: string };

export function useTransferAction() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (action: TransferAction): Promise<StockTransfer> => {
      const note = (value?: string) => value?.trim() || undefined;
      const res = await (() => {
        switch (action.kind) {
          case "create":
            return api.POST("/api/inventory/transfers", {
              body: {
                fromWarehouseId: action.fromWarehouseId,
                toWarehouseId: action.toWarehouseId,
                reason: note(action.reason),
                lines: action.lines,
                replenishmentRequestId: action.replenishmentRequestId,
              },
            });
          case "approve":
            return api.POST("/api/inventory/transfers/{id}/approve", {
              params: { path: { id: action.id } },
              body: { note: note(action.note) },
            });
          case "reject":
            return api.POST("/api/inventory/transfers/{id}/reject", {
              params: { path: { id: action.id } },
              body: { note: note(action.note) },
            });
          case "cancel":
            return api.POST("/api/inventory/transfers/{id}/cancel", {
              params: { path: { id: action.id } },
              body: { note: note(action.note) },
            });
          case "ship":
            return api.POST("/api/inventory/transfers/{id}/ship", {
              params: { path: { id: action.id } },
              body: { lines: action.lines, shippingNote: note(action.shippingNote) },
            });
          case "receive":
            return api.POST("/api/inventory/transfers/{id}/receive", {
              params: { path: { id: action.id } },
              body: { lines: action.lines, final: action.final, note: note(action.note) },
            });
          case "resolve":
            return api.POST("/api/inventory/transfers/{id}/resolve", {
              params: { path: { id: action.id } },
              body: { lines: action.lines, reason: action.reason.trim() },
            });
        }
      })();
      return res.data as unknown as StockTransfer;
    },
    onSettled: () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: KEY }),
        queryClient.invalidateQueries({ queryKey: ["admin-stock"] }),
        // Phiếu gắn yêu cầu bổ sung → số "đang về" của yêu cầu đổi
        queryClient.invalidateQueries({ queryKey: ["replenishment"] }),
      ]),
  });
}

// ---- Vận đơn qua hãng (kho đi lấy giá → mua label; không mua = vận chuyển nội bộ) ----
export function useTransferShipping(id: number) {
  return useQuery({
    queryKey: [...KEY, "shipping", id],
    queryFn: async () =>
      (await api.GET("/api/inventory/transfers/{id}/shipping", { params: { path: { id } } }))
        .data as unknown as TransferShipping,
  });
}

export type TransferShippingAction =
  // Không gửi kiện = backend ước tính từ quy cách đóng gói của hàng
  | { kind: "rates"; parcels?: { weight: number; length: number; width: number; height: number }[] }
  // Mua label = tạo vận đơn thật ở hãng (có phí)
  | { kind: "buyLabel"; rateId: string }
  | { kind: "reconcile" }
  | { kind: "voidLabel" };

export function useTransferShippingAction(id: number) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (action: TransferShippingAction): Promise<TransferShipping> => {
      const path = { params: { path: { id } } };
      const res = await (() => {
        switch (action.kind) {
          case "rates":
            return api.POST("/api/inventory/transfers/{id}/shipping/rates", {
              ...path,
              body: { parcels: action.parcels ?? null },
            });
          case "buyLabel":
            return api.POST("/api/inventory/transfers/{id}/shipping/buy-label", {
              ...path,
              body: { rateId: action.rateId },
            });
          case "reconcile":
            return api.POST("/api/inventory/transfers/{id}/shipping/reconcile", path);
          case "voidLabel":
            return api.POST("/api/inventory/transfers/{id}/shipping/void-label", path);
        }
      })();
      return res.data as unknown as TransferShipping;
    },
    // Label đổi → nhật ký + trạng thái phiếu (hãng lấy hàng tự ghi xuất) cũng đổi
    onSettled: () => queryClient.invalidateQueries({ queryKey: KEY }),
  });
}
