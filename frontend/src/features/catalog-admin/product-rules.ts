import { z } from "zod";
import type { StatusMap } from "@/components/common/data-display";
import { BARCODE_MAX } from "./variant-rules";

// Enum của backend (số) + nhãn hiển thị, một chỗ cho mọi màn sản phẩm quản trị
export const ProductType = { Regular: 0, Gift: 1, Ingredient: 2 } as const;
export type ProductTypeValue = (typeof ProductType)[keyof typeof ProductType];

export const PRODUCT_TYPE: StatusMap<ProductTypeValue> = {
  0: { label: "Hàng bán", tone: "neutral" },
  1: { label: "Chỉ làm quà", tone: "info" },
  2: { label: "Nguyên liệu", tone: "warning" },
};

// Nhãn trong ô chọn loại ở form: nói rõ hàng bán vẫn làm quà được, hàng "chỉ làm quà" không bán ở kênh nào
export const PRODUCT_TYPE_OPTION: Record<ProductTypeValue, string> = {
  0: "Hàng bán (vẫn dùng làm quà được)",
  1: "Chỉ làm quà (không bán)",
  2: "Nguyên liệu (không bán)",
};

export const StockTracking = { Stocked: 0, Recipe: 1, None: 2 } as const;
export type StockTrackingValue = (typeof StockTracking)[keyof typeof StockTracking];

export const STOCK_TRACKING_LABEL: Record<StockTrackingValue, string> = {
  0: "Có tồn kho riêng",
  1: "Làm khi gọi (trừ nguyên liệu)",
  2: "Không theo dõi tồn",
};

// Giới hạn = CreateProductDto / UpdateProductDto của backend
export const PRODUCT_NAME_MAX = 100;
export const PRODUCT_DESCRIPTION_MAX = 200;
export const SKU_MAX = 100;

const optionalId = z.string().refine((value) => value === "" || Number(value) > 0);

export const productFormSchema = z
  .object({
    productName: z.string().trim().min(1, "Vui lòng nhập tên sản phẩm.").max(PRODUCT_NAME_MAX),
    description: z.string().trim().max(PRODUCT_DESCRIPTION_MAX, `Mô tả tối đa ${PRODUCT_DESCRIPTION_MAX} ký tự.`),
    categoryId: z.string().refine((value) => Number(value) > 0, "Vui lòng chọn danh mục."),
    brandId: optionalId,
    productType: z.enum(["0", "1", "2"]),
    stockTracking: z.enum(["0", "1", "2"]),
    changeOfMindReturnable: z.boolean(),
    isActive: z.boolean(),
    // Chỉ dùng khi tạo mới
    hasOptions: z.boolean(),
    price: z.string(),
    sku: z.string().trim().max(SKU_MAX, `SKU tối đa ${SKU_MAX} ký tự.`),
    // Mã vạch in sẵn trên bao bì (quét / nhập); bỏ trống → hệ thống gán mã nội bộ. Backend kiểm định dạng + số kiểm tra
    barcode: z.string().trim().max(BARCODE_MAX, `Mã vạch tối đa ${BARCODE_MAX} ký tự.`),
    stocks: z.array(z.object({ warehouseId: z.number(), quantity: z.string() })),
  })
  .superRefine((values, ctx) => {
    // Sản phẩm không có tùy chọn: backend tạo luôn phiên bản mặc định nên cần giá
    if (!values.hasOptions) {
      const price = Number(values.price);
      if (values.price.trim() === "" || !Number.isFinite(price) || price < 0)
        ctx.addIssue({ code: "custom", path: ["price"], message: "Nhập giá bán (≥ 0)." });
    }
    values.stocks.forEach((stock, index) => {
      if (stock.quantity.trim() === "") return;
      const quantity = Number(stock.quantity);
      if (!Number.isInteger(quantity) || quantity < 0)
        ctx.addIssue({ code: "custom", path: ["stocks", index, "quantity"], message: "Số nguyên ≥ 0." });
    });
  });

export type ProductFormValues = z.infer<typeof productFormSchema>;

// Chỉ hàng có tồn riêng mới nhận tồn đầu kỳ (Recipe / None backend từ chối)
export function acceptsInitialStock(values: Pick<ProductFormValues, "hasOptions" | "stockTracking">): boolean {
  return !values.hasOptions && Number(values.stockTracking) === StockTracking.Stocked;
}

export function toCreatePayload(values: ProductFormValues) {
  return {
    productName: values.productName,
    description: values.description,
    categoryID: Number(values.categoryId),
    brandId: values.brandId ? Number(values.brandId) : null,
    productType: Number(values.productType) as ProductTypeValue,
    stockTracking: Number(values.stockTracking) as StockTrackingValue,
    changeOfMindReturnable: values.changeOfMindReturnable,
    isActive: values.isActive,
    hasOptions: values.hasOptions,
    price: values.hasOptions ? null : Number(values.price),
    sku: values.hasOptions ? null : values.sku || null,
    barcode: values.hasOptions ? null : values.barcode.trim() || null,
    initialStocks: acceptsInitialStock(values)
      ? values.stocks
          .filter((stock) => Number(stock.quantity) > 0)
          .map((stock) => ({ warehouseId: stock.warehouseId, quantity: Number(stock.quantity) }))
      : [],
  };
}

export function toUpdatePayload(values: ProductFormValues) {
  return {
    productName: values.productName,
    description: values.description,
    categoryID: Number(values.categoryId),
    brandId: values.brandId ? Number(values.brandId) : null,
    productType: Number(values.productType) as ProductTypeValue,
    stockTracking: Number(values.stockTracking) as StockTrackingValue,
    changeOfMindReturnable: values.changeOfMindReturnable,
    isActive: values.isActive,
  };
}

// Thông số kỹ thuật cấp sản phẩm theo mẫu của danh mục (GET api/admin/categories/{id}/templates).
// AttributeDataType của backend: 0 chữ, 1 số thập phân, 2 có / không, 3 số nguyên.
export type CategoryAttribute = {
  attributeId: number;
  name: string;
  unit: string | null;
  dataType: 0 | 1 | 2 | 3;
  level: 0 | 1;
  isRequired: boolean;
  sortOrder: number;
};

export type AttributeInput = {
  attributeId: number;
  valueString?: string;
  valueDecimal?: number;
  valueBool?: boolean;
  valueInt?: number;
};

// Thông số danh mục theo cấp: 0 sản phẩm, 1 phiên bản (bắt buộc ở cả hai cấp — backend kiểm, user 2026-11-05)
export function attributesOfLevel(attributes: readonly CategoryAttribute[], level: 0 | 1): CategoryAttribute[] {
  return attributes.filter((item) => item.level === level).toSorted((a, b) => a.sortOrder - b.sortOrder);
}

export function productLevelAttributes(attributes: readonly CategoryAttribute[]): CategoryAttribute[] {
  return attributesOfLevel(attributes, 0);
}

// Ô nhập (chuỗi) → giá trị đúng kiểu cho backend; ô trống bị bỏ qua. Lỗi trả theo attributeId để hiện dưới ô.
export function toAttributeInputs(
  attributes: readonly CategoryAttribute[],
  raw: Record<number, string>,
  level: 0 | 1 = 0,
): { inputs: AttributeInput[]; errors: Record<number, string> } {
  const inputs: AttributeInput[] = [];
  const errors: Record<number, string> = {};
  for (const attribute of attributesOfLevel(attributes, level)) {
    const value = (raw[attribute.attributeId] ?? "").trim();
    if (value === "") {
      if (attribute.isRequired) errors[attribute.attributeId] = "Thông số bắt buộc của danh mục.";
      continue;
    }
    const typed = toAttributeValue(attribute.dataType, value);
    if ("error" in typed) errors[attribute.attributeId] = typed.error;
    else inputs.push({ attributeId: attribute.attributeId, ...typed.value });
  }
  return { inputs, errors };
}

// Một ô nhập (đã trim, khác rỗng) → đúng một cột giá trị theo kiểu của thông số
export function toAttributeValue(
  dataType: CategoryAttribute["dataType"],
  value: string,
): { value: Omit<AttributeInput, "attributeId"> } | { error: string } {
  switch (dataType) {
    case 0:
      return { value: { valueString: value } };
    case 1:
      return Number.isFinite(Number(value)) ? { value: { valueDecimal: Number(value) } } : { error: "Nhập một số." };
    case 2:
      return { value: { valueBool: value === "true" } };
    case 3:
      return Number.isInteger(Number(value)) ? { value: { valueInt: Number(value) } } : { error: "Nhập số nguyên." };
  }
}

export const ATTRIBUTE_DATA_TYPE_LABEL: Record<CategoryAttribute["dataType"], string> = {
  0: "Chữ",
  1: "Số thập phân",
  2: "Có / không",
  3: "Số nguyên",
};

export const ATTRIBUTE_LEVEL_LABEL: Record<CategoryAttribute["level"], string> = {
  0: "Sản phẩm",
  1: "Phiên bản",
};

// Giá trị đang lưu → chuỗi cho ô nhập (ngược của toAttributeValue)
export function attributeRawValue(value: {
  valueString: string | null;
  valueDecimal: number | null;
  valueBool: boolean | null;
  valueInt: number | null;
}): string {
  if (value.valueString !== null) return value.valueString;
  if (value.valueDecimal !== null) return String(value.valueDecimal);
  if (value.valueBool !== null) return String(value.valueBool);
  if (value.valueInt !== null) return String(value.valueInt);
  return "";
}

// Thông số thư viện còn thêm được (chưa có trong danh sách), thông số gợi ý của danh mục đứng đầu
// Thông số thêm ngoài mẫu của danh mục (chọn từ thư viện / vừa tạo nhanh trên form tạo sản phẩm): không bắt buộc,
// xếp sau thông số của mẫu, bỏ trùng với mẫu → dùng chung toAttributeInputs với thông số của mẫu
export function withExtraAttributes(
  template: readonly CategoryAttribute[],
  extras: readonly {
    attributeId: number;
    name: string;
    unit: string | null;
    dataType: CategoryAttribute["dataType"];
  }[],
  level: 0 | 1,
): CategoryAttribute[] {
  const own = attributesOfLevel(template, level);
  const last = own.reduce((max, item) => Math.max(max, item.sortOrder), 0);
  const added = extras
    .filter((extra) => !own.some((item) => item.attributeId === extra.attributeId))
    .map((extra, index) => ({ ...extra, level, isRequired: false, sortOrder: last + 1 + index }));
  return [...own, ...added];
}

export function addableAttributes<T extends { attributeId: number }>(
  library: readonly T[],
  present: readonly { attributeId: number }[],
  suggested: ReadonlySet<number>,
): T[] {
  return library
    .filter((item) => !present.some((spec) => spec.attributeId === item.attributeId))
    .toSorted((a, b) => Number(suggested.has(b.attributeId)) - Number(suggested.has(a.attributeId)));
}
