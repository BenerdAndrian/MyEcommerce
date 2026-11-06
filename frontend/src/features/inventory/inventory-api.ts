"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api, type Schemas } from "@/lib/api/client";

// Tồn kho theo kho (Admin xem mọi kho; nhân viên kho chỉ kho được phân công) + nhập tay / điều chỉnh (Admin)

export type StockRow = {
  stockID: number;
  productVariantID: number;
  productVariantName: string; // SKU
  productId: number;
  productName: string;
  // Tên phiên bản theo giá trị tùy chọn ("Hải sản · Cấp 1"); null = sản phẩm một phiên bản
  variantLabel: string | null;
  warehouseID: number;
  warehouseName: string;
  onHand: number;
  reservedQuantity: number;
  available: number;
  expired: number;
  usableAvailable: number;
};

export type VariantLookup = {
  productVariantId: number;
  productId: number;
  productName: string;
  sku: string;
  barcode: string | null;
  isActive: boolean;
  optionValues: { optionName: string | null; optionValueName: string }[];
};

// Nguồn hàng nhập tay được (InventorySourceType). PO / mua nhanh / điều chuyển / chuyển đổi / sản xuất có phiếu riêng.
export const MANUAL_SOURCES = [
  { value: 2, label: "Tồn đầu kỳ" },
  { value: 3, label: "Hàng có sẵn" },
  { value: 4, label: "Được tặng" },
  { value: 5, label: "Hàng trả về" },
  { value: 7, label: "Khác (cần ghi chú)" },
] as const;
export const OTHER_SOURCE = 7;
// ReasonPurpose.InventoryAdjust + độ dài lý do (AdjustInventoryDto.Reason)
const ADJUST_PURPOSE = 5;
export const ADJUST_REASON_MAX = 100;

const stockKey = (warehouseId: number) => ["admin-stock", warehouseId] as const;

export function useWarehouseStock(warehouseId: number | null) {
  return useQuery({
    queryKey: stockKey(warehouseId ?? 0),
    enabled: warehouseId !== null,
    queryFn: async () =>
      (await api.GET("/api/Inventory/warehouses/{warehouseId}", { params: { path: { warehouseId: warehouseId! } } }))
        .data as unknown as StockRow[],
  });
}

// Nhân viên kho: tồn của mọi kho mình được phân công (backend tự lọc; không đọc được danh sách kho của Admin)
export function useMyStock(enabled: boolean) {
  return useQuery({
    queryKey: ["admin-stock", "mine"],
    enabled,
    queryFn: async () => ((await api.GET("/api/Inventory")).data ?? []) as unknown as StockRow[],
  });
}

// Tra hàng theo mã quét / mã vạch / SKU (một chỗ với màn đóng gói, nhận hàng PO)
export async function lookupVariant(code: string) {
  return (await api.GET("/api/warehouse/variants/lookup", { params: { query: { code } } }))
    .data as unknown as VariantLookup;
}

export function useAdjustReasons() {
  return useQuery({
    queryKey: ["reason-templates", ADJUST_PURPOSE],
    queryFn: async () =>
      (await api.GET("/api/reason-templates", { params: { query: { purpose: ADJUST_PURPOSE } } })).data as unknown as {
        reasonTemplateId: number;
        title: string;
      }[],
  });
}

export type StockAction =
  | {
      kind: "receive";
      variantId: number;
      quantity: number;
      sourceType: number;
      note: string | null;
      unitCost: number | null;
    }
  | { kind: "adjust"; variantId: number; delta: number; reasonTemplateId: number | null; reason: string | null };

export function useStockAction(warehouseId: number) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (action: StockAction) => {
      if (action.kind === "receive")
        await api.POST("/api/Inventory/receive", {
          body: {
            productVariantID: action.variantId,
            warehouseID: warehouseId,
            receivedProductQuantity: action.quantity,
            sourceType: action.sourceType as Schemas["InventorySourceType"],
            note: action.note,
            unitCost: action.unitCost,
          },
        });
      else
        await api.POST("/api/Inventory/adjust", {
          body: {
            productVariantID: action.variantId,
            warehouseID: warehouseId,
            adjustProductQuantity: action.delta,
            reasonTemplateId: action.reasonTemplateId,
            reason: action.reason,
          },
        });
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: stockKey(warehouseId) }),
  });
}

// ---- Trang chi tiết một dòng tồn: dòng tồn + các kho khác của cùng phiên bản + lịch sử nhập / xuất
export type StockMovement = {
  id: number;
  type: number;
  quantity: number;
  reason: string | null;
  orderId: number | null;
  sourceType: number;
  unitCost: number | null;
  stockTransferId: number | null;
  stocktakeId: number | null;
  stockWriteOffId: number | null;
  createdAt: string;
};

export function useStock(stockId: number) {
  return useQuery({
    queryKey: ["admin-stock", "row", stockId],
    queryFn: async () =>
      (await api.GET("/api/Inventory/{id}", { params: { path: { id: stockId } } })).data as unknown as StockRow,
  });
}

export function useVariantStocks(variantId: number | null) {
  return useQuery({
    queryKey: ["admin-stock", "variant", variantId ?? 0],
    enabled: variantId !== null,
    queryFn: async () =>
      ((await api.GET("/api/Inventory/variants/{variantId}", { params: { path: { variantId: variantId! } } })).data ??
        []) as unknown as StockRow[],
  });
}

export function useStockMovements(stockId: number, take: number) {
  return useQuery({
    queryKey: ["admin-stock", "movements", stockId, take],
    queryFn: async () =>
      ((
        await api.GET("/api/Inventory/{id}/movements", {
          params: { path: { id: stockId }, query: { take } },
        })
      ).data ?? []) as unknown as StockMovement[],
  });
}
