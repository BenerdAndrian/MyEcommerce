"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "@/lib/api/client";
import type { CartCalculation, CartItem } from "./types";

// Hook giỏ hàng: mọi lời gọi /api/Cart/* qua client có kiểu (đường dẫn + body theo OpenAPI).
// Kết quả của các endpoint này chưa có kiểu trong OpenAPI → ép về kiểu khai báo trong ./types.

export const CART_QUERY_KEY = ["cart"] as const;

export function useCart(enabled = true) {
  return useQuery({
    queryKey: CART_QUERY_KEY,
    enabled,
    queryFn: async () => ((await api.GET("/api/Cart")).data ?? []) as unknown as CartItem[],
  });
}

// Tính giá các dòng đã chọn (khuyến mại tự động); gọi lại mỗi khi danh sách chọn đổi
export function useCartCalculation(selectedIds: number[]) {
  return useQuery({
    queryKey: [...CART_QUERY_KEY, "calculation", [...selectedIds].sort((a, b) => a - b)],
    enabled: selectedIds.length > 0,
    queryFn: async () =>
      (await api.POST("/api/Cart/select", { body: { cartItemIds: selectedIds, implementations: [] } }))
        .data as unknown as CartCalculation,
  });
}

export function useUpdateCartQuantity() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async ({ cartItemId, quantity }: { cartItemId: number; quantity: number }) => {
      await api.PUT("/api/Cart/items/{cartItemId}", {
        params: { path: { cartItemId } },
        body: { quantity, implementations: [], selectedCartItemIds: [] },
      });
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: CART_QUERY_KEY }),
  });
}

export function useRemoveCartItem() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (cartItemId: number) => {
      await api.DELETE("/api/Cart/items/{cartItemId}", {
        params: { path: { cartItemId } },
        body: { selectedCartItemIds: [], implementations: [] },
      });
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: CART_QUERY_KEY }),
  });
}
