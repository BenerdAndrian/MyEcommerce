"use client";

import { useEffect } from "react";
import { createLocalStore } from "@/lib/local-store";

// Số "mới thêm, chưa xem" trên biểu tượng header (giỏ hàng, yêu thích): tăng khi thêm thành công,
// về 0 khi người dùng mở trang đó. Lưu trên trình duyệt nên còn sau khi tải lại trang.
export type UnseenKey = "cart" | "wishlist";
type UnseenCounts = Partial<Record<UnseenKey, number>>;

const isCounts = (value: unknown): value is UnseenCounts =>
  typeof value === "object" && value !== null && !Array.isArray(value);

const unseen = createLocalStore<UnseenCounts>("unseen-badges", {}, isCounts);

export function bumpUnseen(key: UnseenKey, by = 1) {
  unseen.set((current) => ({ ...current, [key]: (current[key] ?? 0) + by }));
}

// Bỏ đi một mục chưa xem (vd. vừa bỏ yêu thích sản phẩm vừa thêm)
export function dropUnseen(key: UnseenKey, by = 1) {
  unseen.set((current) => ({ ...current, [key]: Math.max(0, (current[key] ?? 0) - by) }));
}

export function useUnseen(key: UnseenKey): number {
  return unseen.use()[key] ?? 0;
}

// Gọi ở trang đích (giỏ hàng / yêu thích): đã xem → xóa số
export function useMarkSeen(key: UnseenKey) {
  useEffect(() => {
    if ((unseen.get()[key] ?? 0) > 0) unseen.set((current) => ({ ...current, [key]: 0 }));
  }, [key]);
}
