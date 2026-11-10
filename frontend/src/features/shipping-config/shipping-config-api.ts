"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api, complete } from "@/lib/api/client";

// Cấu hình giao hàng (Admin): giới hạn kiện thường / cồng kềnh (mỗi lần lưu là một phiên bản mới),
// phương thức giao và hãng vận chuyển bật cho từng kho. Giá trị là cấu hình kinh doanh, không viết cứng ở frontend.

export type ParcelLimits = {
  maxParcelWeight: number;
  maxParcelLength: number;
  maxParcelWidth: number;
  maxParcelHeight: number;
  maxParcelDimensionSum: number;
};

export type OversizedLimits = {
  oversizedMaxWeight: number;
  oversizedMaxLength: number;
  oversizedMaxWidth: number;
  oversizedMaxHeight: number;
  oversizedMaxDimensionSum: number;
};

export type ShippingLimits = {
  parcelLimits: ParcelLimits | null;
  parcelLimitsUpdatedAt: string | null;
  oversizedLimits: OversizedLimits | null;
  oversizedLimitsUpdatedAt: string | null;
};

export type WarehouseMethod = {
  warehouseId: number;
  shippingMethodId: number;
  shippingMethodName: string;
  shipmentMethodType: number;
  isActive: boolean;
};

export type WarehouseProvider = {
  warehouseId: number;
  providerCode: string;
  providerName: string;
  isProviderActive: boolean;
  hasAdapter: boolean;
  isConfigured: boolean;
  isEnabled: boolean;
  externalShopId: string | null;
  updatedAt: string | null;
};

const LIMITS_KEY = ["shipping-limits"] as const;
const methodsKey = (warehouseId: number) => ["warehouse-methods", warehouseId] as const;
const providersKey = (warehouseId: number) => ["warehouse-providers", warehouseId] as const;

export function useShippingLimits() {
  return useQuery({
    queryKey: LIMITS_KEY,
    queryFn: async () => complete((await api.GET("/api/admin/shipping-config/limits")).data!) satisfies ShippingLimits,
  });
}

export function useSaveLimits() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (
      input: { kind: "parcel"; values: ParcelLimits } | { kind: "oversized"; values: OversizedLimits },
    ) => {
      if (input.kind === "parcel") await api.POST("/api/admin/shipping-config/parcel-limits", { body: input.values });
      else await api.POST("/api/admin/shipping-config/oversized-limits", { body: input.values });
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: LIMITS_KEY }),
  });
}

export function useWarehouseMethods(warehouseId: number) {
  return useQuery({
    queryKey: methodsKey(warehouseId),
    queryFn: async () =>
      (
        await api.GET("/api/admin/shipping-config/warehouses/{warehouseId}/methods", {
          params: { path: { warehouseId } },
        })
      ).data! satisfies WarehouseMethod[],
  });
}

export function useWarehouseProviders(warehouseId: number) {
  return useQuery({
    queryKey: providersKey(warehouseId),
    queryFn: async () =>
      (
        await api.GET("/api/admin/shipping-config/warehouses/{warehouseId}/providers", {
          params: { path: { warehouseId } },
        })
      ).data! satisfies WarehouseProvider[],
  });
}

export function useWarehouseShippingAction(warehouseId: number) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (
      input:
        | { kind: "method"; shippingMethodId: number; isActive: boolean }
        | { kind: "provider"; providerCode: string; isEnabled: boolean; externalShopId: string | null },
    ) => {
      if (input.kind === "method")
        await api.PUT("/api/admin/shipping-config/warehouses/{warehouseId}/methods/{shippingMethodId}", {
          params: { path: { warehouseId, shippingMethodId: input.shippingMethodId } },
          body: { isActive: input.isActive },
        });
      else
        await api.PUT("/api/admin/shipping-config/warehouses/{warehouseId}/providers/{providerCode}", {
          params: { path: { warehouseId, providerCode: input.providerCode } },
          body: { isEnabled: input.isEnabled, externalShopId: input.externalShopId },
        });
    },
    onSuccess: () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: methodsKey(warehouseId) }),
        queryClient.invalidateQueries({ queryKey: providersKey(warehouseId) }),
      ]),
  });
}
