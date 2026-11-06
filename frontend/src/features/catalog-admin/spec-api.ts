"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "@/lib/api/client";
import { PRODUCTS_KEY } from "./product-admin-api";
import type { AttributeInput, CategoryAttribute } from "./product-rules";

// Thông số kỹ thuật (thư viện), mẫu option, mẫu theo danh mục, thông số của sản phẩm (Admin)

export type Attribute = {
  attributeId: number;
  name: string;
  unit: string | null;
  dataType: CategoryAttribute["dataType"];
};

export type OptionTemplate = {
  templateId: number;
  name: string;
  sortOrder: number;
  values: { templateValueId: number; value: string; sortOrder: number }[];
};

export type CategoryTemplates = {
  categoryId: number;
  options: OptionTemplate[];
  attributes: CategoryAttribute[];
};

export type ProductAttribute = {
  productAttributeId: number;
  attributeId: number;
  attributeName: string;
  unit: string | null;
  dataType: CategoryAttribute["dataType"];
  valueString: string | null;
  valueDecimal: number | null;
  valueBool: boolean | null;
  valueInt: number | null;
  displayValue: string;
};

const ATTRIBUTES_KEY = ["admin-attributes"] as const;
const TEMPLATES_KEY = ["admin-option-templates"] as const;
const categoryTemplatesKey = (categoryId: number) => ["category-templates", categoryId] as const;
const productAttributesKey = (productId: number) => ["admin-product-attributes", productId] as const;

export function useAttributes() {
  return useQuery({
    queryKey: ATTRIBUTES_KEY,
    queryFn: async () => (await api.GET("/api/attributes")).data as unknown as Attribute[],
  });
}

export function useAttributeMutations() {
  const queryClient = useQueryClient();
  const refresh = () => queryClient.invalidateQueries({ queryKey: ATTRIBUTES_KEY });
  return {
    save: useMutation({
      mutationFn: async ({ id, input }: { id: number | null; input: Omit<Attribute, "attributeId"> }) => {
        // Tạo mới trả về thông số vừa tạo (form sản phẩm thêm luôn vào danh sách)
        if (id === null) return (await api.POST("/api/attributes", { body: input })).data as unknown as Attribute;
        await api.PUT("/api/attributes/{id}", { params: { path: { id } }, body: input });
      },
      onSuccess: refresh,
    }),
    remove: useMutation({
      mutationFn: async (id: number) => {
        await api.DELETE("/api/attributes/{id}", { params: { path: { id } } });
      },
      onSuccess: refresh,
    }),
  };
}

export function useOptionTemplates() {
  return useQuery({
    queryKey: TEMPLATES_KEY,
    queryFn: async () => (await api.GET("/api/admin/option-templates")).data as unknown as OptionTemplate[],
  });
}

export type TemplateAction =
  | { kind: "create"; name: string; values: string[] }
  | { kind: "delete"; templateId: number }
  | { kind: "addValue"; templateId: number; value: string }
  | { kind: "deleteValue"; valueId: number };

export function useTemplateAction() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (action: TemplateAction) => {
      switch (action.kind) {
        case "create":
          await api.POST("/api/admin/option-templates", { body: { name: action.name, values: action.values } });
          return;
        case "delete":
          await api.DELETE("/api/admin/option-templates/{id}", { params: { path: { id: action.templateId } } });
          return;
        case "addValue":
          await api.POST("/api/admin/option-templates/{id}/values", {
            params: { path: { id: action.templateId } },
            body: { value: action.value },
          });
          return;
        case "deleteValue":
          await api.DELETE("/api/admin/option-template-values/{valueId}", {
            params: { path: { valueId: action.valueId } },
          });
          return;
      }
    },
    // Mẫu của danh mục hiển thị tên / giá trị mẫu → tải lại cả hai
    onSuccess: () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: TEMPLATES_KEY }),
        queryClient.invalidateQueries({ queryKey: ["category-templates"] }),
      ]),
  });
}

export function useCategoryTemplateDetail(categoryId: number) {
  return useQuery({
    queryKey: categoryTemplatesKey(categoryId),
    queryFn: async () =>
      (await api.GET("/api/admin/categories/{categoryId}/templates", { params: { path: { categoryId } } }))
        .data as unknown as CategoryTemplates,
  });
}

export type CategoryAttributeInput = { attributeId: number; level: 0 | 1; isRequired: boolean };

export function useCategoryTemplateMutations(categoryId: number) {
  const queryClient = useQueryClient();
  const write = (data: CategoryTemplates) => queryClient.setQueryData(categoryTemplatesKey(categoryId), data);
  return {
    setOptions: useMutation({
      mutationFn: async (templateIds: number[]) =>
        (
          await api.PUT("/api/admin/categories/{categoryId}/option-templates", {
            params: { path: { categoryId } },
            body: templateIds,
          })
        ).data as unknown as CategoryTemplates,
      onSuccess: write,
    }),
    // Thứ tự trong danh sách = thứ tự hiển thị
    setAttributes: useMutation({
      mutationFn: async (attributes: CategoryAttributeInput[]) =>
        (
          await api.PUT("/api/admin/categories/{categoryId}/attributes", {
            params: { path: { categoryId } },
            body: attributes,
          })
        ).data as unknown as CategoryTemplates,
      onSuccess: write,
    }),
  };
}

export function useProductAttributes(productId: number) {
  return useQuery({
    queryKey: productAttributesKey(productId),
    queryFn: async () =>
      ((await api.GET("/api/products/{productId}/attributes", { params: { path: { productId } } })).data ??
        []) as unknown as ProductAttribute[],
  });
}

export type ProductAttributeAction =
  | { kind: "add"; input: AttributeInput }
  | { kind: "update"; id: number; input: Omit<AttributeInput, "attributeId"> }
  | { kind: "delete"; id: number };

export function useProductAttributeAction(productId: number) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (action: ProductAttributeAction) => {
      switch (action.kind) {
        case "add":
          await api.POST("/api/products/{productId}/attributes", {
            params: { path: { productId } },
            body: action.input,
          });
          return;
        case "update":
          await api.PUT("/api/products/{productId}/attributes/{id}", {
            params: { path: { productId, id: action.id } },
            body: action.input,
          });
          return;
        case "delete":
          await api.DELETE("/api/products/{productId}/attributes/{id}", {
            params: { path: { productId, id: action.id } },
          });
          return;
      }
    },
    onSuccess: () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: productAttributesKey(productId) }),
        queryClient.invalidateQueries({ queryKey: PRODUCTS_KEY }),
      ]),
  });
}

// ---- Thông số cấp phiên bản (vd dung lượng pin từng màu / cỡ): GET công khai, sửa / xóa chỉ Admin ----
export type VariantAttribute = Omit<ProductAttribute, "productAttributeId"> & {
  productVariantAttributeId: number;
  productVariantId: number;
};

const variantAttributesKey = (variantId: number) => ["admin-variant-attributes", variantId] as const;

export function useVariantAttributes(variantId: number | null) {
  return useQuery({
    queryKey: variantAttributesKey(variantId ?? 0),
    enabled: variantId !== null,
    queryFn: async () =>
      ((
        await api.GET("/api/product-variants/{productVariantId}/specifications", {
          params: { path: { productVariantId: variantId! } },
        })
      ).data ?? []) as unknown as VariantAttribute[],
  });
}

export function useVariantAttributeAction(variantId: number | null) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (action: ProductAttributeAction) => {
      switch (action.kind) {
        case "add":
          // Backend đặt tên trường là specificationId (= attributeId)
          await api.POST("/api/product-variants/{productVariantId}/specifications", {
            params: { path: { productVariantId: variantId! } },
            body: { ...action.input, specificationId: action.input.attributeId },
          });
          return;
        case "update":
          await api.PUT("/api/product-variant-specifications/{id}", {
            params: { path: { id: action.id } },
            body: action.input,
          });
          return;
        case "delete":
          await api.DELETE("/api/product-variant-specifications/{id}", { params: { path: { id: action.id } } });
          return;
      }
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: variantAttributesKey(variantId ?? 0) }),
  });
}
