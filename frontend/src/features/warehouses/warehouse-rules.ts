import type { AdminWarehouse } from "./warehouse-api";

// Luật hiển thị của form kho (hàm thuần, có test). Backend vẫn kiểm: kho phải có toạ độ, đổi địa chỉ cần token xem trước.

export type WarehouseAddress = { provinceId: number | null; wardId: number | null; addressDetail: string };

// Sửa kho mà địa chỉ đổi (hoặc kho cũ chưa có toạ độ) → phải tìm lại vị trí trước khi lưu
export function needsLocation(existing: AdminWarehouse | null, address: WarehouseAddress): boolean {
  if (!existing) return true;
  if (existing.latitude === null || existing.longitude === null) return true;
  return (
    existing.provinceId !== address.provinceId ||
    existing.wardId !== address.wardId ||
    existing.addressDetail.trim() !== address.addressDetail.trim()
  );
}

// Ô toạ độ tự nhập (khi vị trí gợi ý chưa đúng): "10.77, 106.70" hoặc hai ô riêng; ngoài phạm vi → null
export function parseCoordinate(text: string, kind: "lat" | "lng"): number | null {
  const value = Number(text.trim().replace(",", "."));
  if (text.trim() === "" || !Number.isFinite(value)) return null;
  const limit = kind === "lat" ? 90 : 180;
  return Math.abs(value) <= limit ? value : null;
}

// SĐT liên hệ của kho: cùng mẫu với CreateWarehouseDto (GHN cần để nhận hàng hoàn)
export const WAREHOUSE_PHONE = /^\+?[0-9]{8,15}$/;
