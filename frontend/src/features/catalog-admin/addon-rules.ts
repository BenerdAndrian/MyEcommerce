// Add-on (dịch vụ kèm theo: gói quà, khắc tên…): enum của backend + chuyển form ↔ DTO. Luật định nghĩa đầy đủ ở backend
// (ProductAddOnRules, AddOnPackagingRules); ở đây chỉ chặn lỗi nhập hiển nhiên để báo sớm dưới ô.

export const AddOnInputType = { None: 0, Text: 1, Choice: 2 } as const;
export type AddOnInputTypeValue = (typeof AddOnInputType)[keyof typeof AddOnInputType];

export const INPUT_TYPE_LABEL: Record<AddOnInputTypeValue, string> = {
  0: "Chọn / bỏ chọn",
  1: "Khách nhập chữ (khắc tên…)",
  2: "Chọn một lựa chọn (mỗi lựa chọn một giá)",
};

export const PRICING_BASIS_LABEL: Record<0 | 1, string> = {
  0: "Theo từng cái",
  1: "Một lần cho cả dòng",
};

export const PACKAGING_EFFECT_LABEL: Record<0 | 1 | 2, string> = {
  0: "Không ảnh hưởng đóng gói",
  1: "Cộng thêm cân nặng / kích thước",
  2: "Thay quy cách (hộp quà…)",
};

// ProductAddOnRules.MaxText của backend
export const ADDON_TEXT_MAX = 200;

export type AddOn = {
  addOnId: number;
  productId: number | null;
  // Tên sản phẩm gắn dịch vụ (null khi dùng chung cho danh mục)
  productName: string | null;
  categoryId: number | null;
  name: string;
  description: string | null;
  price: number;
  inputType: AddOnInputTypeValue;
  maxTextLength: number | null;
  pricingBasis: 0 | 1;
  isRefundable: boolean;
  isPersonalised: boolean;
  materialVariantId: number | null;
  materialSku: string | null;
  materialQuantity: number;
  packagingEffect: 0 | 1 | 2;
  packagingWeight: number;
  packagingLength: number;
  packagingWidth: number;
  packagingHeight: number;
  maxUnitsPerParcel: number | null;
  isActive: boolean;
  sortOrder: number;
  choices: { choiceId: number; label: string; price: number; isActive: boolean; sortOrder: number }[];
};

// Giá trị form: mọi ô số là chuỗi (ô nhập), phạm vi là "product" hoặc "category"
export type AddOnForm = {
  scope: "product" | "category";
  productId: string;
  categoryId: string;
  name: string;
  description: string;
  inputType: AddOnInputTypeValue;
  price: string;
  maxTextLength: string;
  pricingBasis: 0 | 1;
  isRefundable: boolean;
  isPersonalised: boolean;
  materialVariantId: string;
  materialQuantity: string;
  packagingEffect: 0 | 1 | 2;
  packagingWeight: string;
  packagingLength: string;
  packagingWidth: string;
  packagingHeight: string;
  maxUnitsPerParcel: string;
  isActive: boolean;
  choices: { choiceId: number | null; label: string; price: string; isActive: boolean }[];
};

export function emptyAddOnForm(defaults: { productId?: number; categoryId?: number } = {}): AddOnForm {
  return {
    scope: defaults.categoryId ? "category" : "product",
    productId: defaults.productId ? String(defaults.productId) : "",
    categoryId: defaults.categoryId ? String(defaults.categoryId) : "",
    name: "",
    description: "",
    inputType: AddOnInputType.None,
    price: "",
    maxTextLength: "",
    pricingBasis: 0,
    isRefundable: true,
    isPersonalised: false,
    materialVariantId: "",
    materialQuantity: "1",
    packagingEffect: 0,
    packagingWeight: "0",
    packagingLength: "0",
    packagingWidth: "0",
    packagingHeight: "0",
    maxUnitsPerParcel: "",
    isActive: true,
    choices: [],
  };
}

export function addOnToForm(addOn: AddOn): AddOnForm {
  return {
    scope: addOn.categoryId !== null ? "category" : "product",
    productId: addOn.productId ? String(addOn.productId) : "",
    categoryId: addOn.categoryId ? String(addOn.categoryId) : "",
    name: addOn.name,
    description: addOn.description ?? "",
    inputType: addOn.inputType,
    price: String(addOn.price),
    maxTextLength: addOn.maxTextLength ? String(addOn.maxTextLength) : "",
    pricingBasis: addOn.pricingBasis,
    isRefundable: addOn.isRefundable,
    isPersonalised: addOn.isPersonalised,
    materialVariantId: addOn.materialVariantId ? String(addOn.materialVariantId) : "",
    materialQuantity: String(addOn.materialQuantity),
    packagingEffect: addOn.packagingEffect,
    packagingWeight: String(addOn.packagingWeight),
    packagingLength: String(addOn.packagingLength),
    packagingWidth: String(addOn.packagingWidth),
    packagingHeight: String(addOn.packagingHeight),
    maxUnitsPerParcel: addOn.maxUnitsPerParcel ? String(addOn.maxUnitsPerParcel) : "",
    isActive: addOn.isActive,
    choices: addOn.choices
      .toSorted((a, b) => a.sortOrder - b.sortOrder)
      .map((choice) => ({
        choiceId: choice.choiceId,
        label: choice.label,
        price: String(choice.price),
        isActive: choice.isActive,
      })),
  };
}

const num = (value: string) => (value.trim() === "" ? 0 : Number(value));
const optionalInt = (value: string) => (value.trim() === "" ? null : Number(value));

// Lỗi nhập theo tên ô (rỗng = gửi được). Luật phức tạp (đóng gói, vật tư) để backend báo.
export function validateAddOnForm(form: AddOnForm): Record<string, string> {
  const errors: Record<string, string> = {};
  if (!form.name.trim()) errors.name = "Vui lòng nhập tên dịch vụ.";
  if (form.scope === "product" && !(Number(form.productId) > 0)) errors.productId = "Nhập mã sản phẩm.";
  if (form.scope === "category" && !(Number(form.categoryId) > 0)) errors.categoryId = "Chọn danh mục.";
  if (form.inputType !== AddOnInputType.Choice && !(num(form.price) >= 0 && form.price.trim() !== ""))
    errors.price = "Nhập giá (≥ 0).";
  if (form.inputType === AddOnInputType.Text) {
    const max = Number(form.maxTextLength);
    if (!Number.isInteger(max) || max < 1 || max > ADDON_TEXT_MAX)
      errors.maxTextLength = `Từ 1 đến ${ADDON_TEXT_MAX} ký tự.`;
  }
  if (form.inputType === AddOnInputType.Choice) {
    if (!form.choices.some((choice) => choice.isActive)) errors.choices = "Cần ít nhất một lựa chọn đang bật.";
    else if (form.choices.some((choice) => !choice.label.trim() || !(num(choice.price) >= 0)))
      errors.choices = "Mỗi lựa chọn cần tên và giá (≥ 0).";
  }
  for (const key of ["packagingWeight", "packagingLength", "packagingWidth", "packagingHeight"] as const) {
    if (!(num(form[key]) >= 0)) errors[key] = "Không được âm.";
  }
  return errors;
}

export function addOnPayload(form: AddOnForm) {
  const choice = form.inputType === AddOnInputType.Choice;
  return {
    productId: form.scope === "product" ? Number(form.productId) : null,
    categoryId: form.scope === "category" ? Number(form.categoryId) : null,
    name: form.name.trim(),
    description: form.description.trim() || null,
    price: choice ? 0 : num(form.price),
    inputType: form.inputType,
    maxTextLength: form.inputType === AddOnInputType.Text ? Number(form.maxTextLength) : null,
    pricingBasis: form.pricingBasis,
    isRefundable: form.isRefundable,
    isPersonalised: form.isPersonalised,
    materialVariantId: optionalInt(form.materialVariantId),
    materialQuantity: Math.max(1, num(form.materialQuantity)),
    packagingEffect: form.packagingEffect,
    packagingWeight: num(form.packagingWeight),
    packagingLength: num(form.packagingLength),
    packagingWidth: num(form.packagingWidth),
    packagingHeight: num(form.packagingHeight),
    // Chỉ add-on thay quy cách mới có giới hạn số cái mỗi kiện
    maxUnitsPerParcel: form.packagingEffect === 2 ? optionalInt(form.maxUnitsPerParcel) : null,
    isActive: form.isActive,
    // Sửa: lựa chọn có id được cập nhật, không id được thêm; lựa chọn cũ không gửi bị tắt (backend)
    choices: choice
      ? form.choices.map((item, index) => ({
          choiceId: item.choiceId,
          label: item.label.trim(),
          price: num(item.price),
          isActive: item.isActive,
          sortOrder: index,
        }))
      : [],
  };
}

// ---- Quy cách khi khách chọn add-on đóng gói (hộp quà…) cho đúng sản phẩm / phiên bản ----
// Backend (AddOnPackagingRules.Resolve): bản ghi đè = quy cách 1 đơn vị ĐẦY ĐỦ (hàng + hộp) khi có add-on;
// phiên bản có bản ghi riêng thắng bản ghi chung của sản phẩm; không có → dùng thông số chung của add-on.
export type PackagingOverride = {
  overrideId: number;
  addOnId: number;
  productId: number | null;
  productVariantId: number | null;
  weight: number;
  length: number;
  width: number;
  height: number;
};

export type OverrideTarget = { kind: "product"; id: number } | { kind: "variant"; id: number };

// Add-on đóng gói đang áp dụng cho sản phẩm: riêng của sản phẩm + dùng chung của danh mục chưa bị tắt
export function packagingAddOnsFor(
  own: readonly AddOn[],
  shared: readonly AddOn[],
  excludedIds: ReadonlySet<number>,
): AddOn[] {
  return [...own, ...shared.filter((addOn) => !excludedIds.has(addOn.addOnId))].filter(
    (addOn) => addOn.packagingEffect !== 0,
  );
}

export function overrideFor(
  overrides: readonly PackagingOverride[],
  target: OverrideTarget,
): PackagingOverride | undefined {
  return overrides.find((o) =>
    target.kind === "variant"
      ? o.productVariantId === target.id
      : o.productId === target.id && o.productVariantId === null,
  );
}

// Thông số chung của add-on khi chưa có bản ghi đè (để Admin biết đang dùng gì)
// (Thay: kích thước hộp + cân hàng cộng cân hộp; Cộng thêm theo từng cái: cộng cả cân và kích thước; theo dòng: chỉ cân, chia đều)
export function addOnPackagingText(
  addOn: Pick<
    AddOn,
    "packagingEffect" | "pricingBasis" | "packagingWeight" | "packagingLength" | "packagingWidth" | "packagingHeight"
  >,
): string {
  const size = `${addOn.packagingLength}×${addOn.packagingWidth}×${addOn.packagingHeight} cm`;
  if (addOn.packagingEffect === 2) return `hộp ${size}, cân = hàng + ${addOn.packagingWeight} g`;
  if (addOn.pricingBasis === 1) return `cộng ${addOn.packagingWeight} g cho cả dòng`;
  return `mỗi cái cộng ${addOn.packagingWeight} g và ${size}`;
}

// Cùng luật AddOnPackagingRules.ValidateOverride: cả 4 số > 0
export function overrideBlocker(values: {
  weight: string;
  length: string;
  width: string;
  height: string;
}): string | null {
  return Object.values(values).every((v) => Number(v) > 0)
    ? null
    : "Quy cách ghi đè cần cân nặng (gram) và kích thước (cm) lớn hơn 0.";
}
