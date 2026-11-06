import { describe, expect, it } from "vitest";
import {
  addableAttributes,
  attributesOfLevel,
  productFormSchema,
  attributeRawValue,
  toAttributeInputs,
  toAttributeValue,
  toCreatePayload,
  toUpdatePayload,
  withExtraAttributes,
  type ProductFormValues,
} from "./product-rules";

const base: ProductFormValues = {
  productName: "Áo thun",
  description: "",
  categoryId: "3",
  brandId: "",
  productType: "0",
  stockTracking: "0",
  changeOfMindReturnable: true,
  isActive: true,
  hasOptions: false,
  price: "150000",
  sku: "",
  barcode: "",
  stocks: [
    { warehouseId: 1, quantity: "10" },
    { warehouseId: 2, quantity: "" },
  ],
};

describe("productFormSchema", () => {
  it("needs a price for a product without options", () => {
    const result = productFormSchema.safeParse({ ...base, price: "" });
    expect(result.error?.issues.map((issue) => issue.path.join("."))).toEqual(["price"]);
  });

  it("does not need a price when variants come from options", () => {
    expect(productFormSchema.safeParse({ ...base, hasOptions: true, price: "" }).success).toBe(true);
  });

  it("rejects negative or fractional stock", () => {
    const result = productFormSchema.safeParse({ ...base, stocks: [{ warehouseId: 1, quantity: "1.5" }] });
    expect(result.error?.issues[0].path).toEqual(["stocks", 0, "quantity"]);
  });
});

describe("payloads", () => {
  it("sends the default variant and only warehouses with stock", () => {
    expect(toCreatePayload(base)).toMatchObject({
      categoryID: 3,
      brandId: null,
      price: 150000,
      sku: null,
      initialStocks: [{ warehouseId: 1, quantity: 10 }],
    });
  });

  it("sends no stock for made-to-order products or products with options", () => {
    expect(toCreatePayload({ ...base, stockTracking: "1" }).initialStocks).toEqual([]);
    expect(toCreatePayload({ ...base, hasOptions: true })).toMatchObject({ price: null, initialStocks: [] });
  });

  it("update payload never carries creation-only fields", () => {
    expect(Object.keys(toUpdatePayload(base))).not.toContain("price");
    expect(Object.keys(toUpdatePayload(base))).not.toContain("barcode");
  });

  it("sends the printed barcode for the default variant only", () => {
    expect(toCreatePayload({ ...base, barcode: " 8934563138165 " }).barcode).toBe("8934563138165");
    expect(toCreatePayload(base).barcode).toBeNull();
    expect(toCreatePayload({ ...base, hasOptions: true, barcode: "8934563138165" }).barcode).toBeNull();
  });
});

describe("withExtraAttributes", () => {
  const template = [
    {
      attributeId: 1,
      name: "Pin",
      unit: "mAh",
      dataType: 1 as const,
      level: 0 as const,
      isRequired: true,
      sortOrder: 4,
    },
    {
      attributeId: 2,
      name: "Màu",
      unit: null,
      dataType: 0 as const,
      level: 1 as const,
      isRequired: false,
      sortOrder: 1,
    },
  ];
  it("adds optional extras after the template of that level, without duplicates", () => {
    const extras = [
      { attributeId: 1, name: "Pin", unit: "mAh", dataType: 1 as const },
      { attributeId: 9, name: "Hương vị", unit: null, dataType: 0 as const },
    ];
    const product = withExtraAttributes(template, extras, 0);
    expect(product.map((item) => item.attributeId)).toEqual([1, 9]);
    expect(product[1]).toMatchObject({ level: 0, isRequired: false, sortOrder: 5 });
    expect(withExtraAttributes(template, extras, 1).map((item) => item.attributeId)).toEqual([2, 1, 9]);
    // Giá trị của thông số thêm đi qua cùng toAttributeInputs; bỏ trống thì không gửi, không báo lỗi
    expect(toAttributeInputs(product, { 1: "5000", 9: "" })).toEqual({
      inputs: [{ attributeId: 1, valueDecimal: 5000 }],
      errors: {},
    });
  });
});

describe("toAttributeInputs", () => {
  const attrs = [
    { attributeId: 1, name: "Chất liệu", unit: null, dataType: 0, level: 0, isRequired: true, sortOrder: 1 },
    { attributeId: 2, name: "Pin", unit: "mAh", dataType: 3, level: 0, isRequired: false, sortOrder: 2 },
    { attributeId: 3, name: "Màu", unit: null, dataType: 0, level: 1, isRequired: true, sortOrder: 3 },
    { attributeId: 4, name: "Chống nước", unit: null, dataType: 2, level: 0, isRequired: false, sortOrder: 4 },
  ] as const;

  it("types each value, skips blanks and ignores variant-level attributes", () => {
    expect(toAttributeInputs(attrs, { 1: " Cotton ", 2: "", 4: "true" })).toEqual({
      inputs: [
        { attributeId: 1, valueString: "Cotton" },
        { attributeId: 4, valueBool: true },
      ],
      errors: {},
    });
  });

  it("reports missing required and wrong numbers", () => {
    expect(toAttributeInputs(attrs, { 2: "4.5" }).errors).toEqual({
      1: "Thông số bắt buộc của danh mục.",
      2: "Nhập số nguyên.",
    });
  });
});

describe("single attribute values", () => {
  it("round-trips stored values through the input text", () => {
    const stored = { valueString: null, valueDecimal: 6.1, valueBool: null, valueInt: null };
    expect(attributeRawValue(stored)).toBe("6.1");
    expect(toAttributeValue(1, attributeRawValue(stored))).toEqual({ value: { valueDecimal: 6.1 } });
    expect(toAttributeValue(2, "false")).toEqual({ value: { valueBool: false } });
    expect(toAttributeValue(3, "abc")).toEqual({ error: "Nhập số nguyên." });
  });
});

describe("addableAttributes", () => {
  it("bỏ thông số đã có, đưa thông số gợi ý của danh mục lên đầu", () => {
    const library = [{ attributeId: 1 }, { attributeId: 2 }, { attributeId: 3 }, { attributeId: 4 }];
    expect(addableAttributes(library, [{ attributeId: 2 }], new Set([4])).map((a) => a.attributeId)).toEqual([4, 1, 3]);
  });
});

describe("thông số theo cấp (user 2026-11-05: bắt buộc ở cả cấp phiên bản)", () => {
  const attr = (attributeId: number, level: 0 | 1, isRequired: boolean, sortOrder = 0) =>
    ({ attributeId, name: `TS${attributeId}`, unit: null, dataType: 1, level, isRequired, sortOrder }) as const;
  const list = [attr(1, 0, true), attr(2, 1, true, 2), attr(3, 1, false, 1)];

  it("lọc theo cấp, theo thứ tự của danh mục", () => {
    expect(attributesOfLevel(list, 1).map((a) => a.attributeId)).toEqual([3, 2]);
    expect(attributesOfLevel(list, 0).map((a) => a.attributeId)).toEqual([1]);
  });

  it("cấp phiên bản: thiếu ô bắt buộc báo lỗi, ô tùy chọn trống bỏ qua", () => {
    expect(toAttributeInputs(list, {}, 1).errors).toEqual({ 2: "Thông số bắt buộc của danh mục." });
    expect(toAttributeInputs(list, { 2: "0.3" }, 1)).toEqual({
      inputs: [{ attributeId: 2, valueDecimal: 0.3 }],
      errors: {},
    });
    // Mặc định vẫn là cấp sản phẩm
    expect(toAttributeInputs(list, { 2: "0.3" }).errors).toEqual({ 1: "Thông số bắt buộc của danh mục." });
  });
});
