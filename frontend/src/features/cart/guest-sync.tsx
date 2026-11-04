"use client";

import { useQueryClient } from "@tanstack/react-query";
import { useEffect, useRef } from "react";
import { useSession } from "@/features/auth/session-context";
import { guestWishlist } from "@/features/wishlist/guest-wishlist";
import { WISHLIST_QUERY_KEY } from "@/features/wishlist/wishlist-api";
import { api } from "@/lib/api/client";
import { ApiError } from "@/lib/api/errors";
import { hasRole } from "@/lib/auth/roles";
import { CART_QUERY_KEY } from "./cart-api";
import { guestCart } from "./guest-cart";

// Khách vừa đăng nhập (tài khoản khách hàng): chuyển giỏ + yêu thích đang lưu trên trình duyệt vào tài khoản.
// Dòng nào backend đã trả lời mới xóa khỏi trình duyệt → lỗi mạng giữa chừng không làm mất dữ liệu.
// Thêm trùng: giỏ cộng dồn số lượng (backend), yêu thích đã có thì backend từ chối → coi như xong.
export function GuestSync() {
  const { user } = useSession();
  const queryClient = useQueryClient();
  const running = useRef(false);
  const customerId = user && hasRole(user.roles, "Customer") ? user.id : null;

  useEffect(() => {
    if (customerId === null || running.current) return;
    const cartItems = guestCart.get();
    const wishlistItems = guestWishlist.get();
    if (cartItems.length === 0 && wishlistItems.length === 0) return;
    running.current = true;

    (async () => {
      for (const item of cartItems) {
        try {
          await api.POST("/api/Cart/items", { body: { productVariantId: item.productVariantId, quantity: item.quantity } });
        } catch (error) {
          // Lỗi mạng / máy chủ: giữ lại để lần sau thử tiếp. Lỗi nghiệp vụ (hết hàng, ngừng bán): bỏ dòng đó.
          if (!(error instanceof ApiError) || error.status >= 500) continue;
        }
        guestCart.set((current) => current.filter((entry) => entry.productVariantId !== item.productVariantId));
      }
      for (const item of wishlistItems) {
        await api.POST("/api/wishlist/items", { body: { productId: item.productId } }).catch(() => undefined);
        guestWishlist.set((current) => current.filter((entry) => entry.productId !== item.productId));
      }
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: CART_QUERY_KEY }),
        queryClient.invalidateQueries({ queryKey: WISHLIST_QUERY_KEY }),
      ]);
      running.current = false;
    })();
  }, [customerId, queryClient]);

  return null;
}
