"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "@/lib/api/client";
import type { LowStockItem, ReorderPoint, Replenishment, Suggestion } from "./replenishment-rules";

// Yêu cầu bổ sung hàng + gợi ý, ngưỡng tồn, hàng sắp hết, công tắc cảnh báo của chính mình
const KEY = ["replenishment"] as const;
const LEVELS_KEY = ["stock-levels"] as const;

export function useReplenishments(query: { status?: number; warehouseId?: number }) {
  return useQuery({
    queryKey: [...KEY, "list", query],
    queryFn: async () =>
      (
        await api.GET("/api/inventory/replenishment-requests", {
          params: { query: { Status: query.status as 0 | undefined, WarehouseId: query.warehouseId, Take: 100 } },
        })
      ).data as unknown as Replenishment[],
  });
}

export function useReplenishment(id: number) {
  return useQuery({
    queryKey: [...KEY, "detail", id],
    queryFn: async () =>
      (await api.GET("/api/inventory/replenishment-requests/{id}", { params: { path: { id } } }))
        .data as unknown as Replenishment,
  });
}

export function useSuggestions(warehouseId: number | null) {
  return useQuery({
    queryKey: [...KEY, "suggestions", warehouseId],
    enabled: warehouseId !== null,
    queryFn: async () =>
      ((
        await api.GET("/api/inventory/replenishment-suggestions", {
          params: { query: { warehouseId: warehouseId! } },
        })
      ).data ?? []) as unknown as Suggestion[],
  });
}

type Lines = { productVariantId: number; quantity: number }[];

export type ReplenishmentAction =
  | { kind: "create"; warehouseId: number; reason: number; note?: string; lines: Lines }
  | { kind: "approve" | "reject" | "close"; id: number; note?: string }
  | { kind: "cancel"; id: number };

export function useReplenishmentAction() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (action: ReplenishmentAction): Promise<Replenishment> => {
      const note = action.kind !== "cancel" ? action.note?.trim() || undefined : undefined;
      const res = await (() => {
        switch (action.kind) {
          case "create":
            return api.POST("/api/inventory/replenishment-requests", {
              body: { warehouseId: action.warehouseId, reason: action.reason as 0, note, lines: action.lines },
            });
          case "approve":
            return api.POST("/api/inventory/replenishment-requests/{id}/approve", {
              params: { path: { id: action.id } },
              body: { note },
            });
          case "reject":
            return api.POST("/api/inventory/replenishment-requests/{id}/reject", {
              params: { path: { id: action.id } },
              body: { note },
            });
          case "close":
            return api.POST("/api/inventory/replenishment-requests/{id}/close", {
              params: { path: { id: action.id } },
              body: { note },
            });
          case "cancel":
            return api.POST("/api/inventory/replenishment-requests/{id}/cancel", {
              params: { path: { id: action.id } },
            });
        }
      })();
      return res.data as unknown as Replenishment;
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: KEY }),
  });
}

export function useLowStock(warehouseId: number | null) {
  return useQuery({
    queryKey: [...LEVELS_KEY, "low", warehouseId],
    enabled: warehouseId !== null,
    queryFn: async () =>
      ((await api.GET("/api/inventory/low-stock", { params: { query: { warehouseId: warehouseId! } } })).data ??
        []) as unknown as LowStockItem[],
  });
}

export function useReorderPoints(warehouseId: number | null) {
  return useQuery({
    queryKey: [...LEVELS_KEY, "points", warehouseId],
    enabled: warehouseId !== null,
    queryFn: async () =>
      ((await api.GET("/api/inventory/reorder-points", { params: { query: { warehouseId: warehouseId! } } })).data ??
        []) as unknown as ReorderPoint[],
  });
}

export type ReorderPointAction =
  | { kind: "upsert"; warehouseId: number | null; productVariantId?: number; productId?: number; minQuantity: number }
  | { kind: "delete"; id: number };

export function useReorderPointAction() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (action: ReorderPointAction) => {
      if (action.kind === "delete") {
        await api.DELETE("/api/inventory/reorder-points/{id}", { params: { path: { id: action.id } } });
        return;
      }
      await api.PUT("/api/inventory/reorder-points", {
        body: {
          warehouseId: action.warehouseId,
          productVariantId: action.productVariantId ?? null,
          productId: action.productId ?? null,
          minQuantity: action.minQuantity,
        },
      });
    },
    // Ngưỡng đổi → danh sách hàng sắp hết + gợi ý bổ sung đổi theo
    onSettled: () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: LEVELS_KEY }),
        queryClient.invalidateQueries({ queryKey: [...KEY, "suggestions"] }),
      ]),
  });
}

export function useMyLowStockAlerts() {
  return useQuery({
    queryKey: [...LEVELS_KEY, "alerts", "me"],
    queryFn: async () =>
      (await api.GET("/api/inventory/low-stock/alerts/me")).data as unknown as {
        enabled: boolean;
        systemEnabled: boolean;
      },
  });
}

export function useSetMyLowStockAlerts() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (enabled: boolean) => {
      await api.PUT("/api/inventory/low-stock/alerts/me", { body: { enabled, systemEnabled: false } });
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: [...LEVELS_KEY, "alerts"] }),
  });
}
