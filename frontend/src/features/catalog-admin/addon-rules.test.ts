import { describe, expect, it } from "vitest";
import {
  addOnPackagingText,
  addOnPayload,
  emptyAddOnForm,
  overrideBlocker,
  overrideFor,
  packagingAddOnsFor,
  validateAddOnForm,
  type AddOn,
  type PackagingOverride,
} from "./addon-rules";

describe("validateAddOnForm", () => {
  it("needs a name, a target and a price", () => {
    expect(validateAddOnForm(emptyAddOnForm())).toMatchObject({
      name: "Vui lòng nhập tên dịch vụ.",
      productId: "Nhập mã sản phẩm.",
      price: "Nhập giá (≥ 0).",
    });
  });

  it("checks the text length and the choices of each input type", () => {
    const text = {
      ...emptyAddOnForm({ productId: 1 }),
      name: "Khắc tên",
      price: "20000",
      inputType: 1 as const,
      maxTextLength: "300",
    };
    expect(validateAddOnForm(text)).toEqual({ maxTextLength: "Từ 1 đến 200 ký tự." });

    const choice = { ...emptyAddOnForm({ categoryId: 2 }), name: "Gói quà", inputType: 2 as const };
    expect(validateAddOnForm(choice)).toEqual({ choices: "Cần ít nhất một lựa chọn đang bật." });
  });
});

describe("addOnPayload", () => {
  it("sends only the fields of the chosen type and scope", () => {
    const form = {
      ...emptyAddOnForm({ categoryId: 2 }),
      name: " Gói quà ",
      inputType: 2 as const,
      price: "99",
      maxTextLength: "50",
      maxUnitsPerParcel: "3",
      choices: [{ choiceId: null, label: " Hộp đỏ ", price: "15000", isActive: true }],
    };
    expect(addOnPayload(form)).toMatchObject({
      productId: null,
      categoryId: 2,
      name: "Gói quà",
      price: 0,
      maxTextLength: null,
      maxUnitsPerParcel: null,
      choices: [{ choiceId: null, label: "Hộp đỏ", price: 15000, isActive: true, sortOrder: 0 }],
    });
  });

  it("keeps the per-parcel limit only for replacing packaging", () => {
    const form = {
      ...emptyAddOnForm({ productId: 1 }),
      name: "Hộp",
      price: "0",
      packagingEffect: 2 as const,
      maxUnitsPerParcel: "4",
    };
    expect(addOnPayload(form).maxUnitsPerParcel).toBe(4);
  });
});

describe("quy cách khi có add-on đóng gói", () => {
  const addOn = (patch: Partial<AddOn>) => ({ addOnId: 1, packagingEffect: 0, ...patch }) as AddOn;

  it("chỉ lấy add-on đóng gói đang áp dụng (riêng + chung chưa tắt)", () => {
    const own = [addOn({ addOnId: 1, packagingEffect: 2 }), addOn({ addOnId: 2, packagingEffect: 0 })];
    const shared = [addOn({ addOnId: 3, packagingEffect: 1 }), addOn({ addOnId: 4, packagingEffect: 2 })];
    expect(packagingAddOnsFor(own, shared, new Set([4])).map((a) => a.addOnId)).toEqual([1, 3]);
  });

  it("bản ghi của phiên bản tách khỏi bản ghi chung của sản phẩm", () => {
    const row = (productId: number | null, productVariantId: number | null) =>
      ({ overrideId: 1, addOnId: 1, productId, productVariantId, weight: 1, length: 1, width: 1, height: 1 }) as PackagingOverride;
    const list = [row(5, null), row(null, 9)];
    expect(overrideFor(list, { kind: "product", id: 5 })?.productId).toBe(5);
    expect(overrideFor(list, { kind: "variant", id: 9 })?.productVariantId).toBe(9);
    expect(overrideFor(list, { kind: "variant", id: 8 })).toBeUndefined();
  });

  it("mô tả thông số mặc định theo kiểu add-on", () => {
    const base = { packagingWeight: 200, packagingLength: 30, packagingWidth: 20, packagingHeight: 10 };
    expect(addOnPackagingText({ ...base, packagingEffect: 2, pricingBasis: 0 })).toBe("hộp 30×20×10 cm, cân = hàng + 200 g");
    expect(addOnPackagingText({ ...base, packagingEffect: 1, pricingBasis: 1 })).toBe("cộng 200 g cho cả dòng");
    expect(addOnPackagingText({ ...base, packagingEffect: 1, pricingBasis: 0 })).toBe("mỗi cái cộng 200 g và 30×20×10 cm");
  });

  it("ghi đè cần cả 4 số dương", () => {
    expect(overrideBlocker({ weight: "500", length: "30", width: "20", height: "10" })).toBeNull();
    expect(overrideBlocker({ weight: "500", length: "0", width: "20", height: "10" })).toContain("lớn hơn 0");
    expect(overrideBlocker({ weight: "", length: "30", width: "20", height: "10" })).toContain("lớn hơn 0");
  });
});
