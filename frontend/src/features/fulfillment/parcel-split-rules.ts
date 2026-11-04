// Tách / gộp kiện khi đóng gói (hàm thuần, có test). Backend kiểm lại: tách phải chọn ít nhất một món nhưng không được
// lấy hết hàng của kiện; gộp cần ≥ 2 kiện cùng loại (thường / cồng kềnh); tách lô cần chọn kiện và lô cũ phải còn kiện.

type ParcelLike = {
  parcelId: number;
  isOversized: boolean;
  items: { productVariantId: number; quantity: number }[];
};

// Số lượng chọn để chuyển sang kiện mới → body ParcelItems; lỗi tiếng Việt nếu không hợp lệ
export function splitParcelItems(
  parcel: ParcelLike,
  chosen: Record<number, number>,
): { items: { productVariantId: number; quantity: number }[] } | { error: string } {
  const items = parcel.items
    .map((item) => ({
      productVariantId: item.productVariantId,
      quantity: Math.min(item.quantity, Math.max(0, Math.floor(chosen[item.productVariantId] ?? 0))),
    }))
    .filter((item) => item.quantity > 0);
  if (items.length === 0) return { error: "Chọn số lượng cần chuyển sang kiện mới." };
  const total = parcel.items.reduce((sum, item) => sum + item.quantity, 0);
  const moved = items.reduce((sum, item) => sum + item.quantity, 0);
  if (moved >= total) return { error: "Không thể chuyển toàn bộ hàng: kiện cũ phải còn ít nhất một món." };
  return { items };
}

// Gộp các kiện đã chọn: ≥ 2 kiện, không trộn kiện thường với kiện cồng kềnh
export function mergeBlocker(parcels: ParcelLike[], selected: number[]): string | null {
  const chosen = parcels.filter((parcel) => selected.includes(parcel.parcelId));
  if (chosen.length < 2) return "Chọn ít nhất 2 kiện để gộp.";
  if (new Set(chosen.map((parcel) => parcel.isOversized)).size > 1) return "Không gộp kiện thường với kiện cồng kềnh.";
  return null;
}

// Chuyển nguyên các kiện đã chọn sang một lô giao riêng (vd. giao sớm phần có sẵn); lô cũ phải còn ít nhất một kiện
export function splitShipmentBody(
  parcels: ParcelLike[],
  selected: number[],
): { parcels: { parcelId: number; items: { productVariantId: number; quantity: number }[] }[] } | { error: string } {
  const chosen = parcels.filter((parcel) => selected.includes(parcel.parcelId));
  if (chosen.length === 0) return { error: "Chọn kiện cần tách sang lô giao riêng." };
  if (chosen.length === parcels.length) return { error: "Lô hiện tại phải còn ít nhất một kiện." };
  return {
    parcels: chosen.map((parcel) => ({
      parcelId: parcel.parcelId,
      items: parcel.items.map((item) => ({ productVariantId: item.productVariantId, quantity: item.quantity })),
    })),
  };
}
