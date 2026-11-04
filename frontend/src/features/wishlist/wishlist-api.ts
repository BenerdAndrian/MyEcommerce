"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useSession } from "@/features/auth/session-context";
import { api } from "@/lib/api/client";

// Sản phẩm yêu thích của người đang đăng nhập (GET /api/wishlist). Giá min / max theo các biến thể.
export type WishlistItem = {
  productId: number;
  productName: string;
  primaryImage: string | null;
  minPrice: number;
  maxPrice: number;
  description: string | null;
};

export const WISHLIST_QUERY_KEY = ["wishlist"] as const;

// Chưa đăng nhập → không gọi API (danh sách rỗng)
export function useWishlist() {
  const { user } = useSession();
  return useQuery({
    queryKey: WISHLIST_QUERY_KEY,
    queryFn: async () => (await api.GET("/api/wishlist")).data as unknown as WishlistItem[],
    enabled: user !== null,
  });
}

export function isInWishlist(items: WishlistItem[] | undefined, productId: number): boolean {
  return items?.some((item) => item.productId === productId) ?? false;
}

// Thêm / bỏ một sản phẩm. Thêm trùng → backend 400 nên giao diện luôn hỏi theo danh sách hiện tại.
export function useToggleWishlist() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async ({ productId, add }: { productId: number; add: boolean }) => {
      if (add) await api.POST("/api/wishlist/items", { body: { productId } });
      else await api.DELETE("/api/wishlist/items/{productId}", { params: { path: { productId } } });
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: WISHLIST_QUERY_KEY }),
  });
}
