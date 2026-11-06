import { describe, expect, it } from "vitest";
import type { ProductOption, ProductVariant } from "./types";
import {
  imageIndexForVariant,
  initialSelection,
  isValueAvailable,
  resolveVariant,
  selectValue,
  variantLabel,
  variantStockState,
} from "./variant-selection";

// Giống dữ liệu backend: iPhone có Màu (1 Đen, 2 Xanh) × Dung lượng (3 128GB, 4 256GB), chỉ 2 tổ hợp được bán
const options: ProductOption[] = [
  {
    productOptionID: 1,
    name: "Màu sắc",
    sortOrder: 0,
    values: [
      { optionValueID: 1, value: "Đen", sortOrder: 0 },
      { optionValueID: 2, value: "Xanh", sortOrder: 1 },
    ],
  },
  {
    productOptionID: 2,
    name: "Dung lượng",
    sortOrder: 1,
    values: [
      { optionValueID: 3, value: "128GB", sortOrder: 0 },
      { optionValueID: 4, value: "256GB", sortOrder: 1 },
    ],
  },
];
const variant = (id: number, values: number[], price: number): ProductVariant => ({
  productVariantID: id,
  productID: 1,
  sku: `SKU-${id}`,
  price,
  soldQuantity: 0,
  optionValues: values,
  onStock: true,
  deliveryAvailable: true,
  pickupAvailable: false,
});
const variants = [variant(1, [1, 3], 18_990_000), variant(2, [2, 4], 20_990_000)];

describe("variant selection", () => {
  it("chọn đủ tùy chọn → đúng biến thể; tổ hợp không bán → null", () => {
    expect(resolveVariant(variants, options, { 1: 2, 2: 4 })?.productVariantID).toBe(2);
    expect(resolveVariant(variants, options, { 1: 1, 2: 4 })).toBeNull();
    expect(resolveVariant(variants, options, { 1: 1 })).toBeNull();
  });

  it("giá trị không có tổ hợp với lựa chọn hiện tại thì không chọn được", () => {
    expect(isValueAvailable(variants, { 1: 1, 2: 3 }, 2, 4)).toBe(false);
    expect(isValueAvailable(variants, { 1: 1, 2: 3 }, 1, 2)).toBe(false);
    expect(isValueAvailable(variants, { 1: 2 }, 2, 4)).toBe(true);
  });

  it("lựa chọn ban đầu theo biến thể mặc định, không có thì biến thể đầu", () => {
    expect(initialSelection(variants, options, 2)).toEqual({ 1: 2, 2: 4 });
    expect(initialSelection(variants, options, null)).toEqual({ 1: 1, 2: 3 });
  });

  it("bấm giá trị không có tổ hợp với lựa chọn hiện tại → nhảy sang biến thể bán được có giá trị đó", () => {
    expect(selectValue(variants, options, { 1: 1, 2: 3 }, 1, 2)).toEqual({ 1: 2, 2: 4 });
    expect(selectValue(variants, options, { 1: 2, 2: 4 }, 2, 4)).toEqual({ 1: 2, 2: 4 });
  });

  it("sản phẩm không có tùy chọn, một biến thể → chọn sẵn", () => {
    expect(resolveVariant([variants[0]], [], {})?.productVariantID).toBe(1);
  });
});

describe("variantLabel", () => {
  it("giá trị tùy chọn theo thứ tự nhóm, không có thì SKU", () => {
    const options = [
      {
        productOptionID: 2,
        name: "Dung lượng",
        sortOrder: 2,
        values: [{ optionValueID: 20, value: "256GB", sortOrder: 1 }],
      },
      { productOptionID: 1, name: "Màu", sortOrder: 1, values: [{ optionValueID: 10, value: "Xanh", sortOrder: 1 }] },
    ];
    const variant = {
      productVariantID: 1,
      productID: 1,
      sku: "SKU-1",
      price: 1,
      soldQuantity: 0,
      optionValues: [20, 10],
      onStock: true,
      deliveryAvailable: true,
      pickupAvailable: false,
    };
    expect(variantLabel(variant, options)).toBe("Xanh · 256GB");
    expect(variantLabel({ ...variant, optionValues: [] }, options)).toBe("SKU-1");
  });
});

describe("variantStockState", () => {
  it("hết hàng / giao được / giao được + nhận tại cửa hàng; không bao giờ chỉ nhận", () => {
    expect(variantStockState({ onStock: false, deliveryAvailable: false, pickupAvailable: true })).toBe("outOfStock");
    expect(variantStockState({ onStock: true, deliveryAvailable: false, pickupAvailable: true })).toBe("outOfStock");
    expect(variantStockState({ onStock: true, deliveryAvailable: true, pickupAvailable: false })).toBe("delivery");
    expect(variantStockState({ onStock: true, deliveryAvailable: true, pickupAvailable: true })).toBe("deliveryOrPickup");
  });
});

describe("imageIndexForVariant", () => {
  const images = [
    { productVariantId: null },
    { productVariantId: 7 },
    { productVariantId: 9 },
    { productVariantId: 7 },
  ];
  it("ảnh riêng đầu tiên của phiên bản; không có ảnh riêng hoặc chưa chọn → null (giữ ảnh đang xem)", () => {
    expect(imageIndexForVariant(images, 7)).toBe(1);
    expect(imageIndexForVariant(images, 9)).toBe(2);
    expect(imageIndexForVariant(images, 8)).toBeNull();
    expect(imageIndexForVariant(images, null)).toBeNull();
  });
});
