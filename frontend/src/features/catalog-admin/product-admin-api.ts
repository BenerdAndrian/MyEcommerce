"use client";

import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import type { PagedResult } from "@/features/catalog/types";
import { api } from "@/lib/api/client";
import type {
  AttributeInput,
  CategoryAttribute,
  ProductTypeValue,
  StockTrackingValue,
  toCreatePayload,
  toUpdatePayload,
} from "./product-rules";

// Sản phẩm như GET api/Product trả cho Admin (thấy cả sản phẩm ngừng bán, nguyên liệu)
export type AdminProduct = {
  productID: number;
  productName: string;
  primaryImageUrl: string | null;
  minPrice: number;
  maxPrice: number;
  categoryID: number;
  brandId: number | null;
  description: string;
  soldQuantity: number;
  onStock: boolean;
  isActive: boolean;
  productType: ProductTypeValue;
  stockTracking: StockTrackingValue;
  changeOfMindReturnable: boolean;
  defaultVariantId: number | null;
  // Chỉ có ở chi tiết: thông số cấp sản phẩm, displayValue đã kèm đơn vị ("6.1 inch", "Có")
  attributes?: { productAttributeId: number; attributeId: number; attributeName: string; displayValue: string }[] | null;
};

export type AdminProductQuery = {
  search?: string;
  categoryId?: number;
  brandId?: number;
  // "all" | "active" | "inactive"
  status: "all" | "active" | "inactive";
  page: number;
};

export type Warehouse = { warehouseID: number; warehouseName: string };

export const PRODUCTS_KEY = ["admin-products"] as const;

export function useAdminProducts(query: AdminProductQuery) {
  return useQuery({
    queryKey: [...PRODUCTS_KEY, "list", query],
    queryFn: async () =>
      (
        await api.GET("/api/Product", {
          params: {
            query: {
              Search: query.search || undefined,
              CategoryId: query.categoryId,
              BrandId: query.brandId,
              IsActive: query.status === "all" ? undefined : query.status === "active",
              CurrentPage: query.page,
              PageSize: 20,
            },
          },
        })
      ).data as unknown as PagedResult<AdminProduct>,
    placeholderData: keepPreviousData,
  });
}

export function useAdminProduct(productId: number) {
  return useQuery({
    queryKey: [...PRODUCTS_KEY, "detail", productId],
    queryFn: async () =>
      (await api.GET("/api/Product/{id}", { params: { path: { id: productId } } })).data as unknown as AdminProduct,
  });
}

export function useWarehouses() {
  return useQuery({
    queryKey: ["warehouses"],
    queryFn: async () => (await api.GET("/api/Warehouse")).data as unknown as Warehouse[],
    staleTime: 10 * 60_000,
  });
}

// Mẫu của danh mục: thông số (bắt buộc / tùy chọn) và mẫu option gợi ý
export function useCategoryTemplates(categoryId: number | null) {
  return useQuery({
    queryKey: ["category-templates", categoryId],
    enabled: categoryId !== null,
    queryFn: async () =>
      (await api.GET("/api/admin/categories/{categoryId}/templates", { params: { path: { categoryId: categoryId! } } }))
        .data as unknown as { categoryId: number; attributes: CategoryAttribute[] },
  });
}

export function useProductMutations() {
  const queryClient = useQueryClient();
  const refresh = () => queryClient.invalidateQueries({ queryKey: PRODUCTS_KEY });
  return {
    create: useMutation({
      mutationFn: async (input: ReturnType<typeof toCreatePayload> & { attributes: AttributeInput[] }) =>
        (await api.POST("/api/Product", { body: input })).data as unknown as AdminProduct,
      onSuccess: refresh,
    }),
    update: useMutation({
      mutationFn: async ({ id, input }: { id: number; input: ReturnType<typeof toUpdatePayload> }) =>
        (await api.PUT("/api/Product/{id}", { params: { path: { id } }, body: input })).data as unknown as AdminProduct,
      onSuccess: refresh,
    }),
    setActive: useMutation({
      mutationFn: async ({ id, active }: { id: number; active: boolean }) => {
        if (active) await api.PATCH("/api/Product/{id}/activate", { params: { path: { id } } });
        else await api.PATCH("/api/Product/{id}/deactivate", { params: { path: { id } } });
      },
      onSuccess: refresh,
    }),
    remove: useMutation({
      mutationFn: async (id: number) => {
        await api.DELETE("/api/Product/{id}", { params: { path: { id } } });
      },
      onSuccess: refresh,
    }),
  };
}
