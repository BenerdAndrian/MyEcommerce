import { z } from "zod";
import type { StatusMap } from "@/components/common/data-display";

// Enum của backend (số) + nhãn hiển thị, một chỗ cho mọi màn sản phẩm quản trị
export const ProductType = { Regular: 0, Gift: 1, Ingredient: 2 } as const;
export type ProductTypeValue = (typeof ProductType)[keyof typeof ProductType];

export const PRODUCT_TYPE: StatusMap<ProductTypeValue> = {
  0: { label: "Hàng bán", tone: "neutral" },
  1: { label: "Quà tặng", tone: "info" },
  2: { label: "Nguyên liệu", tone: "warning" },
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

export function productLevelAttributes(attributes: readonly CategoryAttribute[]): CategoryAttribute[] {
  return attributes.filter((item) => item.level === 0).toSorted((a, b) => a.sortOrder - b.sortOrder);
}

// Ô nhập (chuỗi) → giá trị đúng kiểu cho backend; ô trống bị bỏ qua. Lỗi trả theo attributeId để hiện dưới ô.
export function toAttributeInputs(
  attributes: readonly CategoryAttribute[],
  raw: Record<number, string>,
): { inputs: AttributeInput[]; errors: Record<number, string> } {
  const inputs: AttributeInput[] = [];
  const errors: Record<number, string> = {};
  for (const attribute of productLevelAttributes(attributes)) {
    const value = (raw[attribute.attributeId] ?? "").trim();
    if (value === "") {
      if (attribute.isRequired) errors[attribute.attributeId] = "Thông số bắt buộc của danh mục.";
      continue;
    }
    const id = attribute.attributeId;
    switch (attribute.dataType) {
      case 0:
        inputs.push({ attributeId: id, valueString: value });
        break;
      case 1:
        if (Number.isFinite(Number(value))) inputs.push({ attributeId: id, valueDecimal: Number(value) });
        else errors[id] = "Nhập một số.";
        break;
      case 2:
        inputs.push({ attributeId: id, valueBool: value === "true" });
        break;
      case 3:
        if (Number.isInteger(Number(value))) inputs.push({ attributeId: id, valueInt: Number(value) });
        else errors[id] = "Nhập số nguyên.";
        break;
    }
  }
  return { inputs, errors };
}
