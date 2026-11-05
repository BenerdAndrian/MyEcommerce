"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "@/lib/api/client";
import { PRODUCTS_KEY } from "./product-admin-api";
import type { AttributeInput } from "./product-rules";
import type { AdminOption, AdminVariant } from "./variant-rules";

// Option + phiên bản của một sản phẩm (Admin). Mọi thay đổi tải lại cả option, phiên bản và sản phẩm (giá thấp / cao nhất đổi theo).
const optionsKey = (productId: number) => ["admin-product-options", productId] as const;
const variantsKey = (productId: number) => ["admin-product-variants", productId] as const;

export function useProductOptions(productId: number) {
  return useQuery({
    queryKey: optionsKey(productId),
    queryFn: async () =>
      ((await api.GET("/api/ProductOption", { params: { query: { productID: productId } } })).data ??
        []) as unknown as AdminOption[],
  });
}

export function useProductVariants(productId: number) {
  return useQuery({
    queryKey: variantsKey(productId),
    queryFn: async () =>
      ((await api.GET("/api/products/productVariant/{productId}", { params: { path: { productId } } })).data ??
        []) as unknown as AdminVariant[],
  });
}

export type VariantAction =
  | { kind: "addOption"; name: string; values: string[]; valueForExistingVariants: string | null }
  | { kind: "deleteOption"; optionId: number }
  | { kind: "addValue"; optionId: number; value: string }
  | { kind: "deleteValue"; valueId: number }
  | {
      kind: "generate";
      optionValueIds: number[];
      price: number;
      skuPrefix: string | null;
      attributes: AttributeInput[];
    }
  | { kind: "createDefault"; price: number; sku: string | null; attributes: AttributeInput[] }
  | { kind: "updateVariant"; variantId: number; sku: string; barcode: string; price: number; optionValueIds: number[] }
  | { kind: "setVariantActive"; variantId: number; active: boolean }
  | { kind: "deleteVariant"; variantId: number };

export type GenerateResult = { created: AdminVariant[]; skippedExisting: number };

export function useVariantAction(productId: number) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (action: VariantAction): Promise<GenerateResult | void> => {
      switch (action.kind) {
        case "addOption":
          await api.POST("/api/ProductOption/{productID}", {
            params: { path: { productID: productId } },
            body: {
              name: action.name,
              values: action.values,
              valueForExistingVariants: action.valueForExistingVariants,
            },
          });
          return;
        case "deleteOption":
          await api.DELETE("/api/ProductOption/{productOptionID}", {
            params: { path: { productOptionID: action.optionId } },
          });
          return;
        case "addValue":
          await api.POST("/api/product-options/{productOptionId}/values", {
            params: { path: { productOptionId: action.optionId } },
            body: { productOptionID: action.optionId, value: action.value },
          });
          return;
        case "deleteValue":
          await api.DELETE("/api/option-values/{id}", { params: { path: { id: action.valueId } } });
          return;
        case "generate":
          return (
            await api.POST("/api/products/{productId}/variants/generate", {
              params: { path: { productId } },
              // attributes: thông số cấp phiên bản cho mọi phiên bản mới (bắt buộc của danh mục phải có)
              body: {
                optionValueIds: action.optionValueIds,
                price: action.price,
                skuPrefix: action.skuPrefix,
                attributes: action.attributes,
              },
            })
          ).data as unknown as GenerateResult;
        case "createDefault":
          await api.POST("/api/products/{productId}/variants", {
            params: { path: { productId } },
            body: { sku: action.sku, price: action.price, optionValueIDs: [], attributes: action.attributes },
          });
          return;
        case "updateVariant":
          // Barcode "" = xóa mã (UpdateProductVariantDto)
          await api.PUT("/api/product-variants/{id}", {
            params: { path: { id: action.variantId } },
            body: {
              sku: action.sku,
              barcode: action.barcode,
              price: action.price,
              optionValueIDs: action.optionValueIds,
            },
          });
          return;
        case "setVariantActive":
          if (action.active)
            await api.PATCH("/api/product-variants/{id}/activate", { params: { path: { id: action.variantId } } });
          else await api.PATCH("/api/product-variants/{id}/deactivate", { params: { path: { id: action.variantId } } });
          return;
        case "deleteVariant":
          await api.DELETE("/api/product-variants/{id}", { params: { path: { id: action.variantId } } });
          return;
      }
    },
    onSuccess: () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: optionsKey(productId) }),
        queryClient.invalidateQueries({ queryKey: variantsKey(productId) }),
        queryClient.invalidateQueries({ queryKey: PRODUCTS_KEY }),
      ]),
  });
}
