"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "@/lib/api/client";
import type { AddOn, OverrideTarget, PackagingOverride, addOnPayload } from "./addon-rules";

// Add-on (Admin): gắn với một sản phẩm hoặc dùng chung cho cả danh mục; sản phẩm có thể tắt add-on chung của danh mục
const ADDONS_KEY = ["admin-addons"] as const;
const exclusionsKey = (productId: number) => ["admin-addon-exclusions", productId] as const;

export function useAddOns(filter: { productId?: number; categoryId?: number }) {
  return useQuery({
    queryKey: [...ADDONS_KEY, filter],
    queryFn: async () =>
      (
        await api.GET("/api/admin/addons", {
          params: { query: { productId: filter.productId, categoryId: filter.categoryId, includeInactive: true } },
        })
      ).data as unknown as AddOn[],
  });
}

export function useAddOnMutations() {
  const queryClient = useQueryClient();
  const refresh = () => queryClient.invalidateQueries({ queryKey: ADDONS_KEY });
  return {
    save: useMutation({
      mutationFn: async ({ id, input }: { id: number | null; input: ReturnType<typeof addOnPayload> }) => {
        if (id === null) await api.POST("/api/admin/addons", { body: input });
        else await api.PUT("/api/admin/addons/{id}", { params: { path: { id } }, body: input });
      },
      onSuccess: refresh,
    }),
    setActive: useMutation({
      mutationFn: async ({ id, active }: { id: number; active: boolean }) => {
        if (active) await api.PATCH("/api/admin/addons/{id}/activate", { params: { path: { id } } });
        else await api.PATCH("/api/admin/addons/{id}/deactivate", { params: { path: { id } } });
      },
      onSuccess: refresh,
    }),
    remove: useMutation({
      mutationFn: async (id: number) => {
        await api.DELETE("/api/admin/addons/{id}", { params: { path: { id } } });
      },
      onSuccess: refresh,
    }),
  };
}

export function useAddOnExclusions(productId: number) {
  const queryClient = useQueryClient();
  const query = useQuery({
    queryKey: exclusionsKey(productId),
    queryFn: async () =>
      (await api.GET("/api/admin/products/{productId}/addon-exclusions", { params: { path: { productId } } }))
        .data as unknown as { addOnId: number; name: string }[],
  });
  // PUT thay cả danh sách add-on của danh mục bị tắt cho sản phẩm này
  const set = useMutation({
    mutationFn: async (addOnIds: number[]) =>
      (
        await api.PUT("/api/admin/products/{productId}/addon-exclusions", {
          params: { path: { productId } },
          body: addOnIds,
        })
      ).data as unknown as { addOnId: number; name: string }[],
    onSuccess: (data) => queryClient.setQueryData(exclusionsKey(productId), data),
  });
  return { query, set };
}

// Quy cách ghi đè khi có add-on đóng gói (theo sản phẩm / phiên bản). GET trả mọi bản ghi của add-on.
const overridesKey = (addOnId: number) => ["admin-addon-overrides", addOnId] as const;

export function useAddOnPackagingOverrides(addOnId: number) {
  return useQuery({
    queryKey: overridesKey(addOnId),
    queryFn: async () =>
      (
        await api.GET("/api/admin/addons/{addOnId}/packaging-overrides", { params: { path: { addOnId } } })
      ).data as unknown as PackagingOverride[],
  });
}

export function useAddOnPackagingOverrideMutations(addOnId: number) {
  const queryClient = useQueryClient();
  const refresh = () => queryClient.invalidateQueries({ queryKey: overridesKey(addOnId) });
  return {
    save: useMutation({
      mutationFn: async ({
        target,
        body,
      }: {
        target: OverrideTarget;
        body: { weight: number; length: number; width: number; height: number };
      }) => {
        if (target.kind === "product")
          await api.PUT("/api/admin/addons/{addOnId}/packaging-overrides/products/{productId}", {
            params: { path: { addOnId, productId: target.id } },
            body,
          });
        else
          await api.PUT("/api/admin/addons/{addOnId}/packaging-overrides/variants/{productVariantId}", {
            params: { path: { addOnId, productVariantId: target.id } },
            body,
          });
      },
      onSuccess: refresh,
    }),
    remove: useMutation({
      mutationFn: async (target: OverrideTarget) => {
        if (target.kind === "product")
          await api.DELETE("/api/admin/addons/{addOnId}/packaging-overrides/products/{productId}", {
            params: { path: { addOnId, productId: target.id } },
          });
        else
          await api.DELETE("/api/admin/addons/{addOnId}/packaging-overrides/variants/{productVariantId}", {
            params: { path: { addOnId, productVariantId: target.id } },
          });
      },
      onSuccess: refresh,
    }),
  };
}
