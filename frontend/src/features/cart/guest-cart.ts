"use client";

import { createLocalStore } from "@/lib/local-store";

// Giỏ hàng của khách CHƯA đăng nhập, lưu trên trình duyệt. Chỉ để xem / chỉnh số lượng;
// thanh toán cần đăng nhập, khi đó GuestSync chuyển các dòng này vào giỏ thật ở backend rồi xóa ở đây.
// Giá / tên / ảnh là bản chụp lúc thêm (hiển thị tạm); giá thật luôn do backend tính lại sau khi đăng nhập.
export type GuestCartItem = {
  productVariantId: number;
  productId: number;
  productName: string;
  imageUrl: string | null;
  price: number;
  quantity: number;
  // Nhãn tùy chọn đã chọn, vd. "Dung tích: 6L"
  options: string[];
};

const isGuestCart = (value: unknown): value is GuestCartItem[] =>
  Array.isArray(value) &&
  value.every(
    (item) =>
      typeof item === "object" &&
      item !== null &&
      typeof (item as GuestCartItem).productVariantId === "number" &&
      typeof (item as GuestCartItem).quantity === "number",
  );

export const guestCart = createLocalStore<GuestCartItem[]>("guest-cart", [], isGuestCart);

// Hàm thuần (có test): thêm cùng biến thể → cộng dồn số lượng
export function addGuestItem(items: GuestCartItem[], item: GuestCartItem): GuestCartItem[] {
  const existing = items.find((entry) => entry.productVariantId === item.productVariantId);
  if (!existing) return [...items, item];
  return items.map((entry) =>
    entry.productVariantId === item.productVariantId ? { ...entry, quantity: entry.quantity + item.quantity } : entry,
  );
}

export function setGuestQuantity(items: GuestCartItem[], productVariantId: number, quantity: number): GuestCartItem[] {
  return quantity <= 0
    ? items.filter((entry) => entry.productVariantId !== productVariantId)
    : items.map((entry) => (entry.productVariantId === productVariantId ? { ...entry, quantity } : entry));
}
