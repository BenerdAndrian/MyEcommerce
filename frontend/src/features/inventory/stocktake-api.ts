"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "@/lib/api/client";
import type { Stocktake, VarianceRow } from "./stocktake-rules";

// Kiểm kê: danh sách theo kho, chi tiết, lập phiếu (idempotency key), ghi số đếm, nộp, duyệt / không duyệt, hủy, báo cáo hao hụt.
const KEY = ["stocktakes"] as const;

export function useStocktakes(warehouseId: number | null, status?: number) {
  return useQuery({
    queryKey: [...KEY, "list", warehouseId, status],
    enabled: warehouseId !== null,
    queryFn: async () =>
      (
        await api.GET("/api/inventory/stocktakes", {
          params: { query: { warehouseId: warehouseId!, status: status as 0 | undefined } },
        })
      ).data as unknown as Stocktake[],
  });
}

export function useStocktake(id: number) {
  return useQuery({
    queryKey: [...KEY, "detail", id],
    queryFn: async () =>
      (await api.GET("/api/inventory/stocktakes/{id}", { params: { path: { id } } })).data as unknown as Stocktake,
  });
}

export function useVarianceReport(warehouseId: number | null, from: string, to: string) {
  return useQuery({
    queryKey: [...KEY, "variance", warehouseId, from, to],
    enabled: warehouseId !== null,
    queryFn: async () =>
      (
        await api.GET("/api/inventory/stocktakes/variance-report", {
          params: { query: { warehouseId: warehouseId!, from: `${from}T00:00:00Z`, to: `${to}T23:59:59Z` } },
        })
      ).data as unknown as VarianceRow[],
  });
}

export type StocktakeAction =
  | {
      kind: "create";
      warehouseId: number;
      scope: "all" | "category" | "variants";
      categoryId?: number;
      productVariantIds?: number[];
      note?: string;
      idempotencyKey: string;
    }
  | {
      kind: "counts";
      id: number;
      lines: {
        productVariantId: number;
        countedQuantity: number;
        lots?: { stockLotId: number; countedQuantity: number }[];
      }[];
    }
  | { kind: "submit" | "cancel"; id: number }
  | { kind: "approve"; id: number; note?: string; surplusExpiries?: { productVariantId: number; expiresAt: string }[] }
  | { kind: "reject"; id: number; note: string };

export function useStocktakeAction() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (action: StocktakeAction): Promise<Stocktake> => {
      const path = (id: number) => ({ params: { path: { id } } });
      const res = await (() => {
        switch (action.kind) {
          case "create":
            return api.POST("/api/inventory/stocktakes", {
              body: {
                warehouseId: action.warehouseId,
                allStocked: action.scope === "all",
                categoryId: action.scope === "category" ? action.categoryId : undefined,
                productVariantIds: action.scope === "variants" ? action.productVariantIds : undefined,
                note: action.note?.trim() || undefined,
                idempotencyKey: action.idempotencyKey,
              },
            });
          case "counts":
            return api.PUT("/api/inventory/stocktakes/{id}/counts", {
              ...path(action.id),
              body: { lines: action.lines },
            });
          case "submit":
            return api.POST("/api/inventory/stocktakes/{id}/submit", path(action.id));
          case "cancel":
            return api.POST("/api/inventory/stocktakes/{id}/cancel", path(action.id));
          case "approve":
            return api.POST("/api/inventory/stocktakes/{id}/approve", {
              ...path(action.id),
              body: { note: action.note?.trim() || undefined, surplusExpiries: action.surplusExpiries },
            });
          case "reject":
            return api.POST("/api/inventory/stocktakes/{id}/reject", {
              ...path(action.id),
              body: { note: action.note.trim() },
            });
        }
      })();
      return res.data as unknown as Stocktake;
    },
    onSettled: () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: KEY }),
        queryClient.invalidateQueries({ queryKey: ["admin-stock"] }),
      ]),
  });
}
