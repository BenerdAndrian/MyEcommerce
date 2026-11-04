// Luật hiển thị option / phiên bản của màn quản trị (hàm thuần, có test)

export type AdminOption = {
  productOptionID: number;
  name: string;
  sortOrder: number;
  values: { optionValueID: number; value: string; sortOrder: number }[];
};

export type AdminVariant = {
  productVariantID: number;
  sku: string;
  barcode: string | null;
  price: number;
  soldQuantity: number;
  isActive: boolean;
  optionValues: number[];
};

// Giới hạn = DTO backend (CreateProductOptionDto, CreateOptionValueDto, GenerateVariantsDto, BarcodeRules)
export const OPTION_NAME_MAX = 50;
export const OPTION_VALUE_MAX = 100;
export const SKU_PREFIX_MAX = 60;
export const BARCODE_MAX = 50;
// VariantCombinationRules.MaxCombinations của backend
export const MAX_COMBINATIONS = 200;

// "Đen, Trắng ,đen" → ["Đen", "Trắng"] (bỏ trống, bỏ trùng không phân biệt hoa thường, giữ thứ tự)
export function parseValueList(text: string): string[] {
  const seen = new Set<string>();
  const result: string[] = [];
  for (const raw of text.split(",")) {
    const value = raw.trim();
    const key = value.toLowerCase();
    if (!value || seen.has(key)) continue;
    seen.add(key);
    result.push(value);
  }
  return result;
}

// Tên phiên bản theo thứ tự option: "Đen / M"; phiên bản mặc định (không option) → "Mặc định"
export function variantLabel(variant: Pick<AdminVariant, "optionValues">, options: readonly AdminOption[]): string {
  const names = options
    .toSorted((a, b) => a.sortOrder - b.sortOrder)
    .map((option) => option.values.find((value) => variant.optionValues.includes(value.optionValueID))?.value)
    .filter((value): value is string => Boolean(value));
  return names.length > 0 ? names.join(" / ") : "Mặc định";
}

// Số tổ hợp sẽ sinh = tích số giá trị đã chọn của từng option; option chưa chọn giá trị nào → 0 (backend từ chối)
export function combinationCount(options: readonly AdminOption[], selected: ReadonlySet<number>): number {
  if (options.length === 0) return 0;
  return options.reduce(
    (total, option) => total * option.values.filter((value) => selected.has(value.optionValueID)).length,
    1,
  );
}
