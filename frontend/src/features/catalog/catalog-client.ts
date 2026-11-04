"use client";

import { useQuery } from "@tanstack/react-query";
import { api } from "@/lib/api/client";
import type { ProductOption, ProductVariant } from "./types";

// Phiên bản + tùy chọn của một sản phẩm, đọc phía client qua BFF (vd. chọn hàng đổi).
// Trang catalog đọc phía server (catalog-api.ts, có cache); hàm này cho màn hình đã đăng nhập.
export function useProductVariants(productId: number | null) {
  return useQuery({
    queryKey: ["product-variants", productId],
    enabled: productId !== null,
    queryFn: async () => {
      const [variants, options] = await Promise.all([
        api.GET("/api/products/productVariant/{productId}", { params: { path: { productId: productId! } } }),
        api.GET("/api/ProductOption", { params: { query: { productID: productId! } } }),
      ]);
      return {
        variants: (variants.data ?? []) as unknown as ProductVariant[],
        options: (options.data ?? []) as unknown as ProductOption[],
      };
    },
  });
}
