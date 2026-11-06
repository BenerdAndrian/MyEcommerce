import type { ProductOption, ProductVariant } from "./types";

// Chọn phiên bản theo tùy chọn (Màu sắc, Dung lượng…): mỗi biến thể của backend mang danh sách optionValues.
// Hàm thuần: dễ test, component chỉ gọi.

export type Selection = Record<number, number>; // productOptionID → optionValueID

// Biến thể khớp mọi giá trị đã chọn; chưa chọn đủ / không có tổ hợp → null
export function resolveVariant(
  variants: ProductVariant[],
  options: ProductOption[],
  selection: Selection,
): ProductVariant | null {
  if (options.length === 0) return variants.length === 1 ? variants[0] : null;
  const chosen = options.map((option) => selection[option.productOptionID]);
  if (chosen.some((value) => value === undefined)) return null;
  return variants.find((variant) => chosen.every((value) => variant.optionValues.includes(value!))) ?? null;
}

// Một giá trị có còn chọn được không, khi giữ nguyên các lựa chọn ở tùy chọn khác
export function isValueAvailable(
  variants: ProductVariant[],
  selection: Selection,
  optionId: number,
  valueId: number,
): boolean {
  const others = Object.entries(selection)
    .filter(([id]) => Number(id) !== optionId)
    .map(([, value]) => value);
  return variants.some(
    (variant) =>
      variant.optionValues.includes(valueId) && others.every((value) => variant.optionValues.includes(value)),
  );
}

// Lựa chọn ban đầu: theo biến thể mặc định (nếu có) hoặc biến thể đầu tiên, để giá hiện ngay
export function initialSelection(
  variants: ProductVariant[],
  options: ProductOption[],
  defaultVariantId: number | null,
): Selection {
  const start = variants.find((variant) => variant.productVariantID === defaultVariantId) ?? variants[0];
  return start ? selectionOf(start, options) : {};
}

function selectionOf(variant: ProductVariant, options: ProductOption[]): Selection {
  const selection: Selection = {};
  for (const option of options) {
    const value = option.values.find((item) => variant.optionValues.includes(item.optionValueID));
    if (value) selection[option.productOptionID] = value.optionValueID;
  }
  return selection;
}

// Khách bấm một giá trị: giữ các lựa chọn khác nếu tổ hợp có bán; nếu không thì nhảy sang biến thể gần nhất
// có giá trị đó (giữ được nhiều lựa chọn cũ nhất), để không rơi vào tổ hợp "không bán"
export function selectValue(
  variants: ProductVariant[],
  options: ProductOption[],
  selection: Selection,
  optionId: number,
  valueId: number,
): Selection {
  const next = { ...selection, [optionId]: valueId };
  if (resolveVariant(variants, options, next)) return next;
  const kept = (variant: ProductVariant) =>
    Object.values(selection).filter((value) => variant.optionValues.includes(value)).length;
  const best = variants
    .filter((variant) => variant.optionValues.includes(valueId))
    .sort((a, b) => kept(b) - kept(a))[0];
  return best ? selectionOf(best, options) : next;
}

// Trạng thái mua của phiên bản đang chọn. Bán online luôn giao tận nơi được (backend: hàng chỉ còn ở cửa hàng = hết hàng online);
// "deliveryOrPickup" = giao được và có thể chọn thêm nhận tại cửa hàng (shop bật).
export type VariantStockState = "delivery" | "deliveryOrPickup" | "outOfStock";

export function variantStockState(
  variant: Pick<ProductVariant, "onStock" | "deliveryAvailable" | "pickupAvailable">,
): VariantStockState {
  if (!variant.onStock || !variant.deliveryAvailable) return "outOfStock";
  return variant.pickupAvailable ? "deliveryOrPickup" : "delivery";
}

// Ảnh của phiên bản trong bộ ảnh (ảnh riêng đầu tiên); phiên bản không có ảnh riêng → null (giữ ảnh đang xem)
export function imageIndexForVariant(
  images: { productVariantId: number | null }[],
  variantId: number | null,
): number | null {
  if (variantId === null) return null;
  const index = images.findIndex((image) => image.productVariantId === variantId);
  return index >= 0 ? index : null;
}

// Tên phiên bản để hiển thị: giá trị tùy chọn theo thứ tự nhóm (vd. "Xanh · 256GB"); không có tùy chọn → SKU
export function variantLabel(variant: ProductVariant, options: ProductOption[]): string {
  const values = [...options]
    .sort((a, b) => a.sortOrder - b.sortOrder)
    .flatMap((option) => option.values.filter((value) => variant.optionValues.includes(value.optionValueID)))
    .map((value) => value.value);
  return values.length > 0 ? values.join(" · ") : variant.sku;
}
