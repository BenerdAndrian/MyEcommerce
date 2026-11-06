"use client";

import { createContext, useContext, useState } from "react";

// Phiên bản khách đang chọn trên trang sản phẩm, dùng chung giữa khối chọn phiên bản (PurchasePanel) và bộ ảnh
// (ProductGallery đổi sang ảnh riêng của phiên bản). Trang server tính sẵn phiên bản ban đầu → ảnh đúng ngay lần vẽ đầu.
type SelectedVariant = { variantId: number | null; setVariantId: (variantId: number | null) => void };

const SelectedVariantContext = createContext<SelectedVariant | null>(null);

export function SelectedVariantProvider({
  initialVariantId,
  children,
}: {
  initialVariantId: number | null;
  children: React.ReactNode;
}) {
  const [variantId, setVariantId] = useState(initialVariantId);
  return <SelectedVariantContext value={{ variantId, setVariantId }}>{children}</SelectedVariantContext>;
}

// Ngoài provider → null (component chạy như trước, không đồng bộ ảnh)
export function useSelectedVariant(): SelectedVariant | null {
  return useContext(SelectedVariantContext);
}
