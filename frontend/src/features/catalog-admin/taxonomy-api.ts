"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import type { PagedResult } from "@/features/catalog/types";
import { api } from "@/lib/api/client";

// API quản trị danh mục / thương hiệu / tag (Admin). Đọc qua BFF có token Admin nên thấy cả bản ghi đang tắt.
// Storefront đọc công khai có cache phía server (catalog-api.ts) → thay đổi hiện ở cửa hàng sau khi cache hết hạn.

export type AdminCategory = {
  categoryID: number;
  categoryName: string;
  categoryDescription: string;
  imageUrl: string | null;
};

export type AdminBrand = {
  id: number;
  name: string;
  description: string | null;
  logoUrl: string | null;
  websiteUrl: string | null;
  productCount: number;
  isActive: boolean;
  createdAt: string;
};

export type AdminTag = {
  tagId: number;
  tagCode: string;
  title: string | null;
  description: string;
  slug: string;
  isActive: boolean;
  createdAt: string;
};

const KEYS = {
  categories: ["admin-categories"] as const,
  brands: ["admin-brands"] as const,
  tags: ["admin-tags"] as const,
};

const blankToNull = (value: string | undefined) => (value?.trim() ? value.trim() : null);

// ---------- Danh mục
export function useAdminCategories() {
  return useQuery({
    queryKey: KEYS.categories,
    queryFn: async () => (await api.GET("/api/Category")).data as unknown as AdminCategory[],
  });
}

export type CategoryInput = { categoryName: string; categoryDescription: string };

export function useCategoryMutations() {
  const queryClient = useQueryClient();
  const refresh = () => queryClient.invalidateQueries({ queryKey: KEYS.categories });
  return {
    save: useMutation({
      // Tạo mới trả về danh mục vừa tạo (form tạo sản phẩm chọn luôn); sửa trả về undefined
      mutationFn: async ({ id, input }: { id: number | null; input: CategoryInput }) => {
        if (id === null) return (await api.POST("/api/Category", { body: input })).data as unknown as AdminCategory;
        await api.PUT("/api/Category/{id}", { params: { path: { id } }, body: input });
      },
      onSuccess: refresh,
    }),
    remove: useMutation({
      mutationFn: async (id: number) => {
        await api.DELETE("/api/Category/{id}", { params: { path: { id } } });
      },
      onSuccess: refresh,
    }),
  };
}

// ---------- Thương hiệu
export function useAdminBrands(query: { search?: string; page: number }) {
  return useQuery({
    queryKey: [...KEYS.brands, query],
    queryFn: async () =>
      (
        await api.GET("/api/brands", {
          params: { query: { Search: query.search || undefined, Page: query.page, PageSize: 20, SortBy: "name" } },
        })
      ).data as unknown as PagedResult<AdminBrand>,
  });
}

export type BrandInput = { name: string; description: string; logoUrl: string; websiteUrl: string };

export function useBrandMutations() {
  const queryClient = useQueryClient();
  const refresh = () => queryClient.invalidateQueries({ queryKey: KEYS.brands });
  return {
    save: useMutation({
      mutationFn: async ({ id, input }: { id: number | null; input: BrandInput }) => {
        const body = {
          name: input.name,
          description: blankToNull(input.description),
          logoUrl: blankToNull(input.logoUrl),
          websiteUrl: blankToNull(input.websiteUrl),
        };
        if (id === null) return (await api.POST("/api/brands", { body })).data as unknown as AdminBrand;
        await api.PUT("/api/brands/{id}", { params: { path: { id } }, body });
      },
      onSuccess: refresh,
    }),
    remove: useMutation({
      mutationFn: async (id: number) => {
        await api.DELETE("/api/brands/{id}", { params: { path: { id } } });
      },
      onSuccess: refresh,
    }),
  };
}

// ---------- Tag
export function useAdminTags() {
  return useQuery({
    queryKey: KEYS.tags,
    queryFn: async () => (await api.GET("/api/tags")).data as unknown as AdminTag[],
  });
}

export type TagInput = { tagCode: string; title: string; description: string; slug: string };

export function useTagMutations() {
  const queryClient = useQueryClient();
  const refresh = () => queryClient.invalidateQueries({ queryKey: KEYS.tags });
  return {
    save: useMutation({
      mutationFn: async ({ id, input }: { id: number | null; input: TagInput }) => {
        const body = { ...input, title: blankToNull(input.title) };
        if (id === null) await api.POST("/api/tags", { body });
        else await api.PATCH("/api/tags/{id}", { params: { path: { id } }, body: { ...body, tagId: id } });
      },
      onSuccess: refresh,
    }),
    setActive: useMutation({
      mutationFn: async ({ id, active }: { id: number; active: boolean }) => {
        if (active) await api.PATCH("/api/tags/{id}/activate", { params: { path: { id } } });
        else await api.PATCH("/api/tags/{id}/deactivate", { params: { path: { id } } });
      },
      onSuccess: refresh,
    }),
    remove: useMutation({
      mutationFn: async (id: number) => {
        await api.DELETE("/api/tags/{id}", { params: { path: { id } } });
      },
      onSuccess: refresh,
    }),
  };
}
