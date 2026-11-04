"use client";

import { createLocalStore } from "@/lib/local-store";
import type { WishlistItem } from "./wishlist-api";

// Danh sách yêu thích của khách CHƯA đăng nhập, lưu trên trình duyệt (cùng dạng WishlistItem của backend
// để trang Yêu thích hiển thị chung). Đăng nhập → GuestSync chuyển lên backend rồi xóa ở đây.
const isGuestWishlist = (value: unknown): value is WishlistItem[] =>
  Array.isArray(value) &&
  value.every((item) => typeof item === "object" && item !== null && typeof (item as WishlistItem).productId === "number");

export const guestWishlist = createLocalStore<WishlistItem[]>("guest-wishlist", [], isGuestWishlist);

// Hàm thuần: bật / tắt một sản phẩm trong danh sách
export function toggleGuestWishlist(items: WishlistItem[], item: WishlistItem): WishlistItem[] {
  return items.some((entry) => entry.productId === item.productId)
    ? items.filter((entry) => entry.productId !== item.productId)
    : [...items, item];
}
